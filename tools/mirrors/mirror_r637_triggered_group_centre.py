#!/usr/bin/env python3
# =====================================================================
# R637 - C05, the triggered half: one law, finally used twice.
#
# On the low-rate dials a captured sample is the MEAN of D raw samples
# but is stamped at the group's FIRST raw sample, so the whole window is
# drawn and measured (D-1)/2 raw samples EARLY. R591 computed that
# offset, R593 measured it on a real trace, R594 built a record to carry
# it, and R634 finally applied it - to the LIVE drain only. The
# TRIGGERED capture was left exactly where it had been for four rounds:
# TriggeredDecimation's own summary says "the x axis of a decimated
# capture must therefore carry DecimationGeometry.
# GroupCenterOffsetSeconds, the SAME law R591 established for rolling.
# There is not a second time-origin law for triggered; there is one law,
# used twice" - while the twin that hardcoded the grid had ZERO
# production callers the whole time it said so (deleted in R642).
#
# WHY IT NEEDED ITS OWN ROUND, AND WHY IT IS ONE OWNER. The triggered x
# origin is written at FOUR places: the Y-T feed and the window range in
# DisplayTriggered, and the slice feed and the range in
# RedrawFrozenRecord (the frozen record IS the same decimated capture,
# redrawn at a new timebase). Four writers of one quantity is the shape
# R635 just finished removing elsewhere, so this round does not add a
# fifth copy of the arithmetic: TriggeredGroupCentreSeconds owns it and
# the four read it, which is also why the trace and its frame can never
# disagree about where the window starts.
#
# MEASURED, NOT ASSERTED. The witnesses R593 and R634 recorded are
# reproduced here to twelve digits from first principles: a 50 Hz sine
# at x4 reads +0.126446201546 at the trigger instant where the naive
# expectation is 0.0, and at the x37 dial the same sine reads
# +0.636237258343. In pure timing terms the pre-fix error climbs toward
# a hard ceiling of half an output sample (0.4933 at x74) and the
# correction drops it below 0.0016 everywhere - a 160x to 8800x
# improvement that IMPROVES with D, because what is left is the boxcar's
# shape, not its position.
#
# ONE REFINEMENT CARRIED OVER FROM R634. The raw rate is DERIVED (output
# rate x span) rather than read from the nominal 3700 Hz board constant,
# so a grid that is not nominal still lands right.
# TriggeredDecimation once carried a one-line twin that assumed that
# constant - the WEAKER form. It stayed unused by production on
# purpose for five rounds, and R642 deleted it rather than keep
# fencing it: no CORRECT caller can want a hardcoded grid.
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
GEO = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Signals", "DecimationGeometry.cs"),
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


def method_from(src, marker):
    """Brace-walk the body that follows marker (multi-line signatures
    included: the body is the first line that is exactly 8 spaces + {)."""
    i = src.index(marker)
    j = src.index("\n        {", i) + 1
    open_at = src.index("{", j)
    depth = 0
    for k in range(open_at, len(src)):
        if src[k] == "{":
            depth += 1
        elif src[k] == "}":
            depth -= 1
            if depth == 0:
                return src[open_at:k + 1]
    raise AssertionError("unbalanced braces after %r" % marker)


owner = method_from(SCOPE, "private double TriggeredGroupCentreSeconds()")
disp = method_from(SCOPE, "private void DisplayTriggered(")
frozen = method_from(SCOPE, "private void RedrawFrozenRecord()")
loaded = method_from(SCOPE, "private void DisplayLoadedCapture()")
lazy = method_from(SCOPE, "private bool ApplyLazyTriggerWindow(")

print("=" * 70)
print("R637 - C05 triggered: the group-centre instant, one owner, four readers")
print("=" * 70)

print("\n-- 1. the owner states the ONE law rather than a second one --")
check("L1 it delegates to DecimationGeometry.GroupCenterOffsetSeconds "
      "instead of re-deriving (D-1)/2",
      "DecimationGeometry.GroupCenterOffsetSeconds(" in owner
      and "/ (2.0 *" not in owner and "/ 2.0" not in owner,
      "")

check("L2 it DERIVES the raw rate (output rate x span), so a non-nominal "
      "grid still lands right - R634's refinement",
      "_activeSampleRate * span" in owner
      and "BoardLowRateGridHz" not in owner,
      "")

check("L3 the span comes from the shared GroupSpan law, with no HighRes "
      "pairing - and the triggered capture really does no reshaping",
      "DecimationGeometry.GroupSpan(_decimFactor, false)" in owner
      and "AcquireMode.HighRes" not in disp
      and "ScopeAcquisition.HighRes(" not in disp,
      "")

print("\n-- 2. every triggered origin reads that owner, and only those --")
yt = [ln for ln in disp.splitlines() if "double t0 = -pre /" in ln]
rng = [ln for ln in disp.splitlines() if "double rangeStart = -preForRange" in ln]
check("L4 DisplayTriggered's Y-T feed carries it",
      len(yt) == 1
      and "TriggeredGroupCentreSeconds()" in disp[disp.index(yt[0]):
                                                 disp.index(yt[0]) + 260],
      yt[0].strip() if yt else "<no Y-T origin found>")

check("L5 DisplayTriggered's window FRAME carries the same one - the "
      "trace and its range cannot disagree",
      len(rng) == 1
      and "TriggeredGroupCentreSeconds()" in disp[disp.index(rng[0]):
                                                  disp.index(rng[0]) + 260],
      rng[0].strip() if rng else "<no range origin found>")

