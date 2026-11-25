/* Standalone SPI reference, deliberately not connected to ENF commands/DMA. */
#include "spi_reference.h"
#include <string.h>

static int valid_pin(uint8_t p) { return p < 16u || p == SPI_PIN_UNUSED; }
static int level(uint16_t word, uint8_t lane) { return (int)((word >> lane) & 1u); }

/* Reject overlapping mutable outputs/state with borrowed raw input. Buffer
 * lengths and validity are still the caller's responsibility. */
static int overlaps(const void *a, size_t an, const void *b, size_t bn)
{
    uintptr_t x, y;
    if (an == 0u || bn == 0u) return 0;
    x = (uintptr_t)a; y = (uintptr_t)b;
    if (x > UINTPTR_MAX - an || y > UINTPTR_MAX - bn) return 1;
    return x < y + bn && y < x + an;
}

spi_ref_status spi_ref_init(spi_ref_stream *stream, const spi_ref_config *cfg)
{
    spi_ref_stream fresh;
    uint8_t pins[4];
    unsigned i, j;
    if (stream == NULL || cfg == NULL || cfg->clock >= 16u
        || !valid_pin(cfg->mosi) || !valid_pin(cfg->miso) || !valid_pin(cfg->cs)
        || (cfg->mosi == SPI_PIN_UNUSED && cfg->miso == SPI_PIN_UNUSED)
        || cfg->cpol > 1u || cfg->cpha > 1u || cfg->cs_active > 1u
        || cfg->lsb_first > 1u || cfg->word_bits < 1u || cfg->word_bits > 32u)
        return SPI_REF_INVALID;
    pins[0] = cfg->clock; pins[1] = cfg->mosi; pins[2] = cfg->miso; pins[3] = cfg->cs;
    for (i = 0; i < 4u; ++i)
        for (j = i + 1u; j < 4u; ++j)
            if (pins[i] != SPI_PIN_UNUSED && pins[i] == pins[j]) return SPI_REF_INVALID;
    memset(&fresh, 0, sizeof(fresh));
    fresh.config = *cfg;
    fresh.configured = 1u;
    fresh.cs_assert_sample = SPI_FRAME_UNKNOWN;
    *stream = fresh;
    return SPI_REF_OK;
}

static void reset_words(spi_ref_stream *s)
{
    memset(s->lanes, 0, sizeof(s->lanes));
    s->cs_assert_sample = SPI_FRAME_UNKNOWN;
}

static void first_sample(spi_ref_stream *s, uint16_t word, uint64_t index, int gap)
{
    int active = s->config.cs != SPI_PIN_UNUSED && level(word, s->config.cs) == s->config.cs_active;
    reset_words(s);
    if (!s->initialized) {
        s->alignment_uncertain = (uint8_t)(s->config.cs == SPI_PIN_UNUSED || active);
    } else if (gap) {
        s->wait_for_idle = (uint8_t)active;
        if (s->config.cs == SPI_PIN_UNUSED) s->blocked_without_cs = 1u;
        else if (!active) s->alignment_uncertain = 0u;
    }
    s->previous = word;
    s->next_index = index + 1u;
    s->initialized = 1u;
}

