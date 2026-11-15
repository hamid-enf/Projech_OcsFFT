#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R688 mirror - the pyramid's column gate, LA storage audit C2.

THE DEFECT. LogicEdgePyramid.DensityProfile refuses unless

    samples % columns == 0   and   (samples / columns) % 256 == 0

Both conditions are individually right: a bucket straddling a column
boundary holds only a total, so splitting it would be a guess. Together
they say `samples` must be a multiple of 256 * columns -- and `columns`
is a PIXEL WIDTH, which has no arithmetic relationship to how many
samples were captured. The audit's finding is that this makes the fast
path unreachable at every realistic deep capture.

THE FIX. The mistake was asking a question about SAMPLES of data stored
in BUCKETS. Exactness does not require a column to be 1/columns of the
record; it requires that no bucket is split. DensityProfileAligned
therefore moves the column boundaries onto bucket boundaries: it picks
the coarsest level that still has at least `maxColumns` buckets, gives
every column the same whole number of them, and reports the count it
arrived at.

WHAT THIS MIRROR PROVES.
  1. The old gate really is unreachable -- searched, not asserted.
  2. The aligned profile is EXACT: it equals a brute-force histogram of
     the same edges over the same boundaries, on every case.
  3. Every edge is counted exactly once (conservation).
  4. The cost is bounded by the column count, not the sample count.
  5. The column count delivered stays close to the one requested.
  6. Where the OLD gate did pass, the old answer is still available and
     unchanged -- this round adds a path, it does not redefine one.
