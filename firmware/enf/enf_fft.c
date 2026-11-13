/*
 * enf_fft.c — R280: the on-board FFT channel's PROTOCOL layer.
 *
 * His order: «کتابخانه fft سخت‌افزاریم رو هم وارد بازی کنم و بررسی کنم ببینم
 * خروجی کتابخانه سخت‌افزاریم با نرم‌افزار یکی هست یا نه» — the app's FFT
 * config (window / N / remove-DC / channel) travels to the board
 * (SET_FFT_CONFIG, legal while streaming), the board computes the SAME
 * analysis on the SAME stream through FFTA, and the metrics ride the
 * ENF_EV_FFT_RESULTS event back for the parity panel. OPT-IN only (the
 * software's checkbox decides) and never persisted.
 *
 * LAYERING (the portability law): this file is PROTOCOL ONLY — the TLV
 * config, the echo/checksum and the results packet. No FFTA here: the
 * compute lives in enf_fft_engine.c (the port's fft_poll hook calls it),
 * so the enf library still links standalone and a port without hardware
 * FFT keeps working (the vtable hook is optional, NULL = no events).
 */

#include <string.h>

#include "enf.h"
#include "enf_internal.h"

/* ---- the config TLVs ---------------------------------------------------- */

uint8_t ENF_FftConfigApply(ENF_FftConfig *cfg, const uint8_t *payload,
                           uint16_t len)
{
    ENF_TlvEntry e[8];
    int n = ENF_TlvParse(payload, len, e, 8);
    int i;
    uint8_t saw_any = 0;
    if (n <= 0) {
        return ENF_ST_BAD_LEN;   /* 0 = structural error (the parser's law) */
    }
    for (i = 0; i < n; i++) {
        switch (e[i].tag) {
        case ENF_TAG_FFT_ENABLE:
            if (e[i].len != 1) return ENF_ST_PARAM;
            cfg->enable = e[i].val[0] ? 1u : 0u;
            saw_any = 1;
            break;
        case ENF_TAG_FFT_WINDOW:
            if (e[i].len != 1) return ENF_ST_PARAM;
            /* The bound TRACKS THE LIBRARY instead of restating it.
             * It used to be a hard "> 6u" because FFTA's family really
             * did end at Gaussian; the v3 parity round took the
             * catalogue to 44 (Blackman-Harris, the Nuttall and HFT
             * flat-top families, Tukey, Planck-taper...), so a literal
             * here would have silently refused every window the board
             * had just gained. ENF_FFT_WINDOW_COUNT carries the
             * catalogue size (enf.h), and enf_fft_engine.c - the one TU
             * that sees the real FFTA header - holds a compile-time
             * assert that the two can never drift. This TU stays free
             * of the FFTA include because seven probe/mirror builds
             * compile it WITHOUT the library on the include path. */
            if (e[i].val[0] >= ENF_FFT_WINDOW_COUNT) return ENF_ST_PARAM;
            cfg->window = e[i].val[0];
            saw_any = 1;
            break;
        case ENF_TAG_FFT_SIZE: {
            uint16_t v, m;
            if (e[i].len != 2) return ENF_ST_PARAM;
            v = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            if (v < 256u) return ENF_ST_PARAM;   /* u16: >65536 by construction */
            if (v > ENF_FFT_MAX_N) return ENF_ST_PARAM;
                /* R280a: the arena's ceiling, refused AT THE COMMAND -
                 * a size the engine cannot run must never commit and
                 * stay silent (the engine's poll would return 0 with
                 * no event: the round's own silent-drop class) */
            m = v;
            while ((m & 1u) == 0u) m >>= 1;
            if (m != 1u) return ENF_ST_PARAM;              /* pow2 law */
            cfg->size = v;
            saw_any = 1;
            break;
        }
        case ENF_TAG_FFT_REMOVE_DC:
            if (e[i].len != 1) return ENF_ST_PARAM;
            cfg->remove_dc = e[i].val[0] ? 1u : 0u;
            saw_any = 1;
            break;
        case ENF_TAG_FFT_CHANNEL:
            if (e[i].len != 1) return ENF_ST_PARAM;
            if (e[i].val[0] > 2u) return ENF_ST_PARAM;
            cfg->channel = e[i].val[0];
            saw_any = 1;
            break;
        default:
            break;   /* the forward-compatible law: unknown tags skipped */
        }
    }
    if (!saw_any) {
        return ENF_ST_PARAM;      /* an empty/bogus payload is a refusal */
    }
    return ENF_ST_OK;
}

