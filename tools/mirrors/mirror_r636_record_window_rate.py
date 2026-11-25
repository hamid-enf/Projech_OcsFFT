#!/usr/bin/env python3
# =====================================================================
# R636 - C15 / BUG-015: the meter is acquitted, and its last door shut.
#
# THE REPORT (docs/BUG_HUNT_R252.md:66): as a rolling run ages, RMS and
# mean creep DOWN by a relative ~1e-4 while Vpp, frequency and duty sit
# still. The report reasoned that since-start accumulators are plain
# sum/count and therefore "mathematically frozen on a stationary
# signal", so the drift had to be arithmetic. Both halves of that
# sentence are tested here, and both are wrong in an instructive way.
#
# FIRST: THE ARITHMETIC IS INNOCENT, BY TEN ORDERS OF MAGNITUDE. A port
# of the shipped accumulator (L11) drifts ~1e-14 relative. The standard
# bounds agree: naive double summation needs N*eps to reach 1e-4, so
# N ~ 9e11 - 115 days at 100 kS/s - and even the absolute worst case
# after an 8-hour run falls 313x short. The sliding window (L12) carries
# R275's wrap re-anchor, and the segment shape (L13) accumulates each
# segment from zero, so neither grows an unbounded add/subtract error.
# The non-finite guard (L10) advances neither sum nor count, so there is
# no count/sum asymmetry to drift the mean down either.
#
# SECOND, AND THE ACTUAL ROOT: "VPP STEADY" NEVER EXONERATED THE SOURCE.
# Under the since-run-start law, Vpp is not an average - it is a LATCH.
# min/max only ever widen, so once the early peaks are recorded, Vpp can
# never come back down, no matter what the signal does. Mean and RMS are
# averages and DO follow. So a source drooping ~1e-4 - the magnitude of
# an ADC reference warming up, 10-50 ppm/degC over a ten-degree warm-up -
# produces EXACTLY the reported triple: sagging RMS, sagging mean, frozen
# Vpp. L14 reproduces it from a drooping source and shows the windowed
# law moves all three together. The "contradiction" that sent this hunt
# at the arithmetic was manufactured by the meter's own asymmetry.
#
# THIRD: THE DOOR THAT WAS STILL OPEN. R275 closed the rolling face by
# giving the record a window, but StartRolling derived it as
#     _activeSampleRate > 0 ? ceil(rate * win) : 0
# and window 0 is not "I don't know the grid" - it IS the since-run-start
# law. Thirty-seven lines above, the same guard substitutes
# SelectedSampleRate(); the timebase requeue SKIPS instead. One question,
# three sites, and only this one answered by swapping the law. R636 gives
# it the same safe rate (L1-L5), and a zero arriving at ApplyRecordWindow
# - a rolling-only entry point (L7) - now says so out loud (L6).
# =====================================================================
import io
import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()
MEAS = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                            "Signals", "RunningMeasurements.cs"),
               encoding="utf-8-sig").read()

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


# ---------------------------------------------------------------------
# brace-walking, never a regex over a body
# ---------------------------------------------------------------------
SIG = re.compile(r"^        (?:private|public|internal|protected)[^\n;{]*\("
                 r"[^\n]*\)[^\n;]*$", re.M)


def body_at(src, idx):
    """Walk the braces of the block whose signature starts at idx."""
    open_at = src.index("{", idx)
    depth = 0
    for j in range(open_at, len(src)):
        if src[j] == "{":
            depth += 1
        elif src[j] == "}":
            depth -= 1
            if depth == 0:
                return src[open_at:j + 1]
    raise AssertionError("unbalanced braces from %d" % idx)


def method(src, needle):
    """The body of the first method whose signature contains needle."""
    for m in SIG.finditer(src):
        if needle in m.group(0):
            return body_at(src, m.end())
    raise AssertionError("no method signature containing %r" % needle)


def enclosing(src, idx):
    """Name of the method containing idx (nearest signature above)."""
    best = None
    for m in SIG.finditer(src):
        if m.start() > idx:
            break
        best = m.group(0)
    if best is None:
        return "<none>"
    name = re.search(r"([A-Za-z_][A-Za-z0-9_]*)\s*\(", best)
    return name.group(1) if name else best.strip()


