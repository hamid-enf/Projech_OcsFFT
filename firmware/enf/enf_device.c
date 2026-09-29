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
    dev->sample_fn = ENF_P0Sample;

    /* UDP destination default (HW_PROTOCOLS §2): 192.168.137.1:50000 */
    dev->dest_ip = ((uint32_t)192 << 24) | ((uint32_t)168 << 16) |
                   ((uint32_t)137 << 8) | (uint32_t)1;    /* big-endian */
    dev->dest_port = 50000;
}

void ENF_CtlFeed(ENF_Device *dev, const uint8_t *data, uint16_t len)
{
    ENF_CtlParse(&dev->parser, data, len, on_frame, dev);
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
        uint32_t target = (uint32_t)(((now - dev->t0_us) *
                                      (uint64_t)dev->cfg.rate) / 1000000ull);
        if (target > dev->produced) {
            uint16_t k = (dev->cfg.transfer != ENF_TM_RAW) ? dev->cfg.k : 1;
            uint32_t deficit = ((target - dev->produced) / k) * k;
            uint32_t n_count = deficit;
            if (n_count > ENF_POLL_BATCH_MAX) {  /* R243j: the send budget */
                n_count = ENF_POLL_BATCH_MAX;
            }
            n_count = (n_count / k) * k;
            if (n_count) {
                ENF_StreamDataBatch(dev, dev->produced, n_count);
            }
            if (deficit > n_count) {   /* the cut: generated and dropped */
                dev->produced += (deficit - n_count);
                dev->dropped += (deficit - n_count);
                if (!dev->overflow_evented) {
                    dev->overflow_evented = 1;
                    (void)ENF_EmitOverflowEvent(dev);
                }
            }
        }
        /* STATS cadence ~100 ms */
        if ((now - dev->last_stats_us) >= ENF_STATS_PERIOD_US) {
            dev->last_stats_us = now;
            (void)ENF_EmitStats(dev);
        }
    }
}
