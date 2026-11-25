#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R683 mirror - NativeEnvelopePyramid, checked against a plain fold.

WHAT THIS EXISTS TO CATCH. The pyramid's entire value proposition is that
it does not read the samples, and its entire risk is the same sentence.
Every claim it makes is of the form "these stored numbers are the true
extrema of samples I am not going to look at". That claim is either exactly
true or the picture is confidently wrong, and a renderer cannot tell the
difference by looking at it. So the mirror does the one thing that settles
it: for every case, it computes the answer a second time by walking every
sample with min() and max(), and demands the two be IDENTICAL. Not close.

There is no tolerance anywhere in this file, deliberately. Minimum and
maximum are order statistics - no arithmetic is performed on a sample
value on either path - so a disagreement is a defect and never a rounding
hair. A tolerance here would be a way of not finding the bug.

THREE SURFACES, because they fail differently:

  Build      - every block of every level against a direct fold. Catches
               a level that combines the wrong children.
  ReduceRange- an arbitrary half-open range against a direct fold, which
               is the one the renderer actually calls. Catches the hard
               part: picking aligned blocks out of the middle of a ragged
               range and folding the ends by hand. Ranges are chosen to
               land ON and OFF block boundaries at every level.
  AppendTail - incremental growth against a FROM-SCRATCH rebuild. Catches
               a stale ancestor, which is the characteristic incremental
               bug and the one that would survive every static check.

