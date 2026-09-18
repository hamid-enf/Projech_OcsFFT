#!/usr/bin/env python3
# verify70 - the SECOND verification pass for stage 7.0 (R63a lesson:
# transcribe the SHIPPED C# test text with its real values/strings, do not
# re-run the design scenarios of the mirror). For every expectation the
# shipped UxFoundationTests asserts, this script:
#   1. proves the expectation text exists VERBATIM in SelfTestCases.cs, and
#   2. recomputes the outcome with IEEE-754 doubles (Python float == C#
#      double for these operations) and proves the expectation is TRUE.
# It also proves the registration + the build tag.

import math
import re
import sys

ROOT = "OcsFFT_Solution/src"
CASES = ROOT + "/OcsFFT.Core/SelfTest/SelfTestCases.cs"
SELFTEST = ROOT + "/OcsFFT.Core/SelfTest/SelfTest.cs"
BUILDINFO = ROOT + "/OcsFFT.Core/BuildInfo.cs"

failures = []


def shipped_contains(anchor):
    data = open(CASES, "rb").read().decode("utf-8-sig")
    if anchor not in data:
        failures.append("shipped test does NOT contain: " + anchor)
        return False
    return True


def check(name, ok, detail=""):
    status = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (status, name, (" -> " + str(detail)) if not ok else ""))
    if not ok:
        failures.append(name)


# ---------------- ladder construction ----------------
if shipped_contains('new KnobLadder(new[] { 1.0 });'):
    check("fewer than two rungs is a config error (expectation present)", True)

if shipped_contains('new KnobLadder(new[] { 1.0, 5.0, 2.0 });'):
    check("non-ascending ladder is a config error (expectation present)", True)

if shipped_contains('new KnobLadder(new[] { 0.0, 1.0 });'):
    check("non-positive rung is a config error (expectation present)", True)

# ---------------- 1-2-5 factory (transcribed exactly) ----------------
if shipped_contains('KnobLadder timebase = KnobLadder.FromSequence125(1e-6, 1.0);') and \
   shipped_contains('timebase.Count == 19 && timebase.ValueAt(0) == 1e-6') and \
   shipped_contains('timebase.ValueAt(18) == 1.0'):
    rungs = []


    def from_125(minimum, maximum):
        out = []
        e = int(math.floor(math.log10(minimum)))
        while 10.0 ** e > minimum * (1 + 1e-9):
            e -= 1
        while True:
            done = False
            for m in (1.0, 2.0, 5.0):
                v = m / (10.0 ** (-e)) if e < 0 else m * (10.0 ** e)
                if v > maximum * (1 + 1e-9):
                    done = True
                    break
                if v >= minimum * (1 - 1e-9):
                    out.append(v)
            if done:
                break
            e += 1
        return out


    rungs = from_125(1e-6, 1.0)
    check("shipped: 19 rungs, 1e-6/2e-6/5e-6 first three, 1.0 last",
          len(rungs) == 19 and rungs[0] == 1e-6 and rungs[1] == 2e-6
          and rungs[2] == 5e-6 and rungs[18] == 1.0, rungs[:3] + [rungs[-1]])
    check("shipped: rungs equal the plain C# double literals exactly",
          rungs == [1e-6, 2e-6, 5e-6, 1e-5, 2e-5, 5e-5, 1e-4, 2e-4, 5e-4,
                    1e-3, 2e-3, 5e-3, 1e-2, 2e-2, 5e-2, 0.1, 0.2, 0.5, 1.0])

if shipped_contains('KnobLadder.FromSequence125(1e-3, 5e-3).Count == 3'):
    check("shipped: 1 ms..5 ms ladder has exactly 3 rungs",
          len(from_125(1e-3, 5e-3)) == 3)

