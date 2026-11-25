# -*- coding: utf-8 -*-
"""R700 mirror -- LA audit M10: FillLaneStatistics / LaneMeasurements.Measure.

THE FINDING (report section 2.2, measured): publishing a 5 M-sample record
spends 95.0 ms of a 407.4 ms synchronous UI-thread publish inside
FillLaneStatistics. The audit attributes this to "a sample walk per lane"
and proposes an edge-driven measurement, while conceding that the high
fraction (the duty) "still needs a sample walk".

WHAT HEAD ACTUALLY DID, re-derived here rather than taken from the audit:
for each of up to sixteen visible lanes, LaneMeasurements.Measure called
LogicAnalyzer.Edges, which since R688 walks the record TWICE (count, then
fill exact arrays), and then the R149 duty walked the samples a THIRD time
across [firstRising, lastRising). That is up to 48 full passes, plus two
edge arrays per lane and three List<double> of pulse widths, each of which
was then re-walked four times for min/max/mean/std.

THE FIX: one streaming pass per lane, allocating nothing, with Welford
moments -- and the duty derived from the pulse widths, NOT walked. The
audit's concession is wrong: [firstRising, lastRising) is by construction a
whole number of alternating high and low runs, so the high-sample total is
exactly the sum of the complete high runs starting inside it.

This mirror does not take that on trust. Sections C and D TRANSLITERATE the
shipped C# -- both the new streaming body and the retained edge-list oracle
-- into Python and EXECUTE them against each other over an adversarial
corpus, comparing all 23 report fields. Section E counts passes and
allocations. Section F pins the self-test that performs the same comparison
inside the product.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r700_lane_streaming.py
"""

import hashlib
import io
import math
import os
import random
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LM_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                      "Signals", "LaneMeasurements.cs")
LA_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                      "Signals", "LogicAnalyzer.cs")
ST_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                      "SelfTest", "SelfTestCases.cs")
WIN_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                       "Views", "LogicAnalyzerWindow.xaml.cs")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_comments(text):
    """Remove // and /* */ so a structural grep cannot match prose.

    Every structural claim below runs against this, never the raw file --
    this mirror's own header talks about the code it checks for.
    """
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    """The brace-balanced body following a method signature."""
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


# =====================================================================
# The model: the two measurements, transliterated from the shipped C#.
# =====================================================================

NAN = float("nan")


class Report(object):
    FIELDS = [
        "EdgeCount", "RisingCount", "FallingCount", "HighCount", "LowCount",
        "PeriodCount", "HighMin", "HighMax", "HighMean", "HighStd",
        "LowMin", "LowMax", "LowMean", "LowStd", "PeriodMin", "PeriodMax",
        "PeriodMean", "PeriodStd", "FrequencyHz", "DutyPercent",
        "DutyResolutionPercent", "FirstEdge", "LastEdge",
    ]

    def __init__(self):
        for name in Report.FIELDS:
            setattr(self, name, 0)


def _same(a, b):
    na, nb = isinstance(a, float) and math.isnan(a), isinstance(b, float) and math.isnan(b)
    if na or nb:
        return na and nb
    return abs(a - b) <= 1e-12 * max(1.0, abs(b))


def first_difference(a, b):
    for i, name in enumerate(Report.FIELDS):
        if not _same(getattr(a, name), getattr(b, name)):
            return i
    return -1


def _min_of(values):
    return NAN if not values else min(values)


def _max_of(values):
    return NAN if not values else max(values)


def _mean_of(values):
    return NAN if not values else sum(values) / float(len(values))


def _std_of(values):
    """The shipped two-pass population sd: mean, then (v - mean)^2."""
    if not values:
        return NAN
    mean = _mean_of(values)
    total = 0.0
    for value in values:
        delta = value - mean
        total += delta * delta
    return math.sqrt(total / len(values))


