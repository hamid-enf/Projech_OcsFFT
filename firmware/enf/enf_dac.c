/*
 * enf_dac.c — R282m: the AWG command core (the portable half of his
 * «هر دو دک» order).
 *
 * THE DIVISION OF LAW (the R280 FFT pattern): this file owns the PROTOCOL
 * — the TLV parse, the table store, the completion law, the echo — and
 * never touches a register. The port owns the hardware (its dac_apply /
 * dac_stop hooks: the timer, the DMA, the DAC channel) and is called the
 * moment the last chunk completes the table. A build without an engine
 * (NULL hooks) answers ST_PARAM honestly — the command never pretends.
 *
 * THE CLOCK LAW (his calculation order): the host sends INTEGERS (N,
 * PSC, ARR) solved by the C# Core planner; the device obeys them
 * verbatim and echoes its own state. The exactness of the output
 * frequency lives in those integers (f = K·TIMxCLK/((PSC+1)(ARR+1)·N)),
 * never in bent samples — the R229 law, now on the wire.
 *
 * THE BUFFER LAW (his «طول آرایه‌ای که در سخت افزار تعریف میشه»): the
 * table is EXACTLY ENF_DAC_MAX_POINTS (4096) u16 codes per channel —
 * 8192 bytes each, 16 KiB total, static, no heap, no growth. A frame
 * fills `received` codes at its own cursor; the completing frame hands
 * the WHOLE table to the port (which copies it into its DMA buffer,
 * cleans the D-cache over it, and arms NDTR = N — the port's law).
 */

#include "enf_internal.h"

/* ---- the echo (the device's OWN state, CRC'd by the caller) ------------ */

uint16_t ENF_DacEcho(const ENF_DacState *dac, uint8_t channel,
                     uint8_t *out, uint16_t cap)
{
    const ENF_DacChannel *c;
    uint16_t o = 0;
    if (dac == NULL || out == NULL || channel >= ENF_DAC_CHANNELS) {
        return 0;
    }
    c = &dac->ch[channel];
    /* the byte sum: 4 x (tag+len+u16) + 2 x (tag+len+u8) = 22 (R118
     * added the E_SYNCED u8; an older host skips the unknown tag by the
     * TLV law — the echo stays forward-compatible both ways). */
    if (cap < 22u) {
        return 0;                       /* the echo never truncates silently */
    }
    out[o++] = ENF_TAG_DAC_E_POINTS;
    out[o++] = 2u;
    out[o++] = (uint8_t)(c->points & 0xFFu);
    out[o++] = (uint8_t)(c->points >> 8);
    out[o++] = ENF_TAG_DAC_E_PSC;
    out[o++] = 2u;
    out[o++] = (uint8_t)(c->psc & 0xFFu);
    out[o++] = (uint8_t)(c->psc >> 8);
    out[o++] = ENF_TAG_DAC_E_ARR;
    out[o++] = 2u;
    out[o++] = (uint8_t)(c->arr & 0xFFu);
    out[o++] = (uint8_t)(c->arr >> 8);
    out[o++] = ENF_TAG_DAC_E_RECEIVED;
    out[o++] = 2u;
    out[o++] = (uint8_t)(c->received & 0xFFu);
    out[o++] = (uint8_t)(c->received >> 8);
    out[o++] = ENF_TAG_DAC_E_RUNNING;
    out[o++] = 1u;
    out[o++] = c->running ? 1u : 0u;
    out[o++] = ENF_TAG_DAC_E_SYNCED;    /* R118: the last SYNC's restart mask */
    out[o++] = 1u;
    out[o++] = dac->sync_mask;
    return o;
}

/* ---- the command -------------------------------------------------------- */

