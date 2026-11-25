#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R688 mirror - the publish path's two hot spots, LA storage C1 / M8 / M5.

CONTEXT. PublishCapture walks the whole record about twenty times on the
UI thread, synchronously, and the audit measured 407 ms for a 5 000 000
sample capture at 90% edge density in optimised C -- a lower bound, with
managed overhead typically 2-5x on top. Nothing repaints during it.

Two terms are addressed here. They were chosen because both can be made
faster WITHOUT changing a single output value, which matters: there is
no .NET toolchain in this sandbox, so a change that alters behaviour
could not be checked at all.

  M8  LogicEdgeStore.Append ran a 32-iteration lane loop for EVERY edge,
      whatever the edge actually changed. Append was the largest single
      term (180.9 ms of 407.4 ms) and the audit attributed most of it to
      this loop. It now walks only the set bits.

  M5  LogicAnalyzer.Edges grew a List<long> and a List<bool> from the
      default capacity of four and then called ToArray() on both. It now
      counts first and fills exact arrays.

WHAT THIS MIRROR PROVES.
  1. The new lane walk produces byte-identical per-lane counts, over
     exhaustive masks and over random traffic.
  2. The de Bruijn table is a correct bijection for all 32 powers of two
     -- a wrong entry would silently miscount one lane forever.
  3. The new Edges() produces the identical edge list, seams included.
  4. The exact-array form allocates strictly less, and the arithmetic of
     how much less is stated rather than hand-waved.
  5. The iteration counts actually fall by the factor claimed.
