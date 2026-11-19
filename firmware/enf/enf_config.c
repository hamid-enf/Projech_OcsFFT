/*
 * enf_config.c — the effective-config model: defaults, atomic apply with
 * validation + resolution, the canonical echo and its checksum.
 *
 * Laws implemented here (HW_PROTOCOLS v1.1 §1.3/§1.4):
 *  - config-first: START is refused until a SET has committed (enf_ctl.c)
 *  - the echo is the RESOLVED truth (actual rate from the timer ladder,
 *    derived fullscale), never the raw request
 *  - unknown TLV tags are skipped; missing tags keep their current value
 *  - atomicity: any error leaves the config untouched
 */

#include "enf_internal.h"

/* ---- TLV helpers ------------------------------------------------------- */

uint16_t ENF_Tlv(uint8_t *out, uint16_t cap, uint8_t tag,
                 const uint8_t *val, uint8_t len)
{
    if (cap < (uint16_t)(2u + len)) {
        return 0;
    }
    out[0] = tag;
    out[1] = len;
    if (len) {
        memcpy(out + 2, val, len);
    }
    return (uint16_t)(2u + len);
}

int ENF_TlvParse(const uint8_t *payload, uint16_t len,
                 ENF_TlvEntry *out, int cap)
{
    uint16_t i = 0;
    int n = 0;
    while (i < len) {
        uint8_t tag, vlen;
        if ((uint16_t)(i + 2u) > len) {
            return 0;                       /* structurally malformed */
        }
        tag = payload[i];
        vlen = payload[i + 1];
        if ((uint16_t)(i + 2u + vlen) > len) {
            return 0;
        }
        if (n < cap) {
            out[n].tag = tag;
            out[n].val = payload + i + 2;
            out[n].len = vlen;
            n++;
        }
        i = (uint16_t)(i + 2u + vlen);
    }
    return n;
}

/* ---- little-endian readers -------------------------------------------- */

static uint32_t rd_u32(const uint8_t *p)
{
    return (uint32_t)p[0] | ((uint32_t)p[1] << 8) |
           ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24);
}

static uint16_t rd_u16(const uint8_t *p)
{
    return (uint16_t)((uint16_t)p[0] | ((uint16_t)p[1] << 8));
}

static int32_t rd_i32(const uint8_t *p)
{
    return (int32_t)rd_u32(p);
}

static uint16_t wr_u16(uint8_t *p, uint16_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)(v >> 8);
    return 2;
}

static uint16_t wr_u32(uint8_t *p, uint32_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)((v >> 8) & 0xFFu);
    p[2] = (uint8_t)((v >> 16) & 0xFFu);
    p[3] = (uint8_t)((v >> 24) & 0xFFu);
    return 4;
}

/* ---- defaults ----------------------------------------------------------- */

void ENF_ConfigDefaults(ENF_Config *cfg)
{
    memset(cfg, 0, sizeof(*cfg));
    cfg->channels = 0x01;
    cfg->resolution = 16;
    cfg->rate = 1000000u;
    cfg->mode = 0;
    cfg->transfer = ENF_TM_RAW;
    cfg->k = 1;
    cfg->vref_uv = 3300000u;
    cfg->gain_num = 1;
    cfg->gain_den = 1;
    cfg->sample_time_x10 = 85u;   /* R278: 8.5 cycles - the P1 hardcode */
}

/* ---- the timer ladder (R243 ruling: 3.6 MHz is NOT representable from
 * 240 MHz — the ladder truth is 240/67 = 3 582 090 Hz; the echo always
 * carries this. An exact 3.6 MS/s needs the P1 trigger-timer mux.) ------- */

uint32_t ENF_ResolveRate(uint32_t requested, uint32_t cap)
{
    uint64_t tim = ENF_TIM_CLK;
    uint64_t div, actual;
    if (requested < 1u) {
        return 0;
    }
    div = (tim * 2u + requested) / (2u * requested);   /* round(TIM/req) */
    if (div < 1u) {
        div = 1u;
    }
    /* back off until the rate the divisor actually yields fits the cap */
    while (div < 0xFFFFFFFFull) {
        actual = (tim * 2u + div) / (2u * div);        /* round(TIM/div) */
        if (actual <= cap) {
            break;
        }
        div++;
    }
    actual = (tim * 2u + div) / (2u * div);
    return (uint32_t)actual;
}

