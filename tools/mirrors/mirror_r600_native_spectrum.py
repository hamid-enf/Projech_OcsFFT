#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# =====================================================================
# ENF OcsFFT — mirror_r600_native_spectrum.py
# ---------------------------------------------------------------------
# R600. Sixth engine area of the Charting.Native coverage campaign:
# THE SPECTRUM DISPLAY PATH.
#
#   OcsFFT.Charting.Native/NativeSpectrumBars.cs    (102 lines)
#   OcsFFT.Charting.Native/NativeSpectrumSlice.cs   ( 55 lines)
#   OcsFFT.Charting.Native/NativeFrequencyTicks.cs  ( 58 lines)
#
# all of which had ZERO executable coverage.
#
# THE THEME. A spectrum display is where an instrument is most tempted
# to lie. Three temptations, three refusals in this engine:
#
#   1. A screen column is narrower than the bin grid, so something must
#      be dropped. The engine shows the LARGEST SUPPLIED bin and never
#      an average, an interpolation or a synthesised value -- and where
#      a gap touches the column it shows NOTHING AT ALL, erasing a peak
#      it had already found rather than presenting it next to a hole.
#   2. Zooming the frequency axis must not resample. The slice windows
#      by the analyzer's OWN STORED coordinates, never by recomputing
#      bin_index * bin_width -- the two disagree once accumulation has
#      drifted, and the stored value is the one that is true.
#   3. The unit on the frequency axis follows ABSOLUTE FREQUENCY, not
#      bandwidth. This is the exact OPPOSITE of NativeTimeTicks (R597),
#      which picks its unit from the SPAN. A 10 Hz zoom around a 1 MHz
#      carrier stays labelled in MHz instead of flipping to Hz.
#
# MIRROR-FIRST LAW. Every golden here is printed by this file BEFORE a
# line of C# is written. The mirror has refuted its own author in nine
# consecutive rounds (R592, R593, R594-audit, R595, R596, R597, R598,
# R599) and the refutations are recorded in-file, not quietly deleted.
#
# REFUTED DRAFTS KEPT IN THIS FILE (see the comments at L9 and L2):
#   * A draft of L9 asserted that TryMaxKnown's `break` could terminate
#     a scan EARLY AND WRONG on a non-monotonic trace. It cannot:
#     NativeTrace's constructor rejects any X array that is not
#     STRICTLY INCREASING, so the unsorted trace that law needed is
#     unconstructable. The law was rewritten as an equivalence proof
#     (early-break == full scan) over a brute-force sweep instead.
#   * A draft of fixture B used a 10-wide viewport with 10 buckets, so
#     bucket boundaries landed on values like 0.3 that are not binary
#     exact; (int)(0.3*10) is 2, not 3, and the fixture's arithmetic
#     was ambiguous. Replaced with a 16-wide viewport and 16 buckets,
#     where every boundary is a dyadic rational and the bucket index of
#     an integer sample is that integer, exactly.
#
# Run:  python3 tools/mirrors/mirror_r600_native_spectrum.py
# =====================================================================

from __future__ import print_function

import math
import sys
from decimal import Decimal, ROUND_HALF_UP

N = [0]
FAIL = []


def check(name, ok, detail=""):
    N[0] += 1
    if ok:
        print("PASS  " + name)
    else:
        FAIL.append(name)
        print("FAIL  " + name + ("   " + detail if detail else ""))


def law(title):
    print("")
    print("-" * 70)
    print(title)
    print("-" * 70)


MASK64 = (1 << 64) - 1


class Lcg(object):
    """The battery's shared 64-bit LCG. If you touch it, touch the C#."""

    def __init__(self, seed):
        self.s = seed & MASK64

    def next_u64(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) & MASK64
        return self.s

    def next_double(self):
        return (self.next_u64() >> 11) * (1.0 / 9007199254740992.0)

    def next_int(self, lo, hi):
        return lo + int(self.next_double() * (hi - lo))


LIMIT = 1000000000.0
MIN_SPAN = 0.000000001
MAX_SAMPLES = 8192
MAX_BINS = 48


def is_finite(v):
    return not math.isnan(v) and not math.isinf(v)


def is_bounded(v):
    return is_finite(v) and -LIMIT <= v <= LIMIT


# ---------------------------------------------------------------------
# NativeTrace / NativeViewport  (models, already pinned in R595/R596)
# ---------------------------------------------------------------------
class Trace(object):
    def __init__(self, x, y, breaks=None, mode="Analog"):
        if x is None or y is None:
            raise ValueError("null array")
        if len(x) != len(y) or len(x) < 2 or len(x) > MAX_SAMPLES:
            raise ValueError("Trace requires 2..8192 paired samples.")
        if breaks is not None and len(breaks) != len(x):
            raise ValueError("Break markers must match the sample count.")
        if mode not in ("Analog", "DigitalStep"):
            raise ValueError("mode")
        self.x = list(x)
        self.y = list(y)
        self.b = [False] * len(x) if breaks is None else list(breaks)
        self.mode = mode
        for i in range(len(self.x)):
            if not is_bounded(self.x[i]) or (i > 0 and self.x[i] <= self.x[i - 1]):
                raise ValueError("X coordinates must be finite, bounded and strictly increasing.")
            if is_finite(self.y[i]):
                if not is_bounded(self.y[i]):
                    raise ValueError("Finite Y coordinates exceed the lab limit.")
                if mode == "DigitalStep" and self.y[i] != 0.0 and self.y[i] != 1.0:
                    raise ValueError("Digital values must be 0, 1 or a non-finite gap.")
        if self.x[-1] - self.x[0] < MIN_SPAN:
            raise ValueError("Trace X span is too small for the lab.")

    @property
    def count(self):
        return len(self.x)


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
                and self.XSpan >= MIN_SPAN and self.YSpan >= MIN_SPAN)


INVALID_VIEW = Viewport(0.0, 0.0, 0.0, 0.0)      # default(NativeViewport)


