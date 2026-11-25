#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f13 — the GPT-F13 twin: the append point cap.

The C# law (this round):
  * budget:N was never a final point cap. The arm clamped the fold's
    BUCKET count while its log said "pts/line" — the min/max envelope
    sends TWO points per bucket, so budget:2048 handed SciChart up to
    4096 points — and the static/file/trigger/X-Y/heal handoffs rode
    ScopeMaxPointsPerRender with NO cap at all (up to 2,000,000 points
    per Append).
  * THE LAW: MaxAppendPoints — POINTS, enforced at the chart's ONE
    Append boundary (AppendCapped); MaxBuckets = floor(cap/2) inside
    RenderStreamWindow (the term separation); a cap below the envelope's
    4-point floor is REFUSED at parse; a sorted over-cap handoff re-folds
    min/max (the envelope of an envelope preserves every extremum); an
    unsorted one stride-samples its pairs in lockstep; the heal allocates
    ONE budget across its epochs (proportional, floored at a pair).

Proofs:
  P1  the parse — every grammar verdict (refusals named, never defaults)
  P2  the re-fold — extremes EXACT on random data (planted extrema
      survive), output <= cap, the pair shape, the left-edge x
  P3  the OLD-law counterfactual, by number — the budget-as-buckets
      arithmetic handed ~2x the cap; the term-separated law honors it
  P4  the holes — an empty bucket stays an honest NaN pair; a mixed
      bucket shows its real points
  P5  the X-Y stride-sample — pairs in lockstep, never folded
  P6  the heal's allocation — the bounds + the proportionality
  P7  the boundary itself — a fake series twin: every mode capped, the
      fitting/off handoffs EXACT, the 2,000,000-point static handoff
      clamped, the stub passes
  P8  the render arithmetic sweep — the ladder + the 2-bucket floor +
      the floor(cap/2) ceiling keep pts <= budget for every budget >= 4
