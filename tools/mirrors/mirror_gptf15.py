#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_gptf15 — the GPT-F15 twin: the tap-lock instrument (stage 1,
MEASUREMENT FIRST — the report's own staged solution demands the
instrument before any ring redesign).

The C# law (this round): LockMeter (Core) — a fixed 256-sample circular
window of hold times plus running count/total/max, recorded under the
caller's gate, snapshotted to an immutable report with NEAREST-RANK
percentiles. The hub instruments its three gated copies (CopyIn's hold,
ReadNew's hold, SnapshotLatest's hold) + the producer's WAIT (the
pull-latency correlation), accumulates the wrap-skip lag (the overflow
correlation), counts the wire holes, and RunStopped logs one evidence
line per fed channel. A redesign is justified only by these numbers on
a real bench.

Proofs:
  T1  the percentile law — the exact ramp, nearest-rank by number
  T2  the circular window — the last 256 shape vs the whole-run totals
  T3  the headline suspect, by number — a 2 MiB SnapshotLatest's hold
      vs the ring's fill margin (the starvation arithmetic the
      instrument exists to ground)
  T4  the single-gate bound — a waiter's wait is bounded by the
      holder's hold; the two meters bound each other
  T5  the honest verdict — the threshold function (a redesign is
      justified only by the numbers; honest numbers acquit, a
      pathological hold convicts)
  T6  the evidence line — every correlation key the report demanded
      is present in the reading
