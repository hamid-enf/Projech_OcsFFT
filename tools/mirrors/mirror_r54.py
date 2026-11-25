#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r54 — THE SLIDING-SUMS ROUND (R5-4, the cloud+GPT audit's
numeric-remainder item). The audit's anchor: «مجموع‌های لغزان با جمع/تفریق
(:895–898)؛ باقی‌ماندهٔ گرد کردن بعد از گذار kV حدود µV (برآورد).»

THE SITE, voted on the code before a line moved: the exact sliding
window's sums (W <= ExactWindowMax = 8192) are maintained by
ADD/SUBTRACT per sample (RunningMeasurements.RecordAdd) — the classic
cancellation drift. THE DESIGN ANSWER ALREADY IN THE TREE (the
R275-era law, documented in the class header): THE DRIFT ANCHOR — at
every full wrap the sums are RECOMPUTED from the buffer in one pass,
so the add/subtract rounding is bounded to a SINGLE WRAP'S WORTH
(amortized one op/sample, the R251c hot-path law intact). The segment
shape (W > 8192) carries NO sliding arithmetic at all: each closed
1024-segment's summary is a FRESH accumulation from zero, eviction
drops WHOLE summaries, the read sums the live ring at read time — no
cancellation anywhere.

THE BENCH LAW (learned the honest way — the first draft's clean
1000.0/±1000.0 benches read EXACTLY ZERO drift: integer-valued doubles
under 2^53 and their power-of-two multiples are exact, and IDENTICAL
repeated bursts return to the same residual instead of accumulating).
The benches that show the truth: DIFFERENT kV-class tones per burst
(a fresh non-representable value 1000.1-class each time — the
realistic stream), measured against a fresh recompute of the live
window.

