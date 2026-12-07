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

#if ENF_DECODE_O3 && (defined(__GNUC__) || defined(__clang__))
/* Scoped on purpose: popped at the end of the file, so no other
 * translation unit inherits an optimisation level it was not
 * validated at. */
#pragma GCC push_options
#pragma GCC optimize ("O3")
#endif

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

void ENF_DecodeNotifyGap(ENF_DecodeCtx *ctx, uint32_t dropped_samples)
{
    uint8_t i;
    if (ctx == NULL || dropped_samples == 0u) {
        return;
    }
    ctx->index += (uint64_t)dropped_samples;
    /* ctx->dropped counts CUMULATIVE GAP SAMPLES (not frames) — the pinned
     * FW-04/FW-11 contract. The frame-drop census lives at the command
     * layer (dev->decode_dropped); the raw-gap census here is exposed
     * separately as dev->decode_gap_samples and DECODE_STATS. The two
     * units never share one counter at any layer. */
    ctx->dropped += dropped_samples;
    ctx->overrun_pending = 1u;
    ctx->have_last = 0u;
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        ENF_DecodeConfig saved_cfg = ctx->slots[i].cfg;
        memset(&ctx->slots[i], 0, sizeof(ctx->slots[i]));
        ctx->slots[i].cfg = saved_cfg;
        /* Re-arm the DERIVED state (active, cell_q16, vote_span) for slots
         * that were decoding. A bare memset leaves cell_q16 == 0, and the
         * NEC (and UART) walkers then divide by a zero cell (SIGFPE) or go
         * silent until the host reconfigures — both silent failures, both
         * worse than the gap itself. Configure re-validates the saved
         * config, so a slot that is no longer legal fails closed instead. */
        if (saved_cfg.proto != ENF_DEC_PROTO_NONE) {
            (void)ENF_DecodeConfigure(ctx, &saved_cfg);
        }
    }
}

uint8_t ENF_DecodeConfigure(ENF_DecodeCtx *ctx, const ENF_DecodeConfig *cfg)
{
    ENF_DecodeSlot *s;
    if (ctx == NULL || cfg == NULL || cfg->slot >= ENF_DEC_SLOTS) {
        return ENF_ST_PARAM;
    }
    if (cfg->proto > ENF_DEC_PROTO_MAX) {
        return ENF_ST_PARAM;
    }
    if (cfg->proto != ENF_DEC_PROTO_NONE) {
        /* A width nobody can represent, or a lane the word cannot hold,
         * is refused BY NAME here rather than producing silent zeroes
         * later — the standing rule of this codebase. */
        if (cfg->bits == 0u || cfg->bits > 16u) {
            return ENF_ST_PARAM;
        }
        /* PARALLEL has no data lane — it latches a bus from base_lane +
         * lanes. Requiring the unused field (default -1/0xFF) refused
         * every legal parallel configuration. */
        if (cfg->proto != ENF_DEC_PROTO_PARALLEL && cfg->data_lane >= 16u) {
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
    /* R605 - the fleet's own refusals, every one of them by name. A
     * clock that is also the data line, a width nobody can hold, a lane
     * off the end of the word: all of them would have produced
     * confident nonsense, so none of them is allowed to start. */
    if (cfg->proto == ENF_DEC_PROTO_I2C || cfg->proto == ENF_DEC_PROTO_PS2
        || cfg->proto == ENF_DEC_PROTO_I2S || cfg->proto == ENF_DEC_PROTO_JTAG
        || cfg->proto == ENF_DEC_PROTO_PARALLEL) {
        if (cfg->clk_lane >= 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->proto != ENF_DEC_PROTO_PARALLEL
            && cfg->clk_lane == cfg->data_lane) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_I2S) {
        if (cfg->ws_lane >= 16u || cfg->ws_lane == cfg->clk_lane
            || cfg->ws_lane == cfg->data_lane) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_JTAG) {
        if (cfg->tdo_lane != LANE_NONE && cfg->tdo_lane >= 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->tms_lane != LANE_NONE && cfg->tms_lane >= 16u) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_PARALLEL) {
        /* The strobe cannot be one of the data lines it latches, and a
         * bus wider than the word is a bus that cannot be read. */
        if (cfg->lanes == 0u || cfg->lanes > 16u
            || (uint16_t)cfg->base_lane + (uint16_t)cfg->lanes > 16u) {
            return ENF_ST_PARAM;
        }
        if (cfg->clk_lane >= cfg->base_lane
            && cfg->clk_lane < (uint8_t)(cfg->base_lane + cfg->lanes)) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_ONEWIRE) {
        /* A reset threshold that is not longer than a bit slot cannot
         * tell a reset from a write-0, and would report both wrongly. */
        if (cfg->reset_q16 <= cfg->cell_q16) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_MANCHESTER
        || cfg->proto == ENF_DEC_PROTO_ONEWIRE
        || cfg->proto == ENF_DEC_PROTO_NEC) {
        /* These three have no clock line at all, so the configured cell
         * IS their clock. Under three samples a cell there is nothing
         * to recover and the host is told to raise the rate. */
        uint64_t cell64 = cfg->cell_q16 != 0u ? (uint64_t)cfg->cell_q16
            : (uint64_t)cfg->samples_per_bit * ENF_DEC_Q16;
        uint32_t cell = (uint32_t)(cell64 > 0xFFFFFFFFull ? 0xFFFFFFFFu : cell64);
        if (cell < ENF_DEC_CELL_MIN_Q16) {
            return ENF_ST_PARAM;
        }
    }
    if (cfg->proto == ENF_DEC_PROTO_UART) {
        /* Three samples a bit is the floor at which a centre sample is
         * meaningfully inside its own cell. Below that the host must
         * raise the capture rate, and is told so instead of being given
         * confident nonsense. */
        uint64_t cell64 = cfg->cell_q16 != 0u ? (uint64_t)cfg->cell_q16
            : (uint64_t)cfg->samples_per_bit * ENF_DEC_Q16;
        uint32_t cell = (uint32_t)(cell64 > 0xFFFFFFFFull ? 0xFFFFFFFFu : cell64);
        if (cell < ENF_DEC_CELL_MIN_Q16) {
            return ENF_ST_PARAM;
        }
    }
    s = &ctx->slots[cfg->slot];
    memset(s, 0, sizeof(*s));
    s->cfg = *cfg;
    s->cfg.slot = cfg->slot;
    /* F-17: cache the slot's lane mask at configure time, so the tally can
     * compare only the lanes this slot watches. The tally used to test the
     * whole 16-bit word, which let unrelated lane noise reset the idle
     * clock and mask a slot that had actually stopped moving. */
    {
        uint16_t m = 0u;
        uint8_t p2;
        for (p2 = 0u; p2 < cfg->bits; p2++) m |= (uint16_t)(1u << ((cfg->data_lane + p2) & 0x0Fu));
        if (cfg->proto == ENF_DEC_PROTO_UART || cfg->proto == ENF_DEC_PROTO_MANCHESTER
            || cfg->proto == ENF_DEC_PROTO_ONEWIRE || cfg->proto == ENF_DEC_PROTO_NEC) {
            m = (uint16_t)(1u << (cfg->data_lane & 0x0Fu));
        } else if (cfg->proto == ENF_DEC_PROTO_PS2
                   || cfg->proto == ENF_DEC_PROTO_I2C) {
            m = (uint16_t)(1u << (cfg->clk_lane & 0x0Fu))
              | (uint16_t)(1u << (cfg->data_lane & 0x0Fu));
        } else if (cfg->proto == ENF_DEC_PROTO_I2S) {
            m = (uint16_t)(1u << (cfg->clk_lane & 0x0Fu))
              | (uint16_t)(1u << (cfg->data_lane & 0x0Fu))
              | (uint16_t)(1u << (cfg->ws_lane & 0x0Fu));
        } else if (cfg->proto == ENF_DEC_PROTO_JTAG) {
            m = (uint16_t)(1u << (cfg->clk_lane & 0x0Fu))
              | (uint16_t)(1u << (cfg->data_lane & 0x0Fu));
            if (cfg->tdo_lane != LANE_NONE) m |= (uint16_t)(1u << (cfg->tdo_lane & 0x0Fu));
            if (cfg->tms_lane != LANE_NONE) m |= (uint16_t)(1u << (cfg->tms_lane & 0x0Fu));
        } else if (cfg->proto == ENF_DEC_PROTO_SPI) {
            m = (uint16_t)(1u << (cfg->clk_lane & 0x0Fu)) | (uint16_t)(1u << (cfg->data_lane & 0x0Fu));
            if (cfg->miso_lane != LANE_NONE) m |= (uint16_t)(1u << (cfg->miso_lane & 0x0Fu));
            if (cfg->cs_lane != LANE_NONE) m |= (uint16_t)(1u << (cfg->cs_lane & 0x0Fu));
        } else if (cfg->proto == ENF_DEC_PROTO_PARALLEL) {
            uint8_t l;
            m = (uint16_t)(1u << (cfg->clk_lane & 0x0Fu));
            for (l = 0u; l < cfg->lanes && (uint16_t)(cfg->base_lane + l) < 16u; l++)
                m |= (uint16_t)(1u << ((cfg->base_lane + l) & 0x0Fu));
        }
        s->lane_mask = m;
    }
    /* R605 - resolve the bit cell ONCE, here, so no engine ever has to
     * ask which of the two fields the host filled in. A zero Q16 cell
     * means "take the whole-sample field", which is what every R604
     * configuration still says, so they all keep meaning what they meant. */
    /* Resolve the cell in 64-bit: samples_per_bit can be as large as
     * ~65535 and the q16 product is ~4.29e9 — at the uint32 edge. Compute
     * wide and clamp instead of wrapping to 0 (which would enable the
     * decoder on a zero cell and SIGFPE inside the UART/NEC walkers). */
    if (cfg->cell_q16 != 0u) {
        s->cell_q16 = cfg->cell_q16;
    } else {
        uint64_t cell = (uint64_t)cfg->samples_per_bit * ENF_DEC_Q16;
        s->cell_q16 = (uint32_t)(cell > 0xFFFFFFFFull ? 0xFFFFFFFFu : cell);
    }
    /* R656 - resolve the vote span ONCE, here, for the one family whose
     * PC twin votes. The clocked engines (SPI, I2C, PS/2, I2S, JTAG,
     * parallel) sample on an OBSERVED edge and their PC twins do not
     * vote either, so giving them a window would CREATE a divergence
     * rather than close one. Only UartBytes.cs votes on the PC, and
     * UART is the only engine that gets a window here. */
    s->vote_span = (cfg->proto == ENF_DEC_PROTO_UART)
                 ? ENF_DEC_VOTE_SPAN(s->cell_q16) : 0u;
    s->active = (uint8_t)(cfg->proto != ENF_DEC_PROTO_NONE);
    return ENF_ST_OK;
}

/* R656 - what this slot actually resolved, so nobody has to assume. */
uint8_t ENF_DecodeVoteSpan(const ENF_DecodeCtx *ctx, uint8_t slot)
{
    if (ctx == NULL || slot >= ENF_DEC_SLOTS) {
        return 0u;
    }
    return ctx->slots[slot].vote_span;
}

uint8_t ENF_DecodeVoteParity(const ENF_DecodeCtx *ctx, uint8_t slot)
{
    const ENF_DecodeSlot *s;
    uint32_t want;
    if (ctx == NULL || slot >= ENF_DEC_SLOTS) {
        return 0u;
    }
    s = &ctx->slots[slot];
    if (!s->active) {
        return 0u;
    }
    if (s->cfg.proto != ENF_DEC_PROTO_UART) {
        /* Neither side votes: identical sampling, and saying so is not a
         * boast - it is the reason these engines never disagreed. */
        return 1u;
    }
    want = s->cell_q16 / 4u / ENF_DEC_Q16;   /* the PC's floor(spb/4) */
    return (uint8_t)(want == (uint32_t)s->vote_span);
}

/* ---- SPI --------------------------------------------------------------
 * The sampling edge is the classic table:
 *   CPHA=0 -> sample on the FIRST edge of the cell  (rising when CPOL=0)
 *   CPHA=1 -> sample on the SECOND edge             (falling when CPOL=0)
 * The decoder follows the OBSERVED clock, so a bus running faster or
 * slower than the user typed still decodes correctly — the configured
 * frequency is only ever used to DRAW a reconstructed clock. */
/* R606: SPI is the one engine that can publish TWO frames at a word
 * boundary - MOSI and MISO - so it takes the scratch ARRAY, like jtag.
 *
 * It did not, until the owner ran the self-test. Both this function and
 * its C# twin shifted eight bits into shift_miso and then dropped them
 * on the floor. It hid because every SPI fixture in this battery sets
 * miso_lane = LANE_NONE; a direction nobody reads looks exactly like a
 * direction nobody uses. The C# battery's full-duplex fixture is what
 * finally said so. */
static uint8_t spi_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *scratch, uint8_t cap)
{
    ENF_DecodeFrame *out = &scratch[0];
    uint8_t n = 0u;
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
            n = 1u;
            if (c->miso_lane != LANE_NONE && cap >= 2u) {
                scratch[1] = scratch[0];
                scratch[1].kind = ENF_DEC_KIND_MISO;
                scratch[1].value = s->shift_miso;
                n = 2u;
            }
        }
        s->bit_count = 0u;
        s->shift_mosi = 0u;
        s->shift_miso = 0u;
        s->in_word = 0u;
    }
    s->prev_cs = selected;
    if (!selected) {
        s->prev_clk = clk;
        return n;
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
        return n;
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
        return n;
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
        n = 1u;
        /* R606: the other direction of the same word. Same start, same
         * duration - they are one transaction, read on two wires. */
        if (c->miso_lane != LANE_NONE && cap >= 2u) {
            scratch[1] = scratch[0];
            scratch[1].kind = ENF_DEC_KIND_MISO;
            scratch[1].value = s->shift_miso;
            n = 2u;
        }
    }
    s->bit_count = 0u;
    (void)emitted;
    return n;
}