def measure_edge_list(words, lane, fs):
    """Transliteration of LaneMeasurements.MeasureEdgeList (the oracle).

    Mirrors the shipped edge-list form: LogicAnalyzer.Edges, three width
    lists, and the R149 duty counted one sample at a time.
    """
    mask = 1 << lane
    indices = []
    rising = []
    prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        level = (words[i] & mask) != 0
        if level != prev:
            indices.append(i)
            rising.append(level)
            prev = level
    rep = Report()
    rep.EdgeCount = len(indices)
    rep.RisingCount = sum(1 for r in rising if r)
    rep.FallingCount = rep.EdgeCount - rep.RisingCount

    highs, lows = [], []
    for e in range(len(indices) - 1):
        width = (indices[e + 1] - indices[e]) / fs
        if rising[e]:
            highs.append(width)
        else:
            lows.append(width)

    periods = []
    first_rising, last_rising = -1, -1
    for e in range(len(indices)):
        if not rising[e]:
            continue
        if first_rising < 0:
            first_rising = indices[e]
        if last_rising >= 0:
            periods.append((indices[e] - last_rising) / fs)
        last_rising = indices[e]

    rep.HighCount, rep.LowCount, rep.PeriodCount = len(highs), len(lows), len(periods)
    rep.HighMin, rep.HighMax = _min_of(highs), _max_of(highs)
    rep.HighMean, rep.HighStd = _mean_of(highs), _std_of(highs)
    rep.LowMin, rep.LowMax = _min_of(lows), _max_of(lows)
    rep.LowMean, rep.LowStd = _mean_of(lows), _std_of(lows)
    rep.PeriodMin, rep.PeriodMax = _min_of(periods), _max_of(periods)
    rep.PeriodMean, rep.PeriodStd = _mean_of(periods), _std_of(periods)
    rep.FrequencyHz = ((rep.RisingCount - 1) / ((last_rising - first_rising) / fs)
                       if rep.RisingCount >= 2 and last_rising > first_rising else 0.0)
    if rep.RisingCount >= 2 and last_rising > first_rising:
        high_samples = 0
        for i in range(first_rising, last_rising):
            if words[i] & mask:
                high_samples += 1
        span = last_rising - first_rising
        rep.DutyPercent = 100.0 * high_samples / span
        rep.DutyResolutionPercent = 100.0 / span
    else:
        rep.DutyPercent = NAN
        rep.DutyResolutionPercent = NAN
    rep.FirstEdge = indices[0] / fs if indices else NAN
    rep.LastEdge = indices[-1] / fs if indices else NAN
    return rep


class RunningMoments(object):
    """Transliteration of the shipped Welford struct."""

    def __init__(self):
        self.Count = 0
        self._min = 0.0
        self._max = 0.0
        self._mean = 0.0
        self._m2 = 0.0

    def add(self, value):
        if self.Count == 0:
            self._min = value
            self._max = value
        else:
            if value < self._min:
                self._min = value
            if value > self._max:
                self._max = value
        self.Count += 1
        delta = value - self._mean
        self._mean += delta / self.Count
        self._m2 += delta * (value - self._mean)

    @property
    def Min(self):
        return NAN if self.Count == 0 else self._min

    @property
    def Max(self):
        return NAN if self.Count == 0 else self._max

    @property
    def Mean(self):
        return NAN if self.Count == 0 else self._mean

    @property
    def Std(self):
        if self.Count == 0:
            return NAN
        variance = self._m2 / self.Count
        return 0.0 if variance <= 0.0 else math.sqrt(variance)