/* R670 (A-FW-07): the proof-based exit from the output-quiesce latch.
 *
 * The latch is set when a stop or apply FAILED, or when a required stop
 * was missing -- i.e. when the firmware stopped being able to say what
 * the pins are doing. Nine sites raise it. Before this round nothing
 * lowered it, anywhere, so a single failed stop disabled ADC START, LA
 * arm, MAXPERF entry and every PWM enable for the remaining life of the
 * session. The header said "until a complete device AND port reset",
 * which described the implementation rather than any physical necessity:
 * the hardware is not broken, the firmware merely lost track of it.
 *
 * Recovery is therefore not "clear the flag". It is: command a stop on
 * every output this port exposes, and lower the latch only if every one
 * of those commands reports success. Then ownership is known again --
 * known to be stopped -- which is precisely the state the latch was
 * waiting for. A port missing a stop entry point proves nothing and
 * keeps the latch.
 *
 * Returns 1 if the latch is now clear, 0 if it stands. */
uint8_t ENF_OutputQuiesceRecover(ENF_Device *dev)
{
    uint8_t ch;
    uint8_t out;
    if (dev == NULL) {
        return 0u;
    }
    if (dev->output_quiesce_fault == 0u) {
        return 1u;
    }
    if (dev->port == NULL) {
        return 0u;
    }

    /* Every DAC channel: a channel that is not running still gets the
     * stop commanded, because `running` is exactly the bookkeeping the
     * fault says may be wrong. */
    if (dev->port->dac_stop == NULL) {
        return 0u;
    }
    for (ch = 0u; ch < (uint8_t)ENF_DAC_CHANNELS; ch++) {
        if (dev->port->dac_stop(dev->port->ctx, ch) != 0) {
            return 0u;
        }
        dev->dac.ch[ch].running = 0u;
    }

    /* Every PWM output, pattern engine included. */
    if (dev->port->pwm_stop == NULL) {
        return 0u;
    }
    for (out = 0u; out < (uint8_t)ENF_PWM_OUTPUT_COUNT; out++) {
        if (dev->port->pwm_stop(dev->port->ctx, out) != 0) {
            return 0u;
        }
        dev->pwm.out[out].running = 0u;
        if (dev->port->pwm_pattern_stop != NULL) {
            if (dev->port->pwm_pattern_stop(dev->port->ctx, out) != 0) {
                return 0u;
            }
        }
        dev->pwm.pat[out].running = 0u;
    }

    /* Every output this port can reach reported a clean stop. The
     * firmware knows what the pins are doing again. */
    dev->output_quiesce_fault = 0u;
    return 1u;
}

