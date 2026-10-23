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
 * DMA/GPIO ceiling. A request outside it is REFUSED (ENF_ST_PARAM), never
 * rounded euphemistically — the analyzer shows the refusal. */
uint8_t ENF_LogicCheckRate(uint32_t rate_hz)
{
    if (rate_hz < ENF_LOGIC_MIN_RATE || rate_hz > ENF_LOGIC_MAX_RATE) {
        return ENF_ST_PARAM;
    }
    return ENF_ST_OK;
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
    cfg->groups = ENF_LOGIC_GROUP_BOTH;   /* R161: both ports by default */
}

/* ---- the depth law (R163) --------------------------------------------- *
 * The record lives in the PORT's memory, so the PORT owns the number. This
 * helper asks its capacity hook and falls back to the portable ceiling when
 * the build has no hook (or the hook answers 0). One law, asked in three
 * places: the SET_LOGIC refusal, the echo, and the host's plan.
 */
uint32_t ENF_LogicDepthMax(const ENF_Device *dev, uint16_t groups)
{
    uint32_t max;
    if (ENF_LogicGroupValid(groups) == 0u) {
        return 0u;                       /* no such group: no record at all */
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

uint8_t ENF_LogicCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len)
{
    ENF_TlvEntry entries[12];
    int count, i;
    ENF_LogicConfig next;
    if (dev == NULL) {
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
        default:
            /* the forward-compatible law: an unknown tag is skipped */
            break;
        }
    }
    if (ENF_LogicCheckRate(next.rate_hz) != ENF_ST_OK) {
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
    /* R161: at least one group, and never a bit the board cannot read */
    if (ENF_LogicGroupValid(next.groups) == 0u) {
        return ENF_ST_PARAM;
    }
    /* R163: the port's own record ceiling — refused HERE, so the host learns
     * the real budget in the same answer that carries the number */
    if (next.depth > ENF_LogicDepthMax(dev, next.groups)) {
        return ENF_ST_PARAM;
    }
    dev->logic = next;
    dev->logic_armed = 0u;
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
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
    if (dev->logic_armed) {
        return ENF_ST_BUSY;
    }
    port = dev->port;
    if (port == NULL || port->logic_start == NULL) {
        /* no engine on this build: SAY SO (the host locks its source) */
        return ENF_ST_UNSUPPORTED;
    }
    started = port->logic_start(port->ctx, dev->logic.rate_hz, dev->logic.depth,
                                dev->logic.trigger_mask, dev->logic.trigger_value,
                                dev->logic.pre_samples, dev->logic.groups);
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
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
    return ENF_ST_OK;
}

uint8_t ENF_LogicStop(ENF_Device *dev)
{
    const ENF_Port *port;
    if (dev == NULL) {
        return ENF_ST_PARAM;
    }
    port = dev->port;
    if (port != NULL && port->logic_stop != NULL) {
        port->logic_stop(port->ctx);
    }
    dev->logic_armed = 0u;
    return ENF_ST_OK;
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
        lanes = (uint8_t)(lanes + 8u);
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        lanes = (uint8_t)(lanes + 6u);
    }
    return lanes;
}

uint16_t ENF_LogicPackWord(uint16_t port_h, uint16_t port_d, uint16_t groups)
{
    /* THE lane map, in one place:
     *   D0..D7   = PH8..PH15   (the port's high byte, read whole)
     *   D8..D13  = PD2..PD7    (the port's low byte, bits 2..7 — PD0/PD1 are
     *                           SDRAM and are masked off here, never in the UI)
     * an un-captured group reads as ZERO, so a lane that was not sampled is
     * a flat low line the host can name — never a random pin's level */
    uint16_t word = 0u;
    if ((groups & ENF_LOGIC_GROUP_H) != 0u) {
        word = (uint16_t)(word | ((port_h >> 8) & 0x00FFu));
    }
    if ((groups & ENF_LOGIC_GROUP_D) != 0u) {
        word = (uint16_t)(word | (uint16_t)(((port_d >> 2) & 0x003Fu) << 8));
    }
    return word;
}

/* ---- the block --------------------------------------------------------- */

/* Run-length compaction: emit (index, word) for the first sample and every
 * CHANGE after it. This is what the PC's CSV calls "lossless per change" —
 * the same law on the wire, so a deep quiet record costs a few dozen bytes
 * and a busy one costs two pairs per edge.
 *
 * Returns the pair count. `out_count` = the samples the block covers. */
uint32_t ENF_LogicCompact(const uint16_t *words, uint32_t count,
                          uint16_t *out_index, uint16_t *out_word,
                          uint32_t cap_pairs, uint32_t *out_count,
                          uint32_t *compacted)
{
    uint32_t pairs = 0u;
    uint32_t i;
    uint16_t previous = 0u;
    int have = 0;
    if (out_count != NULL) {
        *out_count = count;
    }
    if (compacted != NULL) {
        *compacted = 1u;
    }
    if (words == NULL || count == 0u || out_index == NULL || out_word == NULL) {
        return 0u;
    }
    for (i = 0u; i < count; i++) {
        uint16_t here = words[i];
        if (have && here == previous) {
            continue;
        }
        if (pairs >= cap_pairs) {
            /* the block is CUT here honestly: the caller sees a shorter
             * span and asks for the next block (never a silent gap) */
            if (out_count != NULL) {
                *out_count = i;
            }
            break;
        }
        /* the index is an OFFSET inside the block (u16 is plenty for a
         * 240-pair block); `first` carries the absolute start, so a deep
         * record never wraps a 16-bit field */
        out_index[pairs] = (uint16_t)i;
        out_word[pairs] = here;
        pairs++;
        previous = here;
        have = 1;
    }
    return pairs;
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

/* ---- the software trigger --------------------------------------------- */

/* Find the first sample where (word & mask) == value, then report the
 * capture's start so that `pre` samples sit BEFORE it. Returns 1 when the
 * pattern was seen, 0 when it was not (the caller keeps the whole record and
 * says "not triggered" — never a fabricated position). */
int ENF_LogicFindTrigger(const uint16_t *words, uint32_t count, uint16_t mask,
                         uint16_t value, uint32_t pre, uint32_t *start)
{
    uint32_t i;
    if (words == NULL || count == 0u || mask == 0u) {
        return 0;
    }
    for (i = 0u; i < count; i++) {
        if ((uint16_t)(words[i] & mask) != (uint16_t)(value & mask)) {
            continue;
        }
        if (start != NULL) {
            *start = (i > pre) ? (i - pre) : 0u;
        }
        return 1;
    }
    return 0;
}