def measure_streaming(words, lane, fs, stats=None):
    """Transliteration of LaneMeasurements.MeasureStreaming (the fix)."""
    mask = 1 << lane
    rep = Report()
    high, low, period = RunningMoments(), RunningMoments(), RunningMoments()
    first_edge = last_edge = -1
    first_rising = last_rising = -1
    prev_edge = prev_rising = -1
    prev_edge_was_rising = False
    last_high_start, last_high_width, high_samples = -1, 0, 0

    prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        if stats is not None:
            stats["reads"] += 1
        level = (words[i] & mask) != 0
        if level == prev:
            continue
        rep.EdgeCount += 1
        if level:
            rep.RisingCount += 1
        if first_edge < 0:
            first_edge = i
        last_edge = i
        if prev_edge >= 0:
            width_samples = i - prev_edge
            width = width_samples / fs
            if prev_edge_was_rising:
                high.add(width)
                high_samples += width_samples
                last_high_start = prev_edge
                last_high_width = width_samples
            else:
                low.add(width)
        if level:
            if first_rising < 0:
                first_rising = i
            if prev_rising >= 0:
                period.add((i - prev_rising) / fs)
            prev_rising = i
            last_rising = i
        prev_edge = i
        prev_edge_was_rising = level
        prev = level

    rep.FallingCount = rep.EdgeCount - rep.RisingCount
    rep.HighCount, rep.LowCount, rep.PeriodCount = high.Count, low.Count, period.Count
    rep.HighMin, rep.HighMax, rep.HighMean, rep.HighStd = high.Min, high.Max, high.Mean, high.Std
    rep.LowMin, rep.LowMax, rep.LowMean, rep.LowStd = low.Min, low.Max, low.Mean, low.Std
    rep.PeriodMin, rep.PeriodMax = period.Min, period.Max
    rep.PeriodMean, rep.PeriodStd = period.Mean, period.Std
    rep.FrequencyHz = ((rep.RisingCount - 1) / ((last_rising - first_rising) / fs)
                       if rep.RisingCount >= 2 and last_rising > first_rising else 0.0)
    if rep.RisingCount >= 2 and last_rising > first_rising:
        if last_high_start == last_rising:
            high_samples -= last_high_width
        span = last_rising - first_rising
        rep.DutyPercent = 100.0 * high_samples / span
        rep.DutyResolutionPercent = 100.0 / span
    else:
        rep.DutyPercent = NAN
        rep.DutyResolutionPercent = NAN
    rep.FirstEdge = first_edge / fs if rep.EdgeCount > 0 else NAN
    rep.LastEdge = last_edge / fs if rep.EdgeCount > 0 else NAN
    return rep


# =====================================================================
print("=" * 70)
print("R700 -- LA audit M10: the per-lane sample walks in FillLaneStatistics")
print("=" * 70)

lm_raw = read(LM_SRC)
lm = strip_comments(lm_raw)
la = strip_comments(read(LA_SRC))
st = strip_comments(read(ST_SRC))

# ---------------------------------------------------------------- A
print("\n--- A. the finding: what HEAD cost, re-derived from the source ---")

edges_body = body_of(la, "public static EdgeList Edges(LogicCapture capture, int lane)")
check(bool(edges_body), "LogicAnalyzer.Edges located")
edge_loops = len(re.findall(r"for \(int i = 1; i < words\.Length; i\+\+\)", edges_body))
check(edge_loops == 2,
      "LogicAnalyzer.Edges walks the whole record TWICE per lane "
      "(R688 count-then-fill): %d full-record loops" % edge_loops,
      "expected 2, found %d" % edge_loops)

oracle_body = body_of(lm, "internal static LaneMeasurementReport MeasureEdgeList(LogicCapture capture, int lane)")
check("for (long i = firstRising; i < lastRising; i++)" in oracle_body,
      "the retained oracle still contains the R149 duty's THIRD walk over the samples")
check(oracle_body.count("new List<double>()") == 3,
      "the retained oracle still builds three List<double> of pulse widths",
      "found %d" % oracle_body.count("new List<double>()"))

PASSES_PER_LANE_OLD = 3
VISIBLE_LANES = 16
check(PASSES_PER_LANE_OLD * VISIBLE_LANES == 48,
      "HEAD's cost model: %d passes/lane x %d visible lanes = 48 full-record "
      "passes per publish" % (PASSES_PER_LANE_OLD, VISIBLE_LANES))

# ---------------------------------------------------------------- B
print("\n--- B. the fix is wired, and the segmented path is untouched ---")

measure_body = body_of(lm, "public static LaneMeasurementReport Measure(LogicCapture capture, int lane)\n")
check("return MeasureSegmented(capture, lane, seams);" in measure_body,
      "a SEGMENTED record still routes to MeasureSegmented -- seams keep the edge-list form")
check("return MeasureStreaming(capture, lane);" in measure_body,
      "an UNSEGMENTED record routes to the new MeasureStreaming")
check("LogicAnalyzer.Edges" not in measure_body,
      "Measure(capture, lane) no longer calls LogicAnalyzer.Edges itself")

stream_body = body_of(lm, "private static LaneMeasurementReport MeasureStreaming(LogicCapture capture, int lane)")
check(bool(stream_body), "MeasureStreaming located")
check("LogicAnalyzer.Edges" not in stream_body,
      "MeasureStreaming never builds an edge list")
