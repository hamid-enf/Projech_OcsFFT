/* enf_logic_decode.c — R604: the decoders that run ON THE BOARD.
 *
 * HIS ORDER, IN HIS WORDS
 * -----------------------
 * «اگر من توی نرم افزار مثلا اومدم SPI رو گذاشتم روی اون خط‌های لازمه،
 *  همزمان توی سخت افزار دیکودر SPI روی اون خط‌ها فعال بشه ... صرفاً
 *  بایت های دیتای اصلی رو میفرستیم»
 *
 * WHAT THIS FILE IS
 * -----------------
 * The PORTABLE half of hardware decode: pure C99, no HAL, no registers,
 * fed one sample word at a time by whoever owns the DMA.  It is the same
 * split enf_logic.c already uses, and it exists so the whole engine can
 * be compiled and proved on a PC (firmware/enf/tests) before a single
 * byte is flashed.
 *
 * THE ONE LAW THAT MATTERS
 * ------------------------
 * EVERY DEVICE DECODER MUST HAVE A HOST TWIN, and the twin must be able
 * to produce the same frames from the same samples.  Without that there
 * is no way to tell a board bug from a protocol surprise, and the user
 * is left trusting a black box.  The host twin is OcsFFT.Core's
 * HardwareDecodeTwin; the arithmetic both obey is
 * tools/mirrors/mirror_r604_digital_bandwidth.py.
 *
 * WHAT IS DELIBERATELY NOT HERE
 * -----------------------------
 * No timestamps in seconds — a frame is keyed on an ABSOLUTE SAMPLE
 * INDEX, because the board knows samples and only the host knows what a
 * second is worth.  No clock recovery beyond what the lanes show: if the
 * user configures 1 MHz and the wire runs at 1.1 MHz, the SPI decoder
 * still follows the OBSERVED clock edges, and only UART — which has no
 * clock line to follow — uses the configured bit cell, and says so.
 */

#include <stddef.h>
#include <string.h>
#include "enf.h"

#define LANE_NONE 0xFFu

static uint8_t lane_of(uint16_t word, uint8_t lane)
{
    if (lane >= 16u) {
        return 0u;
    }
    return (uint8_t)((word >> lane) & 1u);
}

void ENF_DecodeReset(ENF_DecodeCtx *ctx)
{
    if (ctx == NULL) {
        return;
    }
    memset(ctx, 0, sizeof(*ctx));
}

uint8_t ENF_DecodeConfigure(ENF_DecodeCtx *ctx, const ENF_DecodeConfig *cfg)
{
    ENF_DecodeSlot *s;
    if (ctx == NULL || cfg == NULL || cfg->slot >= ENF_DEC_SLOTS) {
        return ENF_ST_PARAM;
    }
    if (cfg->proto != ENF_DEC_PROTO_NONE
        && cfg->proto != ENF_DEC_PROTO_SPI
        && cfg->proto != ENF_DEC_PROTO_UART) {
        return ENF_ST_PARAM;
    }
    if (cfg->proto != ENF_DEC_PROTO_NONE) {
        /* A width nobody can represent, or a lane the word cannot hold,
         * is refused BY NAME here rather than producing silent zeroes
         * later — the standing rule of this codebase. */
        if (cfg->bits == 0u || cfg->bits > 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->data_lane >= 16u) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_SPI) {
        if (cfg->clk_lane >= 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->clk_lane == cfg->data_lane) {
            return ENF_ST_PARAM;   /* one wire cannot be clock and data */
        }
        if (cfg->cs_lane != LANE_NONE && cfg->cs_lane >= 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->miso_lane != LANE_NONE && cfg->miso_lane >= 16u) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_UART) {
        /* Three samples a bit is the floor at which a centre sample is
         * meaningfully inside its own cell. Below that the host must
         * raise the capture rate, and is told so instead of being given
         * confident nonsense. */
        if (cfg->samples_per_bit < 3u) {
            return ENF_ST_PARAM;
        }
    }
    s = &ctx->slots[cfg->slot];
    memset(s, 0, sizeof(*s));
    s->cfg = *cfg;
    s->cfg.slot = cfg->slot;
    s->active = (uint8_t)(cfg->proto != ENF_DEC_PROTO_NONE);
    return ENF_ST_OK;
}

/* ---- SPI --------------------------------------------------------------
 * The sampling edge is the classic table:
 *   CPHA=0 -> sample on the FIRST edge of the cell  (rising when CPOL=0)
 *   CPHA=1 -> sample on the SECOND edge             (falling when CPOL=0)
 * The decoder follows the OBSERVED clock, so a bus running faster or
 * slower than the user typed still decodes correctly — the configured
 * frequency is only ever used to DRAW a reconstructed clock. */
