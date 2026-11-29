/*
 * enf_logic.c — the LOGIC CAPTURE engine's portable half (R160).
 *
 * WHY THIS FILE EXISTS
 * The PC's Logic Analyzer could only ever look at synthetic captures: the
 * firmware had PWM/ADC/DAC engines but no way to sample a PORT. This is the
 * missing half — the part that can be reasoned about and tested without a
 * board: the config, its refusals, the trigger search over a captured block,
 * and the run-length compaction that makes a deep record small on the wire.
 *
 * THE PORT OWNS SILICON. It starts a timer at the requested rate, has DMA
 * move GPIOx->IDR into a buffer of the requested depth, and hands blocks
 * back through logic_read(). Everything below is arithmetic on those words —
 * so the same laws can be tested on a PC (tools/mirrors/mirror_r160).
 *
 * HONEST LIMITS (stated, not hidden):
 *   * one port per capture, 16 lanes (the IDR's low half at the board table's
 *     port) — a second port needs a second engine, not a flag;
 *   * the trigger here is a SOFTWARE search over an already-captured block
 *     (the honest label the PC's arm carries too). A hardware trigger that
 *     starts the DMA on a pattern needs the port's comparator (EXTI/analog
 *     watchdog class) and is NOT claimed by this file;
 *   * depth is bounded by the port's buffer (ENF_LogicMaxDepth), and the
 *     refusals below say so instead of truncating silently.
 */

#include "enf.h"
#include "enf_internal.h"

/* ---- the legal window -------------------------------------------------- */

uint32_t ENF_LogicMaxDepth(void)
{
    return ENF_LOGIC_MAX_DEPTH;
}

/* The rate the port can actually clock: the timer ladder's floor and the
 * configured experimental timer ceiling (not a measured DMA/GPIO limit).
 * A request outside it is REFUSED (ENF_ST_PARAM), never
 * rounded euphemistically — the analyzer shows the refusal. */
uint8_t ENF_LogicCheckRate(uint32_t rate_hz)
{
    if (rate_hz < ENF_LOGIC_MIN_RATE || rate_hz > ENF_LOGIC_MAX_RATE) {
        return ENF_ST_PARAM;
    }
    return ENF_ST_OK;
}

/* Mode-aware rate gate: normal requests up to 40 MS/s, including
 * 20/24/30/40 without Max-Perf. Only exact TIM4 / 5 (48 MS/s) requires
 * quiescing competing DMA/SDRAM engines (ADC, DAC, PWM Pattern).
 * The divider is exactly 5 (reported integer rate 48,000,000 Hz); sustained
 * board capture is not verified here. Retired TIM4 / 7 stays blocked. */
uint8_t ENF_LogicCheckRateMode(uint32_t rate_hz, uint8_t maxperf)
{
    if (rate_hz < ENF_LOGIC_MIN_RATE
        || (rate_hz > ENF_LOGIC_MAX_RATE
            && (maxperf == 0u || rate_hz != ENF_LOGIC_MAXPERF_RATE))
        || ENF_LogicSolveTimerRate(ENF_LOGIC_TIM_CLK_HZ, rate_hz, NULL, NULL) == 34285714u) {
        /* Above 40 MS/s only the exact TIM4 / 5 request may arm
         * in Max-Perf. Never quantize a nearby custom request to /5 or
         * expose the retired /7 step. */
        return ENF_ST_PARAM;
    }
    return ENF_ST_OK;
}

/* R174.12: exact TIM4 integer-divisor clock law.
 * TIM4 runs from ENF_LOGIC_TIM_CLK_HZ (240 MHz on STM32H743). Every sample
 * tick is (psc + 1) * (arr + 1) timer clocks, so non-divisor requests (e.g.
 * 3.3 MS/s -> 240 MHz / 73 = 3,287,671 Hz) MUST report and use the true timer
 * rate rather than lying about the sample period on duty-cycle/baud math. */
uint32_t ENF_LogicSolveTimerRate(uint32_t tim_clk_hz, uint32_t requested_hz,
                                 uint32_t *out_psc, uint32_t *out_arr)
{
    uint32_t total, psc, psc_div, period, actual_ticks;
    if (tim_clk_hz == 0u || requested_hz == 0u) {
        if (out_psc != NULL) *out_psc = 0u;
        if (out_arr != NULL) *out_arr = 0u;
        return 0u;
    }
    total = (tim_clk_hz + (requested_hz / 2u)) / requested_hz;
    if (total < 2u) {
        total = 2u;
    }
    psc = (total - 1u) / 65536u;
    if (psc > 65535u) {
        psc = 65535u;
    }
    psc_div = psc + 1u;
    period = (total + (psc_div / 2u)) / psc_div;
    if (period < 2u) {
        period = 2u;
    }
    if (period > 65536u) {
        period = 65536u;
    }
    if (out_psc != NULL) {
        *out_psc = psc;
    }
    if (out_arr != NULL) {
        *out_arr = period - 1u;
    }
    actual_ticks = psc_div * period;
    return (tim_clk_hz + (actual_ticks / 2u)) / actual_ticks;
}

void ENF_LogicDefaults(ENF_LogicConfig *cfg)
{
    if (cfg == NULL) {
        return;
    }
    cfg->rate_hz = 1000000u;
    cfg->depth = 10000u;
    cfg->trigger_mask = 0u;
    cfg->trigger_value = 0u;
    cfg->pre_samples = 0u;
    cfg->groups = ENF_LOGIC_GROUP_BOTH;   /* generic legacy protocol default */
    cfg->maxperf = 0u;
    cfg->lane_mask = 0xFFFFu;             /* R189: all lanes active by default */
    cfg->pull_cfg = 0u;                   /* 0 = floating (No-Pull) default */
}

/* ---- the depth law (R163) --------------------------------------------- *
 * The record lives in the PORT's memory, so the PORT owns the number. This
 * helper asks its capacity hook and falls back to the portable ceiling when
 * the build has no hook (or the hook answers 0). One law, asked in three
 * places: the SET_LOGIC refusal, the echo, and the host's plan.
 */
void ENF_LogicInitDeviceDefaults(ENF_Device *dev)
{
    if (dev == NULL) return;
    ENF_LogicDefaults(&dev->logic);
    if (dev->port != NULL && dev->port->logic_supported_groups != NULL) {
        /* A port with no usable groups remains invalid, rather than falling
         * back to groups that the hardware cannot sample. */
        dev->logic.groups = (uint16_t)(dev->port->logic_supported_groups(dev->port->ctx)
            & ENF_LOGIC_GROUP_BOTH);
    }
}