"""

import math
import random
import sys

DEFAULT_PROBE_CAP = 2048
ENVELOPE_FLOOR_POINTS = 4


def parse(sink_mode):
    """The twin of AppendPointCap.Parse (Core/Streams/AppendPointCap.cs)."""
    if sink_mode is None:
        return 0
    mode = sink_mode.strip().lower()
    if mode == "budget":
        return DEFAULT_PROBE_CAP
    if not mode.startswith("budget:"):
        return 0
    body = mode[len("budget:"):].strip()
    try:
        n = int(body)
    except ValueError:
        return 0          # refused: garbage is never a default
    if n < ENVELOPE_FLOOR_POINTS:
        return 0          # refused: below the envelope's own line floor
    return n


def fold_envelope(xs, ys, max_append_points):
    """The twin of AppendPointCap.FoldEnvelope (sorted handoffs)."""
    n = len(xs)
    if max_append_points < 2:
        max_append_points = 2
    buckets = max(1, max_append_points // 2)
    if buckets > n:
        buckets = n
    stride = (n + buckets - 1) // buckets
    actual = (n + stride - 1) // stride
    ox = [0.0] * (actual * 2)
    oy = [0.0] * (actual * 2)
    for b in range(actual):
        start = b * stride
        end = min(start + stride, n)
        lo = float("inf")
        hi = float("-inf")
        has = False
        for i in range(start, end):
            v = ys[i]
            if v != v:            # NaN — a hole is never an extremum
                continue
            if v < lo:
                lo = v
            if v > hi:
                hi = v
            has = True
        bx = xs[start]
        ox[b * 2] = bx
        ox[b * 2 + 1] = bx
        if has:
            oy[b * 2] = lo
            oy[b * 2 + 1] = hi
        else:
            oy[b * 2] = float("nan")
            oy[b * 2 + 1] = float("nan")
    return ox, oy


def stride_sample(xs, ys, max_append_points):
    """The twin of AppendPointCap.StrideSample (unsorted X-Y handoffs)."""
    n = len(xs)
    if max_append_points < 1:
        max_append_points = 1
    stride = (n + max_append_points - 1) // max_append_points
    if stride < 1:
        stride = 1
    return xs[::stride], ys[::stride]


class HealAllocator(object):
    """The twin of AppendPointCap.HealAllocator."""

    def __init__(self, max_append_points, total_span):
        self._remaining_points = max(2, max_append_points) if max_append_points >= 2 else 2
        self._remaining_span = max(0, total_span)

    def next(self, epoch_span):
        if epoch_span < 0:
            epoch_span = 0
        alloc = 2
        if self._remaining_span > 0 and self._remaining_points > 2:
            alloc = int(self._remaining_points * epoch_span / self._remaining_span)
            if alloc < 2:
                alloc = 2
            if alloc > self._remaining_points:
                alloc = self._remaining_points
        elif self._remaining_points > 0:
            alloc = min(2, self._remaining_points)
        self._remaining_points -= alloc
        if self._remaining_points < 0:
            self._remaining_points = 0
        self._remaining_span -= epoch_span
        if self._remaining_span < 0:
            self._remaining_span = 0
        return alloc


def render_points(window_samples, budget):
    """The twin of RenderStreamWindow's budget arithmetic (GPT-F13 +
    R4-3's ladder): maxBuckets = max(2, floor(budget/2)); the stride and
    bucketsNeeded ceils; the ladder keeps the 5 most significant bits;
    the 2-bucket floor; pts = 2*buckets."""
    max_buckets = max(2, budget // 2)
    stride = int(math.ceil(window_samples / max_buckets))
    if stride < 1:
        stride = 1
    buckets_needed = int(math.ceil(window_samples / stride))
    if buckets_needed < 2:
        buckets_needed = 2
    ladder_shift = 0
    probe = buckets_needed
    while probe > 32:
        probe >>= 1
        ladder_shift += 1
    buckets = (buckets_needed >> ladder_shift) << ladder_shift
    if buckets < 2:
        buckets = 2
    return 2 * buckets


def render_points_old(window_samples, budget):
    """The OLD law (the pre-F13 shape): the budget used AS the bucket
    count — the unit conflation the report caught."""
    stride = int(math.ceil(window_samples / max(2, budget)))
    if stride < 1:
        stride = 1
    buckets_needed = int(math.ceil(window_samples / stride))
    if buckets_needed < 2:
        buckets_needed = 2
    return 2 * buckets_needed


class FakeSeries(object):
    """The Append boundary twin: records every handoff's length."""

    def __init__(self, cap):
        self.cap = cap
        self.handoffs = []          # (mode, length)
        self.violations = 0

    def append_capped(self, xs, ys, unsorted, mode):
        """The twin of SimpleLineChart.AppendCapped."""
        n = len(xs)
        if self.cap > 0 and n > self.cap:
            if unsorted:
                fx, fy = stride_sample(xs, ys, self.cap)
            else:
                fx, fy = fold_envelope(xs, ys, self.cap)
            self.handoffs.append((mode, len(fx)))
            if len(fx) > self.cap:
                self.violations += 1
            return
        self.handoffs.append((mode, n))
        if self.cap > 0 and n > self.cap:
            self.violations += 1


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    rng = random.Random(20261013)

    # P1: the parse ----------------------------------------------------
    ok &= check("P1 the parse — a bare budget arms at the default probe; N >= 4 arms at N POINTS; a cap below the envelope's 4-point floor is REFUSED; garbage is never a default",
                parse(None) == 0 and parse("") == 0 and parse("off") == 0 and parse("drop") == 0
                and parse("budget") == 2048 and parse("budget:4096") == 4096
                and parse("Budget: 8192 ") == 8192
                and parse("budget:3") == 0 and parse("budget:2") == 0
                and parse("budget:-8") == 0 and parse("budget:2o48") == 0
                and parse("budget:4") == 4 and parse("budgetx") == 0)

    # P2: the re-fold's exactness ---------------------------------------
    p2 = True
    for trial in range(200):
        n = rng.randint(2, 4000)
        cap = rng.choice([4, 8, 64, 256, 1024, 2048])
        ys = [rng.uniform(-1, 1) for _ in range(n)]
        if n >= 3:
            ys[rng.randrange(n)] = -7.5      # planted extremes
            ys[rng.randrange(n)] = 9.25
        xs = [0.001 * i for i in range(n)]
        ox, oy = fold_envelope(xs, ys, cap)
        src_min = min(ys)
        src_max = max(ys)
        out_min = min(v for v in oy if v == v)
        out_max = max(v for v in oy if v == v)
        p2 &= (len(ox) == len(oy) and len(ox) <= cap and len(ox) % 2 == 0
               and out_min == src_min and out_max == src_max
               and ox[0] == xs[0])
        # the pair shape: both points of a pair share the bucket's own x
        for b in range(len(ox) // 2):
            p2 &= (ox[b * 2] == ox[b * 2 + 1])
    ok &= check("P2 the re-fold — 200 random shapes: every planted extremum survives exactly, the output honors the cap, and every pair shares its bucket's own left-edge x",
                p2)

    # P3: the OLD-law counterfactual, by number --------------------------
    p3 = True
    for cap in (128, 2048, 4096):
        for ws in (104800, 2000000, 5000, 20):
            old = render_points_old(ws, cap)
            new = render_points(ws, cap)
            p3 &= (old > cap) if ws > cap else (old <= max(4, 2 * cap))
            p3 &= (new <= cap)
    # the report's own number: budget:2048 at the 1 s rung
    old_2048 = render_points_old(104800, 2048)
    new_2048 = render_points(104800, 2048)
    p3 &= (old_2048 == 4032 and new_2048 <= 2048)
    ok &= check("P3 the OLD-law counterfactual — the budget-as-buckets arithmetic handed %d points under a 2048 cap (the unit conflation); the term-separated law hands %d (<= the cap) across the cap/window sweep"
                % (old_2048, new_2048),
                p3, "old=%d new=%d" % (old_2048, new_2048))

    # P4: the holes ------------------------------------------------------
    xs = [float(i) for i in range(100)]
    ys = [float("nan")] * 100
    ys[50] = 5.0
    ox, oy = fold_envelope(xs, ys, 20)      # 10 buckets of 10
    hole_kept = any(oy[b * 2] != oy[b * 2] and oy[b * 2 + 1] != oy[b * 2 + 1] for b in range(len(oy) // 2))
    survivor = any(oy[b * 2] == 5.0 and oy[b * 2 + 1] == 5.0 for b in range(len(oy) // 2))
    ok &= check("P4 the hole law — an all-NaN bucket stays an honest NaN pair (a hole is data, not a zero) and a lone real point survives as its own pair",
                hole_kept and survivor and len(ox) <= 20,
                "hole=%r survivor=%r" % (hole_kept, survivor))

    # P5: the X-Y stride-sample ------------------------------------------
    pxs = [math.sin(0.01 * i) for i in range(3000)]
    pys = [math.sin(0.02 * i) for i in range(3000)]
    sx, sy = stride_sample(pxs, pys, 300)
    expected_stride = (3000 + 300 - 1) // 300
    lockstep = len(sx) == len(sy) and len(sx) <= 300 and len(sx) == len(range(0, 3000, expected_stride))
    for w, i in enumerate(range(0, 3000, expected_stride)):
        lockstep &= (sx[w] == pxs[i] and sy[w] == pys[i])
    # the unsorted path must NEVER fold (a fold would emit pairs: len % 2 == 0 with duplicated xs)
    folded_shape = all(sx[b * 2] == sx[b * 2 + 1] for b in range(len(sx) // 2)) and len(sx) % 2 == 0 and len(sx) > 2
    ok &= check("P5 the X-Y stride-sample — the pairs stay in lockstep (every sampled (x, y) is the source's own pair), the output honors the cap, and the unsorted path never folds",
                lockstep and not folded_shape, "len=%d" % len(sx))

    # P6: the heal's allocation -------------------------------------------
    p6 = True
    for trial in range(100):
        epochs = [rng.randint(1, 50000) for _ in range(rng.randint(1, 6))]
        cap = rng.choice([64, 2048, 8192])
        alloc = HealAllocator(cap, sum(epochs))
        total = 0
        for span in epochs:
            share = alloc.next(span)
            p6 &= (share >= 2 and share <= cap)
            total += share
        p6 &= (total <= cap + 2 * len(epochs))
    a = HealAllocator(2048, 99999)
    shares = [a.next(s) for s in (40000, 30000, 20000, 9999)]
    p6 &= (shares[0] > shares[3] and shares[0] >= 700)
    ok &= check("P6 the heal's allocation — every epoch keeps at least one pair, none exceeds the cap, the total stays under the cap plus one pair per epoch (100 random shapes), and the shares follow the spans",
                p6, "shares=%r" % (shares,))

    # P7: the boundary itself ----------------------------------------------
    cap = 2048
    chart = FakeSeries(cap)
    # the rolling window's own arithmetic output, handed over
    pts = render_points(104800, 16384)      # the unarmed spanBudget: the screen's 16384-pt ceiling
    chart.append_capped([0.0] * pts, [1.0] * pts, False, "rolling")
    # a 2,000,000-point static handoff (ScopeMaxPointsPerRender's envelope at the 1M preset)
    big = 2 * 1000000
    chart.append_capped([0.001 * i for i in range(big)], [1.0] * big, False, "static")
    # a small file view: fits, must be EXACT
    chart.append_capped(list(range(500)), [1.0] * 500, False, "static")
    # an over-cap X-Y handoff: stride-sampled, never folded
    chart.append_capped(pxs, pys, True, "parametric")
    # the heal: two epochs through the allocator
    h = HealAllocator(cap, 60000)
    for span in (40000, 20000):
        n = span
        share = h.next(n)
        if n > share:
            fx, fy = fold_envelope(list(range(n)), [1.0] * n, share)
            chart.append_capped(fx, fy, False, "heal")
        else:
            chart.append_capped(list(range(n)), [1.0] * n, False, "heal")
    # a SinkDrop-style 2-point stub: passes 1:1
    chart.append_capped([0.0, 1.0], [0.0, 1.0], False, "rolling")
    lengths = [n for _, n in chart.handoffs]
    ok &= check("P7 the boundary — every mode's handoff lands under the cap (rolling %d, the 2,000,000-pt static clamped to %d, the fitting 500-pt file EXACT, the X-Y stride-sampled, the heal allocated, the 2-pt stub 1:1) and NOTHING is silently dropped"
                % (lengths[0], lengths[1]),
                chart.violations == 0 and lengths[0] <= cap and lengths[1] <= cap and lengths[2] == 500
                and lengths[3] <= cap and all(l <= cap for l in lengths[4:-1]) and lengths[-1] == 2
                and len(lengths) == 7,   # rolling + big static + exact static + X-Y + two heal epochs + the stub
                "lengths=%r violations=%d" % (lengths, chart.violations))
    # the identity law: the arm OFF (or the payload fitting) hands over EXACT
    off = FakeSeries(0)
    off.append_capped(list(range(10000)), [1.0] * 10000, False, "static")
    ok &= check("P7b the identity law — with the arm OFF the boundary is exact (the instrument never changes the unarmed handoff)",
                off.handoffs == [("static", 10000)] and off.violations == 0)

    # P8: the render arithmetic sweep ----------------------------------------
    p8 = True
    for trial in range(2000):
        budget = rng.randint(4, 20000)
        ws = rng.uniform(2.0, 5e6)
        p8 &= (render_points(ws, budget) <= budget)
        p8 &= (render_points(ws, budget) >= 4)       # the line floor: one pair at each end
    ok &= check("P8 the render arithmetic sweep — 2000 random (budget >= 4, window) pairs: the ladder + the floor(cap/2) ceiling + the 2-bucket floor keep pts <= budget at every shape, and never below the 4-point line",
                p8)

    print()
    if not ok:
        print("RESULT: mirror_f13 FAILED")
        return 1
    print("RESULT: mirror_f13 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
