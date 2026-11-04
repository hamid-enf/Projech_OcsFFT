#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R597 — the engine battery's THIRD area: axis ticks.

R595 covered the projection spine (what becomes pixels), R596 the
navigation (what the hands do). This covers what the eye READS. A tick
label is the one part of a scope the user takes as literal truth, so the
failure mode here is not a crash — it is a chart that calmly shows two
ticks both labelled "1.0", or a label that is off by more than the gap
between ticks.

THE LAW, read from NativeAxisTicks.cs / NativeTimeTicks.cs:

  Create(min,max) tries 4, then 2, then 1 subdivisions, taking the first
  whose values are strictly increasing. values[last] is EXACTLY max (not
  min + span, which would drift). It then searches digits 0..15 for the
  FEWEST digits where every label, parsed back, is strictly increasing
  AND within minStep*0.01 of its value. Failing all 16, it falls back to
  G17 round-trip labels and digits = -1.

  Time ticks pick the unit from the SPAN: >=1 s, >=1e-3 ms, >=1e-6 us,
  else ns -- then run the same digit search on the SCALED values, and
  normalise a "-0" to "0".

A NOTE ON RISK, stated plainly. `Fixed` below models .NET's
`value.ToString("0.###")`, which rounds half AWAY FROM ZERO, while
Python's own formatting rounds half to EVEN. The model therefore uses
`decimal` with ROUND_HALF_UP. Formatter fidelity cannot be verified in
this sandbox (no .NET), so the C# battery pins only a few clean label
strings and leans on the PROPERTY laws -- which hold whatever the
formatter prints.
"""
import math
from decimal import Decimal, ROUND_HALF_UP

FAIL = []
N = [0]


def check(name, ok, detail=""):
    N[0] += 1
    if ok:
        print("PASS  " + name)
    else:
        FAIL.append(name)
        print("FAIL  " + name + ("   " + detail if detail else ""))


MASK64 = (1 << 64) - 1


class Lcg(object):
    def __init__(self, seed):
        self.s = seed & MASK64

    def next_u64(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) & MASK64
        return self.s

    def next_double(self):
        return (self.next_u64() >> 11) * (1.0 / 9007199254740992.0)


LIMIT = 1000000000.0
MIN_SPAN = 0.000000001


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


def is_bounded(v):
    return is_finite(v) and -LIMIT <= v <= LIMIT


def fixed(value, digits):
    """Models .NET's ToString("0" / "0.###...") -- half AWAY FROM ZERO,
    trailing zeros trimmed."""
    if value == 0.0:
        return "0"
    d = Decimal(value).quantize(Decimal(1).scaleb(-digits), rounding=ROUND_HALF_UP)
    s = format(d, "f")
    if "." in s:
        s = s.rstrip("0").rstrip(".")
    if s in ("", "-"):
        s = "0"
    if s == "-0":
        s = "-0"          # the axis layer keeps it; the TIME layer rewrites it
    return s


def round_trip(value):
    return "0" if value == 0.0 else repr(value)


def axis_ticks(min_v, max_v):
    """Returns (values, labels, digits, span) or raises ValueError."""
    if not is_bounded(min_v) or not is_bounded(max_v) or max_v - min_v < MIN_SPAN:
        raise ValueError("Axis range must be finite, bounded and nonempty.")
    span = max_v - min_v
    for divisions in (4, 2, 1):
        values = []
        distinct = True
        for i in range(divisions + 1):
            v = max_v if i == divisions else min_v + span * (i / float(divisions))
            values.append(v)
            if i > 0 and values[i] <= values[i - 1]:
                distinct = False
        if not distinct:
            continue
        min_step = span
        for i in range(1, len(values)):
            min_step = min(min_step, values[i] - values[i - 1])
        for digits in range(16):
            labels = []
            accurate = True
            previous = float("-inf")
            for v in values:
                lab = fixed(v, digits)
                try:
                    parsed = float(lab)
                except ValueError:
                    accurate = False
                    break
                if parsed <= previous or abs(parsed - v) > min_step * 0.01:
                    accurate = False
                    break
                previous = parsed
                labels.append(lab)
            if accurate:
                return values, labels, digits, span
        return values, [round_trip(v) for v in values], -1, span
    raise ValueError("Axis has no distinct endpoints.")


def time_ticks(min_v, max_v):
    values, axis_labels, _digits, _span = axis_ticks(min_v, max_v)
    span = max_v - min_v
    if span >= 1.0:
        unit, scale = "s", 1.0
    elif span >= 1e-3:
        unit, scale = "ms", 1e-3
    elif span >= 1e-6:
        unit, scale = "\u00b5s", 1e-6
    else:
        unit, scale = "ns", 1e-9
    step = float("inf")
    for i in range(1, len(values)):
        step = min(step, values[i] - values[i - 1])
    for digits in range(16):
        labels = []
        previous = float("-inf")
        exact = True
        for v in values:
            scaled = v / scale
            number = "0" if scaled == 0.0 else fixed(scaled, digits)
            if number == "-0":
                number = "0"
            try:
                parsed = float(number)
            except ValueError:
                exact = False
                break
            if parsed <= previous or abs(parsed * scale - v) > step * 0.01:
                exact = False
                break
            previous = parsed
            labels.append(number + " " + unit)
        if exact:
            return values, labels, unit, scale
    return values, [l + " s" for l in axis_labels], "s", 1.0


print("=" * 70)
print("R597 — the engine's tick law (what the eye reads)")
print("=" * 70)

# -------------------------------------------------------------------- L1
v, lab, dig, span = axis_ticks(0.0, 1.0)
check("L1 a 0..1 axis gives five ticks at the quarters, labelled minimally",
      len(v) == 5 and lab == ["0", "0.25", "0.5", "0.75", "1"] and dig == 2,
      str(lab))
v2, lab2, dig2, _ = axis_ticks(0.0, 4.0)
check("L1b a 0..4 axis needs NO decimals at all",
      lab2 == ["0", "1", "2", "3", "4"] and dig2 == 0, str(lab2))
v3, lab3, _, _ = axis_ticks(-1.0, 1.0)
check("L1c a symmetric axis labels its own zero as plain '0'",
      lab3 == ["-1", "-0.5", "0", "0.5", "1"], str(lab3))

# -------------------------------------------------------------------- L2
check("L2 the last tick is EXACTLY max, never min + span",
      axis_ticks(0.1, 0.3)[0][-1] == 0.3
      and axis_ticks(-7.25, 12.5)[0][-1] == 12.5
      and axis_ticks(0.0, 1.0)[0][0] == 0.0)

# -------------------------------------------------------------------- L3
rng = Lcg(0x5449434B5F523539)
trials = c5 = c3 = c2 = 0
lie = dup = endpoint = 0
for _ in range(500):
    lo = (rng.next_double() - 0.5) * 2000.0
    width = 10.0 ** (rng.next_double() * 9.0 - 6.0)
    hi = lo + width
    if not is_bounded(hi) or hi - lo < MIN_SPAN:
        continue
    values, labels, digits, sp = axis_ticks(lo, hi)
    trials += 1
    if len(values) == 5:
        c5 += 1
    elif len(values) == 3:
        c3 += 1
    else:
        c2 += 1
    min_step = min(values[i] - values[i - 1] for i in range(1, len(values)))
    previous = float("-inf")
    for i, l in enumerate(labels):
        p = float(l)
        if abs(p - values[i]) > min_step * 0.01:
            lie += 1
        if p <= previous:
            dup += 1
        previous = p
    if values[0] != lo or values[-1] != hi:
        endpoint += 1
check("L3 across 500 random ranges no label LIES and no two labels collide",
      lie == 0 and dup == 0 and endpoint == 0,
      "lie=%d dup=%d endpoint=%d" % (lie, dup, endpoint))
print("      GOLDEN tick trials=%d  five=%d three=%d two=%d" % (trials, c5, c3, c2))

# -------------------------------------------------------------------- L4
def refused(fn):
    try:
        fn()
        return False
    except ValueError:
        return True


check("L4 the axis refuses what it cannot label",
      refused(lambda: axis_ticks(1.0, 1.0))
      and refused(lambda: axis_ticks(0.0, 1e-10))
      and refused(lambda: axis_ticks(float("nan"), 1.0))
      and refused(lambda: axis_ticks(0.0, float("inf")))
      and refused(lambda: axis_ticks(-2e9, 1.0)))

# -------------------------------------------------------------------- L5
units = [((0.0, 10.0), "s", 1.0), ((0.0, 1.0), "s", 1.0),
         ((0.0, 0.5), "ms", 1e-3), ((0.0, 1e-3), "ms", 1e-3),
         ((0.0, 5e-4), "\u00b5s", 1e-6), ((0.0, 1e-6), "\u00b5s", 1e-6),
         ((0.0, 5e-7), "ns", 1e-9), ((0.0, 1e-8), "ns", 1e-9)]
ok = True
for (a, b), u, s in units:
    _, _, uu, ss = time_ticks(a, b)
    if uu != u or ss != s:
        ok = False
check("L5 the time unit follows the SPAN, and the boundaries are inclusive "
      "from below (1 s -> s, 1 ms -> ms, 1 us -> us)", ok)

_, tl, tu, _ = time_ticks(0.0, 0.01)
check("L5b a 10 ms window reads in milliseconds, not in seconds",
      tu == "ms" and tl == ["0 ms", "2.5 ms", "5 ms", "7.5 ms", "10 ms"], str(tl))

_, tl2, tu2, _ = time_ticks(-2e-6, 2e-6)
check("L5c a 4 us window reads in microseconds and never prints '-0'",
      tu2 == "\u00b5s" and all(not l.startswith("-0 ") for l in tl2)
      and tl2[2] == "0 \u00b5s", str(tl2))

# -------------------------------------------------------------------- L6
rng2 = Lcg(0x54494D455F554E49)
tt = 0
bad_unit = bad_suffix = bad_acc = 0
for _ in range(400):
    lo = (rng2.next_double() - 0.5) * 2.0
    width = 10.0 ** (rng2.next_double() * 9.0 - 9.0)
    hi = lo + width
    if not is_bounded(hi) or hi - lo < MIN_SPAN:
        continue
    values, labels, unit, scale = time_ticks(lo, hi)
    tt += 1
    if unit not in ("s", "ms", "\u00b5s", "ns"):
        bad_unit += 1
    step = min(values[i] - values[i - 1] for i in range(1, len(values)))
    for i, l in enumerate(labels):
        if not l.endswith(" " + unit):
            bad_suffix += 1
            continue
        num = float(l[: -(len(unit) + 1)])
        if abs(num * scale - values[i]) > step * 0.01:
            bad_acc += 1
check("L6 every time label carries its unit and converts back to its own "
      "tick within a hundredth of the step",
      bad_unit == 0 and bad_suffix == 0 and bad_acc == 0,
      "unit=%d suffix=%d acc=%d" % (bad_unit, bad_suffix, bad_acc))
print("      GOLDEN time trials=%d" % tt)

print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), N[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % N[0])
raise SystemExit(0)