/* ---- UART -------------------------------------------------------------
 * There is no clock line, so the configured bit cell IS the clock, and
 * every bit is read at the CENTRE of its cell. A stop bit that is not
 * high raises the framing flag; the byte still travels, because the
 * user's whole reason for watching is to see the broken one. */
static uint8_t uart_feed_step(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s,
                              uint16_t word, ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t rx = lane_of(word, c->data_lane);
    uint8_t emitted = 0u;

    if (!s->have_prev) {
        s->prev_data = rx;
        s->have_prev = 1u;
        return 0u;
    }
    /* R656 - CONSUME THE WHOLE FRAME, as the PC does:
     *
     *     UartBytes.cs : s = floor(frameEnd)   // frameEnd = start +
     *                    (1 + dataBits + parity + stopBits) * spb
     *
     * R605 returned to idle at the stop bit's centre, half a cell before
     * the frame actually ends, and armed on any falling edge after that.
     * The PC is blind over the same stretch because it has skipped past
     * it. Measured: a single flipped sample in that half-cell window at
     * a byte boundary was the LAST residual between the two engines -
     * 2 of 3959 flips at 9600 baud - and there the BOARD was right and
     * the PC wrong. Parity is not "the board obeys the PC": it is one
     * law. This is the half-cell that makes it one. */
    if (s->rx_state == 2u) {
        s->rx_at++;
        s->rx_at_q16 += ENF_DEC_Q16;
        if (s->rx_at < s->rx_frame_end) {
            s->prev_data = rx;
            return 0u;
        }
        /* The hold ends ON this sample, and the PC can see a start edge
         * exactly here (it resumes its scan AT floor(frameEnd)). So fall
         * through to the idle test with prev_data still holding the
         * previous level - returning here instead would swallow the edge
         * of every back-to-back byte. */
        s->rx_state = 0u;
    }
    if (s->rx_state == 0u) {
        if (s->prev_data && !rx) {           /* the start bit's falling edge */
            s->rx_state = 1u;
            s->rx_start = ctx->index;
            s->rx_at = 0u;
            s->rx_bits = 0u;
            s->rx_value = 0u;
            /* R605 D6 - the centre of data bit 0 is 1.5 cells after the
             * edge, and that 1.5 is computed in 16.16 because the cell
             * is almost never a whole number of samples. At 1 MS/s and
             * 115200 baud the truncated version walked 0.74 of a CELL
             * off by the stop bit and read bit 6 in bit 7's place. */
            s->rx_at_q16 = 0u;
            s->rx_next_q16 = s->cell_q16 + (s->cell_q16 >> 1);
            s->vote_open = 0u;      /* R656: no window carries across frames */
            s->vote_ones = 0u;
            s->vote_total = 0u;
            /* R656: one start bit + the data bits + one stop bit, the
             * same product the PC's frameEnd is built from. */
            s->rx_frame_end = (uint32_t)(((uint64_t)s->cell_q16
                                          * (uint64_t)(2u + c->bits))
                                         / ENF_DEC_Q16);
        }
        s->prev_data = rx;
        return 0u;
    }
    s->prev_data = rx;
    s->rx_at++;
    s->rx_at_q16 += ENF_DEC_Q16;

    /* R656 - REVALIDATE THE START BIT, which the PC has always done and
     * the board never did:
     *
     *     UartBytes.cs : "Centre of the start bit; if it is high this
     *                     was a glitch."
     *
     * R605 armed on the falling edge alone and was then committed to a
     * whole byte. Measured: flipping ONE sample anywhere in the idle run
     * before a frame made the board emit a complete, confident, entirely
     * fabricated byte - 30 of 330 single-sample flips on a three-byte
     * waveform - while the PC discarded every one of them. A decoder
     * that invents data on a quiet line is worse than a noisy one.
     *
     * The level is read RAW here, not voted, because that is what the PC
     * reads: the question is "was there an edge at all", not "what value
     * does this cell carry". */
    {
        uint32_t half = (s->cell_q16 / 2u + (ENF_DEC_Q16 / 2u)) / ENF_DEC_Q16;
        if (s->rx_at == half && rx) {
            s->rx_state = 0u;
            s->vote_open = 0u;
            return 0u;
        }
    }

    /* R656 - the majority vote, the PC's law on a streaming engine.
     *
     * With no window (vote_span == 0) this is byte-for-byte R605's
     * single sample at the centre, so every configuration that cannot
     * afford a vote behaves exactly as it shipped.
     *
     * With a window the bit is NOT decided at the centre: the count
     * opens vote_span samples early and the decision is taken when it
     * closes, vote_span samples late. No history buffer - a streaming
     * engine knows where the next centre IS, so it can start counting
     * before reaching it. The window is clamped to the cell so two
     * neighbouring bits can never count the same sample. */
    {
        /* R656 - the sampling INSTANT, as an integer sample offset from
         * the start edge, computed the way the PC computes it:
         *
         *     UartBytes.cs : floor(start + (1.5 + k) * spb + 0.5)
         *
         * R605 fired on the first sample at or past the centre, which is
         * ceil(), not floor(x + 0.5). The two engines therefore picked
         * sample offsets up to one apart on the SAME waveform - harmless
         * on a clean line, which is why it survived, and a different
         * answer the moment anything lands on the odd sample. The board
         * now rounds, like the PC, so the instant itself matches before
         * any vote is counted. */
        uint64_t centre64 = (s->rx_next_q16 + (ENF_DEC_Q16 / 2u)) / ENF_DEC_Q16;
        uint32_t centre = (uint32_t)centre64;
        uint32_t span = (uint32_t)s->vote_span;

        if (span == 0u) {
            if (s->rx_at < centre) {
                return 0u;
            }
        } else {
            uint32_t open_at = centre > span ? centre - span : 1u;
            uint32_t shut_at = centre + span;
            if (s->rx_at < open_at) {
                return 0u;
            }
            if (s->rx_at <= shut_at) {
                if (!s->vote_open) {
                    s->vote_open = 1u;
                    s->vote_ones = 0u;
                    s->vote_total = 0u;
                }
                /* vote_total cannot overflow a uint8: the span is capped
                 * at ENF_DEC_VOTE_MAX, so the widest window is 65. */
                s->vote_ones = (uint8_t)(s->vote_ones + (rx ? 1u : 0u));
                s->vote_total = (uint8_t)(s->vote_total + 1u);
                if (s->rx_at < shut_at) {
                    return 0u;          /* still inside the window */
                }
            }
            /* the window has closed: the majority IS the bit */
            if (s->vote_total != 0u) {
                rx = (uint8_t)((uint32_t)s->vote_ones * 2u
                               > (uint32_t)s->vote_total);
            }
            s->vote_open = 0u;
        }
    }

    if (s->rx_bits < c->bits) {
        s->rx_value = (uint16_t)(s->rx_value | ((uint16_t)rx << s->rx_bits));
        s->rx_bits = (uint8_t)(s->rx_bits + 1u);
        s->rx_next_q16 += s->cell_q16;
        return 0u;
    }
    /* the stop bit has been read (voted, when there is a window) */
    if (out != NULL) {
        /* R656 - the span is measured to the stop bit's CENTRE, not to
         * whatever sample the vote happened to close on. Without this a
         * voted byte would report a duration vote_span samples longer
         * than the same byte read without a vote, and the wire would
         * show the window instead of the signal. */
        uint64_t centre = s->rx_start
            + (s->rx_next_q16 + (ENF_DEC_Q16 / 2u)) / ENF_DEC_Q16;
        uint64_t span = (centre >= s->rx_start ? centre - s->rx_start : 0u) + 1u;
        if (centre > ctx->index) {
            span = ctx->index - s->rx_start + 1u;
        }
        out->start = s->rx_start;
        out->duration = (uint16_t)(span > 0xFFFFu ? 0xFFFFu : span);
        out->slot = c->slot;
        out->kind = ENF_DEC_KIND_DATA;
        out->value = s->rx_value;
        out->flags = (uint16_t)(rx ? 0u : ENF_DEC_FLAG_FRAMING);
        emitted = 1u;
    }
    /* R656: hold until the frame's nominal end instead of re-arming at
     * the stop bit's centre. */
    s->rx_state = (uint8_t)(s->rx_at >= s->rx_frame_end ? 0u : 2u);
    return emitted;
}

