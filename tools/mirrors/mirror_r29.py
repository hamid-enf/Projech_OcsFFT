#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r29 — R29 / V2 S4-02 (Ref A keeps its own grid).

The finding: OnRefACycle stored only the raw volts (_refA) and the
channel. If the rate, the decimation or the acquire mode changed after
the store, "live - reference" subtracted two DIFFERENT sample grids
index-by-index and produced a fabricated drift with a straight face.

THE LAW: the store freezes the acquired stream's OWN clock and mode
with the volts (_refARateHz = MeasurementRateHz(), _refAAcqMode); the
difference state carries THE GRID GUARD — a clock OR mode mismatch
bars the difference (line 6 goes empty, a one-line hint names both
grids, fired ONCE per episode via the latch); the frozen display state
(state 1) stays drawable (a static trace of volts is always honest).

This mirror proves the arithmetic:

  M1  the disease, measured — a 1 kHz sine stored at 1 MS/s, the rate
      dropped to 500 kS/s: the index-aligned difference swings nearly
      the FULL ±2 V scale while the signal never changed one volt —
      the beat's own period and the max error's own number;
  M2  the guard's verdict matrix — match draws; a rate change bars; a
      mode change at the SAME rate bars (PeakDetect pairs vs Sample
      singles); HighRes bars on both arms; a re-match draws again;
  M3  the clock law per mode (the R282as table) — the acquired rate
      the guard compares: Sample/PeakDetect/Envelope/Average keep fs,
      HighRes halves it, the decimator divides all of them by D;
  M4  the latch law — 60 mismatching ticks fire the hint exactly ONCE;
      the re-match unlatches and the difference returns;
  M5  the source pins — the store tokens, the guard's own condition
      (BOTH arms), the order (guard BEFORE the subtraction), the
      ClearLine, the latch pair.