/* ---- apply (atomic) ----------------------------------------------------- */

static const uint32_t mode_caps[4] = {
    ENF_ACQ_MODE0_CAP_HZ, ENF_ACQ_MODE0_CAP_HZ,
    ENF_ACQ_MODE0_CAP_HZ, ENF_ACQ_MODE0_CAP_HZ
};

uint8_t ENF_ConfigApply(ENF_Config *cfg, const uint8_t *payload, uint16_t len)
{
    ENF_TlvEntry e[24];
    ENF_Config c;
    int n, i;
    int have[256];
    uint32_t rate_req = 0;
    int rate_fresh = 0;
    memset(have, 0, sizeof(have));

    n = len ? ENF_TlvParse(payload, len, e, (int)(sizeof(e) / sizeof(e[0]))) : 0;
    if (len && n == 0) {
        return ENF_ST_BAD_LEN;                 /* malformed TLV structure */
    }
    for (i = 0; i < n; i++) {
        have[e[i].tag] = 1;
    }

    /* known-tag length check (unknown tags: skipped, forward-compatible) */
    {
        static const struct { uint8_t tag; uint8_t len; } want[] = {
            { ENF_TAG_CHANNELS, 1 }, { ENF_TAG_RESOLUTION, 1 },
            { ENF_TAG_RATE, 4 }, { ENF_TAG_MODE, 1 },
            { ENF_TAG_TRANSFER, 1 }, { ENF_TAG_DECIM_K, 2 },
            { ENF_TAG_RECORD, 4 }, { ENF_TAG_PRE_TRIG, 4 },
            { ENF_TAG_POST_TRIG, 4 }, { ENF_TAG_TRIG_LEVEL, 2 },
            { ENF_TAG_TRIG_SLOPE, 1 }, { ENF_TAG_VREF_UV, 4 },
            { ENF_TAG_GAIN, 8 }, { ENF_TAG_SAMPLE_TIME, 2 },
            { ENF_TAG_ADC_PACING, 1 },
        };
        uint32_t w;
        for (w = 0; w < sizeof(want) / sizeof(want[0]); w++) {
            for (i = 0; i < n; i++) {
                if (e[i].tag == want[w].tag && e[i].len != want[w].len) {
                    return ENF_ST_PARAM;
                }
            }
        }
    }

    c = *cfg;                                   /* scratch; commit at the end */

    for (i = 0; i < n; i++) {
        switch (e[i].tag) {
        case ENF_TAG_CHANNELS:
            c.channels = e[i].val[0];
            if (c.channels == 0 || (c.channels & ~0x07u)) {
                return ENF_ST_PARAM;            /* three sampling units in v1 */
            }
            break;
        case ENF_TAG_RESOLUTION:
            c.resolution = e[i].val[0];
            if (c.resolution != 8 && c.resolution != 10 && c.resolution != 12 &&
                c.resolution != 14 && c.resolution != 16) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_RATE: {
            uint32_t req = rd_u32(e[i].val);
            if (req < 1u) {
                return ENF_ST_PARAM;
            }
            rate_req = req;                  /* resolved post-loop: the mode
                                                tag may arrive in any order */
            rate_fresh = 1;
            break;
        }
        case ENF_TAG_MODE:
            c.mode = e[i].val[0];
            if (c.mode > 3) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_TRANSFER:
            c.transfer = e[i].val[0];
            if (c.transfer > ENF_TM_SUM) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_DECIM_K:
            c.k = rd_u16(e[i].val);
            if (c.k < 1u) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_RECORD:
            c.record = rd_u32(e[i].val);
            if (c.record != 0) {
                return ENF_ST_PARAM;            /* P0 ruling: record opens with P3 */
            }
            break;
        case ENF_TAG_PRE_TRIG:
            c.pre_trig = rd_u32(e[i].val);
            break;
        case ENF_TAG_POST_TRIG:
            c.post_trig = rd_u32(e[i].val);
            break;
        case ENF_TAG_TRIG_LEVEL:
            c.trig_level = (int16_t)rd_u16(e[i].val);
            break;
        case ENF_TAG_TRIG_SLOPE:
            c.trig_slope = e[i].val[0];
            if (c.trig_slope > 2) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_VREF_UV:
            c.vref_uv = rd_u32(e[i].val);
            if (c.vref_uv == 0) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_GAIN:
            c.gain_num = rd_i32(e[i].val);
            c.gain_den = rd_i32(e[i].val + 4);
            if (c.gain_den == 0) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_SAMPLE_TIME: {
            /* R278: the H7's own eight rungs (AN2834 Table 2) - anything
             * else is refused, never silently snapped (the honest-refusal
             * law the resolution already follows). */
            uint16_t x10 = rd_u16(e[i].val);
            switch (x10) {
            case 15u: case 25u: case 85u: case 165u: case 325u:
            case 645u: case 3875u: case 8105u:
                c.sample_time_x10 = x10;
                break;
            default:
                return ENF_ST_PARAM;
            }
            break;
        }
        case ENF_TAG_ADC_PACING:
            if (e[i].val[0] > ENF_ADC_PACING_INDEPENDENT) {
                return ENF_ST_PARAM;
            }
            c.adc_pacing = e[i].val[0];
            break;
        default:
            break;                              /* unknown tag: skipped */
        }
    }
    /* ENF_TAG_FULLSCALE (0x21) is derived from resolution — incoming ignored. */

    /* Order-independent final validation (R243, twin-policed): a REQUEST
     * above the cap is PARAM (the device never guesses); a representable
     * request resolves on the ladder with cap back-off; a sticky rate
     * above a NEW mode's cap is PARAM. */
    {
        uint32_t cap = mode_caps[c.mode];
        if (rate_fresh) {
            if (rate_req > cap) {
                return ENF_ST_PARAM;
            }
            c.rate = ENF_ResolveRate(rate_req, cap);
        } else if (c.rate > cap) {
            return ENF_ST_PARAM;
        }
    }

    *cfg = c;                                   /* commit */
    return ENF_ST_OK;
}