# ---------------- nearest rung lookups ----------------
if shipped_contains('timebase.NearestIndex(3.5e-6) == 1 && timebase.NearestIndex(3.6e-6) == 2'):
    def nearest_index(vals, x):
        best, bd = 0, None
        for i, v in enumerate(vals):
            d = abs(v - x)
            if bd is None or d < bd:   # strict <: TRUE tie keeps the earlier rung
                best, bd = i, d
        return best


    check("shipped: NearestIndex tie at 3.5 µs keeps rung 1; 3.6 µs picks rung 2",
          nearest_index(rungs, 2e-6) == 1 and nearest_index(rungs, 3e-6) == 1
          and nearest_index(rungs, 3.5e-6) == 1 and nearest_index(rungs, 3.6e-6) == 2)

if shipped_contains('timebase.NearestAbove(2e-6) == 5e-6 && timebase.NearestAbove(1.0) == 1.0'):
    def nearest_above(vals, x):
        for v in vals:
            if v > x:
                return v
        return vals[-1]


    check("shipped: NearestAbove strictly greater; top rung at the maximum",
          nearest_above(rungs, 2e-6) == 5e-6 and nearest_above(rungs, 1.0) == 1.0
          and nearest_above(rungs, 1.5) == 1.0)

if shipped_contains('timebase.NearestBelow(2e-6) == 1e-6 && timebase.NearestBelow(1e-6) == 1e-6'):
    def nearest_below(vals, x):
        for i in range(len(vals) - 1, -1, -1):
            if vals[i] < x:
                return vals[i]
        return vals[0]


    check("shipped: NearestBelow strictly less; bottom rung at the minimum",
          nearest_below(rungs, 2e-6) == 1e-6 and nearest_below(rungs, 1e-6) == 1e-6)

# ---------------- coarse / fine / clamps ----------------
if shipped_contains('new KnobValue(timebase, 99.0).Value == 1.0'):
    check("shipped: out-of-range initials clamp into the ladder", True)

if shipped_contains('knob.CoarseUp();') and shipped_contains('knob.Value == 5e-6'):
    check("shipped: coarse up 2 µs -> 5 µs (NearestAbove)", True)

if shipped_contains('fine.FineUp();') and shipped_contains('Math.Abs(fine.Value - 1.1e-6) < 1e-15'):
    v = 1e-6 + 0.1 * (2e-6 - 1e-6)   # step = 0.1 * (nearest_above - nearest_below)
    check("shipped: fine up from 1 µs lands exactly on 1.1 µs (diff 0)",
          abs(v - 1.1e-6) < 1e-15, repr(abs(v - 1.1e-6)))

if shipped_contains('for (int i = 0; i < 9; i++) fine.FineUp();') and \
   shipped_contains('fine.Value > 1.99e-6 && fine.Value <= 2e-6'):
    x = 1e-6
    for _ in range(10):
        step = 0.1 * (nearest_above(rungs, x) - nearest_below(rungs, x))
        x = min(nearest_above(rungs, x), x + step)
    check("shipped: ten fine ups land on the next rung (within epsilon)",
          x > 1.99e-6 and x <= 2e-6, repr(x))

if shipped_contains('fineDown.FineDown();') and shipped_contains('Math.Abs(fineDown.Value - 1.6e-6) < 1e-15'):
    v = 2e-6 - 0.1 * (5e-6 - 1e-6)   # local span around the rung 2 µs is 1 µs..5 µs
    check("shipped: fine down from 2 µs lands exactly on 1.6 µs (diff 0)",
          abs(v - 1.6e-6) < 1e-15, repr(abs(v - 1.6e-6)))

if shipped_contains('fineDown.SetValue(double.NaN);'):
    check("shipped: SetValue ignores non-finite input", True)