/* =====================================================================
 * R605 - the rest of the fleet.
 *
 * Eight engines join SPI and UART. Each one is written to the same two
 * rules, because those rules are what make the board trustworthy:
 *
 *   1. A frame is keyed on the ABSOLUTE sample it happened at, so a
 *      decoded row and a drawn waveform always line up.
 *   2. Something broken is FLAGGED and delivered, never dropped. A
 *      NACKed byte, a bad parity bit and a clipped duration are the
 *      things he is watching for; a decoder that hides them is worse
 *      than no decoder.
 *
 * All eight are edge-driven, which is what earns them the run fast
 * path at the bottom of this file.
 * ===================================================================== */

/* R605 D7 - saturate AND say so. R604 clipped in silence, which turned
 * a 300,000-sample transaction into a confident "65535". */
static uint16_t clip_dur(uint64_t span, uint16_t *flags)
{
    if (span > 0xFFFFu) {
        *flags = (uint16_t)(*flags | ENF_DEC_FLAG_LONG);
        return 0xFFFFu;
    }
    return (uint16_t)span;
}

static void frame_out(ENF_DecodeFrame *out, uint64_t start, uint64_t span,
                      uint8_t slot, uint8_t kind, uint16_t value, uint16_t flags)
{
    out->start = start;
    out->duration = clip_dur(span, &flags);
    out->slot = slot;
    out->kind = kind;
    out->value = value;
    out->flags = flags;
}


/* R662 (B-3) - THE FAST PATH IS NOT FREE FOR AN ENGINE THAT WALKS TIME.
 *
 * ENF_DecodeFeedRun exists so a compacted capture can skip a thousand
 * identical idle samples in one call, and the run contract is that the
 * frames come out the same either way. Every edge-driven engine keeps
 * that for nothing, because a run of identical samples contains no
 * edge. UART is not edge-driven once it is armed: it WALKS, counting
 * samples to each bit centre, and those centres fall INSIDE the run.
 * Stepped once per run it advanced one sample instead of sixteen, so
 * it never reached a single bit centre and the fast path produced
 * NO BYTES AT ALL - silently, because an engine that emits nothing
 * looks exactly like a quiet line.
 *
 * It had been that way since the fast path was added, and the test
 * that was supposed to catch it declared it swept "every engine"
 * while listing six of ten. UART was not among them.
 *
 * The fix keeps the saving where the saving actually is. An idle run
 * with no edge at its head still costs one step, which is the long
 * stretch the compaction was built for. A run that arms the engine or
 * lands inside a frame is stepped out sample by sample, because that
 * is what the samples mean. A run cannot produce two frames - a second
 * frame would need a second start edge, and a run has no edges - and
 * the host bench asserts exactly that. */
static uint8_t uart_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                         ENF_DecodeFrame *out)
{
    uint32_t left = ctx->step_run;
    uint8_t rx = lane_of(word, s->cfg.data_lane);
    uint8_t emitted = 0u;
    uint64_t base;

    if (left <= 1u
        || (s->rx_state == 0u && s->have_prev && s->prev_data == rx)) {
        /* one sample, or a run that cannot arm the engine: the whole
         * run is a single no-op and the compaction keeps its value */
        return uart_feed_step(ctx, s, word, out);
    }
    /* THE CLOCK HAS TO MOVE WITH US. ENF_DecodeFeedRun adds `run` to
     * ctx->index AFTER the slot has stepped, which is right for every
     * engine that only reacts to the head of the run. This engine
     * emits from inside the run and stamps the frame with ctx->index
     * (rx_start, and the span measured against it), so a byte found at
     * sample 40 of a 64-sample run would otherwise be labelled with
     * the run's first index. The frames would carry the right values
     * and the wrong times - and r605_same compares start and duration,
     * which is how that showed up. We walk the clock ourselves and
     * hand it back untouched, because the caller still owns the += run. */
    base = ctx->index;
    while (left-- > 0u) {
        ENF_DecodeFrame spare;
        uint8_t got = uart_feed_step(ctx, s, word,
                                     emitted ? &spare : out);
        if (got != 0u) {
            emitted = 1u;
        }
        ctx->index++;
    }
    ctx->index = base;
    return emitted;
}

/* ---- I2C --------------------------------------------------------------
 * START is SDA falling while SCL is high, STOP is SDA rising while SCL
 * is high, and bits ride SCL's high phase. The ninth bit is the ACK:
 * a NACK is a FLAG on the byte it belongs to, so the address that was
 * never answered is still on screen.
 *
 * R662 (B-3) - WHAT "WHILE SCL IS HIGH" HAD TO BECOME.
 *
 * The bus says a condition is SDA moving while the clock is HELD. This
 * engine used to test "SCL high in both samples", which is also true of
 * every data bit whose level settles one sample after the clock rises.
 * At a marginal sample rate that is not an edge case: at 4 samples per
 * SCL period one sample is 25% of it, while I2C Fast mode only promises
 * 100 ns of data setup inside a 2500 ns period, so the grid routinely
 * lands the two edges on adjacent samples. Measured on this engine, ONE
 * sample of settling lag turned 59 of 60 random transactions into a
 * storm of fake START/STOPs and left 59 of 60 captures with NOT ONE
 * BYTE in them.
 *
 * Two changes, both strictly causal - no lookahead, no buffer:
 *
 *   1. A CONDITION NEEDS A MARGIN, AND THE CLOCK SETS IT. A real
 *      condition's SDA change sits a half-phase into a held-high clock;
 *      a settling data bit sits at the very start of one. The engine
 *      measures the last completed high phase and requires a condition
 *      to be at least half of it into the current high run, never less
 *      than two samples. The protocol carries its own scale - the same
 *      argument as the LIN autobaud in R656.
 *
 *   2. THE BIT IS THE SETTLED LEVEL, NOT THE LEVEL AT THE EDGE. The bit
 *      window OPENS on the rising edge and CLOSES when the clock falls;
 *      whatever SDA last showed inside it is the bit. That is what a
 *      receiver latches, and it costs one byte of state instead of the
 *      two-sample lookahead the PC's version uses.
 *
 * The declared limit: the margin can never be smaller than two samples,
 * so a capture with fewer than about three samples of SCL-high per
 * phase cannot separate the two readings at all. That is stated rather
 * than tuned away, and the host bench measures where it starts. */
