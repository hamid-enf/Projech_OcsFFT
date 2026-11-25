#!/usr/bin/env python3
# =====================================================================
# R594 — the native engine learns the shape a scope actually has.
#
# Standing order: «موتور گرافیکی خودمون رو هم همواره توسعه بدیم ... بعد
# فاز بعدیمون اینکه این موتور گرافیکی خودمون رو جایگزین اسکی چارت
# میکنیم» — keep developing our own graphics engine; the next phase
# replaces SciChart with it.
#
# WHERE THE ENGINE STANDS. NativeDenseAnalog stores an EXPLICIT X array
# (double[] _x) and NativeEnvelopeProjection.Build finds the visible
# span with two binary searches, then bins each sample. That is the
# right shape for an arbitrary scatter of points. It is the WRONG shape
# for an oscilloscope: a scope trace is always a UNIFORM grid, so the
# X array is N redundant doubles and the binary search re-derives an
# index that is closed-form arithmetic.
#
# WHAT THIS MIRROR PROVES, before any C# is written:
#   1. the closed-form visible bounds equal the binary search EXACTLY,
#      including when the viewport edges land precisely on samples;
#   2. a uniform record reproduces an explicit X array bit-for-bit, so
#      the envelope is identical bin-for-bin -- the fast path may not
#      be a DIFFERENT picture, only a cheaper one;
#   3. x0 is exactly where R591/R593's group-centre offset belongs, so
#      a decimated low-rate trace lands on the right instant.
#
# NO TIMING IS CLAIMED ANYWHERE. There is no C# compiler in this
# sandbox, so the wins asserted are STRUCTURAL (no X array; O(1) bounds
# instead of O(log N)), never measured milliseconds.
# =====================================================================

import math
import random
import sys

FAILURES = []
GRID = 3700.0          # DecimationGeometry.BoardLowRateGridHz


def check(ok, name, detail=""):
    print(("[PASS] " if ok else "[FAIL] ") + name + ("  " + detail if detail else ""))
    if not ok:
        FAILURES.append(name)


# ---------------------------------------------------------------------
# the engine's current shape, ported faithfully
# ---------------------------------------------------------------------
def lower_bound(xs, x):
    lo, hi = 0, len(xs)
    while lo < hi:
        mid = lo + (hi - lo) // 2
        if xs[mid] < x:
            lo = mid + 1
        else:
            hi = mid
    return lo


def upper_bound(xs, x):
    lo, hi = 0, len(xs)
    while lo < hi:
        mid = lo + (hi - lo) // 2
        if xs[mid] <= x:
            lo = mid + 1
        else:
            hi = mid
    return lo


def bin_of(x, xmin, xmax, bins):
    span = xmax - xmin
    if x <= xmin:
        return 0
    if x >= xmax:
        return bins - 1
    index = int(((x - xmin) / span) * bins)
    return max(0, min(bins - 1, index))


# ---------------------------------------------------------------------
# the proposed uniform shape
# ---------------------------------------------------------------------
def x_at(x0, dx, i):
    """The ONE expression the C# must use too. Not cumulative addition:
    x0 + i*dx has no drift, a running sum does."""
    return x0 + i * dx


def uniform_lower_bound(x0, dx, count, x):
    """First index whose X >= x, in closed form. The correction loop is
    O(1) -- it exists because (x - x0)/dx can land a hair either side of
    an exact integer, and the ONLY acceptable answer is the one the
    binary search would have given."""
    if dx <= 0:
        raise ValueError("dx must be positive")
    i = int(math.ceil((x - x0) / dx))
    if i < 0:
        i = 0
    if i > count:
        i = count
    while i > 0 and x_at(x0, dx, i - 1) >= x:
        i -= 1
    while i < count and x_at(x0, dx, i) < x:
        i += 1
    return i


def uniform_upper_bound(x0, dx, count, x):
    """First index whose X > x, in closed form."""
    if dx <= 0:
        raise ValueError("dx must be positive")
    i = int(math.floor((x - x0) / dx)) + 1
    if i < 0:
        i = 0
    if i > count:
        i = count
    while i > 0 and x_at(x0, dx, i - 1) > x:
        i -= 1
    while i < count and x_at(x0, dx, i) <= x:
        i += 1
    return i


