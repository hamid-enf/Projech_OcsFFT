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
    dev->pwm.last_output = output;
    o = &dev->pwm.out[output];

    /* ---- the STOP frame ------------------------------------------------ */
    if (have_enable && enable == 0u) {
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