/* ---- the canonical echo (tags ascending) -------------------------------- */

uint16_t ENF_ConfigEcho(const ENF_Config *cfg, uint8_t *out, uint16_t cap)
{
    uint16_t o = 0, w;
    uint8_t v[8];
    uint32_t fs = (1u << cfg->resolution) - 1u;

    w = ENF_Tlv(out + o, cap - o, ENF_TAG_CHANNELS, &cfg->channels, 1);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_RESOLUTION, &cfg->resolution, 1);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, cfg->rate);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_RATE, v, 4);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_MODE, &cfg->mode, 1);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_TRANSFER, &cfg->transfer, 1);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u16(v, cfg->k);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_DECIM_K, v, 2);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, cfg->record);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_RECORD, v, 4);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, cfg->pre_trig);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_PRE_TRIG, v, 4);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, cfg->post_trig);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_POST_TRIG, v, 4);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u16(v, (uint16_t)cfg->trig_level);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_TRIG_LEVEL, v, 2);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_TRIG_SLOPE, &cfg->trig_slope, 1);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, cfg->vref_uv);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_VREF_UV, v, 4);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u16(v, (uint16_t)fs);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_FULLSCALE, v, 2);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    wr_u32(v, (uint32_t)cfg->gain_num);
    wr_u32(v + 4, (uint32_t)cfg->gain_den);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_GAIN, v, 8);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);
    /* R278: the sampling time echoes LAST (tags ascending, after GAIN).
     * Its absence is the flash-version tell the C# side reads. */
    wr_u16(v, cfg->sample_time_x10);
    w = ENF_Tlv(out + o, cap - o, ENF_TAG_SAMPLE_TIME, v, 2);
    if (!w) {
        return 0;
    }
    o = (uint16_t)(o + w);

    /* R185: emit ENF_TAG_ADC_PACING (0x52, ascending after 0x23) ONLY when
     * non-default (1 = Expert Independent TIM6/TIM8/TIM3) so default Shared
     * TIM6_TRGO SET_ACQ_CONFIG echoes remain byte-identical to R278 goldens. */
    if (cfg->adc_pacing != ENF_ADC_PACING_SHARED_TIM6) {
        w = ENF_Tlv(out + o, cap - o, ENF_TAG_ADC_PACING, &cfg->adc_pacing, 1);
        if (!w) {
            return 0;
        }
        o = (uint16_t)(o + w);
    }

    return o;
}

uint16_t ENF_ConfigChecksum(const ENF_Config *cfg)
{
    uint8_t tmp[ENF_ECHO_BUF];
    uint16_t n = ENF_ConfigEcho(cfg, tmp, sizeof(tmp));
    return ENF_Crc16(tmp, n);
}