def bounds(fit_min, fit_max):
    """NativeAxisMath.Bounds — pinned in R596."""
    if not is_bounded(fit_min) or not is_bounded(fit_max) or fit_max - fit_min < MIN_SPAN:
        return None
    span = fit_max - fit_min
    lo = max(-LIMIT, fit_min - 2.0 * span)
    hi = min(LIMIT, fit_max + 2.0 * span)
    if not is_bounded(lo) or not is_bounded(hi) or hi - lo < MIN_SPAN:
        return None
    return lo, hi


def axis_pan(a, b, low, high, shift):
    """NativeAxisMath.AxisPan — pinned in R596."""
    if not is_finite(shift) or a < low or b > high or b <= a:
        return None
    if shift == 0.0:
        return a, b
    span = b - a
    na = max(low, min(high - span, a + shift))
    nb = min(high, na + span)
    if not is_bounded(na) or not is_bounded(nb) or nb - na < MIN_SPAN:
        return None
    return na, nb


def try_pan_x(view, data_min, data_max, shift):
    if not view.is_valid:
        return None
    bd = bounds(data_min, data_max)
    if bd is None:
        return None
    pan = axis_pan(view.XMin, view.XMax, bd[0], bd[1], shift)
    if pan is None:
        return None
    nxt = Viewport(pan[0], pan[1], view.YMin, view.YMax)
    return nxt if nxt.is_valid else None


# ---------------------------------------------------------------------
# NativeSpectrumBars
# ---------------------------------------------------------------------
class Bar(object):
    __slots__ = ("has_value", "gap", "peak")

    def __init__(self):
        self.has_value = False
        self.gap = False
        self.peak = 0.0


def bucket(x, view, bins):
    fraction = (x - view.XMin) / view.XSpan
    return max(0, min(bins - 1, int(fraction * bins)))


def spectrum_bars(trace, view, bins):
    """NativeSpectrumBars.Build — the shipping delta-array algorithm."""
    if trace is None:
        raise TypeError("trace")                                  # ArgumentNullException
    if trace.mode != "Analog" or not view.is_valid or bins < 1 or bins > MAX_BINS:
        raise ValueError("Spectrum bars require analog bins, a valid view and 1..48 buckets.")
    bars = [Bar() for _ in range(bins)]
    gap_delta = [0] * (bins + 1)
    for i in range(trace.count):
        x, y = trace.x[i], trace.y[i]
        if is_finite(y) and view.XMin <= x <= view.XMax:
            b = bucket(x, view, bins)
            if not bars[b].has_value or y > bars[b].peak:
                bars[b].has_value = True
                bars[b].peak = y
        if i == 0 or not (trace.b[i] or not is_finite(trace.y[i - 1]) or not is_finite(y)):
            continue
        frm, to = trace.x[i - 1], x
        if to < view.XMin or frm > view.XMax:
            continue
        first = max(0, bucket(max(frm, view.XMin), view, bins) - 1)
        last = min(bins - 1, bucket(min(to, view.XMax), view, bins) + 1)
        gap_delta[first] += 1
        gap_delta[last + 1] -= 1
    gaps = 0
    for b in range(bins):
        gaps += gap_delta[b]
        if gaps > 0:
            bars[b].gap = True
            bars[b].has_value = False
            bars[b].peak = 0.0
    return bars


def spectrum_bars_naive(trace, view, bins):
    """INDEPENDENT reference. The shipping code spreads gap intervals
    through a difference array and resolves them with one prefix sum --
    clever, and therefore worth checking against the obvious thing: for
    every bucket, walk every gap interval and ask whether it covers it.
    O(bins * samples) and transparently correct."""
    if trace is None:
        raise TypeError("trace")
    if trace.mode != "Analog" or not view.is_valid or bins < 1 or bins > MAX_BINS:
        raise ValueError("bad arguments")
    bars = [Bar() for _ in range(bins)]
    intervals = []
    for i in range(trace.count):
        x, y = trace.x[i], trace.y[i]
        if is_finite(y) and view.XMin <= x <= view.XMax:
            b = bucket(x, view, bins)
            if not bars[b].has_value or y > bars[b].peak:
                bars[b].has_value = True
                bars[b].peak = y
        if i == 0:
            continue
        if not (trace.b[i] or not is_finite(trace.y[i - 1]) or not is_finite(y)):
            continue
        frm, to = trace.x[i - 1], x
        if to < view.XMin or frm > view.XMax:
            continue
        intervals.append((max(0, bucket(max(frm, view.XMin), view, bins) - 1),
                          min(bins - 1, bucket(min(to, view.XMax), view, bins) + 1)))
    for b in range(bins):
        covered = False
        for (lo, hi) in intervals:
            if lo <= b <= hi:
                covered = True
                break
        if covered:
            bars[b].gap = True
            bars[b].has_value = False
            bars[b].peak = 0.0
    return bars


# ---------------------------------------------------------------------
# NativeSpectrumInspector
# ---------------------------------------------------------------------
def try_max_known(trace, x_min, x_max):
    """Returns the ORIGINAL bin index, or None."""
    if (trace is None or trace.mode != "Analog" or trace.x[0] < 0
            or not is_finite(x_min) or not is_finite(x_max) or x_max <= x_min):
        return None
    index = -1
    best = float("-inf")
    for i in range(trace.count):
        hz, level = trace.x[i], trace.y[i]
        if hz < x_min:
            continue
        if hz > x_max:
            break
        if not is_finite(level):
            continue
        if index < 0 or level > best:
            index = i
            best = level
    return index if index >= 0 else None


def max_known_full_scan(trace, x_min, x_max):
    """INDEPENDENT reference: no early exit, no ordering assumption."""
    if (trace is None or trace.mode != "Analog" or trace.x[0] < 0
            or not is_finite(x_min) or not is_finite(x_max) or x_max <= x_min):
        return None
    index = -1
    best = float("-inf")
    for i in range(trace.count):
        hz, level = trace.x[i], trace.y[i]
        if hz < x_min or hz > x_max or not is_finite(level):
            continue
        if index < 0 or level > best:
            index = i
            best = level
    return index if index >= 0 else None