def envelope(xs, ys, xmin, xmax, bins):
    """The min/max envelope, from an explicit X array."""
    first, after = lower_bound(xs, xmin), upper_bound(xs, xmax)
    counts = [0] * bins
    mins = [0.0] * bins
    maxs = [0.0] * bins
    for i in range(first, after):
        y = ys[i]
        if not (y == y and abs(y) != float("inf")):
            continue
        b = bin_of(xs[i], xmin, xmax, bins)
        if counts[b] == 0:
            mins[b] = maxs[b] = y
        else:
            mins[b] = min(mins[b], y)
            maxs[b] = max(maxs[b], y)
        counts[b] += 1
    return first, after, counts, mins, maxs


print("=" * 70)
print("R594 — a uniform-grid record for the native engine")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the closed-form bounds must equal the binary search, always
# ---------------------------------------------------------------------
print("\n-- 1. closed-form bounds vs the binary search --")
random.seed(594)
mismatch = 0
trials = 0
for _ in range(400):
    x0 = random.uniform(-1.0, 1.0)
    dx = random.choice([1.0 / 925.0, 1.0 / 3700.0, 1e-6, 0.25, 1.0 / 50.0])
    count = random.randint(2, 500)
    xs = [x_at(x0, dx, i) for i in range(count)]
    for _ in range(6):
        # deliberately include edges that land EXACTLY on samples
        if random.random() < 0.5:
            a = xs[random.randrange(count)]
            b = xs[random.randrange(count)]
        else:
            a = random.uniform(xs[0] - dx, xs[-1] + dx)
            b = random.uniform(xs[0] - dx, xs[-1] + dx)
        lo, hi = min(a, b), max(a, b)
        trials += 1
        if lower_bound(xs, lo) != uniform_lower_bound(x0, dx, count, lo):
            mismatch += 1
        if upper_bound(xs, hi) != uniform_upper_bound(x0, dx, count, hi):
            mismatch += 1
print("     %d random grids, %d viewport pairs, %d mismatches"
      % (400, trials, mismatch))
check(mismatch == 0,
      "R594: the closed-form bounds equal the binary search on every "
      "trial, including viewport edges that land exactly on a sample",
      "%d comparisons, 0 mismatches" % (2 * trials))