static uint8_t i2c_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t scl = lane_of(word, c->clk_lane);
    uint8_t sda = lane_of(word, c->data_lane);
    uint8_t emitted = 0u;

    if (!s->have_prev) {
        s->p_a = scl; s->p_b = sda; s->have_prev = 1u;
        /* the priming step stands for the WHOLE run, not one sample -
         * feeding 0x3 eight times and feeding it once with run=8 have
         * to leave the clock-pause counter in the same place */
        s->scl_run = (uint16_t)(scl ? (ctx->step_run > 0xFFFFu
                                       ? 0xFFFFu : ctx->step_run) : 0u);
        return 0u;
    }

    if (scl && s->p_a) {
        /* --- held high: a transition here MAY be a condition -------- */
        uint16_t margin = (uint16_t)(s->scl_hi_len / 2u);
        if (margin < 2u) {
            margin = 2u;
        }
        if (s->scl_run >= margin && s->p_b != sda) {
            if (s->p_b && !sda) {
                frame_out(out, ctx->index, 1u, c->slot,
                          ENF_DEC_KIND_START, 0u, 0u);
                emitted = 1u;
                s->started = 1u; s->bit_count = 0u; s->shift_mosi = 0u;
                s->first_byte = 1u; s->word_start = ctx->index;
            } else {
                frame_out(out, ctx->index, 1u, c->slot,
                          ENF_DEC_KIND_STOP, 0u, 0u);
                emitted = 1u;
                s->started = 0u; s->bit_count = 0u;
            }
            s->bit_pend = 0u;          /* the pending bit was never one */
        } else if (s->bit_pend) {
            s->bit_val = sda;          /* still settling - take the last */
        }
    } else if (scl && !s->p_a) {
        /* --- rising edge: OPEN the bit window ----------------------- */
        if (s->started) {
            if (s->bit_count == 0u) {
                s->word_start = ctx->index;
            }
            s->bit_pend = 1u;
            s->bit_val = sda;
        }
    } else if (!scl && s->p_a) {
        /* --- falling edge: CLOSE it; the settled level is the bit --- */
        s->scl_hi_len = s->scl_run;
        if (s->started && s->bit_pend) {
            if (s->bit_count < 8u) {
                s->shift_mosi = (uint16_t)(((s->shift_mosi << 1)
                                            | s->bit_val) & 0xFFu);
                s->bit_count = (uint8_t)(s->bit_count + 1u);
            } else {
                uint16_t flags = (uint16_t)(s->bit_val ? ENF_DEC_FLAG_NACK
                                                       : 0u);
                uint8_t kind = (uint8_t)(s->first_byte ? ENF_DEC_KIND_ADDR
                                                       : ENF_DEC_KIND_DATA);
                frame_out(out, s->word_start,
                          ctx->index - s->word_start + 1u,
                          c->slot, kind, s->shift_mosi, flags);
                emitted = 1u;
                s->first_byte = 0u;
                s->bit_count = 0u; s->shift_mosi = 0u;
            }
        }
        s->bit_pend = 0u;
    }

    if (!scl) {
        s->scl_run = 0u;
    } else {
        uint32_t grown = (uint32_t)s->scl_run + ctx->step_run;
        s->scl_run = (uint16_t)(grown > 0xFFFFu ? 0xFFFFu : grown);
    }
    s->p_a = scl; s->p_b = sda;
    return emitted;
}

/* ---- PS/2 -------------------------------------------------------------
 * Eleven bits on the clock's FALLING edge: start(0), D0..D7 LSB first,
 * ODD parity, stop(1). A wrong parity bit flags the byte and still
 * delivers it. */
static uint8_t ps2_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t clk = lane_of(word, c->clk_lane);
    uint8_t dat = lane_of(word, c->data_lane);
    uint8_t falling;

    if (!s->have_prev) {
        s->p_a = clk; s->have_prev = 1u;
        return 0u;
    }
    falling = (uint8_t)(s->p_a && !clk);
    s->p_a = clk;
    if (!falling) {
        return 0u;
    }
    if (s->bit_count == 0u) {
        if (dat) {
            return 0u;                 /* not a start bit - stay idle */
        }
        s->word_start = ctx->index;
        s->shift_mosi = 0u;
        s->rx_bits = 0u;               /* the running 1-count */
        s->bit_count = 1u;
        return 0u;
    }
    if (s->bit_count <= 8u) {
        if (dat) {
            s->shift_mosi = (uint16_t)(s->shift_mosi | (1u << (s->bit_count - 1u)));
            s->rx_bits = (uint8_t)(s->rx_bits + 1u);
        }
        s->bit_count = (uint8_t)(s->bit_count + 1u);
        return 0u;
    }
    if (s->bit_count == 9u) {
        s->pend_flags = (uint8_t)((((uint8_t)(s->rx_bits + dat) & 1u) == 1u)
                                  ? 0u : ENF_DEC_FLAG_PARITY);
        s->bit_count = 10u;
        return 0u;
    }
    {
        uint16_t flags = (uint16_t)(s->pend_flags
                                    | (uint16_t)(dat ? 0u : ENF_DEC_FLAG_FRAMING));
        frame_out(out, s->word_start, ctx->index - s->word_start + 1u,
                  c->slot, ENF_DEC_KIND_DATA, s->shift_mosi, flags);
    }
    s->bit_count = 0u;
    return 1u;
}

/* ---- Parallel bus -----------------------------------------------------
 * `lanes` data lines latched on one strobe edge. The cheapest engine
 * here and the one with the best ratio: N lanes become one value. */
static uint8_t par_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t clk = lane_of(word, c->clk_lane);
    uint8_t edge;
    uint16_t value;

    if (!s->have_prev) {
        s->p_a = clk; s->have_prev = 1u;
        return 0u;
    }
    edge = (uint8_t)(c->rising ? (!s->p_a && clk) : (s->p_a && !clk));
    s->p_a = clk;
    if (!edge) {
        return 0u;
    }
    value = (uint16_t)((word >> c->base_lane)
                       & (uint16_t)((1u << c->lanes) - 1u));
    frame_out(out, ctx->index, 1u, c->slot, ENF_DEC_KIND_DATA, value, 0u);
    return 1u;
}

/* ---- I2S --------------------------------------------------------------
 * SCK/WS/SD. A WS transition starts the other channel's sample; bits
 * arrive MSB first on SCK's rising edge. */
static uint8_t i2s_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t sck = lane_of(word, c->clk_lane);
    uint8_t ws  = lane_of(word, c->ws_lane);
    uint8_t sd  = lane_of(word, c->data_lane);
    uint8_t rising;

    if (!s->have_prev) {
        s->p_a = sck; s->p_b = ws; s->have_prev = 1u;
        return 0u;
    }
    if (ws != s->p_b) {
        s->bit_count = 0u; s->shift_mosi = 0u;
        s->chan = ws;
        s->word_start = ctx->index;
        /* R660: in Philips I2S the WS change precedes the MSB by one
         * clock, so the next rise is a DELAY SLOT and carries no data.
         * Left-justified has no such slot. */
        s->i2s_skip = c->i2s_philips;
        /* R660: and the FIRST observed WS transition is what establishes
         * where a word begins. Before it the engine was accumulating
         * from whatever sample the capture happened to start on and
         * publishing the result as a word -- a value whose boundary was
         * never observed. The PC refuses to guess it; so does this now. */
        s->i2s_armed = 1u;
    }
    s->p_b = ws;
    rising = (uint8_t)(!s->p_a && sck);
    s->p_a = sck;
    if (!rising || !s->i2s_armed || s->bit_count >= c->bits) {
        return 0u;
    }
    if (s->i2s_skip) {
        s->i2s_skip = 0u;
        s->word_start = ctx->index;
        return 0u;
    }
    s->shift_mosi = (uint16_t)((s->shift_mosi << 1) | sd);
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < c->bits) {
        return 0u;
    }
    frame_out(out, s->word_start, ctx->index - s->word_start + 1u, c->slot,
              (uint8_t)(s->chan ? ENF_DEC_KIND_RIGHT : ENF_DEC_KIND_LEFT),
              s->shift_mosi, 0u);
    return 1u;
}

/* ---- JTAG -------------------------------------------------------------
 * The TAP state machine is the host's business. The board does the
 * cheap, high-rate half: shift TDI and TDO on TCK's rising edge and
 * hand up a labelled pair every `bits`. Two frames at once, so this is
 * the one engine that can need two output slots. */
static uint8_t jtag_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                         ENF_DecodeFrame *out, uint8_t cap)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t tck = lane_of(word, c->clk_lane);
    uint8_t rising;
    uint64_t span;

    if (!s->have_prev) {
        s->p_a = tck; s->have_prev = 1u;
        return 0u;
    }
    rising = (uint8_t)(!s->p_a && tck);
    s->p_a = tck;
    if (!rising) {
        return 0u;
    }
    if (s->bit_count == 0u) {
        s->word_start = ctx->index;
        s->shift_mosi = 0u; s->shift_b = 0u;
    }
    s->shift_mosi = (uint16_t)(s->shift_mosi
                               | ((uint16_t)lane_of(word, c->data_lane) << s->bit_count));
    s->shift_b = (uint16_t)(s->shift_b
                            | ((uint16_t)lane_of(word, c->tdo_lane) << s->bit_count));
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < c->bits) {
        return 0u;
    }
    s->bit_count = 0u;
    if (cap < 2u) {
        return 0u;        /* the caller counts this as a drop, as it must */
    }
    span = ctx->index - s->word_start + 1u;
    frame_out(&out[0], s->word_start, span, c->slot, ENF_DEC_KIND_TDI, s->shift_mosi, 0u);
    frame_out(&out[1], s->word_start, span, c->slot, ENF_DEC_KIND_TDO, s->shift_b, 0u);
    return 2u;
}

/* ---- Manchester -------------------------------------------------------
 * One line, no clock anywhere. The MID-BIT transition IS the data
 * (IEEE 802.3: a rising mid-bit is 0). A transition less than three
 * quarters of a cell after the last MID-BIT is a boundary and carries
 * nothing - and, critically, it must NOT become the reference for the
 * next one. The first version of this engine let it, and silently lost
 * every other bit. */
static uint8_t manch_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                          ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t v = lane_of(word, c->data_lane);
    uint8_t rising;
    uint8_t b;
    uint32_t cell = s->cell_q16;         /* the resolved cell, Q16 */

    if (!s->have_prev) {
        s->p_a = v; s->have_prev = 1u; s->mid_at = ctx->index;
        return 0u;
    }
    if (v == s->p_a) {
        return 0u;
    }
    rising = (uint8_t)(!s->p_a && v);
    s->p_a = v;
    if (!s->locked) {
        s->locked = 1u;
        s->mid_at = ctx->index;
        s->bit_count = 0u; s->shift_mosi = 0u; s->word_start = ctx->index;
    } else {
        uint64_t gap = ctx->index - s->mid_at;
        if (gap * ENF_DEC_Q16 < (uint64_t)((cell / 4u) * 3u)) {
            return 0u;                   /* boundary: no data, no reference */
        }
        s->mid_at = ctx->index;
    }
    /* R661: THE TWO NAMES WERE SWAPPED. IEEE 802.3 (and IEEE 802.4)
     * define a logic 0 as a HIGH-to-LOW mid-bit transition and a logic 1
     * as LOW-to-HIGH; G.E. Thomas' 1949 original is the reverse. This
     * engine, the PC's ManchesterDecoder and the PC's own test-vector
     * generator all had it the other way round - consistently, which is
     * exactly why no round trip ever caught it: generator and decoder
     * agreed while both were mislabelled. An archived report vector had
     * flagged the disagreement and it was recorded as "a naming dispute"
     * rather than adjudicated. It is not a dispute: a user who picks
     * IEEE 802.3 to read an Ethernet-style link was getting EVERY BIT
     * INVERTED. */
    b = (uint8_t)(c->ieee ? (rising ? 1u : 0u) : (rising ? 0u : 1u));
    if (s->bit_count == 0u) {
        s->word_start = ctx->index;
    }
    s->shift_mosi = (uint16_t)(s->shift_mosi
                               | ((uint16_t)b << (c->bits - 1u - s->bit_count)));
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < c->bits) {
        return 0u;
    }
    frame_out(out, s->word_start, ctx->index - s->word_start + 1u, c->slot,
              ENF_DEC_KIND_DATA, s->shift_mosi, ENF_DEC_FLAG_SYNC);
    s->bit_count = 0u; s->shift_mosi = 0u;
    return 1u;
}