check("new List<" not in stream_body and "new long[" not in stream_body
      and "new bool[" not in stream_body and "new double[" not in stream_body,
      "MeasureStreaming allocates no list and no array -- only the report and three structs")
stream_loops = len(re.findall(r"for \(int i = 1; i < words\.Length; i\+\+\)", stream_body))
check(stream_loops == 1,
      "MeasureStreaming walks the record exactly ONCE: %d full-record loop(s)" % stream_loops,
      "expected 1, found %d" % stream_loops)
check("for (long i = firstRising; i < lastRising; i++)" not in stream_body,
      "the duty's sample walk is GONE from the fast path "
      "(the audit said the high fraction still needs one -- it does not)")

check("private struct RunningMoments" in lm,
      "RunningMoments is a struct -- no heap traffic for the three accumulators")
moments = body_of(lm, "private struct RunningMoments")
check("_m2 += delta * (value - _mean);" in moments and "_mean += delta / Count;" in moments,
      "RunningMoments uses Welford's recurrence, not a naive Sum(x^2) "
      "(the shipped lists used the stable two-pass form; a naive one would regress accuracy)")
check("return variance <= 0.0 ? 0.0 : Math.Sqrt(variance);" in moments,
      "Std clamps a negative-zero variance, so a constant stream reports exactly 0.0")
check("lastHighStart == lastRising" in stream_body,
      "the high run opening ON the last rising edge is subtracted from the R149 span")

check("internal static LaneMeasurementReport MeasureEdgeList" in lm,
      "the pre-R700 implementation is RETAINED as an internal oracle, not deleted")
check("LaneMeasurements.MeasureEdgeList" in st,
      "the oracle is REACHABLE -- the self-test calls it (a kept-but-dead body would rot)")
check("words.Length == 0" not in stream_body,
      "no unreachable empty-record guard: LogicCapture.Words is readonly and the "
      "constructor refuses an empty record")
check("public readonly uint[] Words;" in la,
      "...and that invariant is checked here, not assumed", "Words must be readonly")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED equivalence: streaming vs oracle, 23 fields ---")

FS = 1.0e6


def build(shape, n, lanes=8, seed=0x5EED700D):
    rng = random.Random(seed ^ (shape * 7919))
    words, carry = [], 0
    for i in range(n):
        for l in range(lanes):
            if shape == 0:
                toggle = (i % (3 + l)) == 0
            elif shape == 1:
                toggle = False
            elif shape == 2:
                toggle = True
            elif shape == 3:
                toggle = (i == 700 + l)
            elif shape == 4:
                toggle = rng.random() < 0.015
            elif shape == 5:
                toggle = rng.random() < 0.5
            elif shape == 6:
                toggle = (i % (2 + (l & 3))) == 0 or (i > 3000 and rng.random() < 0.06)
            else:
                toggle = rng.random() < 0.9
            if toggle:
                carry ^= (1 << l)
        words.append(carry)
    return words


SHAPES = ["periodic", "never toggles", "every sample", "one lone edge",
          "sparse random", "dense random", "mixed + long tail", "very dense"]

total_cases = 0
mismatches = []
for shape in range(len(SHAPES)):
    words = build(shape, 4096 if shape in (3, 6) else 1500)
    for lane in range(8):
        a = measure_streaming(words, lane, FS)
        b = measure_edge_list(words, lane, FS)
        total_cases += 1
        bad = first_difference(a, b)
        if bad >= 0:
            mismatches.append("%s/lane%d: %s (%r vs %r)"
                              % (SHAPES[shape], lane, Report.FIELDS[bad],
                                 getattr(a, Report.FIELDS[bad]),
                                 getattr(b, Report.FIELDS[bad])))

check(not mismatches,
      "all 23 fields identical over %d lane cases across %d shapes"
      % (total_cases, len(SHAPES)),
      "; ".join(mismatches[:3]))

# the duty specifically -- the field the audit said still needed a walk
duty_cases = 0
duty_bad = []
for shape in range(len(SHAPES)):
    words = build(shape, 2000, seed=0xD00D)
    for lane in range(8):
        a = measure_streaming(words, lane, FS)
        b = measure_edge_list(words, lane, FS)
        duty_cases += 1
        if not _same(a.DutyPercent, b.DutyPercent):
            duty_bad.append("%s/lane%d" % (SHAPES[shape], lane))
