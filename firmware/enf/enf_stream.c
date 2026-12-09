/*
 * enf_stream.c — the transport-neutral ENF-STREAM v1.3 encoder (device -> host,
 * one-way): ENFS packet headers, chunk emitters, and the data batch packer
 * (whole windows, per-channel chunks, MTU-safe). The STM32 port adapts each
 * packet to one UDP datagram or a length-prefixed TCP record.
 *
 * Mirrors mirror_hw_proto.py byte-for-byte; the host C tests prove it
 * against the twin's golden datagrams.
 */

#include "enf_internal.h"

/* ---- little-endian writers --------------------------------------------- */

static void wr16(uint8_t *p, uint16_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)(v >> 8);
}

static void wr32(uint8_t *p, uint32_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)((v >> 8) & 0xFFu);
    p[2] = (uint8_t)((v >> 16) & 0xFFu);
    p[3] = (uint8_t)((v >> 24) & 0xFFu);
}

static void wr64(uint8_t *p, uint64_t v)
{
    wr32(p, (uint32_t)(v & 0xFFFFFFFFu));
    wr32(p + 4, (uint32_t)(v >> 32));
}

/* Optional bounded replay window. Metadata and bytes are never indexed
 * by channel independently: one datagram contains every active channel's
 * common grid. A missing packet is either replayed byte-for-byte in its
 * original place or reported unavailable; no invented codes or new dseq.
 * Section placement and actual bank capacity are checked by the port. */
typedef struct {
    uint32_t dseq;
    uint16_t len;
    uint8_t sid, reserved;
    uint8_t bytes[ENF_MTU_PAYLOAD];
} EnfReplaySlot;
static EnfReplaySlot replay_slots[ENF_REPLAY_SLOTS] ENF_SECTION_SDRAM;
/* .sdram is NOLOAD: initialize tags explicitly before the first arm. Tags
 * belong to the CPU-only replay cache, not to ADC/MDMA-owned buffers. */
static uint64_t replay_tags[ENF_REPLAY_SLOTS] ENF_SECTION_SDRAM;
static uint64_t replay_epoch;
static uint8_t replay_prepared;
ENF_STATIC_ASSERT(ENF_REPLAY_SLOTS != 0u &&
                  (ENF_REPLAY_SLOTS & (ENF_REPLAY_SLOTS - 1u)) == 0u,
                  replay_slots_must_be_power_of_two);
ENF_STATIC_ASSERT(sizeof(replay_slots) + sizeof(replay_tags) == ENF_REPLAY_BYTES,
                  replay_pool_matches_sdram_budget);

void ENF_ReplayPrepare(void)
{
    if (replay_prepared == 0u) {
        memset(replay_tags, 0, sizeof(replay_tags));
        replay_prepared = 1u;
    }
}

void ENF_ReplayReset(void)
{
    ENF_ReplayPrepare();
    /* One write on ordinary START, after successful engine_start. Even if
     * the 8-bit SID wraps, old slots cannot become valid in the new epoch.
     * The practically unreachable 64-bit wrap must still invalidate tags. */
    replay_epoch++;
    if (replay_epoch == 0u) {
        memset(replay_tags, 0, sizeof(replay_tags));
        replay_epoch = 1u;
    }
}

int ENF_ReplayFetch(ENF_Device *dev, uint8_t sid, uint32_t dseq)
{
    const EnfReplaySlot *slot = &replay_slots[dseq & (ENF_REPLAY_SLOTS - 1u)];
    if (dev == NULL) return 1;
    if (dev->port == NULL || dev->port->stream_send == NULL || !dev->replay_enabled) {
#if !defined(ENF_PROF_DISABLE)
        ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_UNAVAILABLE, 0u);
#endif
        return 1;
    }
    if (sid == 0u || sid != dev->sid) {
#if !defined(ENF_PROF_DISABLE)
        ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_SID, 0u);
#endif
        return 1;
    }
    if (replay_prepared == 0u || replay_epoch == 0u ||
        replay_tags[dseq & (ENF_REPLAY_SLOTS - 1u)] != replay_epoch ||
        slot->len == 0u) {
        /* R284: a full revolution of NEWER datagrams has landed in this slot,
         * so the epoch tag is a genuine tag — "this slot was rewritten" — and
         * must be reported as such. The tenant counter had been left alone on
         * this path since the cache was 8192 slots and the fixture never got
         * that far; it is exactly the case a small cache reaches often, so it
         * is counted here, next to the mismatch below, and not folded into
         * EMPTY (which means "never had it"). */
#if !defined(ENF_PROF_DISABLE)
        if (slot->len != 0u) {
            ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_SLOT_MISMATCH, 0u);
        }
#endif
#if !defined(ENF_PROF_DISABLE)
        ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_EMPTY, 0u);
#endif
        return 1;
    }
    if (slot->sid != sid || slot->dseq != dseq) {
#if !defined(ENF_PROF_DISABLE)
        ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_SLOT_MISMATCH, 0u);
#endif
        return 1;
    }
    return dev->port->stream_send(dev->port->ctx, slot->bytes, slot->len) == 0
        ? 0 : -1;
}

/* ---- the central TX path (goodput accounting + the port) --------------- */

static void note_data_tx_refused(ENF_Device *dev)
{
    if (dev->tx_refused_count != UINT64_MAX) dev->tx_refused_count++;
    if (dev->tx_refused_window_count != UINT64_MAX) dev->tx_refused_window_count++;
    if (dev->port != NULL && dev->port->now_us != NULL)
        dev->tx_refused_last_us = dev->port->now_us(dev->port->ctx);
#if !defined(ENF_PROF_DISABLE)
    ENF_ProfAdd(&dev->prof, ENF_PROF_DATA_TX_REFUSED, 0u);
#endif
}