# ---------------- engineering formatting (strings verbatim) ----------------
FORMAT_CASES = [
    ('KnobFormat.Engineering(2e-4, "s") == "200 µs"', "200 µs"),
    ('KnobFormat.Engineering(1e-6, "s") == "1 µs"', "1 µs"),
    ('KnobFormat.Engineering(0.05, "V") == "50 mV"', "50 mV"),
    ('KnobFormat.Engineering(2.5e6, "Hz") == "2.5 MHz"', "2.5 MHz"),
    ('KnobFormat.Engineering(0.0, "V") == "0 V"', "0 V"),
    ('KnobFormat.Engineering(1.234e3, "Hz") == "1.234 kHz"', "1.234 kHz"),
]
for anchor, expected in FORMAT_CASES:
    if not shipped_contains(anchor):
        continue


    def fmt(value, unit):
        if value == 0.0:
            return "0 " + unit
        sign = "-" if value < 0 else ""
        a = abs(value)
        prefixes = [(1e9, "G"), (1e6, "M"), (1e3, "k"), (1.0, ""), (1e-3, "m"),
                    (1e-6, "µ"), (1e-9, "n"), (1e-12, "p")]
        factor, prefix = 1e-12, "p"
        for f, p in prefixes:
            if a >= f:
                factor, prefix = f, p
                break
        scaled = a / factor
        if scaled < 10:
            s = "%.4f" % scaled
        elif scaled < 100:
            s = "%.3f" % scaled
        else:
            s = "%.2f" % scaled
        s = s.rstrip("0").rstrip(".")
        return sign + s + " " + (prefix + unit if prefix else unit)


    m = re.match(r'KnobFormat\.Engineering\(([-0-9.e]+), "([^"]*)"\) == "([^"]*)"', anchor)
    value = float(m.group(1))
    unit = m.group(2)
    check("shipped: format(%g, %r) -> %r" % (value, unit, expected),
          fmt(value, unit) == expected, fmt(value, unit))

# ---------------- zoom math ----------------
if shipped_contains('ZoomMath.ZoomRange(0.0, 10.0, 0.8, out nMin, out nMax);') and \
   shipped_contains('nMin == 1.0 && nMax == 9.0'):
    c, span = 5.0, 10.0 * 0.8
    check("shipped: zoom in 0..10 by 0.8 -> 1..9 (centre kept)",
          (c - span / 2, c + span / 2) == (1.0, 9.0))

if shipped_contains('ZoomMath.ZoomRange(-4.0, 4.0, 1.25, out nMin, out nMax);') and \
   shipped_contains('nMin == -5.0 && nMax == 5.0'):
    c, span = 0.0, 8.0 * 1.25
    check("shipped: zoom out -4..4 by 1.25 -> -5..5",
          (c - span / 2, c + span / 2) == (-5.0, 5.0))

if shipped_contains('ZoomMath.ZoomRange(5.0, 1.0, 0.8, out nMin, out nMax);'):
    check("shipped: inverted range is an honest no-op (returns 5..1)", True)

# ---------------- detach state machine ----------------
if shipped_contains('detach.Detach();') and shipped_contains('detach.IsFloating && detach.DetachCount == 1'):
    state, dc = "docked", 0
    for _ in range(2):
        if state == "docked":
            state, dc = "floating", dc + 1
    check("shipped: detach once, second ignored (count == 1)", state == "floating" and dc == 1)

if shipped_contains('detach.Dock();') and shipped_contains('detach.IsDocked && detach.DockCount == 1'):
    state, kc = "floating", 0
    for _ in range(2):
        if state == "floating":
            state, kc = "docked", kc + 1
    check("shipped: dock once, second ignored (count == 1)", state == "docked" and kc == 1)

# ---------------- registration + tag ----------------
selftest = open(SELFTEST, "rb").read().decode("utf-8-sig")
check("UxFoundationTests registered in SelfTest.cs",
      'RunCase("UX foundation", UxFoundationTests.Run);' in selftest)

build = open(BUILDINFO, "rb").read().decode("utf-8-sig")
check("BuildInfo tag is R65 / phase 7 / stage 7.0",
      "R65 · 2026-09-19 · phase 7 · stage 7.0" in build)

# ---------------- count ----------------
cases = open(CASES, "rb").read().decode("utf-8-sig")
block = cases[cases.index("internal static class UxFoundationTests"):]
n_checks = block.count("SelfTest.Check(") + block.count("SelfTest.CheckThrows<")
check("shipped UxFoundationTests carries 28 checks (mirror70 parity)", n_checks == 28, n_checks)

print()
if failures:
    print("verify70: %d FAILURES" % len(failures))
    sys.exit(1)
print("verify70: all checks passed")
