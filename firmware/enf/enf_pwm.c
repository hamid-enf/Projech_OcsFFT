/*
 * enf_pwm.c — R148: the PWM-output command core (the portable half of
 * his «اول بریم روی بخش خروجی ها» — outputs first).
 *
 * THE DIVISION OF LAW (the R282m DAC pattern): this file owns the
 * PROTOCOL — the TLV parse, the board-table validation, the sticky
 * state, the echo — and never touches a register. The port owns the
 * hardware (its pwm_apply / pwm_stop hooks: the timer, the pin, the
 * BDTR) and is called the moment a RUN frame validates. A build
 * without an engine (NULL hooks) answers ST_PARAM honestly.
 *
 * THE CLOCK LAW (his calculation order, the DAC law widened): the
 * host sends INTEGERS (PSC, ARR, CCR, DTG) solved by the C# Core
 * PwmClockSolver; the device obeys them verbatim and echoes its own
 * state. The output frequency/duty live in those integers
 * (f = TIMxCLK/((PSC+1)·(ARR+1)), duty = CCR/(ARR+1) on a main pin,
 * 1 − CCR/(ARR+1) on an N pin — the HOST folds the complement into
 * the CCR it sends; this core never interprets duty).
 *
 * THE BOARD LAW («هر برد خودش رو معرفی کنه»): a frame names a
 * DESCRIPTOR OUTPUT INDEX only. Which timer/channel/pin that is —
 * and whether ARR may exceed 16 bits — comes from ENF_PWM_BOARD,
 * the port's table (the identical bytes GET_INFO ships as tag
 * 0x42). An output the board does not declare cannot be addressed,
 * and the validation below is the same table the host built from.
 *
 * THE SHARED-COUNTER LAW: channels of one timer share PSC/ARR. A
 * RUN stores its plan into every SIBLING output's psc/arr (never
 * their CCR — recomputing a sibling's duty is the host's planning
 * job; inventing one here would make the echo lie).
 */

#include "enf_internal.h"

static uint8_t pwm_pattern_halt_channel(ENF_Device *dev, uint8_t output);

/* ---- the echo (the device's OWN state, CRC'd by the caller) ------------ */

uint16_t ENF_PwmEcho(const ENF_PwmState *pwm, uint8_t output,
                     uint8_t *out, uint16_t cap)
{
    const ENF_PwmOutput *o;
    uint16_t n = 0;
    if (pwm == NULL || out == NULL || output >= ENF_PWM_OUTPUT_COUNT) {
        return 0;
    }
    o = &pwm->out[output];
    /* the byte sum: 4 x (tag+len+u8) + (tag+len+u16) + 2 x (tag+len+u32)
     * = 12 + 4 + 12 = 28. An older host skips unknown tags by the TLV
     * law, so the echo can grow without breaking the parity check. */
    if (cap < 28u) {
        return 0;                       /* the echo never truncates silently */
    }
    out[n++] = ENF_TAG_PWM_E_OUTPUT;
    out[n++] = 1u;
    out[n++] = output;
    out[n++] = ENF_TAG_PWM_E_PSC;
    out[n++] = 2u;
    out[n++] = (uint8_t)(o->psc & 0xFFu);
    out[n++] = (uint8_t)(o->psc >> 8);
    out[n++] = ENF_TAG_PWM_E_ARR;
    out[n++] = 4u;
    out[n++] = (uint8_t)(o->arr & 0xFFu);
    out[n++] = (uint8_t)((o->arr >> 8) & 0xFFu);
    out[n++] = (uint8_t)((o->arr >> 16) & 0xFFu);
    out[n++] = (uint8_t)(o->arr >> 24);
    out[n++] = ENF_TAG_PWM_E_CCR;
    out[n++] = 4u;
    out[n++] = (uint8_t)(o->ccr & 0xFFu);
    out[n++] = (uint8_t)((o->ccr >> 8) & 0xFFu);
    out[n++] = (uint8_t)((o->ccr >> 16) & 0xFFu);
    out[n++] = (uint8_t)(o->ccr >> 24);
    out[n++] = ENF_TAG_PWM_E_DTG;
    out[n++] = 1u;
    out[n++] = o->dtg;
    out[n++] = ENF_TAG_PWM_E_INVERT;
    out[n++] = 1u;
    out[n++] = o->invert ? 1u : 0u;
    out[n++] = ENF_TAG_PWM_E_RUNNING;
    out[n++] = 1u;
    out[n++] = o->running ? 1u : 0u;
    return n;
}

