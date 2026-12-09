/*
 * enf_ctl.c — the ENF-CTL v1.1 command plane: the buffer-scan parser and
 * the dispatcher (response cache, execution, statuses, the config-first
 * and order gates). The serial plane is RECEIVE-ONLY on the device: every
 * answer rides ENF-STREAM (ENF_EmitCtlResponse).
 *
 * Same algorithm as the twin's CTLParser/Device — the host C tests prove
 * frame-level byte parity.
 */

#include "enf_internal.h"

/* R-new (B3, HW): the most recent session stop's reason, for diagnostics
 * only. No control path reads these. Diagnostic counters are per-boot
 * and deliberately NOT reset by START except g_enf_last_stop_reason. */
volatile uint8_t  g_enf_last_stop_reason = ENF_STOP_REASON_NONE;
volatile uint32_t g_enf_stop_reason_counts[6] = { 0u, 0u, 0u, 0u, 0u, 0u };

/* Records why the session ended. Call exactly once per stop path.
 * Must never block, never printf, never touch the ADC or DMA. */
static void enf_note_stop_reason(uint8_t reason)
{
    if (reason < 6u) {
        g_enf_stop_reason_counts[reason]++;
    }
    g_enf_last_stop_reason = reason;
}

void enf_note_stop_reason_public(uint8_t reason)
{
    enf_note_stop_reason(reason);
}

/* Finish only produced, complete windows; the residual incomplete window
 * cannot be represented by the selected transfer family. Book it once as
 * dropped before the STOP/MAXPERF finals; do not fabricate a padded window.
 * This reconciles the known software cursor, not samples never observed by
 * the engine between its last Poll and the physical stop. */
static void flush_session_tail(ENF_Device *dev)
{
    if (dev->produced > dev->pack_pos) {
        ENF_StreamDataBatch(dev, dev->pack_pos, dev->produced - dev->pack_pos, 1u);
        if (dev->produced > dev->pack_pos) {
            dev->dropped += dev->produced - dev->pack_pos;
            dev->pack_pos = dev->produced;
        }
    }
}

/* Opt-in ports can stop pacing/DMA first and expose only their observed
 * common prefix. Older/P0 ports keep the previous flush-then-stop ordering.
 * Even a successful freeze is not proof of the final physical conversion. */
static uint8_t stop_session(ENF_Device *dev)
{
    if (dev->port != NULL && dev->port->engine_status64 != NULL &&
        dev->port->engine_freeze64 != NULL) {
        uint64_t w = 0u, lost = 0u, common;
        uint16_t k = dev->cfg.transfer == ENF_TM_RAW ? 1u : dev->cfg.k;
        if (dev->pack_pos > dev->produced) dev->pack_pos = dev->produced;
        if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost) != 0 ||
            w < dev->produced) {
            /* Unknown hardware state: do not read a possibly moving buffer,
             * report successful finals, or allow a new acquisition/MaxPerf. */
            dev->engine_freeze_fault = 1u;
            dev->streaming = 0u;
            dev->packed_raw = 0u;
            dev->eos_pending = 0u;
            dev->cache_valid = 0u;
            enf_note_stop_reason(ENF_STOP_REASON_FREEZE_FAULT);
            return ENF_ST_BUSY;
        }
        common = w > dev->pack_pos ? w - dev->pack_pos : 0u;
        if (lost > common) lost = common;
        dev->produced = w;
        if (lost != 0u) {
            dev->dropped += lost;
            dev->dma_overruns += lost;
            dev->pack_pos += lost;
        }
        /* Match live-Poll's original grid after a ring loss. */
        if (k > 1u && dev->pack_pos < dev->produced) {
            uint32_t rem = (uint32_t)(dev->pack_pos % k);
            if (rem != 0u) {
                uint32_t skip = (uint32_t)k - rem;
                uint64_t present = dev->produced - dev->pack_pos;
                if (skip > present) skip = (uint32_t)present;
                dev->pack_pos += skip;
                dev->dropped += skip;
            }
        }
        if (lost != 0u && !dev->overflow_evented) {
            dev->overflow_evented = 1u;
            (void)ENF_EmitOverflowEvent(dev);
        }
        /* Once physically frozen, a TX refusal is NOT permission to
         * discard the surviving SDRAM tail. Leave the SID and cursor live,
         * return a typed BUSY answer; the next Poll/retry may drain it.
         * Only an incomplete aggregate K window is unrepresentable. */
        if (dev->produced > dev->pack_pos) {
            uint64_t attempt = dev->produced - dev->pack_pos;
            if (dev->replay_enabled && attempt > ENF_POLL_BATCH_MAX)
                attempt = (ENF_POLL_BATCH_MAX / k) * k;
            if (attempt != 0u) ENF_StreamDataBatch(dev, dev->pack_pos, attempt, 1u);
            if (dev->produced - dev->pack_pos >= k) {
                dev->resp_body[0] = 'D'; dev->resp_body[1] = 'R'; dev->resp_body[2] = 'N';
                dev->resp_body_len = 3u;
                enf_note_stop_reason(ENF_STOP_REASON_TX_REFUSED);
                return ENF_ST_BUSY;
            }
            dev->dropped += dev->produced - dev->pack_pos;
            dev->pack_pos = dev->produced;
        }
        dev->streaming = 0u;
    } else {
        flush_session_tail(dev);
        dev->streaming = 0u;
        if (dev->port != NULL && dev->port->engine_stop != NULL)
            dev->port->engine_stop(dev->port->ctx);
    }
    dev->packed_raw = 0u;
    dev->eos_pending = 1u;
    dev->cache_valid = 0u;
    enf_note_stop_reason(ENF_STOP_REASON_HOST_REQUEST);
    return ENF_ST_OK;
}

/* Both the explicit command and SET_LOGIC's inline tag share this path.
 * The port's callbacks are requests, not proof of physical quiescence. */
static uint8_t logic_maxperf_transition(ENF_Device *dev, uint8_t en)
{
    if (dev->engine_freeze_fault || dev->output_quiesce_fault) return ENF_ST_BUSY;
    if (dev->logic_armed != 0u) {
        (void)ENF_LogicStop(dev);
    }
    if (en != 0u) {
        uint8_t c, m, output_fault = 0u;
        if (dev->streaming) {
            uint8_t stop_st = stop_session(dev);
            if (stop_st != ENF_ST_OK) return stop_st;
        }
        /* Stop every known competing DMA output even if an earlier stop
         * failed. Never claim a failed/missing stop made its output idle. */
        for (c = 0u; c < ENF_DAC_CHANNELS; c++) {
            if (dev->dac.ch[c].running != 0u) {
                if (dev->port == NULL || dev->port->dac_stop == NULL ||
                    dev->port->dac_stop(dev->port->ctx, c) != 0) {
                    output_fault = 1u;
                } else {
                    dev->dac.ch[c].running = 0u;
                }
            }
        }
        for (m = 0u; m < ENF_PWM_OUTPUT_COUNT; m++) {
            ENF_PwmPattern *q = &dev->pwm.pat[m];
            if (q->running != 0u || q->hardware_owned != 0u) {
                if (dev->port == NULL || dev->port->pwm_pattern_stop == NULL ||
                    dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0) {
                    output_fault = 1u;
                } else {
                    q->running = 0u;
                    q->hardware_owned = 0u;
                    /* A new incomplete upload can carry a future hold request
                     * while older hardware is running or held. Do not turn
                     * that request into an automatic start after MAXPERF. */
                    if (dev->pwm.pat_staging_output != m || q->received >= q->points)
                        q->hold_start = 0u;
                }
            }
        }
        if (output_fault != 0u) {
            dev->output_quiesce_fault = 1u;
            return ENF_ST_BUSY;
        }
        if (dev->port != NULL && dev->port->logic_maxperf != NULL) {
            dev->port->logic_maxperf(dev->port->ctx, 1u);
        }
        dev->logic.maxperf = 1u;
    } else {
        dev->logic.maxperf = 0u;
        if (dev->logic.rate_hz > ENF_LOGIC_MAX_RATE) {
            dev->logic.rate_hz = 1000000u;
        }
        if (dev->port != NULL && dev->port->logic_maxperf != NULL) {
            dev->port->logic_maxperf(dev->port->ctx, 0u);
        }
    }
    return ENF_ST_OK;
}

/* A port without a live sample engine remains byte-for-byte legacy. */
static int packed_raw_available(const ENF_Device *dev)
{
    return dev->port != NULL && dev->port->engine_start != NULL
        && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL)
        && (dev->port->engine_sample != NULL ||
            (dev->port->engine_status64 != NULL && dev->port->engine_sample64 != NULL));
}

/* ---- the parser --------------------------------------------------------- */

static int find_sync(const uint8_t *buf, uint16_t len)
{
    uint16_t i;
    for (i = 0; (uint16_t)(i + 3u) <= len; i++) {
        if (buf[i] == 'E' && buf[i + 1] == 'N' && buf[i + 2] == 'F') {
            return i;
        }
    }
    return -1;
}

/* Bounded append. The pending state of a HONEST stream never exceeds one
 * incomplete frame (1034) plus one feed, so overflow only happens under a
 * garbage flood — then the oldest bytes go first (saturating garbage
 * counter); the hunt continues. */
static void parser_append(ENF_CTLParser *p, const uint8_t *data, uint16_t len)
{
    uint32_t need = (uint32_t)p->len + len;
    if (need > ENF_CTL_RX_BUF) {
        uint32_t drop = need - ENF_CTL_RX_BUF;
        if (drop > p->len) {
            uint32_t skip = drop - p->len;
            data += skip;
            len = (uint16_t)(len - skip);
            drop = p->len;
        }
        memmove(p->buf, p->buf + drop, (uint16_t)(p->len - drop));
        p->len = (uint16_t)(p->len - drop);
        p->garbage = (uint16_t)(p->garbage + drop);
    }
    memcpy(p->buf + p->len, data, len);
    p->len = (uint16_t)(p->len + len);
}

void ENF_CtlParse(ENF_CTLParser *p, const uint8_t *data, uint16_t len,
                  void (*on_frame)(ENF_Device *, uint8_t, uint8_t,
                                   const uint8_t *, uint16_t),
                  ENF_Device *ctx)
{
    parser_append(p, data, len);

    while (1) {
        int sync = find_sync(p->buf, p->len);
        uint16_t ln, want, got;

        if (sync < 0) {
            /* keep the last 2 bytes (a possible partial sync) + count */
            if (p->len > 2) {
                p->garbage = (uint16_t)(p->garbage + (p->len - 2));
                memmove(p->buf, p->buf + (p->len - 2), 2);
                p->len = 2;
            }
            return;
        }
        if (sync > 0) {
            p->garbage = (uint16_t)(p->garbage + sync);
            memmove(p->buf, p->buf + sync, (uint16_t)(p->len - sync));
            p->len = (uint16_t)(p->len - sync);
        }
        if (p->len < 8) {
            return;                                          /* need VER..LEN */
        }
        ln = (uint16_t)((uint16_t)p->buf[6] | ((uint16_t)p->buf[7] << 8));
        if (ln > ENF_MAX_PAYLOAD) {
            p->bad_len++;
            memmove(p->buf, p->buf + 1, (uint16_t)(p->len - 1));
            p->len--;
            continue;                       /* hunt from the next byte */
        }
        if (p->len < (uint16_t)(10 + ln)) {
            return;                                          /* need the frame */
        }
        if (p->buf[3] != ENF_PROTO_VER) {
            p->bad_ver++;
            memmove(p->buf, p->buf + 1, (uint16_t)(p->len - 1));
            p->len--;
            continue;
        }
        got = ENF_Crc16(p->buf + 3, (size_t)(5 + ln));
        want = (uint16_t)((uint16_t)p->buf[8 + ln] | ((uint16_t)p->buf[9 + ln] << 8));
        if (got != want) {
            p->bad_crc++;
            memmove(p->buf, p->buf + 1, (uint16_t)(p->len - 1));
            p->len--;
            continue;
        }
        on_frame(ctx, p->buf[4], p->buf[5], p->buf + 8, ln);
        memmove(p->buf, p->buf + (uint16_t)(10 + ln),
                (uint16_t)(p->len - (10 + ln)));
        p->len = (uint16_t)(p->len - (10 + ln));
    }
}