def try_center_bin(trace, index, current):
    if (trace is None or trace.mode != "Analog" or trace.x[0] < 0
            or index < 0 or index >= trace.count or not current.is_valid):
        return None
    frequency = trace.x[index]
    shift = frequency - (current.XMin + current.XSpan * .5)
    nxt = try_pan_x(current, trace.x[0], trace.x[-1], shift)
    if nxt is None or nxt.XMin > frequency or nxt.XMax < frequency:
        return None
    return nxt


# ---------------------------------------------------------------------
# NativeSpectrumSlice
# ---------------------------------------------------------------------
def spectrum_slice(freq, db, min_hz, max_hz):
    """Returns (first, total, count); raises ValueError on refusal."""
    if freq is None or db is None or len(freq) != len(db) or len(freq) < 2:
        raise ValueError("Frequency and level arrays must have the same length, at least two.")
    if not is_finite(min_hz) or not is_finite(max_hz) or max_hz <= min_hz:
        raise ValueError("The frequency interval must be finite and increasing.")
    lo, hi = 0, len(freq)
    while lo < hi:                                   # lower bound on minHz
        mid = lo + (hi - lo) // 2
        if freq[mid] < min_hz:
            lo = mid + 1
        else:
            hi = mid
    first = lo
    hi = len(freq)
    while lo < hi:                                   # upper bound on maxHz
        mid = lo + (hi - lo) // 2
        if freq[mid] <= max_hz:
            lo = mid + 1
        else:
            hi = mid
    count = lo - first
    if count < 2:
        raise ValueError("Zoom to at least two visible original frequency bins.")
    if count > MAX_SAMPLES:
        raise ValueError("Zoom to at most 8192 visible bins; no bins were cropped.")
    # NativeFilterResponse builds a NativeTrace, then refuses negatives.
    Trace(freq[first:first + count], db[first:first + count], None, "Analog")
    if freq[first] < 0:
        raise ValueError("Response frequencies must be nonnegative.")
    return first, len(freq), count


# ---------------------------------------------------------------------
# NativeAxisTicks / NativeFrequencyTicks
# ---------------------------------------------------------------------
def fixed(value, digits):
    """.NET ToString("0" / "0.###...") -- half AWAY FROM ZERO, trimmed."""
    if value == 0.0:
        return "0"
    d = Decimal(value).quantize(Decimal(1).scaleb(-digits), rounding=ROUND_HALF_UP)
    s = format(d, "f")
    if "." in s:
        s = s.rstrip("0").rstrip(".")
    if s in ("", "-"):
        s = "0"
    return s


def round_trip(value):
    return "0" if value == 0.0 else repr(value)


def axis_ticks(min_v, max_v):
    """NativeAxisTicks.Create -- pinned in R597. (values, labels, digits, span)"""
    if not is_bounded(min_v) or not is_bounded(max_v) or max_v - min_v < MIN_SPAN:
        raise ValueError("Axis range must be finite, bounded and nonempty.")
    span = max_v - min_v
    for divisions in (4, 2, 1):
        values = []
        distinct = True
        for i in range(divisions + 1):
            v = max_v if i == divisions else min_v + span * (i / float(divisions))
            values.append(v)
            if i > 0 and values[i] <= values[i - 1]:
                distinct = False
        if not distinct:
            continue
        min_step = span
        for i in range(1, len(values)):
            min_step = min(min_step, values[i] - values[i - 1])
        for digits in range(16):
            labels = []
            accurate = True
            previous = float("-inf")
            for v in values:
                lab = fixed(v, digits)
                try:
                    parsed = float(lab)
                except ValueError:
                    accurate = False
                    break
                if parsed <= previous or abs(parsed - v) > min_step * 0.01:
                    accurate = False
                    break
                previous = parsed
                labels.append(lab)
            if accurate:
                return values, labels, digits, span
        return values, [round_trip(v) for v in values], -1, span
    raise ValueError("Axis has no distinct endpoints.")


def frequency_ticks(min_v, max_v):
    """NativeFrequencyTicks.Create. Returns (labels, fractions, unit, fellback)."""
    values, axis_labels, _digits, span = axis_ticks(min_v, max_v)
    magnitude = max(abs(min_v), abs(max_v))
    if magnitude >= 1e9:
        unit, scale = "GHz", 1e9
    elif magnitude >= 1e6:
        unit, scale = "MHz", 1e6
    elif magnitude >= 1e3:
        unit, scale = "kHz", 1e3
    else:
        unit, scale = "Hz", 1.0
    step = float("inf")
    for i in range(1, len(values)):
        step = min(step, values[i] - values[i - 1])
    fractions = [(v - values[0]) / span for v in values]
    for digits in range(16):
        labels = []
        previous = float("-inf")
        exact = True
        for v in values:
            scaled = v / scale
            number = "0" if scaled == 0.0 else fixed(scaled, digits)
            if number == "-0":
                number = "0"
            try:
                parsed = float(number)
            except ValueError:
                exact = False
                break
            if parsed <= previous or abs(parsed * scale - v) > step * 0.01:
                exact = False
                break
            previous = parsed
            labels.append(number + " " + unit)
        if exact:
            return labels, fractions, unit, False
    return [lab + " Hz" for lab in axis_labels], fractions, unit, True


# =====================================================================
#                                LAWS
# =====================================================================
print("=" * 70)
print("R600 — the spectrum display path (NativeSpectrumBars /")
print("       NativeSpectrumSlice / NativeFrequencyTicks)")
print("=" * 70)


def refused(fn, kind=Exception):
    try:
        fn()
        return False
    except kind:
        return True
    except Exception:
        return False


VIEW_16 = Viewport(0.0, 16.0, -10.0, 10.0)