static uint8_t spi_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t clk = lane_of(word, c->clk_lane);
    uint8_t mosi = lane_of(word, c->data_lane);
    uint8_t miso = (c->miso_lane == LANE_NONE) ? 0u : lane_of(word, c->miso_lane);
    uint8_t cs_raw = (c->cs_lane == LANE_NONE) ? 0u : lane_of(word, c->cs_lane);
    uint8_t selected = 1u;
    uint8_t emitted = 0u;
    uint8_t sampling;

    if (c->cs_lane != LANE_NONE) {
        selected = (uint8_t)(c->cs_active_high ? cs_raw : (uint8_t)!cs_raw);
    }
    if (!s->have_prev) {
        s->prev_clk = clk;
        s->prev_cs = selected;
        s->have_prev = 1u;
        return 0u;
    }
    /* CS rising mid-word is a real event, not a rounding error: the
     * partial word is reported with its flag instead of silently joining
     * the next transaction. */
    if (c->cs_lane != LANE_NONE && s->prev_cs && !selected) {
        if (s->bit_count > 0u && out != NULL) {
            out->start = s->word_start;
            out->duration = (uint16_t)((ctx->index - s->word_start) > 0xFFFFu
                                       ? 0xFFFFu : (ctx->index - s->word_start));
            out->slot = c->slot;
            out->kind = ENF_DEC_KIND_MOSI;
            out->value = s->shift_mosi;
            out->flags = ENF_DEC_FLAG_CS_BREAK;
            emitted = 1u;
        }
        s->bit_count = 0u;
        s->shift_mosi = 0u;
        s->shift_miso = 0u;
        s->in_word = 0u;
    }
    s->prev_cs = selected;
    if (!selected) {
        s->prev_clk = clk;
        return emitted;
    }
    /* which clock transition samples the data */
    if (c->cpha == 0u) {
        sampling = (uint8_t)(c->cpol == 0u ? (!s->prev_clk && clk)
                                           : (s->prev_clk && !clk));
    } else {
        sampling = (uint8_t)(c->cpol == 0u ? (s->prev_clk && !clk)
                                           : (!s->prev_clk && clk));
    }
    s->prev_clk = clk;
    if (!sampling) {
        return emitted;
    }
    if (s->bit_count == 0u) {
        s->word_start = ctx->index;
        s->shift_mosi = 0u;
        s->shift_miso = 0u;
    }
    if (c->msb_first) {
        s->shift_mosi = (uint16_t)((s->shift_mosi << 1) | mosi);
        s->shift_miso = (uint16_t)((s->shift_miso << 1) | miso);
    } else {
        s->shift_mosi = (uint16_t)(s->shift_mosi | ((uint16_t)mosi << s->bit_count));
        s->shift_miso = (uint16_t)(s->shift_miso | ((uint16_t)miso << s->bit_count));
    }
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < c->bits) {
        return emitted;
    }
    if (out != NULL && emitted == 0u) {
        uint64_t span = ctx->index - s->word_start + 1u;
        out->start = s->word_start;
        out->duration = (uint16_t)(span > 0xFFFFu ? 0xFFFFu : span);
        out->slot = c->slot;
        out->kind = ENF_DEC_KIND_MOSI;
        out->value = s->shift_mosi;
        out->flags = 0u;
        emitted = 1u;
    }
    s->bit_count = 0u;
    return emitted;
}

/* ---- UART -------------------------------------------------------------
 * There is no clock line, so the configured bit cell IS the clock, and
 * every bit is read at the CENTRE of its cell. A stop bit that is not
 * high raises the framing flag; the byte still travels, because the
 * user's whole reason for watching is to see the broken one. */
static uint8_t uart_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                         ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t rx = lane_of(word, c->data_lane);
    uint8_t emitted = 0u;

    if (!s->have_prev) {
        s->prev_data = rx;
        s->have_prev = 1u;
        return 0u;
    }
    if (s->rx_state == 0u) {
        if (s->prev_data && !rx) {           /* the start bit's falling edge */
            s->rx_state = 1u;
            s->rx_start = ctx->index;
            s->rx_at = 0u;
            s->rx_bits = 0u;
            s->rx_value = 0u;
            /* the centre of data bit 0 is 1.5 cells after the edge */
            s->rx_next = c->samples_per_bit + (c->samples_per_bit / 2u);
        }
        s->prev_data = rx;
        return 0u;
    }
    s->prev_data = rx;
    s->rx_at++;
    if (s->rx_at < s->rx_next) {
        return 0u;
    }
    if (s->rx_bits < c->bits) {
        s->rx_value = (uint16_t)(s->rx_value | ((uint16_t)rx << s->rx_bits));
        s->rx_bits = (uint8_t)(s->rx_bits + 1u);
        s->rx_next += c->samples_per_bit;
        return 0u;
    }
    /* this sample is the stop bit's centre */
    if (out != NULL) {
        uint64_t span = ctx->index - s->rx_start + 1u;
        out->start = s->rx_start;
        out->duration = (uint16_t)(span > 0xFFFFu ? 0xFFFFu : span);
        out->slot = c->slot;
        out->kind = ENF_DEC_KIND_DATA;
        out->value = s->rx_value;
        out->flags = (uint16_t)(rx ? 0u : ENF_DEC_FLAG_FRAMING);
        emitted = 1u;
    }
    s->rx_state = 0u;
    return emitted;
}

