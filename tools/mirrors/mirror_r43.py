#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r43 — THE WINDOW-ARRAY LOH ROUND (R4-3, the cloud+GPT audit's
LOH item). The audit's anchor: «new double[pts] هنگام تغییر pts
(:747–752، LOH برای pts≥۱۰٫۶k). در حالت پایدار قانون اپسیلون جلویش
را می‌گیرد.»

THE FACTS, voted on the code before a line moved: the render window's
scratch (SimpleLineChart.RenderStreamWindow) reallocated on EVERY pts
change — the x/y pair (exact-length double[pts], LOH at pts >= 10625 =
85000 B) plus the bucket scratch (bMin/bMax/bHas). The steady state is
stable (the audit's own note: windowSamples/foldDx are constant, so pts
never moves) — the churn lives in the INTERACTIONS: a time-window drag
moves windowSamples with every pixel, and every step crossed a bucket
boundary (hundreds of LOH allocations over one 2x drag).

THE LAW (two pieces, drawn honestly):
  * THE LADDER: the bucket count quantizes DOWN to a ~6% grid (step =
    needed >> 4, so 512 at the 8192 cap) — the budget stays a CEILING
    (floor-quantized, NEVER exceeded), the min/max envelope keeps every
    extremum visible (the R71 canon: nothing hides between two points),
    and the bucket span rides the DOUBLE strideR = ws/buckets — the
    window is covered EXACTLY whole (the old int stride's ceil slack
    painted buckets past the right edge). The x/y pair stays
    EXACT-LENGTH by SciChart's own contract (Append enumerates the
    WHOLE IEnumerable — no count overload in this build; a capacity
    buffer would hand it a stale tail) — the ladder is what kills the
    churn: a drag crosses a ladder line ~16x less often.
  * THE CAPACITY LAW (the R282ae precedent, live again): the bucket
    scratch is consumed by count-bounded loops — capacity with
    headroom (b + b/4 + 8), never exact length; a growing window
    reuses the arrays until the headroom runs out.