static unsigned observe(spi_ref_stream *s, uint16_t current, uint64_t index, spi_ref_word records[2])
{
    int old_clock = level(s->previous, s->config.clock);
    int new_clock = level(current, s->config.clock);
    int rising = old_clock == 0 && new_clock == 1;
    int falling = old_clock == 1 && new_clock == 0;
    int leading = s->config.cpol == 0u ? rising : falling;
    int trailing = s->config.cpol == 0u ? falling : rising;
    int sample_edge = s->config.cpha == 0u ? leading : trailing;
    int asserted = s->config.cs != SPI_PIN_UNUSED
        && level(s->previous, s->config.cs) != s->config.cs_active
        && level(current, s->config.cs) == s->config.cs_active;
    unsigned count = 0u, slot;
    if (s->blocked_without_cs) return 0u;
    if (asserted) s->cs_assert_sample = index;
    if (asserted && (rising || falling)) s->alignment_uncertain = 1u;
    if (s->config.cs != SPI_PIN_UNUSED && level(current, s->config.cs) != s->config.cs_active) {
        s->wait_for_idle = 0u;
        reset_words(s);
        s->alignment_uncertain = 0u;
        return 0u;
    }
    if (s->wait_for_idle || !sample_edge) return 0u;
    for (slot = 0u; slot < 2u; ++slot) {
        uint8_t lane = slot == 0u ? s->config.mosi : s->config.miso;
        spi_ref_lane *state = &s->lanes[slot];
        int bit;
        if (lane == SPI_PIN_UNUSED) continue;
        bit = level(current, lane);
        if (state->count == 0u) state->first = index;
        if (level(s->previous, lane) != bit) state->data_uncertain = 1u;
        if (s->alignment_uncertain) state->alignment_uncertain = 1u;
        if (s->config.lsb_first) state->value |= (uint32_t)bit << state->count;
        else state->value = (state->value << 1) | (uint32_t)bit;
        ++state->count;
        if (state->count == s->config.word_bits) {
            spi_ref_word *r = &records[count++];
            r->first_sample = state->first;
            r->last_sample = index;
            r->cs_assert_sample = s->cs_assert_sample;
            r->value = state->value;
            r->lane = lane;
            r->word_bits = s->config.word_bits;
            r->flags = (uint8_t)((state->data_uncertain ? SPI_WORD_DATA_UNCERTAIN : 0u)
                | (state->alignment_uncertain ? SPI_WORD_ALIGNMENT_UNCERTAIN : 0u)
                | (s->config.word_bits != 8u ? SPI_WORD_NONBYTE : 0u));
            memset(state, 0, sizeof(*state));
        }
    }
    return count;
}

spi_ref_status spi_ref_feed(spi_ref_stream *s, const uint16_t *samples, size_t count,
                            uint64_t start_index, int gap, spi_ref_word *out,
                            size_t capacity, size_t *consumed, size_t *written)
{
    size_t i, emitted = 0u, input_bytes, output_bytes;
    if (s == NULL || consumed == NULL || written == NULL
        || (samples == NULL && count != 0u) || (out == NULL && capacity != 0u)
        || count > SIZE_MAX / sizeof(*samples) || capacity > SIZE_MAX / sizeof(*out)) return SPI_REF_INVALID;
    input_bytes = count * sizeof(*samples); output_bytes = capacity * sizeof(*out);
    if (overlaps(samples, input_bytes, out, output_bytes)
        || overlaps(samples, input_bytes, s, sizeof(*s))
        || overlaps(samples, input_bytes, consumed, sizeof(*consumed))
        || overlaps(samples, input_bytes, written, sizeof(*written))
        || overlaps(out, output_bytes, s, sizeof(*s))
        || overlaps(out, output_bytes, consumed, sizeof(*consumed))
        || overlaps(out, output_bytes, written, sizeof(*written))
        || overlaps(consumed, sizeof(*consumed), written, sizeof(*written))
        || overlaps(consumed, sizeof(*consumed), s, sizeof(*s))
        || overlaps(written, sizeof(*written), s, sizeof(*s))) return SPI_REF_INVALID;
    *consumed = 0u; *written = 0u;
    if (s->configured != 1u || (gap != 0 && gap != 1)
        || (gap && (!s->initialized || count == 0u))) return SPI_REF_INVALID;
    if ((uint64_t)count > UINT64_MAX - start_index) return SPI_REF_INDEX_OVERFLOW;
    if (s->initialized && ((!gap && start_index != s->next_index) || (gap && start_index < s->next_index)))
        return SPI_REF_GAP_REQUIRED;
    for (i = 0u; i < count; ++i) {
        spi_ref_stream candidate = *s;
        spi_ref_word records[2];
        unsigned n, k;
        uint64_t index = start_index + (uint64_t)i;
        if (!candidate.initialized || (gap && i == 0u)) {
            first_sample(&candidate, samples[i], index, gap);
            n = 0u;
        } else {
            n = observe(&candidate, samples[i], index, records);
            candidate.previous = samples[i];
            candidate.next_index = index + 1u;
        }
        if ((size_t)n > capacity - emitted) {
            *consumed = i; *written = emitted;
            return SPI_REF_BACKPRESSURE;
        }
        for (k = 0u; k < n; ++k) out[emitted++] = records[k];
        *s = candidate;
    }
    *consumed = count; *written = emitted;
    return SPI_REF_OK;
}