uint32_t ENF_LogicDepthMax(const ENF_Device *dev, uint16_t groups)
{
    uint32_t max;
    if (ENF_LogicGroupValid(groups) == 0u) {
        return 0u;                       /* no such group: no record at all */
    }
    if (dev != NULL && dev->port != NULL
        && dev->port->logic_supported_groups != NULL
        && (groups & (uint16_t)~dev->port->logic_supported_groups(dev->port->ctx)) != 0u) {
        return 0u;
    }
    if (dev != NULL && dev->port != NULL && dev->port->logic_capacity != NULL) {
        max = dev->port->logic_capacity(dev->port->ctx, groups);
        if (max != 0u) {
            return (max > ENF_LOGIC_MAX_DEPTH) ? ENF_LOGIC_MAX_DEPTH : max;
        }
    }
    return ENF_LOGIC_MAX_DEPTH;
}

/* ---- the config command ------------------------------------------------ */

uint8_t ENF_LogicPrepare(ENF_Device *dev, const uint8_t *payload, uint16_t len,
                         ENF_LogicConfig *prepared)
{
    ENF_TlvEntry entries[12];
    int count, i;
    ENF_LogicConfig next;
    if (dev == NULL || prepared == NULL) {
        return ENF_ST_PARAM;
    }
    if (payload == NULL || len == 0u) {
        return ENF_ST_BAD_LEN;
    }
    count = ENF_TlvParse(payload, len, entries, 12);
    if (count <= 0) {
        return ENF_ST_BAD_LEN;
    }
    next = dev->logic;
    for (i = 0; i < count; i++) {
        const uint8_t *v = entries[i].val;
        switch (entries[i].tag) {
        case ENF_TAG_LOGIC_RATE:
            if (entries[i].len != 4u) {
                return ENF_ST_BAD_LEN;
            }
            next.rate_hz = (uint32_t)v[0] | ((uint32_t)v[1] << 8)
                | ((uint32_t)v[2] << 16) | ((uint32_t)v[3] << 24);
            break;
        case ENF_TAG_LOGIC_DEPTH:
            if (entries[i].len != 4u) {
                return ENF_ST_BAD_LEN;
            }
            next.depth = (uint32_t)v[0] | ((uint32_t)v[1] << 8)
                | ((uint32_t)v[2] << 16) | ((uint32_t)v[3] << 24);
            break;
        case ENF_TAG_LOGIC_TRIGGER:
            if (entries[i].len != 4u) {
                return ENF_ST_BAD_LEN;
            }
            next.trigger_mask = (uint16_t)((uint16_t)v[0] | ((uint16_t)v[1] << 8));
            next.trigger_value = (uint16_t)((uint16_t)v[2] | ((uint16_t)v[3] << 8));
            break;
        case ENF_TAG_LOGIC_PRE:
            if (entries[i].len != 2u) {
                return ENF_ST_BAD_LEN;
            }
            next.pre_samples = (uint16_t)((uint16_t)v[0] | ((uint16_t)v[1] << 8));
            break;
        case ENF_TAG_LOGIC_GROUP:
            if (entries[i].len != 1u) {
                return ENF_ST_BAD_LEN;
            }
            next.groups = (uint16_t)v[0];
            break;
        case ENF_TAG_LOGIC_MAXPERF:
            if (entries[i].len != 1u) {
                return ENF_ST_BAD_LEN;
            }
            if (v[0] > 1u) {
                return ENF_ST_PARAM;
            }
            next.maxperf = v[0];
            break;
        case ENF_TAG_LOGIC_LANE_MASK:
            if (entries[i].len != 2u) {
                return ENF_ST_BAD_LEN;
            }
            next.lane_mask = (uint16_t)((uint16_t)v[0] | ((uint16_t)v[1] << 8));
            if (next.lane_mask == 0u) {
                return ENF_ST_PARAM;
            }
            break;
        case ENF_TAG_LOGIC_PULL:
            if (entries[i].len != 4u) {
                return ENF_ST_BAD_LEN;
            }
            next.pull_cfg = (uint32_t)v[0] | ((uint32_t)v[1] << 8)
                | ((uint32_t)v[2] << 16) | ((uint32_t)v[3] << 24);
            break;
        default:
            /* the forward-compatible law: an unknown tag is skipped */
            break;
        }
    }
    /* A failed ADC freeze leaves competing DMA ownership unknown. Inline
     * MAXPERF must not bypass the explicit quiesce command's refusal. */
    if (dev->engine_freeze_fault && next.maxperf != 0u) return ENF_ST_BUSY;
    if (ENF_LogicCheckRateMode(next.rate_hz, next.maxperf) != ENF_ST_OK) {
        return ENF_ST_PARAM;
    }
    /* R174.12: resolve to exact TIM4 integer divisor rate so the echo and
     * block headers always report the true silicon sampling frequency. */
    next.rate_hz = ENF_LogicSolveTimerRate(ENF_LOGIC_TIM_CLK_HZ, next.rate_hz,
                                           NULL, NULL);
    if (ENF_LogicCheckRateMode(next.rate_hz, next.maxperf) != ENF_ST_OK) {
        return ENF_ST_PARAM;
    }
    if (next.depth < 16u || next.depth > ENF_LogicMaxDepth()) {
        return ENF_ST_PARAM;
    }
    if (next.pre_samples >= next.depth) {
        return ENF_ST_PARAM;
    }
    /* the trigger's VALUE bits must live inside its MASK (a bit outside the
     * mask asks for a level nothing compares) */
    if ((next.trigger_value & (uint16_t)~next.trigger_mask) != 0u) {
        return ENF_ST_PARAM;
    }
    /* The generic wire vocabulary is wider than a physical port. Ask that
     * port before accepting any group or trigger/lane bit it cannot sample.
     * 0xFFFF remains the protocol's backwards-compatible "all lanes" value. */
    if (ENF_LogicGroupValid(next.groups) == 0u) {
        return ENF_ST_PARAM;
    }
    if (dev->port != NULL && dev->port->logic_supported_groups != NULL
        && (next.groups & (uint16_t)~dev->port->logic_supported_groups(dev->port->ctx)) != 0u) {
        return ENF_ST_PARAM;
    }
    if (dev->port != NULL && dev->port->logic_supported_lanes != NULL) {
        uint16_t allowed = dev->port->logic_supported_lanes(dev->port->ctx);
        if ((next.trigger_mask & (uint16_t)~allowed) != 0u
            || (next.lane_mask != 0xFFFFu && (next.lane_mask & (uint16_t)~allowed) != 0u)) {
            return ENF_ST_PARAM;
        }
        if (next.pull_cfg != 0u) {
            uint8_t ln;
            for (ln = 0u; ln < 16u; ln++) {
                uint32_t m = (next.pull_cfg >> (2u * ln)) & 0x3u;
                if (m == 0x3u || (m != 0u && (allowed & (uint16_t)(1u << ln)) == 0u)) {
                    return ENF_ST_PARAM;
                }
            }
        }
    } else if (next.pull_cfg != 0u) {
        uint8_t ln;
        for (ln = 0u; ln < 16u; ln++) {
            if (((next.pull_cfg >> (2u * ln)) & 0x3u) == 0x3u) {
                return ENF_ST_PARAM;
            }
        }
    }
    if (next.pull_cfg != 0u && (dev->port == NULL || dev->port->logic_set_pull == NULL)) {
        return ENF_ST_UNSUPPORTED;
    }
    /* R163: the port's own record ceiling — refused HERE, so the host learns
     * the real budget in the same answer that carries the number */
    if (next.depth > ENF_LogicDepthMax(dev, next.groups)) {
        return ENF_ST_PARAM;
    }
    *prepared = next;                  /* validation is side-effect free */
    return ENF_ST_OK;
}