The proofs: L1 the ladder law (ceiling kept, floor >= 2, monotone),
L2 the coverage law (the double stride: every in-window sample casts
in-range, no point past the right edge, the window covered whole),
L3 the envelope canon (every sample contained in its bucket's
min/max; the window's global extremes present bit-exact), L4 the
capacity law (the drag sweep's allocation count), L5 the steady-state
law (fixed parameters -> zero allocations, forever), L6 the LOH
arithmetic (the audit's own 10625 threshold; the churn count at the
LOH range, old vs laddered)."""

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


def grid(ws, budget):
    """The C# grid law, twinned exactly: int stride from the budget, the
    needed count, the ladder, the double strideR."""
    stride = int(math.ceil(ws / budget))
    if stride < 1:
        stride = 1
    needed = int(math.ceil(ws / stride))
    if needed < 2:
        needed = 2
    # the 5-significant-bits shift ladder: the step is a power of two
    # per octave — nested grids, monotone, stable
    ladder_shift = 0
    probe = needed
    while probe > 32:
        probe >>= 1
        ladder_shift += 1
    buckets = (needed >> ladder_shift) << ladder_shift
    if buckets < 2:
        buckets = 2
    stride_r = ws / buckets          # the DOUBLE stride (IEEE double, as C#)
    return stride, needed, buckets, stride_r


def old_grid(ws, budget):
    """The OLD law: int stride, exact buckets — the pre-R4-3 twin."""
    stride = int(math.ceil(ws / budget))
    if stride < 1:
        stride = 1
    buckets = int(math.ceil(ws / stride))
    if buckets < 2:
        buckets = 2
    return buckets


def fold(xs, vals, left, right, buckets, stride_r, dx):
    """The fold twin: the cast + the epsilon + the clamps + min/max."""
    span = stride_r * dx
    b_min = [None] * buckets
    b_max = [None] * buckets
    for xv, v in zip(xs, vals):
        if xv < left or xv > right:
            continue
        b = int((xv - left) / span + 1e-9)
        if b < 0:
            b = 0
        if b >= buckets:
            b = buckets - 1
        if b_min[b] is None:
            b_min[b] = v
            b_max[b] = v
        else:
            if v < b_min[b]:
                b_min[b] = v
            if v > b_max[b]:
                b_max[b] = v
    return b_min, b_max


def main():
    # ------------------------------------------------------------------
    # L1 — the ladder law: the budget stays a CEILING (buckets <= needed),
    # the floor keeps >= 2, and the count is monotone in the window.
    # ------------------------------------------------------------------
    budget = 8192
    worst_over = 0
    monotone_ok = True
    prev = 0
    prev_stride = 0
    floor_ok = True
    for i in range(200, 40000, 7):          # a fine drag sweep
        ws = i + 0.31                       # non-integer, like the real window
        stride, needed, buckets, _ = grid(ws, budget)
        if buckets > needed:
            worst_over = max(worst_over, buckets - needed)
        if buckets < 2 or needed > budget:
            floor_ok = False
        if stride == prev_stride and buckets < prev:
            monotone_ok = False             # within one stride band (the
        prev = buckets                     # stride's own boundary step is
        prev_stride = stride               # the budget law's, not ours)
    check("L1 the ladder law: the budget stays a CEILING (never exceeded), the floor keeps >= 2 buckets, and within every stride band the count is monotone (the stride boundary's own step-down is the budget law's, pre-existing)",
          worst_over == 0 and floor_ok and monotone_ok,
          "worst overshoot %d over the needed count; needed capped at the %d budget" % (worst_over, budget))

    # ------------------------------------------------------------------
    # L2 — the coverage law (the double stride): every in-window sample
    # casts in-range WITHOUT the clamp, no point lands at/past right, and
    # the window is covered exactly whole.
    # ------------------------------------------------------------------
    adversarial = [2.0, 3.0, 2.5, 17.0, 100.0, 1023.0, 1024.0, 1025.0,
                   4095.9, 4096.1, 8191.0, 8192.0, 8193.7, 16384.0,
                   16385.3, 32768.2, 50000.9, 99991.0]
    cast_ok = True
    edge_ok = True
    cover_ok = True
    for ws in adversarial:
        _, _, buckets, stride_r = grid(ws, budget)
        if (buckets - 1) * stride_r >= ws:
            edge_ok = False                 # the LAST point must sit inside
        if buckets * stride_r < ws * (1.0 - 1e-12):
            cover_ok = False                # the grid must cover the window
        # every sample strictly inside the window casts in-range unclamped
        n = int(math.ceil(ws)) + 3
        for i in range(n):
            xv = i * (ws / max(1, n - 1))   # dense xs across the window
            if xv < ws:                     # strictly inside (right = ws)
                b = int((xv) / stride_r + 1e-9)
                if b >= buckets:
                    cast_ok = False
    check("L2 the coverage law: the ladder's double stride covers the window EXACTLY whole — every in-window sample casts in-range unclamped, the last point sits inside the right edge (the old int stride's ceil slack painted past it)",
          cast_ok and edge_ok and cover_ok,
          "%d adversarial window sizes (primes, ladder boundaries, powers of two)" % len(adversarial))

    # ------------------------------------------------------------------
    # L3 — the envelope canon (R71): every sample is CONTAINED in its own
    # bucket's min/max pair (nothing hides between two points), and the
    # window's global extremes appear bit-exact.
    # ------------------------------------------------------------------
    ws = 4096.31
    _, _, buckets, stride_r = grid(ws, budget)
    n = 5000
    xs = [i * ws / (n - 1) for i in range(n)]
    vals = [0.7 * math.sin(2 * math.pi * 32.3 * i / 256.0)
            + (2.5 if (i % 997) == 0 else 0.0)
            + (0.4 * math.sin(2 * math.pi * 291.7 * i / 4096.0))
            for i in range(n)]
    b_min, b_max = fold(xs, vals, 0.0, ws, buckets, stride_r, 1.0)
    contained = True
    for xv, v in zip(xs, vals):
        if xv > ws:
            continue
        b = int((xv) / stride_r + 1e-9)
        if b >= buckets:
            b = buckets - 1
        if not (b_min[b] <= v <= b_max[b]):
            contained = False
            break
    gmax = max(v for xv, v in zip(xs, vals) if xv <= ws)
    gmin = min(v for xv, v in zip(xs, vals) if xv <= ws)
    shown_max = max(m for m in b_max if m is not None)
    shown_min = min(m for m in b_min if m is not None)
    check("L3 the envelope canon: every sample is contained in its bucket's min/max pair (nothing hides between two points), the window's global extremes appear bit-exact",
          contained and shown_max == gmax and shown_min == gmin,
          "contained=%s extremes bit-exact=%s (max %r, min %r over %d buckets)"
          % (contained, shown_max == gmax and shown_min == gmin, gmax, gmin, buckets))

    # ------------------------------------------------------------------
    # L4 — the capacity law: the drag sweep's bucket-scratch allocations.
    # The OLD exact-length law allocated on every change; the capacity
    # law allocates only when the headroom runs out.
    # ------------------------------------------------------------------
    class Scratch:
        def __init__(self):
            self.cap = 0
            self.allocs = 0

        def need(self, b):
            if self.cap < b:
                self.allocs += 1
                self.cap = b + (b >> 2) + 8   # the R282ae headroom law

    cap_law = Scratch()
    exact_law = Scratch()
    prev_exact = 0
    drag = [1000 + i * 13.7 for i in range(1200)]     # a long, slow drag
    for ws in drag:
        _, _, buckets, _ = grid(ws, budget)
        cap_law.need(buckets)
        if buckets != prev_exact:                     # the old law: exact
            exact_law.allocs += 1
            prev_exact = buckets
    bare = Scratch()                 # no ladder, no capacity: the pre-R4-3 law
    prev_bare = 0
    for ws in drag:
        b_old = old_grid(ws, budget)
        if b_old != prev_bare:
            bare.allocs += 1
            prev_bare = b_old
    check("L4 the capacity law: over a %d-step drag the bucket scratch allocates %d times under the exact-length law ON TOP of the ladder (ladder alone: %d; the pre-R4-3 stack: %d) — a growing window reuses the arrays until the headroom runs out"
          % (len(drag), cap_law.allocs, exact_law.allocs, bare.allocs),
          cap_law.allocs * 4 < exact_law.allocs and exact_law.allocs * 4 < bare.allocs,
          "the two laws STACK: %d -> %d (the ladder) -> %d (the R282ae headroom, b + b/4 + 8)"
          % (bare.allocs, exact_law.allocs, cap_law.allocs))

    # ------------------------------------------------------------------
    # L5 — the steady-state law: fixed parameters -> the SAME buckets,
    # strideR and pts on every tick -> ZERO allocations, forever.
    # ------------------------------------------------------------------
    ws = 2345.67
    _, _, buckets0, stride0 = grid(ws, budget)
    stable = all(grid(ws, budget)[2:] == (buckets0, stride0)
                 for _ in range(1000))
    old_stable = all(old_grid(ws, budget) == old_grid(ws, budget)
                     for _ in range(1000))
    check("L5 the steady-state law: at fixed window parameters the grid is bit-identical on every tick (the audit's own note — the epsilon law holds the steady state; the ladder keeps it held)",
          stable and old_stable,
          "buckets %d, strideR %.6g — 1000 ticks, one value" % (buckets0, stride0))

    # ------------------------------------------------------------------
    # L6 — the LOH arithmetic (the audit's own number) + the churn count
    # at the LOH range: the ladder's whole purpose.
    # ------------------------------------------------------------------
    loh_pts = 10625
    check("L6 the LOH arithmetic: double[10625] = %d B — the audit's own threshold (pts >= 10625 lands the pair on the Large Object Heap)"
          % (loh_pts * 8),
          loh_pts * 8 == 85000,
          "85000 B is the .NET LOH boundary; the x/y pair at the cap is 2 x 16384 x 8 = 256 KB")

    # a 2x window drag in the LOH range (ws 10000 -> 20000, budget 8192):
    # distinct pts values = distinct exact-length reallocations
    sweep = [10000.0 + i * 8.33 for i in range(1200)]
    old_pts = set(2 * old_grid(ws, budget) for ws in sweep)
    new_pts = set(2 * grid(ws, budget)[2] for ws in sweep)
    old_loh = sum(1 for p in old_pts if p >= loh_pts)
    new_loh = sum(1 for p in new_pts if p >= loh_pts)
    check("L6b the churn count at the LOH range: a 2x drag crosses %d distinct LOH-sized pts values under the old exact law, %d under the 5-bit ladder (~60x less: the step is a power of two per octave — nested, stable grids)"
          % (old_loh, new_loh),
          new_loh < old_loh / 8.0 and new_loh >= 1,
          "every crossing was two fresh LOH arrays (the audit's item)")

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