uint8_t ENF_DacCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len)
{
    ENF_TlvEntry e[8];
    int n = ENF_TlvParse(payload, len, e, 8);
    int i;
    uint8_t have_channel = 0, channel = 0;
    uint8_t have_enable = 0, enable = 1;
    uint8_t have_points = 0, have_psc = 0, have_arr = 0;
    uint8_t have_sync = 0;              /* R118 */
    uint8_t have_buffer = 0, buffer_mode = 2u; /* 0=OFF, 1=ON, 2=Auto */
    uint16_t points = 0, psc = 0, arr = 0;
    uint32_t target_mhz = 0;
    ENF_DacChannel *c;

    if (dev == NULL || dev->port == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (n <= 0) {
        return ENF_ST_BAD_LEN;          /* the parser's law: 0 = structural */
    }
    for (i = 0; i < n; i++) {
        switch (e[i].tag) {
        case ENF_TAG_DAC_CHANNEL:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            if (e[i].val[0] >= ENF_DAC_CHANNELS) return ENF_ST_PARAM;
            channel = e[i].val[0];
            have_channel = 1;
            break;
        case ENF_TAG_DAC_ENABLE:
            if (e[i].len != 1u) return ENF_ST_PARAM;
            enable = e[i].val[0] ? 1u : 0u;
            have_enable = 1;
            break;
        case ENF_TAG_DAC_POINTS: {
            if (e[i].len != 2u) return ENF_ST_PARAM;
            points = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_points = 1;
            break;
        }
        case ENF_TAG_DAC_PSC: {
            if (e[i].len != 2u) return ENF_ST_PARAM;
            psc = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_psc = 1;
            break;
        }
        case ENF_TAG_DAC_ARR: {
            if (e[i].len != 2u) return ENF_ST_PARAM;
            arr = (uint16_t)(e[i].val[0] | ((uint16_t)e[i].val[1] << 8));
            have_arr = 1;
            break;
        }
        case ENF_TAG_DAC_TARGET_MHZ: {
            if (e[i].len != 4u) return ENF_ST_PARAM;
            target_mhz = (uint32_t)e[i].val[0]
                       | ((uint32_t)e[i].val[1] << 8)
                       | ((uint32_t)e[i].val[2] << 16)
                       | ((uint32_t)e[i].val[3] << 24);
            break;
        }
        case ENF_TAG_DAC_SYNC: {
            if (e[i].len != 1u || e[i].val[0] == 0u) return ENF_ST_PARAM;
            have_sync = 1;
            break;
        }
        case ENF_TAG_DAC_BUFFER: {
            if (e[i].len != 1u || e[i].val[0] > 2u) return ENF_ST_PARAM;
            buffer_mode = e[i].val[0];
            have_buffer = 1;
            break;
        }
        default:
            break;                      /* the forward-compatible law */
        }
    }
    /* A completed upload or SYNC can start a competing DMA engine. Keep
     * staged state untouched while LA owns MAXPERF or output state is
     * unknown; STOP remains available as a best-effort safety action. */
    if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&
        (have_sync || !(have_channel && have_enable && enable == 0u && !have_points)))
        return ENF_ST_BUSY;

    /* ---- the SYNC frame (R118): channel-less by design --------------- */
    if (have_sync) {
        /* one frame, one intent: a sync tag riding a config or stop
         * frame refuses rather than half-obeying both. */
        if (have_points || (have_enable && enable == 0u)) {
            return ENF_ST_PARAM;
        }
        if (dev->port->dac_sync_all == NULL) {
            return ENF_ST_PARAM;        /* no engine on this build — honest */
        }
        {
            int mask = dev->port->dac_sync_all(dev->port->ctx);
            if (mask < 0) {
                return ENF_ST_PARAM;    /* the port refused — never invent a mask */
            }
            dev->dac.sync_mask = (uint8_t)mask;
            /* the echo's per-channel integers belong to this channel for
             * a sync frame; the MASK is the sync's own truth. */
            dev->dac.last_channel = 0u;
            return ENF_ST_OK;
        }
    }
    if (!have_channel) {
        return ENF_ST_PARAM;            /* every (non-sync) frame names its channel */
    }
    dev->dac.last_channel = channel;
    c = &dev->dac.ch[channel];

    /* ---- the STOP frame ------------------------------------------------ */
    /* R670 (A-FW-07): a successful stop of every output is what turns
     * "ownership unknown" back into "ownership known". See
     * ENF_OutputQuiesceRecover below; it runs at the end of this frame. */
    if (have_enable && enable == 0u && !have_points) {
        /* Always pass an explicit STOP to the port. The protocol's running
         * flag only tracks uploaded tables: the boot TestTones can still be
         * driving PA4/PA5 while c->running == 0. A successful no-op ACK
         * without calling the port used to leave that physical output on. */
        if (dev->port->dac_stop == NULL ||
            dev->port->dac_stop(dev->port->ctx, channel) != 0) {
            dev->output_quiesce_fault = 1u;
            return ENF_ST_PARAM;
        }
        c->running = 0;
        /* R670 (A-FW-07): an explicit STOP that succeeds is the host
         * asking for quiescence and getting it. If every other output
         * is stoppable too, the unknown is over -- so try. A failure
         * here changes nothing; the latch simply stands. */
        if (dev->output_quiesce_fault != 0u) {
            (void)ENF_OutputQuiesceRecover(dev);
        }
        return ENF_ST_OK;
    }

    /* ---- the CONFIG frame: arm the receiver ---------------------------- */
    if (have_points) {
        if (!have_psc || !have_arr) {
            return ENF_ST_PARAM;        /* the clock integers ride with N */
        }
        if (points < 16u || points > ENF_DAC_MAX_POINTS) {
            return ENF_ST_PARAM;
        }
        if (c->running) {
            /* A failed/missing reconfiguration stop leaves ownership unknown;
             * retain the old state and do not stage a misleading new plan. */
            if (dev->port->dac_stop == NULL ||
                dev->port->dac_stop(dev->port->ctx, channel) != 0) {
                dev->output_quiesce_fault = 1u;
                return ENF_ST_BUSY;
            }
            c->running = 0;
        }
        c->points = points;
        c->psc = psc;
        c->arr = arr;
        c->target_mhz = target_mhz;
        c->buffer_mode = have_buffer ? buffer_mode : 2u;
        c->received = 0;
        c->configured = 1;
        return ENF_ST_OK;
    }

    if (have_buffer) {
        c->buffer_mode = buffer_mode;
        if (dev->port->dac_set_buffer != NULL) {
            dev->port->dac_set_buffer(dev->port->ctx, channel, c->buffer_mode);
        }
        return ENF_ST_OK;
    }

    return ENF_ST_PARAM;                /* a frame that is neither stop nor config */
}