void ENF_LogicCommit(ENF_Device *dev, const ENF_LogicConfig *prepared)
{
    ENF_LogicConfig next = *prepared;
    /* R189: if an autonomous live stream is ALREADY armed and ONLY lane_mask
     * changed, update the RLE bitmask in-place without disarming TIM4/DMA2 so
     * toggling channel visibility mid-Live drops zero samples. */
    if (dev->logic_armed != 0u
        && next.rate_hz == dev->logic.rate_hz
        && next.depth == dev->logic.depth
        && next.trigger_mask == dev->logic.trigger_mask
        && next.trigger_value == dev->logic.trigger_value
        && next.pre_samples == dev->logic.pre_samples
        && next.groups == dev->logic.groups
        && next.maxperf == dev->logic.maxperf) {
        dev->logic.lane_mask = next.lane_mask;
        dev->logic.pull_cfg = next.pull_cfg;
        if (dev->port != NULL && dev->port->logic_set_lane_mask != NULL) {
            dev->port->logic_set_lane_mask(dev->port->ctx, next.lane_mask);
        }
        if (dev->port != NULL && dev->port->logic_set_pull != NULL) {
            (void)dev->port->logic_set_pull(dev->port->ctx, dev->logic.groups, next.pull_cfg);
        }
        return;
    }
    dev->logic = next;
    if (dev->port != NULL && dev->port->logic_set_lane_mask != NULL) {
        dev->port->logic_set_lane_mask(dev->port->ctx, next.lane_mask);
    }
    if (dev->port != NULL && dev->port->logic_set_pull != NULL) {
        (void)dev->port->logic_set_pull(dev->port->ctx, dev->logic.groups, next.pull_cfg);
    }
    dev->logic_armed = 0u;
    dev->logic_push_mode = 0u;
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
}

/* This direct config API cannot quiesce the other engines by itself. Inline
 * mode changes go through CTL dispatch; same-mode callers retain legacy use. */
uint8_t ENF_LogicCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len)
{
    ENF_LogicConfig next;
    uint8_t st = ENF_LogicPrepare(dev, payload, len, &next);
    if (st != ENF_ST_OK) return st;
    if (next.maxperf != dev->logic.maxperf) return ENF_ST_ORDER;
    ENF_LogicCommit(dev, &next);
    return ENF_ST_OK;
}

uint16_t ENF_LogicEcho(const ENF_LogicConfig *cfg, uint8_t *out, uint16_t cap)
{
    uint8_t value[4];
    uint16_t o = 0u;
    if (cfg == NULL || out == NULL) {
        return 0u;
    }
    value[0] = (uint8_t)(cfg->rate_hz & 0xFFu);
    value[1] = (uint8_t)((cfg->rate_hz >> 8) & 0xFFu);
    value[2] = (uint8_t)((cfg->rate_hz >> 16) & 0xFFu);
    value[3] = (uint8_t)((cfg->rate_hz >> 24) & 0xFFu);
    o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_RATE, value, 4u));
    value[0] = (uint8_t)(cfg->depth & 0xFFu);
    value[1] = (uint8_t)((cfg->depth >> 8) & 0xFFu);
    value[2] = (uint8_t)((cfg->depth >> 16) & 0xFFu);
    value[3] = (uint8_t)((cfg->depth >> 24) & 0xFFu);
    o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_DEPTH, value, 4u));
    value[0] = (uint8_t)(cfg->trigger_mask & 0xFFu);
    value[1] = (uint8_t)((cfg->trigger_mask >> 8) & 0xFFu);
    value[2] = (uint8_t)(cfg->trigger_value & 0xFFu);
    value[3] = (uint8_t)((cfg->trigger_value >> 8) & 0xFFu);
    o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_TRIGGER, value, 4u));
    value[0] = (uint8_t)(cfg->pre_samples & 0xFFu);
    value[1] = (uint8_t)((cfg->pre_samples >> 8) & 0xFFu);
    o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_PRE, value, 2u));
    value[0] = (uint8_t)(cfg->groups & 0xFFu);
    o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_GROUP, value, 1u));
    if (cfg->lane_mask != 0u && cfg->lane_mask != 0xFFFFu) {
        value[0] = (uint8_t)(cfg->lane_mask & 0xFFu);
        value[1] = (uint8_t)((cfg->lane_mask >> 8) & 0xFFu);
        o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_LANE_MASK, value, 2u));
    }
    if (cfg->pull_cfg != 0u) {
        value[0] = (uint8_t)(cfg->pull_cfg & 0xFFu);
        value[1] = (uint8_t)((cfg->pull_cfg >> 8) & 0xFFu);
        value[2] = (uint8_t)((cfg->pull_cfg >> 16) & 0xFFu);
        value[3] = (uint8_t)((cfg->pull_cfg >> 24) & 0xFFu);
        o = (uint16_t)(o + ENF_Tlv(out + o, (uint16_t)(cap - o), ENF_TAG_LOGIC_PULL, value, 4u));
    }
    return o;
}

/* ---- the arm / stop ---------------------------------------------------- */