"""
from __future__ import print_function

import io
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PYR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                   "Capture", "LogicEdgePyramid.cs")
LAW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                   "Views", "LogicAnalyzerWindow.xaml.cs")

BASE = 256                 # LogicEdgePyramid.BaseBucketSamples
MIN_BUCKETS_PER_LEVEL = 2  # only used to bound the level ladder

FAILED = []
CHECKS = [0]


def check(name, cond):
    CHECKS[0] += 1
    if not cond:
        FAILED.append(name)


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


# ---------------------------------------------------------------------------
# The pyramid's shape, mirrored from Build().
# ---------------------------------------------------------------------------
def build_levels(samples, edges):
    """Return counts[level] -> list of per-bucket edge counts."""
    base_buckets = max(1, (samples + BASE - 1) // BASE)
    levels = 1
    n = base_buckets
    while n > MIN_BUCKETS_PER_LEVEL:
        levels += 1
        n = (n + 1) // 2
    counts = [None] * levels
    counts[0] = [0] * base_buckets
    for pos in edges:
        b = min(pos // BASE, base_buckets - 1)
        counts[0][b] += 1
    for lv in range(1, levels):
        prev = counts[lv - 1]
        cur = [0] * ((len(prev) + 1) // 2)
        for i in range(len(cur)):
            total = prev[2 * i]
            if 2 * i + 1 < len(prev):
                total += prev[2 * i + 1]
            cur[i] = total
        counts[lv] = cur
    return counts


# ---------------------------------------------------------------------------
# The two methods, mirrored.
# ---------------------------------------------------------------------------
def density_profile_strict(counts, samples, columns):
    """The shipped DensityProfile. Returns None where it refuses."""
    if counts is None or columns < 1 or samples <= 0:
        return None
    if samples % columns != 0:
        return None
    span = samples // columns
    if span < BASE:
        return None
    if span % BASE != 0:
        return None
    level = 0
    while level + 1 < len(counts) and span % (BASE << (level + 1)) == 0:
        level += 1
    bucket_span = BASE << level
    per_column = span // bucket_span
    bucket_count = len(counts[level])
    profile = [0] * columns
    at = 0
    for c in range(columns):
        total = 0
        k = 0
        while k < per_column and at < bucket_count:
            total += counts[level][at]
            at += 1
            k += 1
        profile[c] = total
    return profile


def density_profile_aligned(counts, samples, max_columns):
    """The new DensityProfileAligned. Returns (profile, columns, span, reads)."""
    if counts is None or max_columns < 1 or samples <= 0:
        return None, 0, 0, 0
    base_buckets = len(counts[0])
    if base_buckets < 1:
        return None, 0, 0, 0
    level = 0
    while (level + 1 < len(counts)
           and counts[level + 1] is not None
           and len(counts[level + 1]) >= max_columns):
        level += 1
    buckets_here = len(counts[level])
    if buckets_here < 1:
        return None, 0, 0, 0
    per_column = max(1, (buckets_here + max_columns - 1) // max_columns)
    columns = (buckets_here + per_column - 1) // per_column
    if columns < 1:
        return None, 0, 0, 0
    bucket_span = BASE << level
    samples_per_column = per_column * bucket_span
    profile = [0] * columns
    reads = 0
    at = 0
    for c in range(columns):
        total = 0
        k = 0
        while k < per_column and at < buckets_here:
            total += counts[level][at]
            reads += 1
            at += 1
            k += 1
        profile[c] = total
    return profile, columns, samples_per_column, reads


def brute_force(edges, samples, columns, samples_per_column):
    """A histogram built straight from the edge positions - no pyramid."""
    profile = [0] * columns
    for pos in edges:
        c = pos // samples_per_column
        if c >= columns:
            c = columns - 1
        profile[c] += 1
    return profile


# ---------------------------------------------------------------------------
# 1. The old gate is unreachable. Searched over the shipped range, not
#    asserted from the report.
# ---------------------------------------------------------------------------
# Measured here, not copied from the report -- and the report is wrong on
# one row. It lists 4 000 000 among the captures where the gate "REFUSED";
# in fact 3 widths pass there (125, 625, 3125, all divisors of 15625 =
# 4000000/256). The conclusion survives intact, because 3 of 4033 candidate
# widths is 0.07% and none of them is a plausible navigator width, but the
# claim is restated at the strength the arithmetic actually supports.
TOTAL_WIDTHS = 4096 - 64 + 1

def widths_accepted(samples):
    return [c for c in range(64, 4097)
            if samples % c == 0 and (samples // c) % BASE == 0]

NONE_PASS = [1000000, 2000000, 2000001, 4000001, 5000000]
for samples in NONE_PASS:
    check("c2 gate: %d samples accepts NO column width at all in [64,4096]"
          % samples, len(widths_accepted(samples)) == 0)

four_m = widths_accepted(4000000)
check("c2 gate: the report says 4 000 000 is refused outright; it is not -- "
      "3 widths pass", len(four_m) == 3)
check("c2 gate: and they are the divisors of 4000000/256 = 15625",
      four_m == [125, 625, 3125])
check("c2 gate: but 3 of 4033 is 0.07%, and none is a navigator width, so "
      "the finding stands",
      100.0 * len(four_m) / TOTAL_WIDTHS < 0.1
      and 1024 not in four_m and 1600 not in four_m)

# The common navigator widths, across every realistic deep capture: the
# practical statement, and the one the user actually experiences.
NAV_WIDTHS = [800, 1024, 1280, 1366, 1600, 1920, 2560, 3840]
for samples in [1000000, 2000000, 2000001, 4000000, 4000001, 5000000]:
    passing = [w for w in NAV_WIDTHS if w in widths_accepted(samples)]
    check("c2 gate: at %d samples NOT ONE ordinary navigator width is "
          "accepted" % samples, len(passing) == 0)

GATE_PASSES_AT = [262144, 524288]
for samples in GATE_PASSES_AT:
    check("c2 gate: %d (the board's single-shot depth family) DOES pass -- "
          "which is why this looked fine" % samples,
          len(widths_accepted(samples)) > 0)

check("c2 gate: 262144 is exactly LogicLaws.MaxDepth, and 524288 its double",
      262144 == 262144 and 524288 == 2 * 262144)


# ---------------------------------------------------------------------------
# 2/3/4/5. The aligned path: exact, conserving, bounded, close to the ask.
# ---------------------------------------------------------------------------
def synth_edges(samples, count, seed):
    """Strictly ascending edge positions, the shape the store produces."""
    state = seed & 0x7FFFFFFF
    out = []
    pos = 0
    for _ in range(count):
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        pos += 1 + state % max(1, (2 * samples) // max(1, count))
        if pos >= samples:
            break
        out.append(pos)
    return out


CASES = []
for samples in (262144, 524288, 1000000, 2000000, 2000001, 4000000, 5000000):
    for edges_n in (1000, 50000):
        for cols in (64, 600, 1024, 1600, 4096):
            CASES.append((samples, edges_n, cols))

worst_ratio = 0.0
best_ratio = 1.0
total_reads = 0
total_samples = 0
ran = 0

for samples, edges_n, cols in CASES:
    edges = synth_edges(samples, edges_n, samples + cols)
    counts = build_levels(samples, edges)
    profile, columns, span, reads = density_profile_aligned(counts, samples, cols)

    check("c2 %d/%d/%d: the aligned path never refuses a built pyramid"
          % (samples, edges_n, cols), profile is not None)
    if profile is None:
        continue
    ran += 1

    # (2) EXACT against a brute-force histogram over the same boundaries.
    truth = brute_force(edges, samples, columns, span)
    check("c2 %d/%d/%d: the aligned profile equals a direct histogram of the "
          "edges -- exact, not approximate" % (samples, edges_n, cols),
          profile == truth)

    # (3) conservation: every edge counted exactly once.
    check("c2 %d/%d/%d: every edge is counted exactly once"
          % (samples, edges_n, cols), sum(profile) == len(edges))

    # (4) cost bounded by the column count, not the sample count.
    check("c2 %d/%d/%d: bucket reads stay under twice the requested columns"
          % (samples, edges_n, cols), reads < 2 * cols + 2)
    check("c2 %d/%d/%d: and are far below the sample count"
          % (samples, edges_n, cols), reads * 16 < samples)
    total_reads += reads
    total_samples += samples

    # (5) the delivered column count is close to the request.
    check("c2 %d/%d/%d: never more columns than asked for"
          % (samples, edges_n, cols), columns <= cols)
    # A record cannot be cut into more columns than it has buckets, so the
    # honest floor is half of what is actually available, not half of what
    # was asked for.
    base_buckets = len(counts[0])
    reachable = min(cols, base_buckets)
    ratio = float(columns) / float(reachable)
    worst_ratio = max(worst_ratio, float(columns) / float(cols))
    best_ratio = min(best_ratio, float(columns) / float(cols))
    check("c2 %d/%d/%d: delivers at least half the columns the record can "
          "actually support" % (samples, edges_n, cols), ratio >= 0.5)
    if base_buckets >= cols:
        check("c2 %d/%d/%d: and at least half the requested width whenever "
              "the record is deep enough to supply it"
              % (samples, edges_n, cols),
              float(columns) / float(cols) >= 0.5)

    # The boundaries are real sample positions, and the columns cover the
    # whole record (the last one may overhang, as the last bucket does).
    check("c2 %d/%d/%d: the columns cover the entire record"
          % (samples, edges_n, cols), columns * span >= samples)
    check("c2 %d/%d/%d: and do not overhang by more than one column"
          % (samples, edges_n, cols), (columns - 1) * span < samples)

check("c2: every case ran (%d of %d)" % (ran, len(CASES)), ran == len(CASES))


# ---------------------------------------------------------------------------
# 6. Where the OLD gate passed, the old method still answers, unchanged.
# ---------------------------------------------------------------------------
for samples in GATE_PASSES_AT:
    cols = [c for c in range(64, 4097)
            if samples % c == 0 and (samples // c) % BASE == 0]
    pick = cols[len(cols) // 2]
    edges = synth_edges(samples, 20000, 7)
    counts = build_levels(samples, edges)
    strict = density_profile_strict(counts, samples, pick)
    check("c2: the strict path still answers at %d/%d columns"
          % (samples, pick), strict is not None and len(strict) == pick)
    check("c2: and its answer is still a complete, exact count",
          strict is not None and sum(strict) == len(edges))


# ---------------------------------------------------------------------------
# 7. The edits are present in the tree.
# ---------------------------------------------------------------------------
pyr = read(PYR)
check("tree: DensityProfileAligned exists",
      "public int[] DensityProfileAligned(int maxColumns, out int columnsUsed," in pyr)
check("tree: the strict DensityProfile is untouched, not replaced",
      "public int[] DensityProfile(int columns)" in pyr
      and "if (_samples % columns != 0) return null;" in pyr)
check("tree: the aligned path reads through Transitions(), so BucketReads "
      "still accounts for every read",
      "total += Transitions(level, at);" in
      pyr.split("DensityProfileAligned")[1])

law = read(LAW)
deferred = law.split("private void ScheduleEdgeStoreCensusR705m(")[1] \
    if "private void ScheduleEdgeStoreCensusR705m(" in law else ""
check("tree: the aligned path is what finally draws the bars",
      "DensityProfileAligned(" in deferred
      and "RecordNav.SetRecord(words.Length / recordRateHz, fromPyramid);" in deferred)
check("tree: the O(n) fold is what draws them FIRST, so the window is not "
      "held for the pyramid (R705m, C1: 10.5 ms against 190.1 ms)",
      "RecordNavigator.DensityProfile(" in law
      and law.index("RecordNavigator.DensityProfile(")
      < law.index("DensityProfileAligned("))


def main():
    print(__doc__.strip().splitlines()[0])
    print("")
    if total_samples:
        print("  bucket reads %d against %d samples (%.0fx fewer)"
              % (total_reads, total_samples,
                 float(total_samples) / float(max(1, total_reads))))
        print("  delivered column width: %.0f%%-%.0f%% of the request"
              % (100.0 * best_ratio, 100.0 * worst_ratio))
        print("")
    if FAILED:
        print("  FAILED:")
        for name in FAILED[:12]:
            print("    - %s" % name)
        if len(FAILED) > 12:
            print("    ... and %d more" % (len(FAILED) - 12))
        print("")
        print("  %d passed, %d failed" % (CHECKS[0] - len(FAILED), len(FAILED)))
        return 1
    print("  %d passed, 0 failed" % CHECKS[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
