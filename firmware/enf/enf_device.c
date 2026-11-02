/*
 * enf_device.c — ENF_Init + ENF_Poll: the main-loop heartbeat.
 *
 * ENF_Poll runs in thread context (never IRQ): it drains the command
 * plane through the port, dispatches complete frames, then services the
 * session — the P0 pattern source catch-up and the ~100 ms STATS
 * cadence. The ADC engine (P1) replaces the catch-up block through the
 * same shape.
 */

#include "enf_internal.h"

static void on_frame(ENF_Device *dev, uint8_t cmd, uint8_t seq,
                     const uint8_t *payload, uint16_t len)
{
    ENF_CtlDispatch(dev, cmd, seq, payload, len);
}

void ENF_Init(ENF_Device *dev, const ENF_Port *port, const char *fw_version)
{
    const char *s = fw_version ? fw_version : "enf-hw 0.1.0-p0";
    uint16_t i = 0;

    memset(dev, 0, sizeof(*dev));
    dev->port = port;
    while (s[i] && i < ENF_FW_LEN - 1) {
        dev->fw_version[i] = s[i];
        i++;
    }
    dev->fw_version[i] = 0;

    ENF_ConfigDefaults(&dev->cfg);
    /* R280: the on-board FFT's defaults — DISABLED (his opt-in rule), the
     * FFTA Hann window, N=4096 (the C# engine's own fast-path ceiling),
     * no DC removal, CH1. Sticky like cfg until SET_FFT_CONFIG says else. */
    dev->fft.enable = 0u;
    dev->fft.window = 1u;             /* FFTA_WINDOW_HANN */
    dev->fft.size = 4096u;
    dev->fft.remove_dc = 0u;
    dev->fft.channel = 0u;
    dev->fft_seq = 0u;
    /* R160: the logic capture's defaults — 1 MS/s, 10 k samples, no trigger.
     * Sticky like cfg until SET_LOGIC says else. */
    ENF_LogicInitDeviceDefaults(dev);
    dev->logic_armed = 0u;
    dev->logic_triggered = 0u;
    dev->logic_written = 0u;
    dev->logic_first = 0u;
    dev->logic_block_seq = 0u;
    dev->sample_fn = ENF_P0Sample;
    /* P1 (R246): an engine-bearing port swaps the sample source through
     * the same hook — the packer and the protocol stay untouched. */
    if ((port->engine_status != NULL || port->engine_status64 != NULL)
        && port->engine_sample != NULL) {
        dev->sample_fn = port->engine_sample;
    }

    /* UDP destination default (HW_PROTOCOLS §2): 192.168.137.1:50000 */
    dev->dest_ip = ((uint32_t)192 << 24) | ((uint32_t)168 << 16) |
                   ((uint32_t)137 << 8) | (uint32_t)1;    /* big-endian */
    dev->dest_port = 50000;
}

void ENF_CtlFeed(ENF_Device *dev, const uint8_t *data, uint16_t len)
{
    ENF_CtlParse(&dev->parser, data, len, on_frame, dev);
}

/* P0 only. Split before multiplying: elapsed_us*rate overflowed after
 * roughly 107 days at 2 MS/s even though the session cursor was u64. */
static uint64_t p0_target(uint64_t elapsed_us, uint32_t rate)
{
    uint64_t seconds = elapsed_us / 1000000ull;
    uint64_t fraction = ((elapsed_us % 1000000ull) * rate) / 1000000ull;
    if (rate == 0u) return 0u;
    if (seconds > (UINT64_MAX - fraction) / rate) return UINT64_MAX;
    return seconds * rate + fraction;
}