start_rolling = method(SCOPE, "void StartRolling()")
apply_window = method(SCOPE, "void ApplyRecordWindow(")
selected_rate = method(SCOPE, "double SelectedSampleRate()")

print("=" * 70)
print("R636 - C15/BUG-015: the meter acquitted, the last rolling door shut")
print("=" * 70)

print("\n-- 1. one question, three sites, now all three answer safely --")
check("L1 StartRolling derives the record window from a RATE that falls "
      "back to SelectedSampleRate()",
      "double recRate = _activeSampleRate > 0 ? _activeSampleRate "
      ": SelectedSampleRate();" in start_rolling
      and "(long)Math.Ceiling(recRate * _rollingWindowSeconds)"
      in start_rolling,
      "")

win_assign = [ln for ln in start_rolling.splitlines()
              if "recWindowSamples" in ln and "=" in ln
              and "ApplyRecordWindow" not in ln]
check("L2 no branch of that derivation can still yield 0 - the old "
      "`: 0` fallback is gone",
      len(win_assign) == 1
      and not re.search(r":\s*0\s*;", "\n".join(win_assign))
      and "? (long)Math.Ceiling(_activeSampleRate" not in start_rolling,
      "assignment: %s" % (win_assign[0].strip() if win_assign else "<none>"))

check("L3 and the fallback is genuinely safe - SelectedSampleRate() "
      "itself can never return 0",
      "_rateHz > 0" in selected_rate
      and re.search(r"_rateHz\s*>\s*0\s*\?\s*_rateHz\s*:\s*[1-9]",
                    selected_rate) is not None,
      selected_rate.strip().splitlines()[1].strip())

check("L4 the timebase-settled requeue still SKIPS rather than "
      "substitute a window",
      "if (_activeSampleRate > 0 && _measurements != null)" in SCOPE
      and "_recordWindowPending = (long)Math.Ceiling(_activeSampleRate "
          "* _rollingWindowSeconds);" in SCOPE,
      "")

check("L5 StartRolling still applies the window it derived",
      "ApplyRecordWindow(recWindowSamples, _rollingWindowSeconds);"
      in start_rolling,
      "")

print("\n-- 2. a zero is now audible, and it is rolling-only --")
check("L6 ApplyRecordWindow announces a zero window as the law change "
      "it is",
      "if (windowSamples <= 0)" in apply_window
      and "SINCE-RUN-START law" in apply_window
      and "Log.Info(" in apply_window,
      "")

callers = sorted(set(
    enclosing(SCOPE, m.start())
    for m in re.finditer(r"ApplyRecordWindow\(", SCOPE)
    if "private void ApplyRecordWindow(" not in
    SCOPE[max(0, m.start() - 20):m.start() + 20]))
check("L7 every caller is a ROLLING path - triggered never arrives here",
      "StartTriggered" not in callers and len(callers) >= 1,
      "callers: " + ", ".join(callers))

check("L8 triggered keeps window 0 the honest way - by never setting "
      "one at all",
      "SetRecordWindow" not in method(SCOPE, "void StartTriggered(")
      and "ApplyRecordWindow" not in method(SCOPE, "void StartTriggered("),
      "")

print("\n-- 3. the arithmetic, re-proved rather than trusted --")
add_sample = method(MEAS, "void AddSample(")
check("L9 the since-start accumulation stays symmetric - sum, sumSquares "
      "and count advance together",
      "_sum += sample;" in add_sample
      and "_sumSquares += sample * sample;" in add_sample
      and "_count++;" in add_sample
      and add_sample.index("_sum += sample;")
      < add_sample.index("_count++;"),
      "")

guard = add_sample[:add_sample.index("_sum += sample;")]
check("L10 a non-finite sample advances NEITHER - no count/sum asymmetry "
      "to drift the mean down",
      "double.IsNaN(sample) || double.IsInfinity(sample)" in guard
      and "_nonFinite++;" in guard
      and "return;" in guard[guard.index("_nonFinite++;"):]
      and "_count++" not in guard
      and "_sum +=" not in guard
      and "_sumSquares +=" not in guard,
      "")

rec_add = method(MEAS, "void RecordAdd(")
check("L12 the exact sliding window keeps R275's wrap re-anchor, so the "
      "add/subtract error can never compound",
      "_recOpenSum -= leaving;" in rec_add
      and "(_recTotal + 1) % cap == 0" in rec_add
      and "_recOpenSum = s;" in rec_add,
      "")