uint8_t ENF_LogicArm(ENF_Device *dev)
{
    const ENF_Port *port;
    int started;
    if (dev == NULL) {
        return ENF_ST_PARAM;
    }
    dev->logic_refusal = 0;      /* R171.2: no stale diagnosis from a dead arm */
    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;
    /* A failed/partial output action may still own a competing DMA stream. */
    if (dev->output_quiesce_fault) return ENF_ST_BUSY;
    if (dev->logic_armed) {
        return ENF_ST_BUSY;
    }
    port = dev->port;
    if (port == NULL || port->logic_start == NULL) {
        /* no engine on this build: SAY SO (the host locks its source) */
        return ENF_ST_UNSUPPORTED;
    }
    if (port->logic_set_lane_mask != NULL) {
        port->logic_set_lane_mask(port->ctx,
            dev->logic.lane_mask != 0u ? dev->logic.lane_mask : 0xFFFFu);
    }
    started = port->logic_start(port->ctx, dev->logic.rate_hz, dev->logic.depth,
                                dev->logic.trigger_mask, dev->logic.trigger_value,
                                dev->logic.pre_samples, dev->logic.groups);
    if (started == 0 && port->logic_set_pull != NULL) {
        (void)port->logic_set_pull(port->ctx, dev->logic.groups, dev->logic.pull_cfg);
    }
    if (started != 0) {
        /* R170: the port names its own refusal — a busy timer is an ORDER
         * problem and a dead transfer path is a RESOURCE problem; neither is
         * a bad parameter, and the host's message now says which (his bench:
         * every ARM read "0x03 bad parameter" and pointed at the flash). */
        /* R171.2: the RAW code is kept on the device, so the refusal's body
         * can name the exact call that failed (the host prints it). */
        dev->logic_refusal = (int8_t)started;
        switch (started) {
        case ENF_LOGIC_ERR_TIMER_OWNED:
        case ENF_LOGIC_ERR_STREAM_BUSY:
            return ENF_ST_ORDER;
        case ENF_LOGIC_ERR_DMA_INIT:
        case ENF_LOGIC_ERR_DMA_START:
        case ENF_LOGIC_ERR_DMA_D_INIT:
        case ENF_LOGIC_ERR_DMA_D_START:
        case ENF_LOGIC_ERR_TIMER_INIT:
        case ENF_LOGIC_ERR_TIMER_START:
            return ENF_ST_OVERRUN;
        default:
            return ENF_ST_PARAM;
        }
    }
    dev->logic_armed = 1u;
    dev->logic_push_mode = 0u;
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
    return ENF_ST_OK;
}

uint8_t ENF_LogicStreamArm(ENF_Device *dev)
{
    const ENF_Port *port;
    int started;
    if (dev == NULL) {
        return ENF_ST_PARAM;
    }
    dev->logic_refusal = 0;
    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;
    if (dev->output_quiesce_fault) return ENF_ST_BUSY;
    if (dev->logic_armed) {
        return ENF_ST_BUSY;
    }
    port = dev->port;
    if (port == NULL || port->logic_stream_start == NULL) {
        return ENF_ST_UNSUPPORTED;
    }
    if (port->logic_set_lane_mask != NULL) {
        port->logic_set_lane_mask(port->ctx,
            dev->logic.lane_mask != 0u ? dev->logic.lane_mask : 0xFFFFu);
    }
    started = port->logic_stream_start(port->ctx, dev->logic.rate_hz,
                                       dev->logic.depth, dev->logic.groups);
    if (started == 0 && port->logic_set_pull != NULL) {
        (void)port->logic_set_pull(port->ctx, dev->logic.groups, dev->logic.pull_cfg);
    }
    if (started != 0) {
        dev->logic_refusal = (int8_t)started;
        switch (started) {
        case ENF_LOGIC_ERR_TIMER_OWNED:
        case ENF_LOGIC_ERR_STREAM_BUSY:
            return ENF_ST_ORDER;
        case ENF_LOGIC_ERR_DMA_INIT:
        case ENF_LOGIC_ERR_DMA_START:
        case ENF_LOGIC_ERR_DMA_D_INIT:
        case ENF_LOGIC_ERR_DMA_D_START:
        case ENF_LOGIC_ERR_TIMER_INIT:
        case ENF_LOGIC_ERR_TIMER_START:
            return ENF_ST_OVERRUN;
        default:
            return ENF_ST_PARAM;
        }
    }
    dev->logic_armed = 1u;
    dev->logic_push_mode = 0u;
    dev->logic_push_seq = 0u;
    dev->logic_last_push_us = (port->now_us != NULL) ? port->now_us(port->ctx) : 0ull;
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
    dev->logic_block_seq = 0u;
    return ENF_ST_OK;
}

uint8_t ENF_LogicStop(ENF_Device *dev)
{
    const ENF_Port *port;
    if (dev == NULL) {
        return ENF_ST_PARAM;
    }
    port = dev->port;
    /* R694 (LA audit M-3): stop the DMA before the final flush, not after.
     *
     * Above 2 MS/s the port hides the newest 16 samples from every read --
     * the DMA FIFO may not have flushed them to memory yet, so reading
     * them would return stale SDRAM. Correct while the capture runs, and
     * never undone: the ring was then torn down with those 16 samples
     * still in it. Every capture above 2 MS/s ended 16 samples short, the
     * same 16 every time, and the board reported zero loss because they
     * were never dropped -- just never collected. Measured at 0 lost below
     * 2 MS/s and exactly 16 above it, in all eight rows of the audit's
     * sweep, which is what pins it to the hold-back and not to the link.
     *
     * Quiescing first removes the writer, which is what makes the tail
     * safe to read, and the flush below then collects it. The order
     * matters: the other way round the flush runs while the hold is still
     * in force and the samples die with the ring a moment later. */
    if (dev->logic_armed && port != NULL && port->logic_quiesce != NULL) {
        port->logic_quiesce(port->ctx);
    }
    if (dev->logic_armed && dev->logic_push_mode) {
        ENF_LogicStreamPoll(dev, 1u);
    }
    /* R688 (LA audit C-4): whatever is STILL queued now is about to die with
     * the ring below. It was never "dropped" on the board -- it was captured,
     * encoded, and then left behind because the link would not take it in
     * time -- so no gap marker was ever emitted for it and the host's loss
     * figure read ZERO on a capture missing its tail. Measured over a
     * 100 Mbit link model: 47 256 samples gone at 3 MS/s, reported as 0; at
     * 20 MS/s the reported loss was 33.5% low.
     *
     * One loss-only datagram (pairs == 0, dropped != 0 -- a shape the emit
     * path and the host both already handle) is enough to make the number
     * honest. It does not recover the samples; it stops the product from
     * claiming a perfect capture that is missing 1.2% of its length.
     *
     * Deliberately BEFORE port->logic_stop: afterwards the queue is gone and
     * the count is unrecoverable. */
    if (dev->logic_armed && dev->logic_push_mode
        && port != NULL && port->logic_stream_queued != NULL) {
        uint32_t stranded = port->logic_stream_queued(port->ctx);
        if (stranded != 0u) {
            /* Advance logic_written by the hole so the NEXT capture's first
             * index does not silently reuse positions these samples owned. */
            if (ENF_EmitLogicStream(dev, dev->logic_push_seq, stranded,
                                    NULL, 0u) == 0) {
                dev->logic_written += stranded;
                dev->logic_push_seq++;
            }
            /* If even that datagram will not go out, the link is the reason
             * the samples were stranded in the first place; the STATS path
             * still carries dev->dropped on its own cadence. */
        }
    }
    if (port != NULL && port->logic_stop != NULL) {
        port->logic_stop(port->ctx);
    }
    dev->logic_armed = 0u;
    dev->logic_push_mode = 0u;
    return ENF_ST_OK;
}