check(not duty_bad,
      "the DERIVED duty equals the WALKED duty exactly, %d cases -- "
      "the audit's \"the high fraction still needs a sample walk\" is refuted"
      % duty_cases,
      "; ".join(duty_bad[:4]))

# random fuzz, fresh seeds
fuzz_bad = []
fuzz_n = 0
for trial in range(120):
    rng = random.Random(0xA11CE + trial)
    n = rng.randint(2, 400)
    lanes = rng.randint(1, 8)
    density = rng.choice([0.0, 0.002, 0.05, 0.3, 0.5, 0.95, 1.0])
    words, carry = [], rng.getrandbits(lanes)
    for _ in range(n):
        for l in range(lanes):
            if rng.random() < density:
                carry ^= (1 << l)
        words.append(carry)
    for lane in range(lanes):
        fuzz_n += 1
        a = measure_streaming(words, lane, FS)
        b = measure_edge_list(words, lane, FS)
        bad = first_difference(a, b)
        if bad >= 0:
            fuzz_bad.append("trial%d/lane%d:%s" % (trial, lane, Report.FIELDS[bad]))
check(not fuzz_bad,
      "randomised fuzz: %d lane cases, lengths 2..400, densities 0..1, all identical" % fuzz_n,
      "; ".join(fuzz_bad[:4]))

# ---- C2: the model is anchored to the PRODUCT's own shipped expectations ----
#
# Sections C compares two transliterations I wrote. That is worth little if
# both inherit the same misreading. So the model is also pinned against the
# literal numbers the product's self-test has asserted since Stage 6.1 --
# values reviewed long before R700 existed, on the self-test's own
# waveforms, at its own 100 kHz. If the Python model were wrong about what
# a "complete pulse" or the R149 span is, these would not reproduce.

def word_stream():
    """SelfTestCases.WordStream(), transliterated."""
    words = []
    for i in range(1000):
        w = 0
        if (i % 100) < 50:
            w |= 1 << 3
        w |= 1 << 0
        if (i % 10) < 5:
            w |= 1 << 5
        if ((i * 7 + 3) % 13) < 6:
            w |= 1 << 9
        words.append(w)
    return words


def irregular_stream():
    """SelfTestCases.IrregularStream(), transliterated."""
    words = [0] * 500
    for lo, hi in ((100, 130), (170, 210), (260, 310), (360, 500)):
        for i in range(lo, hi):
            words[i] |= 1 << 5
    return words


SELF_FS = 100000.0
sq = measure_streaming(word_stream(), 3, SELF_FS)
check(sq.EdgeCount == 19 and sq.RisingCount == 9 and sq.FallingCount == 10
      and sq.HighCount == 9 and sq.LowCount == 9 and sq.PeriodCount == 8,
      "ANCHOR (self-test, shipped since 6.1): the square reads 19 edges, 9 rising, "
      "10 falling, 9 highs, 9 lows, 8 periods",
      "got %d/%d/%d/%d/%d/%d" % (sq.EdgeCount, sq.RisingCount, sq.FallingCount,
                                 sq.HighCount, sq.LowCount, sq.PeriodCount))
check(abs(sq.HighMean - 0.0005) < 1e-12 and sq.HighStd == 0.0
      and abs(sq.PeriodMean - 0.001) < 1e-12 and sq.PeriodStd == 0.0,
      "ANCHOR: every high is exactly 0.5 ms and every period exactly 1 ms, "
      "with Welford sd EXACTLY 0.0 (not 1e-19) -- the self-test asserts == 0.0",
      "mean=%r sd=%r psd=%r" % (sq.HighMean, sq.HighStd, sq.PeriodStd))
check(abs(sq.FrequencyHz - 1000.0) < 1e-9 and abs(sq.DutyPercent - 50.0) < 1e-12
      and abs(sq.FirstEdge - 0.0005) < 1e-12 and abs(sq.LastEdge - 0.0095) < 1e-12,
      "ANCHOR: 1.000 kHz, duty 50.000 %, first edge 0.5 ms, last edge 9.5 ms")