static int enf_tx(ENF_Device *dev, const uint8_t *dgram, uint16_t len)
{
    uint64_t now = dev->port->now_us(dev->port->ctx);
    int rc;
    dev->gp_bytes += len;
    if ((now - dev->gp_start_us) >= 1000000ull) {   /* close the window */
        dev->gp_start_us = now;
        dev->gp_bytes = 0;
    }
    rc = dev->port->stream_send(dev->port->ctx, dgram, len);
    if (rc == 0 && dev->replay_enabled && len >= 12u
        && len <= ENF_MTU_PAYLOAD && dgram[5] == dev->sid && dev->sid != 0u) {
        uint32_t dseq = (uint32_t)dgram[8] | (uint32_t)dgram[9] << 8
            | (uint32_t)dgram[10] << 16 | (uint32_t)dgram[11] << 24;
        EnfReplaySlot *slot = &replay_slots[dseq & (ENF_REPLAY_SLOTS - 1u)];
        slot->len = 0u;
        memcpy(slot->bytes, dgram, len);
        slot->sid = dev->sid;
        slot->dseq = dseq;
        slot->len = len;
        replay_tags[dseq & (ENF_REPLAY_SLOTS - 1u)] = replay_epoch;
        /* Published last; replay has one main-loop owner. */
    }
    return rc;
}

/* ---- header ------------------------------------------------------------- */

static uint16_t dgram_header(uint8_t sid, uint16_t flags, uint32_t dseq,
                             const uint64_t *tstamp, const uint64_t *sidx, uint8_t *out)
{
    out[0] = 'E'; out[1] = 'N'; out[2] = 'F'; out[3] = 'S';
    out[4] = ENF_PROTO_VER;
    out[5] = sid;
    wr16(out + 6, flags);
    wr32(out + 8, dseq);
    uint16_t off = 12;
    if (flags & 0x0001u) {
        wr64(out + off, *tstamp);
        off += 8;
    }
    if (flags & 0x0020u) {
        wr64(out + off, *sidx);
        off += 8;
    }
    return off;
}

// Compat shim for old callers (ctl/stats/eos) — no sample index, just timestamp
static inline uint16_t dgram_header_legacy(uint8_t sid, uint16_t flags, uint32_t dseq,
                                           const uint64_t *tstamp, uint8_t *out)
{
    return dgram_header(sid, flags, dseq, tstamp, (const uint64_t*)0, out);
}

uint8_t ENF_FmtCode(const ENF_Config *cfg)
{
    switch (cfg->transfer) {
    case ENF_TM_RAW:
        return (cfg->resolution == 8) ? ENF_FMT_I8 : ENF_FMT_I16;
    case ENF_TM_MINMAX: return ENF_FMT_MINMAX32;
    case ENF_TM_AVG:    return ENF_FMT_AVG16;
    case ENF_TM_RMS:    return ENF_FMT_RMS16;
    case ENF_TM_SUM:    return ENF_FMT_SUM32;
    default:            return ENF_FMT_I16;       /* SKIP rides I16 */
    }
}

/* ---- chunk emitters ----------------------------------------------------- */