uint32_t ENF_LogicPollGapMaxUs(const ENF_Device *dev)
{
    return (dev == NULL) ? 0u : dev->logic_poll_gap_max_us;
}

void ENF_LogicPollGapReset(ENF_Device *dev)
{
    if (dev != NULL) {
        dev->logic_poll_gap_max_us = 0u;
        dev->logic_poll_last_us = 0ull;
    }
}

void ENF_LogicStreamPoll(ENF_Device *dev, uint8_t flush)
{
    const ENF_Port *port;
    uint16_t idx[ENF_LOGIC_STREAM_MAX_PAIRS];
    uint16_t wrd[ENF_LOGIC_STREAM_MAX_PAIRS];
    uint8_t  blk_buf[ENF_LOGIC_BLOCK_HEADER + ENF_LOGIC_STREAM_MAX_PAIRS * 4u];
    uint8_t  budget = flush ? 16u : (uint8_t)ENF_LOGIC_POLL_MAX_BLOCKS;
    uint8_t  step;
    uint64_t slice_start_us = 0ull;   /* R614: see ENF_LOGIC_POLL_SLICE_US */
    uint8_t  slice_open = 0u;

    if (dev == NULL || !dev->logic_armed || !dev->logic_push_mode) {
        return;
    }
    port = dev->port;
    if (port == NULL || port->logic_stream_peek_rle == NULL
        || port->logic_stream_commit_rle == NULL) {
        return;
    }

    /* R617: measure the interval between consecutive polls BEFORE doing any
     * work, so the number covers everything else in the while(1) -- not just
     * this function. Compare it against (depth - 256) / rate: a gap past that
     * is exactly when the port must throw the ambiguous raw span away, which
     * is what reaches the screen as a seam. A port with no clock reports 0
     * and the measurement simply stays silent rather than lying. */
    {
        uint64_t t_now = (port->now_us != NULL) ? port->now_us(port->ctx) : 0ull;
        if (t_now != 0ull && dev->logic_poll_last_us != 0ull
            && t_now > dev->logic_poll_last_us) {
            uint64_t gap = t_now - dev->logic_poll_last_us;
            if (gap > (uint64_t)dev->logic_poll_gap_max_us) {
                dev->logic_poll_gap_max_us = (gap > 0xFFFFFFFFull)
                                           ? 0xFFFFFFFFu : (uint32_t)gap;
            }
        }
        dev->logic_poll_last_us = t_now;
    }

    for (step = 0u; step < budget; step++) {
        uint32_t samples = 0u;
        uint32_t dropped = 0u;
        uint64_t now_us = (port->now_us != NULL) ? port->now_us(port->ctx) : 0ull;
        uint16_t pairs = port->logic_stream_peek_rle(
            port->ctx, idx, wrd, (uint16_t)ENF_LOGIC_STREAM_MAX_PAIRS,
            &samples, &dropped);
        uint16_t blk_len = 0u;
        uint32_t first_idx;

        if (pairs == 0u && dropped == 0u) {
            break;
        }
        /* R614: yield the core once this poll has had its slice. Checked
         * after the "is there anything at all" test so an idle poll still
         * costs one peek, and never on the first step so the loop always
         * makes progress even if the clock jumps. A port with no now_us
         * reports 0 forever; the block cap then bounds the loop instead. */
        if (!slice_open) {
            slice_start_us = now_us;
            slice_open = 1u;
        } else if (!flush && now_us >= slice_start_us
                   && (now_us - slice_start_us) >= ((dev->streaming != 0u) ? 800ull : (uint64_t)ENF_LOGIC_POLL_SLICE_US)) {
            break;
        }
        /* R186: avoid flooding Ethernet with tiny packets when lines are idle;
         * burst immediately on >=128 edges or >=32768 samples, else emit at
         * smooth 8 ms (125 FPS) cadence. */
        if (!flush && dropped == 0u && pairs < 128u && samples < 32768u
            && (now_us >= dev->logic_last_push_us)
            && (now_us - dev->logic_last_push_us) < 8000ull) {
            break;
        }

        first_idx = dev->logic_written + dropped;
        if (pairs > 0u && samples > 0u) {
            uint16_t group_mask = 0u;
            uint16_t eff_mask;
            uint8_t enc;
            if ((dev->logic.groups & ENF_LOGIC_GROUP_H) != 0u) {
                group_mask |= (uint16_t)((1u << ENF_LOGIC_GROUP_H_LANES) - 1u);
            }
            if ((dev->logic.groups & ENF_LOGIC_GROUP_D) != 0u) {
                group_mask |= (uint16_t)(((1u << ENF_LOGIC_GROUP_D_LANES) - 1u)
                                         << ENF_LOGIC_GROUP_H_LANES);
            }
            if (port->logic_supported_lanes != NULL) {
                group_mask &= port->logic_supported_lanes(port->ctx);
            }
            eff_mask = (dev->logic.lane_mask != 0u && dev->logic.lane_mask != 0xFFFFu)
                     ? (uint16_t)(dev->logic.lane_mask & (group_mask != 0u ? group_mask : 0xFFFFu))
                     : (group_mask != 0u ? group_mask : 0x1FFFu);

            enc = ENF_LogicChooseEncoding(samples, (uint32_t)pairs, eff_mask, NULL, NULL);
            if (enc == ENF_LOGIC_FLAG_PACKED) {
                blk_len = ENF_LogicPackedBlockFromRle(
                    dev->logic_block_seq, first_idx, samples,
                    dev->logic.rate_hz, eff_mask, idx, wrd, pairs,
                    blk_buf, (uint16_t)sizeof(blk_buf));
            }
            if (blk_len == 0u) {
                blk_len = ENF_LogicBlock(dev->logic_block_seq,
                                         (uint8_t)ENF_LOGIC_FLAG_RLE,
                                         first_idx, samples, dev->logic.rate_hz,
                                         idx, wrd, pairs,
                                         blk_buf, (uint16_t)sizeof(blk_buf));
            }
            if (blk_len == 0u) {
                break;
            }
        }
        if (ENF_EmitLogicStream(dev, dev->logic_push_seq, dropped,
                                blk_buf, blk_len) != 0) {
            /* Non-destructive backpressure: drain DMA into internal RLE ring
             * so RAM_D2_LA does not overwrite while Ethernet TX catches up. */
            if (port->logic_pump != NULL) {
                port->logic_pump(port->ctx);
            }
            break;
        }
        port->logic_stream_commit_rle(port->ctx, samples);
        dev->logic_written = first_idx + samples;
        if (pairs > 0u && samples > 0u) {
            dev->logic_block_seq++;
        }
        dev->logic_push_seq++;
        dev->logic_last_push_us = now_us;
    }
}