/* ---- 1-Wire -----------------------------------------------------------
 * One line, pure timing, and no sampling instant at all. The bit is
 * the LOW DURATION measured at the rising edge: write-1 is 6 us,
 * write-0 is 60 us of a 70 us slot. The first version armed a sample
 * 30% into every falling edge - including the reset pulse's own - and
 * shifted a spurious 0 into every byte after a reset. */
static uint8_t ow_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                       ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t v = lane_of(word, c->data_lane);
    uint64_t low;
    uint8_t b;

    if (!s->have_prev) {
        s->p_a = v; s->have_prev = 1u;
        return 0u;
    }
    /* F-19: the presence window after a reset is finite. Track how long
     * the bus has sat HIGH since the reset ended; if that exceeds about
     * a quarter of the reset threshold without the slave pulling the
     * line low, the slave is absent - so the next long low (the master's
     * write-0) must NOT be published as PRESENCE. Measured on HIGH time
     * only (not wall-clock from the reset), so a slave answering late
     * but within its spec still gets through. ctx->step_run carries the
     * run length, so the check is exact on the run fast path too. */
    if (s->after_reset && v) {
        s->high_run += ctx->step_run;
        if ((uint64_t)s->high_run * ENF_DEC_Q16 >= (uint64_t)c->reset_q16 / 4u) {
            s->after_reset = 0u;
        }
    } else if (!v) {
        s->high_run = 0u;
    }
    if (s->p_a && !v) {
        s->edge_at = ctx->index;
        s->p_a = v;
        return 0u;
    }
    if (s->p_a || !v) {
        s->p_a = v;
        return 0u;
    }
    low = ctx->index - s->edge_at;
    s->p_a = v;
    if (low * ENF_DEC_Q16 >= (uint64_t)c->reset_q16) {
        frame_out(out, s->edge_at, low, c->slot, ENF_DEC_KIND_RESET, 0u, 0u);
        s->reset_at = ctx->index;
        s->high_run = 0u;
        s->after_reset = 1u; s->bit_count = 0u; s->shift_mosi = 0u;
        return 1u;
    }
    if (s->after_reset && low * ENF_DEC_Q16 >= (uint64_t)(c->reset_q16 / 32u)) {
        frame_out(out, s->edge_at, low, c->slot, ENF_DEC_KIND_PRESENCE, 0u, 0u);
        s->after_reset = 0u;
        return 1u;
    }
    b = (uint8_t)((low * ENF_DEC_Q16) < (uint64_t)((s->cell_q16 / 10u) * 3u) ? 1u : 0u);
    if (s->bit_count == 0u) {
        s->word_start = s->edge_at;
    }
    s->shift_mosi = (uint16_t)(s->shift_mosi | ((uint16_t)b << s->bit_count));
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < 8u) {
        return 0u;
    }
    frame_out(out, s->word_start, ctx->index - s->word_start + 1u, c->slot,
              ENF_DEC_KIND_DATA, s->shift_mosi, 0u);
    s->bit_count = 0u; s->shift_mosi = 0u;
    return 1u;
}

/* ---- NEC IR -----------------------------------------------------------
 * Pulse distance: every burst is one tick, and the GAP after it is the
 * bit - one tick is 0, three is 1. The 9 ms AGC lead-in and its 4.5 ms
 * space are a HEADER; counting that space as a bit cost a spurious
 * leading 1 in the first version. */
static uint8_t nec_feed(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                        ENF_DecodeFrame *out)
{
    const ENF_DecodeConfig *c = &s->cfg;
    uint8_t raw = lane_of(word, c->data_lane);
    uint8_t a = (uint8_t)(c->active_low ? !raw : raw);
    uint64_t span;
    uint8_t was;
    uint32_t ticks;

    if (!s->have_prev) {
        s->p_a = a; s->have_prev = 1u; s->edge_at = ctx->index;
        return 0u;
    }
    if (a == s->p_a) {
        return 0u;
    }
    span = ctx->index - s->edge_at;
    s->edge_at = ctx->index;
    was = s->p_a;
    s->p_a = a;
    if (was) {
        s->header = (uint8_t)(span * ENF_DEC_Q16 >= (uint64_t)s->cell_q16 * 4u);
        return 0u;
    }
    if (s->header) {
        s->header = 0u;
        s->bit_count = 0u; s->shift_mosi = 0u; s->shift_b = 0u;
        return 0u;
    }
    ticks = (uint32_t)((span * ENF_DEC_Q16 + (s->cell_q16 / 2u)) / s->cell_q16);
    if (s->bit_count == 0u) {
        s->word_start = ctx->index;
    }
    if (ticks >= 2u && s->bit_count < 16u) {
        s->shift_mosi = (uint16_t)(s->shift_mosi | (uint16_t)(1u << s->bit_count));
    }
    s->bit_count = (uint8_t)(s->bit_count + 1u);
    if (s->bit_count < 32u) {
        return 0u;
    }
    frame_out(out, s->word_start, ctx->index - s->word_start + 1u, c->slot,
              ENF_DEC_KIND_DATA, s->shift_mosi, 0u);
    s->bit_count = 0u; s->shift_mosi = 0u;
    return 1u;
}

/* One slot, one sample. Writes up to two frames into `scratch` (JTAG
 * reports TDI and TDO together) and returns how many it produced -
 * whether or not the caller has anywhere to put them. */
/* ---- R660 (B26): the idle timeout ------------------------------------
 * "Mid-frame" is not one flag, because the ten engines keep their
 * progress in different places: a UART frame lives in rx_state, a
 * shift-register protocol in bit_count, I2C in started, Manchester in
 * its mid-bit lock, 1-Wire and NEC in a pulse that has begun and not
 * ended. This asks all of them one question.
 *
 * Note what is deliberately NOT here: an idle 1-Wire or NEC line
 * between frames is the protocol working normally, so only a slot
 * that has actually accumulated something can time out. */
static uint8_t slot_mid_frame(const ENF_DecodeSlot *s)
{
    if (s->rx_state != 0u) {
        return 1u;
    }
    if (s->bit_count != 0u) {
        return 1u;
    }
    if (s->in_word != 0u) {
        return 1u;
    }
    if (s->cfg.proto == ENF_DEC_PROTO_I2C && s->started != 0u) {
        return 1u;
    }
    return 0u;
}

/* Throw the partial word away and leave the slot ready for the next
 * real start condition. Everything an engine could be holding is
 * cleared, so nothing from before the gap can leak into after it. */
static void slot_abandon(ENF_DecodeSlot *s)
{
    s->rx_state = 0u;
    s->rx_bits = 0u;
    s->rx_value = 0u;
    s->vote_open = 0u;
    s->vote_ones = 0u;
    s->vote_total = 0u;
    s->bit_count = 0u;
    s->in_word = 0u;
    s->shift_mosi = 0u;
    s->shift_miso = 0u;
    s->shift_b = 0u;
    s->started = 0u;
    s->first_byte = 0u;
    s->locked = 0u;
    s->header = 0u;
    s->after_reset = 0u;
    s->reset_at = 0u;
    s->i2s_skip = 0u;
    s->i2s_armed = 0u;
    s->pend_flags = 0u;
}

ENF_DECODE_HOT static uint8_t slot_step(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint16_t word,
                         ENF_DecodeFrame *scratch)
{
    switch (s->cfg.proto) {
    case ENF_DEC_PROTO_SPI:        return spi_feed(ctx, s, word, scratch, 2u);
    case ENF_DEC_PROTO_UART:       return uart_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_I2C:        return i2c_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_PARALLEL:   return par_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_PS2:        return ps2_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_MANCHESTER: return manch_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_ONEWIRE:    return ow_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_I2S:        return i2s_feed(ctx, s, word, &scratch[0]);
    case ENF_DEC_PROTO_JTAG:       return jtag_feed(ctx, s, word, scratch, 2u);
    case ENF_DEC_PROTO_NEC:        return nec_feed(ctx, s, word, &scratch[0]);
    default:                       return 0u;
    }
}

/* Hand one produced frame to the caller, or count it as lost. This is
 * the R604 drop contract, now in one place so every engine obeys it. */
static void publish(ENF_DecodeCtx *ctx, const ENF_DecodeFrame *f,
                    ENF_DecodeFrame *out, uint8_t cap, uint8_t *n)
{
    ENF_DecodeFrame copy = *f;
    if (out == NULL || *n >= cap) {
        ctx->dropped++;              /* the cumulative census number */
        ctx->overrun_pending = 1u;   /* and the discontinuity to announce */
        return;
    }
    if (ctx->overrun_pending) {
        copy.flags = (uint16_t)(copy.flags | ENF_DEC_FLAG_OVERRUN);
        ctx->overrun_pending = 0u;
    }
    out[*n] = copy;
    ctx->frames++;
    *n = (uint8_t)(*n + 1u);
}

/* R660 (B-8, B25): the per-slot census. `last_word` lets the edge
 * counter see a transition on any lane the slot actually watches -
 * counting every sample would just re-report the sample rate. */