/* ---- the DATA plane (0x18): a BINARY frame ------------------------------
 * [channel u8][pad u8 = 0][count u16 LE][count x u16 LE codes] — the TLV
 * length byte cannot carry a table chunk (255 max), so the data rides its
 * own frame shape. The device appends at ITS OWN cursor; the echo's
 * received-count is the progress truth the host verifies per frame. */
uint8_t ENF_DacDataCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len)
{
    uint8_t channel;
    uint16_t count, k;
    ENF_DacChannel *c;
    if (dev == NULL || dev->port == NULL || payload == NULL) {
        return ENF_ST_BAD_CMD;
    }
    if (len < 4u) {
        return ENF_ST_BAD_LEN;
    }
    if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)
        return ENF_ST_BUSY;
    channel = payload[0];
    if (channel >= ENF_DAC_CHANNELS || payload[1] != 0u) {
        return ENF_ST_PARAM;
    }
    count = (uint16_t)(payload[2] | ((uint16_t)payload[3] << 8));
    if (count == 0u || (uint32_t)4u + (uint32_t)count * 2u != len) {
        return ENF_ST_BAD_LEN;          /* the frame IS its count — no slack */
    }
    dev->dac.last_channel = channel;
    c = &dev->dac.ch[channel];
    if (!c->configured) {
        return ENF_ST_ORDER;            /* a table without a plan */
    }
    if ((uint32_t)c->received + count > c->points) {
        return ENF_ST_PARAM;            /* more codes than the plan holds */
    }
    for (k = 0; k < count; k++) {
        uint16_t v = (uint16_t)(payload[4u + 2u * k]
                     | ((uint16_t)payload[4u + 2u * k + 1u] << 8));
        c->table[c->received + k] = v;
    }
    c->received = (uint16_t)(c->received + count);

    if (c->received == c->points) {
        /* the table is COMPLETE: the port applies it (its law: copy to
         * the DMA buffer, clean the D-cache over it, NDTR = N, timer +
         * DMA + DAC armed). A refusal leaves the channel stopped and the
         * command answers ST_PARAM — never a silent no-start. */
        if (dev->port->dac_apply == NULL) {
            return ENF_ST_PARAM;
        }
        if (dev->port->dac_set_buffer != NULL) {
            dev->port->dac_set_buffer(dev->port->ctx, channel, c->buffer_mode);
        }
        if (dev->port->dac_apply(dev->port->ctx, channel,
                                 c->table, c->points, c->psc, c->arr) != 0) {
            c->running = 0;
            /* The callback may have started some hardware before failing. */
            dev->output_quiesce_fault = 1u;
            return ENF_ST_PARAM;
        }
        c->running = 1;
    }
    return ENF_ST_OK;
}