/* ---- helpers ------------------------------------------------------------- */

static uint16_t wr16b(uint8_t *p, uint16_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)(v >> 8);
    return 2;
}

/* ---- A-FW-09 (R661): the self-describing START refusal ---------------
 * Fills the same additive 'A','S' body the ADC-stage path uses, with
 * version 2 and a library substage, and returns the status unchanged.
 * A host that does not know version 2 reads the status byte exactly as
 * it always did; one that does, learns WHICH of the five ERR_PARAMs it
 * just received. hal_status is 0xFF and the RES readbacks are
 * 0xFFFFFFFF because none of these refusals touched silicon - the same
 * "no reading happened" convention the header already defines. */
static uint16_t wr32b(uint8_t *p, uint32_t v);
static uint8_t start_refuse(ENF_Device *dev, uint8_t *b, uint8_t sub,
                            uint8_t st)
{
    b[0] = 'A'; b[1] = 'S'; b[2] = 2u;
    b[3] = sub;
    b[4] = 0u;                     /* no engine was selected */
    b[5] = dev->cfg.resolution;
    b[6] = 0xFFu;                  /* no HAL call occurred */
    b[7] = 0u;
    (void)wr32b(b + 8, 0u);
    (void)wr32b(b + 12, 0xFFFFFFFFu);
    (void)wr32b(b + 16, 0xFFFFFFFFu);
    dev->resp_body_len = 20u;
    return st;
}

static uint16_t wr32b(uint8_t *p, uint32_t v)
{
    p[0] = (uint8_t)(v & 0xFFu);
    p[1] = (uint8_t)((v >> 8) & 0xFFu);
    p[2] = (uint8_t)((v >> 16) & 0xFFu);
    p[3] = (uint8_t)((v >> 24) & 0xFFu);
    return 4;
}

static void wr64b(uint8_t *p, uint64_t v)
{
    (void)wr32b(p, (uint32_t)v);
    (void)wr32b(p + 4, (uint32_t)(v >> 32));
}

static void status_diagnostics_body(ENF_Device *dev, uint8_t *out,
                                    uint64_t sample_us, uint8_t reset_window)
{
    uint8_t flags = 0u;
    uint32_t pending32, capacity = 0u, free_bytes = 0u;
    uint32_t tx_run_high_water = 0u, tx_window_high_water = 0u;
    uint64_t pending = dev->produced > dev->pack_pos
                     ? dev->produced - dev->pack_pos : 0u;
    uint16_t o = 0u;

    if (dev->port != NULL && dev->port->now_us != NULL)
        flags |= ENF_STATUS_DIAG_CLOCK_VALID;
    if (dev->sid != 0u)
        flags |= ENF_STATUS_DIAG_SESSION_VALID;
    if (dev->port != NULL
        && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL)) {
        flags |= ENF_STATUS_DIAG_ADC_STAGE_VALID;
        if (pending > dev->adc_stage_window_high_water)
            dev->adc_stage_window_high_water = pending > UINT32_MAX
                ? UINT32_MAX : (uint32_t)pending;
    }
    pending32 = pending > UINT32_MAX ? UINT32_MAX : (uint32_t)pending;
    if (dev->port != NULL && dev->port->stream_tx_diagnostics != NULL) {
        flags |= (uint8_t)(dev->port->stream_tx_diagnostics(dev->port->ctx,
            &capacity, &free_bytes, &tx_run_high_water, &tx_window_high_water,
            reset_window) & (ENF_STATUS_DIAG_TXBUF_SUPPORTED
                | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
                | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID));
    }
    if (dev->tx_refused_count != 0u)
        flags |= ENF_STATUS_DIAG_TX_REFUSAL_SEEN;

    out[o++] = ENF_STATUS_DIAG_VERSION;
    out[o++] = flags;
    out[o++] = dev->stream_transport;
    out[o++] = 0u;
    wr64b(out + o, sample_us); o = (uint16_t)(o + 8u);
    wr64b(out + o, dev->status_window_start_us); o = (uint16_t)(o + 8u);
    wr64b(out + o, dev->tx_refused_count); o = (uint16_t)(o + 8u);
    wr64b(out + o, dev->tx_refused_window_count); o = (uint16_t)(o + 8u);
    wr64b(out + o, dev->tx_refused_last_us); o = (uint16_t)(o + 8u);
    (void)wr32b(out + o, pending32); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, dev->adc_stage_high_water); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, dev->adc_stage_window_high_water); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, capacity); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, free_bytes); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, tx_run_high_water); o = (uint16_t)(o + 4u);
    (void)wr32b(out + o, tx_window_high_water); o = (uint16_t)(o + 4u);

    if (reset_window != 0u) {
        dev->tx_refused_window_count = 0u;
        dev->status_window_start_us = sample_us;
        dev->adc_stage_window_high_water =
            (flags & ENF_STATUS_DIAG_ADC_STAGE_VALID) != 0u ? pending32 : 0u;
    }
}

static uint16_t stats_body(ENF_Device *dev, uint8_t *out)
{
    uint16_t o = 0;
    o = (uint16_t)(o + wr32b(out + o, (uint32_t)dev->produced));
    o = (uint16_t)(o + wr32b(out + o, (uint32_t)dev->sent));
    o = (uint16_t)(o + wr32b(out + o, (uint32_t)dev->dropped));
    return o;
}

/* ---- execution (mirrors the twin's _execute) ---------------------------- */