static void decode_tally(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint8_t idx,
                         uint16_t word, const ENF_DecodeFrame *fr, uint8_t got)
{
    ENF_DecodeSlotStats *st = &ctx->stats[idx];
    uint8_t k;
    if (s->seen_word == 0u || ((uint16_t)(s->last_word ^ word) & s->lane_mask) != 0u) {
        st->edges++;
        /* R660 (B26): an edge is activity. Without this the timeout
         * would fire in the middle of a perfectly healthy slow frame,
         * which is worse than not having a timeout at all. */
        s->idle_from = ctx->index;
    }
    s->last_word = word;
    s->seen_word = 1u;
    for (k = 0u; k < got; k++) {
        st->frames++;
        if ((fr[k].flags & (uint16_t)(ENF_DEC_FLAG_FRAMING | ENF_DEC_FLAG_PARITY
                                      | ENF_DEC_FLAG_NACK
                                      | ENF_DEC_FLAG_OVERRUN)) != 0u) {
            st->errors++;
        }
    }
}

/* R660 (B26). The clock here is the slot's own last activity, not the
 * last edge on the bus, because a slot watching lane 3 must not be
 * kept alive by traffic on lane 9. */
static void decode_idle_check(ENF_DecodeCtx *ctx, ENF_DecodeSlot *s, uint8_t idx)
{
    uint64_t gap;
    if (s->cfg.idle_q16 == 0u) {
        return;
    }
    if (!slot_mid_frame(s)) {
        s->idle_from = ctx->index;
        return;
    }
    if (ctx->index <= s->idle_from) {
        return;
    }
    gap = ctx->index - s->idle_from;
    if (gap > 0xFFFFFFFFu / ENF_DEC_Q16
        || (uint32_t)gap * ENF_DEC_Q16 >= s->cfg.idle_q16) {
        slot_abandon(s);
        ctx->stats[idx].timeouts++;
        s->idle_from = ctx->index;
    }
}

ENF_DECODE_HOT uint8_t ENF_DecodeFeed(ENF_DecodeCtx *ctx, uint16_t word,
                       ENF_DecodeFrame *out, uint8_t cap)
{
    uint8_t n = 0u;
    uint8_t i;
    if (ctx == NULL) {
        return 0u;
    }
    ctx->step_run = 1u;
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        ENF_DecodeSlot *s = &ctx->slots[i];
        ENF_DecodeFrame scratch[2];
        uint8_t got;
        uint8_t k;
        if (!s->active) {
            continue;
        }
        /* The decoder ALWAYS gets somewhere to put a frame, even when the
         * caller has no room. That is not waste: a decoder that is only
         * told to decode when there is space cannot know it produced
         * anything, so a lost frame would be invisible - which is exactly
         * the silent-cap disease this project keeps closing. */
        memset(scratch, 0, sizeof(scratch));
        /* R660 (B26): a slot that has been mid-frame with nothing
         * moving for idle_q16 samples has lost its frame. Completing it
         * later from the next burst's bits would publish a byte that
         * was never on the wire, so it is abandoned and COUNTED. The
         * check runs before the step so the sample that ends the gap
         * can open a clean frame. */
        decode_idle_check(ctx, s, i);
        got = slot_step(ctx, s, word, scratch);
        decode_tally(ctx, s, i, word, scratch, got);
        for (k = 0u; k < got; k++) {
            publish(ctx, &scratch[k], out, cap, &n);
        }
    }
    ctx->index++;
    return n;
}

/* ---- R605: the run fast path -----------------------------------------
 * Every engine in this file is EDGE-DRIVEN: it compares the incoming
 * levels against the ones it kept, and when nothing changed it does
 * nothing. A run of `run` identical words therefore contains at most
 * one decision - the first sample - and the remaining run-1 samples
 * can only move the clock.
 *
 * That is the whole performance story. The LA's compressor already
 * produces (word, run) pairs before anything else sees the stream, so
 * feeding runs costs nothing extra to produce and turns a per-SAMPLE
 * cost into a per-EDGE one. A bus that is idle 90% of the time stops
 * costing anything at all while it is idle.
 *
 * The contract is the only thing that makes it safe, and it is checked
 * exhaustively in test_host.c against the slow path: the frames are
 * byte-identical, including their absolute indices. */
ENF_DECODE_HOT uint8_t ENF_DecodeFeedRun(ENF_DecodeCtx *ctx, uint16_t word, uint32_t run,
                          ENF_DecodeFrame *out, uint8_t cap)
{
    uint8_t n = 0u;
    uint8_t i;
    if (ctx == NULL || run == 0u) {
        return 0u;
    }
    ctx->step_run = run;
    /* R656/F-16/F-19 - the run fast path must not defer a time-based
     * verdict. A run that starts while a slot is mid-frame AND has an
     * idle timeout set would check the timeout only at the two run
     * boundaries, while ENF_DecodeFeed would check it before every
     * sample - so the fast path could publish a frame the slow path
     * abandons (byte-different output from the same waveform). The same
     * applies to a 1-Wire slot waiting in its post-reset presence
     * window: the line sitting HIGH across a long run must close the
     * window mid-run. Take the slow path for the whole run when either
     * case exists; the contract is restored by construction, not by
     * duplicating the timeout logic. */
    {
        uint8_t i2;
        for (i2 = 0u; i2 < ENF_DEC_SLOTS; i2++) {
            ENF_DecodeSlot *q = &ctx->slots[i2];
            uint8_t timed = q->active
                && ((q->cfg.idle_q16 != 0u && slot_mid_frame(q))
                    || (q->cfg.proto == ENF_DEC_PROTO_ONEWIRE && q->after_reset
                        && (q->p_a != 0u)));
            if (timed) {
                uint32_t k;
                for (k = 0u; k < run; k++) {
                    if (out != NULL) {
                        if (n >= cap) break;
                        n = (uint8_t)(n + ENF_DecodeFeed(ctx, word, out + n,
                                                         (uint8_t)(cap - n)));
                    } else {
                        (void)ENF_DecodeFeed(ctx, word, NULL, 0u);
                    }
                }
                return n;
            }
        }
    }
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        ENF_DecodeSlot *s = &ctx->slots[i];
        ENF_DecodeFrame scratch[2];
        uint8_t got;
        uint8_t k;
        if (!s->active) {
            continue;
        }
        memset(scratch, 0, sizeof(scratch));
        decode_idle_check(ctx, s, i);
        got = slot_step(ctx, s, word, scratch);
        decode_tally(ctx, s, i, word, scratch, got);
        for (k = 0u; k < got; k++) {
            publish(ctx, &scratch[k], out, cap, &n);
        }
    }
    ctx->index += run;
    /* R660 (B26): the remaining run-1 samples are, by the definition of
     * a run, pure idle - no edge, no decision. So the timeout they
     * would have produced as individual Feed calls is evaluated once,
     * here, at the clock they land on. The run contract is kept: the
     * frames are the same and the verdict is the same, because an
     * abandon is idempotent once the slot is clean. */
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        if (ctx->slots[i].active) {
            decode_idle_check(ctx, &ctx->slots[i], i);
        }
    }
    return n;
}

/* ---- R660 (B-8, B25): the census readers ----------------------------- */
uint8_t ENF_DecodeGetStats(const ENF_DecodeCtx *ctx, uint8_t slot,
                           ENF_DecodeSlotStats *out)
{
    if (ctx == NULL || out == NULL || slot >= ENF_DEC_SLOTS) {
        return ENF_ST_PARAM;
    }
    /* An unarmed slot returns PARAM rather than zeros, so "nothing
     * happened" and "nothing was ever listening" cannot be read as the
     * same answer - which was the whole defect this closes. */
    if (!ctx->slots[slot].active) {
        return ENF_ST_PARAM;
    }
    *out = ctx->stats[slot];
    return ENF_ST_OK;
}

uint8_t ENF_DecodeClearStats(ENF_DecodeCtx *ctx, uint8_t slot)
{
    if (ctx == NULL || slot >= ENF_DEC_SLOTS) {
        return ENF_ST_PARAM;
    }
    if (!ctx->slots[slot].active) {
        return ENF_ST_PARAM;
    }
    memset(&ctx->stats[slot], 0, sizeof(ctx->stats[slot]));
    return ENF_ST_OK;
}

/* ======================================================================
 * R660 (B-8, B25) - WHICH PROTOCOL IS THIS?
 *
 * The operator's real question has always been "what am I looking at",
 * and the only way to ask it was to guess a protocol, arm it, and see
 * whether the output looked like anything. This answers it from the
 * capture itself.
 *
 * It does NOT run the decoders. Running ten engines over a window to
 * see which one does not complain would be both slow and circular -
 * an engine that is wrong in the way R660 found in I2S produces
 * confident output from nonsense. Instead it measures the SHAPE of
 * each lane, because the shapes are what distinguish these protocols
 * from each other:
 *
 *   - a CLOCK lane is near-periodic and busy: many edges, and the
 *     intervals between them cluster tightly around one value;
 *   - a DATA lane that belongs to that clock changes only ON clock
 *     edges, never between them;
 *   - I2C is the pair where the data lane goes low WHILE the clock is
 *     high (a START) - that is illegal in SPI and is the signature;
 *   - a single busy lane with no clock anywhere is self-clocked, and
 *     the distribution of its pulse widths separates the three: two
 *     tight widths an octave apart is Manchester, a long reset pulse
 *     is 1-Wire, a 9 ms lead-in is NEC, everything else is UART.
 *
 * Every number it returns is a SUGGESTION with a confidence, and
 * nothing in the decode path reads it, so a wrong guess costs one
 * wasted arm and never a wrong byte.
 * ====================================================================== */

#define ENF_DET_MAX_LANES 16u

