#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R695c mirror: the window edge counter, against a brute-force oracle.

LA storage audit M12. BuildWindowIndex summarises a record into 4 096
cumulative edge counts so that UpdateWindowStats can report "edges in
view" as one subtraction instead of a scan. The table was correct right
up to its last line, which then threw the final bucket away:

    cumulative[buckets] = cumulative[buckets - 1];

The per-sample loop already writes cumulative[bucket + 1] = count on
every iteration, and `bucket` is capped at buckets - 1, so when the loop
ends cumulative[buckets] holds the total edge count for the whole
record -- the correct value. The line above replaces it with the count
as of the START of the last bucket, so every edge in the final 1/4096 of
the record disappears from any window statistic that includes the tail.

The line reads like a defensive clamp for a partially filled table. That
shape is real, and the monotonic fill immediately above it already
handles it; this line does not clamp anything, it destroys a correctly
computed value.

WHY A MIRROR AND NOT A UNIT TEST. The bug is invisible to any test that
checks the table against itself -- it is monotonic, non-negative, starts
at 0 and ends at a plausible number, before and after. It is only
visible against an independent count of the edges in the window, which
is what this file computes by brute force over the same input.

Nothing in the repository covered BuildWindowIndex before this.
"""
import os
import random
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
WINDOW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                      "LogicAnalyzerWindow.xaml.cs")

PASSED = [0]
FAILED = []


def check(cond, label):
    if cond:
        PASSED[0] += 1
    else:
        FAILED.append(label)


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"//[^\n]*", " ", text)


def build_index(words, mask, buckets, seams, drop_last):
    """A transcription of BuildWindowIndex. `drop_last` reproduces the
    shipped line so the mirror can show the difference rather than
    assert it."""
    cumulative = [0] * (buckets + 1)
    n = len(words)
    if n < 2:
        return cumulative
    seam_cur = 0
    previous = words[0] & mask
    count = 0
    bucket = 0
    bucket_end = (n + buckets - 1) // buckets
    for i in range(1, n):
        while i >= bucket_end and bucket + 1 < buckets:
            cumulative[bucket + 1] = count
            bucket += 1
            bucket_end = ((bucket + 1) * n + buckets - 1) // buckets
        here = words[i] & mask
        if seam_cur < len(seams) and i == seams[seam_cur]:
            seam_cur += 1
            previous = here
            cumulative[bucket + 1] = count
            continue
        if here != previous:
            count += 1
            previous = here
        cumulative[bucket + 1] = count
    for i in range(1, buckets + 1):
        if cumulative[i] < cumulative[i - 1]:
            cumulative[i] = cumulative[i - 1]
    if drop_last:
        cumulative[buckets] = cumulative[buckets - 1]
    return cumulative


def true_edges(words, mask, seams):
    """The oracle: count transitions directly, honouring seams exactly
    as the indexer does."""
    n = len(words)
    if n < 2:
        return 0
    seam_set = set(seams)
    previous = words[0] & mask
    count = 0
    for i in range(1, n):
        here = words[i] & mask
        if i in seam_set:
            previous = here
            continue
        if here != previous:
            count += 1
            previous = here
        previous = here
    return count


random.seed(695)
MASK = 0xFFFF
DETECTED = [0]
TRIALS = [0]

# ---- 1. the whole-record total ---------------------------------------
# The most direct statement of the bug: the table's last entry is meant
# to be the record's edge count.
for trial in range(40):
    n = random.choice([4096, 8193, 20000, 65536, 100003])
    buckets = random.choice([64, 256, 1024, 4096])
    density = random.choice([0.02, 0.2, 0.9])
    words = [0] * n
    level = 0
    for i in range(n):
        if random.random() < density:
            level ^= random.choice([1, 2, 4, 0x80])
        words[i] = level
    oracle = true_edges(words, MASK, [])
    fixed = build_index(words, MASK, buckets, [], drop_last=False)
    shipped = build_index(words, MASK, buckets, [], drop_last=True)
    check(fixed[buckets] == oracle,
          "n=%d buckets=%d: the table total %d != the true edge count %d"
          % (n, buckets, fixed[buckets], oracle))
    # The shipped line must be the thing that breaks it -- but only on
    # inputs where the last bucket actually HOLDS an edge. On a sparse
    # record the final 1/4096 can legitimately be flat, and then
    # dropping it changes nothing. Count the detections instead of
    # demanding one per trial; requiring it every time would have been
    # an assertion about the random seed, not about the code.
    if shipped[buckets] != oracle:
        DETECTED[0] += 1
    TRIALS[0] += 1

check(DETECTED[0] > 0,
      "not one of the %d random records could tell the fixed table from the "
      "shipped one -- this mirror would pass with M12 still present"
      % TRIALS[0])
check(DETECTED[0] >= TRIALS[0] // 4,
      "only %d of %d records detect M12; the corpus is too sparse to be "
      "convincing" % (DETECTED[0], TRIALS[0]))

# ---- 2. the number the user actually sees ----------------------------
# UpdateWindowStats reports cumulative[hi] - cumulative[lo]. A window
# that ends at the record's end must agree with a direct count.
for trial in range(40):
    n = random.choice([10007, 50000, 131072])
    buckets = 4096
    words = [0] * n
    level = 0
    for i in range(n):
        if random.random() < 0.3:
            level ^= 1
        words[i] = level
    fixed = build_index(words, MASK, buckets, [], drop_last=False)
    shipped = build_index(words, MASK, buckets, [], drop_last=True)
    lo = random.randint(0, buckets - 2)
    # a window running to the very end -- the only one M12 can affect
    seen_fixed = fixed[buckets] - fixed[lo]
    seen_shipped = shipped[buckets] - shipped[lo]
    lo_sample = (lo * n + buckets - 1) // buckets
    oracle = true_edges(words[lo_sample:], MASK, [])
    # The bucket boundary is coarse, so the table can differ from an
    # exact scan by at most the edges inside one bucket. Assert that
    # bound, and assert the shipped version violates it in the limit.
    per_bucket = max(1, n // buckets)
    check(abs(seen_fixed - oracle) <= per_bucket + 2,
          "window-to-end count %d is further than one bucket from the true "
          "%d (n=%d lo=%d)" % (seen_fixed, oracle, n, lo))
    check(seen_shipped <= seen_fixed,
          "the shipped table reported MORE than the fixed one, which cannot "
          "happen if the only difference is a discarded bucket")

# the tail bucket's edges must be exactly what goes missing
words = [i % 2 for i in range(40960)]        # an edge at every sample
buckets = 4096
fixed = build_index(words, MASK, buckets, [], drop_last=False)
shipped = build_index(words, MASK, buckets, [], drop_last=True)
lost = fixed[buckets] - shipped[buckets]
check(lost == fixed[buckets] - fixed[buckets - 1],
      "the discarded amount (%d) is not the last bucket's own count" % lost)
check(lost > 0, "the worst case lost nothing, so the model is wrong")

# ---- 3. degenerate shapes still behave -------------------------------
for n in (0, 1, 2, 3):
    words = [0, 1, 0, 1][:n]
    tbl = build_index(words, MASK, 64, [], drop_last=False)
    check(len(tbl) == 65 and tbl[0] == 0,
          "a %d-sample record produced a malformed table" % n)
    check(all(tbl[i] >= tbl[i - 1] for i in range(1, 65)),
          "a %d-sample record produced a non-monotonic table" % n)

# more buckets than samples: every bucket boundary is degenerate
words = [i % 2 for i in range(10)]
tbl = build_index(words, MASK, 4096, [], drop_last=False)
check(tbl[4096] == true_edges(words, MASK, []),
      "with more buckets than samples the total is wrong: %d != %d"
      % (tbl[4096], true_edges(words, MASK, [])))
check(all(tbl[i] >= tbl[i - 1] for i in range(1, 4097)),
      "with more buckets than samples the table is not monotonic")

# ---- 4. seams -------------------------------------------------------
# A seam suppresses the transition across it. The indexer and the oracle
# must agree about that, or the fix above would be papering over a
# different disagreement.
words = []
level = 0
for i in range(8192):
    if i % 97 == 0:
        level ^= 1
    words.append(level)
seams = [1024, 4096, 7000]
tbl = build_index(words, MASK, 1024, seams, drop_last=False)
check(tbl[1024] == true_edges(words, MASK, seams),
      "with seams the table total %d != the oracle %d"
      % (tbl[1024], true_edges(words, MASK, seams)))

# ---- 5. the shipped source must not have the line back ---------------
src = strip_comments(open(WINDOW, encoding="utf-8-sig").read())
body = src[src.find("private void BuildWindowIndex"):]
body = body[:body.find("_edgeBuckets = buckets;")]
check("cumulative[buckets] = cumulative[buckets - 1];" not in body,
      "BuildWindowIndex discards its final bucket again -- the last line "
      "overwrites a correctly computed record total with the count as of "
      "the start of the last bucket (LA storage audit M12)")
check("if (cumulative[i] < cumulative[i - 1]) cumulative[i] = cumulative[i - 1];"
      in body,
      "the monotonic fill is gone -- that one IS needed, for buckets no "
      "sample boundary fell into")

print("mirror_r695c_window_index: %d passed, %d failed"
      % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