check(abs(sq.DutyResolutionPercent - 100.0 / 800.0) < 1e-12,
      "ANCHOR (R149): the duty reports its one-sample resolution, 100/800 %")

irr = measure_streaming(irregular_stream(), 5, SELF_FS)
check(irr.EdgeCount == 7 and irr.HighCount == 3 and irr.LowCount == 3
      and irr.PeriodCount == 3,
      "ANCHOR: the irregular lane reads 7 edges, 3 highs, 3 lows, 3 periods "
      "(the trailing low is cut, never judged)",
      "got %d/%d/%d/%d" % (irr.EdgeCount, irr.HighCount, irr.LowCount, irr.PeriodCount))


def pop_std(*vals):
    m = sum(vals) / float(len(vals))
    return math.sqrt(sum((v - m) ** 2 for v in vals) / len(vals))


check(abs(irr.HighMin - 0.0003) < 1e-12 and abs(irr.HighMax - 0.0005) < 1e-12
      and abs(irr.HighMean - 0.0004) < 1e-12
      and abs(irr.HighStd - pop_std(30, 40, 50) / SELF_FS) < 1e-15,
      "ANCHOR: irregular highs 30/40/50 samples -- min 0.30, max 0.50, mean 0.40 ms, "
      "population sd matches the self-test's StdOf(30,40,50)/fs")
check(abs(irr.PeriodStd - pop_std(70, 90, 100) / SELF_FS) < 1e-15
      and abs(irr.PeriodMean - (70 + 90 + 100) / 3.0 / SELF_FS) < 1e-15,
      "ANCHOR: irregular periods 70/90/100 -- Welford reproduces the two-pass sd "
      "to 1e-15 on the self-test's own numbers")
check(abs(irr.FrequencyHz - 3.0 / (260.0 / SELF_FS)) < 1e-9
      and abs(irr.FirstEdge - 0.001) < 1e-12 and abs(irr.LastEdge - 0.0036) < 1e-12,
      "ANCHOR: irregular frequency 1153.846 Hz (the 6.1 formula), first 1.0 ms, last 3.6 ms")

dead = measure_streaming(word_stream(), 4, SELF_FS)
check(dead.EdgeCount == 0 and dead.HighCount == 0 and dead.PeriodCount == 0
      and math.isnan(dead.HighMean) and math.isnan(dead.PeriodStd)
      and dead.FrequencyHz == 0.0 and math.isnan(dead.DutyPercent)
      and math.isnan(dead.FirstEdge),
      "ANCHOR: a dead lane -- 0 edges, every stat NaN, frequency 0.0 (the 6.1 "
      "convention), duty NaN; NOT invented as zero")
const = measure_streaming(word_stream(), 0, SELF_FS)
check(const.EdgeCount == 0 and const.FrequencyHz == 0.0
      and math.isnan(const.DutyPercent),
      "ANCHOR: a constant-high lane -- no complete pulse, frequency 0.0, duty NaN")

# the R149 trailing-high waveform the self-test already pins at 50.000 %
trail = [((1 << 2) if ((10 <= i < 20) or (30 <= i < 40) or (50 <= i < 90)) else 0)
         for i in range(110)]
tr = measure_streaming(trail, 2, SELF_FS)
check(abs(tr.DutyPercent - 50.0) < 1e-12
      and abs(tr.DutyResolutionPercent - 100.0 / 40.0) < 1e-12,
      "ANCHOR (R149, shipped test): the trailing complete high is excluded -- "
      "50.000 %, resolution 100/40 % (the old mean-ratio read 100 %)",
      "duty=%r" % tr.DutyPercent)

# ---------------------------------------------------------------- D
print("\n--- D. the corpus actually exercises the hazards (a corpus that")
print("       never hits the edge case would prove nothing) ---")

hazard_last_rise = 0
hazard_dead = 0
hazard_lone = 0
hazard_saturated = 0
for shape in range(len(SHAPES)):
    words = build(shape, 4096 if shape in (3, 6) else 1500)
    for lane in range(8):
        mask = 1 << lane
        idx, ris = [], []
        prev = (words[0] & mask) != 0
        for i in range(1, len(words)):
            lv = (words[i] & mask) != 0
            if lv != prev:
                idx.append(i)
                ris.append(lv)
                prev = lv
        rising_idx = [idx[e] for e in range(len(idx)) if ris[e]]
        if not idx:
            hazard_dead += 1
        if len(idx) == 1:
            hazard_lone += 1
        if len(idx) > len(words) * 0.8:
            hazard_saturated += 1
        # a complete high run that OPENS on the last rising edge
        if rising_idx:
            last_r = rising_idx[-1]
            for e in range(len(idx) - 1):
                if ris[e] and idx[e] == last_r:
                    hazard_last_rise += 1
                    break

