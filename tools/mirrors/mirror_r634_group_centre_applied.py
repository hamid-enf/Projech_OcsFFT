#!/usr/bin/env python3
# =====================================================================
# R634 - C05: the decimated trace is finally DRAWN at the instant it
# was measured, not merely told that it is not.
#
# WHAT WAS ALREADY TRUE. On the low-rate dials each output sample is the
# mean of a group of raw samples, and the stream is stamped at the
# group's FIRST raw sample. The mean's true instant is the group's
# CENTRE, (span-1)/2 raw samples later. R591 computed that offset and
# put it in the low-rate announcement; R593 measured it on a real trace
# (a 50 Hz sine read 0.126446201546 at the trigger instead of 0.0 -- an
# error of 0.405405 ms); R594 built NativeUniformAnalog to carry it as
# X0 so that "the record cannot be drawn at the wrong instant because a
# caller forgot to add it".
#
# WHAT WAS NOT. Nobody added it. GroupCenterOffsetSeconds's own summary
# says "add this to the output grid's time origin"; outside the self-
# tests it had no callers at all, and NativeUniformAnalog is constructed
# in NativeChartingTests and NOWHERE else in the product. The law was
# computed, measured, self-tested, described -- and never applied. Every
# decimated trace on every low-rate dial was drawn up to half an output
# sample early, and at the 100 S/s dial a 50 Hz sine read +0.636 at the
# trigger instead of 0.
#
# WHY CORRECTING IS THE HONEST ACT HERE, WHEN R632 REFUSED TO CORRECT.
# R632 stated the RC filters' delay rather than removing it, because
# that delay is a function of FREQUENCY: one shift would be right for
# one component and wrong for the rest. This offset is the opposite --
# pure geometry, exact, identical for every frequency and every sample.
# A delay may be silently removed only where it is exact and constant;
# this one is both. The announcement keeps saying the number anyway,
# because a correction the user cannot see is one they cannot check.
# =====================================================================
import io
import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

GEOM = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                            "Signals", "DecimationGeometry.cs"),
               encoding="utf-8-sig").read()
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()

FAILURES = []
PASSES = []
RAW = 3700.0          # DecimationGeometry.BoardLowRateGridHz


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


def boxcar_gain(f, span, raw):
    """The Dirichlet gain of a span-wide boxcar at frequency f."""
    if span <= 1:
        return 1.0
    d = span * math.sin(math.pi * f / raw)
    if abs(d) < 1e-15:
        return 1.0
    return math.sin(math.pi * f * span / raw) / d


def read_at_trigger(f, span, raw, corrected):
    """What the trace shows at the trigger instant, where the true
    signal is 0. Stamped at the group start, or at the group centre."""
    mean = sum(math.sin(2.0 * math.pi * f * k / raw)
               for k in range(span)) / span
    if not corrected:
        return mean
    off = (span - 1) / (2.0 * raw)
    return mean - boxcar_gain(f, span, raw) * math.sin(2.0 * math.pi * f * off)


print("=" * 70)
print("R634 - the group centre, applied")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. R593's own witness, reproduced and then zeroed
# ---------------------------------------------------------------------
print("\n-- 1. the error R593 recorded, reproduced from the geometry --")
span = 4                      # the 925 S/s dial
before = read_at_trigger(50.0, span, RAW, corrected=False)
after = read_at_trigger(50.0, span, RAW, corrected=True)
check("L1 a 50 Hz sine at the x4 dial reads R593's recorded "
      "0.126446201546 at the trigger when stamped at the group start",
      abs(before - 0.126446201546) < 1e-9,
      "reproduced %.12f" % before)
check("L2 ... and reads zero once the sample is placed at the instant "
      "it was actually measured",
      abs(after) < 1e-12,
      "corrected %.3e, a shift of %.6f ms"
      % (after, (span - 1) / (2.0 * RAW) * 1000.0))