The port is deliberately a transliteration of the C#, not a tidier
rewrite. A mirror that improves on the code it mirrors is testing
something else.
"""
from __future__ import print_function

import random
import sys

BASE_BLOCK_LOG = 4
MAX_SAMPLES = 262144


class Pyramid(object):
    """Transliteration of OcsFFT.Charting.Native.NativeEnvelopePyramid."""

    def __init__(self, samples, capacity=None):
        if len(samples) < 2:
            raise ValueError("A window needs at least two samples.")
        if capacity is None or capacity < len(samples):
            capacity = len(samples)
        if capacity > MAX_SAMPLES:
            raise ValueError("too many samples")
        self.src_count = len(samples)
        self.capacity = capacity

        levels = 0
        log = BASE_BLOCK_LOG
        while True:
            blocks = (capacity + (1 << log) - 1) >> log
            if blocks < 2:
                break
            levels += 1
            log += 1
        levels = max(levels, 1)

        self.lo = []
        self.hi = []
        self.count = []
        for l in range(levels):
            bs = 1 << (BASE_BLOCK_LOG + l)
            blocks = (len(samples) + bs - 1) // bs
            cap = (capacity + bs - 1) // bs
            self.count.append(blocks)
            lo = [0.0] * cap
            hi = [0.0] * cap
            if l == 0:
                for b in range(blocks):
                    a = b * bs
                    e = min(a + bs, len(samples))
                    lo[b] = min(samples[a:e])
                    hi[b] = max(samples[a:e])
            else:
                plo, phi, pc = self.lo[l - 1], self.hi[l - 1], self.count[l - 1]
                for b in range(blocks):
                    a = b * 2
                    e = min(a + 2, pc)
                    lo[b] = min(plo[a:e])
                    hi[b] = max(phi[a:e])
            self.lo.append(lo)
            self.hi.append(hi)

    @property
    def levels(self):
        return len(self.lo)

    def block_size(self, level):
        return 1 << (BASE_BLOCK_LOG + level)

    def level_for_width(self, width):
        if not width > 0:
            return self.levels - 1
        for l in range(self.levels):
            if self.count[l] < width:
                return l - 1 if l > 0 else -1
        return self.levels - 1

    def reduce_range(self, samples, start, end):
        if end <= start:
            raise ValueError("An empty range has no extrema.")
        if start < 0 or end > self.src_count:
            raise IndexError("out of range")
        cursor = start
        mn = samples[cursor]
        mx = mn
        cursor += 1
        blocks_used = 0
        raw_used = 1
        while cursor < end:
            used = -1
            for l in range(self.levels - 1, -1, -1):
                bs = 1 << (BASE_BLOCK_LOG + l)
                if (cursor & (bs - 1)) != 0:
                    continue
                if cursor + bs > end:
                    continue
                blk = cursor >> (BASE_BLOCK_LOG + l)
                if blk >= self.count[l]:
                    continue
                if cursor + bs > self.src_count:
                    continue
                lo, hi = self.lo[l][blk], self.hi[l][blk]
                if lo < mn:
                    mn = lo
                if hi > mx:
                    mx = hi
                cursor += bs
                used = l
                blocks_used += 1
                break
            if used < 0:
                v = samples[cursor]
                if v < mn:
                    mn = v
                if v > mx:
                    mx = v
                cursor += 1
                raw_used += 1
        return mn, mx, blocks_used, raw_used

    def fold_window(self, samples, start, end, bucket_count):
        """The bucket geometry of FoldWindowToDevice, without the pixels."""
        if start < 0:
            start = 0
        if end > self.src_count:
            end = self.src_count
        if end <= start:
            return []
        span = end - start
        out = []
        for b in range(bucket_count):
            a = start + (span * b) // bucket_count
            e = start + (span * (b + 1)) // bucket_count
            if e <= a:
                e = a + 1
            if e > end:
                e = end
            out.append(self.reduce_range(samples, a, e)[:2])
        return out

    def append_tail(self, samples, from_index, new_count):
        if new_count > len(samples):
            raise ValueError("claimed count exceeds the source")
        if new_count > self.capacity:
            raise ValueError("outgrows capacity")
        if from_index < 0 or from_index > self.src_count:
            raise IndexError("fromIndex")
        if new_count < self.src_count:
            raise ValueError("an append may not shrink the window")

        bs0 = 1 << BASE_BLOCK_LOG
        first_block = from_index >> BASE_BLOCK_LOG
        blocks0 = (new_count + bs0 - 1) // bs0
        if blocks0 > len(self.lo[0]):
            raise ValueError("outgrows table")
        self.count[0] = blocks0
        for b in range(first_block, blocks0):
            a = b * bs0
            e = min(a + bs0, new_count)
            if a >= e:
                continue
            self.lo[0][b] = min(samples[a:e])
            self.hi[0][b] = max(samples[a:e])

        child_first = first_block
        for l in range(1, self.levels):
            pc = self.count[l - 1]
            blocks = (pc + 1) // 2
            if blocks > len(self.lo[l]):
                raise ValueError("outgrows table")
            self.count[l] = blocks
            frm = child_first >> 1
            plo, phi = self.lo[l - 1], self.hi[l - 1]
            for b in range(frm, blocks):
                a = b * 2
                e = min(a + 2, pc)
                self.lo[l][b] = min(plo[a:e])
                self.hi[l][b] = max(phi[a:e])
            child_first = frm
        self.src_count = new_count


# ---------------------------------------------------------------- signals
def make_signal(n, kind, rng):
    """Shapes chosen so an extremum can HIDE. A smooth sine would pass a
    broken pyramid: its extrema sit at predictable places and a bucket that
    loses one still looks plausible. These do not."""
    if kind == "sine":
        import math
        return [math.sin(i * 0.01) + 0.3 * math.sin(i * 0.173) for i in range(n)]
    if kind == "noise":
        return [rng.uniform(-1.0, 1.0) for _ in range(n)]
    if kind == "flat_with_spikes":
        # One-sample spikes on an otherwise dead trace: the single thing a
        # min/max envelope exists to preserve, and the first casualty of an
        # off-by-one in block selection.
        s = [0.0] * n
        for _ in range(max(1, n // 1000)):
            s[rng.randrange(n)] = rng.choice([-9.0, 9.0])
        s[0] = 0.5
        s[n - 1] = -0.5
        return s
    if kind == "ramp":
        # Monotone: every range's extrema are its endpoints, so a block
        # picked one position off changes the answer immediately.
        return [i * 1e-4 for i in range(n)]
    if kind == "square":
        return [1.0 if (i // 37) % 2 else -1.0 for i in range(n)]
    if kind == "edges":
        # Extrema parked exactly ON block boundaries at several levels.
        s = [0.0] * n
        for bs in (16, 32, 64, 128, 256, 1024, 4096):
            for k in range(0, n, bs):
                if k < n:
                    s[k] = 2.0 + bs * 1e-3
                if k + bs - 1 < n:
                    s[k + bs - 1] = -2.0 - bs * 1e-3
        return s
    raise ValueError(kind)


KINDS = ["sine", "noise", "flat_with_spikes", "ramp", "square", "edges"]


def main():
    rng = random.Random(683)
    failures = []
    checks = {"build": 0, "reduce": 0, "fold": 0, "append": 0, "width": 0}

    sizes = [17, 64, 65, 255, 256, 257, 1024, 4097, 16384, 65536, 70001]

    # ---- 1. build: every block of every level vs a direct fold --------
    for n in sizes:
        for kind in KINDS:
            s = make_signal(n, kind, rng)
            p = Pyramid(s)
            for l in range(p.levels):
                bs = p.block_size(l)
                for b in range(p.count[l]):
                    a = b * bs
                    e = min(a + bs, n)
                    checks["build"] += 1
                    if p.lo[l][b] != min(s[a:e]) or p.hi[l][b] != max(s[a:e]):
                        failures.append(
                            "build n=%d %s level=%d block=%d" % (n, kind, l, b))

    # ---- 2. reduce_range: arbitrary ranges vs a direct fold -----------
    # Boundaries are the point. Pure random ranges almost never land on a
    # block edge, which is exactly where the block-picking logic breaks.
    for n in [1024, 4097, 16384, 65536]:
        for kind in KINDS:
            s = make_signal(n, kind, rng)
            p = Pyramid(s)
            ranges = []
            for bs in (16, 32, 64, 128, 256, 1024, 4096, 16384):
                for base in (0, bs, 2 * bs, n // 2 - bs, n - 2 * bs):
                    for da in (-1, 0, 1):
                        for length in (1, bs - 1, bs, bs + 1, 3 * bs):
                            a = base + da
                            e = a + length
                            if 0 <= a < e <= n:
                                ranges.append((a, e))
            for _ in range(300):
                a = rng.randrange(0, n - 1)
                e = rng.randrange(a + 1, n + 1)
                ranges.append((a, e))
            for (a, e) in ranges:
                mn, mx, _, _ = p.reduce_range(s, a, e)
                checks["reduce"] += 1
                if mn != min(s[a:e]) or mx != max(s[a:e]):
                    failures.append("reduce n=%d %s [%d,%d)" % (n, kind, a, e))

    # ---- 3. fold_window: the renderer's own call ----------------------
    for n in [4097, 16384, 65536]:
        for kind in KINDS:
            s = make_signal(n, kind, rng)
            p = Pyramid(s)
            for buckets in (1, 2, 7, 100, 800, 1600, 1601, 2048, 3840):
                for (a, e) in ((0, n), (1, n), (0, n - 1), (n // 3, n // 3 * 2),
                               (17, 17 + 4096) if 17 + 4096 <= n else (0, n)):
                    got = p.fold_window(s, a, e, buckets)
                    span = e - a
                    for b, (mn, mx) in enumerate(got):
                        ba = a + (span * b) // buckets
                        be = a + (span * (b + 1)) // buckets
                        if be <= ba:
                            be = ba + 1
                        if be > e:
                            be = e
                        checks["fold"] += 1
                        if mn != min(s[ba:be]) or mx != max(s[ba:be]):
                            failures.append(
                                "fold n=%d %s buckets=%d bucket=%d" % (n, kind, buckets, b))
                    # NO BUCKET MAY BE SKIPPED and none may overlap: the
                    # union of the bucket ranges must be exactly [a,e).
                    if got:
                        covered = []
                        for b in range(buckets):
                            ba = a + (span * b) // buckets
                            be = a + (span * (b + 1)) // buckets
                            if be <= ba:
                                be = ba + 1
                            if be > e:
                                be = e
                            covered.append((ba, be))
                        if covered[0][0] != a or covered[-1][1] != e:
                            failures.append("fold coverage ends n=%d buckets=%d" % (n, buckets))
                        for i in range(1, len(covered)):
                            if covered[i][0] != covered[i - 1][1] and buckets <= span:
                                failures.append(
                                    "fold coverage gap n=%d buckets=%d at %d" % (n, buckets, i))
                                break

    # ---- 4. append_tail vs a from-scratch rebuild ---------------------
    # The incremental bug that matters is a stale ANCESTOR: level 0 is
    # rebuilt, the levels above it are not, and the error only shows at a
    # zoom that reads the higher level. Comparing whole tables catches it
    # wherever it hides.
    for kind in KINDS:
        for (start_n, steps, step) in [(1024, 12, 97), (4096, 8, 512),
                                       (16384, 6, 4096), (100, 20, 13),
                                       (65536, 4, 1024)]:
            cap = start_n + steps * step
            if cap > MAX_SAMPLES:
                continue
            full = make_signal(cap, kind, rng)
            p = Pyramid(full[:start_n], cap)
            n = start_n
            for _ in range(steps):
                prev = n
                n += step
                p.append_tail(full, prev, n)
                fresh = Pyramid(full[:n], cap)
                checks["append"] += 1
                if p.count != fresh.count:
                    failures.append("append counts %s n=%d" % (kind, n))
                    continue
                for l in range(p.levels):
                    for b in range(p.count[l]):
                        if p.lo[l][b] != fresh.lo[l][b] or p.hi[l][b] != fresh.hi[l][b]:
                            failures.append(
                                "append %s n=%d level=%d block=%d" % (kind, n, l, b))
                            break
                # and the incrementally grown table must still answer a
                # range query exactly
                for _ in range(10):
                    a = rng.randrange(0, n - 1)
                    e = rng.randrange(a + 1, n + 1)
                    mn, mx, _, _ = p.reduce_range(full, a, e)
                    checks["reduce"] += 1
                    if mn != min(full[a:e]) or mx != max(full[a:e]):
                        failures.append("append-then-reduce %s n=%d [%d,%d)"
                                        % (kind, n, a, e))

    # ---- 5. LevelForWidth is never COARSER than the chart -------------
    for n in sizes:
        s = make_signal(n, "sine", rng)
        p = Pyramid(s)
        for w in (64, 320, 800, 1200, 1600, 2560, 3840, 8000):
            l = p.level_for_width(w)
            checks["width"] += 1
            if l >= 0 and p.count[l] < w and l < p.levels - 1:
                failures.append("width n=%d w=%d level=%d coarser" % (n, w, l))

    # ---- 6. the work claim: a wide bucket must not read every sample --
    # The pyramid's reason to exist is a cost claim, so the cost is
    # asserted, not assumed. A bucket 4096 samples wide must be answered
    # with a handful of reads, not 4096.
    s = make_signal(65536, "noise", rng)
    p = Pyramid(s)
    worst = 0
    for a in range(0, 65536 - 4096, 997):
        _, _, blocks, raw = p.reduce_range(s, a, a + 4096)
        worst = max(worst, blocks + raw)
    if worst > 200:
        failures.append("cost: a 4096-sample bucket cost %d reads" % worst)

    total = sum(checks.values())
    print("mirror_r683_envelope_pyramid")
    print("  build  (block vs direct fold)      : %7d checks" % checks["build"])
    print("  reduce (range vs direct fold)      : %7d checks" % checks["reduce"])
    print("  fold   (bucket vs direct fold)     : %7d checks" % checks["fold"])
    print("  append (incremental vs rebuild)    : %7d checks" % checks["append"])
    print("  width  (never coarser than chart)  : %7d checks" % checks["width"])
    print("  worst reads for a 4096-wide bucket : %7d (bound 200)" % worst)
    if failures:
        print("  FAILED: %d of %d" % (len(failures), total))
        for f in failures[:20]:
            print("    " + f)
        return 1
    print("  %d passed, 0 failed" % total)
    return 0


if __name__ == "__main__":
    sys.exit(main())