uint8_t ENF_DecodeFeed(ENF_DecodeCtx *ctx, uint16_t word,
                       ENF_DecodeFrame *out, uint8_t cap)
{
    uint8_t n = 0u;
    uint8_t i;
    if (ctx == NULL) {
        return 0u;
    }
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        ENF_DecodeSlot *s = &ctx->slots[i];
        ENF_DecodeFrame scratch;
        uint8_t got = 0u;
        if (!s->active) {
            continue;
        }
        /* The decoder ALWAYS gets somewhere to put a frame, even when the
         * caller has no room. That is not waste: a decoder that is only
         * told to decode when there is space cannot know it produced
         * anything, so a lost frame would be invisible - which is exactly
         * the silent-cap disease this project keeps closing. */
        memset(&scratch, 0, sizeof(scratch));
        if (s->cfg.proto == ENF_DEC_PROTO_SPI) {
            got = spi_feed(ctx, s, word, &scratch);
        } else if (s->cfg.proto == ENF_DEC_PROTO_UART) {
            got = uart_feed(ctx, s, word, &scratch);
        }
        if (got == 0u) {
            continue;
        }
        if (out == NULL || n >= cap) {
            ctx->dropped++;              /* the cumulative census number */
            ctx->overrun_pending = 1u;   /* and the discontinuity to announce */
            continue;
        }
        if (ctx->overrun_pending) {
            scratch.flags = (uint16_t)(scratch.flags | ENF_DEC_FLAG_OVERRUN);
            ctx->overrun_pending = 0u;
        }
        out[n] = scratch;
        ctx->frames++;
        n = (uint8_t)(n + 1u);
    }
    ctx->index++;
    return n;
}

uint8_t ENF_DecodeEncodeFrame(ENF_DecodeCtx *ctx, const ENF_DecodeFrame *f,
                              uint8_t *out, uint8_t cap)
{
    uint64_t delta;
    uint8_t compact;
    if (ctx == NULL || f == NULL || out == NULL) {
        return 0u;
    }
    delta = ctx->have_last ? (f->start - ctx->last_emit) : 0u;
    /* COMPACT may be used only when it can carry the WHOLE truth. Every
     * one of these is a reason the two-byte form would have to lie. */
    compact = (uint8_t)(ctx->have_last
                        && delta <= (uint64_t)ENF_DEC_DELTA_MAX
                        && f->start >= ctx->last_emit
                        && f->value <= 0xFFu
                        && f->flags == 0u
                        && f->slot == ctx->last_slot
                        && f->kind == ctx->last_kind);
    if (compact) {
        if (cap < ENF_DEC_FRAME_COMPACT) {
            return 0u;
        }
        out[0] = (uint8_t)delta;
        out[1] = (uint8_t)(f->value & 0xFFu);
        ctx->last_emit = f->start;
        return (uint8_t)ENF_DEC_FRAME_COMPACT;
    }
    if (cap < ENF_DEC_FRAME_FULL) {
        return 0u;
    }
    out[0] = (uint8_t)(f->start & 0xFFu);
    out[1] = (uint8_t)((f->start >> 8) & 0xFFu);
    out[2] = (uint8_t)((f->start >> 16) & 0xFFu);
    out[3] = (uint8_t)((f->start >> 24) & 0xFFu);
    out[4] = (uint8_t)((f->start >> 32) & 0xFFu);
    out[5] = (uint8_t)((f->start >> 40) & 0xFFu);
    out[6] = (uint8_t)((f->start >> 48) & 0xFFu);
    out[7] = (uint8_t)((f->start >> 56) & 0xFFu);
    out[8] = (uint8_t)(f->duration & 0xFFu);
    out[9] = (uint8_t)((f->duration >> 8) & 0xFFu);
    out[10] = f->slot;
    out[11] = f->kind;
    out[12] = (uint8_t)(f->value & 0xFFu);
    out[13] = (uint8_t)((f->value >> 8) & 0xFFu);
    out[14] = (uint8_t)(f->flags & 0xFFu);
    out[15] = (uint8_t)((f->flags >> 8) & 0xFFu);
    ctx->last_emit = f->start;
    ctx->last_slot = f->slot;
    ctx->last_kind = f->kind;
    ctx->have_last = 1u;
    return (uint8_t)ENF_DEC_FRAME_FULL;
}

uint32_t ENF_DecodeWireCost(uint32_t frames_per_sec, uint8_t compactable)
{
    uint32_t width = compactable ? (uint32_t)ENF_DEC_FRAME_COMPACT
                                 : (uint32_t)ENF_DEC_FRAME_FULL;
    if (frames_per_sec > 0xFFFFFFFFu / width) {
        return 0xFFFFFFFFu;
    }
    return frames_per_sec * width;
}