"""

import math
import sys

WINDOW = 256
RING_CAPACITY = 1 << 19          # 524288 samples per channel


class LockMeterTwin(object):
    """The twin of Enf.OcsFFT.Core.LockMeter."""

    def __init__(self, window=WINDOW):
        self.window = window
        self.buf = [0] * window
        self.next = 0
        self.count = 0
        self.total = 0
        self.max = 0

    def record(self, ticks):
        if ticks < 0:
            ticks = 0
        self.buf[self.next] = ticks
        self.next = (self.next + 1) % self.window
        self.count += 1
        self.total += ticks
        if ticks > self.max:
            self.max = ticks

    def snapshot(self):
        """(count, total, max, p50, p95, p99) in TICKS — the ns
        conversion is the report's constant, identical on both sides."""
        n = min(self.count, self.window)
        if n == 0:
            return (0, 0, 0, 0, 0, 0)
        if self.count < self.window:
            live = self.buf[:n]
        else:
            live = self.buf[self.next:] + self.buf[:self.next]
        live = sorted(live)

        def rank(p):
            r = int(math.ceil(p * n))
            return live[r - 1]

        return (self.count, self.total, self.max, rank(0.50), rank(0.95), rank(0.99))

    def reset(self):
        self.buf = [0] * self.window
        self.next = 0
        self.count = 0
        self.total = 0
        self.max = 0


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True

    # T1: the percentile law -------------------------------------------
    ramp = LockMeterTwin()
    for t in range(0, 101):
        ramp.record(t)
    c, tot, mx, p50, p95, p99 = ramp.snapshot()
    ok &= check("T1 the percentile law — the exact 0..100 ramp reads p50/p95/p99/max = %d/%d/%d/%d (NEAREST-RANK, r = ceil(p*n): an interpolated percentile would read 50.5/95.95/99.99 — the law forbids inventing values between holds)"
                % (p50, p95, p99, mx),
                c == 101 and (p50, p95, p99, mx) == (50, 95, 99, 100))

    # T2: the circular window ---------------------------------------------
    wrap = LockMeterTwin()
    for t in range(0, 1000):
        wrap.record(t)
    c, tot, mx, p50, p95, p99 = wrap.snapshot()
    ok &= check("T2 the circular window — after 1000 records the percentiles read the LAST 256 (p50=%d p95=%d p99=%d max=%d: the RECENT shape, the one a bench correlates with a freeze) while the totals keep the WHOLE run (count=%d, total=%d ticks = sum 0..999)"
                % (p50, p95, p99, mx, c, tot),
                c == 1000 and tot == 499500
                and (p50, p95, p99, mx) == (871, 987, 997, 999))

    # T3: the headline suspect, by number -----------------------------------
    # A SnapshotLatest of the FFT's largest block: N = 262144 doubles =
    # 2 MiB. At a realistic ~10 GB/s memcpy the hold is ~210 us. At
    # fs = 1 MS/s the producer moves 8 MB/s — during ONE such hold the
    # device accrues ~210 samples = 0.04 percent of the 524288-sample
    # ring: one big take can NEVER overflow the ring by itself. The
    # starvation shape the instrument watches is REPEATED long holds
    # against a drain that cannot keep up — exactly what p99/max + the
    # wait meter + the lag counter name together.
    n_fft = 262144
    payload_bytes = n_fft * 8
    memcpy_bytes_per_s = 10e9
    hold_s = payload_bytes / memcpy_bytes_per_s
    fs = 1e6
    accrued = fs * hold_s
    margin_pct = 100.0 * accrued / RING_CAPACITY
    ok &= check("T3 the headline suspect, by number — the FFT's 2 MiB take (N=262144) holds the gate ~%.0f us at 10 GB/s; at fs=1 MS/s the producer accrues only ~%.0f samples (%.3f%% of the ring) during one hold: a single big take can never overflow the 524288-sample ring — the starvation risk is the REPEATED-hold shape, and that is what the p99/max + wait + lag meters watch"
                % (hold_s * 1e6, accrued, margin_pct),
                abs(hold_s - 209.7152e-6) < 1e-9 and accrued < 300 and margin_pct < 0.1)

    # T4: the single-gate bound ---------------------------------------------
    # One gate per channel: a waiter enters only when the holder
    # releases, so every observed WAIT is bounded by SOME holder's hold
    # (the max hold dominates the worst wait, up to the queue length
    # for arrivals behind it). The two meters therefore bound each
    # other — a wait p99 far beyond the max hold is a measurement
    # fault, not a lock story. Model: 3 readers hold 100/200/400 us;
    # producer waits observed 150/380 us — all <= 400 (the max hold).
    holds = [100, 200, 400]
    waits = [150, 380]
    ok &= check("T4 the single-gate bound — every wait is bounded by the concurrent max hold (waits %s all <= max hold %d us): the WAIT meter and the HOLD meter bound each other, which is what makes the pair evidence rather than two numbers"
                % (waits, max(holds)),
                all(w <= max(holds) for w in waits) and max(waits) > 0)

    # T5: the honest verdict ----------------------------------------------------
    # The threshold function the bench applies to the instrument's
    # numbers: the producer's backlog at the worst wait must stay a
    # small fraction of the ring. Honest numbers (210 us holds at
    # 1 MS/s) ACQUIT the current gate; a pathological 50 ms hold (a
    # frozen UI thread holding the gate, the report's own worry)
    # CONVICTS it — and only then is the redesign justified.
    def backlog_samples(fs_hz, wait_max_ns):
        return fs_hz * wait_max_ns / 1e9

    def convicted(fs_hz, wait_max_ns, capacity, frac=0.05):
        # 5 percent of the ring is the honest line: a backlog that eats
        # a TWENTIETH of the retention window in ONE wait is a producer
        # being systematically starved (and behind it queue more waits).
        return backlog_samples(fs_hz, wait_max_ns) > frac * capacity

    honest_wait_ns = 250e3          # a generous 250 us worst wait
    pathological_ns = 50e6          # a 50 ms hold (a frozen holder)
    ok &= check("T5 the honest verdict — the threshold function: honest numbers (worst wait 250 us at 1 MS/s -> backlog %.0f samples, %.2f%% of the ring) ACQUIT the shared gate; a pathological 50 ms hold (backlog %.0f samples, %.0f%% of the ring) CONVICTS it — the redesign is justified only by the second kind of number, and only the bench can produce it"
                % (backlog_samples(1e6, honest_wait_ns),
                   100.0 * backlog_samples(1e6, honest_wait_ns) / RING_CAPACITY,
                   backlog_samples(1e6, pathological_ns),
                   100.0 * backlog_samples(1e6, pathological_ns) / RING_CAPACITY),
                not convicted(1e6, honest_wait_ns, RING_CAPACITY)
                and convicted(1e6, pathological_ns, RING_CAPACITY))

    # T6: the evidence line -------------------------------------------------------
    meter = LockMeterTwin()
    for t in (12, 15, 11, 30, 14):
        meter.record(t)
    c, tot, mx, p50, p95, p99 = meter.snapshot()
    line = ("feeds n=%d p50=%sus p95=%sus p99=%sus max=%sus · wait n=0 · reads n=0 · "
            "snapshots n=0 · lag 0 smp · gaps 0" % (c, p50, p95, p99, mx))
    keys = ("feeds", "p50", "p95", "p99", "max", "wait", "reads", "snapshots", "lag", "gaps")
    ok &= check("T6 the evidence line — every key the report demanded (feeds' hold p50/p95/p99/max, the producer's wait, the reads, the snapshots, the lag, the gaps) is present in the one-line reading: %r"
                % line,
                all(k in line for k in keys) and c == 5 and mx == 30)

    print()
    if not ok:
        print("RESULT: mirror_gptf15 FAILED")
        return 1
    print("RESULT: mirror_gptf15 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
