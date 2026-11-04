#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R595 — the mirror behind the FIRST self-test battery for the in-house
engine OcsFFT.Charting.Native (inventory C38).

WHY. The engine that is meant to REPLACE SciChart had zero automated
coverage. R594 recorded that as C38 and blamed a missing registration
hook. That diagnosis was WRONG and this round refutes it: Core has had a
public `SelfTest.RegisterExternal(name, section, run)` since R213 --
lock-guarded, idempotent by name, honouring the section filter, and
already used four times by App.xaml.cs. Nothing was missing but a
registrant.

The App can see the engine (it references both), so the battery lives
App-side and registers through that existing hook.

THE SHARED GENERATOR. The C# battery and this mirror both run the same
64-bit LCG, so they walk byte-identical pseudo-random grids. That lets
the battery assert the exact TOTALS printed here, instead of the usual
weaker "it agrees with itself". Keep the two in step:

    state = state * 6364136223846793005 + 1442695040888963407   (mod 2^64)
    double = (state >> 11) * (1.0 / 9007199254740992.0)

LAWS MIRRORED (all read from the shipped source, not from memory):
  L1  NativeTrace constants and the finite/bounded predicates.
  L2  NativeViewport.IsValid -- bounded corners AND both spans >= 1e-9.
  L3  NativeUniformAnalog's constructor refusals.
  L4  XAt(i) = X0 + i*Dx is CLOSED FORM, never a running sum.
  L5  LowerBound/UpperBound closed form == brute-force scan, always.
  L6  A uniform record and the equivalent dense record build the SAME
      envelope -- "not a different picture, only a cheaper one".
  L7  The bin law at the edges.
  L8  The R591/R593 tie: X0 IS the decimation group-centre offset.