print("\n-- 2. and it is much worse than 0.4 ms further down the dial --")
rows = []
for dial, f in ((925.0, 50.0), (100.0, 50.0), (100.0, 5.0), (50.0, 5.0)):
    sp = int(math.ceil(RAW / dial))
    b = read_at_trigger(f, sp, RAW, corrected=False)
    a = read_at_trigger(f, sp, RAW, corrected=True)
    g = boxcar_gain(f, sp, RAW)
    off = (sp - 1) / (2.0 * RAW) * 1000.0
    rows.append((dial, sp, f, b, a, g, off))
    print("     %6.0f S/s (x%-3d) %4.0f Hz: reads %+0.6f -> %+0.3e "
          "(offset %6.3f ms, boxcar gain %.4f)"
          % (RAW / sp, sp, f, b, a, off, g))
check("L3 every dial's error goes to zero, and the gain is reported "
      "beside it so an annihilated component is never read as a fix",
      all(abs(r[4]) < 1e-12 for r in rows),
      "worst residual %.3e" % max(abs(r[4]) for r in rows))
check("L4 the x37 dial's reading was more than half scale before the "
      "correction -- this was never a cosmetic half-pixel",
      abs(rows[1][3]) > 0.6,
      "a 50 Hz sine read %+.3f at the trigger instead of 0" % rows[1][3])

# ---------------------------------------------------------------------
# 3. the shape of the offset
# ---------------------------------------------------------------------
print("\n-- 3. the offset's own arithmetic --")
check("L5 no decimation means no shift: span 1 moves nothing",
      (1 - 1) / (2.0 * RAW) == 0.0,
      "")
worst = max((sp - 1) / (2.0 * sp) for sp in range(2, 400))
check("L6 the shift is always under half an OUTPUT sample, so it can "
      "never reorder or resample anything -- it only moves the origin",
      worst < 0.5,
      "worst case %.6f of an output sample across spans 2..399" % worst)
check("L7 the rate is untouched: correcting time is not resampling",
      "The centering correction" in GEOM and "never the rate" in GEOM,
      "")

# ---------------------------------------------------------------------
# 4. it is actually applied now, at every feed
# ---------------------------------------------------------------------
print("\n-- 4. applied, not just computed --")
check("L8 the live drain derives the offset from the Core law rather "
      "than open-coding it again",
      "DecimationGeometry.GroupCenterOffsetSeconds(" in SCOPE
      and "groupSpanR634" in SCOPE,
      "")
check("L9 ... from the ACTUAL output rate times the span, not from the "
      "nominal board constant, so a grid that is not 3700 Hz still "
      "lands right",
      re.search(r"GroupCenterOffsetSeconds\(\s*groupSpanR634, rate \* groupSpanR634\)",
                SCOPE) is not None,
      "")

_yt = SCOPE.find("double xOffset =")
_yt_block = SCOPE[_yt:_yt + 700] if _yt >= 0 else ""
check("L10 the Y-T feed carries it",
      _yt >= 0 and "+ groupCentreR634;" in _yt_block,
      "")
_xy = SCOPE.find("double xOffsetXy =")
_xy_block = SCOPE[_xy:_xy + 400] if _xy >= 0 else ""
check("L11 and the X-Y pair carries the same one, not a second copy",
      _xy >= 0 and "+ groupCentreR634;" in _xy_block,
      "")

# The precedence trap this round actually fell into: `a ? b : c + d`
# parses as `a ? b : (c + d)`, so an unbracketed sum corrects ONLY the
# branch taken when the drain snapshot is null -- i.e. never, in a real
# run. Looking for a stray "(" would not catch that; the sum has to sit
# OUTSIDE the ternary's closing parenthesis, so they are walked.
def sum_is_outside_ternary(src, lhs):
    at = src.find(lhs)
    if at < 0:
        return False, "assignment not found"
    i = src.index("=", at + len(lhs) - 1) + 1
    while i < len(src) and src[i] in " \t\r\n":
        i += 1
    if i >= len(src) or src[i] != "(":
        return False, "the ternary is not bracketed at all"
    depth = 0
    while i < len(src):
        if src[i] == "(":
            depth += 1
        elif src[i] == ")":
            depth -= 1
            if depth == 0:
                break
        i += 1
    rest = src[i:src.index(";", i)]
    return ("+ groupCentreR634" in rest,
            "after the ternary closes: " + " ".join(rest.split())[:62])