# -------------------------------------------------------------------- L1
law("L1 — the bar builder's refusal taxonomy")

good = Trace([0.0, 1.0, 2.0, 3.0], [1.0, 2.0, 3.0, 4.0])
digital = Trace([0.0, 1.0, 2.0, 3.0], [0.0, 1.0, 1.0, 0.0], None, "DigitalStep")

check("a null trace is refused with ArgumentNullException",
      refused(lambda: spectrum_bars(None, VIEW_16, 8), TypeError))
check("a DigitalStep trace is refused — bars are an analog instrument",
      refused(lambda: spectrum_bars(digital, VIEW_16, 8), ValueError))
check("an invalid (default) viewport is refused",
      refused(lambda: spectrum_bars(good, INVALID_VIEW, 8), ValueError))
check("bins = 0 is refused", refused(lambda: spectrum_bars(good, VIEW_16, 0), ValueError))
check("bins = 49 is refused", refused(lambda: spectrum_bars(good, VIEW_16, 49), ValueError))
check("bins = 1 is ACCEPTED (the boundary is inclusive)",
      len(spectrum_bars(good, VIEW_16, 1)) == 1)
check("bins = 48 is ACCEPTED (MaxBins, inclusive)",
      len(spectrum_bars(good, VIEW_16, MAX_BINS)) == 48)
print("    MaxBins = %d" % MAX_BINS)

# -------------------------------------------------------------------- L2
law("L2 — the far edge CLAMPS into the last bucket, it does not overflow")
# 16 buckets over a 16-wide view: every boundary is a dyadic rational,
# so bucket(k) == k exactly for integer k. (The refuted draft used a
# 10-wide view, where (int)(0.3*10) == 2 made the fixture ambiguous.)
xs = [float(i) for i in range(17)]              # 0 .. 16, the last ON XMax
ys = [float(i) for i in range(17)]
edge = spectrum_bars(Trace(xs, ys), VIEW_16, 16)
check("a sample exactly on XMin lands in bucket 0",
      bucket(0.0, VIEW_16, 16) == 0)
check("a sample exactly on XMax lands in bucket 15, not bucket 16",
      bucket(16.0, VIEW_16, 16) == 15)
check("so the last bucket holds BOTH x=15 and x=16, and reports the larger",
      edge[15].has_value and edge[15].peak == 16.0)
check("while its neighbour reports its own single bin",
      edge[14].has_value and edge[14].peak == 14.0)
check("no bucket is gapped in a hole-free trace",
      sum(1 for b in edge if b.gap) == 0)
print("    bucket(16.0) = %d     At(15).Peak = %.1f     At(14).Peak = %.1f"
      % (bucket(16.0, VIEW_16, 16), edge[15].peak, edge[14].peak))

# -------------------------------------------------------------------- L3
law("L3 — +INFINITY is not merely skipped: it opens a gap, exactly as NaN does")
# REFUTED DRAFT. This law first read "only finite levels inside the view
# contribute a peak", and proved it with the trace below by asserting
# that its finite neighbours at x=1 and x=3 still reported peaks 5.0 and
# 7.0. They do not, and the mirror said so. IsFinite() is false for
# +infinity just as it is for NaN, so the infinity at x=2 raises the SAME
# two gap events an unknown value would, and those events erase the
# finite neighbours. The fixture disproved its own law. Split in two: a
# clean trace to show that peaks are collected at all, and this trace to
# show what a single infinity really costs.
clean = Trace([1.0, 2.0, 3.0, 4.0], [5.0, 6.0, 7.0, 8.0])
bars_clean = spectrum_bars(clean, VIEW_16, 16)
check("in a hole-free trace each bin lands in its own bucket",
      bars_clean[1].peak == 5.0 and bars_clean[2].peak == 6.0
      and bars_clean[3].peak == 7.0 and bars_clean[4].peak == 8.0)
check("and nothing at all is gapped",
      sum(1 for b in bars_clean if b.gap) == 0)

part = Trace([1.0, 2.0, 3.0, 20.0], [5.0, float("inf"), 7.0, 99.0])
bars3 = spectrum_bars(part, VIEW_16, 16)
g3 = [b for b in range(16) if bars3[b].gap]
check("one +infinity gaps buckets 0..4, just as an unknown value would",
      g3 == [0, 1, 2, 3, 4], str(g3))
check("so its FINITE neighbours at x=1 and x=3 report no value either — "
      "this is the cost of refusing to draw beside a hole",
      not bars3[1].has_value and not bars3[3].has_value)
check("not one bar survives in that fixture",
      sum(1 for b in bars3 if b.has_value) == 0)
check("the bin beyond XMax (x=20 in a 0..16 view) contributes NEITHER a "
      "peak NOR a gap — had it, buckets 14/15 would be masked too",
      14 not in g3 and 15 not in g3)

# -------------------------------------------------------------------- L4
law("L4 — THE HEADLINE: a gap ERASES a peak the builder had already found")
ys_nan = [float(i) for i in range(17)]
ys_nan[8] = float("nan")
holed = spectrum_bars(Trace(xs, ys_nan), VIEW_16, 16)
gapped = [b for b in range(16) if holed[b].gap]
valued = [b for b in range(16) if holed[b].has_value]
check("ONE unknown bin masks FIVE buckets: 6,7,8,9,10",
      gapped == [6, 7, 8, 9, 10], str(gapped))
check("bucket 6 held a perfectly good finite bin (x=6, y=6) ...",
      is_finite(ys_nan[6]) and bucket(6.0, VIEW_16, 16) == 6)
check("... and the builder still reports NO VALUE there",
      not holed[6].has_value)
check("an erased bucket reports Peak 0.0 — not the peak it found",
      holed[6].peak == 0.0)
check("the surviving buckets are 0..5 and 11..15",
      valued == [0, 1, 2, 3, 4, 5, 11, 12, 13, 14, 15], str(valued))