int ENF_EmitCtlResponse(ENF_Device *dev, const uint8_t *chunk, uint16_t len)
{
    uint16_t h = dgram_header(0, 0x0000u, dev->ctl_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    if ((uint32_t)h + 3u + len > ENF_MTU_PAYLOAD) {
        return -1;
    }
    dev->dg[h] = ENF_CH_CTL_RESPONSE;
    wr16(dev->dg + h + 1, len);
    memcpy(dev->dg + h + 3, chunk, len);
    dev->ctl_dseq++;
    return enf_tx(dev, dev->dg, (uint16_t)(h + 3 + len));
}

int ENF_EmitLogicStream(ENF_Device *dev, uint16_t push_seq,
                        uint32_t dropped_samples,
                        const uint8_t *blk, uint16_t blk_len)
{
    uint16_t body_len = (uint16_t)(7u + blk_len);
    uint16_t h = dgram_header(0, 0x0000u, dev->ctl_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    int rc;
    if ((uint32_t)h + 3u + (uint32_t)body_len > ENF_MTU_PAYLOAD) {
        return -1;
    }
    dev->dg[h] = ENF_CH_EVENT;
    wr16(dev->dg + h + 1, body_len);
    dev->dg[h + 3] = ENF_EV_LOGIC_STREAM;
    wr16(dev->dg + h + 4, push_seq);
    wr32(dev->dg + h + 6, dropped_samples);
    if (blk != NULL && blk_len > 0u) {
        memcpy(dev->dg + h + 10, blk, blk_len);
    }
    rc = enf_tx(dev, dev->dg, (uint16_t)(h + 3u + body_len));
    if (rc == 0) {
        dev->ctl_dseq++;
    }
    return rc;
}

int ENF_EmitStats(ENF_Device *dev)
{
    uint16_t h = dgram_header(dev->sid, 0x0010u, dev->ses_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    dev->dg[h] = ENF_CH_STATS;
    wr16(dev->dg + h + 1, 16);
    wr32(dev->dg + h + 3, (uint32_t)dev->produced);
    wr32(dev->dg + h + 7, (uint32_t)dev->sent);
    wr32(dev->dg + h + 11, (uint32_t)dev->dropped);
    wr32(dev->dg + h + 15, (uint32_t)dev->dma_overruns);
    {
        int rc = enf_tx(dev, dev->dg, (uint16_t)(h + 19));
        if (rc == 0) dev->ses_dseq++;
        return rc;
    }
}

/* R280: the on-board FFT's results event — a SESSION product like STATS
 * (rides ses_dseq, so the host's gap accounting stays honest), payload =
 * ENF_FftResultsPacket's 47 bytes (enf_fft.c owns the layout). */
int ENF_EmitFftResults(ENF_Device *dev, const ENF_FftResults *r)
{
    uint8_t payload[47];
    uint16_t h;
    if (ENF_FftResultsPacket(r, payload, sizeof(payload)) != 47) {
        return -1;
    }
    h = dgram_header(dev->sid, 0x0010u, dev->ses_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    dev->dg[h] = ENF_CH_EVENT;
    wr16(dev->dg + h + 1, 47);
    memcpy(dev->dg + h + 3, payload, 47);
    {
        int rc = enf_tx(dev, dev->dg, (uint16_t)(h + 3 + 47));
        if (rc == 0) dev->ses_dseq++;
        return rc;
    }
}

int ENF_EmitEndOfSession(ENF_Device *dev)
{
    uint16_t h = dgram_header(dev->sid, 0x0000u, dev->ses_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    dev->dg[h] = ENF_CH_END_OF_SESSION;
    wr16(dev->dg + h + 1, 8);
    wr32(dev->dg + h + 3, (uint32_t)dev->produced);
    wr32(dev->dg + h + 7, (uint32_t)dev->sent);
    h = (uint16_t)(h + 11u);
    /* Old parsers still see their exact eight-byte EOS. The additional
     * session-SID event is committed atomically in this SAME ENFS packet;
     * UDP sends it as a datagram and TCP wraps it as one record. Lost EOS
     * cannot be paired with a later or previous run's counters. */
    dev->dg[h] = ENF_CH_EVENT;
    wr16(dev->dg + h + 1, 34u);
    dev->dg[h + 3] = ENF_EV_FINALS64;
    dev->dg[h + 4] = ENF_FINALS64_VERSION;
    wr64(dev->dg + h + 5, dev->produced);
    wr64(dev->dg + h + 13, dev->sent);
    wr64(dev->dg + h + 21, dev->dropped);
    wr64(dev->dg + h + 29, dev->dma_overruns);
    h = (uint16_t)(h + 37u);
    /* Additive v1 event: terminal evidence from the physical ADC/DMA/DAC
     * path. The event is in the same SID/datagram as EOS, so it cannot be
     * attributed to a later run. ADC OVR values are poll-observed sticky
     * latches, not an exact number of lost conversions. */
    if (dev->port != NULL && dev->port->engine_hardware_diagnostics != NULL) {
        uint32_t adc_ovr[3] = { 0u, 0u, 0u };
        uint32_t adc_dma_error[3] = { 0u, 0u, 0u };
        uint32_t dac_underrun[2] = { 0u, 0u };
        uint32_t dac_rearm[2] = { 0u, 0u };
        int i;
        dev->port->engine_hardware_diagnostics(dev->port->ctx, adc_ovr,
            adc_dma_error, dac_underrun, dac_rearm);
        dev->dg[h] = ENF_CH_EVENT;
        wr16(dev->dg + h + 1, 54u);
        dev->dg[h + 3] = ENF_EV_HARDWARE_DIAGNOSTICS;
        /* v2: appends the stop-reason tail after the v1 payload. The v1
         * bytes are untouched and in the same order; only the version
         * byte and the trailing four bytes are new. Hosts that read only
         * v1 can ignore the extra bytes. */
        dev->dg[h + 4] = 2u;
        for (i = 0; i < 3; i++) wr32(dev->dg + h + 5u + (uint16_t)(i * 4), adc_ovr[i]);
        for (i = 0; i < 3; i++) wr32(dev->dg + h + 17u + (uint16_t)(i * 4), adc_dma_error[i]);
        for (i = 0; i < 2; i++) wr32(dev->dg + h + 29u + (uint16_t)(i * 4), dac_underrun[i]);
        for (i = 0; i < 2; i++) wr32(dev->dg + h + 37u + (uint16_t)(i * 4), dac_rearm[i]);
        wr32(dev->dg + h + 45, dev->adc_poll_gap_max_us);
        wr32(dev->dg + h + 49, dev->adc_stage_high_water);
        /* v2 tail: why the session ended (last reason + per-boot low-byte
         * counts of the three fault-ish classes). */
        dev->dg[h + 53] = (uint8_t)g_enf_last_stop_reason;
        dev->dg[h + 54] = (uint8_t)(g_enf_stop_reason_counts[ENF_STOP_REASON_FREEZE_FAULT] & 0xFFu);
        dev->dg[h + 55] = (uint8_t)(g_enf_stop_reason_counts[ENF_STOP_REASON_TX_REFUSED]  & 0xFFu);
        dev->dg[h + 56] = (uint8_t)(g_enf_stop_reason_counts[ENF_STOP_REASON_CAPACITY]    & 0xFFu);
        h = (uint16_t)(h + 57u);
    }
    if (dev->adc_capacity_stopped) {
        dev->dg[h] = ENF_CH_EVENT;
        wr16(dev->dg + h + 1, 2u);
        dev->dg[h + 3] = ENF_EV_CAPACITY_STOP;
        dev->dg[h + 4] = 1u;
        h = (uint16_t)(h + 5u);
    }
    {
        int rc = enf_tx(dev, dev->dg, h);
        if (rc == 0) dev->ses_dseq++;
        return rc;
    }
}

/* ---- R284: THE GRID-SKIP NOTICE ----------------------------------------
 * Published from the poll that took the decision, so the host learns about a
 * continuity gap while it is still filling, not when the Run ends. The Run
 * itself is NOT ended here — that was the whole point of the round.
 *
 * Refusal is harmless and never retried: the skip has already been charged to
 * `dropped`/`grid_skipped` and the grid cursor has already moved. A lost
 * notice costs the host's early warning, never a sample, and STOP's finals
 * still carry the same totals. That is deliberate: an event that cannot
 * change the data must never be allowed to block the data path. */
int ENF_EmitGridSkipEvent(ENF_Device *dev, uint32_t this_skip)
{
    static const uint64_t zero64 = 0u;
    uint8_t p[16];
    uint16_t h;
    h = dgram_header(0, 0x0000u, dev->ctl_dseq, &zero64, &zero64, dev->dg);
    wr64(p, dev->grid_skipped);
    wr32(p + 8, this_skip);
    wr32(p + 12, dev->grid_skip_high_water);
    dev->dg[h] = ENF_CH_EVENT;
    wr16(dev->dg + h + 1, (uint16_t)(1u + sizeof(p)));
    dev->dg[h + 3] = ENF_EV_GRID_SKIP;
    memcpy(dev->dg + h + 4, p, sizeof(p));
    /* dseq is stamped by enf_tx on acceptance only (R659): a refused notice
     * publishes no sequence number and the next attempt rebuilds it fresh. */
    return enf_tx(dev, dev->dg, (uint16_t)(h + 4u + sizeof(p)));
}

int ENF_EmitOverflowEvent(ENF_Device *dev){
    uint8_t ctx[24];
    uint16_t o = 0;
    uint16_t h;
    /* context TLVs: produced / sent / dropped (doc §2.4, R243 TLV ruling) */
    {
        uint8_t v[4];
        wr32(v, (uint32_t)dev->produced);
        o = (uint16_t)(o + ENF_Tlv(ctx + o, sizeof(ctx) - o, ENF_TAG_STAT_PRODUCED, v, 4));
        wr32(v, (uint32_t)dev->sent);
        o = (uint16_t)(o + ENF_Tlv(ctx + o, sizeof(ctx) - o, ENF_TAG_STAT_SENT, v, 4));
        wr32(v, (uint32_t)dev->dropped);
        o = (uint16_t)(o + ENF_Tlv(ctx + o, sizeof(ctx) - o, ENF_TAG_STAT_DROPPED, v, 4));
    }
    h = dgram_header(0, 0x0000u, dev->ctl_dseq, (const uint64_t*)0, (const uint64_t*)0, dev->dg);
    dev->dg[h] = ENF_CH_EVENT;
    wr16(dev->dg + h + 1, (uint16_t)(1 + o));
    dev->dg[h + 3] = ENF_EV_OVERFLOW;
    memcpy(dev->dg + h + 4, ctx, o);
    dev->ctl_dseq++;
    return enf_tx(dev, dev->dg, (uint16_t)(h + 4 + o));
}

/* ---- the data batch ------------------------------------------------------ */

/* the sample-source adapter: array-fed (tests) or generator-fed (device) */
typedef int16_t (*ENF_SampleSrc)(void *ctx, uint8_t ch, uint64_t n,
                                 uint8_t resolution);

static int16_t src_array(void *ctx, uint8_t ch, uint64_t n, uint8_t resolution)
{
    const int16_t *vals = (const int16_t *)ctx;
    (void)ch;
    (void)resolution;
    return vals[n];
}

static int16_t src_device(void *ctx, uint8_t ch, uint64_t n, uint8_t resolution)
{
    ENF_Device *dev = (ENF_Device *)ctx;
    return ENF_DeviceSample(dev, ch, n, resolution);
}

/* integer-exact rounding helpers (shared with enf_pack.c semantics) */
static int32_t round_half_away(int64_t num, int64_t den)
{
    if (num >= 0) {
        return (int32_t)((2 * num + den) / (2 * den));
    }
    return -(int32_t)((-2 * num + den) / (2 * den));
}

static uint64_t isqrt64(uint64_t x)
{
    uint64_t r = x, s;
    if (x == 0) {
        return 0;
    }
    while (1) {
        s = (r + x / r) / 2;
        if (s >= r) {
            break;
        }
        r = s;
    }
    return r;
}

static int32_t rms_round(uint64_t ssum, uint32_t k)
{
    uint64_t cand;
    if (k == 0) {
        return 0;
    }
    cand = isqrt64(ssum / k);
    cand = (cand >= 2) ? cand - 2 : 0;
    while (4 * ssum >= (2 * cand + 1) * (2 * cand + 1) * (uint64_t)k) {
        cand++;
    }
    return (int32_t)cand;
}

static uint16_t wr_i16(uint8_t *out, int16_t v)
{
    out[0] = (uint8_t)((uint16_t)v & 0xFFu);
    out[1] = (uint8_t)(((uint16_t)v >> 8) & 0xFFu);
    return 2;
}

static uint16_t wr_i32(uint8_t *out, int32_t v)
{
    wr32(out, (uint32_t)v);
    return 4;
}

/* One window straight from the source (no materialization: K is unbounded) */
static uint16_t pack_window_src(uint8_t mode, uint16_t k, uint8_t ch,
                                uint64_t n0, uint8_t resolution,
                                ENF_SampleSrc src, void *ctx,
                                uint8_t *out, uint16_t cap)
{
    uint16_t o = 0;
    uint32_t j;

    switch (mode) {
    case ENF_TM_RAW:
        for (j = 0; j < k; j++) {
            int16_t v = src(ctx, ch, n0 + j, resolution);
            if (resolution == 8) {
                if (o + 1 > cap) return 0;
                /* R590: the HIGH byte of the left-aligned i16. The source
                 * no longer pre-narrows, so the narrowing lives here --
                 * the only place that actually needs a byte. The emitted
                 * byte is bit-identical to the pre-R590 wire. */
                out[o++] = (uint8_t)(((uint16_t)v >> 8) & 0xFFu);
            } else {
                if (o + 2 > cap) return 0;
                o = (uint16_t)(o + wr_i16(out + o, v));
            }
        }
        return o;

    case ENF_TM_MINMAX: {
        int16_t mn, mx, v;
        if (cap < 4) return 0;
        mn = mx = src(ctx, ch, n0, resolution);
        for (j = 1; j < k; j++) {
            v = src(ctx, ch, n0 + j, resolution);
            if (v < mn) mn = v;
            if (v > mx) mx = v;
        }
        o = (uint16_t)(o + wr_i16(out + o, mn));
        o = (uint16_t)(o + wr_i16(out + o, mx));
        return o;
    }

    case ENF_TM_AVG: {
        int64_t s = 0;
        int32_t m;
        if (cap < 2) return 0;
        for (j = 0; j < k; j++) {
            s += src(ctx, ch, n0 + j, resolution);
        }
        m = round_half_away(s, (int64_t)k);
        if (m > 32767) m = 32767;
        if (m < -32768) m = -32768;
        return wr_i16(out, (int16_t)m);
    }

    case ENF_TM_SKIP:
        if (cap < 2) return 0;
        return wr_i16(out, src(ctx, ch, n0, resolution));

    case ENF_TM_RMS: {
        uint64_t ss = 0;
        int32_t r;
        if (cap < 2) return 0;
        for (j = 0; j < k; j++) {
            int16_t v = src(ctx, ch, n0 + j, resolution);
            ss += (int64_t)v * (int64_t)v;
        }
        r = rms_round(ss, k);
        if (r > 32767) r = 32767;
        return wr_i16(out, (int16_t)r);
    }

    case ENF_TM_SUM: {
        int64_t s = 0;
        if (cap < 4) return 0;
        for (j = 0; j < k; j++) {
            s += src(ctx, ch, n0 + j, resolution);
        }
        if (s > 0x7FFFFFFFll) s = 0x7FFFFFFFll;
        if (s < -0x80000000ll) s = -0x80000000ll;
        return wr_i32(out, (int32_t)s);
    }

    default:
        return 0;
    }
}

uint16_t ENF_PackWindow(uint8_t mode, uint16_t k, const int16_t *vals,
                        uint8_t resolution, uint8_t *out, uint16_t cap)
{
    return pack_window_src(mode, k, 0, 0, resolution, src_array, (void *)vals,
                           out, cap);
}

/* Packed RAW's per-datagram count reserves room for a 16-bit lossless
 * escape, even when the normal packet is 10/12/14-bit. Keep the budget
 * estimator on this same geometry; using the selected packed width here
 * would predict larger chunks than the emitter can actually send. */
static uint32_t packed_raw_max_count(uint8_t nch)
{
    uint32_t per_ch_16;
    if (nch == 0u || nch > 3u) return 0u;
    per_ch_16 = ((uint32_t)ENF_MTU_PAYLOAD - ENF_DATA_HEADER_BYTES) / nch;
    if (per_ch_16 <= 7u) return 0u;
    return (per_ch_16 - 7u) / 2u;
}

/* ---- R282-round2 (bottleneck #3): THE RETRY-WASTE LAW -----------------
 *
 * The af6a942 bench profiled 13,444,410 ADC_RAW_BLOCK calls (38.6% of one
 * core) against only 4,484,205 STREAM_SEND attempts -- 3.00 pack calls per
 * attempt, and only 1,649,705 of those attempts were accepted. The
 * arithmetic: a refused send BREAKS the emit loop without advancing `n`,
 * so the next ENF_Poll rebuilds the byte-identical datagram from the same
 * grid index and is refused again. Two thirds of every pack in that run
 * re-encoded bytes that had already been encoded.
 *
 * The WAIT is not removable and must not be: until TCP accepts the bytes
 * the sample cursor stays put, and no sample is silently dropped (R186's
 * honest backpressure). What is removable is the re-ENCODING. A datagram
 * is a pure function of (builder, channels, grid index, window count,
 * resolution), so it is built once and HELD until either it leaves or its
 * identity changes. The wire is untouched: same bytes, same order, same
 * dseq-of-the-attempt-that-succeeded, because the header's dseq is stamped
 * at the moment the datagram goes out -- a refused attempt never published
 * one and still never does.
 *
 * Cost of the hold: one MTU-sized static buffer (1472 B, D2/BSS, never on
 * the stack) and a single memcpy into the builder's scratch on reuse. That
 * copy is the cheapest honest form -- it also re-establishes the contract
 * STREAM_SEND depends on ("dev->dg is reused staging memory, invalid when
 * STREAM_SEND returns"), so no port may ever alias the held image.
 *
 * Correctness trap, handled: `dev->dg` is MUTATED IN PLACE by a failed
 * 16-bit escape retry (`failed` loop) and by dgram_header each attempt. So
 * the hold is written ONLY after a builder returns a complete datagram,
 * and the key includes the resolution/window count/index it was built for.
 */
typedef struct {
    uint8_t  slot;              /* which builder produced the image */
    uint8_t  nch;
    uint8_t  chans[3];
    uint8_t  resolution;
    uint8_t  fmt;               /* window format code on the wire */
    uint16_t k;
    uint32_t wcount;            /* windows (windows builder) or samples */
    uint64_t n;                 /* the grid index it was built from */
    uint64_t t0_us;             /* session epoch: re-armed by START */
    uint32_t rate;              /* the timestamp denominator */
    uint32_t dseq;              /* the sequence it carried */
} DgHoldKey;

static uint8_t   dg_hold_valid;
static uint16_t  dg_hold_len;
static DgHoldKey dg_hold_key;
static uint8_t   dg_hold[ENF_MTU_PAYLOAD];

static void dg_hold_forget(void)
{
    dg_hold_valid = 0u;
    dg_hold_len = 0u;
}

/* R282-round2: a session never inherits a held image (defensive; the key
 * already carries t0_us and dseq). Called from START. */
void ENF_StreamHoldReset(void)
{
    dg_hold_forget();
}

/* Exact field equality -- no hash, no collisions. Everything that can
 * change even one byte of the image is here, INCLUDING the session epoch
 * (t0_us) and dseq, so a reused image can never belong to another session
 * or claim a sequence number it was not built with. */
static int dg_hold_hit(uint8_t slot, uint8_t nch, const uint8_t *chans,
                       uint64_t n, uint32_t wcount, uint8_t resolution,
                       const ENF_Device *dev)
{
    const DgHoldKey *k = &dg_hold_key;
    if (dg_hold_valid == 0u) return 0;
    if (k->slot != slot || k->nch != nch || k->resolution != resolution
        || k->wcount != wcount || k->n != n || k->t0_us != dev->t0_us
        || k->rate != dev->cfg.rate || k->dseq != dev->ses_dseq
        || k->k != dev->cfg.k || k->fmt != ENF_FmtCode(&dev->cfg)) return 0;
    if (k->chans[0] != chans[0]) return 0;
    if (nch > 1u && k->chans[1] != chans[1]) return 0;
    if (nch > 2u && k->chans[2] != chans[2]) return 0;
    return 1;
}

static void dg_hold_store(uint8_t slot, uint8_t nch, const uint8_t *chans,
                          uint64_t n, uint32_t wcount, uint8_t resolution,
                          const ENF_Device *dev, uint16_t len)
{
    if (len == 0u || len > ENF_MTU_PAYLOAD) {
        dg_hold_forget();
        return;
    }
    dg_hold_key.slot = slot;
    dg_hold_key.nch = nch;
    dg_hold_key.chans[0] = chans[0];
    dg_hold_key.chans[1] = (nch > 1u) ? chans[1] : 0u;
    dg_hold_key.chans[2] = (nch > 2u) ? chans[2] : 0u;
    dg_hold_key.resolution = resolution;
    dg_hold_key.fmt = ENF_FmtCode(&dev->cfg);
    dg_hold_key.k = dev->cfg.k;
    dg_hold_key.wcount = wcount;
    dg_hold_key.n = n;
    dg_hold_key.t0_us = dev->t0_us;
    dg_hold_key.rate = dev->cfg.rate;
    dg_hold_key.dseq = dev->ses_dseq;
    memcpy(dg_hold, dev->dg, len);
    dg_hold_len = len;
    dg_hold_valid = 1u;
}

/* Reuse: the held image goes back into dev->dg and its dseq is stamped for
 * THIS attempt (the builders stamp the same field; a refused attempt never
 * published a dseq and still never does). */
static uint16_t dg_hold_take(ENF_Device *dev)
{
    memcpy(dev->dg, dg_hold, dg_hold_len);
    wr32(dev->dg + 8, dev->ses_dseq);
    return dg_hold_len;
}

/* v1 packed RAW uses exact per-channel sample counts. Size every packet for
 * the worst-case 16-bit escape, snapshot each sample ONCE before encoding,
 * then try the selected width. If any low bit is meaningful, or the helper
 * unexpectedly refuses, re-emit the SAME snapshot as 16-bit offset-binary.
 * No ADC bit is discarded and no source is re-read during that fallback. */
/* Exact first-sample timestamp without n*1e6 overflowing at long epochs.
 * Saturation is only relevant once the u64 microsecond wire itself is full. */
static uint64_t grid_timestamp(uint64_t t0, uint64_t n, uint32_t rate)
{
    uint64_t seconds, fraction, base;
    if (rate == 0u) return t0;
    seconds = n / rate;
    fraction = ((n % rate) * 1000000ull) / rate;
    if (seconds > (UINT64_MAX - t0) / 1000000ull) return UINT64_MAX;
    base = t0 + seconds * 1000000ull;
    return fraction > UINT64_MAX - base ? UINT64_MAX : base + fraction;
}

static void stream_packed_raw(ENF_Device *dev, uint64_t n_from, uint64_t n_count,
                              uint8_t flush)
{
    const ENF_Config *cfg = &dev->cfg;
    uint8_t chans[3], nch = 0, ci;
    uint64_t n = n_from, end;
    uint32_t max_count, max_reachable, threshold;
    if (n_count > UINT64_MAX - n_from) return;
    end = n_from + n_count;
    unsigned shift, mask;
    if (cfg->resolution != 10u && cfg->resolution != 12u && cfg->resolution != 14u)
        return;
    for (ci = 0; ci < 3u; ci++)
        if (cfg->channels & (1u << ci)) chans[nch++] = ci;
    if (nch == 0u || (cfg->channels & ~0x07u) != 0u || cfg->rate == 0u)
        return;
    /* [28-byte ENFS data header] + nch * ([3-byte chunk header]
     * [4-byte packed metadata] + count * 2 for the 16-bit escape) fits
     * the packet ceiling and scratch. The budget uses this same count. */
    max_count = packed_raw_max_count(nch);
    if (max_count == 0u || max_count * nch > ENF_MTU_PAYLOAD / 2u) return;
    max_reachable = max_count < ENF_POLL_BATCH_MAX ? max_count : ENF_POLL_BATCH_MAX;
    threshold = (uint32_t)nch * (7u + (max_reachable * cfg->resolution + 7u) / 8u);
    if (threshold > ENF_DG_EMIT_MIN) threshold = ENF_DG_EMIT_MIN;
    shift = 16u - cfg->resolution;
    mask = (1u << shift) - 1u;
    while (n < end) {
        uint32_t count = end - n > max_count ? max_count : (uint32_t)(end - n), w;
        uint16_t h;
        uint8_t wire_bits = cfg->resolution, failed;
        uint64_t tstamp;
        if (count > max_count) count = max_count;
        if (!flush && (uint32_t)nch * (7u + (count * cfg->resolution + 7u) / 8u) < threshold)
            break;                          /* hold tail; STOP flushes it */
        for (ci = 0; ci < nch; ci++) {
            for (w = 0; w < count; w++) {
                int16_t v = ENF_DeviceSample(dev, chans[ci], n + w, cfg->resolution);
                dev->adc_packed_scratch[(uint32_t)ci * count + w] = v;
                if (((uint16_t)v & mask) != 0u) wire_bits = 16u;
            }
        }
        tstamp = grid_timestamp(dev->t0_us, n, cfg->rate);
        /* A refused send leaves `n` untouched, so this exact datagram will
         * be asked for again. Build it once, then replay the held image.
         * The samples for a grid index are immutable, so a replay is
         * byte-identical to a rebuild -- including the 16-bit escape that
         * the first build may have chosen. */
        if (dg_hold_hit(1u, nch, chans, n, count, cfg->resolution, dev)) {
            h = dg_hold_take(dev);
        } else {
        do {
            failed = 0u;
            {
            uint64_t sidx = n;
            h = dgram_header(dev->sid, (uint16_t)(0x0001u | 0x0020u | (ENF_FMT_PACKED_RAW << 1)),
                             dev->ses_dseq, &tstamp, &sidx, dev->dg);
            }
            for (ci = 0; ci < nch; ci++) {
                uint16_t clen = (uint16_t)(4u + (count * wire_bits + 7u) / 8u);
                uint16_t o = (uint16_t)(h + 3u);
                const int16_t *samples = dev->adc_packed_scratch + (uint32_t)ci * count;
                dev->dg[h] = chans[ci];
                wr16(dev->dg + h + 1u, clen);
                dev->dg[o] = 1u;
                dev->dg[o + 1u] = wire_bits;
                wr16(dev->dg + o + 2u, (uint16_t)count);
                if (wire_bits == 16u) {
                    for (w = 0; w < count; w++)
                        wr16(dev->dg + o + 4u + 2u * w, (uint16_t)samples[w] ^ 0x8000u);
                } else {
                    size_t written = 0;
                    if (ENF_RawAdcPack(wire_bits, samples, count, dev->dg + o + 4u,
                                       (size_t)(ENF_MTU_PAYLOAD - o - 4u), &written) != 0
                        || written != (size_t)(clen - 4u)) {
                        failed = 1u;
                        break;
                    }
                }
                h = (uint16_t)(h + 3u + clen);
            }
            if (failed) wire_bits = 16u;    /* lossless retry from scratch */
        } while (failed);
        dg_hold_store(1u, nch, chans, n, count, cfg->resolution, dev, h);
        }
        if (enf_tx(dev, dev->dg, h) != 0) {
            note_data_tx_refused(dev);
            if (dev->port != NULL && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL)
                && (!flush || dev->port->engine_freeze64 != NULL))
                break;                      /* keep live/frozen hardware cursor for retry */
            dev->ses_dseq++;
            dev->dropped += count;           /* once per grid, not per channel */
            if (!dev->overflow_evented) {
                dev->overflow_evented = 1;
                (void)ENF_EmitOverflowEvent(dev);
            }
        } else {
            dev->ses_dseq++;
            dev->sent += count;
        }
        n += count;
    }
    dev->pack_pos = n;
    if (dev->produced < n) dev->produced = n;
}

void ENF_StreamDataBatch(ENF_Device *dev, uint64_t n_from, uint64_t n_count,
                         uint8_t flush)
{
    const ENF_Config *cfg = &dev->cfg;
    uint8_t chans[3];
    uint8_t nch = 0, ci;
    uint32_t max_wire_windows;
    uint16_t k = (cfg->transfer != ENF_TM_RAW) ? cfg->k : 1;
    uint16_t wb = ENF_WindowWireBytes(cfg->transfer, k, cfg->resolution);
    uint64_t n = n_from, end;
    uint8_t fmt = ENF_FmtCode(cfg);
    if (n_count > UINT64_MAX - n_from) return;
    end = n_from + n_count;

    if (dev->packed_raw && cfg->transfer == ENF_TM_RAW) {
        stream_packed_raw(dev, n_from, n_count, flush);
        return;
    }
    for (ci = 0; ci < 8; ci++) {
        if (cfg->channels & (1u << ci)) {
            if (nch < 3) {
                chans[nch++] = ci;          /* CH = channels_mask bit position */
            }
        }
    }

    if (nch == 0u || k == 0u || wb == 0u) return;
    /* Compute this once per bounded batch, not once per datagram. */
    max_wire_windows = (ENF_MTU_PAYLOAD - 28u - 3u * (uint32_t)nch)
                       / ((uint32_t)nch * wb);
    while (n < end) {
        uint32_t wcount32;
        uint16_t wcount, h;
        uint64_t tstamp;
        uint32_t w;

        if (cfg->transfer != ENF_TM_RAW && end - n < k) {
            break;                          /* incomplete window: not sent */
        }
        /* Same MTU/window bounds as the former per-sample while loop, but
         * constant time. At 3 MS/s 2ch I8 that loop evaluated ~3 million
         * multiply/compare pairs per second just to choose packet sizes.
         * The division includes BOTH chunk headers and leaves the same
         * unsent tail for STOP; neither the datagram shape nor dseq changes. */
        wcount32 = max_wire_windows;
        if ((uint64_t)wcount32 > (end - n) / k)
            wcount32 = (uint32_t)((end - n) / k);
        if (wcount32 == 0u) break;
        wcount = (uint16_t)wcount32;
        if (!flush) {
            /* The coalescing target cannot exceed the most a bounded Poll
             * can pack: otherwise K=16 MINMAX on one channel (515 bytes)
             * and many larger K/mode/mask combinations never emit at all.
             * START refuses K > the poll budget, so at least one complete
             * window can make progress. Preserve the 700-byte target where
             * attainable; retain smaller tails until a full bounded batch. */
            uint32_t max_windows = ENF_POLL_BATCH_MAX / k;
            uint32_t reachable = (uint32_t)nch * (3u + max_windows * wb);
            uint32_t threshold = reachable < ENF_DG_EMIT_MIN ? reachable : ENF_DG_EMIT_MIN;
            if ((uint32_t)nch * (3u + (uint32_t)wcount * wb) < threshold) {
                break;
            }
        }
        tstamp = grid_timestamp(dev->t0_us, n, cfg->rate);
        /* Bottleneck #3 lives HERE. A refused send breaks the loop below
         * with `n` unmoved; the next poll re-enters this function and asks
         * the packer for the identical datagram -- 3.00 times per accepted
         * datagram in the af6a942 bench. Replay the held image instead of
         * re-encoding it. The samples behind a grid index never change, so
         * the image is byte-identical; only the dseq is stamped fresh, and
         * only when this attempt is the one that goes out. */
        if (dg_hold_hit(2u, nch, chans, n, wcount, cfg->resolution, dev)) {
            h = dg_hold_take(dev);
        } else {
        {
        uint64_t sidx = n;
        h = dgram_header(dev->sid, (uint16_t)(0x0001u | 0x0020u | (uint16_t)(fmt << 1)),
                         dev->ses_dseq, &tstamp, &sidx, dev->dg);
        }
        for (ci = 0; ci < nch; ci++) {
            uint16_t clen = (uint16_t)((uint32_t)wcount * wb);
            uint16_t o = (uint16_t)(h + 3);
            dev->dg[h] = chans[ci];
            wr16(dev->dg + h + 1, clen);
            if (cfg->transfer == ENF_TM_RAW
                && (cfg->resolution == 8u || cfg->resolution == 16u)
                && dev->port != NULL
                && dev->port->engine_sample_raw_block != NULL
                && ((dev->port->engine_status64 != NULL
                     && dev->port->engine_sample64 != NULL)
                    || (dev->port->engine_sample != NULL
                        && dev->sample_fn == dev->port->engine_sample))) {
                if ((uint32_t)o + (uint32_t)clen > ENF_MTU_PAYLOAD) {
                    return;
                }
                dev->port->engine_sample_raw_block(chans[ci], n, wcount,
                                                   cfg->resolution,
                                                   dev->dg + o);
                o = (uint16_t)(o + clen);
            } else {
                for (w = 0; w < wcount; w++) {
                    uint16_t wlen = pack_window_src(cfg->transfer, k, chans[ci],
                                                    n + w * k, cfg->resolution,
                                                    src_device, dev,
                                                    dev->dg + o,
                                                    (uint16_t)(ENF_MTU_PAYLOAD - o));
                    if (wlen != wb) {
                        return;                 /* internal inconsistency: abort */
                    }
                    o = (uint16_t)(o + wlen);
                }
            }
            h = (uint16_t)(h + 3 + clen);
        }
        if (h > ENF_MTU_PAYLOAD) {
            return;
        }
        dg_hold_store(2u, nch, chans, n, wcount, cfg->resolution, dev, h);
        }
        if (enf_tx(dev, dev->dg, h) != 0) {
            note_data_tx_refused(dev);
            if (dev->port != NULL && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL)
                && (!flush || dev->port->engine_freeze64 != NULL)) {
                /* R186: transient stream TX backpressure (e.g. a full LwIP
                 * pbuf pool or TCP send buffer) during live hardware streaming
                 * — HOLD n in the deep SDRAM staging ring without advancing
                 * ses_dseq or dropping samples, so ENF_Poll retries it. */
                break;
            }
            /* R250 grid law: the counters are in GRID units — a datagram
             * with wcount windows carries wcount*K units NO MATTER how many
             * channel chunks ride it (the chunks are the same window, one
             * per channel; the single-channel numbers are unchanged). */
            dev->ses_dseq++;
            dev->dropped += (uint32_t)wcount * k;
            if (!dev->overflow_evented) {
                dev->overflow_evented = 1;
                (void)ENF_EmitOverflowEvent(dev);
            }
        } else {
            dev->ses_dseq++;
            dev->sent += (uint32_t)wcount * k;          /* grid units (R250) */
        }
        n += (uint32_t)wcount * k;
    }
    /* R243k: the un-sent tail is HELD at the cursor, not dropped; produced
     * only advances if this direct call runs ahead of the generation
     * counter (ENF_Poll owns produced while streaming). */
    dev->pack_pos = n;
    if (dev->produced < n) {
        dev->produced = n;
    }
}

/* ---- B3 (R661): the measured aggregate formula -----------------------
 * How many bytes a session of `grid` grid samples really puts on the
 * wire. Derived from the packer's own geometry and then CHECKED against
 * the packer byte for byte in r661_b3_aggregate_bench(); if the packer
 * ever changes shape, that bench fails rather than this quietly lying.
 *
 * window_bytes / window_grid is the transfer mode's compression: RAW
 * spends 2 bytes on 1 grid sample, MIN/MAX spends 4 on K, and every
 * single-value mode (AVG, RMS, SUM, SKIP) spends 2 on K. */
static void enf_window_shape_ex(uint8_t transfer, uint16_t k, uint8_t resolution,
                                uint32_t *wbytes, uint32_t *wgrid)
{
    if (transfer == ENF_TM_RAW || k == 0u) {
        *wbytes = (resolution == 8u) ? 1u : 2u;
        *wgrid = 1u;
    } else if (transfer == ENF_TM_MINMAX || transfer == ENF_TM_SUM) {
        /* MIN/MAX is two i16 extremes; SUM is one i32 accumulator. Both
         * spend FOUR bytes per window. Measuring caught this: the first
         * version of this formula assumed every non-MINMAX mode was a
         * single i16 and under-predicted SUM by exactly half. An
         * estimate would never have noticed - the bench did, on its
         * first run. */
        *wbytes = 4u; *wgrid = k;
    } else {
        *wbytes = 2u; *wgrid = k;      /* AVG, RMS, SKIP: one i16 */
    }
}

uint32_t ENF_StreamGridPerDatagramEx(uint8_t nch, uint8_t transfer, uint16_t k,
                                     uint8_t resolution)
{
    uint32_t usable, per_ch, wbytes, wgrid, windows;
    if (nch == 0u) return 0u;
    enf_window_shape_ex(transfer, k, resolution, &wbytes, &wgrid);
    /* the 28-byte data header, then three bytes of chunk header per channel */
    usable = (uint32_t)ENF_MTU_PAYLOAD - ENF_DATA_HEADER_BYTES
             - 3u * (uint32_t)nch;
    per_ch = usable / (uint32_t)nch;
    if (wbytes >= 2u) {
        per_ch &= ~1u;                  /* whole 16-bit samples only */
    }
    windows = per_ch / wbytes;
    if (windows == 0u) return 0u;
    return windows * wgrid;
}

uint64_t ENF_StreamWireBytesEx(uint8_t nch, uint8_t transfer, uint16_t k,
                               uint8_t resolution, uint64_t grid)
{
    uint32_t gpd = ENF_StreamGridPerDatagramEx(nch, transfer, k, resolution);
    uint32_t wbytes, wgrid;
    uint64_t dgrams, payload;
    if (gpd == 0u || nch == 0u || grid == 0u) return 0u;
    enf_window_shape_ex(transfer, k, resolution, &wbytes, &wgrid);
    dgrams = (grid + gpd - 1u) / gpd;
    payload = (grid / wgrid) * (uint64_t)wbytes * (uint64_t)nch;
    return dgrams * (ENF_DATA_HEADER_BYTES + 3u * (uint64_t)nch) + payload;
}

uint64_t ENF_StreamAggregateBpsEx(uint8_t nch, uint8_t transfer, uint16_t k,
                                  uint8_t resolution, uint32_t rate_hz)
{
    /* One second of grid samples is exactly `rate_hz` of them. */
    return ENF_StreamWireBytesEx(nch, transfer, k, resolution,
                                 (uint64_t)rate_hz);
}

uint32_t ENF_StreamGridPerDatagram(uint8_t nch, uint8_t transfer, uint16_t k)
{
    return ENF_StreamGridPerDatagramEx(nch, transfer, k, 16u);
}

uint64_t ENF_StreamWireBytes(uint8_t nch, uint8_t transfer, uint16_t k,
                             uint64_t grid)
{
    return ENF_StreamWireBytesEx(nch, transfer, k, 16u, grid);
}

uint64_t ENF_StreamAggregateBps(uint8_t nch, uint8_t transfer, uint16_t k,
                                uint32_t rate_hz)
{
    return ENF_StreamAggregateBpsEx(nch, transfer, k, 16u, rate_hz);
}

uint64_t ENF_StreamPackedAggregateBps(uint8_t nch, uint8_t bits,
                                      uint32_t rate_hz)
{
    uint32_t max_count;
    uint64_t full_dgrams, tail_count, dgrams;
    uint64_t full_bytes, tail_bytes, payload;
    if (nch == 0u || rate_hz == 0u
        || (bits != 10u && bits != 12u && bits != 14u)) {
        return 0u;
    }
    /* Format 7 is emitted with a 28-byte ENFS data header and, per channel,
     * a 3-byte chunk header + 4-byte packed metadata + bitstream. Packets
     * reserve the 16-bit escape count, and each chunk rounds its bitstream
     * up independently to a whole byte. */
    max_count = packed_raw_max_count(nch);
    if (max_count == 0u) return 0u;
    full_dgrams = (uint64_t)rate_hz / max_count;
    tail_count = (uint64_t)rate_hz % max_count;
    dgrams = full_dgrams + (tail_count != 0u ? 1u : 0u);
    full_bytes = ((uint64_t)max_count * bits + 7u) / 8u;
    tail_bytes = tail_count != 0u ? (tail_count * bits + 7u) / 8u : 0u;
    payload = ((full_dgrams * full_bytes + tail_bytes) * nch);
    return dgrams * (ENF_DATA_HEADER_BYTES + 7u * (uint64_t)nch) + payload;
}