/* ---- the group laws (R161) -------------------------------------------- */

uint8_t ENF_LogicGroupValid(uint16_t groups)
{
    /* one or both ports, and nothing else: a bit the board cannot read must
     * be refused, not silently ignored (a "captured" lane that was never
     * sampled is the worst lie a logic analyzer can tell) */
    return (uint8_t)(groups == ENF_LOGIC_GROUP_H || groups == ENF_LOGIC_GROUP_D
                     || groups == ENF_LOGIC_GROUP_BOTH);
}

uint8_t ENF_LogicGroupLanes(uint16_t groups)
{
    uint8_t lanes = 0u;
    if ((groups & ENF_LOGIC_GROUP_H) != 0u) {
        lanes = (uint8_t)(lanes + ENF_LOGIC_GROUP_H_LANES);
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        lanes = (uint8_t)(lanes + ENF_LOGIC_GROUP_D_LANES);
    }
    return lanes;
}

uint16_t ENF_LogicPackWord(uint16_t port_h, uint16_t port_d, uint16_t groups)
{
    /* R174.12 — THE true STM32H743IIT6 13-pin lane map, in one place:
     *   D0..D1   = PH8..PH9    (Port H bits 8..9)
     *   [PH10 is TIM5_CH1 PWM output — skipped here, never packed as an LA lane]
     *   D2..D6   = PH11..PH15  (Port H bits 11..15)
     *   D7..D12  = PD2..PD7    (Port D bits 2..7 — PD0/PD1/PD8..10/PD14..15
     *                           are FMC SDRAM and are masked off here)
     * an un-captured group reads as ZERO, so a lane that was not sampled is
     * a flat low line the host can name — never a random pin's level */
    uint16_t word = 0u;
    if ((groups & ENF_LOGIC_GROUP_H) != 0u) {
        uint16_t h_low  = (uint16_t)((port_h >> 8) & 0x0003u);         /* PH8, PH9  -> D0..D1 */
        uint16_t h_high = (uint16_t)(((port_h >> 11) & 0x001Fu) << 2); /* PH11..15  -> D2..D6 */
        word = (uint16_t)(word | h_low | h_high);
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        word = (uint16_t)(word | (uint16_t)(((port_d >> 2) & 0x003Fu) << 7)); /* PD2..PD7 -> D7..D12 */
    }
    return word;
}

/* ---- the block --------------------------------------------------------- */

/* Run-length compaction: emit (index, word) for the first sample and every
 * CHANGE after it. This is what the PC's CSV calls "lossless per change" —
 * the same law on the wire, so a deep quiet record costs a few dozen bytes
 * and a busy one costs two pairs per edge.
 *
 * Returns the pair count. `out_count` = the samples the block covers.
 * If a pair-capacity or u16-offset cut is needed, out_count is required;
 * without it the function returns 0 and the partial arrays must be ignored. */
uint32_t ENF_LogicCompactMasked(const uint16_t *words, uint32_t count,
                                uint16_t lane_mask,
                                uint16_t *out_index, uint16_t *out_word,
                                uint32_t cap_pairs, uint32_t *out_count,
                                uint32_t *compacted)
{
    uint32_t pairs = 0u;
    uint32_t i;
    uint16_t previous = 0u;
    uint16_t eff_mask = (lane_mask != 0u) ? lane_mask : 0xFFFFu;
    int have = 0;
    if (out_count != NULL) {
        *out_count = 0u;
    }
    if (compacted != NULL) {
        *compacted = 1u;
    }
    if (words == NULL || count == 0u || out_index == NULL || out_word == NULL) {
        return 0u;
    }
    for (i = 0u; i < count; i++) {
        uint16_t here = (uint16_t)(words[i] & eff_mask);
        if (have && here == previous) {
            continue;
        }
        if (pairs >= cap_pairs || i > 65535u) {
            /* The next change is outside the pair budget or cannot be
             * represented by the u16 offset. Cut BEFORE this sample: the
             * next block starts here and repeats it as offset zero. */
            if (out_count == NULL) {
                if (compacted != NULL) *compacted = 0u;
                return 0u; /* no way to report the prefix; discard arrays */
            }
            *out_count = i;
            return pairs;
        }
        out_index[pairs] = (uint16_t)i;
        out_word[pairs] = here;
        pairs++;
        previous = here;
        have = 1;
    }
    if (out_count != NULL) *out_count = count;
    return pairs;
}

uint32_t ENF_LogicCompact(const uint16_t *words, uint32_t count,
                          uint16_t *out_index, uint16_t *out_word,
                          uint32_t cap_pairs, uint32_t *out_count,
                          uint32_t *compacted)
{
    return ENF_LogicCompactMasked(words, count, 0xFFFFu,
                                  out_index, out_word, cap_pairs,
                                  out_count, compacted);
}

/* Build a block payload the host parses with LogicBlock.Parse:
 *   [block_seq u16][block_flags u8][first_index u32][sample_count u32]
 *   [rate_hz u32][pair_count u16] then pair_count x (u16 index, u16 word)
 * Everything little-endian. `flags` bit 0 = run-length compacted. */
uint16_t ENF_LogicBlock(uint16_t seq, uint8_t flags, uint32_t first, uint32_t samples,
                        uint32_t rate, const uint16_t *index, const uint16_t *word,
                        uint16_t pairs, uint8_t *out, uint16_t cap)
{
    uint16_t o = 0u;
    uint16_t i;
    uint32_t need = (uint32_t)ENF_LOGIC_BLOCK_HEADER + (uint32_t)pairs * 4u;
    if (out == NULL || need > cap) {
        return 0u;
    }
    out[o++] = (uint8_t)(seq & 0xFFu);
    out[o++] = (uint8_t)((seq >> 8) & 0xFFu);
    out[o++] = flags;
    out[o++] = (uint8_t)(first & 0xFFu);
    out[o++] = (uint8_t)((first >> 8) & 0xFFu);
    out[o++] = (uint8_t)((first >> 16) & 0xFFu);
    out[o++] = (uint8_t)((first >> 24) & 0xFFu);
    out[o++] = (uint8_t)(samples & 0xFFu);
    out[o++] = (uint8_t)((samples >> 8) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 16) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 24) & 0xFFu);
    out[o++] = (uint8_t)(rate & 0xFFu);
    out[o++] = (uint8_t)((rate >> 8) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 16) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 24) & 0xFFu);
    out[o++] = (uint8_t)(pairs & 0xFFu);
    out[o++] = (uint8_t)((pairs >> 8) & 0xFFu);
    for (i = 0u; i < pairs; i++) {
        out[o++] = (uint8_t)(index[i] & 0xFFu);
        out[o++] = (uint8_t)((index[i] >> 8) & 0xFFu);
        out[o++] = (uint8_t)(word[i] & 0xFFu);
        out[o++] = (uint8_t)((word[i] >> 8) & 0xFFu);
    }
    return o;
}