/* ---- the command -------------------------------------------------------- */

uint8_t ENF_PwmCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len)
{
    ENF_TlvEntry e[8];
    int n = ENF_TlvParse(payload, len, e, 8);
    int i;
    uint8_t have_output = 0, output = 0;
    uint8_t have_enable = 0, enable = 1;
    uint8_t have_psc = 0, have_arr = 0, have_ccr = 0;
    uint8_t have_dtg = 0, have_invert = 0;
    uint16_t psc = 0;
    uint32_t arr = 0, ccr = 0;
    uint8_t dtg = 0, invert = 0;
    ENF_PwmOutput *o;

    if (dev == NULL || dev->port == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (n <= 0) {
        return ENF_ST_BAD_LEN;          /* the parser's law: 0 = structural */
    }
    for (i = 0; i < n; i++) {
        switch (e[i].tag) {
        case ENF_TAG_PWM_OUTPUT:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            if (e[i].val[0] >= ENF_PWM_OUTPUT_COUNT) return ENF_ST_PARAM;
            output = e[i].val[0];
            have_output = 1;
            break;
        case ENF_TAG_PWM_ENABLE:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            enable = e[i].val[0] ? 1u : 0u;
            have_enable = 1;
            break;
        case ENF_TAG_PWM_PSC:
            if (e[i].len != 2u) return ENF_ST_PARAM;
            psc = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_psc = 1;
            break;
        case ENF_TAG_PWM_ARR:
            if (e[i].len != 4u) return ENF_ST_PARAM;
            arr = (uint32_t)e[i].val[0]
                | ((uint32_t)e[i].val[1] << 8)
                | ((uint32_t)e[i].val[2] << 16)
                | ((uint32_t)e[i].val[3] << 24);
            have_arr = 1;
            break;
        case ENF_TAG_PWM_CCR:
            if (e[i].len != 4u) return ENF_ST_PARAM;
            ccr = (uint32_t)e[i].val[0]
                | ((uint32_t)e[i].val[1] << 8)
                | ((uint32_t)e[i].val[2] << 16)
                | ((uint32_t)e[i].val[3] << 24);
            have_ccr = 1;
            break;
        case ENF_TAG_PWM_DTG:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            dtg = e[i].val[0];
            have_dtg = 1;
            break;
        case ENF_TAG_PWM_INVERT:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            invert = e[i].val[0] ? 1u : 0u;
            have_invert = 1;
            break;
        default:
            break;                      /* the forward-compatible law */
        }
    }
    if (!have_output) {
        return ENF_ST_PARAM;            /* every frame names its output */
    }
    /* A failed quiesce may have left a pattern's hardware ownership
     * unknown. STOP is still useful; do not retune that hardware. Normal
     * MAXPERF alone keeps ordinary non-DMA timer PWM available. */
    if (dev->output_quiesce_fault != 0u && !(have_enable && enable == 0u))
        return ENF_ST_BUSY;
    dev->pwm.last_output = output;
    o = &dev->pwm.out[output];

    /* ---- the STOP frame ------------------------------------------------ */
    if (have_enable && enable == 0u) {
        uint8_t hst = pwm_pattern_halt_channel(dev, output); /* R151 owner law */
        if (hst != ENF_ST_OK) {
            return hst;
        }
        if (o->running) {
            if (dev->port->pwm_stop == NULL) {
                return ENF_ST_PARAM;    /* no engine on this build — honest */
            }
            if (dev->port->pwm_stop(dev->port->ctx, output) != 0) {
                return ENF_ST_PARAM;
            }
            o->running = 0;
        }
        return ENF_ST_OK;               /* stopping a parked pin is a no-op */
    }

    /* ---- the RUN frame: the clock integers ride atomically ------------- */
    if (!have_psc || !have_arr || !have_ccr) {
        return ENF_ST_PARAM;            /* no partial retunes on the wire */
    }
    if (arr < 1u) {
        return ENF_ST_PARAM;            /* a 1-tick period has no duty left */
    }
    if ((ENF_PWM_BOARD[output].flags & ENF_PWM_FLAG_WIDE32) == 0u
            && arr > 0xFFFFu) {
        return ENF_ST_PARAM;            /* the register is 16-bit — refuse,
                                         * never truncate the host's plan */
    }
    if (ccr > arr + 1u) {
        return ENF_ST_PARAM;            /* CCR = ARR+1 is the legal 100% */
    }
    if (dev->port->pwm_apply == NULL) {
        return ENF_ST_PARAM;            /* no engine on this build — honest */
    }
    if (!have_dtg) {
        dtg = o->dtg;                   /* the R278 law: absent = keep */
    }
    if (!have_invert) {
        invert = o->invert;
    }
    {
        uint8_t hst = pwm_pattern_halt_channel(dev, output); /* R151 owner law */
        if (hst != ENF_ST_OK) {
            return hst;
        }
    }
    if (dev->port->pwm_apply(dev->port->ctx, output, psc, arr, ccr,
                             dtg, invert) != 0) {
        return ENF_ST_PARAM;            /* the port refused — state untouched */
    }
    o->psc = psc;
    o->arr = arr;
    o->ccr = ccr;
    o->dtg = dtg;
    o->invert = invert;
    o->configured = 1;
    o->running = 1;
    /* the shared-counter law: the timer's PSC/ARR are NOW these values
     * for every sibling output too (their CCRs stay theirs). */
    {
        uint8_t k;
        for (k = 0; k < ENF_PWM_OUTPUT_COUNT; k++) {
            if (k != output
                    && ENF_PWM_BOARD[k].timer == ENF_PWM_BOARD[output].timer) {
                dev->pwm.out[k].psc = psc;
                dev->pwm.out[k].arr = arr;
            }
        }
    }
    return ENF_ST_OK;
}

/* =====================================================================
 * R151: the pattern command cores (docs/PWM_PATTERN_DESIGN.md). The
 * DAC two-command idiom over the PWM board law: SET_PWM_PATTERN
 * stores the plan; SET_PWM_PATTERN_DATA streams the CCR table; the
 * completed table applies atomically through the port. THE OWNER
 * LAW: a (timer, channel) has exactly one driver — a static SET_PWM
 * halts a running pattern on its channel, a completing pattern
 * clears static-running on its channel (the echo never claims a
 * duty the pin is no longer holding).
 * ===================================================================== */

/* Stop an applied (running, held, or possibly armed) pattern on the
 * addressed timer/channel. A staged plan alone is not hardware ownership.
 * Returns ENF_ST_OK or the port's refusal as ENF_ST_PARAM. */
static uint8_t pwm_pattern_halt_channel(ENF_Device *dev, uint8_t output)
{
    uint8_t k;
    for (k = 0; k < ENF_PWM_OUTPUT_COUNT; k++) {
        ENF_PwmPattern *q = &dev->pwm.pat[k];
        if (!q->running && !q->hardware_owned) {
            continue;
        }
        if (ENF_PWM_BOARD[k].timer != ENF_PWM_BOARD[output].timer
                || ENF_PWM_BOARD[k].channel != ENF_PWM_BOARD[output].channel) {
            continue;
        }
        if (dev->port->pwm_pattern_stop == NULL ||
            dev->port->pwm_pattern_stop(dev->port->ctx, k) != 0) {
            dev->output_quiesce_fault = 1u;
            return ENF_ST_PARAM;
        }
        q->running = 0;
        q->hardware_owned = 0u;
        if (dev->pwm.pat_staging_output != k || q->received >= q->points)
            q->hold_start = 0u;
    }
    return ENF_ST_OK;
}

uint16_t ENF_PwmPatternEcho(const ENF_PwmState *pwm, uint8_t output,
                            uint8_t *out, uint16_t cap)
{
    const ENF_PwmPattern *q;
    uint16_t n = 0;
    if (pwm == NULL || out == NULL || output >= ENF_PWM_OUTPUT_COUNT) {
        return 0;
    }
    q = &pwm->pat[output];
    /* the byte sum: u8 + u16 + u32 + u16 + u16 + u32 + u8
     * = 3 + 4 + 6 + 4 + 4 + 6 + 3 = 30 (never truncated silently) */
    if (cap < 30u) {
        return 0;
    }
    out[n++] = ENF_TAG_PWM_E_OUTPUT;
    out[n++] = 1u;
    out[n++] = output;
    out[n++] = ENF_TAG_PWM_E_PSC;
    out[n++] = 2u;
    out[n++] = (uint8_t)(q->psc & 0xFFu);
    out[n++] = (uint8_t)(q->psc >> 8);
    out[n++] = ENF_TAG_PWM_E_ARR;
    out[n++] = 4u;
    out[n++] = (uint8_t)(q->arr & 0xFFu);
    out[n++] = (uint8_t)((q->arr >> 8) & 0xFFu);
    out[n++] = (uint8_t)((q->arr >> 16) & 0xFFu);
    out[n++] = (uint8_t)(q->arr >> 24);
    out[n++] = ENF_TAG_PAT_E_POINTS;
    out[n++] = 2u;
    out[n++] = (uint8_t)(q->points & 0xFFu);
    out[n++] = (uint8_t)(q->points >> 8);
    out[n++] = ENF_TAG_PAT_E_RECEIVED;
    out[n++] = 2u;
    out[n++] = (uint8_t)(q->received & 0xFFu);
    out[n++] = (uint8_t)(q->received >> 8);
    out[n++] = ENF_TAG_PAT_E_SUM;
    out[n++] = 4u;
    out[n++] = (uint8_t)(q->sum & 0xFFu);
    out[n++] = (uint8_t)((q->sum >> 8) & 0xFFu);
    out[n++] = (uint8_t)((q->sum >> 16) & 0xFFu);
    out[n++] = (uint8_t)(q->sum >> 24);
    out[n++] = ENF_TAG_PAT_E_RUNNING;
    out[n++] = 1u;
    out[n++] = q->running ? 1u : 0u;
    /* R189: additive finite-repeat + held-sync echo tags (omitted at 0 so
     * circular default echoes stay byte-exact with R151/R152 goldens). */
    if (q->repeat_count != 0u && (uint32_t)n + 4u <= cap) {
        out[n++] = ENF_TAG_PAT_E_REPEAT;
        out[n++] = 2u;
        out[n++] = (uint8_t)(q->repeat_count & 0xFFu);
        out[n++] = (uint8_t)(q->repeat_count >> 8);
    }
    if (q->hold_start != 0u && (uint32_t)n + 3u <= cap) {
        out[n++] = ENF_TAG_PAT_E_HOLD;
        out[n++] = 1u;
        out[n++] = 1u;
    }
    return n;
}

uint8_t ENF_PwmPatternCommand(ENF_Device *dev, const uint8_t *payload,
                              uint16_t len)
{
    ENF_TlvEntry e[12];
    int n = ENF_TlvParse(payload, len, e, 12);
    int i;
    uint8_t have_output = 0, output = 0;
    uint8_t have_enable = 0, enable = 1;
    uint8_t have_psc = 0, have_arr = 0, have_points = 0;
    uint8_t have_dtg = 0, have_invert = 0;
    uint16_t psc = 0, points = 0, repeat_count = 0;
    uint32_t arr = 0;
    uint8_t dtg = 0, invert = 0, hold_start = 0;
    ENF_PwmPattern *q;
    uint8_t k;

    if (dev == NULL || dev->port == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (n <= 0) {
        return ENF_ST_BAD_LEN;
    }
    for (i = 0; i < n; i++) {
        switch (e[i].tag) {
        case ENF_TAG_PWM_OUTPUT:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            if (e[i].val[0] >= ENF_PWM_OUTPUT_COUNT) return ENF_ST_PARAM;
            output = e[i].val[0];
            have_output = 1;
            break;
        case ENF_TAG_PWM_ENABLE:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            enable = e[i].val[0] ? 1u : 0u;
            have_enable = 1;
            break;
        case ENF_TAG_PWM_PSC:
            if (e[i].len != 2u) return ENF_ST_PARAM;
            psc = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_psc = 1;
            break;
        case ENF_TAG_PWM_ARR:
            if (e[i].len != 4u) return ENF_ST_PARAM;
            arr = (uint32_t)e[i].val[0]
                | ((uint32_t)e[i].val[1] << 8)
                | ((uint32_t)e[i].val[2] << 16)
                | ((uint32_t)e[i].val[3] << 24);
            have_arr = 1;
            break;
        case ENF_TAG_PWM_DTG:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            dtg = e[i].val[0];
            have_dtg = 1;
            break;
        case ENF_TAG_PWM_INVERT:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            invert = e[i].val[0] ? 1u : 0u;
            have_invert = 1;
            break;
        case ENF_TAG_PAT_POINTS:
            if (e[i].len != 2u) return ENF_ST_PARAM;
            points = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_points = 1;
            break;
        case ENF_TAG_PAT_REPEAT:
            if (e[i].len != 2u) return ENF_ST_PARAM;
            repeat_count = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            break;
        case ENF_TAG_PAT_HOLD:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            if (e[i].val[0] > 1u) return ENF_ST_PARAM;
            hold_start = e[i].val[0];
            break;
        default:
            break;                      /* the forward-compatible law */
        }
    }
    if (!have_output) {
        return ENF_ST_PARAM;
    }
    /* Pattern uploads/held starts can occupy DMA; allow STOP but do not
     * mutate a staged plan while MAXPERF or an output fault is active. */
    if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&
        !(have_enable && enable == 0u))
        return ENF_ST_BUSY;
    dev->pwm.last_pat_output = output;
    q = &dev->pwm.pat[output];

    /* ---- the STOP frame ------------------------------------------------ */
    if (have_enable && enable == 0u) {
        if (q->running || q->hardware_owned) {
            if (dev->port->pwm_pattern_stop == NULL ||
                dev->port->pwm_pattern_stop(dev->port->ctx, output) != 0) {
                dev->output_quiesce_fault = 1u;
                return ENF_ST_PARAM;
            }
            q->running = 0;
            q->hardware_owned = 0u;
        }
        q->hold_start = 0u;             /* cancel a staged hold as well */
        return ENF_ST_OK;               /* stopping a silent pattern is a no-op */
    }

    /* ---- the RUN frame: the plan, atomically (the table follows) ------- */
    if ((ENF_PWM_BOARD[output].flags & ENF_PWM_FLAG_PATTERN) == 0u) {
        return ENF_ST_PARAM;            /* no DMA path on this timer (TIM12) */
    }
    if (!have_psc || !have_arr || !have_points) {
        return ENF_ST_PARAM;            /* no partial plans on the wire */
    }
    if (points < 1u || (uint32_t)points > ENF_PAT_MAX_POINTS) {
        return ENF_ST_PARAM;
    }
    /* R189: finite DMA_NORMAL burst unrolls repeat_count x points + 1 idle
     * guard word (active=seq[0], preload=seq[1], DMA=seq[2..M] = M-1 words).
     * Refuse honestly when M-1 > ENF_PAT_MAX_POINTS (host chunks bigger R). */
    if (repeat_count > 0u && points > 1u
            && ((uint32_t)repeat_count * (uint32_t)points) > ((uint32_t)ENF_PAT_MAX_POINTS + 1u)) {
        return ENF_ST_PARAM;
    }
    if (arr < 1u) {
        return ENF_ST_PARAM;
    }
    if ((ENF_PWM_BOARD[output].flags & ENF_PWM_FLAG_WIDE32) == 0u
            && arr > 0xFFFFu) {
        return ENF_ST_PARAM;
    }
    if (!have_dtg) {
        dtg = dev->pwm.out[output].dtg; /* the R278 law: absent = keep */
    }
    if (!have_invert) {
        invert = dev->pwm.out[output].invert;
    }
    q->psc = psc;
    q->arr = arr;
    q->points = points;
    q->dtg = dtg;
    q->invert = invert;
    q->repeat_count = repeat_count;
    q->hold_start = hold_start;
    q->configured = 1;
    q->received = 0;
    q->sum = 2166136261u;               /* the FNV-1a offset basis */
    /* the staging table changes owner: any other output's half-done
     * upload restarts (a RUNNING table lives in the port — untouched) */
    dev->pwm.pat_staging_output = output;
    for (k = 0; k < ENF_PWM_OUTPUT_COUNT; k++) {
        if (k != output) {
            dev->pwm.pat[k].received = 0;
        }
    }
    return ENF_ST_OK;
}

uint8_t ENF_PwmPatternDataCommand(ENF_Device *dev, const uint8_t *payload,
                                  uint16_t len)
{
    uint8_t output;
    uint16_t count, k;
    ENF_PwmPattern *q;
    if (dev == NULL || dev->port == NULL || payload == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (len < 4u) {
        return ENF_ST_BAD_LEN;
    }
    if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)
        return ENF_ST_BUSY;
    output = payload[0];
    if (output >= ENF_PWM_OUTPUT_COUNT) {
        return ENF_ST_PARAM;
    }
    /* R681: payload[1] was a reserved pad that had to be zero. It now
     * carries the continuation flag, and 0x00 still means exactly what
     * it always meant, so a pre-R681 host is unchanged. Anything
     * outside the three known values is still refused -- an unknown
     * flag is a host we do not understand, not a pad to ignore. */
    if (payload[1] != ENF_PAT_CHUNK_LEGACY
        && payload[1] != ENF_PAT_CHUNK_MORE
        && payload[1] != ENF_PAT_CHUNK_FINAL) {
        return ENF_ST_PARAM;
    }
    count = (uint16_t)(payload[2] | ((uint16_t)payload[3] << 8));
    if (count == 0u || (uint32_t)4u + (uint32_t)count * 4u != len) {
        return ENF_ST_BAD_LEN;          /* the frame IS its count — no slack */
    }
    dev->pwm.last_pat_output = output;
    q = &dev->pwm.pat[output];
    if (!q->configured || dev->pwm.pat_staging_output != output) {
        return ENF_ST_ORDER;            /* a table without its plan (or the
                                         * staging moved to another output) */
    }
    if ((uint32_t)q->received + count > q->points) {
        return ENF_ST_PARAM;            /* more words than the plan holds */
    }
    for (k = 0; k < count; k++) {
        const uint8_t *w = payload + 4u + 4u * k;
        uint32_t v = (uint32_t)w[0]
            | ((uint32_t)w[1] << 8)
            | ((uint32_t)w[2] << 16)
            | ((uint32_t)w[3] << 24);
        if (v > q->arr + 1u) {
            return ENF_ST_PARAM;        /* CCR = ARR+1 is the legal 100% */
        }
        dev->pwm.pat_table[q->received + k] = v;
    }
    /* FNV-1a over the uploaded LE byte stream (the host verifies the
     * CONTENT from the echo, not just the counts) */
    {
        uint32_t h = q->sum;
        uint32_t b;
        for (b = 0; b < (uint32_t)count * 4u; b++) {
            h ^= (uint32_t)payload[4u + b];
            h = h * 16777619u;
        }
        q->sum = h;
    }
    q->received = (uint16_t)(q->received + count);

    /* R681: now that the host can SAY which chunk is the last one, a
     * disagreement is detectable here instead of as a transfer that
     * never completes. FINAL that does not fill the plan is a
     * TRUNCATED upload; MORE that already filled it means the host is
     * still sending. Either way the table is left incomplete and
     * stopped -- never applied half-written. */
    if (payload[1] == ENF_PAT_CHUNK_FINAL && q->received != q->points) {
        return ENF_ST_PARAM;
    }
    if (payload[1] == ENF_PAT_CHUNK_MORE && q->received == q->points) {
        return ENF_ST_PARAM;
    }

    if (q->received == q->points) {
        /* the table is COMPLETE: the port applies it (its law: halt
         * whatever drives this channel, copy to the rotated DMA
         * buffer, clean the D-cache, arm timer+DMA). A refusal
         * leaves the pattern stopped — never a silent no-start. */
        uint8_t requested_hold = q->hold_start;
        uint8_t hst = pwm_pattern_halt_channel(dev, output);
        uint8_t m;
        if (hst != ENF_ST_OK) {
            return hst;
        }
        /* A new plan can be uploaded while older hardware is held. Halting
         * the old owner must not erase the new plan's requested hold. */
        q->hold_start = requested_hold;
        if (dev->port->pwm_pattern_apply_ex != NULL) {
            q->hardware_owned = 1u; /* a failed apply can be partial */
            if (dev->port->pwm_pattern_apply_ex(dev->port->ctx, output,
                    dev->pwm.pat_table, q->points, q->psc, q->arr,
                    q->dtg, q->invert, q->repeat_count, q->hold_start) != 0) {
                q->running = 0;
                q->hold_start = 0;
                dev->output_quiesce_fault = 1u;
                return ENF_ST_PARAM;
            }
        } else {
            if (q->repeat_count != 0u || q->hold_start != 0u) {
                q->running = 0;
                q->hold_start = 0;
                return ENF_ST_UNSUPPORTED;
            }
            if (dev->port->pwm_pattern_apply == NULL) {
                return ENF_ST_PARAM;
            }
            q->hardware_owned = 1u; /* a failed apply can be partial */
            if (dev->port->pwm_pattern_apply(dev->port->ctx, output,
                    dev->pwm.pat_table, q->points, q->psc, q->arr,
                    q->dtg, q->invert) != 0) {
                q->running = 0;
                dev->output_quiesce_fault = 1u;
                return ENF_ST_PARAM;
            }
        }
        q->running = q->hold_start ? 0u : 1u;
        /* the owner law: the channel's static state is no longer
         * "driving a held duty" (its pin may stay enabled by the
         * pattern — the pattern echo carries that truth) */
        for (m = 0; m < ENF_PWM_OUTPUT_COUNT; m++) {
            if (ENF_PWM_BOARD[m].timer == ENF_PWM_BOARD[output].timer
                    && ENF_PWM_BOARD[m].channel == ENF_PWM_BOARD[output].channel) {
                dev->pwm.out[m].running = 0;
                dev->pwm.out[m].psc = q->psc;
                dev->pwm.out[m].arr = q->arr;
            }
            /* Only the SAME compare channel aliases another output
             * (TIM17 CH1/CH1N). Distinct channels may share update-DMA
             * on the same timer when the port accepts a held group. */
            if (m != output
                    && ENF_PWM_BOARD[m].timer == ENF_PWM_BOARD[output].timer
                    && ENF_PWM_BOARD[m].channel == ENF_PWM_BOARD[output].channel
                    && (dev->pwm.pat[m].running || dev->pwm.pat[m].hardware_owned)) {
                dev->pwm.pat[m].running = 0;
                dev->pwm.pat[m].hardware_owned = 0u;
                dev->pwm.pat[m].hold_start = 0u;
            }
        }
    }
    return ENF_ST_OK;
}

uint8_t ENF_PwmSyncStartCommand(ENF_Device *dev, const uint8_t *payload,
                                uint16_t len, uint8_t *started_mask_out)
{
    uint8_t mask;
    uint8_t started;
    uint8_t m;
    if (started_mask_out != NULL) {
        *started_mask_out = 0u;
    }
    if (dev == NULL || dev->port == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (payload == NULL || len != 1u) {
        return ENF_ST_BAD_LEN;
    }
    if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)
        return ENF_ST_BUSY;
    if (dev->port->pwm_pattern_sync_start == NULL) {
        return ENF_ST_UNSUPPORTED;
    }
    mask = payload[0];
    started = dev->port->pwm_pattern_sync_start(dev->port->ctx, mask);
    for (m = 0; m < ENF_PWM_OUTPUT_COUNT; m++) {
        if ((started & (uint8_t)(1u << m)) != 0u) {
            ENF_PwmPattern *q = &dev->pwm.pat[m];
            if (dev->pwm.pat_staging_output != m || q->received >= q->points)
                q->hold_start = 0u;
            q->running = 1u;
            q->hardware_owned = 1u;
        }
    }
    if (started_mask_out != NULL) {
        *started_mask_out = started;
    }
    return ENF_ST_OK;
}

void ENF_PwmPoll(ENF_Device *dev)
{
    uint8_t m;
    if (dev == NULL || dev->port == NULL || dev->port->pwm_pattern_is_running == NULL) {
        return;
    }
    for (m = 0; m < ENF_PWM_OUTPUT_COUNT; m++) {
        ENF_PwmPattern *q = &dev->pwm.pat[m];
        if (q->running && q->repeat_count != 0u) {
            if (!dev->port->pwm_pattern_is_running(dev->port->ctx, m)) {
                q->running = 0u;
            }
        }
    }
}