uint16_t ENF_FftConfigEcho(const ENF_FftConfig *cfg, uint8_t *out,
                           uint16_t cap)
{
    uint8_t v2[2];
    uint16_t o = 0;
    v2[0] = (uint8_t)(cfg->size & 0xFFu);
    v2[1] = (uint8_t)(cfg->size >> 8);
    o = (uint16_t)(o + ENF_Tlv(out + o, cap - o, ENF_TAG_FFT_ENABLE,
                               &cfg->enable, 1));
    o = (uint16_t)(o + ENF_Tlv(out + o, cap - o, ENF_TAG_FFT_WINDOW,
                               &cfg->window, 1));
    o = (uint16_t)(o + ENF_Tlv(out + o, cap - o, ENF_TAG_FFT_SIZE, v2, 2));
    o = (uint16_t)(o + ENF_Tlv(out + o, cap - o, ENF_TAG_FFT_REMOVE_DC,
                               &cfg->remove_dc, 1));
    o = (uint16_t)(o + ENF_Tlv(out + o, cap - o, ENF_TAG_FFT_CHANNEL,
                               &cfg->channel, 1));
    return o;
}

uint16_t ENF_FftConfigChecksum(const ENF_FftConfig *cfg)
{
    uint8_t buf[32];
    uint16_t n = ENF_FftConfigEcho(cfg, buf, sizeof(buf));
    return ENF_Crc16(buf, n);
}


/* ---- the results packet (the ENF_EV_FFT_RESULTS payload, 47 B) --------- */

static void wr32f(uint8_t *p, float f)
{
    /* IEEE-754 little-endian: the wire's float law (memcpy, no punning) */
    memcpy(p, &f, 4);
}

int ENF_FftResultsPacket(const ENF_FftResults *r, uint8_t *out, uint16_t cap)
{
    uint32_t f0_mhz;
    if (!r || !out || cap < 47u) {
        return -1;
    }
    f0_mhz = r->f0_hz > 0.0f
        ? (uint32_t)((double)r->f0_hz * 1000.0 + 0.5) : 0u;
    out[0] = ENF_EV_FFT_RESULTS;
    out[1] = (uint8_t)(r->seq & 0xFFu);
    out[2] = (uint8_t)((r->seq >> 8) & 0xFFu);
    out[3] = (uint8_t)((r->seq >> 16) & 0xFFu);
    out[4] = (uint8_t)((r->seq >> 24) & 0xFFu);
    out[5] = (uint8_t)(f0_mhz & 0xFFu);
    out[6] = (uint8_t)((f0_mhz >> 8) & 0xFFu);
    out[7] = (uint8_t)((f0_mhz >> 16) & 0xFFu);
    out[8] = (uint8_t)((f0_mhz >> 24) & 0xFFu);
    wr32f(out + 9,  r->amp_v);
    wr32f(out + 13, r->rms_v);
    wr32f(out + 17, r->snr_db);
    wr32f(out + 21, r->thd_pct);
    wr32f(out + 25, r->sinad_db);
    wr32f(out + 29, r->enob);
    wr32f(out + 33, r->sfdr_db);
    wr32f(out + 37, r->floor_db);
    out[41] = (uint8_t)(r->peak_bin & 0xFFu);
    out[42] = (uint8_t)(r->peak_bin >> 8);
    out[43] = r->window;
    out[44] = r->size_log2;
    out[45] = r->flags;
    out[46] = 0;                 /* reserved */
    return 47;
}