/* ---- R604: the packed wire -------------------------------------------- */
/* His idea, in his words: «اگر دیتا کمتر از 4 بیت هست، جمعش میکنیم تو 1
 * بایت ... پهنای باند نصف میشه».  It is right, and the arithmetic says
 * exactly how right: popcount(lane_mask) bits per sample instead of a
 * 16-bit word, so three SPI lanes shrink a sample 5.33x and one lane
 * shrinks it 16x.  What it does NOT do is beat the RLE form on a quiet
 * bus, where one pair covers a million samples - which is why nothing
 * here decides the encoding on its own.  ENF_LogicChooseEncoding
 * measures both and the caller sends the smaller. */

uint8_t ENF_LogicLaneBits(uint16_t lane_mask)
{
    uint8_t bits = 0u;
    uint16_t m = lane_mask;
    while (m != 0u) {
        bits = (uint8_t)(bits + (uint8_t)(m & 1u));
        m = (uint16_t)(m >> 1);
    }
    return bits;
}

uint16_t ENF_LogicCompactLanes(uint16_t word, uint16_t lane_mask)
{
    uint16_t out = 0u;
    uint8_t bit = 0u;
    uint8_t i;
    for (i = 0u; i < 16u; i++) {
        if (((lane_mask >> i) & 1u) == 0u) {
            continue;
        }
        if (((word >> i) & 1u) != 0u) {
            out = (uint16_t)(out | (uint16_t)(1u << bit));
        }
        bit = (uint8_t)(bit + 1u);
    }
    return out;
}

uint16_t ENF_LogicExpandLanes(uint16_t compact, uint16_t lane_mask)
{
    uint16_t out = 0u;
    uint8_t bit = 0u;
    uint8_t i;
    for (i = 0u; i < 16u; i++) {
        if (((lane_mask >> i) & 1u) == 0u) {
            continue;
        }
        if (((compact >> bit) & 1u) != 0u) {
            out = (uint16_t)(out | (uint16_t)(1u << i));
        }
        bit = (uint8_t)(bit + 1u);
    }
    return out;
}

uint32_t ENF_LogicPackedBytes(uint32_t count, uint8_t bits)
{
    if (bits == 0u || count == 0u) {
        return 0u;
    }
    /* count*bits can reach 2^32 on a huge block; the caller's cap is the
     * real wall, but the arithmetic must not wrap on the way there. */
    if (count > (0xFFFFFFFFu - 7u) / (uint32_t)bits) {
        return 0u;
    }
    return (count * (uint32_t)bits + 7u) / 8u;
}

uint32_t ENF_LogicPackSamples(const uint16_t *words, uint32_t count,
                              uint16_t lane_mask,
                              uint8_t *out, uint32_t cap)
{
    uint8_t bits = ENF_LogicLaneBits(lane_mask);
    uint32_t need = ENF_LogicPackedBytes(count, bits);
    uint32_t written = 0u;
    uint32_t acc = 0u;
    uint8_t held = 0u;
    uint32_t i;
    if (words == NULL || out == NULL || bits == 0u || need == 0u || need > cap) {
        return 0u;
    }
    for (i = 0u; i < count; i++) {
        uint32_t v = (uint32_t)ENF_LogicCompactLanes(words[i], lane_mask);
        acc |= (v << held);
        held = (uint8_t)(held + bits);
        while (held >= 8u) {
            out[written++] = (uint8_t)(acc & 0xFFu);
            acc >>= 8;
            held = (uint8_t)(held - 8u);
        }
    }
    if (held > 0u) {
        out[written++] = (uint8_t)(acc & 0xFFu);
    }
    return written;
}

uint32_t ENF_LogicUnpackSamples(const uint8_t *blob, uint32_t blob_len,
                                uint32_t count, uint16_t lane_mask,
                                uint16_t *out, uint32_t cap)
{
    uint8_t bits = ENF_LogicLaneBits(lane_mask);
    uint32_t need = ENF_LogicPackedBytes(count, bits);
    uint32_t acc = 0u;
    uint8_t held = 0u;
    uint32_t at = 0u;
    uint32_t i;
    if (blob == NULL || out == NULL || bits == 0u || count > cap) {
        return 0u;
    }
    if (need == 0u || need > blob_len) {
        return 0u;   /* a short payload is a cut block, never a guess */
    }
    for (i = 0u; i < count; i++) {
        uint16_t v;
        while (held < bits) {
            acc |= ((uint32_t)blob[at++]) << held;
            held = (uint8_t)(held + 8u);
        }
        v = (uint16_t)(acc & (uint32_t)((1u << bits) - 1u));
        acc >>= bits;
        held = (uint8_t)(held - bits);
        out[i] = ENF_LogicExpandLanes(v, lane_mask);
    }
    return count;
}

uint8_t ENF_LogicChooseEncoding(uint32_t samples, uint32_t pairs,
                                uint16_t lane_mask,
                                uint32_t *out_rle_bytes,
                                uint32_t *out_packed_bytes)
{
    uint8_t bits = ENF_LogicLaneBits(lane_mask);
    uint32_t rle = (uint32_t)ENF_LOGIC_BLOCK_HEADER + pairs * 4u;
    uint32_t packed = ENF_LogicPackedBytes(samples, bits);
    if (packed != 0u) {
        packed += (uint32_t)ENF_LOGIC_PACKED_HEADER;
    }
    if (out_rle_bytes != NULL) {
        *out_rle_bytes = rle;
    }
    if (out_packed_bytes != NULL) {
        *out_packed_bytes = packed;
    }
    /* A zero width cannot be packed at all, and a TIE keeps the older
     * wire: a host that has never seen a packed block must not be handed
     * one for nothing. */
    if (packed == 0u || packed >= rle) {
        return ENF_LOGIC_FLAG_RLE;
    }
    return ENF_LOGIC_FLAG_PACKED;
}