check("every bucket is either valued or gapped, never both",
      all(not (holed[b].has_value and holed[b].gap) for b in range(16)))
print("    gapped buckets = %s" % gapped)
print("    valued buckets = %s" % valued)
print("    a single NaN raises TWO gap events (entering it and leaving it),")
print("    each widened by one neighbour on either side.")

# -------------------------------------------------------------------- L5
law("L5 — a BreakBefore marker alone opens a gap, with every level finite")
brk = [False] * 17
brk[8] = True
broken = spectrum_bars(Trace(xs, ys, brk), VIEW_16, 16)
g5 = [b for b in range(16) if broken[b].gap]
check("a seam with no unknown level masks FOUR buckets: 6,7,8,9",
      g5 == [6, 7, 8, 9], str(g5))
check("the seam is narrower than the unknown bin — one event, not two",
      len(g5) == 4 and len(gapped) == 5)
check("every level in the trace was finite",
      all(is_finite(v) for v in ys))

# -------------------------------------------------------------------- L6
law("L6 — a gap entirely OUTSIDE the view masks nothing")
far_view = Viewport(10.0, 26.0, -10.0, 10.0)
xs6 = [float(i) for i in range(31)]
ys6 = [float(i) for i in range(31)]
brk6 = [False] * 31
brk6[3] = True                       # the seam spans x=2..3, far left of the view
out = spectrum_bars(Trace(xs6, ys6, brk6), far_view, 16)
check("a seam whose whole span is left of XMin is discarded",
      sum(1 for b in out if b.gap) == 0)
check("so bucket 0 keeps its value",
      out[0].has_value and out[0].peak == 10.0)
check("and the far edge still clamps (x=26 joins bucket 15)",
      out[15].has_value and out[15].peak == 26.0)

# -------------------------------------------------------------------- L7 / L8
law("L7/L8 — difference-array == naive coverage, over a brute-force sweep")
rng = Lcg(0x5350454342415253)            # "SPECBARS"
trials = 200
mismatch = 0
total_valued = 0
total_gapped = 0
peak_sum = 0.0
for _t in range(trials):
    n = rng.next_int(4, 40)
    cur = rng.next_double() * 100.0
    sx, sy, sb = [], [], []
    for _i in range(n):
        cur += 0.5 + rng.next_double() * 3.0
        sx.append(cur)
    for _i in range(n):
        # CONSTANT draw count per sample: both doubles are always drawn,
        # so the C# walks the identical LCG stream. (R596's lesson about
        # branch-dependent draws.)
        d = rng.next_double()
        v = rng.next_double() * 20.0 - 10.0
        sy.append(float("nan") if d < 0.08 else v)
        sb.append(rng.next_double() < 0.06)
    vmin = sx[0] + rng.next_double() * 5.0 - 2.0
    vmax = vmin + 2.0 + rng.next_double() * (sx[-1] - sx[0])
    bins = rng.next_int(1, 49)
    tr = Trace(sx, sy, sb)
    vw = Viewport(vmin, vmax, -20.0, 20.0)
    a = spectrum_bars(tr, vw, bins)
    b = spectrum_bars_naive(tr, vw, bins)
    for k in range(bins):
        if (a[k].has_value != b[k].has_value or a[k].gap != b[k].gap
                or a[k].peak != b[k].peak):
            mismatch += 1
        if a[k].has_value:
            total_valued += 1
            peak_sum += a[k].peak
        if a[k].gap:
            total_gapped += 1

check("the shipping difference array agrees with the naive coverage test "
      "on every bucket of every trial", mismatch == 0, "mismatches=%d" % mismatch)
check("the sweep actually exercised both outcomes",
      total_valued > 0 and total_gapped > 0)
print("    trials        = %d" % trials)
print("    valued bars   = %d" % total_valued)
print("    gapped bars   = %d" % total_gapped)
print("    mismatches    = %d" % mismatch)
print("    peak checksum = %.9f" % peak_sum)

# -------------------------------------------------------------------- L9
law("L9 — TryMaxKnown: refusals, and why the 'unsorted trace' law was dropped")
# REFUTED DRAFT: this law originally claimed that TryMaxKnown's
#   if (hz > xMax) break;
# could abandon a scan too early on a trace whose frequencies dip back
# down. It cannot. NativeTrace's constructor throws on any X array that
# is not STRICTLY INCREASING, so no such trace can be handed to it. The
# claim was unfalsifiable-by-construction and has been replaced with an
# equivalence proof against a full scan (L12).
check("a non-monotonic trace cannot even be constructed, which is why "
      "the early 'break' is always safe",
      refused(lambda: Trace([0.0, 5.0, 3.0, 9.0], [1.0, 2.0, 3.0, 4.0]), ValueError))

neg = Trace([-1.0, 0.0, 1.0, 2.0], [1.0, 2.0, 3.0, 4.0])
spec = Trace([0.0, 1.0, 2.0, 3.0, 4.0], [1.0, 5.0, 5.0, 2.0, 9.0])
check("a trace whose FIRST frequency is negative is refused — a spectrum "
      "does not start below 0 Hz", try_max_known(neg, 0.0, 2.0) is None)
check("a DigitalStep trace is refused", try_max_known(digital, 0.0, 2.0) is None)
check("xMax <= xMin is refused", try_max_known(spec, 2.0, 2.0) is None)
check("a NaN bound is refused", try_max_known(spec, float("nan"), 2.0) is None)
check("an infinite bound is refused", try_max_known(spec, 0.0, float("inf")) is None)

# -------------------------------------------------------------------- L10
law("L10 — TryMaxKnown: inclusive bounds, and ties retain the EARLIER bin")
check("the greatest level in 0..4 Hz is the one at index 4",
      try_max_known(spec, 0.0, 4.0) == 4)
check("a TIE between index 1 and index 2 retains index 1",
      try_max_known(spec, 0.0, 3.0) == 1, str(try_max_known(spec, 0.0, 3.0)))