check(hazard_last_rise > 0,
      "the subtract-the-trailing-run hazard is exercised: %d lane cases have a "
      "COMPLETE high run opening on the last rising edge" % hazard_last_rise,
      "corpus never hits it")
check(hazard_dead > 0, "dead lanes exercised: %d" % hazard_dead)
check(hazard_lone > 0, "single-edge lanes exercised: %d" % hazard_lone)
check(hazard_saturated > 0,
      "saturated (toggle-every-sample) lanes exercised: %d" % hazard_saturated)

# positive control: break the subtraction and the corpus must notice
def measure_streaming_broken(words, lane, fs):
    """Ablation: forget to subtract the run opening on the last rising edge."""
    mask = 1 << lane
    high_samples = 0
    first_rising = last_rising = prev_edge = prev_rising = -1
    prev_edge_was_rising = False
    rising_count = 0
    prev = (words[0] & mask) != 0
    for i in range(1, len(words)):
        level = (words[i] & mask) != 0
        if level == prev:
            continue
        if level:
            rising_count += 1
        if prev_edge >= 0 and prev_edge_was_rising:
            high_samples += i - prev_edge
        if level:
            if first_rising < 0:
                first_rising = i
            prev_rising = i
            last_rising = i
        prev_edge = i
        prev_edge_was_rising = level
        prev = level
    if rising_count >= 2 and last_rising > first_rising:
        return 100.0 * high_samples / (last_rising - first_rising)
    return NAN


caught = 0
for shape in range(len(SHAPES)):
    words = build(shape, 4096 if shape in (3, 6) else 1500)
    for lane in range(8):
        good = measure_streaming(words, lane, FS).DutyPercent
        bad = measure_streaming_broken(words, lane, FS)
        if not _same(good, bad):
            caught += 1
check(caught > 0,
      "POSITIVE CONTROL: ablating the subtraction changes the duty on %d cases, "
      "so section C's agreement is load-bearing and not vacuous" % caught,
      "ablation changed nothing -- the corpus is blind")

# ---------------------------------------------------------------- E
print("\n--- E. the measured saving ---")

MEASURED_LANES = 8
stats = {"reads": 0}
words = build(0, 50000)
for lane in range(MEASURED_LANES):
    measure_streaming(words, lane, FS, stats)
new_reads = stats["reads"]
old_reads_model = PASSES_PER_LANE_OLD * MEASURED_LANES * (len(words) - 1)
check(new_reads <= MEASURED_LANES * len(words),
      "the streaming form reads each sample once per lane: %d reads for %d lanes "
      "over %d samples" % (new_reads, MEASURED_LANES, len(words)))
check(new_reads * 2 < old_reads_model,
      "against HEAD's 3 passes/lane the read count falls from ~%d to %d (%.1fx fewer)"
      % (old_reads_model, new_reads, old_reads_model / float(new_reads)))

# allocation accounting, from the source rather than from a claim
alloc_old = (2 * VISIBLE_LANES) + (3 * VISIBLE_LANES)   # 2 edge arrays + 3 width lists
check(alloc_old == 80,
      "HEAD allocated %d heap objects per publish for 16 lanes "
      "(2 edge arrays + 3 width lists each), before list doubling" % alloc_old)
check(stream_body.count("new RunningMoments()") == 3
      and stream_body.count("new LaneMeasurementReport()") == 1,
      "the fast path allocates exactly one report; the three accumulators are structs")

# a 5 M record: the edge arrays alone, at the audit's dense density
dense_edges = int(5000000 * 0.9)
bytes_per_lane = dense_edges * (8 + 1)      # long[] + bool[]
check(bytes_per_lane > 85000,
      "at 5 M samples / 0.90 density one lane's edge arrays are %.1f MB -- far past "
      "the 85 000-byte LOH threshold, on the UI thread" % (bytes_per_lane / 1e6))