uint16_t ENF_LogicPackedBlock(uint16_t seq, uint32_t first, uint32_t samples,
                              uint32_t rate, uint16_t lane_mask,
                              const uint16_t *words,
                              uint8_t *out, uint16_t cap)
{
    uint8_t bits = ENF_LogicLaneBits(lane_mask);
    uint32_t body = ENF_LogicPackedBytes(samples, bits);
    uint32_t need = (uint32_t)ENF_LOGIC_PACKED_HEADER + body;
    uint16_t o = 0u;
    uint32_t wrote;
    if (out == NULL || words == NULL || bits == 0u || body == 0u || need > cap) {
        return 0u;
    }
    out[o++] = (uint8_t)(seq & 0xFFu);
    out[o++] = (uint8_t)((seq >> 8) & 0xFFu);
    out[o++] = (uint8_t)(ENF_LOGIC_FLAG_PACKED);
    out[o++] = (uint8_t)(first & 0xFFu);
    out[o++] = (uint8_t)((first >> 8) & 0xFFu);
    out[o++] = (uint8_t)((first >> 16) & 0xFFu);
    out[o++] = (uint8_t)((first >> 24) & 0xFFu);
    out[o++] = (uint8_t)(samples & 0xFFu);
    out[o++] = (uint8_t)((samples >> 8) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 16) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 24) & 0xFFu);
    out[o++] = (uint8_t)(rate & 0xFFu);
    out[o++] = (uint8_t)((rate >> 8) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 16) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 24) & 0xFFu);
    out[o++] = 0u;    /* pairs = 0: a pre-R604 reader sees an empty block */
    out[o++] = 0u;
    out[o++] = (uint8_t)(lane_mask & 0xFFu);
    out[o++] = (uint8_t)((lane_mask >> 8) & 0xFFu);
    out[o++] = bits;
    wrote = ENF_LogicPackSamples(words, samples, lane_mask,
                                 &out[o], (uint32_t)(cap - o));
    if (wrote != body) {
        return 0u;
    }
    return (uint16_t)(o + (uint16_t)wrote);
}

uint16_t ENF_LogicPackedBlockFromRle(uint16_t seq, uint32_t first, uint32_t samples,
                                     uint32_t rate, uint16_t lane_mask,
                                     const uint16_t *idx, const uint16_t *wrd,
                                     uint16_t pairs,
                                     uint8_t *out, uint16_t cap)
{
    uint8_t bits = ENF_LogicLaneBits(lane_mask);
    uint32_t body = ENF_LogicPackedBytes(samples, bits);
    uint32_t need = (uint32_t)ENF_LOGIC_PACKED_HEADER + body;
    uint16_t o = 0u;
    uint32_t bit_pos = 0u;
    uint32_t s;
    uint16_t p = 0u;
    uint16_t cur_compact = 0u;
    if (out == NULL || idx == NULL || wrd == NULL || pairs == 0u
        || samples == 0u || bits == 0u || body == 0u || need > cap) {
        return 0u;
    }
    out[o++] = (uint8_t)(seq & 0xFFu);
    out[o++] = (uint8_t)((seq >> 8) & 0xFFu);
    out[o++] = (uint8_t)(ENF_LOGIC_FLAG_PACKED);
    out[o++] = (uint8_t)(first & 0xFFu);
    out[o++] = (uint8_t)((first >> 8) & 0xFFu);
    out[o++] = (uint8_t)((first >> 16) & 0xFFu);
    out[o++] = (uint8_t)((first >> 24) & 0xFFu);
    out[o++] = (uint8_t)(samples & 0xFFu);
    out[o++] = (uint8_t)((samples >> 8) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 16) & 0xFFu);
    out[o++] = (uint8_t)((samples >> 24) & 0xFFu);
    out[o++] = (uint8_t)(rate & 0xFFu);
    out[o++] = (uint8_t)((rate >> 8) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 16) & 0xFFu);
    out[o++] = (uint8_t)((rate >> 24) & 0xFFu);
    out[o++] = 0u;    /* pairs = 0: a pre-R604 reader sees an empty block */
    out[o++] = 0u;
    out[o++] = (uint8_t)(lane_mask & 0xFFu);
    out[o++] = (uint8_t)((lane_mask >> 8) & 0xFFu);
    out[o++] = bits;
    memset(&out[o], 0, (size_t)body);
    for (s = 0u; s < samples; s++) {
        uint8_t b;
        while (p < pairs && s >= (uint32_t)idx[p]) {
            cur_compact = ENF_LogicCompactLanes(wrd[p], lane_mask);
            p++;
        }
        for (b = 0u; b < bits; b++) {
            if (((cur_compact >> b) & 1u) != 0u) {
                out[o + (uint16_t)(bit_pos >> 3)] |= (uint8_t)(1u << (bit_pos & 7u));
            }
            bit_pos++;
        }
    }
    return (uint16_t)(o + (uint16_t)body);
}

/* ---- the software trigger --------------------------------------------- */

/* Find the first sample where (word & mask) == value, then report the
 * capture's start so that `pre` samples sit BEFORE it. Returns 1 when the
 * pattern was seen, 0 when it was not (the caller keeps the whole record and
 * says "not triggered" — never a fabricated position). */
/* R656 (R-05, B-8) - TWO QUESTIONS, AND THEY ARE NOT THE SAME QUESTION.
 *
 * The board and the PC both "search for a pattern", and until this round
 * they answered different things while the product called both of them
 * the trigger:
 *
 *   board  ENF_LogicFindTrigger : the first sample WHERE the pattern is
 *                                 true. A record that already matches at
 *                                 sample 0 answers 0.
 *   PC     BusPatternTrigger    : the first sample where the bus ENTERS
 *                                 the pattern - it needs a previous
 *                                 sample that did not match, so the same
 *                                 record answers "not found".
 *
 * Both are useful and neither is a bug on its own. Searching a captured
 * record for every place a bus state occurs wants the level; arming a
 * capture on an event wants the entry. What was wrong is that one word
 * covered both, so the answer depended on WHERE the search ran and
 * nothing said so.
 *
 * ENF_LogicFindPattern asks the question explicitly. ENF_LogicFindTrigger
 * is kept, unchanged in behaviour, as the LEVEL form - every existing
 * caller keeps the answer it had. */
int ENF_LogicFindPattern(const uint16_t *words, uint32_t count, uint16_t mask,
                         uint16_t value, uint8_t entry, uint32_t pre,
                         uint32_t *start)
{
    uint32_t i;
    uint8_t prev_match = 0u;
    uint8_t have_prev = 0u;
    if (words == NULL || count == 0u || mask == 0u) {
        return 0;
    }
    for (i = 0u; i < count; i++) {
        uint8_t match = (uint8_t)((uint16_t)(words[i] & mask)
                                  == (uint16_t)(value & mask));
        if (match && (!entry || (have_prev && !prev_match))) {
            if (start != NULL) {
                *start = (i > pre) ? (i - pre) : 0u;
            }
            return 1;
        }
        prev_match = match;
        have_prev = 1u;
    }
    return 0;
}

int ENF_LogicFindTrigger(const uint16_t *words, uint32_t count, uint16_t mask,
                         uint16_t value, uint32_t pre, uint32_t *start)
{
    /* The LEVEL form, by name. Behaviour is byte-for-byte what it was. */
    return ENF_LogicFindPattern(words, count, mask, value, 0u, pre, start);
}