"""
import math

FAIL = []
PASSED = [0]


def check(name, ok, detail=""):
    PASSED[0] += 1
    if ok:
        print("PASS  " + name)
    else:
        FAIL.append(name)
        print("FAIL  " + name + ("   " + detail if detail else ""))


# ---------------------------------------------------------------- the LCG
MASK64 = (1 << 64) - 1


class Lcg(object):
    def __init__(self, seed):
        self.s = seed & MASK64

    def next_u64(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) & MASK64
        return self.s

    def next_double(self):
        return (self.next_u64() >> 11) * (1.0 / 9007199254740992.0)

    def next_int(self, lo, hi):            # [lo, hi)
        return lo + int(self.next_double() * (hi - lo))


# ------------------------------------------------------- the engine model
COORDINATE_LIMIT = 1000000000.0
MINIMUM_SPAN = 0.000000001
MAX_SAMPLES = 262144
MAX_BINS = 2048


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


def is_bounded(v):
    return is_finite(v) and -COORDINATE_LIMIT <= v <= COORDINATE_LIMIT


class Viewport(object):
    def __init__(self, xmin, xmax, ymin, ymax):
        self.XMin, self.XMax, self.YMin, self.YMax = xmin, xmax, ymin, ymax

    @property
    def XSpan(self):
        return self.XMax - self.XMin

    @property
    def YSpan(self):
        return self.YMax - self.YMin

    @property
    def is_valid(self):
        return (is_bounded(self.XMin) and is_bounded(self.XMax)
                and is_bounded(self.YMin) and is_bounded(self.YMax)
                and self.XSpan >= MINIMUM_SPAN and self.YSpan >= MINIMUM_SPAN)


class UniformAnalog(object):
    """Mirrors NativeUniformAnalog, refusals included."""

    def __init__(self, x0, dx, y, break_before=None):
        if y is None:
            raise ValueError("y")
        if len(y) < 2 or len(y) > MAX_SAMPLES:
            raise ValueError("Uniform analog requires 2..262144 samples.")
        if break_before is not None and len(break_before) != len(y):
            raise ValueError("Break markers must match the sample count.")
        if not is_bounded(x0):
            raise ValueError("X0 must be finite and bounded.")
        if not is_bounded(dx) or dx <= 0.0:
            raise ValueError("Dx must be finite, bounded and positive.")
        self._y = list(y)
        self._b = [False] * len(y) if break_before is None else list(break_before)
        for v in self._y:
            if is_finite(v) and not is_bounded(v):
                raise ValueError("Finite Y coordinates exceed the lab limit.")
        self.X0, self.Dx = x0, dx
        if not is_bounded(self.x_at(len(self._y) - 1)):
            raise ValueError("The uniform grid's last X exceeds the lab limit.")
        if self.x_at(len(self._y) - 1) - x0 < MINIMUM_SPAN:
            raise ValueError("Uniform analog X span is too small for the lab.")

    @property
    def count(self):
        return len(self._y)

    def x_at(self, i):
        return self.X0 + i * self.Dx       # CLOSED FORM. Never a running sum.

    def y_at(self, i):
        return self._y[i]

    def break_before(self, i):
        return self._b[i]


def lower_bound(rec, x):
    count = rec.count
    raw = (x - rec.X0) / rec.Dx
    if raw <= 0.0:
        i = 0
    elif raw >= count:
        i = count
    else:
        i = int(math.ceil(raw))
    while i > 0 and rec.x_at(i - 1) >= x:
        i -= 1
    while i < count and rec.x_at(i) < x:
        i += 1
    return i


def upper_bound(rec, x):
    count = rec.count
    raw = (x - rec.X0) / rec.Dx
    if raw < 0.0:
        i = 0
    elif raw >= count:
        i = count
    else:
        i = int(math.floor(raw)) + 1
    i = max(0, min(count, i))
    while i > 0 and rec.x_at(i - 1) > x:
        i -= 1
    while i < count and rec.x_at(i) <= x:
        i += 1
    return i


def brute_lower(rec, x):
    for i in range(rec.count):
        if rec.x_at(i) >= x:
            return i
    return rec.count


def brute_upper(rec, x):
    for i in range(rec.count):
        if rec.x_at(i) > x:
            return i
    return rec.count


def bin_of(x, view, bins):
    if x <= view.XMin:
        return 0
    if x >= view.XMax:
        return bins - 1
    index = int(((x - view.XMin) / view.XSpan) * bins)
    return max(0, min(bins - 1, index))


def build_envelope(xs, ys, brks, view, bin_count):
    """The shared envelope law. `xs` is a callable i -> x, so the SAME
    body serves the uniform record and the dense one."""
    count = len(ys)

    def lb(v):
        for i in range(count):
            if xs(i) >= v:
                return i
        return count

    def ub(v):
        for i in range(count):
            if xs(i) > v:
                return i
        return count

    first, after = lb(view.XMin), ub(view.XMax)
    counts = [0] * bin_count
    mins = [0.0] * bin_count
    maxs = [0.0] * bin_count
    gap_diff = [0] * (bin_count + 1)
    for i in range(first, after):
        y = ys[i]
        if not is_finite(y):
            continue
        b = bin_of(xs(i), view, bin_count)
        if counts[b] == 0:
            mins[b] = maxs[b] = y
        else:
            mins[b] = min(mins[b], y)
            maxs[b] = max(maxs[b], y)
        counts[b] += 1
    last_edge = min(count, after + 1)
    for i in range(max(1, first), last_edge):
        a, b = xs(i - 1), xs(i)
        if b < view.XMin or a > view.XMax:
            continue
        if brks[i] or not is_finite(ys[i - 1]) or not is_finite(ys[i]):
            start = bin_of(max(a, view.XMin), view, bin_count)
            end = bin_of(min(b, view.XMax), view, bin_count)
            gap_diff[start] += 1
            gap_diff[end + 1] -= 1
    bins = []
    active = ranges = gaps = masked = 0
    for i in range(bin_count):
        active += gap_diff[i]
        gap = active > 0
        bins.append((gap, counts[i], mins[i], maxs[i]))
        if gap:
            gaps += 1
            masked += counts[i]
        elif counts[i] > 0:
            ranges += 1
    return {"bins": bins, "visible": after - first, "ranges": ranges,
            "gaps": gaps, "masked": masked}


print("=" * 70)
print("R595 — the in-house engine's first battery (C38)")
print("=" * 70)

# -------------------------------------------------------------------- L1
check("L1 NativeTrace constants and predicates",
      COORDINATE_LIMIT == 1000000000.0 and MINIMUM_SPAN == 1e-9
      and MAX_SAMPLES == 262144 and MAX_BINS == 2048
      and is_finite(0.0) and not is_finite(float("nan"))
      and not is_finite(float("inf"))
      and is_bounded(COORDINATE_LIMIT) and not is_bounded(COORDINATE_LIMIT * 1.0000001)
      and is_bounded(-COORDINATE_LIMIT))

# -------------------------------------------------------------------- L2
vp_cases = [
    ((0.0, 1.0, -1.0, 1.0), True),
    ((0.0, 0.0, -1.0, 1.0), False),                  # zero X span
    ((0.0, 1e-10, -1.0, 1.0), False),                # under MinimumSpan
    ((0.0, 1e-9, -1.0, 1.0), True),                  # exactly MinimumSpan
    ((0.0, 1.0, 0.0, 0.0), False),                   # zero Y span
    ((float("nan"), 1.0, -1.0, 1.0), False),
    ((0.0, float("inf"), -1.0, 1.0), False),
    ((-2e9, 1.0, -1.0, 1.0), False),                 # beyond the lab limit
    ((1.0, 0.0, -1.0, 1.0), False),                  # inverted
]
check("L2 viewport validity: bounded corners AND both spans >= 1e-9",
      all(Viewport(*a).is_valid == want for a, want in vp_cases))

# -------------------------------------------------------------------- L3
def refused(fn):
    try:
        fn()
        return False
    except ValueError:
        return True


good_y = [0.0, 1.0, 2.0, 3.0]
guards = [
    ("y null", lambda: UniformAnalog(0.0, 1.0, None)),
    ("one sample", lambda: UniformAnalog(0.0, 1.0, [1.0])),
    ("dx zero", lambda: UniformAnalog(0.0, 0.0, good_y)),
    ("dx negative", lambda: UniformAnalog(0.0, -1.0, good_y)),
    ("dx NaN", lambda: UniformAnalog(0.0, float("nan"), good_y)),
    ("x0 infinite", lambda: UniformAnalog(float("inf"), 1.0, good_y)),
    ("break length", lambda: UniformAnalog(0.0, 1.0, good_y, [False, True])),
    ("y past the limit", lambda: UniformAnalog(0.0, 1.0, [0.0, 2e9, 1.0, 1.0])),
    ("span too small", lambda: UniformAnalog(0.0, 1e-12, good_y)),
    ("last X past the limit", lambda: UniformAnalog(9e8, 1e8, good_y)),
]
check("L3 the constructor's ten refusals",
      all(refused(fn) for _, fn in guards),
      str([n for n, fn in guards if not refused(fn)]))
check("L3b a sane record is accepted and NaN Y is allowed through",
      UniformAnalog(0.0, 0.5, [0.0, float("nan"), 2.0, 3.0]).count == 4)

# -------------------------------------------------------------------- L4
# The closed form is not a convenience: a running sum DRIFTS. Show it.
dx = 1.0 / 925.0
n = MAX_SAMPLES - 1
running = 0.0
for _ in range(n):
    running += dx
closed = 0.0 + n * dx
drift = abs(running - closed)
check("L4 XAt is closed form; a running sum drifts over a megapoint record",
      drift > 0.0 and closed == n * dx,
      "drift=%.6e" % drift)
print("      GOLDEN drift over %d steps of 1/925 s: %.17g" % (n, drift))

# -------------------------------------------------------------------- L5
rng = Lcg(0x5952474E41544956)        # "R595" + NATIV, the shared seed
mismatch = 0
lower_total = 0
upper_total = 0
probes = 0
for _ in range(120):
    count = rng.next_int(2, 40)
    x0 = (rng.next_double() - 0.5) * 20.0
    step = 0.001 + rng.next_double() * 2.0
    rec = UniformAnalog(x0, step, [rng.next_double() for _ in range(count)])
    for _ in range(20):
        mode = rng.next_int(0, 3)
        if mode == 0:                       # a probe exactly on a sample
            x = rec.x_at(rng.next_int(0, count))
        elif mode == 1:                     # a probe inside the record
            x = x0 + rng.next_double() * step * count
        else:                               # a probe well outside
            x = x0 + (rng.next_double() * 4.0 - 2.0) * step * count
        lo, up = lower_bound(rec, x), upper_bound(rec, x)
        if lo != brute_lower(rec, x) or up != brute_upper(rec, x):
            mismatch += 1
        lower_total += lo
        upper_total += up
        probes += 1
check("L5 closed-form bounds == brute force on every probe",
      mismatch == 0, "mismatches=%d" % mismatch)
print("      GOLDEN probes=%d lowerTotal=%d upperTotal=%d"
      % (probes, lower_total, upper_total))

# -------------------------------------------------------------------- L6
# The binding rule: the uniform record must draw the SAME picture as the
# dense record that carries the identical X values -- only cheaper.
rng2 = Lcg(0x454E56454C4F5045)        # "ENVELOPE"
diffs = 0
scenarios = 0
vis_total = range_total = gap_total = masked_total = 0
for _ in range(40):
    count = rng2.next_int(8, 60)
    x0 = (rng2.next_double() - 0.5) * 4.0
    step = 0.01 + rng2.next_double() * 0.5
    ys, brks = [], []
    for i in range(count):
        r = rng2.next_double()
        if r < 0.08:
            ys.append(float("nan"))
        elif r < 0.12:
            ys.append(float("inf"))
        else:
            ys.append((rng2.next_double() - 0.5) * 10.0)
        brks.append(rng2.next_double() < 0.07)
    xs_list = [x0 + i * step for i in range(count)]
    lo_v = x0 + (rng2.next_double() - 0.2) * step * count
    hi_v = lo_v + (0.1 + rng2.next_double()) * step * count
    view = Viewport(lo_v, hi_v, -10.0, 10.0)
    if not view.is_valid:
        continue
    bin_count = rng2.next_int(1, 65)
    uni = build_envelope(lambda i: x0 + i * step, ys, brks, view, bin_count)
    den = build_envelope(lambda i: xs_list[i], ys, brks, view, bin_count)
    scenarios += 1
    if uni != den:
        diffs += 1
    vis_total += uni["visible"]
    range_total += uni["ranges"]
    gap_total += uni["gaps"]
    masked_total += uni["masked"]
check("L6 uniform and dense build the SAME envelope, bin for bin",
      diffs == 0 and scenarios > 0, "diffs=%d" % diffs)
print("      GOLDEN scenarios=%d visible=%d ranges=%d gaps=%d masked=%d"
      % (scenarios, vis_total, range_total, gap_total, masked_total))

# -------------------------------------------------------------------- L7
v = Viewport(0.0, 10.0, -1.0, 1.0)
check("L7 the bin law clamps at both edges and never leaves the array",
      bin_of(-5.0, v, 8) == 0 and bin_of(0.0, v, 8) == 0
      and bin_of(10.0, v, 8) == 7 and bin_of(99.0, v, 8) == 7
      and bin_of(5.0, v, 8) == 4 and bin_of(9.999999, v, 8) == 7
      and all(0 <= bin_of(x / 7.0, v, 8) < 8 for x in range(-20, 100)))

# BinOf is PRIVATE in the engine, so the C# battery cannot call it. It
# pins the same law THROUGH the envelope instead -- which is the honest
# test anyway, since the bin law only matters through what it draws.
# Nine samples on a 1.25 s grid across a [0,10] viewport in 8 bins: the
# right edge is clamped, so the last bin must hold TWO samples.
edge_y = [float(i) for i in range(9)]
edge_b = [False] * 9
edge_view = Viewport(0.0, 10.0, -1.0, 100.0)
edge = build_envelope(lambda i: 0.0 + i * 1.25, edge_y, edge_b, edge_view, 8)
edge_counts = [b[1] for b in edge["bins"]]
last = edge["bins"][7]
check("L7b the clamp is visible THROUGH the envelope: the last bin holds two",
      edge_counts == [1, 1, 1, 1, 1, 1, 1, 2]
      and last[2] == 7.0 and last[3] == 8.0
      and edge["visible"] == 9 and edge["ranges"] == 8 and edge["gaps"] == 0,
      str(edge_counts))
print("      GOLDEN edge counts=%s visible=%d ranges=%d lastMin=%g lastMax=%g"
      % (edge_counts, edge["visible"], edge["ranges"], last[2], last[3]))

# -------------------------------------------------------------------- L8
# R591/R593: a 1 kS/s dial decimates the 3700 Hz board grid by D = 4, and
# the decimated sample sits at the GROUP CENTRE, not at its first raw
# sample. X0 carries that offset structurally.
BOARD = 3700.0
dials = ((1000.0, 4, 925.0), (100.0, 37, 100.0), (50.0, 74, 50.0))
for dial, D, eff in dials:
    assert math.ceil(BOARD / dial) == D
    assert BOARD / D == eff
x0_1k = ((4 - 1) / 2.0) / BOARD
# The first draft of this law carried a garbage third clause and this
# mirror caught it before a line of C# existed. The REAL non-obvious
# fact, measured not assumed: the decimated period D/3700 is BIT-EQUAL
# to 1/effectiveRate for every supported dial -- the two ways a caller
# might compute Dx cannot disagree.
check("L8 X0 IS the group-centre offset; D=1 puts it at zero; "
      "Dx = D/3700 is bit-equal to 1/effectiveRate",
      abs(x0_1k - 0.0004054054054054054) < 1e-18
      and ((1 - 1) / 2.0) / BOARD == 0.0
      and all((D / BOARD) == (1.0 / eff) for _, D, eff in dials))
print("      GOLDEN X0 at the 1 kS/s dial: %.17g s   Dx: %.17g s"
      % (x0_1k, 1.0 / 925.0))

# -------------------------------------------------------------------- L9
# Build's own refusals, read from the shipped source: a null record, an
# invalid viewport, and a bin count outside 1..MaxBins.
ok_rec = UniformAnalog(0.0, 1.0, [0.0, 1.0, 2.0, 3.0])
ok_view = Viewport(0.0, 3.0, -1.0, 1.0)


def build_guard(rec, view, bins):
    if rec is None:
        raise ValueError("record")
    if not view.is_valid:
        raise ValueError("Invalid viewport.")
    if bins < 1 or bins > MAX_BINS:
        raise ValueError("binCount")
    return build_envelope(rec.x_at, [rec.y_at(i) for i in range(rec.count)],
                          [rec.break_before(i) for i in range(rec.count)],
                          view, bins)


check("L9 Build refuses a null record, an invalid viewport and a bad bin count",
      refused(lambda: build_guard(None, ok_view, 4))
      and refused(lambda: build_guard(ok_rec, Viewport(0.0, 0.0, -1.0, 1.0), 4))
      and refused(lambda: build_guard(ok_rec, ok_view, 0))
      and refused(lambda: build_guard(ok_rec, ok_view, MAX_BINS + 1))
      and build_guard(ok_rec, ok_view, MAX_BINS)["visible"] == 4
      and build_guard(ok_rec, ok_view, 1)["visible"] == 4)

print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED: %s" % (len(FAIL), PASSED[0], ", ".join(FAIL)))
    raise SystemExit(1)
print("RESULT: PASS — all %d laws" % PASSED[0])
raise SystemExit(0)