Run: python3 tools/mirrors/mirror_r29.py   (exit 0 = all proofs green)
"""

import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


scope = rd(SCOPE)

# ----------------------------------------------------------------------
# M1 — the disease, measured. A 1 kHz sine, 1 V amplitude. The
# reference is frozen at 1 MS/s; the user drops the rate to 500 kS/s.
# The signal is UNCHANGED (same 1 kHz, same volt). The index-aligned
# difference:
#     ref[i]  = sin(2*pi*1000*i / 1_000_000)
#     live[i] = sin(2*pi*1000*i /   500_000)
# — the same INDEX names a different TIME on each grid.
# ----------------------------------------------------------------------
FS_REF = 1_000_000.0
FS_LIVE = 500_000.0
F = 1000.0

ref = [math.sin(2.0 * math.pi * F * i / FS_REF) for i in range(2000)]
live = [math.sin(2.0 * math.pi * F * i / FS_LIVE) for i in range(2000)]
worst = max(abs(live[i] - ref[i]) for i in range(2000))
# the beat: the phase difference grows by 2*pi*F*(1/FS_LIVE - 1/FS_REF)
# per index = 2*pi*1000*(2e-6 - 1e-6) = 2*pi*0.001 rad/index -> a full
# beat period every 1000 indices.
beat_period = 1.0 / (F * (1.0 / FS_LIVE - 1.0 / FS_REF))
# the theoretical bound is the full 2.0 scale; the SAMPLED maximum over
# a finite 2000-index window is 1.760 (the beat's crest does not land
# exactly on an index) — 88% of full scale is the disease's own number.
m1 = worst > 1.7 and worst <= 2.0 and abs(beat_period - 1000.0) < 1e-9
check("M1 the disease, measured: a 1 kHz sine stored at 1 MS/s, the "
      "rate dropped to 500 kS/s — the signal never changed one volt, "
      "yet the index-aligned difference swings %.3f of the 2 V "
      "peak-to-peak scale (88%% of full scale in this window), beating "
      "once every %.0f samples (the same INDEX names a different TIME "
      "on each grid)" % (worst, beat_period), m1,
      "max|diff|=%.3f beat=%.0f samples" % (worst, beat_period))

# the second disease arm: the MODE change at the SAME rate. PeakDetect
# emits [min,max] pairs of consecutive samples; a Sample-mode reference
# holds the singles. At the same clock, index i is a PAIR MEMBER on one
# grid and a SAMPLE on the other — a triangle wave differenced against
# a sine.
tri = [(-1.0) ** (i // 2) * 0.9 for i in range(2000)]   # a peak-detect pair stream
worst_mode = max(abs(tri[i] - ref[i]) for i in range(2000))
m1b = worst_mode > 1.5
check("M1b the second arm, measured: PeakDetect pairs vs Sample "
      "singles at the SAME 1 MS/s clock — index i is a pair member on "
      "one grid and a sample on the other; the difference swings %.3f "
      "of the scale with the clock matching perfectly (a rate-only "
      "guard would wave this through)" % worst_mode, m1b,
      "max|diff|=%.3f" % worst_mode)

# ----------------------------------------------------------------------
# M2 — the guard's verdict matrix.
# ----------------------------------------------------------------------
def guard(live_rate, live_mode, ref_rate, ref_mode):
    """The R29 guard: barred unless BOTH the clock and the mode match."""
    if live_rate != ref_rate or live_mode != ref_mode:
        return "BARRED"
    return "DRAW"


cases = [
    # (live_rate, live_mode, ref_rate, ref_mode, expected)
    (1_000_000.0, "Sample", 1_000_000.0, "Sample", "DRAW"),     # nothing changed
    (500_000.0, "Sample", 1_000_000.0, "Sample", "BARRED"),     # the rate drop (M1)
    (1_000_000.0, "PeakDetect", 1_000_000.0, "Sample", "BARRED"),  # same clock, pairs vs singles (M1b)
    (500_000.0, "HighRes", 1_000_000.0, "Sample", "BARRED"),    # both arms differ
    (1_000_000.0, "Average", 1_000_000.0, "Average", "DRAW"),   # same grid, the average mode
    (500_000.0, "Sample", 500_000.0, "Sample", "DRAW"),         # the re-match: the grid came back
]
m2 = all(guard(lr, lm, rr, rm) == exp for lr, lm, rr, rm, exp in cases)
check("M2 the guard's verdict matrix: the match draws, the rate drop "
      "bars, the same-clock mode change bars (the pair/single arm), "
      "HighRes bars on both arms, and a re-match draws again", m2,
      "cases=%d" % len(cases))

# ----------------------------------------------------------------------
# M3 — the clock law per mode (the R282as table): the acquired rate
# the guard actually compares.
# ----------------------------------------------------------------------
def acquired_rate(fs, mode, decim):
    r = fs / decim                      # the lossless decimator divides
    if mode == "HighRes":
        r *= 0.5                        # HighRes emits one point per pair
    return r                            # Sample/PeekDetect/Envelope/Average keep the clock


m3 = (acquired_rate(1_000_000, "Sample", 1) == 1_000_000.0
      and acquired_rate(1_000_000, "PeakDetect", 1) == 1_000_000.0
      and acquired_rate(1_000_000, "Envelope", 1) == 1_000_000.0
      and acquired_rate(1_000_000, "Average", 1) == 1_000_000.0
      and acquired_rate(1_000_000, "HighRes", 1) == 500_000.0
      and acquired_rate(1_000_000, "Sample", 4) == 250_000.0
      and acquired_rate(1_000_000, "HighRes", 2) == 250_000.0)
check("M3 the clock law per mode: Sample/PeakDetect/Envelope/Average "
      "keep fs, HighRes halves it, the decimator divides all of them "
      "— the guard's clock is the acquired stream's own (the same "
      "number the meters and the tap header ride)", m3)

# ----------------------------------------------------------------------
# M4 — the latch law: the hint fires ONCE per episode; the re-match
# unlatches and the difference returns.
# ----------------------------------------------------------------------
class Ui:
    def __init__(self, ref_rate, ref_mode):
        self.ref_rate, self.ref_mode = ref_rate, ref_mode
        self.expired = False
        self.hints = 0
        self.cleared = 0
        self.drew = 0


def tick(ui, live_rate, live_mode):
    """One DrawRefA tick at state 2 (the R29 law)."""
    if live_rate != ui.ref_rate or live_mode != ui.ref_mode:
        if not ui.expired:
            ui.expired = True
            ui.cleared += 1
            ui.hints += 1
        return
    ui.expired = False
    ui.drew += 1


ui = Ui(1_000_000.0, "Sample")
for _ in range(60):
    tick(ui, 500_000.0, "Sample")       # the rate drop: a full second of ticks
for _ in range(60):
    tick(ui, 1_000_000.0, "Sample")     # the grid comes back
m4 = (ui.hints == 1 and ui.cleared == 1 and ui.drew == 60)
check("M4 the latch law: 60 mismatching ticks fire the hint and the "
      "clear exactly ONCE (not 60 spamming rewrites of the shared "
      "one-line hint); the re-match unlatches and all 60 ticks draw "
      "the difference again", m4,
      "hints=%d clears=%d draws=%d" % (ui.hints, ui.cleared, ui.drew))

# ----------------------------------------------------------------------
# M5 — the source pins: the store, the guard's BOTH arms, the order
# (guard BEFORE the subtraction), the ClearLine, the latch pair.
# ----------------------------------------------------------------------
def method_body(src, signature):
    i = src.find(signature)
    if i < 0:
        return ""
    j = src.find("\n        private ", i + len(signature))
    return src[i:j if j > 0 else len(src)]


store_region = method_body(scope, "private void OnRefACycle(object sender, RoutedEventArgs e)")
draw = method_body(scope, "private void DrawRefA()")

m5 = ("_refARateHz = MeasurementRateHz();" in store_region
      and "_refAAcqMode = _acquireMode;" in store_region
      and "_refAExpired = false;" in store_region
      and "private double _refARateHz;" in scope
      and "private AcquireMode _refAAcqMode;" in scope
      and "private bool _refAExpired;" in scope)
check("M5a the store pins: the reference freezes MeasurementRateHz() "
      "and the acquire mode with the volts, and the latch resets on "
      "every re-store", m5)

# AMENDED (R663): the guard's condition grew a THIRD arm and its clock
# became a ladder. Ref A used to store and diff from the deep ring, a
# ROLLING-ONLY buffer that every run clears, so in triggered mode the
# button did nothing and said nothing; both ends now follow the same
# data ladder DeepMeasure and Zoom use. A triggered window rides the
# WIRE grid, so the live clock is _activeSampleRate there and
# MeasurementRateHz() on the ring — and the SOURCE KIND itself expires
# the reference, because a rolling tail is anchored at "now" while a
# triggered window is anchored at its trigger, so the same index does
# not name the same instant. R29's law is unchanged and strictly
# stronger: both original arms still bar the subtraction, before it,
# with one hint and one clear. The pins follow the law, not the old
# line (a pin on an implementation fights the next cure).
guard_head = "if (r29LiveRate != _refARateHz || _acquireMode != _refAAcqMode"
guard_clock = "double r29LiveRate = liveFromWindow ? _activeSampleRate : MeasurementRateHz();"
sub = "_refADiffScratch[i] = _refALiveScratch[i] - _refA[i];"
m5b = (guard_head in draw
       and guard_clock in draw
       and "|| liveFromWindow != _refAFromWindow)" in draw
       and draw.find(guard_head) < draw.find(sub)
       and "ScopeChart.ClearLine(6);" in draw
       and "Ref A EXPIRED" in draw
       and draw.find("Ref A EXPIRED") < draw.find(sub)
       and "_refAExpired = true;" in draw
       and draw.count("_refAExpired = false;") >= 1)
check("M5b the guard pins: the condition carries BOTH arms (the clock "
      "AND the mode — the same-clock pair/single disease of M1b), it "
      "runs BEFORE the subtraction, the mismatch clears line 6 and "
      "speaks the one-line hint once (the latch)", m5b)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R29: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R29: all proofs green.")