check("L6 RedrawFrozenRecord carries it twice - the frozen record IS the "
      "same decimated capture, and its frame follows its trace",
      frozen.count("TriggeredGroupCentreSeconds()") == 2
      and "-preOut / _activeSampleRate + XPosSeconds(ch)" in frozen,
      "")

check("L7 the LOADED-capture paths do NOT - a stored file carries its own "
      "rate, and _decimFactor describes this run, not that file",
      "TriggeredGroupCentreSeconds()" not in loaded
      and "TriggeredGroupCentreSeconds()" not in lazy,
      "")

# AMENDED (R664): the fifth reader is RedrawTriggeredVertical(), the cure
# for the vertical knobs being dead in triggered mode. It redraws the SAME
# decimated capture, so it must sit at the SAME origin -- and it got there
# by calling this owner, which is the behaviour the law demands. The count
# is the law's instrument, not the law: one definition, every reader a call.
check("L8 exactly one definition and five readers - no copy of the "
      "arithmetic anywhere in the window (the fifth is R664's "
      "RedrawTriggeredVertical, which calls the owner like its siblings)",
      SCOPE.count("TriggeredGroupCentreSeconds()") == 6
      and SCOPE.count("private double TriggeredGroupCentreSeconds()") == 1,
      "%d occurrences" % SCOPE.count("TriggeredGroupCentreSeconds()"))

check("L9 R634's live application is untouched by this round",
      "groupCentreR634" in SCOPE
      and "GroupCenterOffsetSeconds(\n                    groupSpanR634" in SCOPE,
      "")

print("\n-- 3. the arithmetic, from the shipped formula --")
m = re.search(r"return \(span - 1\) / \(2\.0 \* rawRateHz\);", GEO)
check("L10 the shipped offset really is the boxcar centroid, "
      "(span-1)/(2*raw), and is 0 at span 1",
      m is not None
      and "if (span <= 1 || rawRateHz <= 0" in GEO,
      "")

RAW = 3700.0


def centre(D):
    return 0.0 if D <= 1 else (D - 1) / (2.0 * RAW)


def group(k0, D, f):
    return sum(math.sin(2.0 * math.pi * f * (k0 + j) / RAW)
               for j in range(D)) / D


def interp(xs, ys, x):
    for i in range(len(xs) - 1):
        if xs[i] <= x <= xs[i + 1]:
            t = (x - xs[i]) / (xs[i + 1] - xs[i])
            return ys[i] + t * (ys[i + 1] - ys[i])
    return float("nan")


print("\n-- 4. the recorded witnesses, reproduced to twelve digits --")
for D, recorded, tag in ((4, 0.126446201546, "R593, the x4 dial (925 S/s)"),
                         (37, 0.636237258343, "R634, the x37 dial (100 S/s)")):
    idx = list(range(-6, 7))
    xb = [n * D / RAW for n in idx]
    ys = [group(n * D, D, 50.0) for n in idx]
    before = interp(xb, ys, 0.0)
    after = interp([x + centre(D) for x in xb], ys, 0.0)
    check("L1%d %s: a 50 Hz sine reads %+.12f at the trigger instant "
          "where 0.0 is expected" % (1 + (D == 37), tag, before),
          abs(before - recorded) < 1e-11 and abs(after) < abs(before) / 30.0,
          "shift %.12f s; after the correction %+.12f" % (centre(D), after))


def zero_cross(xs, ys):
    for i in range(len(xs) - 1):
        if ys[i] <= 0.0 <= ys[i + 1] and ys[i] != ys[i + 1]:
            return xs[i] - ys[i] * (xs[i + 1] - xs[i]) / (ys[i + 1] - ys[i])
    return float("nan")


print("\n-- 5. pure timing: the rising edge the source puts at x = 0 --")
rows = []
for D in (2, 4, 8, 16, 37, 74):
    fs_out = RAW / D
    f = fs_out / 20.0
    idx = list(range(-10, 11))
    xb = [n * D / RAW for n in idx]
    ys = [group(n * D, D, f) for n in idx]
    b = abs(zero_cross(xb, ys)) * fs_out
    a = abs(zero_cross([x + centre(D) for x in xb], ys)) * fs_out
    rows.append((D, b, a))
    print("          x%-3d  before %.6f  ->  after %.6f output samples"
          % (D, b, a))

check("L13 before the fix every low-rate dial is early, climbing toward "
      "a hard ceiling of HALF an output sample (worst %.6f)"
      % max(r[1] for r in rows),
      all(0.24 < r[1] < 0.5 for r in rows),
      "")

check("L14 after it every dial lands under 0.0016 output samples - and "
      "the correction IMPROVES with D, because what is left is the "
      "boxcar's shape, not its position",
      all(r[2] < 0.0016 for r in rows)
      and all(r[1] / r[2] > 100.0 for r in rows)
      and rows[-1][2] < rows[0][2],
      "best improvement %.0fx at x%d, worst %.0fx at x%d"
      % (max(r[1] / r[2] for r in rows),
         max(rows, key=lambda r: r[1] / r[2])[0],
         min(r[1] / r[2] for r in rows),
         min(rows, key=lambda r: r[1] / r[2])[0]))

check("L15 at the full-rate dial the correction is exactly 0.0 - the "
      "un-decimated path is arithmetically untouched",
      centre(1) == 0.0,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r637_triggered_group_centre: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r637_triggered_group_centre: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