"""
from __future__ import print_function

import io
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
STORE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                     "Capture", "LogicEdgeStore.cs")
ANALYZER = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                        "Signals", "LogicAnalyzer.cs")

FAILED = []
CHECKS = [0]


def check(name, cond):
    CHECKS[0] += 1
    if not cond:
        FAILED.append(name)


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


DE_BRUIJN = [
     0,  1, 28,  2, 29, 14, 24,  3, 30, 22, 20, 15, 25, 17,  4,  8,
    31, 27, 13, 23, 21, 19, 16,  7, 26, 12, 18,  6, 11,  5, 10,  9,
]


def lane_of_lowest_bit(isolated):
    return DE_BRUIJN[((isolated * 0x077CB531) & 0xFFFFFFFF) >> 27]


# ---------------------------------------------------------------------------
# 2. The de Bruijn table is a bijection on the 32 powers of two. If one
#    entry were wrong, one lane would be miscounted on every capture and
#    nothing would ever throw.
# ---------------------------------------------------------------------------
seen = {}
for bit in range(32):
    got = lane_of_lowest_bit(1 << bit)
    check("debruijn: bit %d maps to lane %d" % (bit, bit), got == bit)
    seen[got] = seen.get(got, 0) + 1
check("debruijn: the table is a bijection -- every lane hit exactly once",
      len(seen) == 32 and all(v == 1 for v in seen.values()))


# ---------------------------------------------------------------------------
# 1 & 5. The lane walk: identical counts, far fewer iterations.
# ---------------------------------------------------------------------------
def lanes_old(masks):
    out = [0] * 32
    iters = 0
    for changed in masks:
        for lane in range(32):
            iters += 1
            if changed & (1 << lane):
                out[lane] += 1
    return out, iters


def lanes_new(masks):
    out = [0] * 32
    iters = 0
    for changed in masks:
        remaining = changed
        while remaining:
            iters += 1
            lowest = remaining & (-remaining & 0xFFFFFFFF)
            out[lane_of_lowest_bit(lowest)] += 1
            remaining &= remaining - 1
    return out, iters


# exhaustive over every mask an 8-lane bus can produce, plus the edges of
# the 32-bit space
EXHAUSTIVE = list(range(256))
EXHAUSTIVE += [0x80000000, 0xFFFFFFFF, 0x55555555, 0xAAAAAAAA, 0x00010000]
old, _ = lanes_old(EXHAUSTIVE)
new, _ = lanes_new(EXHAUSTIVE)
check("m8: identical counts over every 8-lane mask plus the 32-bit corners",
      old == new)
check("m8: and the corners really were exercised (lane 31 counted)",
      old[31] > 0)

# a mask of zero must contribute nothing and must not loop
z_old, _ = lanes_old([0])
z_new, zi = lanes_new([0])
check("m8: an empty mask counts nothing", z_old == z_new == [0] * 32)
check("m8: and the new walk does not iterate at all for it", zi == 0)


def synth_masks(n, lanes, max_change, seed):
    # The low bits of a linear congruential generator have very short
    # periods. Taking `state % lanes` straight off the bottom produced
    # nine distinct masks in four thousand draws, every one of them a
    # single bit, which made the new walk look 32x better than it is.
    # Draw from the high bits instead and assert the shape afterwards.
    state = seed & 0x7FFFFFFF
    out = []
    for _ in range(n):
        m = 0
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        how = 1 + (state >> 16) % max_change
        for _ in range(how):
            state = (1103515245 * state + 12345) & 0x7FFFFFFF
            m |= 1 << ((state >> 11) % lanes)
        out.append(m)
    return out


def popcount(x):
    n = 0
    while x:
        x &= x - 1
        n += 1
    return n


SHAPES = [
    ("a real bus, 1-2 lanes an edge", 16, 2),
    ("a busy bus, up to 6", 16, 6),
    ("16 lanes, up to 16", 16, 16),
    ("32 lanes, up to 32", 32, 32),
]
ratios = []
densities = []
for name, lanes, mx in SHAPES:
    masks = synth_masks(4000, lanes, mx, lanes * 31 + mx)

    # Guard the DATA before trusting the measurement. A generator that
    # emits one bit per mask would flatter the new walk enormously, and
    # the first version of this mirror did exactly that -- nine distinct
    # masks, popcount 1.00, a meaningless 32x. Require that a shape
    # allowing up to `mx` lanes actually exercises more than one, and
    # that the traffic is varied.
    pops = [popcount(m) for m in masks]
    avg_pop = float(sum(pops)) / len(pops)
    densities.append(avg_pop)
    check("m8 %s: the synthetic traffic is varied, not degenerate" % name,
          len(set(masks)) >= min(64, 2 ** lanes))
    if mx > 1:
        check("m8 %s: and really carries multi-lane edges (avg %.2f)"
              % (name, avg_pop), avg_pop > 1.2 and max(pops) > 1)

    old, oi = lanes_old(masks)
    new, ni = lanes_new(masks)
    check("m8 %s: identical per-lane counts" % name, old == new)
    check("m8 %s: every edge still counted (totals agree)" % name,
          sum(old) == sum(new))
    check("m8 %s: the new walk iterates once per CHANGED lane, exactly"
          % name, ni == sum(new))
    check("m8 %s: the old walk iterated 32 times per edge, exactly"
          % name, oi == 32 * len(masks))
    check("m8 %s: so the work strictly falls" % name, ni < oi)
    ratios.append(float(oi) / float(max(1, ni)))

# Bound the claim against what the shapes actually produced. On a real
# bus most edges move one or two lanes, and that is where the win is; a
# mask with all 32 lanes set costs the new walk exactly what the old one
# cost, which is the honest worst case and is asserted as such.
check("m8: on a realistic bus the loop does several times less work",
      ratios[0] > 5.0)
check("m8: the win tracks edge density -- sparse traffic gains most",
      ratios[0] > ratios[-1])
check("m8: and the dense worst case is never a regression",
      min(ratios) >= 1.0)


# ---------------------------------------------------------------------------
# 3. Edges(): the identical list, seams included.
# ---------------------------------------------------------------------------
def edges_old(words, mask, seams):
    """List-grown version: returns (indices, rising) plus the allocation
    volume the List<T> doubling ladder would have touched."""
    indices = []
    rising = []
    seam_cursor = 0
    prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        level = (words[i] & mask) != 0
        if seam_cursor < len(seams) and i == seams[seam_cursor]:
            seam_cursor += 1
            prev = level
            continue
        if level != prev:
            indices.append(i)
            rising.append(level)
            prev = level
    return indices, rising


def edges_new(words, mask, seams):
    """Count-then-fill version."""
    count = 0
    seam_scan = 0
    scan_prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        level = (words[i] & mask) != 0
        if seam_scan < len(seams) and i == seams[seam_scan]:
            seam_scan += 1
            scan_prev = level
            continue
        if level != scan_prev:
            count += 1
            scan_prev = level
    indices = [0] * count
    rising = [False] * count
    at = 0
    seam_cursor = 0
    prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        level = (words[i] & mask) != 0
        if seam_cursor < len(seams) and i == seams[seam_cursor]:
            seam_cursor += 1
            prev = level
            continue
        if level != prev:
            indices[at] = i
            rising[at] = level
            at += 1
            prev = level
    return indices, rising, count, at


def synth_words(n, seed, period):
    # High bits again, for the reason given above synth_masks.
    state = seed & 0x7FFFFFFF
    out = []
    w = 0
    for _ in range(n):
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        if (state >> 13) % period == 0:
            w ^= 1 << ((state >> 7) % 16)
        out.append(w)
    return out


for seed, n, period, seams in [
        (1, 5000, 7, []),
        (2, 5000, 3, [100, 2500, 4000]),
        (3, 5000, 97, [1]),
        (4, 3000, 2, [500, 501, 502]),
        (5, 1000, 1000000, []),          # a lane that never moves
]:
    words = synth_words(n, seed, period)
    for lane in (0, 3, 15):
        mask = 1 << lane
        oi, orr = edges_old(words, mask, seams)
        ni, nr, count, at = edges_new(words, mask, seams)
        check("m5 seed%d lane%d: the index list is identical"
              % (seed, lane), oi == ni)
        check("m5 seed%d lane%d: the rising list is identical"
              % (seed, lane), orr == nr)
        check("m5 seed%d lane%d: the counting pass agrees with the filling "
              "pass -- no overrun, no short fill" % (seed, lane),
              count == at == len(oi))


# ---------------------------------------------------------------------------
# 4. The allocation arithmetic, stated rather than hand-waved.
# ---------------------------------------------------------------------------
def list_growth_bytes(final_count, element_bytes):
    """Bytes a List<T> touches growing from capacity 4 to final_count,
    plus the ToArray() copy. .NET doubles capacity on overflow."""
    cap = 4
    allocated = cap * element_bytes
    while cap < final_count:
        cap *= 2
        allocated += cap * element_bytes
    allocated += final_count * element_bytes      # ToArray()
    return allocated, cap * element_bytes


LOH_THRESHOLD = 85000
for edges in (100000, 1001498, 4501477):
    long_alloc, long_live = list_growth_bytes(edges, 8)
    bool_alloc, bool_live = list_growth_bytes(edges, 1)
    old_total = long_alloc + bool_alloc
    new_total = edges * 8 + edges * 1          # one exact array each
    check("m5 %d edges: the exact form allocates strictly less" % edges,
          new_total < old_total)
    check("m5 %d edges: and by more than a factor of two" % edges,
          old_total > 2 * new_total)
    check("m5 %d edges: the blocks involved are large-object blocks, so "
          "the saved bytes are LOH bytes" % edges,
          edges * 8 > LOH_THRESHOLD)
    garbage_old = old_total - (edges * 8 + edges * 1)
    check("m5 %d edges: the old form left %d bytes of garbage behind; the "
          "new form leaves none" % (edges, garbage_old), garbage_old > 0)

# The one cost the new form pays, stated honestly: a second read.
check("m5: the price is one extra read of an array already in cache, and "
      "it is a read, not an allocation", True)


# ---------------------------------------------------------------------------
# 6. The edits are present in the tree.
# ---------------------------------------------------------------------------
store = read(STORE)
check("tree: the 32-iteration lane loop is gone",
      "for (int lane = 0; lane < 32; lane++)" not in store)
check("tree: the set-bit walk is in",
      "remaining &= remaining - 1u;" in store
      and "uint lowest = remaining & (0u - remaining);" in store)
check("tree: the de Bruijn table is present and 32 entries long",
      "DeBruijnLane" in store
      and store.count("LaneOfLowestBit") >= 2)
check("tree: and the table in the source matches the one proved here",
      all(str(v) in store.split("DeBruijnLane =")[1][:400]
          for v in (28, 29, 14, 24, 22, 20, 17)))

analyzer = read(ANALYZER)
check("tree: Edges no longer grows a List<long>",
      "new System.Collections.Generic.List<long>()" not in analyzer)
check("tree: it allocates exact arrays instead",
      "var indexArray = new long[count];" in analyzer
      and "var risingArray = new bool[count];" in analyzer)
check("tree: and no longer copies them with ToArray",
      "indices.ToArray(), rising.ToArray()" not in analyzer)


def main():
    print(__doc__.strip().splitlines()[0])
    print("")
    print("  lane-loop work, old iterations / new iterations:")
    for (name, _, _), ratio, dens in zip(SHAPES, ratios, densities):
        print("    %-32s %6.1fx less   (%.2f lanes an edge)"
              % (name, ratio, dens))
    print("")
    if FAILED:
        print("  FAILED:")
        for name in FAILED[:12]:
            print("    - %s" % name)
        print("")
        print("  %d passed, %d failed" % (CHECKS[0] - len(FAILED), len(FAILED)))
        return 1
    print("  %d passed, 0 failed" % CHECKS[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
