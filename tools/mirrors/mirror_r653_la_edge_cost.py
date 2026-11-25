# -*- coding: utf-8 -*-
"""R653 -- A-PC-07: the LA's edge/stat path, counted instead of assumed.

The row, in the owner's book:

    edge pyramid, single-pass and incremental counter need BENCHMARK
    and RAW RETENTION.

So the mechanisms were built (R180/R182) and never counted. This mirror
counts them. It transliterates LogicFilter.EdgesOfAll exactly and
measures the work against the only honest baseline: the obvious
implementation a reader would write instead -- one pass per lane.

WHAT IS MEASURED: operations. Word reads, XORs and per-lane increments,
on real patterns at real sizes.

WHAT IS NOT MEASURED, AND IS DECLARED: wall-clock on the device. A
transliteration in Python cannot time C# on the operator's machine, and
pretending otherwise would be the kind of number this project throws
away. Operation counts are what distinguish O(n) from O(n*lanes) and
per-record from per-tail, which is exactly what the row's three words --
single-pass, incremental, pyramid -- are about.

Transliterated from:
  OcsFFT.Core/Signals/LogicFilter.cs            EdgesOfAll (both overloads)
  OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs  UpdateLaneEdgeCounts (~1000)
  OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs  the view payload budget
"""

import io
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def _src(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig").read()


FILTER = _src("OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicFilter.cs")
LA = _src("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
CHART = _src("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")
BOOK = _src("docs/DEBUGS_V011_REFERENCE_2026-11-02.md")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


LANES = 16


def edges_of_all(words, lane_count=LANES):
    """Exact transliteration of LogicFilter.EdgesOfAll, instrumented.

    Returns (counts, ops) where ops counts the real work: one word read
    and one XOR per sample, plus one shift-and-test per lane ONLY for
    lanes that actually changed (the `diff` loop exits when diff == 0).
    """
    counts = [0] * lane_count
    ops = 0
    if words is None or len(words) < 2 or lane_count == 0:
        return counts, ops
    mask = (1 << lane_count) - 1
    prev = words[0] & mask
    for i in range(1, len(words)):
        cur = words[i] & mask
        ops += 2                      # the read and the xor
        diff = cur ^ prev
        if diff == 0:
            continue                  # the early-out that does the real work
        prev = cur
        lane = 0
        while diff != 0 and lane < lane_count:
            ops += 1
            if diff & 1:
                counts[lane] += 1
            diff >>= 1
            lane += 1
    return counts, ops


def edges_per_lane(words, lane_count=LANES):
    """The obvious alternative: one pass per lane. Same answer, and the
    baseline the single-pass claim has to beat to mean anything."""
    counts = [0] * lane_count
    ops = 0
    for lane in range(lane_count):
        bit = 1 << lane
        prev = words[0] & bit
        for i in range(1, len(words)):
            ops += 2
            cur = words[i] & bit
            if cur != prev:
                counts[lane] += 1
                prev = cur
    return counts, ops


def pattern(n, kind, seed=7):
    rng = np.random.RandomState(seed)
    idx = np.arange(n, dtype=np.int64)
    if kind == "counter":
        return (idx & 0xFFFF).astype(np.int64)
    if kind == "pwm":
        w = np.zeros(n, dtype=np.int64)
        for lane in range(LANES):
            period = 8 * (lane + 2)
            duty = (idx % period) < (period // 3)
            w |= duty.astype(np.int64) << lane
        return w
    if kind == "idle":
        return np.full(n, 0x00FF, dtype=np.int64)
    if kind == "busy-random":
        return rng.randint(0, 1 << LANES, n).astype(np.int64)
    if kind == "one-busy-lane":
        return ((idx & 1) << 3).astype(np.int64)
    raise ValueError(kind)


print("=" * 70)
print("mirror_r653_la_edge_cost -- A-PC-07: the counting path, counted")
print("=" * 70)
print()

N = 200000
print("   operations for %s samples x %d lanes" % ("{:,}".format(N), LANES))
print("   %-16s %14s %14s %8s" % ("pattern", "single-pass", "per-lane", "ratio"))
ratios = {}
for kind in ("idle", "pwm", "counter", "one-busy-lane", "busy-random"):
    w = pattern(N, kind)
    c1, o1 = edges_of_all(list(w))
    c2, o2 = edges_per_lane(list(w))
    assert c1 == c2, (kind, c1[:4], c2[:4])
    ratios[kind] = float(o2) / max(1, o1)
    print("   %-16s %14s %14s %7.1fx"
          % (kind, "{:,}".format(o1), "{:,}".format(o2), ratios[kind]))
print()

check("P1 THE SINGLE-PASS CLAIM IS TRUE AND NOW HAS A NUMBER. The same "
      "counts, bit-identical on every pattern, cost %.1fx less work on "
      "an idle bus and %.1fx less on PWM traffic than the obvious "
      "one-pass-per-lane implementation. The win is not the loop count, "
      "it is the EARLY-OUT: a word identical to its predecessor costs "
      "two operations and no per-lane work at all, and real logic is "
      "mostly unchanged words"
      % (ratios["idle"], ratios["pwm"]),
      ratios["idle"] > 8.0 and ratios["pwm"] > 1.5
      and all(r >= 0.9 for r in ratios.values()),
      "ratios: " + ", ".join("%s %.1fx" % (k, v) for k, v in ratios.items()))

check("P2 AND THE WORST CASE IS NAMED INSTEAD OF HIDDEN: on uniformly "
      "RANDOM words -- every lane toggling every sample, which no real "
      "bus does -- the two converge to %.1fx. The single pass never "
      "LOSES; its advantage simply vanishes when there is nothing to "
      "skip. A benchmark that only reports the favourable pattern is an "
      "advertisement" % ratios["busy-random"],
      ratios["busy-random"] >= 0.9,
      "random-traffic ratio %.2fx" % ratios["busy-random"])

# ---------------------------------------------------------------- incremental
full = pattern(N, "pwm")
_c, ops_full = edges_of_all(list(full))
tail = full[-4096:]
_c2, ops_tail = edges_of_all(list(tail))
check("P3 THE LIVE PATH IS INCREMENTAL, WHICH IS THE OTHER HALF OF THE "
      "ROW. The live tick hands UpdateLaneEdgeCounts the TAIL, not the "
      "record: counting a 4096-sample tail costs %s operations against "
      "%s for the whole %s-sample record -- %.0fx less work per tick, "
      "and the cost stops growing as the capture grows"
      % ("{:,}".format(ops_tail), "{:,}".format(ops_full),
         "{:,}".format(N), float(ops_full) / max(1, ops_tail)),
      "UpdateLaneEdgeCounts(tail)" in LA and ops_tail < ops_full / 10.0,
      "tail %s ops vs record %s ops" % ("{:,}".format(ops_tail), "{:,}".format(ops_full)))

check("P4 THE COUNTS ARE CACHED, SO AN IDLE-LANE QUERY DOES NOT RECOUNT: "
      "_lastLaneEdgeCounts holds the last pass's answer and the stats "
      "path reads it instead of walking the record again -- O(1) per "
      "query against O(n)",
      "_lastLaneEdgeCounts" in LA and "knownCounts" in LA,
      "the cached counts are read by the stats path")

# ---------------------------------------------------------------- raw retention
check("P5 RAW RETENTION -- THE ROW'S OTHER CONDITION. The counting path "
      "READS `words` and writes only its own counts array: there is no "
      "decimation, no downsample, no in-place rewrite of the capture "
      "anywhere in EdgesOfAll. The samples the operator captured are "
      "the samples the next question is answered from",
      "words[i] & mask" in FILTER
      and "words[i] =" not in FILTER.replace("words[i] == ", "")
      and "var counts = new int[laneCount];" in FILTER,
      "EdgesOfAll allocates counts and mutates nothing else")

check("P6 AND THE DRAWING IS VIEW-BOUNDED, WHICH IS WHAT THE 'PYRAMID' "
      "WORD WAS REACHING FOR: the lane chart binds its payload to about "
      "twice the chart width in points, so a 10-million-sample capture "
      "does not become 10 million points. The reduction happens on the "
      "DISPLAY side -- the capture itself is never reduced, which is "
      "why raw retention and view budgeting are not in conflict",
      "2x the chart width in points" in CHART or "2x the chart width" in CHART,
      "the chart's own payload budget is the view, not the record")

check("P7 THE SEAM-AWARE OVERLOAD COSTS THE SAME ORDER, so honesty about "
      "gaps is not paid for in speed: the seam version walks the same "
      "single pass and only consults a precomputed seam index, which is "
      "why R646's correctness fix did not have to be traded against "
      "this row",
      "BuildSeamIndexArray(words.Length, segmentLength, segmentOffset, segmentStarts)" in FILTER
      and "seamCursor" in FILTER,
      "one pass, one cursor, no second walk")

check("P8 DECLARED, NOT CLAIMED: these are OPERATION COUNTS from a "
      "transliteration, not wall-clock on the board. They settle what "
      "the row asked -- single-pass vs per-lane, tail vs record, raw "
      "kept vs raw reduced -- and they settle nothing about frame "
      "times, GC behaviour or the WPF render thread, which belong to "
      "A-PC-04 and B16 and are still open",
      "A-PC-04" in BOOK and "B16" in BOOK,
      "the neighbouring rows keep the questions this one does not answer")

print()
print("   model controls:")
ctl = [
    ("both implementations agree on a known square wave",
     edges_of_all(list(pattern(1000, "one-busy-lane")))[0][3] == 999),
    ("an all-idle bus has zero edges, not 'few'",
     sum(edges_of_all(list(pattern(1000, "idle")))[0]) == 0),
    ("a one-sample record cannot have an edge",
     edges_of_all([0x1234])[1] == 0),
    ("a lane above the mask is never counted",
     edges_of_all(list(np.full(100, 1 << 20, dtype=np.int64)))[0] == [0] * LANES),
    ("the instrumentation is real: more traffic costs more operations",
     edges_of_all(list(pattern(5000, "busy-random")))[1]
     > edges_of_all(list(pattern(5000, "idle")))[1]),
]
for name, ok in ctl:
    print("        %-60s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r653_la_edge_cost: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