check("xMin is INCLUSIVE: a window starting exactly on a bin sees it",
      try_max_known(spec, 4.0, 5.0) == 4)
check("xMax is INCLUSIVE: a window ending exactly on a bin sees it",
      try_max_known(spec, 0.0, 1.0) == 1)
check("a window containing no bin at all returns no index",
      try_max_known(spec, 4.5, 6.0) is None)

# -------------------------------------------------------------------- L11
law("L11 — an infinite or unknown level is NEVER reported as the maximum")
inf_spec = Trace([0.0, 1.0, 2.0, 3.0, 4.0],
                 [1.0, float("inf"), 5.0, float("nan"), 2.0])
check("+infinity outranks nothing: the answer is the finite 5.0 at index 2",
      try_max_known(inf_spec, 0.0, 4.0) == 2)
all_unknown = Trace([0.0, 1.0, 2.0], [float("nan"), float("inf"), float("-inf")])
check("a window whose every level is unknown yields NO index — the engine "
      "does not invent a floor", try_max_known(all_unknown, 0.0, 2.0) is None)

# -------------------------------------------------------------------- L12
law("L12 — the early-break scan == a full scan, over a brute-force sweep")
rng = Lcg(0x4D41584B4E4F574E)            # "MAXKNOWN"
probes = 0
differ = 0
found = 0
for _t in range(120):
    n = rng.next_int(3, 30)
    cur = rng.next_double() * 10.0       # >= 0, so the inspector accepts it
    px, py = [], []
    for _i in range(n):
        cur += 0.25 + rng.next_double() * 2.0
        px.append(cur)
    for _i in range(n):
        d = rng.next_double()
        v = rng.next_double() * 40.0 - 20.0
        py.append(float("nan") if d < 0.10 else v)
    tr = Trace(px, py)
    for _q in range(5):
        lo = px[0] + rng.next_double() * (px[-1] - px[0])
        hi = lo + 0.1 + rng.next_double() * (px[-1] - px[0])
        probes += 1
        a = try_max_known(tr, lo, hi)
        b = max_known_full_scan(tr, lo, hi)
        if a != b:
            differ += 1
        if a is not None:
            found += 1
check("the optimised scan and the full scan never disagree",
      differ == 0, "differ=%d" % differ)
check("the sweep found real maxima", found > 0)
print("    probes = %d   found = %d   disagreements = %d" % (probes, found, differ))

# -------------------------------------------------------------------- L13
law("L13 — the ASYMMETRY: bars accept the negative-frequency trace the "
    "inspector refuses")
neg_view = Viewport(-2.0, 2.0, -10.0, 10.0)
neg_bars = spectrum_bars(neg, neg_view, 8)
check("NativeSpectrumBars.Build has no nonnegative-frequency guard and "
      "renders it", sum(1 for b in neg_bars if b.has_value) > 0)
check("NativeSpectrumInspector.TryMaxKnown refuses the very same trace",
      try_max_known(neg, -2.0, 2.0) is None)
check("and NativeSpectrumSlice refuses it too, from NativeFilterResponse",
      refused(lambda: spectrum_slice([-1.0, 0.0, 1.0, 2.0],
                                     [1.0, 2.0, 3.0, 4.0], -1.0, 2.0), ValueError))

# -------------------------------------------------------------------- L14
law("L14 — TryCenterBin: refusals")
grid = Trace([float(i) for i in range(101)], [float(i % 7) for i in range(101)])
view_40_60 = Viewport(40.0, 60.0, -1.0, 1.0)
check("a negative index is refused", try_center_bin(grid, -1, view_40_60) is None)
check("index == Count is refused", try_center_bin(grid, 101, view_40_60) is None)
check("an invalid viewport is refused", try_center_bin(grid, 10, INVALID_VIEW) is None)
check("a DigitalStep trace is refused", try_center_bin(digital, 1, view_40_60) is None)
check("a negative first frequency is refused", try_center_bin(neg, 1, view_40_60) is None)
# fitMin=0, fitMax=100, span=100 -> pannable bounds are [-200, 300].
outside = Viewport(-500.0, -480.0, -1.0, 1.0)
check("a current window OUTSIDE the pannable bounds (data widened by two "
      "spans each way, here [-200,300]) is refused outright",
      try_center_bin(grid, 10, outside) is None)
print("    pannable bounds for a 0..100 Hz trace = %s" % (bounds(0.0, 100.0),))

# -------------------------------------------------------------------- L15
law("L15 — TryCenterBin: the bin lands exactly at centre, and stays visible")
c0 = try_center_bin(grid, 10, view_40_60)
check("centring on 10 Hz from a 40..60 Hz window gives exactly 0..20 Hz",
      c0 is not None and c0.XMin == 0.0 and c0.XMax == 20.0,
      "" if c0 is None else "%r %r" % (c0.XMin, c0.XMax))
c1 = try_center_bin(grid, 0, view_40_60)
check("centring on 0 Hz gives -10..10 Hz: the WINDOW may cross zero even "
      "though the TRACE may not", c1 is not None and c1.XMin == -10.0 and c1.XMax == 10.0)
check("the span is preserved exactly",
      c0 is not None and c0.XSpan == view_40_60.XSpan)
check("Y is never touched",
      c0 is not None and c0.YMin == -1.0 and c0.YMax == 1.0)

rng = Lcg(0x43454E544552424E)            # "CENTERBN"
attempts = 0
accepted = 0
invisible = 0
off_centre = 0
for _t in range(400):
    idx = rng.next_int(0, 101)
    a = rng.next_double() * 100.0
    span = 0.5 + rng.next_double() * 40.0
    attempts += 1
    vw = Viewport(a, a + span, -1.0, 1.0)
    res = try_center_bin(grid, idx, vw)
    if res is None:
        continue
    accepted += 1
    f = grid.x[idx]
    if res.XMin > f or res.XMax < f:
        invisible += 1
    lo, hi = bounds(grid.x[0], grid.x[-1])
    clamped = (res.XMin == lo) or (res.XMax == hi)
    if not clamped and abs((res.XMin + res.XSpan * .5) - f) > 1e-9:
        off_centre += 1