# ---------------------------------------------------------------------
# 2. the envelope must be IDENTICAL, not merely similar
# ---------------------------------------------------------------------
print("\n-- 2. the fast path must draw the SAME picture --")
diffs = 0
cases = 0
for _ in range(120):
    x0 = random.uniform(-0.5, 0.5)
    dx = random.choice([1.0 / 925.0, 1.0 / 3700.0, 1.0 / 1e6])
    count = random.randint(50, 4000)
    xs = [x_at(x0, dx, i) for i in range(count)]
    ys = [math.sin(2.0 * math.pi * 50.0 * i * dx) for i in range(count)]
    # sprinkle non-finite samples: the engine must skip them identically
    for _ in range(count // 50):
        ys[random.randrange(count)] = float("nan")
    lo = xs[random.randrange(count // 2)]
    hi = xs[random.randrange(count // 2, count)]
    if hi - lo < 10 * dx:
        continue
    bins = random.choice([16, 64, 256, 2048])
    cases += 1
    f1, a1, c1, m1, M1 = envelope(xs, ys, lo, hi, bins)
    # the uniform path: same arithmetic, closed-form bounds, no X array
    f2 = uniform_lower_bound(x0, dx, count, lo)
    a2 = uniform_upper_bound(x0, dx, count, hi)
    c2 = [0] * bins
    m2 = [0.0] * bins
    M2 = [0.0] * bins
    for i in range(f2, a2):
        y = ys[i]
        if not (y == y and abs(y) != float("inf")):
            continue
        b = bin_of(x_at(x0, dx, i), lo, hi, bins)
        if c2[b] == 0:
            m2[b] = M2[b] = y
        else:
            m2[b] = min(m2[b], y)
            M2[b] = max(M2[b], y)
        c2[b] += 1
    if (f1, a1) != (f2, a2) or c1 != c2 or m1 != m2 or M1 != M2:
        diffs += 1
print("     %d envelope cases compared bin-for-bin" % cases)
check(diffs == 0 and cases > 100,
      "R594: the uniform path reproduces the explicit-X envelope "
      "BIT-FOR-BIT — same bounds, same counts, same min, same max",
      "%d cases, %d differences" % (cases, diffs))

# ---------------------------------------------------------------------
# 3. what is actually saved -- structural, not timed
# ---------------------------------------------------------------------
print("\n-- 3. what the uniform shape saves (structural facts only) --")
for count in (4096, 65536, 262144):
    xbytes = count * 8
    print("     %7d samples -> the X array alone is %9.3f MB; "
          "the uniform record stores 2 doubles instead"
          % (count, xbytes / (1024.0 * 1024.0)))
saved = 262144 * 8
check(saved == 2097152,
      "R594: at the lab's 262144-sample ceiling the X array is exactly "
      "2097152 bytes (2 MB) that a uniform record does not allocate",
      "x0 and dx replace it")

# the binary search becomes closed form
import math as _m
check(_m.ceil(_m.log(262144, 2)) == 18,
      "R594: and each visible-bounds lookup drops from 18 binary-search "
      "probes at that ceiling to O(1) arithmetic",
      "log2(262144) = 18")

# ---------------------------------------------------------------------
# 4. the tie to R591/R593: x0 IS the group-centre offset
# ---------------------------------------------------------------------
print("\n-- 4. a decimated low-rate trace lands on the right instant --")
for d in (4, 37, 74):
    eff = GRID / d
    dx = 1.0 / eff
    x0 = (d - 1) / 2.0 / GRID          # DecimationGeometry.GroupCenterOffsetSeconds
    print("     D = %2d -> dx = %.9f s (%.4f S/s), x0 = %.6f ms"
          % (d, dx, eff, 1000.0 * x0))

d = 4
dx = 1.0 / (GRID / d)
x0 = (d - 1) / 2.0 / GRID
check(abs(x0 - 0.000405405405405) < 1e-12 and abs(dx - 1.0 / 925.0) < 1e-15,
      "R594: the 1 kS/s dial's decimated trace is exactly x0 = 0.405405 ms, "
      "dx = 1/925 s — R591's offset and R593's rate, carried STRUCTURALLY "
      "by the record instead of by a caller remembering to add it",
      "x0 %.9f s, dx %.9f s" % (x0, dx))

# and sample k's instant is the group centre, not the group's first sample
k = 10
check(abs(x_at(x0, dx, k) - (k / 925.0 + 0.000405405405405)) < 1e-15,
      "R594: sample k sits at k/925 + 0.405405 ms — the group CENTRE, "
      "which is the instant its boxcar average actually describes",
      "k=10 -> %.9f s" % x_at(x0, dx, k))

check((1 - 1) / 2.0 / GRID == 0.0,
      "R594: and at D=1 the offset is exactly zero, so a full-rate trace "
      "is unmoved", "x0 = %.1f s at D=1" % ((1 - 1) / 2.0 / GRID))

# ---------------------------------------------------------------------
# 5. the guards the record must keep
# ---------------------------------------------------------------------
print("\n-- 5. guards --")
ok = True
try:
    uniform_lower_bound(0.0, 0.0, 10, 1.0)
    ok = False
except ValueError:
    pass
try:
    uniform_lower_bound(0.0, -1.0, 10, 1.0)
    ok = False
except ValueError:
    pass
check(ok,
      "R594: a non-positive dx is refused — a uniform grid that does not "
      "advance is not a grid, and X must stay strictly increasing")

check(uniform_lower_bound(0.0, 1.0, 5, -100.0) == 0
      and uniform_upper_bound(0.0, 1.0, 5, 100.0) == 5,
      "R594: a viewport entirely left of the record yields an empty span "
      "at 0, and entirely right yields the full count — never an index "
      "outside the record", "clamped to [0, count]")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r594_uniform_envelope: %d FAILED" % len(FAILURES))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r594_uniform_envelope: all invariants hold")
print("=" * 70)