seg = rec_add[rec_add.index("the segment shape"):]
check("L13 the segment shape never subtracts an evicted sample - each "
      "segment accumulates from zero",
      "_recOpenSum -=" not in seg and "_recOpenSumSq -=" not in seg
      and "_recOpenSum = 0;" in seg,
      "")


def shipped_accumulator(xs):
    """A port of AddSample's since-start path, in double."""
    s = 0.0
    ss = 0.0
    n = 0
    for x in xs:
        if math.isnan(x) or math.isinf(x):
            continue
        s += x
        ss += x * x
        n += 1
    return s / n, math.sqrt(ss / n)


N = 1000000
FS = 100000.0
sig = [2.5 + math.sin(2.0 * math.pi * 50.0 * i / FS) for i in range(N)]
mean_n, rms_n = shipped_accumulator(sig)
mean_x = math.fsum(sig) / N
rms_x = math.sqrt(math.fsum(v * v for v in sig) / N)
drift = max(abs(mean_n - mean_x) / mean_x, abs(rms_n - rms_x) / rms_x)
check("L11 a port of the shipped accumulator drifts %.2e over a million "
      "samples - the report needs 1e-4" % drift,
      drift < 1e-12,
      "that is %.0f million times too small to be the reported face"
      % (1e-4 / drift / 1e6))

print("\n-- 4. the reported triple, reproduced from a DROOPING SOURCE --")
RUN = 200000
DROOP = 1.0e-4
WIN = 2000
# The droop is MULTIPLICATIVE - a reference or gain sagging scales every
# converted sample - and the signal CROSSES ZERO, which is the ordinary
# bench case (a generator's sine with a modest offset). That crossing is
# what freezes the latch: the positive peak shrinks DOWNWARD and the
# negative peak shrinks UPWARD, so both move INSIDE the envelope already
# recorded and neither can ever widen it again. On a signal that never
# crosses zero the same droop walks min DOWN and the latch grows instead
# - which is why the frozen face appears on AC work and not on a rail.
DC = 0.3
AMP = 1.0
src = [(DC + AMP * math.sin(2.0 * math.pi * 50.0 * i / FS))
       * (1.0 - DROOP * i / RUN) for i in range(RUN)]


def since_start(upto):
    """The pre-R275 law: averaging mean/RMS beside a LATCHING min/max."""
    xs = src[:upto]
    return (max(xs) - min(xs),
            math.fsum(xs) / upto,
            math.sqrt(math.fsum(v * v for v in xs) / upto))


def windowed(upto):
    """The R275 law: every meter describes the same recent window."""
    xs = src[max(0, upto - WIN):upto]
    return (max(xs) - min(xs),
            math.fsum(xs) / len(xs),
            math.sqrt(math.fsum(v * v for v in xs) / len(xs)))


v_e, m_e, r_e = since_start(RUN // 4)
v_l, m_l, r_l = since_start(RUN)
check("L14 under the since-start law a drooping source reads as the "
      "report describes: Vpp FROZEN while mean and RMS sag",
      v_l == v_e and m_l < m_e and r_l < r_e
      and (m_e - m_l) / m_e > 1e-5 and (r_e - r_l) / r_e > 1e-5,
      "Vpp %.12f -> %.12f (identical); mean -%.2e, RMS -%.2e relative"
      % (v_e, v_l, (m_e - m_l) / m_e, (r_e - r_l) / r_e))

w_e = windowed(RUN // 4)
w_l = windowed(RUN)
check("L15 under R275's windowed law all three follow the source "
      "together - the contradiction was the METER's, not the signal's",
      w_l[0] < w_e[0] and w_l[1] < w_e[1] and w_l[2] < w_e[2]
      and (w_e[0] - w_l[0]) / w_e[0] > 1e-5,
      "Vpp -%.2e, mean -%.2e, RMS -%.2e relative - one story, three meters"
      % ((w_e[0] - w_l[0]) / w_e[0], (w_e[1] - w_l[1]) / w_e[1],
         (w_e[2] - w_l[2]) / w_e[2]))

print()
print("=" * 70)
if FAILURES:
    print("mirror_r636_record_window_rate: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r636_record_window_rate: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