static uint8_t enf_execute(ENF_Device *dev, uint8_t cmd, uint8_t seq,
                           const uint8_t *payload, uint16_t len)
{
    uint8_t *b = dev->resp_body;
    uint16_t o = 0;
    uint8_t st = ENF_ST_OK;

    /* R171.2: a refusal must never inherit the PREVIOUS command's body — the
     * ARM refusal carries its own two bytes and nothing else. */
    dev->resp_body_len = 0;
    (void)seq;
    dev->exec_count[cmd]++;

    switch (cmd) {
    case ENF_CMD_PING: {
        uint16_t i;
        if (len != 0) {
            return ENF_ST_BAD_LEN;
        }
        o = (uint16_t)(o + wr32b(b + o,
                (uint32_t)(dev->port->now_us(dev->port->ctx) / 1000ull)));
        for (i = 0; dev->fw_version[i] && i < ENF_FW_LEN && o < ENF_RESP_BUF;
             i++) {
            b[o++] = (uint8_t)dev->fw_version[i];
        }
        break;
    }

    case ENF_CMD_GET_INFO: {
        /* R282a (the external audit's F-01, ASan-proven): v was [16] while
         * the loop ran to ENF_FW_LEN (24) — a 17+-char version string (the
         * repo's own "-p1f-parity" tag is 23) wrote 8 bytes past the array
         * on EVERY connect (GET_INFO is the mandatory open sequence's 4th
         * command). The buffer now sizes to the law it serves and the guard
         * names BOTH bounds. */
        uint8_t v[ENF_FW_LEN];
        const char *board = "STM32H743IIT6";
        uint16_t i;
        if (len != 0) {
            return ENF_ST_BAD_LEN;
        }
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_BOARD_ID,
                                   (const uint8_t *)board, 13));
        for (i = 0; i < ENF_FW_LEN && i < (uint16_t)sizeof(v)
                && dev->fw_version[i]; i++) {
            v[i] = (uint8_t)dev->fw_version[i];
        }
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_FW_VERSION,
                                   v, (uint8_t)i));
        v[0] = ENF_ADC_COUNT;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_ADC_COUNT, v, 1));
        wr32b(v, ENF_HW_CAPS);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_HW_CAPS, v, 4));
        wr32b(v, ENF_SDRAM_BYTES);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_SDRAM_BYTES, v, 4));
        v[0] = (uint8_t)(dev->dest_ip & 0xFFu);
        v[1] = (uint8_t)((dev->dest_ip >> 8) & 0xFFu);
        v[2] = (uint8_t)((dev->dest_ip >> 16) & 0xFFu);
        v[3] = (uint8_t)((dev->dest_ip >> 24) & 0xFFu);
        wr16b(v + 4, dev->dest_port);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_NET_DEST, v, 6));
        /* R148: descriptor v2 («هر برد خودش رو معرفی کنه» — §4 of
         * PWM_DIO_ANALYSIS). Additive: an old host skips these tags and
         * loses nothing; a new host builds its channel/output racks
         * from them and hardcodes NOTHING. The output bytes are cast
         * from ENF_PWM_BOARD itself (the port's table = the same truth
         * SET_PWM validates against — one table, two readers). */
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_MODEL_NAME,
                                   (const uint8_t *)"EWB-NANO-FULL V6", 16));
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_ADC_PIN_NAMES,
                                   (const uint8_t *)"PF7\0PA6\0PA3", 11));
        {
            uint8_t outs[ENF_PWM_OUTPUT_COUNT * 4u];
            uint16_t k;
            for (k = 0; k < ENF_PWM_OUTPUT_COUNT; k++) {
                outs[4u * k + 0u] = ENF_PWM_BOARD[k].timer;
                outs[4u * k + 1u] = ENF_PWM_BOARD[k].channel;
                outs[4u * k + 2u] = ENF_PWM_BOARD[k].pin_code;
                outs[4u * k + 3u] = ENF_PWM_BOARD[k].flags;
            }
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                       ENF_TAG_PWM_OUTPUTS, outs,
                                       (uint8_t)sizeof(outs)));
        }
        v[0] = (uint8_t)ENF_DAC_CHANNELS;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_DAC_COUNT, v, 1));
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_DAC_PIN_NAMES,
                                   (const uint8_t *)"PA4\0PA5", 7));
        /* R183: advertise this board's real digital Logic Analyzer topology
         * (7 single-port Port H pins PH8,PH9,PH11..PH15, group mask 0x01) so
         * the host auto-detects 7 active lanes on STM32H743 and scales
         * seamlessly to 16+ lanes when connected to a future FPGA board. */
        v[0] = (uint8_t)ENF_BOARD_LA_LANES;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_LA_COUNT, v, 1));
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_LA_PIN_NAMES,
                                   (const uint8_t *)"PH8\0PH9\0PH11\0PH12\0PH13\0PH14\0PH15",
                                   33));
        v[0] = (uint8_t)ENF_BOARD_LA_GROUPS;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_LA_GROUPS, v, 1));
        /* R184: when the silicon port provides a factory-trimmed VREFINT
         * measurement (0x1FF1E860 / ADC3_INP19), advertise exact VDDA in
         * microvolts (tag 0x48) and seed the default config rail before any
         * explicit host override so on-board FFTA shares the true Vref. */
        if (dev->port != NULL && dev->port->vref_measure_uv != NULL) {
            uint32_t mv_uv = dev->port->vref_measure_uv(dev->port->ctx);
            if (mv_uv >= 1600000u && mv_uv <= 3800000u) {
                wr32b(v, mv_uv);
                o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                           ENF_TAG_VREF_MEAS_UV, v, 4));
                if (!dev->has_config) {
                    dev->cfg.vref_uv = mv_uv;
                }
            }
        }
        wr32b(v, (uint32_t)ENF_LINK_BUDGET_BPS);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_LINK_BUDGET_BPS, v, 4));
        /* R282-round2 (bottleneck #1): publish the two lwIP knobs that set
         * the TCP ceiling, so a TCP bench can SHOW its own headroom instead
         * of inferring it from a stall. Omitted entirely when the port
         * has no TCP send buffer (UDP-only builds) -- absent is honest,
         * and 0 would be a lie about a real number. */
        if (dev->port != NULL && dev->port->tcp_window_bytes != NULL) {
            uint32_t snd_buf = 0u, wnd = 0u;
            dev->port->tcp_window_bytes(dev->port->ctx, &snd_buf, &wnd);
            if (snd_buf != 0u) {
                wr32b(v, snd_buf);
                wr32b(v + 4, wnd);
                o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                           ENF_TAG_TCP_WINDOW, v, 8));
            }
        }
        if (packed_raw_available(dev)) {
            v[0] = ENF_PACKED_RAW_VERSION;
            v[1] = ENF_PACKED_RAW_WIDTHS;
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                       ENF_TAG_PACKED_RAW_CAPS, v, 2));
        }
        /* A real revision is available before the first START; older
         * firmware/other ports omit it and the host remains at safe 18 MHz. */
        if (dev->port != NULL && dev->port->adc_revision != NULL) {
            uint32_t rev = dev->port->adc_revision(dev->port->ctx);
            if (rev != 0u) {
                wr32b(v, rev);
                o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                           ENF_TAG_ADC_REVISION, v, 4));
            }
        }
        /* Additive boot diagnostic TLV; old hosts skip unknown tags. */
        if (dev->port != NULL && dev->port->engine_stage_diagnostics != NULL) {
            uint8_t diag[10], flags = 0u;
            uint32_t address = 0u, capacity = 0u;
            dev->port->engine_stage_diagnostics(dev->port->ctx, &flags,
                                                 &address, &capacity);
            diag[0] = 1u; diag[1] = flags;
            wr32b(diag + 2, address);
            wr32b(diag + 6, capacity);
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                       ENF_TAG_ADC_STAGE_DIAG, diag, 10));
        }
        /* Additive hardware LA GPIO PUPDR capability TLV (omitted when NULL). */
        if (dev->port != NULL && dev->port->logic_set_pull != NULL) {
            uint8_t pull_caps = 1u;
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                       ENF_TAG_LA_PULL_CAPS, &pull_caps, 1));
        }
        break;
    }

    case ENF_CMD_GET_STATUS: {
        uint8_t v[4], diagnostics[ENF_STATUS_DIAG_BYTES];
        uint8_t reset_window = 0u;
        uint64_t sample_us = 0u;
        uint32_t mbps_x10 = dev->gp_bytes / 12500u;   /* window bytes ×10/125000 */
        if (len > 1u) return ENF_ST_BAD_LEN;
        if (len == 1u) {
            if (payload[0] != 1u) return ENF_ST_PARAM;
            reset_window = 1u;       /* snapshot the old interval, then rebase */
        }
        if (dev->port != NULL && dev->port->now_us != NULL)
            sample_us = dev->port->now_us(dev->port->ctx);
        if (mbps_x10 > 255u) {
            mbps_x10 = 255u;
        }
        wr32b(v, (uint32_t)dev->produced);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_STAT_PRODUCED, v, 4));
        wr32b(v, (uint32_t)dev->sent);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_STAT_SENT, v, 4));
        wr32b(v, (uint32_t)dev->dropped);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_STAT_DROPPED, v, 4));
        v[0] = (uint8_t)mbps_x10;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_STAT_MBPS, v, 1));
        status_diagnostics_body(dev, diagnostics, sample_us, reset_window);
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                   ENF_TAG_STAT_DIAGNOSTICS,
                                   diagnostics, (uint8_t)sizeof(diagnostics)));
        break;
    }

    case ENF_CMD_GET_CONFIG: {
        uint16_t ck;
        if (len != 0) {
            return ENF_ST_BAD_LEN;
        }
        ck = ENF_ConfigChecksum(&dev->cfg);
        dev->echo_len = ENF_ConfigEcho(&dev->cfg, dev->echo, ENF_ECHO_BUF);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_ACQ_CONFIG: {
        uint8_t apply_st;
        uint16_t ck;
        /* A STOP-fault retry must flush the OLD session using its original
         * transfer mode/K. Do not allow a new configuration to overwrite it
         * until a successful explicit STOP confirms the frozen cursor. */
        if (dev->engine_freeze_fault) return ENF_ST_BUSY;
        if (dev->streaming) {
            return ENF_ST_ORDER;
        }
        apply_st = ENF_ConfigApply(&dev->cfg, payload, len);
        if (apply_st != ENF_ST_OK) {
            return apply_st;
        }
        dev->has_config = 1;
        dev->replay_enabled = 0u; /* every Run must opt in explicitly */
        ck = ENF_ConfigChecksum(&dev->cfg);
        dev->echo_len = ENF_ConfigEcho(&dev->cfg, dev->echo, ENF_ECHO_BUF);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_REPLAY_SETUP: {
        if (len != 1u || payload == NULL || payload[0] != ENF_REPLAY_VERSION)
            return ENF_ST_BAD_LEN;
        if (!dev->has_config || dev->streaming || dev->eos_pending)
            return ENF_ST_ORDER;
        if (dev->cfg.transfer != ENF_TM_RAW || dev->port == NULL
            || dev->port->engine_status64 == NULL
            || dev->port->engine_freeze64 == NULL
            || dev->port->engine_retention_samples == NULL
            || dev->port->engine_retention_samples(dev->port->ctx) < 4096u)
            return ENF_ST_UNSUPPORTED;
        dev->replay_enabled = 1u;
        b[o++] = ENF_REPLAY_VERSION;
        break;
    }

    case ENF_CMD_REPLAY_GET: {
        uint32_t dseq;
        int rc;
        if (len != 5u || payload == NULL) return ENF_ST_BAD_LEN;
        dseq = (uint32_t)payload[1] | ((uint32_t)payload[2] << 8)
             | ((uint32_t)payload[3] << 16) | ((uint32_t)payload[4] << 24);
        rc = ENF_ReplayFetch(dev, payload[0], dseq);
        if (rc != 0) return rc < 0 ? ENF_ST_BUSY : ENF_ST_ORDER;
        b[o++] = payload[0];
        o = (uint16_t)(o + wr32b(b + o, dseq));
        break;
    }

    case ENF_CMD_START: {
        uint8_t wants_packed = 0u;
        if (len != 0u && len != 4u) {
            return start_refuse(dev, b, ENF_START_SUB_BAD_LEN, ENF_ST_BAD_LEN);
        }
        if (len == 4u) {
            if (payload == NULL || payload[0] != 'P' || payload[1] != 'K'
                || payload[2] != ENF_PACKED_RAW_VERSION) {
                return start_refuse(dev, b, ENF_START_SUB_PACKED_MAGIC,
                                    ENF_ST_PARAM);
            }
            wants_packed = 1u;
        }
        if (!dev->has_config) {
            /* the config-first law */
            return start_refuse(dev, b, ENF_START_SUB_NO_CONFIG, ENF_ST_ORDER);
        }
        if (dev->engine_freeze_fault) {
            return start_refuse(dev, b, ENF_START_SUB_BUSY_FREEZE, ENF_ST_BUSY);
        }
        if (dev->output_quiesce_fault) {
            return start_refuse(dev, b, ENF_START_SUB_BUSY_QUIESCE, ENF_ST_BUSY);
        }
        if (dev->logic.maxperf != 0u) {
            return start_refuse(dev, b, ENF_START_SUB_BUSY_MAXPERF, ENF_ST_BUSY);
        }
        if (dev->streaming) {
            return start_refuse(dev, b, ENF_START_SUB_ALREADY, ENF_ST_ORDER);
        }
        /* Do not let the next Run reuse a SID/counter epoch while the old
         * terminal marker is still retrying after LwIP TX backpressure. */
        if (dev->eos_pending)
            return start_refuse(dev, b, ENF_START_SUB_ALREADY, ENF_ST_BUSY);
        /* A newly supplied but unpaired wide callback must not silently
         * fall back to the synthetic P0 source, including on legacy START.
         * Old ports with no wide callbacks retain their existing behavior. */
        if ((dev->port->engine_status64 != NULL || dev->port->engine_sample64 != NULL)
            && dev->port->engine_sample == NULL
            && (dev->port->engine_status64 == NULL || dev->port->engine_sample64 == NULL)) {
            return start_refuse(dev, b, ENF_START_SUB_PORT_PAIRING,
                                ENF_ST_UNSUPPORTED);
        }
        if (wants_packed) {
            if (dev->cfg.transfer != ENF_TM_RAW || payload[3] != dev->cfg.resolution
                || (payload[3] != 10u && payload[3] != 12u && payload[3] != 14u)) {
                return start_refuse(dev, b, ENF_START_SUB_PACKED_FORMAT,
                                    ENF_ST_PARAM);
            }
            if (!packed_raw_available(dev)) {
                return start_refuse(dev, b, ENF_START_SUB_PACKED_UNAVAIL,
                                    ENF_ST_UNSUPPORTED);
            }
        }
        /* One aggregate window must fit the bounded per-poll work budget.
         * Previously larger K values were accepted but the integer-aligned
         * batch was always zero. CONFIG remains forward-compatible; START
         * now refuses before any physical engine is armed. */
        if (dev->cfg.transfer != ENF_TM_RAW && dev->cfg.k > ENF_POLL_BATCH_MAX) {
            return start_refuse(dev, b, ENF_START_SUB_K_TOO_BIG, ENF_ST_PARAM);
        }
        /* B3 (R661): THE AGGREGATE GUARD. The link budget is a measured
         * number now (see ENF_StreamWireBytes), so a configuration that
         * cannot physically fit down the wire is refused here, before
         * any engine is armed - rather than armed happily and then
         * discovered as a third of the samples quietly going missing.
         * The per-channel chunk overhead is included, which is the part
         * the original estimate left out. */
        {
            uint8_t nch = (uint8_t)(((dev->cfg.channels >> 0) & 1u)
                                    + ((dev->cfg.channels >> 1) & 1u)
                                    + ((dev->cfg.channels >> 2) & 1u));
            uint64_t bps = 0u;
            if (nch != 0u) {
                bps = wants_packed
                    ? ENF_StreamPackedAggregateBps(nch, dev->cfg.resolution, dev->cfg.rate)
                    : ENF_StreamAggregateBpsEx(nch, dev->cfg.transfer,
                                               (uint16_t)(dev->cfg.transfer == ENF_TM_RAW
                                                          ? 1u : dev->cfg.k),
                                               dev->cfg.resolution,
                                               dev->cfg.rate);
            }
            if (nch != 0u && bps > (uint64_t)ENF_LINK_BUDGET_BPS) {
                return start_refuse(dev, b, ENF_START_SUB_LINK_BUDGET,
                                    ENF_ST_PARAM);
            }
        }
        /* R682: profile exactly this acquisition, not idle time since
         * the last STOP. Reset before arming physical hardware, then reseed
         * the DWT divisor and empty-bracket calibration that RESET cleared. */
        ENF_ProfReset(&dev->prof);
        if (dev->port->profiler_init != NULL) {
            dev->port->profiler_init(dev->port->ctx, dev);
        }
#if !defined(ENF_PROF_DISABLE)
        /* Schema marker, not proof that a custom port implements cursor
         * observations. START seeds it; GET_PROFILE reset clears it. Its
         * absence is inconclusive (old build, reset, disabled or truncated). */
        ENF_ProfAdd(&dev->prof, ENF_PROF_DIAGNOSTIC_CAPS,
                    ENF_PROF_CAP_LOSS_CURSOR_SCHEMA | ENF_PROF_CAP_DATA_TX_REFUSED_SITE
                    | ENF_PROF_CAP_ADC_OVR_TIME);
        if (dev->replay_enabled != 0u)
            ENF_ProfAdd(&dev->prof, ENF_PROF_REPLAY_CAPACITY, ENF_REPLAY_SLOTS);
#endif

        /* Initialize NOLOAD replay metadata before any ADC timer starts.
         * This does not invalidate an existing session if engine_start fails;
         * the successful-start epoch change below is constant-time. */
        if (dev->replay_enabled) ENF_ReplayPrepare();
        if (dev->port->engine_start != NULL) {
            /* P1f (R250): THREE engines, one per channel — the mask may
             * be any subset of 0x07 (bits 0/1/2 = CH1/CH2/CH3; CONFIG
             * already refuses any other bit). The P1 single-channel law
             * (mask == 0x01) is retired. The engine may still reject the
             * rate (its window is real silicon, not a wish). */
            if ((dev->cfg.channels & 0x07u) == 0u) {
                return start_refuse(dev, b, ENF_START_SUB_EMPTY_MASK,
                                    ENF_ST_PARAM);
            }
            if (dev->port->engine_set_pacing != NULL) {
                dev->port->engine_set_pacing(
                    dev->port->ctx,
                    (uint8_t)(dev->cfg.adc_pacing == ENF_ADC_PACING_SHARED_TIM6 ? 1u : 0u));
            }
            if (dev->port->engine_set_channels != NULL) {
                dev->port->engine_set_channels(
                    dev->port->ctx,
                    (uint8_t)(dev->cfg.channels & 0x07u));
            }
            if (dev->port->engine_start(dev->port->ctx,
                                        dev->cfg.rate,
                                        dev->cfg.resolution,
                                        dev->cfg.sample_time_x10) != 0) {
                ENF_AdcStartFault fault;
                /* Additive optional v1 error body: 'A','S',version,stage,
                 * engine,resolution,HAL status,reserved, then three LE u32s
                 * (revision, actual RES, expected RES). Old hosts ignore the
                 * body; old ports keep the original empty response. */
                if (dev->port->engine_start_fault != NULL &&
                    dev->port->engine_start_fault(dev->port->ctx, &fault) == 1) {
                    b[0] = 'A'; b[1] = 'S'; b[2] = 1u;
                    b[3] = fault.stage; b[4] = fault.engine;
                    b[5] = fault.resolution; b[6] = fault.hal_status; b[7] = 0u;
                    (void)wr32b(b + 8, fault.revision);
                    (void)wr32b(b + 12, fault.actual_res);
                    (void)wr32b(b + 16, fault.expected_res);
                    dev->resp_body_len = 20u;
                }
                return ENF_ST_PARAM;   /* R264: the resolution is real silicon
                                        * too — a non-native ask arms nothing.
                                        * R278: so is the (rate, sampling,
                                        * resolution) combination — a pace the
                                        * chosen sampling window cannot keep
                                        * arms nothing either. */
            }
        }
        dev->packed_raw = wants_packed;  /* never sticky across STARTs */
        dev->adc_capacity_stopped = 0u;
        /* R284: the continuity-gap accounting is SESSION-scoped, exactly like
         * every other counter below. A skip from the previous Run must never
         * be charged to this one's finals — that would be a fabricated gap,
         * which is the same class of lie as a hidden one. */
        dev->grid_skipped = 0u;
        dev->grid_skip_events = 0u;
        dev->grid_skip_high_water = 0u;
        dev->grid_skip_last = 0u;
        dev->grid_skip_last_us = 0u;
        /* Task 4: a fresh run's diagnostics must not inherit the previous
         * run's reason. The counters stay cumulative per boot. */
        g_enf_last_stop_reason = ENF_STOP_REASON_NONE;
        if (dev->replay_enabled) ENF_ReplayReset();
        dev->streaming = 1;
        dev->sid = (dev->sid < 255) ? (uint8_t)(dev->sid + 1) : 1;
        dev->ses_dseq = 0;
        ENF_StreamHoldReset();   /* R282-round2: no held datagram crosses
                                  * a session boundary */
        dev->produced = dev->sent = dev->dropped = 0;
        dev->fft_last_cursor = 0;          /* START epoch, even when SID repeats */
        dev->pack_pos = 0;                 /* R245a: the cursor is
                                             * SESSION-SCOPED. The twin
                                             * always reset it; the C
                                             * forgot — and on the
                                             * 2026-09-30 board the second
                                             * session of a boot inherited
                                             * the first's cursor, the u32
                                             * backlog arithmetic wrapped
                                             * (dropped = 4,294,544,715)
                                             * and produced froze at
                                             * 2^32 - 2046 with sent = 0. */
        dev->dma_overruns = 0;
        dev->overflow_evented = 0;
        dev->tx_refused_count = 0u;
        dev->tx_refused_window_count = 0u;
        dev->tx_refused_last_us = 0u;
        dev->t0_us = dev->port->now_us(dev->port->ctx);
        dev->status_window_start_us = dev->t0_us;
        dev->last_stats_us = dev->t0_us;
        dev->adc_poll_last_us = dev->t0_us;
        dev->adc_poll_gap_max_us = 0u;
        dev->adc_stage_high_water = 0u;
        dev->adc_stage_window_high_water = 0u;
        if (dev->port->stream_tx_session_start != NULL)
            dev->port->stream_tx_session_start(dev->port->ctx);
        /* A-FW-04 (R661): the paced cursor is SESSION-SCOPED, like every
         * other counter above. STOP freezes it where it stood (nothing
         * here runs while streaming is 0); START re-bases it on this
         * epoch's t0 and clears the carry, so the first poll of a
         * session can never be charged for the time the board spent
         * stopped. The clock-fault tallies are session-scoped too - they
         * describe THIS run, not the board's history. */
        dev->p0_last_us = dev->t0_us;
        dev->p0_carry_us = 0;
        dev->p0_clock_jumps = 0;
        dev->p0_clock_backsteps = 0;
        /* R244a: a session START clears the response cache — a new epoch.
         * (The dispatcher caches THIS response afterwards, so START retries
         * stay idempotent; everything older is gone.) */
        dev->cache_valid = 0;
        b[o++] = dev->sid;
        if (wants_packed) {             /* bind ACK to this START and width */
            b[o++] = 'P'; b[o++] = 'K';
            b[o++] = ENF_PACKED_RAW_VERSION; b[o++] = dev->cfg.resolution;
        }
        break;
    }

    case ENF_CMD_STOP: {
        if (len != 0) {
            return ENF_ST_BAD_LEN;
        }
        if (dev->engine_freeze_fault) {
            uint8_t stop_st;
            /* A failed freeze left physical ownership UNKNOWN. Only an
             * explicit STOP may retry it; never clear the latch on START
             * or just because the software streaming flag is zero. The
             * port retains failed HAL stop ownership for this retry.
             * stop_session proves both a successful freeze and a monotone
             * observed cursor before it may publish finals. */
            if (dev->port == NULL || dev->port->engine_freeze64 == NULL ||
                dev->port->engine_status64 == NULL) return ENF_ST_BUSY;
            /* stop_session does not require streaming=1. Leave it zero:
             * polling a half-frozen DMA between retries is unsafe. */
            stop_st = stop_session(dev);
            if (stop_st != ENF_ST_OK) return stop_st;
            dev->engine_freeze_fault = 0u;
        } else if (dev->streaming) {
            uint8_t stop_st = stop_session(dev);
            if (stop_st != ENF_ST_OK) return stop_st;
        }
        dev->packed_raw = 0u;          /* only after the packed tail flush */
        /* idempotent: already-stopped reports the last session's finals */
        o = stats_body(dev, b);
        /* Optional wide suffix, with the legacy u32 prefix unchanged.
         * The board's grid counters are u64 internally: silently reducing
         * them to their low words at STOP makes a 2^32 wrap look like a
         * complete file. Old hosts ignore the extra body bytes. */
        b[o++] = 'W'; b[o++] = '6'; b[o++] = '4';
        b[o++] = ENF_FINALS64_VERSION;
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)dev->produced));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)(dev->produced >> 32)));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)dev->sent));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)(dev->sent >> 32)));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)dev->dropped));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)(dev->dropped >> 32)));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)dev->dma_overruns));
        o = (uint16_t)(o + wr32b(b + o, (uint32_t)(dev->dma_overruns >> 32)));
        /* Extra v2 diagnostic suffix: maximum ENF_Poll interval in us. */
        o = (uint16_t)(o + wr32b(b + o, dev->adc_poll_gap_max_us));
        /* HWD1 is an additive, versioned snapshot returned on the reliable
         * STOP command plane. This is what makes diagnostics available to
         * ordinary Stop(), which deliberately does not wait for stream-plane EOS. */
        if (dev->port != NULL && dev->port->engine_hardware_diagnostics != NULL) {
            uint32_t adc_ovr[3] = { 0u, 0u, 0u };
            uint32_t adc_dma_error[3] = { 0u, 0u, 0u };
            uint32_t dac_underrun[2] = { 0u, 0u };
            uint32_t dac_rearm[2] = { 0u, 0u };
            int i;
            dev->port->engine_hardware_diagnostics(dev->port->ctx, adc_ovr,
                adc_dma_error, dac_underrun, dac_rearm);
            b[o++] = 'H'; b[o++] = 'W'; b[o++] = 'D'; b[o++] = 1u;
            for (i = 0; i < 3; i++) o = (uint16_t)(o + wr32b(b + o, adc_ovr[i]));
            for (i = 0; i < 3; i++) o = (uint16_t)(o + wr32b(b + o, adc_dma_error[i]));
            for (i = 0; i < 2; i++) o = (uint16_t)(o + wr32b(b + o, dac_underrun[i]));
            for (i = 0; i < 2; i++) o = (uint16_t)(o + wr32b(b + o, dac_rearm[i]));
            o = (uint16_t)(o + wr32b(b + o, dev->adc_stage_high_water));
        }
        break;
    }

    case ENF_CMD_SET_TRIGGER: {
        ENF_TlvEntry e[8];
        int n, i;
        if (dev->streaming) {
            return ENF_ST_ORDER;
        }
        n = len ? ENF_TlvParse(payload, len, e, 8) : 0;
        if (len && n == 0) {
            return ENF_ST_BAD_LEN;
        }
        for (i = 0; i < n; i++) {
            switch (e[i].tag) {
            case ENF_TAG_PRE_TRIG:
                if (e[i].len != 4) return ENF_ST_PARAM;
                dev->cfg.pre_trig = (uint32_t)e[i].val[0] |
                    ((uint32_t)e[i].val[1] << 8) | ((uint32_t)e[i].val[2] << 16) |
                    ((uint32_t)e[i].val[3] << 24);
                break;
            case ENF_TAG_POST_TRIG:
                if (e[i].len != 4) return ENF_ST_PARAM;
                dev->cfg.post_trig = (uint32_t)e[i].val[0] |
                    ((uint32_t)e[i].val[1] << 8) | ((uint32_t)e[i].val[2] << 16) |
                    ((uint32_t)e[i].val[3] << 24);
                break;
            case ENF_TAG_TRIG_LEVEL:
                if (e[i].len != 2) return ENF_ST_PARAM;
                dev->cfg.trig_level = (int16_t)((uint16_t)e[i].val[0] |
                                                ((uint16_t)e[i].val[1] << 8));
                break;
            case ENF_TAG_TRIG_SLOPE:
                if (e[i].len != 1) return ENF_ST_PARAM;
                dev->cfg.trig_slope = e[i].val[0];
                if (dev->cfg.trig_slope > 2) return ENF_ST_PARAM;
                break;
            default:
                break;                            /* unknown tags skipped */
            }
        }
        {
            uint8_t v[4];
            wr32b(v, dev->cfg.pre_trig);
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_PRE_TRIG, v, 4));
            wr32b(v, dev->cfg.post_trig);
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_POST_TRIG, v, 4));
            wr16b(v, (uint16_t)dev->cfg.trig_level);
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_TRIG_LEVEL, v, 2));
            v[0] = dev->cfg.trig_slope;
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_TRIG_SLOPE, v, 1));
        }
        break;
    }

    case ENF_CMD_SET_NET: {
        uint32_t ip;
        uint16_t port;
        if (dev->streaming) {
            return ENF_ST_ORDER;
        }
        if (len != 6) {
            return ENF_ST_BAD_LEN;
        }
        ip = (uint32_t)payload[0] | ((uint32_t)payload[1] << 8) |
             ((uint32_t)payload[2] << 16) | ((uint32_t)payload[3] << 24);
        port = (uint16_t)((uint16_t)payload[4] | ((uint16_t)payload[5] << 8));
        if (port == 0) {
            return ENF_ST_PARAM;
        }
        dev->dest_ip = ip;
        dev->dest_port = port;
        if (dev->port->set_dest) {
            dev->port->set_dest(dev->port->ctx, ip, port);
        }
        {
            uint8_t v[6];
            v[0] = payload[0]; v[1] = payload[1]; v[2] = payload[2];
            v[3] = payload[3];
            wr16b(v + 4, port);
            o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o, ENF_TAG_NET_DEST, v, 6));
        }
        break;
    }

    case ENF_CMD_SET_STREAM_TRANSPORT: {
        uint8_t mode;
        uint8_t value[1];
        if (dev->streaming || dev->logic_armed != 0u) {
            return ENF_ST_ORDER;
        }
        if (len != 1u) {
            return ENF_ST_BAD_LEN;
        }
        mode = payload[0];
        if (mode != ENF_STREAM_TRANSPORT_UDP
            && mode != ENF_STREAM_TRANSPORT_TCP) {
            return ENF_ST_PARAM;
        }
        if (mode == ENF_STREAM_TRANSPORT_TCP
            && (dev->port->stream_transport_supported == NULL
                || dev->port->set_stream_transport == NULL
                || dev->port->stream_transport_supported(dev->port->ctx, mode) == 0)) {
            return ENF_ST_PARAM;
        }
        value[0] = mode;
        o = (uint16_t)(o + ENF_Tlv(b + o, ENF_RESP_BUF - o,
                                  ENF_TAG_STREAM_TRANSPORT, value, 1u));
        dev->pending_stream_transport = mode;
        dev->stream_transport_pending = 1u;
        break;
    }

    case ENF_CMD_SET_FFT_CONFIG: {
        uint8_t apply_st;
        uint16_t ck;
        /* R280: NO streaming check — the whole point is the analyzer's
         * LIVE config changes (window/N/remove-DC/channel) reaching the
         * board without Stop/Run. The engine reads the config at its next
         * tick; a mid-session change simply re-shapes the next analysis. */
        apply_st = ENF_FftConfigApply(&dev->fft, payload, len);
        if (apply_st != ENF_ST_OK) {
            return apply_st;
        }
        ck = ENF_FftConfigChecksum(&dev->fft);
        dev->echo_len = ENF_FftConfigEcho(&dev->fft, dev->echo, ENF_ECHO_BUF);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_DAC: {
        uint8_t dac_st;
        uint16_t ck;
        /* R282m: the AWG (his «هر دو دک» order). No streaming conflict
         * check here — the port's dac_apply/dac_stop own the hardware
         * guards (the TIM7/DMA1/DAC1 ownership vs TestTones is decided
         * where the registers live). The echo carries the channel's OWN
         * state (N/PSC/ARR/received/running) — the host verifies it per
         * frame; the integers are the truth. */
        dac_st = ENF_DacCommand(dev, payload, len);
        if (dac_st != ENF_ST_OK) {
            return dac_st;
        }
        dev->echo_len = ENF_DacEcho(&dev->dac, dev->dac.last_channel,
                                    dev->echo, ENF_ECHO_BUF);
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_DAC_DATA: {
        uint8_t dac_st;
        uint16_t ck;
        /* the binary table plane (0x18): the same echo law, the same
         * completion apply — only the frame shape differs (the TLV
         * length byte cannot carry a chunk). */
        dac_st = ENF_DacDataCommand(dev, payload, len);
        if (dac_st != ENF_ST_OK) {
            return dac_st;
        }
        dev->echo_len = ENF_DacEcho(&dev->dac, dev->dac.last_channel,
                                    dev->echo, ENF_ECHO_BUF);
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_PWM_PATTERN: {
        uint8_t pat_st;
        uint16_t ck;
        /* R151: the pattern plan + (on the sibling command) its table.
         * The echo carries the output's own plan/progress/sum — the
         * host verifies CONTENT (FNV-1a), not just counts. */
        pat_st = ENF_PwmPatternCommand(dev, payload, len);
        if (pat_st != ENF_ST_OK) {
            return pat_st;
        }
        dev->echo_len = ENF_PwmPatternEcho(&dev->pwm, dev->pwm.last_pat_output,
                                    dev->echo, ENF_ECHO_BUF);
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_PWM_PATTERN_DATA: {
        uint8_t pat_st;
        uint16_t ck;
        /* the binary table plane (0x1B): same echo law, completion
         * applies — only the frame shape differs (the DAC_DATA law). */
        pat_st = ENF_PwmPatternDataCommand(dev, payload, len);
        if (pat_st != ENF_ST_OK) {
            return pat_st;
        }
        dev->echo_len = ENF_PwmPatternEcho(&dev->pwm, dev->pwm.last_pat_output,
                                    dev->echo, ENF_ECHO_BUF);
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_PWM: {
        uint8_t pwm_st;
        uint16_t ck;
        /* R148: the PWM outputs. No streaming conflict check here —
         * the port's pwm_apply/pwm_stop own the hardware guards (the
         * timers are the library's own; none of them paces the ADC
         * engines). The echo carries the output's OWN integers — the
         * host verifies them per frame; the integers are the truth. */
        pwm_st = ENF_PwmCommand(dev, payload, len);
        if (pwm_st != ENF_ST_OK) {
            return pwm_st;
        }
        dev->echo_len = ENF_PwmEcho(&dev->pwm, dev->pwm.last_output,
                                    dev->echo, ENF_ECHO_BUF);
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_SET_LOGIC: {
        uint8_t lg_st;
        uint16_t ck;
        /* R160: the logic capture's config. The refusals are the laws in
         * enf_logic.c (rate window, depth ceiling, pre < depth, a trigger
         * value outside its mask) — each one named by the status byte. */
        {
            ENF_LogicConfig next;
            lg_st = ENF_LogicPrepare(dev, payload, len, &next);
            if (lg_st != ENF_ST_OK) return lg_st;
            if (next.maxperf != dev->logic.maxperf) {
                lg_st = logic_maxperf_transition(dev, next.maxperf);
                if (lg_st != ENF_ST_OK) return lg_st;
            }
            ENF_LogicCommit(dev, &next);
        }
        dev->echo_len = ENF_LogicEcho(&dev->logic, dev->echo, ENF_ECHO_BUF);
        /* R163: the PORT's own record ceiling rides the echo (tag 0x57) —
         * the host clamps to this number instead of guessing one, and a
         * depth the board cannot hold was already refused above */
        {
            uint32_t dmax = ENF_LogicDepthMax(dev, dev->logic.groups);
            uint8_t dv[4];
            dv[0] = (uint8_t)(dmax & 0xFFu);
            dv[1] = (uint8_t)((dmax >> 8) & 0xFFu);
            dv[2] = (uint8_t)((dmax >> 16) & 0xFFu);
            dv[3] = (uint8_t)((dmax >> 24) & 0xFFu);
            dev->echo_len = (uint16_t)(dev->echo_len
                + ENF_Tlv(dev->echo + dev->echo_len,
                          (uint16_t)(ENF_ECHO_BUF - dev->echo_len),
                          ENF_TAG_LOGIC_DEPTH_MAX, dv, 4u));
        }
        if (dev->logic.maxperf != 0u) {
            uint8_t mp = dev->logic.maxperf;
            dev->echo_len = (uint16_t)(dev->echo_len
                + ENF_Tlv(dev->echo + dev->echo_len,
                          (uint16_t)(ENF_ECHO_BUF - dev->echo_len),
                          ENF_TAG_LOGIC_MAXPERF, &mp, 1u));
        }
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_LOGIC_MAXPERF: {
        /* R174.12: hardware Max-Performance quiesce ([enable u8]).
         * When enabled, halts every real bus/DMA/SDRAM competitor on the board:
         *   1) ADC acquisition stream (DMA1 + D2 AHB1 + ENFS framing),
         *   2) DAC / AWG channels + boot 20 kHz TestTones (DMA1_Stream2..3),
         *   3) PWM Pattern DMA2 transfers (DMA2_Stream0..3 + FMC SDRAM).
         * Pure static hardware PWM timers (0 DMA, 0 SDRAM, 0 CPU) are left
         * intact so PH10/PA8 loopback test signals can still be measured at
         * 20 MS/s! */
        uint8_t en;
        uint16_t ck;
        if (payload == NULL || len < 1u) {
            return ENF_ST_BAD_LEN;
        }
        en = payload[0];
        if (en > 1u) {
            return ENF_ST_PARAM;
        }
        {
            uint8_t mode_st = logic_maxperf_transition(dev, en);
            if (mode_st != ENF_ST_OK) return mode_st;
        }
        dev->echo_len = ENF_LogicEcho(&dev->logic, dev->echo, ENF_ECHO_BUF);
        {
            uint32_t dmax = ENF_LogicDepthMax(dev, dev->logic.groups);
            uint8_t dv[4];
            dv[0] = (uint8_t)(dmax & 0xFFu);
            dv[1] = (uint8_t)((dmax >> 8) & 0xFFu);
            dv[2] = (uint8_t)((dmax >> 16) & 0xFFu);
            dv[3] = (uint8_t)((dmax >> 24) & 0xFFu);
            dev->echo_len = (uint16_t)(dev->echo_len
                + ENF_Tlv(dev->echo + dev->echo_len,
                          (uint16_t)(ENF_ECHO_BUF - dev->echo_len),
                          ENF_TAG_LOGIC_DEPTH_MAX, dv, 4u));
            dev->echo_len = (uint16_t)(dev->echo_len
                + ENF_Tlv(dev->echo + dev->echo_len,
                          (uint16_t)(ENF_ECHO_BUF - dev->echo_len),
                          ENF_TAG_LOGIC_MAXPERF, &en, 1u));
        }
        ck = ENF_Crc16(dev->echo, dev->echo_len);
        if ((uint32_t)2 + dev->echo_len > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + wr16b(b + o, ck));
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_LOGIC_ARM: {
        uint8_t arm_st = ENF_LogicArm(dev);
        if (arm_st != ENF_ST_OK) {
            /* R171.2 (his bench: "0x06 overrun" and nothing to act on): the
             * refusal carries the PORT's own code as a 2-byte body —
             * [0x01 version][int8 code] — so the host prints the exact call
             * (rate/depth, H-stream init, D-stream start, timer...). A host
             * that does not know the body simply ignores it. */
            b[0] = 0x01u;
            b[1] = (uint8_t)((int8_t)dev->logic_refusal);
            dev->resp_body_len = 2u;
            return arm_st;
        }
        dev->echo_len = ENF_LogicEcho(&dev->logic, dev->echo, ENF_ECHO_BUF);
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_LOGIC_STOP: {
        uint8_t stop_st = ENF_LogicStop(dev);
        if (stop_st != ENF_ST_OK) {
            return stop_st;
        }
        dev->echo_len = ENF_LogicEcho(&dev->logic, dev->echo, ENF_ECHO_BUF);
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        break;
    }

    case ENF_CMD_LOGIC_BLOCK: {
        /* the read door: [from u32][pairs u16] -> one run-length block.
         * The PORT owns the words (its timer+DMA buffer); the compaction and
         * the framing are the portable laws in enf_logic.c. A build without
         * a logic engine answers ST_UNSUPPORTED by name — never a fake
         * block, and never a silent empty one. */
        uint32_t from;
        uint16_t pairs_wanted;
        uint16_t words_read;
        uint16_t idx[ENF_LOGIC_BLOCK_MAX_PAIRS];
        uint16_t wrd[ENF_LOGIC_BLOCK_MAX_PAIRS];
        static uint16_t words_scan[ENF_LOGIC_BLOCK_SCAN_MAX] ENF_SECTION_RAM_D3;
        uint16_t pairs;
        uint32_t samples = 0u;
        uint32_t compacted = 1u;
        uint16_t blk;
        if (payload == NULL || len < 6u) {
            return ENF_ST_BAD_LEN;
        }
        from = (uint32_t)payload[0] | ((uint32_t)payload[1] << 8)
            | ((uint32_t)payload[2] << 16) | ((uint32_t)payload[3] << 24);
        pairs_wanted = (uint16_t)((uint16_t)payload[4] | ((uint16_t)payload[5] << 8));
        if (pairs_wanted == 0u || pairs_wanted > ENF_LOGIC_BLOCK_MAX_PAIRS) {
            pairs_wanted = ENF_LOGIC_BLOCK_MAX_PAIRS;
        }
        if (dev->port == NULL || dev->port->logic_read == NULL) {
            return ENF_ST_UNSUPPORTED;
        }
        words_read = dev->port->logic_read(dev->port->ctx, from, words_scan,
                                           (uint16_t)ENF_LOGIC_BLOCK_SCAN_MAX);
        if (words_read == 0u) {
            return ENF_ST_PARAM;
        }
        pairs = (uint16_t)(dev->logic.lane_mask == 0xFFFFu
            ? ENF_LogicCompact(words_scan, words_read,
                               idx, wrd, pairs_wanted, &samples, &compacted)
            : ENF_LogicCompactMasked(words_scan, words_read, dev->logic.lane_mask,
                                     idx, wrd, pairs_wanted, &samples, &compacted));
        blk = ENF_LogicBlock(dev->logic_block_seq++,
                             (uint8_t)(compacted ? ENF_LOGIC_FLAG_RLE : 0u),
                             from, samples, dev->logic.rate_hz,
                             idx, wrd, (uint16_t)pairs,
                             b + o, (uint16_t)(ENF_RESP_BUF - o));
        if (blk == 0u) {
            return ENF_ST_OVERRUN;
        }
        o = (uint16_t)(o + blk);
        break;
    }

    case ENF_CMD_LOGIC_STREAM_ARM: {
        uint8_t push_want = 0u;
        uint8_t arm_st;
        if (len > 1u) {
            return ENF_ST_BAD_LEN;
        }
        if (payload != NULL && len == 1u && payload[0] != 0u) {
            push_want = 1u;
        }
        arm_st = ENF_LogicStreamArm(dev);
        if (arm_st != ENF_ST_OK) {
            b[0] = 0x01u;
            b[1] = (uint8_t)((int8_t)dev->logic_refusal);
            dev->resp_body_len = 2u;
            return arm_st;
        }
        if (push_want != 0u && dev->port != NULL
            && dev->port->logic_stream_peek_rle != NULL
            && dev->port->logic_stream_commit_rle != NULL) {
            dev->logic_push_mode = 1u;
            ENF_LogicPollGapReset(dev);  /* R617: per-stream, not per-boot */
        }
        dev->cache_valid = 0;
        dev->echo_len = ENF_LogicEcho(&dev->logic, dev->echo, ENF_ECHO_BUF);
        memcpy(b + o, dev->echo, dev->echo_len);
        o = (uint16_t)(o + dev->echo_len);
        if (push_want != 0u) {
            o = (uint16_t)(o + ENF_Tlv(b + o, (uint16_t)(ENF_RESP_BUF - o),
                                       ENF_TAG_LOGIC_PUSH,
                                       &dev->logic_push_mode, 1u));
        }
        break;
    }

    case ENF_CMD_LOGIC_STREAM_READ: {
        uint16_t pairs_wanted = ENF_LOGIC_STREAM_READ_MAX_PAIRS;
        uint16_t words_read;
        uint32_t dropped_samples = 0u;
        uint16_t idx[ENF_LOGIC_BLOCK_MAX_PAIRS];
        uint16_t wrd[ENF_LOGIC_BLOCK_MAX_PAIRS];
        static uint16_t stream_scan[ENF_LOGIC_BLOCK_SCAN_MAX] ENF_SECTION_RAM_D3;
        uint16_t pairs;
        uint32_t samples = 0u;
        uint32_t compacted = 1u;
        uint32_t first_idx;
        uint16_t blk;
        /* Raw poll and DECODE_READ share a DMA cursor. The decoder owns
         * it while armed: refuse before the port read so raw poll cannot
         * create an unreported hole in the decoded frame stream. */
        if (dev->decode_armed != 0u) return ENF_ST_ORDER;
        if (len != 0u && len != 2u) {
            return ENF_ST_BAD_LEN;
        }
        if (payload != NULL && len == 2u) {
            pairs_wanted = (uint16_t)((uint16_t)payload[0] | ((uint16_t)payload[1] << 8));
        }
        /* R705b (m-6): one name, asserted against the reply budget in
         * enf.h -- not a bare number repeated at two sites. */
        if (pairs_wanted == 0u
            || pairs_wanted > ENF_LOGIC_STREAM_READ_MAX_PAIRS) {
            pairs_wanted = ENF_LOGIC_STREAM_READ_MAX_PAIRS;
        }
        if (dev->port == NULL || dev->port->logic_stream_read == NULL) {
            return ENF_ST_UNSUPPORTED;
        }
        if (!dev->logic_armed) {
            return ENF_ST_ORDER;
        }
        words_read = dev->port->logic_stream_read(dev->port->ctx, stream_scan,
                                                  (uint16_t)ENF_LOGIC_BLOCK_SCAN_MAX,
                                                  &dropped_samples);
        b[o + 0] = (uint8_t)(dropped_samples & 0xFFu);
        b[o + 1] = (uint8_t)((dropped_samples >> 8) & 0xFFu);
        b[o + 2] = (uint8_t)((dropped_samples >> 16) & 0xFFu);
        b[o + 3] = (uint8_t)((dropped_samples >> 24) & 0xFFu);
        o = (uint16_t)(o + 4u);
        if (dropped_samples != 0u) {
            dev->logic_written += dropped_samples;
        }
        if (words_read == 0u) {
            break;
        }
        pairs = (uint16_t)ENF_LogicCompactMasked(
            stream_scan, words_read, dev->logic.lane_mask,
            idx, wrd, pairs_wanted, &samples, &compacted);
        first_idx = dev->logic_written;
        /* The poll fallback has the same lossless RLE-to-packed encoder
         * as push. For a busy single lane, pairs eat the command reply
         * budget while one bit/sample is cheap. On quiet spans keep RLE.
         * The chosen block MUST fit the reply before advancing the DMA
         * reader; failure to pack falls back to the proven RLE form. */
        blk = 0u;
        if (ENF_LogicChooseEncoding(samples, pairs, dev->logic.lane_mask,
                                    NULL, NULL) == ENF_LOGIC_FLAG_PACKED) {
            blk = ENF_LogicPackedBlockFromRle(dev->logic_block_seq,
                                               first_idx, samples,
                                               dev->logic.rate_hz,
                                               dev->logic.lane_mask,
                                               idx, wrd, pairs,
                                               b + o, (uint16_t)(ENF_RESP_BUF - o));
        }
        if (blk == 0u) {
            blk = ENF_LogicBlock(dev->logic_block_seq,
                                 (uint8_t)(compacted ? ENF_LOGIC_FLAG_RLE : 0u),
                                 first_idx, samples, dev->logic.rate_hz,
                                 idx, wrd, pairs,
                                 b + o, (uint16_t)(ENF_RESP_BUF - o));
        }
        if (blk == 0u) {
            return ENF_ST_OVERRUN;
        }
        if (dev->port->logic_stream_consume != NULL && samples > 0u) {
            dev->port->logic_stream_consume(dev->port->ctx, (uint16_t)samples);
        }
        dev->logic_written += samples;
        dev->logic_block_seq++;
        o = (uint16_t)(o + blk);
        break;
    }

    /* R628 -----------------------------------------------------------
     * ON-BOARD DECODE, the three opcodes that were never wired.
     *
     * Everything underneath these has shipped and is covered: the ten
     * decode engines (R604), the 16.16 bit cell and the budget refusal
     * (R605), the frame codec and the reply envelope (R606). What was
     * missing was the wire. Until now the host asked 0x24, the board
     * answered ST_BAD_CMD, and EnfDevice.Decode.cs honestly fell back
     * to decoding on the PC -- which is why the offload stream showed
     * no progress however much engine was built.
     * ----------------------------------------------------------------*/
    case ENF_CMD_DECODE_CAPS: {
        uint16_t caps;
        if (len != 0u) {
            return ENF_ST_BAD_LEN;
        }
        caps = ENF_DecodeCaps();
        b[o + 0] = (uint8_t)(caps & 0xFFu);
        b[o + 1] = (uint8_t)((caps >> 8) & 0xFFu);
        b[o + 2] = (uint8_t)ENF_DEC_SLOTS;
        b[o + 3] = (uint8_t)ENF_DEC_WIRE_VERSION;
        o = (uint16_t)(o + 4u);
        break;
    }

    case ENF_CMD_ENCODER_CAPS: {
        /* R681. No body: a caps question with arguments is a host that
         * thinks it is configuring something. The numbers are READ from
         * the same constants the 0x1A/0x1B parsers enforce, never
         * restated here -- two copies of a limit is how a board starts
         * promising what its own parser will reject. */
        uint16_t feats;
        if (len != 0u) {
            return ENF_ST_BAD_LEN;
        }
        feats = (uint16_t)(ENF_ENC_FEAT_CONTINUATION
                         | ENF_ENC_FEAT_HELD_START
                         | ENF_ENC_FEAT_FINITE_REPEAT);
        if (dev->port != NULL && dev->port->pwm_pattern_shared_tim1)
            feats = (uint16_t)(feats | ENF_ENC_FEAT_SHARED_TIM1);
        b[o + 0] = (uint8_t)ENF_ENC_WIRE_VERSION;
        b[o + 1] = (uint8_t)(ENF_PAT_MAX_POINTS & 0xFFu);
        b[o + 2] = (uint8_t)((ENF_PAT_MAX_POINTS >> 8) & 0xFFu);
        b[o + 3] = (uint8_t)(ENF_ENC_MAX_CHUNK_WORDS & 0xFFu);
        b[o + 4] = (uint8_t)((ENF_ENC_MAX_CHUNK_WORDS >> 8) & 0xFFu);
        b[o + 5] = (uint8_t)(feats & 0xFFu);
        b[o + 6] = (uint8_t)((feats >> 8) & 0xFFu);
        o = (uint16_t)(o + ENF_ENC_CAPS_REPLY);
        break;
    }

    case ENF_CMD_GET_PROFILE: {
        /* R682 (B28/B30): hand back the board's own cycle table.
         *
         * The optional one-byte body is a RESET REQUEST, and the reset
         * happens AFTER the reply is built. That ordering is the whole
         * point: a soak that wants per-interval numbers must be able to
         * read a window and start the next one atomically. Clearing
         * first and replying second would hand back an empty table;
         * replying and making the host send a second command would lose
         * every sample that landed in between.
         *
         * An empty body reads without disturbing anything, so a casual
         * poll can never destroy a long accumulation someone is in the
         * middle of collecting.
         */
        uint8_t reset_after;
        uint8_t sites = 0u;
        uint16_t n;
        uint32_t cyc;
        if (len != 0u && len != 1u) {
            return ENF_ST_BAD_LEN;
        }
        reset_after = (len == 1u) ? payload[0] : 0u;
        if ((uint32_t)o + ENF_PROF_HDR_BYTES > ENF_RESP_BUF) {
            return ENF_ST_OVERRUN;
        }
        cyc = dev->prof_cyc_per_us;
        /* The header is written first with a PLACEHOLDER site count: the
         * encoder below is the only code that knows how many rows fit in
         * what is left of the buffer, so it is the only code allowed to
         * state the number. */
        b[o + 0] = (uint8_t)ENF_PROF_WIRE_VER;
        b[o + 1] = 0u;
        b[o + 2] = (uint8_t)(cyc & 0xFFu);
        b[o + 3] = (uint8_t)((cyc >> 8) & 0xFFu);
        b[o + 4] = (uint8_t)((cyc >> 16) & 0xFFu);
        b[o + 5] = (uint8_t)((cyc >> 24) & 0xFFu);
        n = ENF_ProfEncode(&dev->prof, b + o + ENF_PROF_HDR_BYTES,
                           (uint16_t)(ENF_RESP_BUF - o - ENF_PROF_HDR_BYTES),
                           &sites);
        b[o + 1] = sites;
        o = (uint16_t)(o + ENF_PROF_HDR_BYTES + n);
        if (reset_after) {
            ENF_ProfReset(&dev->prof);
        }
        break;
    }

    case ENF_CMD_DECODE_CONFIG: {
        /* N whole 12-byte records, at most one per slot. An empty body
         * is the documented way to DISARM: it resets the context and
         * leaves nothing running, so a host that changes its mind does
         * not have to send a dummy slot. */
        uint16_t records;
        uint16_t i;
        uint32_t need_q16 = 0u;
        uint8_t  status;
        if ((len % ENF_DEC_CFG_RECORD) != 0u) {
            return ENF_ST_BAD_LEN;
        }
        records = (uint16_t)(len / ENF_DEC_CFG_RECORD);
        if (records > (uint16_t)ENF_DEC_SLOTS) {
            return ENF_ST_PARAM;
        }
        if (records != 0u && payload == NULL) {
            return ENF_ST_BAD_LEN;
        }
        ENF_DecodeReset(&dev->decode);
        dev->decode_armed = 0u;
        dev->decode_armed_rate_hz = 0u;
        dev->decode_dropped = 0u;
        dev->decode_gap_samples = 0u;
        for (i = 0u; i < records; i++) {
            const uint8_t *r = payload + ((uint32_t)i * ENF_DEC_CFG_RECORD);
            ENF_DecodeConfig cfg;
            uint8_t opts;
            memset(&cfg, 0, sizeof(cfg));
            cfg.slot      = r[0];
            cfg.proto     = r[1];
            cfg.clk_lane  = r[2];
            cfg.data_lane = r[3];
            cfg.miso_lane = r[4];
            cfg.cs_lane   = r[5];
            cfg.bits      = r[6];
            opts          = r[7];
            cfg.cpol           = (uint8_t)((opts & 0x01u) ? 1u : 0u);
            cfg.cpha           = (uint8_t)((opts & 0x02u) ? 1u : 0u);
            cfg.msb_first      = (uint8_t)((opts & 0x04u) ? 1u : 0u);
            cfg.cs_active_high = (uint8_t)((opts & 0x08u) ? 1u : 0u);
            cfg.ieee           = (uint8_t)((opts & 0x10u) ? 1u : 0u);
            cfg.active_low     = (uint8_t)((opts & 0x20u) ? 1u : 0u);
            cfg.rising         = (uint8_t)((opts & 0x40u) ? 1u : 0u);
            cfg.i2s_philips    = (uint8_t)((opts & 0x80u) ? 1u : 0u);
            cfg.cell_q16 = (uint32_t)r[8]
                         | ((uint32_t)r[9] << 8)
                         | ((uint32_t)r[10] << 16)
                         | ((uint32_t)r[11] << 24);
            /* R605's contract: a zero 16.16 cell means "use whole
             * samples", so derive the integer field rather than leaving
             * a slot configured with neither. */
            cfg.samples_per_bit = (uint32_t)(cfg.cell_q16 >> 16);
            /* R630: the six fields the other six engines need, carried
             * on the wire instead of inferred from SPI's lane bytes.
             * The R628 inference was not merely imprecise, it was
             * contradicted by the host: HwDecodeConfig sets BaseLane,
             * Lanes, WsLane, TmsLane, TdoLane and ResetQ16 separately,
             * and base_lane = clk_lane tripped this file's own "the
             * strobe would latch itself" refusal on every parallel
             * configuration. A field that is not on the wire must be
             * PUT on the wire, never guessed from a neighbour. */
            /* R660 (B26): offset 17 was the reserved byte, and reserved
             * means "a host that fills this is speaking a layout this
             * flash does not know". It now carries the IDLE TIMEOUT,
             * and the old refusal becomes exactly the right behaviour
             * for an old flash: it cannot honour a timeout, so it must
             * refuse the record rather than decode without one and
             * publish a fabricated byte.
             *
             * One byte, on a LOG scale: 0 = never, n = 2^(n+3) samples.
             * A timeout needs dynamic range, not precision - "how long
             * is too long" is never a question whose answer matters to
             * the sample. 1..12 spans 16 to 32768 samples, which at
             * 2 MS/s is 8 us to 16 ms, and 12 is the largest shift
             * whose product with ENF_DEC_Q16 still fits in a u32.
             *
             * It is carried in SAMPLES and not in bit cells on purpose:
             * the engines that need it most are the clocked ones, and a
             * clocked slot may have no cell at all. */
            if (r[17] > 12u) {
                ENF_DecodeReset(&dev->decode);
                return ENF_ST_PARAM;
            }
            cfg.idle_q16 = (r[17] == 0u)
                         ? 0u
                         : ((uint32_t)1u << (r[17] + 3u)) * ENF_DEC_Q16;
            cfg.base_lane = r[12];
            cfg.lanes     = r[13];
            cfg.ws_lane   = r[14];
            cfg.tms_lane  = r[15];
            cfg.tdo_lane  = r[16];
            cfg.reset_q16 = (uint32_t)r[18]
                          | ((uint32_t)r[19] << 8)
                          | ((uint32_t)r[20] << 16)
                          | ((uint32_t)r[21] << 24);
            status = ENF_DecodeConfigure(&dev->decode, &cfg);
            if (status != ENF_ST_OK) {
                ENF_DecodeReset(&dev->decode);
                return status;
            }
        }
        if (records != 0u) {
            /* D8, R605: refuse BEFORE the capture rather than hand back
             * a stream with holes. mean_run of 1 is the worst case --
             * every sample an edge -- so a slot set that passes here
             * cannot be overrun by a quieter bus. */
            status = ENF_DecodeCheckBudget(&dev->decode, dev->logic.rate_hz,
                                           1u, &need_q16);
            if (status != ENF_ST_OK) {
                ENF_DecodeReset(&dev->decode);
                return status;
            }
            dev->decode_armed = 1u;
            /* R670 (R-09): an admission is only valid AT a rate. */
            dev->decode_armed_rate_hz = dev->logic.rate_hz;
        }
        break;
    }

    case ENF_CMD_DECODE_READ: {
        uint16_t want = 64u;
        uint16_t words_read;
        uint32_t dropped_samples = 0u;
        static uint16_t decode_scan[ENF_LOGIC_BLOCK_SCAN_MAX] ENF_SECTION_RAM_D3;
        static ENF_DecodeFrame decode_frames[ENF_DEC_READ_FRAMES];
        uint16_t have = 0u;
        uint32_t prior_debt = dev->decode_dropped;
        uint32_t omitted_in_scan = 0u;
        uint16_t w;
        uint16_t placed;
        uint16_t used = 0u;
        if (len != 0u && len != 2u) {
            return ENF_ST_BAD_LEN;
        }
        if (payload != NULL && len == 2u) {
            want = (uint16_t)((uint16_t)payload[0] | ((uint16_t)payload[1] << 8));
        }
        if (want == 0u || want > (uint16_t)ENF_DEC_READ_FRAMES) {
            want = (uint16_t)ENF_DEC_READ_FRAMES;
        }
        if (!dev->decode_armed) {
            return ENF_ST_ORDER;
        }
        /* R670 (R-09): THE ADMISSION IS RE-TESTED AT THE RATE IN FORCE.
         *
         * D8/R605 reasoned correctly that a slot set the core cannot
         * keep up with must be refused BEFORE the capture rather than
         * handed back as a stream with holes. It then performed that
         * test exactly once, inside 0x25 DECODE_CONFIG, against
         * whatever dev->logic.rate_hz happened to hold at that instant
         * -- and the rate is sticky host state that 0x21 SET_LOGIC
         * rewrites freely afterwards. logic_maxperf_transition() also
         * rewrites it, to 1000000, on leaving MAXPERF.
         *
         * So the refusal protected the ordering 0x25-then-0x21 and not
         * the ordering 0x21-after-0x25, which is the ordinary one: pick
         * the protocols, then turn the sample rate up. Measured here
         * with four SPI slots (build/r670/probe_r09.c, run against the
         * real engine): need = 1048576 q16 either way, budget = 5242880
         * at 1 MS/s (ADMITTED) and 262144 at 20 MS/s (REFUSED). Twenty
         * times over its own limit, and decode_armed still reads 1, so
         * 0x26 proceeded and delivered the holed stream D8 exists to
         * prevent.
         *
         * A budget is not a property of a configuration; it is a
         * property of a configuration AT A RATE. Re-testing costs a
         * handful of multiplies on a path that is about to walk
         * thousands of samples, and a rate that still fits is not an
         * error -- it simply re-grants the admission. */
        if (dev->logic.rate_hz != dev->decode_armed_rate_hz) {
            uint32_t re_need = 0u;
            uint8_t re_st = ENF_DecodeCheckBudget(&dev->decode,
                                                  dev->logic.rate_hz,
                                                  1u, &re_need);
            if (re_st != ENF_ST_OK) {
                /* Disarm: the host must re-configure, exactly as if its
                 * 0x25 had arrived at this rate in the first place. The
                 * status is the one 0x25 would have returned, so the
                 * host reads the same refusal for the same reason. */
                ENF_DecodeReset(&dev->decode);
                dev->decode_armed = 0u;
                dev->decode_armed_rate_hz = 0u;
                return re_st;
            }
            dev->decode_armed_rate_hz = dev->logic.rate_hz;
        }
        if (dev->port == NULL || dev->port->logic_stream_read == NULL) {
            return ENF_ST_UNSUPPORTED;
        }
        if (!dev->logic_armed) {
            return ENF_ST_ORDER;
        }
        /* Raw push and decoded-only are distinct owners of this capture.
         * Never let an incidental DECODE_READ report authoritative frames
         * while the board is autonomously emitting raw blocks. The host
         * must explicitly arm poll/decoded-only (push_mode=0); it cannot
         * assume that two consumers share a lossless cursor or budget. */
        if (dev->logic_push_mode != 0u) {
            return ENF_ST_ORDER;
        }
        words_read = dev->port->logic_stream_read(dev->port->ctx, decode_scan,
                                                  (uint16_t)ENF_LOGIC_BLOCK_SCAN_MAX,
                                                  &dropped_samples);
        /* Samples the capture lost never reached the decoder, so the
         * frames they would have produced are lost too. Reset partial
         * slot state and advance the decoder timeline so pre-gap and
         * post-gap bits are never stitched into phantom frames (FW-04).
         * Keep dropped_samples separate from decode_dropped (frames). */
        if (dropped_samples != 0u) {
            dev->logic_written += dropped_samples;
            dev->decode_gap_samples += dropped_samples;
            ENF_DecodeNotifyGap(&dev->decode, dropped_samples);
        }
        /* The raw DMA reader hands us words, not runs. Group consecutive
         * identical words here so the existing run fast path can skip the
         * per-sample dispatch on quiet buses. The scan is still linear,
         * but a 8192-sample idle span now steps the decoder once instead
         * of 8192 times. ENF_DecodeFeedRun is already tested against Feed
         * for frames, timestamps and idle timeout; a gap above remains a
         * separate NotifyGap and is NEVER folded into a run. */
        for (w = 0u; w < words_read; ) {
            uint16_t end = (uint16_t)(w + 1u);
            ENF_DecodeFrame spill[ENF_DEC_SLOTS];
            uint8_t n, k;
            while (end < words_read && decode_scan[end] == decode_scan[w]) end++;
            n = ENF_DecodeFeedRun(&dev->decode, decode_scan[w],
                                  (uint32_t)(end - w), spill, (uint8_t)ENF_DEC_SLOTS);
            for (k = 0u; k < n; k++) {
                if (have < want) {
                    decode_frames[have++] = spill[k];
                } else {
                    /* Counted, but the frame itself is lost: the scan is
                     * already consumed and `want` is at most 48. Send this
                     * debt in the NEXT envelope; do not imply a retry can
                     * recover a frame that was never staged. */
                    if (omitted_in_scan != 0xFFFFFFFFu) omitted_in_scan++;
                }
            }
            w = end;
        }
        /* BuildReply is permitted to fit fewer frames than `have`: the
         * requested count is NOT a guarantee that every FULL frame fits
         * the byte budget. All scanned samples will be consumed below,
         * so the omitted frames must be accounted for in the NEXT reply.
         * Otherwise a busy multi-slot stream loses frames invisibly. */
        placed = ENF_DecodeBuildReply(&dev->decode, decode_frames, have,
                                      prior_debt,
                                      b + o, (uint16_t)(ENF_RESP_BUF - o), &used);
        if (used == 0u) {
            return ENF_ST_OVERRUN;
        }
        if (dev->port->logic_stream_consume != NULL && words_read > 0u) {
            dev->port->logic_stream_consume(dev->port->ctx, words_read);
        }
        dev->logic_written += words_read;
        /* The previous debt was included in THIS reply. The frames that
         * did not fit are the debt for the next one. This is a count of
         * frames, not a fabricated number of lost raw samples. */
        /* Do not overwrite the spill beyond `want` with only the reply-
         * byte-budget spill. At a fast bus the former may be nonzero
         * even when all 48 staged frames fit; that used to erase the
         * missing-frame count from STATS and from the next reply. */
        dev->decode_dropped = omitted_in_scan > 0xFFFFFFFFu - (uint32_t)(have - placed)
            ? 0xFFFFFFFFu : omitted_in_scan + (uint32_t)(have - placed);
        o = (uint16_t)(o + used);
        break;
    }

    case ENF_CMD_DECODE_STATS: {
        uint64_t index;
        uint32_t gaps, pending;
        uint8_t j;
        if (len != 0u) return ENF_ST_BAD_LEN;
        if (!dev->decode_armed || dev->logic_push_mode != 0u)
            return ENF_ST_ORDER;
        /* Cumulative raw sample gaps are separate from dropped frames.
         * Reading this status has NO ring-cursor side effect and cannot
         * consume a pending decode frame. A version without this opcode
         * must not claim lossless decoded-only transport. */
        index = dev->decode.index;
        gaps = dev->decode_gap_samples;
        pending = dev->decode_dropped;
        for (j = 0u; j < 8u; j++) b[o++] = (uint8_t)(index >> (8u * j));
        for (j = 0u; j < 4u; j++) b[o++] = (uint8_t)(gaps >> (8u * j));
        for (j = 0u; j < 4u; j++) b[o++] = (uint8_t)(pending >> (8u * j));
        break;
    }

    case ENF_CMD_PWM_SYNC_START: {
        uint8_t started_mask = 0u;
        uint8_t sync_st = ENF_PwmSyncStartCommand(dev, payload, len, &started_mask);
        if (sync_st != ENF_ST_OK) {
            return sync_st;
        }
        dev->cache_valid = 0u;
        b[o++] = started_mask;
        break;
    }

    default:
        st = ENF_ST_BAD_CMD;
        break;
    }

    dev->resp_body_len = o;
    return st;
}

/* ---- dispatch: cache + emit + post-response ordering -------------------- */

static void commit_stream_transport(ENF_Device *dev, uint8_t cmd, uint8_t seq,
                                    const uint8_t *payload, uint16_t len, int tx_rc)
{
    /* The generic response cache keys by (CMD,SEQ). During a pending path
     * change, additionally require the one-byte selector payload to match
     * before allowing a cache replay to commit the mode. */
    if (cmd != ENF_CMD_SET_STREAM_TRANSPORT
        || dev->cache_cmd != cmd || dev->cache_seq != seq
        || dev->stream_transport_pending == 0u || tx_rc != 0
        || payload == NULL || len != 1u
        || payload[0] != dev->pending_stream_transport) {
        return;
    }
    if (dev->port != NULL && dev->port->set_stream_transport != NULL) {
        dev->port->set_stream_transport(dev->port->ctx,
                                        dev->pending_stream_transport);
    }
    dev->stream_transport = dev->pending_stream_transport;
    dev->stream_transport_pending = 0u;
}

void ENF_CtlDispatch(ENF_Device *dev, uint8_t cmd, uint8_t seq,
                     const uint8_t *payload, uint16_t len)
{
    uint8_t status;
    int tx_rc;

    if (dev->cache_valid && dev->cache_cmd == cmd && dev->cache_seq == seq) {
        /* same (CMD,SEQ): re-send the cached answer, NEVER re-execute.
         * A switch whose first ACK send failed commits only if this retry
         * reaches the current (old) path successfully. Once committed, a
         * later retry is returned on the new path and remains idempotent. */
        tx_rc = ENF_EmitCtlResponse(dev, dev->cache_buf, dev->cache_len);
        commit_stream_transport(dev, cmd, seq, payload, len, tx_rc);
        return;
    }

    /* A different command supersedes a selector whose ACK could not be
     * accepted. Only the exact cached duplicate is allowed to commit it. */
    dev->stream_transport_pending = 0u;
    status = enf_execute(dev, cmd, seq, payload, len);

    if ((uint32_t)3 + dev->resp_body_len > ENF_CACHE_BUF) {
        return;                                   /* cannot happen in v1 */
    }
    dev->cache_buf[0] = (uint8_t)(cmd | 0x80u);   /* resp_cmd ruling */
    dev->cache_buf[1] = seq;
    dev->cache_buf[2] = status;
    memcpy(dev->cache_buf + 3, dev->resp_body, dev->resp_body_len);
    dev->cache_len = (uint16_t)(3 + dev->resp_body_len);
    dev->cache_valid = 1;
    dev->cache_cmd = cmd;
    dev->cache_seq = seq;

    tx_rc = ENF_EmitCtlResponse(dev, dev->cache_buf, dev->cache_len);
    commit_stream_transport(dev, cmd, seq, payload, len, tx_rc);

    /* A SET_LOGIC inline MAXPERF transition can also end an ADC session.
     * Submit EOS after its response to preserve emission order; UDP may
     * reorder them in flight, while TCP preserves the accepted byte order. */
    if ((cmd == ENF_CMD_STOP || cmd == ENF_CMD_LOGIC_MAXPERF ||
         cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending) {
        if (ENF_EmitEndOfSession(dev) == 0) dev->eos_pending = 0;
        /* On TX refusal keep the SID, sequence and marker pending; Poll
         * retries it before any later START may create a new Run. */
    }
}