typedef struct {
    uint32_t edges;
    uint32_t min_run;
    uint32_t max_run;
    uint32_t runs;
    uint32_t total;          /* samples accounted for by runs */
    uint32_t mode_run;       /* the most common run length */
    uint32_t mode_hits;
    /* The same three, with the FIRST run left out - see the note in
     * ENF_DecodeDetect on why a capture's opening run is an artefact
     * of when arm was pressed. */
    uint32_t min_run_tail;
    uint32_t max_run_tail;
    uint32_t runs_tail;
    uint32_t second_max;     /* the second longest run                */
    uint32_t after_max;      /* the run immediately AFTER the longest */
    uint8_t  two_widths;     /* every run is one of just two lengths */
    uint8_t  first;
} enf_det_lane;

/* How steady the gaps between this lane's edges are, 0..100. A clock
 * scores high; a data lane carrying real information does not. */
static uint8_t det_regularity(const enf_det_lane *L)
{
    if (L->runs < 4u || L->mode_run == 0u) {
        return 0u;
    }
    return (uint8_t)((L->mode_hits * 100u) / L->runs);
}

static void det_scan(const uint16_t *words, uint32_t count, uint8_t lane,
                     enf_det_lane *L)
{
    uint32_t i;
    uint32_t run = 1u;
    uint8_t prev;
    /* The run-length histogram is kept in a small fixed table: the
     * interesting widths are short, and anything longer than the table
     * is idle rather than signal. */
    uint32_t hist[33];
    uint32_t j;
    uint8_t saw_max = 0u;
    memset(L, 0, sizeof(*L));
    memset(hist, 0, sizeof(hist));
    L->min_run = 0xFFFFFFFFu;
    L->min_run_tail = 0xFFFFFFFFu;
    if (count < 2u) {
        return;
    }
    prev = (uint8_t)((words[0] >> lane) & 1u);
    L->first = prev;
    for (i = 1u; i < count; i++) {
        uint8_t cur = (uint8_t)((words[i] >> lane) & 1u);
        if (cur == prev) {
            run++;
            continue;
        }
        L->edges++;
        L->runs++;
        L->total += run;
        if (run < L->min_run) { L->min_run = run; }
        if (run > L->max_run) { L->max_run = run; }
        if (L->runs > 1u) {
            L->runs_tail++;
            if (run < L->min_run_tail) { L->min_run_tail = run; }
            if (run > L->max_run_tail) {
                L->second_max = L->max_run_tail;
                L->max_run_tail = run;
                L->after_max = 0u;
                saw_max = 1u;
            } else {
                if (run > L->second_max) { L->second_max = run; }
                if (saw_max) { L->after_max = run; saw_max = 0u; }
            }
            if (run <= 32u) { hist[run]++; }
        }
        run = 1u;
        prev = cur;
    }
    if (L->min_run == 0xFFFFFFFFu) { L->min_run = 0u; }
    if (L->min_run_tail == 0xFFFFFFFFu) { L->min_run_tail = 0u; }
    for (j = 1u; j <= 32u; j++) {
        if (hist[j] > L->mode_hits) {
            L->mode_hits = hist[j];
            L->mode_run = j;
        }
    }
    /* "Two widths" means two POPULATED buckets, each with real weight -
     * a stray sample of jitter must not make a two-level code look
     * like a three-level one. */
    {
        uint32_t seen = 0u;
        for (j = 1u; j <= 32u; j++) {
            if (hist[j] * 10u >= L->runs_tail) {
                seen++;
            }
        }
        L->two_widths = (uint8_t)(seen <= 2u ? 1u : 0u);
    }
}

/* R660: the invariant that actually separates a clocked bus from two
 * unrelated signals is NOT "data moves while the clock is still" -
 * real SPI changes its data ON a clock edge, which is why the first
 * attempt at this scored SPI at 2%. The invariant is that the data is
 * STABLE ACROSS THE SAMPLING EDGE: at every clock rise the data holds
 * the same level before, during and after. That is what makes the bus
 * readable, and it is true of SPI and I2C and of nothing accidental.
 *
 * `starts` separately counts the one event that is legal on I2C and
 * forbidden on SPI: the data line falling while the clock stays high. */
static uint8_t det_stable_at_rise(const uint16_t *words, uint32_t count,
                                  uint8_t c, uint8_t d, uint32_t *starts)
{
    uint32_t i;
    uint32_t rises = 0u;
    uint32_t stable = 0u;
    *starts = 0u;
    if (count < 3u) {
        return 0u;
    }
    for (i = 1u; i + 1u < count; i++) {
        uint8_t cp = (uint8_t)((words[i - 1u] >> c) & 1u);
        uint8_t cc = (uint8_t)((words[i] >> c) & 1u);
        uint8_t dp = (uint8_t)((words[i - 1u] >> d) & 1u);
        uint8_t dc = (uint8_t)((words[i] >> d) & 1u);
        uint8_t dn = (uint8_t)((words[i + 1u] >> d) & 1u);
        if (cp == 0u && cc == 1u) {
            rises++;
            if (dp == dc && dc == dn) {
                stable++;
            }
        }
        if (cp == 1u && cc == 1u && dp == 1u && dc == 0u) {
            (*starts)++;
        }
    }
    if (rises < 4u) {
        return 0u;
    }
    return (uint8_t)((stable * 100u) / rises);
}

uint8_t ENF_DecodeDetect(const uint16_t *words, uint32_t count,
                         uint16_t lane_mask, ENF_DecodeGuess *out,
                         uint8_t cap)
{
    enf_det_lane L[ENF_DET_MAX_LANES];
    uint8_t busy[ENF_DET_MAX_LANES];
    uint8_t nbusy = 0u;
    uint8_t n = 0u;
    uint8_t i, j;
    uint8_t clk = 0xFFu;
    uint8_t best_reg = 0u;
    uint8_t clocked_conf = 0u;

    if (words == NULL || out == NULL || cap == 0u || count < 8u) {
        return 0u;
    }
    if (lane_mask == 0u) {
        lane_mask = 0xFFFFu;
    }
    for (i = 0u; i < ENF_DET_MAX_LANES; i++) {
        memset(&L[i], 0, sizeof(L[i]));
        if ((lane_mask & (uint16_t)(1u << i)) == 0u) {
            continue;
        }
        det_scan(words, count, i, &L[i]);
        if (L[i].edges >= 4u && nbusy < ENF_DET_MAX_LANES) {
            busy[nbusy++] = i;
        }
    }
    if (nbusy == 0u) {
        return 0u;
    }

    /* The clock is the lane whose edge spacing is the most regular;
     * ties go to the busier one, and then to the lower lane. */
    for (j = 0u; j < nbusy; j++) {
        uint8_t reg = det_regularity(&L[busy[j]]);
        if (clk == 0xFFu || reg > best_reg
            || (reg == best_reg && L[busy[j]].edges > L[clk].edges)) {
            best_reg = reg;
            clk = busy[j];
        }
    }

    if (nbusy >= 2u && clk != 0xFFu && best_reg >= 40u) {
        uint8_t best_d = 0xFFu;
        uint8_t best_set = 0u;
        uint32_t best_starts = 0u;
        for (j = 0u; j < nbusy; j++) {
            uint32_t starts = 0u;
            uint8_t set;
            if (busy[j] == clk) {
                continue;
            }
            set = det_stable_at_rise(words, count, clk, busy[j], &starts);
            if (best_d == 0xFFu || set > best_set) {
                best_set = set;
                best_d = busy[j];
                best_starts = starts;
            }
        }
        if (best_d != 0xFFu && best_set >= 60u) {
            /* A START is legal on I2C and impossible on SPI, so one
             * sighting decides between them. */
            out[n].proto = (best_starts > 0u) ? ENF_DEC_PROTO_I2C
                                              : ENF_DEC_PROTO_SPI;
            out[n].clk_lane = clk;
            out[n].data_lane = best_d;
            out[n].confidence = (uint8_t)(best_set > 95u ? 95u : best_set);
            out[n].cell_q16 = L[clk].mode_run * 2u * ENF_DEC_Q16;
            clocked_conf = out[n].confidence;
            n++;
            if (n >= cap) {
                return n;
            }
        }
    }

    /* ---- the self-clocked family ------------------------------------
     * Only asked when no clocked pair explained the capture, so a
     * clock lane can never be re-reported as a lone data line.
     *
     * The FIRST run is deliberately discarded: a capture begins in the
     * middle of whatever the line was already doing, so its length is
     * an artefact of when the operator pressed arm, not of the
     * protocol. Keeping it is what made a Manchester byte look like a
     * 3:1 pulse code. */
    if (clocked_conf < 60u) {
        uint8_t lane = busy[0];
        const enf_det_lane *S = &L[lane];
        uint32_t unit = S->min_run_tail ? S->min_run_tail : 1u;
        uint32_t top = S->max_run_tail;
        uint32_t ratio = top / unit;
        uint8_t proto = ENF_DEC_PROTO_NONE;
        uint8_t conf = 0u;
        uint32_t cell = unit;

        /* THE GATE, and the reason this says "I do not know" instead of
         * guessing: a self-clocked code has ONE dominant pulse width -
         * its bit cell - and everything else is a multiple of it. If
         * the most common width does not account for at least a third
         * of the pulses, the lane is carrying something this function
         * has no business naming. Without this gate, random traffic
         * with merging run lengths was confidently called NEC 40 times
         * out of 40, which is worse than no detector at all. */
        /* 1-Wire is tested BEFORE the dominant-width gate, because it
         * is the one member of this family that does not have a
         * dominant width: its bit is a short low inside a fixed slot,
         * so a 1 is 6+64 and a 0 is 60+10 and all four widths are
         * about equally common. What it does have is a reset pulse
         * forty times the bit cell and four times the next longest run
         * in the capture - a signature nothing else here produces. */
        if (S->runs_tail >= 6u && ratio >= 40u
            && top >= S->second_max * 4u) {
            proto = ENF_DEC_PROTO_ONEWIRE;
            conf = 80u;
        } else if (S->runs_tail >= 6u && S->mode_hits * 3u >= S->runs_tail) {
            if (ratio >= 10u && S->after_max * 2u >= top
                && S->after_max * 4u <= top * 3u) {
                /* The real NEC signature is not "something long" - it
                 * is the PAIR: a 9 ms burst followed by a space of
                 * almost exactly half it. An idle UART line has the
                 * long run but never the pair. */
                proto = ENF_DEC_PROTO_NEC;
                conf = 75u;
            } else if (ratio <= 2u && S->two_widths) {
                /* A mid-bit transition code can NEVER hold a level for
                 * more than one full cell - that is the property that
                 * makes it self-clocking. So a capture with any run
                 * three times the shortest is not Manchester, however
                 * much the rest of it looks the part. */
                proto = ENF_DEC_PROTO_MANCHESTER;
                conf = 75u;
                cell = unit * 2u;
            } else if (ratio <= 12u) {
                /* Runs that are whole multiples of one cell, with no
                 * outlier and no pair: a start-stop code on its own
                 * line. Named with less confidence than the others,
                 * because that description also fits a lot of traffic
                 * that is not UART. */
                proto = ENF_DEC_PROTO_UART;
                conf = 60u;
            }
        }
        if (proto != ENF_DEC_PROTO_NONE && n < cap) {
            out[n].proto = proto;
            out[n].clk_lane = 0xFFu;
            out[n].data_lane = lane;
            out[n].confidence = conf;
            out[n].cell_q16 = cell * ENF_DEC_Q16;
            n++;
        }
    }
    return n;
}