void ENF_Poll(ENF_Device *dev)
{
    uint8_t rbuf[512];
    uint16_t n;

    /* 1. the command plane (serial, receive-only) */
    do {
        n = dev->port->uart_rx(dev->port->ctx, rbuf, (uint16_t)sizeof(rbuf));
        if (n) {
            ENF_CtlFeed(dev, rbuf, n);
        }
    } while (n == (uint16_t)sizeof(rbuf));

    /* 2. the session (P0: pattern-source catch-up; P1: the ADC engine) */
    if (dev->streaming) {
        uint64_t now = dev->port->now_us(dev->port->ctx);
        if (dev->pack_pos > dev->produced) {
            /* START resets both; a poisoned cursor must not underflow. */
            dev->pack_pos = dev->produced;
        }
        if (dev->port->engine_status64 != NULL || dev->port->engine_status != NULL) {
            uint64_t lost = 0u, w, common;
            if (dev->port->engine_status64 != NULL) {
                w = dev->port->engine_status64(dev->port->ctx, dev->pack_pos, &lost);
                /* A broken or stale port must not move an epoch backwards. */
                if (w < dev->produced) { w = dev->produced; lost = 0u; }
            } else {
                uint32_t lost32 = 0u;
                uint32_t w32 = dev->port->engine_status(dev->port->ctx,
                                                        (uint32_t)dev->pack_pos, &lost32);
                uint32_t delta = w32 - (uint32_t)dev->produced;
                /* Best effort for old ports: unwrap only a forward movement
                 * smaller than half the u32 domain. A legacy loss callback
                 * still cannot prove correct ring-lap accounting at wrap. */
                if (delta <= 0x7FFFFFFFu && dev->produced <= UINT64_MAX - delta) {
                    w = dev->produced + delta;
                    lost = lost32;
                } else {
                    w = dev->produced;
                    lost = 0u;
                }
            }
            /* The fastest channel may lap beyond the slowest W. Account
             * only the common produced grid; report the rest on a later poll. */
            common = (w > dev->pack_pos) ? w - dev->pack_pos : 0u;
            if (lost > common) lost = common;
            if (lost != 0u) {
                dev->dropped += lost;
                dev->dma_overruns += lost;
                dev->pack_pos += lost;
                if (!dev->overflow_evented) {
                    dev->overflow_evented = 1;
                    (void)ENF_EmitOverflowEvent(dev);
                }
            }
            dev->produced = w;
            {
                uint16_t k = (dev->cfg.transfer != ENF_TM_RAW) ? dev->cfg.k : 1;
                uint64_t avail;
                /* After a lap, discard only the produced part of the
                 * partial K window; keep the original, wide grid origin. */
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
                avail = dev->produced - dev->pack_pos;
                avail = (avail / k) * k;
                if (avail > ENF_POLL_BATCH_MAX)
                    avail = (ENF_POLL_BATCH_MAX / k) * k;
                if (avail != 0u)
                    ENF_StreamDataBatch(dev, dev->pack_pos, avail, 0);
            }
        } else {
            uint64_t elapsed = now >= dev->t0_us ? now - dev->t0_us : 0u;
            uint64_t target = p0_target(elapsed, dev->cfg.rate);
            if (target > dev->produced) {
                uint16_t k = (dev->cfg.transfer != ENF_TM_RAW) ? dev->cfg.k : 1;
                uint64_t backlog = ((target - dev->pack_pos) / k) * k;
                if (backlog > ENF_POLL_BATCH_MAX) {
                    uint64_t cut = backlog - (ENF_POLL_BATCH_MAX / k) * k;
                    dev->dropped += cut;
                    dev->pack_pos += cut;
                    if (!dev->overflow_evented) {
                        dev->overflow_evented = 1;
                        (void)ENF_EmitOverflowEvent(dev);
                    }
                }
                dev->produced = target;
                {
                    uint64_t attempt = dev->produced - dev->pack_pos;
                    attempt = (attempt / k) * k;
                    if (attempt) ENF_StreamDataBatch(dev, dev->pack_pos, attempt, 0);
                }
            }
        }
        /* R280: the on-board FFT engine — one tick per poll, through the
         * PORT's hook (the P1f engine pattern: the library stays FFTA-
         * free; the port owns the compute). The tick itself is gated
         * (enabled + a full NEW window of the configured channel), so a
         * port without the hook or a disabled config costs one branch. */
        if (dev->port->fft_poll != NULL) {
            dev->port->fft_poll(dev->port->ctx, dev);
        }

        /* STATS cadence ~100 ms */
        if ((now - dev->last_stats_us) >= ENF_STATS_PERIOD_US) {
            dev->last_stats_us = now;
            (void)ENF_EmitStats(dev);
        }
    }

    /* 3. R186: autonomous Double-Buffer -> SDRAM RLE Logic Analyzer UDP push */
    if (dev->logic_armed && dev->logic_push_mode) {
        ENF_LogicStreamPoll(dev, 0u);
    }

    /* 4. R189: reap completed DMA_NORMAL finite PWM/encoder bursts */
    ENF_PwmPoll(dev);
}