check("every accepted centring leaves the bin VISIBLE",
      invisible == 0, "invisible=%d" % invisible)
check("and exactly centred wherever the pan was not clamped at a bound",
      off_centre == 0, "off_centre=%d" % off_centre)
print("    attempts = %d   accepted = %d   invisible = %d   off-centre = %d"
      % (attempts, accepted, invisible, off_centre))

# -------------------------------------------------------------------- L16
law("L16 — the slice window is inclusive at BOTH ends, and keeps bin identity")
freq = [float(i) for i in range(100)]
levl = [-float(i) for i in range(100)]
first, total, count = spectrum_slice(freq, levl, 10.0, 20.0)
check("10..20 Hz over a 1 Hz grid yields 11 bins, not 10",
      count == 11, "count=%d" % count)
check("FirstBin is the ORIGINAL index 10", first == 10)
check("TotalBins remembers the whole spectrum, 100", total == 100)
f2, _t2, c2 = spectrum_slice(freq, levl, 10.5, 20.5)
check("a window between bins starts at the first bin at or above minHz",
      f2 == 11 and c2 == 10, "first=%d count=%d" % (f2, c2))

# -------------------------------------------------------------------- L17
law("L17 — the slice refuses rather than silently cropping")
check("a null frequency array is refused",
      refused(lambda: spectrum_slice(None, levl, 1.0, 2.0), ValueError))
check("mismatched lengths are refused",
      refused(lambda: spectrum_slice(freq, levl[:50], 1.0, 2.0), ValueError))
check("a single-bin source is refused",
      refused(lambda: spectrum_slice([1.0], [1.0], 0.0, 2.0), ValueError))
check("maxHz <= minHz is refused",
      refused(lambda: spectrum_slice(freq, levl, 20.0, 20.0), ValueError))
check("a NaN bound is refused",
      refused(lambda: spectrum_slice(freq, levl, float("nan"), 20.0), ValueError))
check("ONE visible bin is refused — no silent crop to a degenerate trace",
      refused(lambda: spectrum_slice(freq, levl, 10.1, 11.0), ValueError))
check("ZERO visible bins is refused",
      refused(lambda: spectrum_slice(freq, levl, 10.1, 10.9), ValueError))
big_f = [float(i) for i in range(8300)]
big_d = [0.0] * 8300
check("more than 8192 visible bins is refused, not cropped",
      refused(lambda: spectrum_slice(big_f, big_d, 0.0, 8299.0), ValueError))
okf, _okt, okc = spectrum_slice(big_f, big_d, 0.0, 8191.0)
check("exactly 8192 visible bins is ACCEPTED (the boundary is inclusive)",
      okc == 8192 and okf == 0, "count=%d" % okc)

# -------------------------------------------------------------------- L18
law("L18 — the window honours the analyzer's STORED coordinate, never "
    "bin_index * bin_width")
# Brute-force search (never guess a float counter-example -- R598's
# lesson) for the first index where an ACCUMULATED bin grid parts
# company with the MULTIPLIED one.
found_w = None
for w in (0.1, 0.2, 0.25, 0.3, 1.0 / 3.0, 3.7, 3700.0 / 1024.0, 3700.0 / 1000.0):
    acc = [0.0]
    for i in range(1, 400):
        acc.append(acc[-1] + w)
    k = None
    for i in range(1, 400):
        if acc[i] != i * w:
            k = i
            break
    if k is not None and found_w is None:
        found_w = (w, k, acc[k], k * w)
check("an accumulated frequency grid really does drift from the "
      "multiplied one", found_w is not None)
w, k, stored, computed = found_w
print("    bin width      = %r" % w)
print("    first divergence at bin %d" % k)
print("    stored  (accumulated) = %.20g" % stored)
print("    computed (k * width)  = %.20g" % computed)
print("    difference            = %.3e" % (stored - computed))

acc = [0.0]
for i in range(1, 400):
    acc.append(acc[-1] + w)
db_acc = [-float(i) for i in range(400)]
# Query with the COMPUTED coordinate of bin k. If the stored value sits
# below it, bin k is outside the window and the slice starts at k+1.
f18, _t18, c18 = spectrum_slice(acc, db_acc, computed, computed + 50.0 * w)
expected_first = k if stored >= computed else k + 1
check("asking for the window that starts at k*width selects bin %d, "
      "because that is what the array actually stores" % expected_first,
      f18 == expected_first, "first=%d expected=%d" % (f18, expected_first))
check("the engine does NOT recompute the grid and pretend bin %d is in "
      "range" % k, (f18 == k) == (stored >= computed))
print("    FirstBin = %d   (k = %d)   count = %d" % (f18, k, c18))

# -------------------------------------------------------------------- L19
law("L19 — THE CONTRAST: the frequency unit follows ABSOLUTE FREQUENCY, "
    "where the time unit follows SPAN")
lab_lo, frac_lo, unit_lo, fb_lo = frequency_ticks(0.0, 1000.0)
check("a 0..1 kHz axis is labelled in kHz", unit_lo == "kHz")
check("its labels are the quarter points", lab_lo == ["0 kHz", "0.25 kHz",
      "0.5 kHz", "0.75 kHz", "1 kHz"], str(lab_lo))
check("its fractions are 0, .25, .5, .75, 1",
      frac_lo == [0.0, 0.25, 0.5, 0.75, 1.0], str(frac_lo))

lab_hi, _f, unit_hi, fb_hi = frequency_ticks(1000000.0, 1000010.0)
check("a TEN HERTZ window around a 1 MHz carrier stays in MHz — the unit "
      "follows the carrier, not the bandwidth", unit_hi == "MHz")