_yt_ok, _yt_why = sum_is_outside_ternary(SCOPE, "double xOffset =")
_xy_ok, _xy_why = sum_is_outside_ternary(SCOPE, "double xOffsetXy =")
check("L12 the Y-T sum sits OUTSIDE the ternary, so it corrects the "
      "snapshot branch and not only its null fallback",
      _yt_ok, _yt_why)
check("L12b and so does the X-Y one", _xy_ok, _xy_why)

# ---------------------------------------------------------------------
# 5. the API stops being a thing nobody calls
# ---------------------------------------------------------------------
print("\n-- 5. the law is no longer a library with no callers --")
app_callers = []
core_wrappers = []
for base, _dirs, files in os.walk(os.path.join(ROOT, "OcsFFT_Solution", "src")):
    if "SelfTest" in base:
        continue
    for name in files:
        if not name.endswith(".cs") or name == "DecimationGeometry.cs":
            continue
        path = os.path.join(base, name)
        body = io.open(path, encoding="utf-8-sig", errors="replace").read()
        if "GroupCenterOffsetSeconds(" not in body:
            continue
        # A Core function that merely re-exposes the law is not an
        # application of it: R593's TriggeredDecimation wrapper has
        # never had a caller of its own, which is how C05 survived four
        # rounds of being "handled".
        if re.search(r"public static double GroupCenterOffsetSeconds\(", body):
            core_wrappers.append(os.path.basename(path))
        elif (os.sep + "OcsFFT.App" + os.sep) in path:
            app_callers.append(os.path.basename(path))
check("L13 the law finally has an APPLICATION caller, not just another "
      "Core function that re-exposes it",
      len(app_callers) >= 1,
      "applied in: " + (", ".join(sorted(set(app_callers))) or "nobody")
      + "  |  re-exposed but still unapplied in: "
      + (", ".join(sorted(set(core_wrappers))) or "none"))

INVENTORY = io.open(os.path.join(ROOT, "docs", "BUG_INVENTORY_R271.md"),
                    encoding="utf-8").read()
_c05 = ([l for l in INVENTORY.split("\n") if l.startswith("- **C05 ")]
        or [""])[0]
# R637 closed the triggered half, so this guard inverts rather than
# relaxes. Its job was never the phrase "still open" -- it was that the
# ROW MUST NOT CLAIM MORE THAN THE CODE DOES. It now checks the claim
# against the code in both directions: the row has to name both halves
# and their rounds, and a row that says the triggered capture is fixed
# is only allowed to say so while the application actually exists.
_SCOPE_SRC = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src",
                                  "OcsFFT.App", "Views",
                                  "OscilloscopeWindow.xaml.cs"),
                     encoding="utf-8-sig").read()
_trig_applied = _SCOPE_SRC.count("TriggeredGroupCentreSeconds()") >= 5
_row_claims_trig = ("R637" in _c05
                    and "still open" not in _c05.lower())
check("L14b the C05 row must claim exactly what the code does -- both "
      "halves named with their rounds, and the triggered claim backed "
      "by a live application",
      "triggered" in _c05.lower() and "R634" in _c05
      and _row_claims_trig == _trig_applied,
      "row says triggered done: %s | code applies it: %s (%d sites)"
      % (_row_claims_trig, _trig_applied,
         _SCOPE_SRC.count("TriggeredGroupCentreSeconds()")))

# ---------------------------------------------------------------------
# 6. the user is still told
# ---------------------------------------------------------------------
print("\n-- 6. a correction the user cannot see is one they cannot check --")
check("L14 the announcement still states the number",
      'ms.ToString("0.000")' in GEOM and "group centre" in GEOM,
      "")
check("L15 ... and it no longer claims the sample is late, now that it "
      "is not",
      "drawn at its true" in GEOM
      and "its true measurement instant is " not in GEOM,
      "")
check("L16 the C05 summary no longer tells a reader to add an offset "
      "that the product already adds",
      "R634 adds this to the live output grid" in GEOM,
      "")
check("L17 and the sentence still carries the span, the bits and the "
      "offset the R591 battery pins",
      all(x in GEOM for x in ('"0.00"', '"0.000"', "raw samples")),
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r634_group_centre_applied: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r634_group_centre_applied: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