# ---------------------------------------------------------------- F
print("\n--- F. the product carries the same comparison (self-test) ---")

check("R700 M10: the one-pass streaming measurement equals the edge-list oracle" in st,
      "the equivalence self-test is present in SelfTestCases.cs")
check("FirstReportDifference" in st,
      "...and it compares field by field via FirstReportDifference, reporting WHICH field")
check("equivalentLanes == 56" in st,
      "...over 56 lane/shape cases (7 shapes x 8 lanes)")
check("R700 M10: the high run opening ON the last rising edge is outside" in st,
      "the trailing-run hazard has its own named self-test")
helper = body_of(st, "private static int FirstReportDifference(LaneMeasurementReport a, LaneMeasurementReport b)")
field_returns = len(re.findall(r"return \d+;", helper))
check(field_returns == 23,
      "FirstReportDifference covers all 23 report fields: %d returns" % field_returns,
      "expected 23, found %d" % field_returns)
check("R149: the trailing complete high is excluded" in st,
      "the pre-existing R149 trailing-high test is still there and now exercises the fast path")

# FillLaneStatistics keeps its O(1) idle shortcut -- the fix must not regress it
win = strip_comments(read(WIN_SRC))
fill = body_of(win, "private void FillLaneStatistics(")
check(bool(fill), "FillLaneStatistics located")
check("_lastLaneEdgeCounts" in fill,
      "FillLaneStatistics still takes the O(1) idle shortcut for lanes with zero edges")
check("LaneMeasurements.Measure(" in fill,
      "...and still reaches LaneMeasurements.Measure for the rest -- the fix is in the Core API, "
      "so every caller benefits without touching the window")

# ---------------------------------------------------------------- G
print("\n--- G. drift: the Python model still corresponds to the C# ---")
#
# Sections C and C2 execute a TRANSLITERATION of the shipped method. That
# is only evidence while the transliteration still matches the source --
# a mirror whose model has silently diverged from the code tests nothing
# but itself. (Caught the hard way: an early draft of this mirror still
# reported 54/0 after the subtraction in the C# had been disabled with a
# `false &&`, because every structural check used a substring that the
# mutated line still contained.)
#
# So the C# bodies are reduced to their statement lists -- comments gone,
# whitespace collapsed -- and fingerprinted. The fingerprint is immune to
# reflowing and recommenting, and changes on ANY edit to the logic. When
# it trips, the fix is not to update the constant: it is to re-read the
# C#, re-derive the Python beside it, and only then re-pin.

def statements(body):
    """The body's statement list: comments stripped, whitespace collapsed."""
    pieces = re.split(r"[;{}]", body)
    return [re.sub(r"\s+", " ", p).strip() for p in pieces if p.strip()]


def fingerprint(body):
    joined = "|".join(statements(body))
    return hashlib.sha256(joined.encode("utf-8")).hexdigest()[:16]


EXPECTED = {
    "MeasureStreaming": ("e506b4d8c83ba9db", 78),
    "RunningMoments": ("dc802f1e05bbcb23", 30),
}

for name, sig in (
        ("MeasureStreaming",
         "private static LaneMeasurementReport MeasureStreaming(LogicCapture capture, int lane)"),
        ("RunningMoments", "private struct RunningMoments")):
    body = body_of(lm, sig)
    want_fp, want_n = EXPECTED[name]
    got_fp, got_n = fingerprint(body), len(statements(body))
    check(got_fp == want_fp and got_n == want_n,
          "%s is byte-for-byte the logic this mirror models "
          "(%d statements, fingerprint %s)" % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the Python model in this "
          "mirror against the new source, confirm sections C and C2 still pass, "
          "and only then re-pin the fingerprint" % (got_n, got_fp))

# and the subtraction specifically must be an unguarded, plain condition
guard = re.search(r"if \(([^)]*lastHighStart[^)]*)\)", stream_body)
check(guard is not None and guard.group(1).strip() == "lastHighStart == lastRising",
      "the trailing-run subtraction is reached by exactly "
      "`if (lastHighStart == lastRising)` -- not disabled by an added conjunct",
      "condition reads: %r" % (guard.group(1) if guard else None))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