check("and it does not fall back", not fb_hi)
print("    span = 10 Hz, magnitude = 1000010 Hz")
print("    labels = %s" % lab_hi)
print("    (NativeTimeTicks, R597, picks its unit from the SPAN. These two")
print("     axis layers deliberately disagree.)")

# -------------------------------------------------------------------- L20
law("L20 — GHz is reachable at exactly ONE magnitude: the lab limit")
lab_g, _fg, unit_g, _bg = frequency_ticks(0.0, 1e9)
check("a 0..1 GHz axis is labelled in GHz", unit_g == "GHz")
check("its labels are the quarter points of a gigahertz",
      lab_g == ["0 GHz", "0.25 GHz", "0.5 GHz", "0.75 GHz", "1 GHz"], str(lab_g))
check("anything above 1e9 is refused by the axis itself — "
      "NativeTrace.CoordinateLimit caps the magnitude",
      refused(lambda: frequency_ticks(0.0, 1.5e9), ValueError))
check("so GHz happens only when an endpoint is exactly the lab limit",
      LIMIT == 1e9)

# -------------------------------------------------------------------- L21
law("L21 — the unit thresholds are inclusive at the bottom")
check("magnitude exactly 1e3 is kHz", frequency_ticks(0.0, 1000.0)[2] == "kHz")
check("magnitude 999 is Hz", frequency_ticks(0.0, 999.0)[2] == "Hz")
check("magnitude exactly 1e6 is MHz", frequency_ticks(0.0, 1000000.0)[2] == "MHz")
check("magnitude 999999 is kHz", frequency_ticks(0.0, 999999.0)[2] == "kHz")
check("the magnitude is the larger ABSOLUTE endpoint, so a negative "
      "min can choose the unit", frequency_ticks(-5000.0, 10.0)[2] == "kHz")

# -------------------------------------------------------------------- L22
law("L22 — a tick that scales to a negative zero is labelled '0', not '-0'")
vals22, _al22, _d22, _s22 = axis_ticks(-0.4, 1000.0)
check("the first tick of a -0.4 .. 1000 Hz axis is itself negative",
      vals22[0] == -0.4)
check("divided by the kHz scale it is -0.0004, which .NET's \"0.##\" "
      "renders as the string '-0'", fixed(vals22[0] / 1e3, 2) == "-0")
labs22, _fr22, un22, fb22 = frequency_ticks(-0.4, 1000.0)
check("but the shipped first label is '0 kHz' — the engine strips the sign",
      labs22[0] == "0 kHz", str(labs22))
check("and the rest of the axis is unaffected",
      labs22 == ["0 kHz", "0.25 kHz", "0.5 kHz", "0.75 kHz", "1 kHz"], str(labs22))
check("an exact zero tick is the literal '0' too",
      frequency_ticks(0.0, 1000.0)[0][0] == "0 kHz")
print("    labels = %s" % labs22)

# -------------------------------------------------------------------- L23
# A literal table, not 10.0 ** decade / Math.Pow(10, decade): the two
# languages must walk byte-identical inputs, and a library pow is the
# wrong place to find out that they do not.
DECADE_TABLE = (1.0, 10.0, 100.0, 1000.0, 10000.0, 100000.0,
                1000000.0, 10000000.0, 100000000.0, 1000000000.0)

law("L23 — frequency ticks over a brute-force sweep")
rng = Lcg(0x465245515449434B)            # "FREQTICK"
sweeps = 0
tick_total = 0
units = {"Hz": 0, "kHz": 0, "MHz": 0, "GHz": 0}
fallbacks = 0
bad_unit = 0
bad_order = 0
bad_suffix = 0
for _t in range(500):
    # Walk the DECADES, or every trial lands in the same unit and the
    # sweep proves nothing about the thresholds. Draw count is constant.
    decade = rng.next_int(0, 10)
    base = DECADE_TABLE[decade]
    lo_v = rng.next_double() * base
    hi_v = lo_v + 1e-3 + rng.next_double() * base
    if hi_v > LIMIT:
        hi_v = LIMIT
    if hi_v - lo_v < MIN_SPAN:
        continue
    sweeps += 1
    labs, fracs, unit, fell = frequency_ticks(lo_v, hi_v)
    tick_total += len(labs)
    units[unit] += 1
    if fell:
        fallbacks += 1
    mag = max(abs(lo_v), abs(hi_v))
    want = "GHz" if mag >= 1e9 else ("MHz" if mag >= 1e6 else ("kHz" if mag >= 1e3 else "Hz"))
    if unit != want:
        bad_unit += 1
    suffix = " Hz" if fell else " " + unit
    previous = float("-inf")
    for lab in labs:
        if not lab.endswith(suffix):
            bad_suffix += 1
            continue
        value = float(lab[: -len(suffix)])
        if value <= previous:
            bad_order += 1
        previous = value

check("every sweep chose the unit its magnitude demands",
      bad_unit == 0, "bad_unit=%d" % bad_unit)
check("every label carries the unit suffix", bad_suffix == 0, "bad=%d" % bad_suffix)
check("every label parses back STRICTLY INCREASING",
      bad_order == 0, "bad_order=%d" % bad_order)
print("    sweeps     = %d" % sweeps)
print("    ticks      = %d" % tick_total)
print("    units      = Hz %d / kHz %d / MHz %d / GHz %d"
      % (units["Hz"], units["kHz"], units["MHz"], units["GHz"]))
print("    fallbacks  = %d" % fallbacks)
if fallbacks == 0:
    print("    NOTE: the ' Hz' fallback was NOT reached in this sweep. It is")
    print("    not claimed to be reachable; no law asserts that it fires.")

# =====================================================================
print("")
print("=" * 70)
if FAIL:
    print("RESULT: %d of %d FAILED" % (len(FAIL), N[0]))
    for f in FAIL:
        print("   FAIL  " + f)
    sys.exit(1)
print("RESULT: PASS — all %d laws" % N[0])
print("=" * 70)
sys.exit(0)
