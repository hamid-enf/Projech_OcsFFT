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

    /* R682: ENF_Init has just zeroed and rebuilt the device. Hardware-owned
     * profiler state must be seeded NOW, never before this memset (which
     * used to erase the DWT divisor and its 64-sample bracket calibration). */
    if (port->profiler_init != NULL) {
        port->profiler_init(port->ctx, dev);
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

/* ---- A-FW-04 (R661): the exact paced step ----------------------------
 * How many samples the paced source produced since the previous poll.
 * Three properties the old estimate did not have:
 *
 *   EXACT   the microsecond remainder is carried, so N polls of 1.5
 *           sample-times produce exactly the same count as one poll of
 *           1.5N - no rounding is thrown away, and none is invented.
 *   BOUNDED a single step may not exceed ENF_P0_STEP_MAX_US. A larger
 *           one is a clock fault; it is counted and clamped, never
 *           converted into a backlog of imaginary samples.
 *   SIGNED  a clock that moves backwards contributes ZERO and says so,
 *           rather than being clamped into silence.
 *
 * Returns the sample count; *fault is set when the step was refused.
 * The arithmetic cannot overflow: step_us <= 1e6 and rate <= 20e6, so
 * the product is at most 2e13, comfortably inside u64. The old absolute
 * estimate had to split the multiply before performing it, because
 * elapsed_us * rate overflowed after about 107 days at 2 MS/s; bounding
 * the STEP removes that hazard at the source rather than working around
 * it, so the split is gone with the estimate it protected. */
static uint64_t p0_step(ENF_Device *dev, uint64_t now, uint8_t *fault)
{
    uint64_t step_us, units;
    uint32_t rate = dev->cfg.rate;

    *fault = 0u;
    if (rate == 0u) {
        dev->p0_last_us = now;
        return 0u;
    }
    if (now < dev->p0_last_us) {
        /* The clock went backwards. Production is not negative, so this
         * contributes nothing - but it is recorded, because a timer that
         * runs backwards is a fact the host is entitled to know. */
        if (dev->p0_clock_backsteps != UINT32_MAX) dev->p0_clock_backsteps++;
        dev->p0_last_us = now;
        return 0u;
    }
    step_us = now - dev->p0_last_us;
    if (step_us > (uint64_t)ENF_P0_STEP_MAX_US) {
        if (dev->p0_clock_jumps != UINT32_MAX) dev->p0_clock_jumps++;
        step_us = (uint64_t)ENF_P0_STEP_MAX_US;
        *fault = 1u;
    }
    dev->p0_last_us = now;
    units = step_us * (uint64_t)rate + dev->p0_carry_us;
    dev->p0_carry_us = units % 1000000ull;
    return units / 1000000ull;
}

uint32_t ENF_AdcPollGapMaxUs(const ENF_Device *dev)
{
    return (dev == NULL) ? 0u : dev->adc_poll_gap_max_us;
}

uint32_t ENF_AdcStageHighWater(const ENF_Device *dev)
{
    return (dev == NULL) ? 0u : dev->adc_stage_high_water;
}

#if !defined(ENF_PROF_DISABLE)
static void profile_poll_end(ENF_Device *dev, uint8_t enabled, uint32_t start)
{
    if (enabled != 0u) {
        uint32_t end = dev->port->profiler_cycle_count(dev->port->ctx);
        ENF_ProfAdd(&dev->prof, ENF_PROF_ENF_POLL, end - start);
    }
}
#endif

void ENF_Poll(ENF_Device *dev)
{
    uint8_t rbuf[512];
    uint16_t n;
#if !defined(ENF_PROF_DISABLE)
    uint8_t profile_poll = 0u;
    uint32_t profile_start = 0u;

    if (dev->prof_cyc_per_us != 0u && dev->port->profiler_cycle_count != NULL) {
        profile_poll = 1u;
        profile_start = dev->port->profiler_cycle_count(dev->port->ctx);
    }
#endif

    /* 1. the command plane (serial, receive-only) */
    do {
        n = dev->port->uart_rx(dev->port->ctx, rbuf, (uint16_t)sizeof(rbuf));
        if (n) {
            ENF_CtlFeed(dev, rbuf, n);
        }
    } while (n == (uint16_t)sizeof(rbuf));

    /* Keep high-rate LA DMA ring drained before ADC/FFT service runs so
     * concurrent analog+digital mode does not overwrite the 96 KiB pool. */
    if (dev->logic_armed && dev->logic_push_mode && dev->port->logic_pump != NULL) {
        dev->port->logic_pump(dev->port->ctx);
    }

    /* 2. the session (P0: pattern-source catch-up; P1: the ADC engine) */
    if (dev->streaming) {
        uint64_t now = dev->port->now_us(dev->port->ctx);
        if (dev->pack_pos > dev->produced) {
            /* START resets both; a poisoned cursor must not underflow. */
            dev->pack_pos = dev->produced;
        }
        if (dev->port->engine_status64 != NULL || dev->port->engine_status != NULL) {
            uint64_t lost = 0u, w, common;
            /* B2: track worst poll-to-poll gap during active ADC streaming. */
            if (now != 0ull && dev->adc_poll_last_us != 0ull && now > dev->adc_poll_last_us) {
                uint64_t gap = now - dev->adc_poll_last_us;
                uint32_t gap32 = (gap > 0xFFFFFFFFull) ? 0xFFFFFFFFu : (uint32_t)gap;
                if (gap32 > dev->adc_poll_gap_max_us) {
                    dev->adc_poll_gap_max_us = gap32;
                }
            }
            dev->adc_poll_last_us = now;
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
            if (dev->replay_enabled && !dev->adc_capacity_stopped
                && dev->port->engine_freeze64 != NULL
                && dev->port->engine_retention_samples != NULL) {
                uint32_t cap = dev->port->engine_retention_samples(dev->port->ctx);
                /* ---- R284: THE RUN DOES NOT END ITSELF -------------------
                 * His order: no self-stop. This block used to freeze here and
                 * publish an EOS — an honest answer to "the ring is about to
                 * lap", and the wrong trade: on his bench it ended 42-second
                 * Runs at 2.50 MS/s over a 0.75% link shortfall while the
                 * hardware counters said dropped=0, dmaOverruns=0, adcOvr=0.
                 * A ring position that is about to be overwritten is not a
                 * reason to stop the ADC; it is a reason to STOP CLAIMING
                 * samples that no longer exist.
                 *
                 * Three outcomes, in strict order of preference:
                 *   1. WITHIN THE LAW  — nothing to do (the common case).
                 *   2. STATED SKIP     — a port that can name the lowest
                 *      surviving grid position lets us decimate only the span
                 *      the ring will overwrite anyway, count it, publish it,
                 *      and KEEP RUNNING on the same paced clock.
                 *   3. FREEZE          — a port that cannot name it keeps the
                 *      old law byte for byte: freeze, EOS, end the Run. This
                 *      is the ONE remaining self-stop, and it exists because
                 *      an unstoppable capture whose data silently became
                 *      fiction is worse than an honest early end.
                 *
                 * R285 moved outcome 3 to where it is TRUE. See the trigger
                 * comment below: at 3/4 of the ring nothing has been lost
                 * yet, so R284 could never take outcome 2 and ended every Run
                 * on the four-run R282.700 bench. The law is unchanged; only
                 * the threshold that reaches it moved from "a quarter of the
                 * ring is still unread" to "the ring has actually lapped".
                 *
                 * The threshold is a QUARTER of the ring, and one quarter is
                 * exactly the margin this law needs. A skip is possible only
                 * when the oldest surviving position is already ahead of the
                 * cursor, i.e. backlog > cap. Behind that, a port's floor is
                 * necessarily BEHIND the cursor and the skip is refused by
                 * construction. So any trigger below cap behaves identically
                 * for a healthy port — and a quarter of the ring (87 ms of
                 * slack at 3.00 MS/s on this board) begins the re-check two
                 * hundred milliseconds before the ring is actually lapped,
                 * so the FIRST lap is met with a skip instead of being
                 * discovered one poll too late. It is a look-ahead, not a
                 * verdict: the floor still decides, and the freeze sitting
                 * behind it now fires only once `backlog >= cap`. */
                if (cap >= 4096u && dev->produced - dev->pack_pos >= (uint64_t)(cap / 4u)) {
                    uint64_t skip_to = 0u;
                    uint32_t backlog = 0u;
                    int can_skip = 0;
                    /* ---- R285: THE TRIGGER, FIXED ---------------------------
                     * R284 shipped "decimate instead of freezing" and the
                     * R282.700 bench then froze on all four TCP runs with
                     * stageHighWater = 3145792, 3145762, 3145777, 3145774 —
                     * every one of them 34..64 grid samples ABOVE
                     * 3*(cap/4) = 3145728, i.e. exactly this trigger.
                     *
                     * The trigger itself, not the ladder behind it, was the
                     * bug. At 3/4 of the ring NOTHING has been overwritten
                     * yet: the oldest surviving grid position is
                     * `produced - cap + 1`, which is still BEHIND the cursor
                     * `pack_pos = produced - 3/4*cap`. So `skip_to > pack_pos`
                     * was false BY CONSTRUCTION, `can_skip` stayed 0, and
                     * every capacity event took the freeze branch. The ladder
                     * was unreachable code, and the test that "proved" it
                     * handed the mock a hand-written floor (5999 for a
                     * produced=6500, cap=8192 ring) instead of deriving one
                     * from a ring — a floor no ring can actually offer.
                     *
                     * A skip is only honest once the ring really has lapped:
                     * only then is [pack_pos, floor) a span that no longer
                     * exists. Below one full ring there is nothing to
                     * decimate, so the quarter-ring test above survives only
                     * as the point where we START LOOKING — it can never
                     * produce a skip by itself, and the floor decides whether
                     * anything is genuinely gone.
                     *
                     * Why waiting for a full ring is not a regression: the
                     * trigger never was the runway. The drain runway is the
                     * whole ring (cap = 1,048,576 samples per active channel
                     * here, 350 ms at 3.00 MS/s), and a link that is merely
                     * slower than the pacer accumulates that backlog in
                     * 350 ms and then hovers at it exactly as R284's own note
                     * describes. The 3/4 threshold bought 87 ms of "early
                     * warning" by ending every Run before the warning could
                     * ever mean anything. */
                    if (cap >= 4096u && dev->port->grid_skip_floor != NULL) {
                        skip_to = dev->port->grid_skip_floor(dev->port->ctx,
                                                             dev->pack_pos, &backlog);
                        /* The floor must be a real position:
                         *   - strictly AHEAD of the cursor, or nothing is
                         *     gained and the same decision would repeat
                         *     forever (a port that answers its own read_pos
                         *     is not describing a ring, it is echoing us);
                         *   - not ahead of what has been produced, or it would
                         *     claim samples that do not exist yet;
                         *   - inside one ring revolution behind `produced`, or
                         *     the cursor would land outside the window this
                         *     law is about at all.
                         * Anything else gets the safe path, never a wild
                         * cursor: a wrong skip loses data the ring still had,
                         * which is worse than the early stop it replaced.
                         *
                         * NOTE the shape of the steady state, because it looks
                         * alarming and is not: when the link is permanently
                         * slower than the pacer, the floor sits a whole ring
                         * behind the writer, so every poll skips exactly the
                         * samples produced since the last one and the backlog
                         * stays AT the ring. That is the minimum possible
                         * loss — a fixed latency behind the source — and it is
                         * the whole point: the newest data keeps flowing and
                         * the oldest is the part that goes. */
                        if (skip_to > dev->pack_pos && skip_to <= dev->produced
                            && dev->produced - skip_to < (uint64_t)cap
                            && dev->produced - skip_to < 0xFFFFFFFFull) {
                            can_skip = 1;
                        }
                    }
                    if (can_skip != 0) {
                        uint64_t span = skip_to - dev->pack_pos;
                        uint32_t this_skip = span > 0xFFFFFFFFull
                                             ? 0xFFFFFFFFu : (uint32_t)span;
                        uint64_t from = dev->pack_pos;
                        /* Charge the span to BOTH integers the host already
                         * reads: `dropped` (its existing loss total, which is
                         * what its ledger reconciles against) and
                         * `grid_skipped` (the part of it that was a continuity
                         * gap). dma_overruns is NOT touched: the port's own lap
                         * accounting owns that word, and double counting there
                         * would make the host's "unaccounted" figure go
                         * negative — the one thing the ledger must never do. */
                        dev->pack_pos = skip_to;
                        dev->dropped += span;
                        dev->grid_skipped += span;
                        dev->grid_skip_events++;
                        dev->grid_skip_last = this_skip;
                        if (backlog > dev->grid_skip_high_water)
                            dev->grid_skip_high_water = backlog;
                        /* Make the hardware agree that [from, skip_to) is
                         * gone. Best-effort by contract: the cursor has moved,
                         * so a port that cannot drop a stale job must still
                         * never hand back those samples as if they were live. */
                        if (dev->port->grid_skip_commit != NULL) {
                            dev->port->grid_skip_commit(dev->port->ctx, from, skip_to);
                        }
                        /* The notice is rate-limited, never the DECISION: in
                         * the steady state above a skip happens on every poll
                         * (tens of thousands per second), and publishing each
                         * one would spend the very link capacity the gap
                         * exists to save. One notice per 250 ms carries the
                         * running total, so a host that reads them can still
                         * place every gap; a host that ignores them still
                         * reconciles the same integer in `dropped`. The FIRST
                         * gap of a session is always published. */
                        if (dev->grid_skip_events == 1u
                            || (now - dev->grid_skip_last_us) >= 250000u) {
                            dev->grid_skip_last_us = now;
                            (void)ENF_EmitGridSkipEvent(dev, this_skip);
                        }
                    } else if (dev->produced - dev->pack_pos >= (uint64_t)cap) {
                        /* ---- R285: FREEZE ONLY ON A PROVEN OVERWRITE -------
                         * Reachable only when the ring really has lapped the
                         * cursor AND the port could not name a floor (or
                         * named one that failed the sanity tests above). The
                         * R284 comment promised "a port that cannot name it
                         * keeps the old law"; the R284 CODE fired that law at
                         * 3/4, before anything was lost. This is the same old
                         * law — freeze, EOS, end the Run — moved to the one
                         * moment it is telling the truth: samples the host has
                         * not read are about to be (or already were)
                         * overwritten, and the firmware stopped claiming them
                         * rather than serve fiction.
                         *
                         * `engine_freeze64` is called with the CURSOR, so the
                         * samples between cursor and the write head are still
                         * drained by the stop path; the freeze does not throw
                         * away the last (up to) one-ring of live data. */
                        uint64_t frozen = 0u, frozen_lost = 0u, live_common;
                        if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos,
                                                       &frozen, &frozen_lost) != 0
                            || frozen < dev->produced) {
                            dev->engine_freeze_fault = 1u;
                            dev->streaming = 0u;
                            dev->eos_pending = 0u;
    #if !defined(ENF_PROF_DISABLE)
                            profile_poll_end(dev, profile_poll, profile_start);
    #endif
                            /* Task 4: same freeze-path failure class as
                             * stop_session's FREEZE_FAULT, at capacity-detection
                             * time. Marked and documented in the task report. */
                            enf_note_stop_reason_public(ENF_STOP_REASON_FREEZE_FAULT);
                            return; /* physical state unknown: STOP must retry */
                        }
                        live_common = frozen > dev->pack_pos ? frozen - dev->pack_pos : 0u;
                        if (frozen_lost > live_common) frozen_lost = live_common;
                        if (frozen_lost != 0u) {
                            dev->pack_pos += frozen_lost;
                            dev->dropped += frozen_lost;
                            dev->dma_overruns += frozen_lost;
                            if (!dev->overflow_evented) {
                                dev->overflow_evented = 1u;
                                (void)ENF_EmitOverflowEvent(dev);
                            }
                        }
                        dev->produced = frozen;
                        dev->adc_capacity_stopped = 1u;
                        /* Task 4 (B3): the retention-capacity stop is a real
                         * physical acquisition boundary — record it so the
                         * terminal diagnostics can name it. */
                        enf_note_stop_reason_public(ENF_STOP_REASON_CAPACITY);
                    }
                }
            }
            if (dev->produced > dev->pack_pos) {
                uint64_t pending = dev->produced - dev->pack_pos;
                uint32_t hw = (pending > 0xFFFFFFFFull) ? 0xFFFFFFFFu : (uint32_t)pending;
                if (hw > dev->adc_stage_high_water) {
                    dev->adc_stage_high_water = hw;
                }
                if (hw > dev->adc_stage_window_high_water) {
                    dev->adc_stage_window_high_water = hw;
                }
            }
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
                if (avail != 0u) {
                    uint64_t before = dev->pack_pos;
                    ENF_StreamDataBatch(dev, before, avail,
                                        dev->adc_capacity_stopped ? 1u : 0u);
                    /* The old two-batch ceiling could service at most 4096
                     * grid samples per poll, even if 1.5 ms of this poll's
                     * UART-safe time remained. At 2-3 MS/s a 2 ms poll
                     * would fall behind FOREVER with spare time available.
                     * Allow up to three MORE bounded batches, checking the
                     * elapsed guard before EACH one. Keep the 2048-sample
                     * packer/MTU contract, finite work cap and TX refusal
                     * stop; do not mistake this opportunity for a link-
                     * capacity guarantee. The packer holds small tails. */
                    {
                        unsigned extra;
                        for (extra = 0u; extra < 3u; extra++) {
                            uint64_t remaining, cursor;
                            if (dev->logic_armed && dev->logic_push_mode && dev->port->logic_pump != NULL) {
                                dev->port->logic_pump(dev->port->ctx);
                            }
                            if (!dev->streaming || dev->pack_pos <= before
                                || dev->produced - dev->pack_pos < 512u
                                || dev->port->now_us(dev->port->ctx) - now >= 1500ull)
                                break;
                            remaining = dev->produced - dev->pack_pos;
                            if (remaining > ENF_POLL_BATCH_MAX) remaining = ENF_POLL_BATCH_MAX;
                            remaining = (remaining / k) * k;
                            if (remaining == 0u) break;
                            cursor = dev->pack_pos;
                            ENF_StreamDataBatch(dev, cursor, remaining,
                                                dev->adc_capacity_stopped ? 1u : 0u);
                            if (dev->pack_pos <= cursor) break;
                            before = cursor;
                        }
                    }
                }
            }
        } else {
            /* A-FW-04 (R661): an EXACT counter, not a re-derived estimate. */
            uint8_t clock_fault = 0u;
            uint64_t step = p0_step(dev, now, &clock_fault);
            uint64_t target = (step > UINT64_MAX - dev->produced)
                              ? UINT64_MAX : dev->produced + step;
            if (clock_fault && !dev->overflow_evented) {
                dev->overflow_evented = 1;
                (void)ENF_EmitOverflowEvent(dev);
            }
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

        /* Frozen high-water acquisition: continue draining the original
         * multi-channel grid without moving the physical source. Once all
         * produced codes have been sent, publish an EOS with the explicit
         * capacity-stop event; a later user STOP reads these same finals. */
        if (dev->adc_capacity_stopped && dev->pack_pos == dev->produced) {
            dev->streaming = 0u;
            dev->packed_raw = 0u;
            dev->eos_pending = 1u;
        }
        /* STATS cadence ~100 ms */
        if ((now - dev->last_stats_us) >= ENF_STATS_PERIOD_US) {
            dev->last_stats_us = now;
            (void)ENF_EmitStats(dev);
        }
    }

    /* STOP ACK may have succeeded while the EOS stream send met transient
     * backpressure. Retry the exact terminal marker with the old SID and
     * dseq; never start a new acquisition before it is accepted by TX. */
    if (dev->eos_pending && !dev->streaming) {
        if (ENF_EmitEndOfSession(dev) == 0) dev->eos_pending = 0u;
    }

    /* 3. R186: autonomous Double-Buffer -> SDRAM RLE Logic Analyzer stream push */
    if (dev->logic_armed && dev->logic_push_mode) {
        ENF_LogicStreamPoll(dev, 0u);
    }

    /* 4. R189: reap completed DMA_NORMAL finite PWM/encoder bursts */
    ENF_PwmPoll(dev);

    /* R682 diagnostic: total cost of this ENF_Poll invocation (the caller's
     * outer Cube/LwIP work is excluded). Per-stage rows identify where its
     * time was spent. */
#if !defined(ENF_PROF_DISABLE)
    profile_poll_end(dev, profile_poll, profile_start);
#endif
}