uint32_t ENF_DecodeCellQ16(uint32_t rate_hz, uint32_t baud)
{
    uint64_t q;
    if (baud == 0u) {
        return 0u;
    }
    q = (((uint64_t)rate_hz << 16) + (baud / 2u)) / baud;
    return (uint32_t)(q > 0xFFFFFFFFu ? 0xFFFFFFFFu : q);
}

/* R605 D8 - what one armed slot costs per sample. One work unit is one
 * lane read plus the branch after it; a clockless engine pays one more
 * because it must also advance its own timer. The cost follows the
 * WIRING, not the protocol name: a SPI slot with no MISO and no CS is
 * genuinely cheaper than one with both, and the refusal has to say so. */
uint8_t ENF_DecodeWorkUnits(const ENF_DecodeConfig *cfg)
{
    uint32_t cell;
    if (cfg == NULL || cfg->proto == ENF_DEC_PROTO_NONE
        || cfg->proto > ENF_DEC_PROTO_MAX) {
        return 0u;
    }
    /* R656 - flat, because that is what the engine measured. See
     * ENF_DEC_WU_PER_SLOT for the table this replaced and why. The
     * protocol is still inspected, but only for the one thing that
     * genuinely costs extra: the UART vote window. */
    cell = cfg->cell_q16 != 0u ? cfg->cell_q16
                               : (cfg->samples_per_bit * ENF_DEC_Q16);
    if (cfg->proto == ENF_DEC_PROTO_UART
        && ENF_DEC_VOTE_SPAN(cell) != 0u) {
        return (uint8_t)(ENF_DEC_WU_PER_SLOT + ENF_DEC_WU_VOTE);
    }
    return (uint8_t)ENF_DEC_WU_PER_SLOT;
}

uint32_t ENF_DecodeBudgetQ16(uint32_t rate_hz)
{
    uint64_t wu;
    if (rate_hz == 0u) {
        return 0xFFFFFFFFu;
    }
    wu = ((uint64_t)(ENF_DEC_CORE_HZ / ENF_DEC_CYCLES_PER_WU) << 16) / rate_hz;
    return (uint32_t)(wu > 0xFFFFFFFFu ? 0xFFFFFFFFu : wu);
}

uint8_t ENF_DecodeCheckBudget(const ENF_DecodeCtx *ctx, uint32_t rate_hz,
                              uint32_t mean_run, uint32_t *out_need_q16)
{
    uint64_t need = 0u;
    uint8_t i;
    if (ctx == NULL) {
        return ENF_ST_PARAM;
    }
    if (mean_run == 0u) {
        mean_run = 1u;        /* a caller who does not know pays full price */
    }
    for (i = 0u; i < ENF_DEC_SLOTS; i++) {
        const ENF_DecodeSlot *s = &ctx->slots[i];
        if (!s->active) {
            continue;
        }
        /* The run fast path divides an edge-driven engine's cost by the
         * mean run length. Nothing here is credited to a timed engine,
         * so the number this returns is pessimistic by construction -
         * which is the only safe direction for a refusal to lean. */
        /* Timed engines walk every sample even when the raw input is RLE.
         * Crediting them for a long mean run underestimates CPU cost and
         * lets the board arm a configuration the host correctly refuses. */
        if (s->cfg.proto == ENF_DEC_PROTO_UART
            || s->cfg.proto == ENF_DEC_PROTO_MANCHESTER
            || s->cfg.proto == ENF_DEC_PROTO_ONEWIRE
            || s->cfg.proto == ENF_DEC_PROTO_NEC) {
            need += (uint64_t)ENF_DecodeWorkUnits(&s->cfg) << 16;
        } else {
            need += ((uint64_t)ENF_DecodeWorkUnits(&s->cfg) << 16) / mean_run;
        }
    }
    if (out_need_q16 != NULL) {
        *out_need_q16 = (uint32_t)(need > 0xFFFFFFFFu ? 0xFFFFFFFFu : need);
    }
    return (uint8_t)(need <= (uint64_t)ENF_DecodeBudgetQ16(rate_hz)
                     ? ENF_ST_OK : ENF_ST_ORDER);
}

uint16_t ENF_DecodeCaps(void)
{
    return (uint16_t)ENF_DEC_CAPS_PROTOS;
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

/* ------------------------------------------------------------------
 * R606 - build the CmdDecodeRead reply. See enf.h for the layout and
 * for why the framing lives here and not in the frame encoder.
 *
 * TWO PASSES, and the first version of this was wrong for a reason
 * worth writing down. The bitmap's length depends on how many frames
 * finally FIT, which is not known until the loop ends. Reserving it
 * for the number of frames REQUESTED makes the arithmetic safe and the
 * reply short: asked for 200 all-FULL frames in 1024 bytes it packed
 * 61 where 63 fit, because it was paying for a 25-byte bitmap it only
 * needed 8 bytes of. The capacity battery caught it.
 *
 * So: pass one measures - it runs the REAL encoder into a 16-byte
 * scratch to learn each frame's width, tests each against the FINAL
 * layout, and then rewinds the context. Pass two writes at the offset
 * that is now known exactly. Neither pass re-implements the FULL vs
 * COMPACT rule; both ask ENF_DecodeEncodeFrame, so the two can never
 * drift from each other or from the host twin.
 *
 * Capacity is honoured exactly. The encoder mutates the ctx as it
 * writes, so a frame that does not fit has its mutation undone from a
 * saved copy; otherwise the next reply's compact deltas would chain
 * off a frame the host never received. */
uint16_t ENF_DecodeBuildReply(ENF_DecodeCtx *ctx, const ENF_DecodeFrame *frames,
                              uint16_t count, uint32_t dropped,
                              uint8_t *out, uint16_t cap, uint16_t *out_used)
{
    ENF_DecodeCtx start;
    uint16_t placed = 0u;
    uint16_t used = 0u;
    uint16_t bm_len;
    uint16_t i;
    uint8_t *payload;
    uint8_t *bitmap;

    if (out_used != NULL) {
        *out_used = 0u;
    }
    if (ctx == NULL || out == NULL || cap < ENF_DEC_REPLY_HEADER) {
        return 0u;
    }
    if (frames == NULL) {
        count = 0u;
    }

    /* ---- pass one: how many fit, measured against the final layout ---- */
    start = *ctx;
    for (i = 0u; i < count; i++) {
        uint64_t save_emit = ctx->last_emit;
        uint8_t save_slot = ctx->last_slot;
        uint8_t save_kind = ctx->last_kind;
        uint8_t save_have = ctx->have_last;
        uint8_t scratch[ENF_DEC_FRAME_FULL];
        uint8_t w;
        uint32_t need;

        w = ENF_DecodeEncodeFrame(ctx, &frames[i], scratch,
                                  (uint8_t)ENF_DEC_FRAME_FULL);
        need = (uint32_t)ENF_DEC_REPLY_HEADER
             + (uint32_t)((placed + 1u + 7u) / 8u)
             + (uint32_t)used + (uint32_t)w;
        if (w == 0u || need > (uint32_t)cap) {
            ctx->last_emit = save_emit;
            ctx->last_slot = save_slot;
            ctx->last_kind = save_kind;
            ctx->have_last = save_have;
            break;
        }
        used = (uint16_t)(used + w);
        placed++;
    }
    *ctx = start;

    /* ---- pass two: write it, at the offset pass one established ---- */
    bm_len = (uint16_t)((placed + 7u) / 8u);
    bitmap = out + ENF_DEC_REPLY_HEADER;
    payload = bitmap + bm_len;
    memset(bitmap, 0, bm_len);
    used = 0u;
    for (i = 0u; i < placed; i++) {
        uint8_t w = ENF_DecodeEncodeFrame(ctx, &frames[i], payload + used,
                                          (uint8_t)ENF_DEC_FRAME_FULL);
        if (w == (uint8_t)ENF_DEC_FRAME_FULL) {
            bitmap[i >> 3] = (uint8_t)(bitmap[i >> 3] | (1u << (i & 7u)));
        }
        used = (uint16_t)(used + w);
    }

    out[0] = (uint8_t)(dropped & 0xFFu);
    out[1] = (uint8_t)((dropped >> 8) & 0xFFu);
    out[2] = (uint8_t)((dropped >> 16) & 0xFFu);
    out[3] = (uint8_t)((dropped >> 24) & 0xFFu);
    out[4] = (uint8_t)(placed & 0xFFu);
    out[5] = (uint8_t)((placed >> 8) & 0xFFu);
    out[6] = (uint8_t)(used & 0xFFu);
    out[7] = (uint8_t)((used >> 8) & 0xFFu);

    if (out_used != NULL) {
        *out_used = (uint16_t)(ENF_DEC_REPLY_HEADER + bm_len + used);
    }
    return placed;
}

#if ENF_DECODE_O3 && (defined(__GNUC__) || defined(__clang__))
#pragma GCC pop_options
#endif