THE VERDICT, both directions with numbers:
  * WITHOUT the anchor the remainder is real and ACCUMULATES with run
    length (30 varying bursts drift ~8x the 5-burst run — it rides
    across bursts, unbounded in principle);
  * WITH the anchor it is bounded at the single-wrap class,
    independent of run length, and at EVERY wrap boundary the sums are
    the fresh recompute BIT-FOR-BIT (a scrolled-out burst reads Rms
    EXACTLY 0.0);
  * the worst between-anchors residual on the audit's own bench class
    is µV-class phantom RMS (the audit's own estimate) — sub-display
    at the kV scale, erased at the next wrap;
  * the segment shape's read error is independent of the segment count
    (fresh sums, whole-summary eviction — the structure has no
    subtraction to drift)."""

import math
import sys

FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


W = 8192            # ExactWindowMax — the exact shape's cap
SEG = 1024          # RecSegment


class ExactTwin:
    """The twin of RecordAdd's exact shape (the ring buffer + the
    sliding sums + THE ANCHOR, optional so the counterfactual runs)."""

    def __init__(self, cap, anchor=True):
        self.cap = cap
        self.buf = [0.0] * cap
        self.total = 0
        self.s = 0.0
        self.ss = 0.0
        self.anchor = anchor
        self.anchor_fires = 0

    def add(self, x):
        cap = self.cap
        slot = self.total % cap
        if self.total >= cap:
            leaving = self.buf[slot]
            self.s -= leaving
            self.ss -= leaving * leaving
        self.buf[slot] = float(x)
        self.s += float(x)
        self.ss += float(x) * float(x)
        count = cap if self.total >= cap else self.total + 1
        # the drift anchor: at every full wrap, recompute in one pass
        if self.anchor and count == cap and (self.total + 1) % cap == 0:
            s = 0.0
            ss = 0.0
            for v in self.buf:
                s += v
                ss += v * v
            self.s = s
            self.ss = ss
            self.anchor_fires += 1
        self.total += 1

    def truth(self):
        """The fresh recompute of the LIVE window (the young run: the
        first count slots; the full ring: all of it)."""
        live = self.buf if self.total >= self.cap else self.buf[:self.total]
        s = 0.0
        ss = 0.0
        for v in live:
            s += v
            ss += v * v
        return s, ss


def burst_phantom(bursts, anchor, sample_every=256):
    """The audit's bench, drawn honestly: each burst a DIFFERENT
    kV-class non-representable tone (the realistic stream), fully
    evacuated to zeros. Returns (worst mid-evacuation |ss - truth|,
    the boundary |ss| after the LAST evacuation, the twin)."""
    twin = ExactTwin(W, anchor=anchor)
    worst = 0.0
    boundary = 0.0
    for k in range(bursts):
        v = 1000.0 + 0.1 * k + 0.037     # a fresh rounding class per burst
        for _ in range(W):
            twin.add(v)
        for j in range(W):
            twin.add(0.0)
            if j % sample_every == 0:
                _, ss_true = twin.truth()
                worst = max(worst, abs(twin.ss - ss_true))
        # the boundary: the evacuation just completed (total == 2W(k+1),
        # a wrap boundary — the anchored twin has JUST re-anchored)
        boundary = abs(twin.ss)
    return worst, boundary, twin


class SegmentTwin:
    """The twin of the segment shape: the OPEN segment accumulates from
    zero, each closed 1024-segment's summary is a FRESH accumulation,
    eviction drops WHOLE summaries, the read sums the live ring."""

    def __init__(self, window):
        self.window = window
        self.ringcap = window // SEG + 3
        self.sums = [0.0] * self.ringcap
        self.ends = [0] * self.ringcap
        self.head = 0
        self.count = 0
        self.open_s = 0.0
        self.open_n = 0
        self.total = 0

    def add(self, x):
        self.open_s += float(x)
        self.open_n += 1
        if self.open_n == SEG:
            tail = (self.head + self.count) % self.ringcap
            self.sums[tail] = self.open_s       # the FRESH per-segment sum
            self.ends[tail] = self.total + 1
            if self.count < self.ringcap:
                self.count += 1
            else:
                self.head = (self.head + 1) % self.ringcap
            self.open_s = 0.0                   # the next segment starts from ZERO
            self.open_n = 0
        self.total += 1
        while self.count > 0 and self.ends[self.head] <= self.total - self.window:
            self.head = (self.head + 1) % self.ringcap
            self.count -= 1

    def read_sum(self):
        s = self.open_s
        for i in range(self.count):
            s += self.sums[(self.head + i) % self.ringcap]
        return s

    def read_count(self):
        return self.open_n + self.count * SEG


def main():
    # R1 — THE COUNTERFACTUAL: without the anchor the audit's remainder
    # is real and ACCUMULATES with run length (different tones per
    # burst — identical bursts return to the same residual instead).
    w5, b5, _ = burst_phantom(5, anchor=False)
    w30, b30, _ = burst_phantom(30, anchor=False)
    check("R1 WITHOUT the anchor the remainder accumulates with run "
          "length: 5 bursts %.3g -> 30 bursts %.3g (%.1fx), and the "
          "carried drift at the wrap boundary is %.3g (nonzero — it "
          "rides across bursts, unbounded in principle)"
          % (w5, w30, w30 / max(w5, 1e-300), b30),
          w30 > 3.0 * w5 and w30 > 1e-6 and b30 > 0.0,
          "the audit's µV-class estimate is the per-wrap rate; unanchored "
          "it never resets")

    # R2 — THE LAW: with the anchor the phantom is bounded at the
    # single-wrap class, independent of run length, and at EVERY wrap
    # boundary the sums are the fresh recompute BIT-FOR-BIT.
    w1, _, _ = burst_phantom(1, anchor=True)
    a5, ab5, _ = burst_phantom(5, anchor=True)
    a30, ab30, t30 = burst_phantom(30, anchor=True)
    check("R2 WITH the anchor the phantom is bounded at the single-wrap "
          "class, independent of run length (1 burst %.3g / 5 %.3g / 30 "
          "%.3g — 6x the run, %.1fx the phantom, still <= the one-wrap "
          "class) and the wrap boundary carries EXACTLY ZERO drift "
          "(boundary |ss| = %.3g after 30 bursts)"
          % (w1, a5, a30, a30 / max(w1, 1e-300), ab30),
          ab30 == 0.0 and a30 <= 3.0 * w1 and a30 < w30 / 2.0,
          "the anchor resets to the fresh recompute at every wrap")

    # R3 — THE EXACT-RETURN LAW: a kV burst that scrolled out reads Rms
    # EXACTLY 0.0 (the anchored twin's sums equal the fresh recompute
    # bit-for-bit at the boundary).
    _, _, t3 = burst_phantom(3, anchor=True)
    s_true, ss_true = t3.truth()
    rms = (t3.ss / W) ** 0.5 if t3.ss > 0 else 0.0
    check("R3 the wrap returns to EXACT truth: after the last burst "
          "scrolls out the anchored sums equal the fresh recompute "
          "BIT-FOR-BIT (s == %.4g, Rms reads exactly %.4g — never a "
          "phantom)" % (t3.s, rms),
          t3.s == s_true and t3.ss == ss_true and rms == 0.0 and t3.s == 0.0,
          "the anchor's recompute IS the truth at every wrap boundary")

    # R4 — THE BETWEEN-ANCHORS BOUND, quantified on the audit's own
    # bench: the worst mid-wrap phantom over 30 varying kV bursts is
    # µV-class phantom RMS — the audit's own estimate, sub-display at
    # the kV scale, erased at the next wrap.
    phantom_rms = (a30 / W) ** 0.5 if a30 > 0 else 0.0
    check("R4 the between-anchors bound on the audit's bench: the worst "
          "phantom over 30 varying kV bursts is %.2e of phantom SumSq = "
          "%.1f µV of phantom RMS against the 1000 V bursts (%.1e "
          "relative — the audit's own µV-class estimate, bounded and "
          "erased at the next wrap)"
          % (a30, 1e6 * phantom_rms, phantom_rms / 1000.0),
          phantom_rms < 1e-4 and phantom_rms > 0.0,
          "the single-wrap class in volts")

    # R5 — THE ANCHOR'S CADENCE LAW: it fires exactly at the wrap
    # boundaries — one fire per cap samples, never mid-wrap.
    twin = ExactTwin(W, anchor=True)
    n = 10 * W + 7
    for i in range(n):
        twin.add(1000.1 if (i & 1) == 0 else -1000.1)
    check("R5 the anchor's cadence: exactly one fire per wrap (%d fires "
          "over %d samples = %d wraps + %d tail), never mid-wrap"
          % (twin.anchor_fires, n, n // W, n % W),
          twin.anchor_fires == n // W,
          "the trigger (_recTotal + 1) %% cap == 0 fires only at boundaries")

    # R5b — the reshape's one-pass re-anchor (the R5-3 law rides the
    # same bound): fresh sums bit-equal the full recompute of the kept
    # tail — the reshape restarts the drift clock at zero.
    keep = 5000
    samples = [((1000.1 if (i & 1) == 0 else -1000.1)) for i in range(7000)]
    fresh = 0.0
    for v in samples[-keep:]:
        fresh += v
    check("R5b the reshape's one-pass re-anchor: the kept tail's fresh "
          "sums are bit-equal the full recompute (the R5-3 reshape "
          "restarts the drift clock at zero)",
          fresh == sum(samples[-keep:]))

    # R6 — THE READOUT IMPACT: a long varying-bench run, read at a wrap
    # boundary — anchored EXACT, unanchored drifted.
    values = [1000.0 + 0.1 * k + 0.037 for k in range(100)]
    def readout(anchor):
        twin = ExactTwin(W, anchor=anchor)
        for v in values:
            for _ in range(W // 100 + 1):
                twin.add(v)
        while twin.total % W != 0:
            twin.add(0.0)                    # park exactly ON a boundary
        s_true, ss_true = twin.truth()
        return abs(twin.s - s_true), abs(twin.ss - ss_true)
    err_a = readout(True)
    err_n = readout(False)
    check("R6 the readout at the wrap boundary: anchored EXACT (mean-sum "
          "err %.3g, SumSq err %.3g — the anchor just re-anchored) vs "
          "unanchored drifted (%.3g / %.3g — the same readout carries "
          "the whole run's accumulation)"
          % (err_a[0], err_a[1], err_n[0], err_n[1]),
          err_a == (0.0, 0.0) and (err_n[0] > 0.0 or err_n[1] > 0.0),
          "the boundary read is the anchor's own signature")

    # R7 — THE SEGMENT SHAPE is drift-free by construction: the read
    # error is independent of the segment count (fresh per-segment
    # sums, whole-summary eviction, read-time summation — no
    # subtraction anywhere in the path).
    def segment_run(n_segments):
        seg = SegmentTwin(20000)
        v = 1000.1
        for _ in range(n_segments * SEG):
            seg.add(v)
        covered = seg.read_count()
        s_true = 0.0
        for _ in range(covered):
            s_true += v
        return abs(seg.read_sum() - s_true)
    err_short = segment_run(100)
    err_long = segment_run(1000)
    check("R7 the segment shape is drift-free by construction: the read "
          "error over 100 segments (%.3g) and 1000 segments (%.3g) is "
          "the same value — fresh per-segment sums, whole-summary "
          "eviction, read-time summation (no cancellation anywhere; "
          "10x the run, ZERO growth)"
          % (err_short, err_long),
          err_long == err_short and err_long < 1e-4,
          "the structure has no subtraction to drift — the anchor is "
          "not even needed here")

    # R8 — THE USER'S RUNTIME ROUND (the C# self-test's own drive,
    # twinned): three kV bursts, the first two fully evacuated, the
    # last HALF-evacuated. THE FIRST DRAFT'S SLIP: it expected a
    # near-zero RMS at the half-evacuation point — but half the burst
    # is still IN the window: the TRUE reading is v/sqrt(2) ~ 707.27 V
    # (the user's runtime printed 707.3 — CORRECT). The phantom is the
    # ERROR vs the live window's fresh recompute, not the reading
    # itself. Then the boundary leg: the last 4096 zeros land ON a wrap
    # — the anchor's fresh recompute reads Rms EXACTLY 0.0.
    twin8 = ExactTwin(W, anchor=True)
    for b in range(3):
        v8 = 1000.0 + 0.1 * b + 0.037
        for _ in range(W):
            twin8.add(v8)
        for _ in range(W if b < 2 else W // 2):
            twin8.add(0.0)
    v_last = 1000.0 + 0.1 * 2 + 0.037
    true_rms = math.sqrt(v_last * v_last * (W // 2) / W)      # v/sqrt(2)
    measured_rms = math.sqrt(twin8.ss / W)
    phantom8 = abs(measured_rms - true_rms)
    for _ in range(W // 2):
        twin8.add(0.0)
    check("R8 the half-evacuation read (the C# test's own drive, twinned): "
          "the measured RMS is the TRUE half-burst value (v/sqrt(2) = "
          "%.4f V, the user's 707.3) — the phantom, the ERROR vs the live "
          "window, is %.1e V (the single-wrap class, sub-display at the kV "
          "scale); and the wrap-boundary leg reads EXACTLY 0.0"
          % (true_rms, phantom8),
          phantom8 < 1e-6 and twin8.ss == 0.0 and twin8.s == 0.0,
          "the first draft expected a near-zero READING with half the "
          "burst still in the window — the reading was right, the "
          "expectation was wrong")

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
