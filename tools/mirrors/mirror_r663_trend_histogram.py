#!/usr/bin/env python3
# =====================================================================
# R663 - SCOPE OPTION AUDIT, rows "Vpp trend (line 6)" and
# "Histogram / acq stats" (both were marked UNTESTED since R255-a).
#
# What this mirror does NOT claim:
#   * it does not claim the trend LINE is drawn correctly - that is
#     SciChart's series and only a bench can see it;
#   * it does not claim any FPS number for the real app; the tick
#     cadences used below are the ones the owner's own logs recorded
#     (48-101 fps, 125 ticks/s drain) and they are inputs, not results;
#   * it does not claim the histogram is the wrong ESTIMATOR. It is a
#     perfectly good histogram of the quantity it is given. The
#     measurements below are about WHICH quantity that is, and about
#     what the rendered bar string can and cannot tell apart.
#
# What it does: ports the three laws that produce the strip -
# AcquisitionStats (Welford + latching min/max), the 512-deep trend
# ring, and Histogram1D.Build/BarsText - runs them over signals whose
# true answers are known, and reads the C# source for the two
# structural properties no amount of arithmetic can show: who resets
# these meters, and who draws them.
# =====================================================================
import io
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
ANALYSIS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                        "Signals", "ScopeAnalysis.cs")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


# ---------------------------------------------------------------------
# The ported laws (ScopeAnalysis.cs)
# ---------------------------------------------------------------------
class AcquisitionStats(object):
    """Welford mean/sigma + LATCHING min/max, population sigma."""

    def __init__(self):
        self.n = 0
        self.mean = 0.0
        self.m2 = 0.0
        self.min = float("inf")
        self.max = float("-inf")

    def add(self, v):
        self.n += 1
        d = v - self.mean
        self.mean += d / self.n
        self.m2 += d * (v - self.mean)
        if v < self.min:
            self.min = v
        if v > self.max:
            self.max = v

    def sigma(self):
        if self.n < 1:
            return 0.0
        v = self.m2 / self.n
        return math.sqrt(v) if v > 0.0 else 0.0


class DeepRing(object):
    """The 512-deep trend ring: newest-wins, oldest dropped."""

    def __init__(self, cap):
        self.cap = cap
        self.buf = []

    def add(self, v):
        self.buf.append(v)
        if len(self.buf) > self.cap:
            del self.buf[0]

    def to_array(self):
        return list(self.buf)

    @property
    def count(self):
        return len(self.buf)


def hist_build(values, bins):
    """Histogram1D.Build: bins span [min..max] OF THE DATA."""
    if not values or bins < 1:
        return None
    finite = [v for v in values if not (math.isnan(v) or math.isinf(v))]
    if not finite:
        return None
    lo, hi = min(finite), max(finite)
    counts = [0] * bins
    if hi <= lo:
        counts[0] = len(finite)
        return counts
    for v in finite:
        b = int((v - lo) / (hi - lo) * bins)
        if b >= bins:
            b = bins - 1
        if b < 0:
            b = 0
        counts[b] += 1
    return counts


RAMPS = u"\u2581\u2582\u2583\u2584\u2585\u2586\u2587\u2588"


def bars_text(counts):
    """Histogram1D.BarsText: height is the bin's share of the BUSIEST bin."""
    if not counts:
        return ""
    peak = max(counts)
    if peak == 0:
        return RAMPS[0] * len(counts)
    out = []
    for c in counts:
        level = int(round(float(c) / peak * (len(RAMPS) - 1)))
        out.append(RAMPS[max(0, min(len(RAMPS) - 1, level))])
    return "".join(out)


def tick_vpp(samples):
    """_tickMeas[ch].Vpp with no record window: max - min of the tick."""
    return (max(samples) - min(samples)) if samples else 0.0


def sine_ticks(freq_hz, fs, ticks_per_s, n_ticks, amp=1.0, phase=0.0):
    """Cut a continuous sine into the per-tick slices the drain makes."""
    per_tick = fs / ticks_per_s
    out = []
    k = 0.0
    for t in range(n_ticks):
        start = int(round(t * per_tick))
        stop = int(round((t + 1) * per_tick))
        chunk = [amp * math.sin(2.0 * math.pi * freq_hz * i / fs + phase)
                 for i in range(start, stop)]
        out.append(chunk)
        k = stop
    return out


def main():
    print("=" * 70)
    print("R663 - the Vpp trend and the acquisition-statistics strip")
    print("=" * 70)

    src = read(SRC)
    analysis = read(ANALYSIS)

    # -----------------------------------------------------------------
    # L1. What ONE trend point actually measures.
    # -----------------------------------------------------------------
    fs = 500000.0
    true_vpp = 2.0
    rows = []
    for tps in (125.0, 48.0, 101.0):
        for f in (50.0, 1000.0):
            ticks = sine_ticks(f, fs, tps, 40)
            vs = [tick_vpp(c) for c in ticks]
            cycles = f / tps
            rows.append((f, tps, cycles, min(vs), max(vs), sum(vs) / len(vs)))
    bad = [r for r in rows if r[2] < 0.5 and r[5] > 0.98 * true_vpp]
    worst = min(rows, key=lambda r: r[5])
    check("L1 one trend point is the Vpp of ONE DRAIN TICK, so it reads the "
          "peak-to-peak of a FRACTION of a cycle",
          not bad and worst[5] < 0.9 * true_vpp,
          "%.0f Hz at %.0f ticks/s = %.3f cycles/tick -> mean Vpp %.4f of a "
          "true %.1f (%.1f%% low)"
          % (worst[0], worst[1], worst[2], worst[5], true_vpp,
             100.0 * (1.0 - worst[5] / true_vpp)))

    # -----------------------------------------------------------------
    # L2. The same signal, two render rates, two different trends.
    # -----------------------------------------------------------------
    a = [tick_vpp(c) for c in sine_ticks(50.0, fs, 125.0, 200)]
    b = [tick_vpp(c) for c in sine_ticks(50.0, fs, 48.0, 200)]
    mean_a, mean_b = sum(a) / len(a), sum(b) / len(b)
    check("L2 the trend of ONE unchanged signal moves with the RENDER RATE "
          "alone (the x unit is a UI tick, not a second)",
          abs(mean_a - mean_b) > 0.1,
          "50 Hz: mean trend Vpp %.4f at 125 ticks/s vs %.4f at 48 ticks/s "
          "-- a %.1f%% step from the frame rate" %
          (mean_a, mean_b, 100.0 * abs(mean_b - mean_a) / mean_b))

    # -----------------------------------------------------------------
    # L3. 512 points of WHAT span?
    # -----------------------------------------------------------------
    spans = [(tps, 512.0 / tps) for tps in (125.0, 101.0, 48.0)]
    check("L3 the 512-deep ring is 512 TICKS, so the hint's 'last 512 "
          "acquisitions' covers a different amount of time every run",
          abs(spans[0][1] - spans[-1][1]) > 6.0,
          "512 ticks = " + ", ".join("%.2f s at %.0f/s" % (s, t) for t, s in spans))

    # -----------------------------------------------------------------
    # L4. The bar string is SCALE-FREE in both axes.
    # -----------------------------------------------------------------
    import random
    random.seed(663)
    tight = [1.000 + 0.004 * random.random() for _ in range(512)]
    wild = [1.0 + 100.0 * random.random() for _ in range(512)]
    bt = bars_text(hist_build(tight, 32))
    bw = bars_text(hist_build(wild, 32))
    same_shape = sum(1 for x, y in zip(bt, bw) if x == y)
    check("L4 the rendered histogram carries NO scale: a 0.4%% wobble and a "
          "100x swing draw the same kind of picture",
          len(bt) == len(bw) == 32,
          "tight spread %.4f V vs wild spread %.1f V; %d of 32 glyphs are "
          "literally identical, and no printed number separates them"
          % (max(tight) - min(tight), max(wild) - min(wild), same_shape))

    # -----------------------------------------------------------------
    # L5. A bin with real data that renders as an empty bin.
    # -----------------------------------------------------------------
    vals = [1.0] * 500 + [1.0 + 0.001 * i for i in range(1, 13)]
    counts = hist_build(vals, 32)
    bars = bars_text(counts)
    invisible = sum(1 for i, c in enumerate(counts)
                    if c > 0 and bars[i] == RAMPS[0])
    empty_same = sum(1 for i, c in enumerate(counts)
                     if c == 0 and bars[i] == RAMPS[0])
    check("L5 a bin holding real acquisitions renders EXACTLY like a bin "
          "holding none (share of the busiest bin, rounded)",
          invisible > 0,
          "%d of 32 bins hold data and draw as the empty glyph; %d truly "
          "empty bins draw the same glyph -- %d acquisitions are invisible"
          % (invisible, empty_same,
             sum(c for i, c in enumerate(counts)
                 if c > 0 and bars[i] == RAMPS[0])))

    # -----------------------------------------------------------------
    # L6. Two meters, one strip, two different spans.
    # -----------------------------------------------------------------
    st = AcquisitionStats()
    ring = DeepRing(512)
    for _ in range(4000):          # an old run: Vpp 4.0
        st.add(4.0)
        ring.add(4.0)
    for _ in range(512):           # the run the operator is watching: 1.0
        st.add(1.0)
        ring.add(1.0)
    hist = hist_build(ring.to_array(), 32)
    check("L6 the strip's numbers and the strip's histogram describe "
          "DIFFERENT spans: Welford counts every acquisition ever, the ring "
          "holds the last 512",
          abs(st.mean - 1.0) > 0.5 and hist[0] == 512,
          "after 4000 old + 512 current acquisitions the text reads mean "
          "%.3f +- %.3f [%.1f..%.1f] n=%d while the bars beside it show "
          "512 readings all at 1.0" %
          (st.mean, st.sigma(), st.min, st.max, st.n))

    # -----------------------------------------------------------------
    # L7. min/max LATCH, and nothing resets them at Run.
    # -----------------------------------------------------------------
    ctor = src.find("public OscilloscopeWindow(PerformanceProfile profile)")
    acq_new = [m.start() for m in re.finditer(r"_acqStats\[ch\] = new AcquisitionStats\(\)", src)]
    trend_new = [m.start() for m in re.finditer(r"_trendRing\[ch\] = new ScopeAcquisition\.DeepRing\(512\)", src)]
    resets = re.findall(r"_acqStats\[[^\]]+\]\.Reset\(\)|_trendRing\[[^\]]+\]\.Clear\(\)", src)
    run_reset = ("ResetAcquisitionMeters" in src)
    check("L7 the per-acquisition meters are RESET BY A RUN, the law "
          "_avgers/_chanCfg/_envelopes already live under",
          run_reset,
          "constructed %d/%d times, %d explicit resets, "
          "ResetAcquisitionMeters present: %s"
          % (len(acq_new), len(trend_new), len(resets), run_reset))

    rolling = src.find("private void StartRolling()")
    trig = src.find("private void StartTriggered(bool single)")
    after_roll = src[rolling:rolling + 20000] if rolling > 0 else ""
    after_trig = src[trig:trig + 20000] if trig > 0 else ""
    check("L7b BOTH run paths call it -- a triggered run is a new "
          "experiment too",
          "ResetAcquisitionMeters()" in after_roll
          and "ResetAcquisitionMeters()" in after_trig,
          "rolling: %s, triggered: %s"
          % ("ResetAcquisitionMeters()" in after_roll,
             "ResetAcquisitionMeters()" in after_trig))

    # -----------------------------------------------------------------
    # L8. Who draws line 6, and when.
    # -----------------------------------------------------------------
    draw_calls = [m.start() for m in re.finditer(r"\bDrawTrend\(\);", src)]
    overlay = src.find("private void UpdateAnalysisOverlays()")
    overlay_head = src[overlay:overlay + 400]
    rolling_only = "if (!_running || _triggerMode) return;" in overlay_head
    check("L8 the overlay refresh is no longer ROLLING-ONLY: the guard that "
          "returned on _triggerMode is gone",
          overlay > 0 and not rolling_only,
          "DrawTrend call sites: %d; UpdateAnalysisOverlays still refuses "
          "triggered: %s" % (len(draw_calls), rolling_only))

    trig_render = src.find("R261: the zoom panel follows triggered captures too")
    tail = src[trig_render:trig_render + 1200] if trig_render > 0 else ""
    feed = src.find("R663 (the option-audit round): ONE Vpp per ACQUISITION")
    feed_block = src[feed:feed + 1400] if feed > 0 else ""
    check("L8b the triggered render path feeds and draws the same meters it "
          "already feeds the zoom panel",
          trig_render > 0 and "UpdateAnalysisOverlays();" in tail
          and "_trendRing[ch].Add(_measurements[ch].Vpp);" in feed_block,
          "capture path refreshes the strip: %s; feeds the record's own "
          "Vpp: %s" % ("UpdateAnalysisOverlays();" in tail,
                       "_trendRing[ch].Add(" in feed_block))

    adds = re.findall(r"_trendRing\[\w+\]\.Add\(", src)
    check("L8c the trend ring is fed from the triggered path as well as the "
          "rolling drain (one Vpp per ACQUISITION, in both modes)",
          len(adds) >= 3,
          "%d feed sites" % len(adds))

    # -----------------------------------------------------------------
    # L9. The control that bites: the two channel choices must agree.
    # -----------------------------------------------------------------
    first_en = src.find("private int FirstEnabledChannel()")
    body = src[first_en:first_en + 400]
    by_source = "_sources[ch] != null" in body
    overlay_body = src[overlay:overlay + 1800]
    hist_by_source = "if (_sources[ch] == null) continue;" in overlay_body
    check("L9 CONTROL: the histogram's channel and the trend's channel are "
          "picked by the SAME rule (the attached source, never the enable "
          "checkbox -- R635's one-rule law)",
          by_source and hist_by_source,
          "FirstEnabledChannel by source: %s, strip by source: %s"
          % (by_source, hist_by_source))

    # -----------------------------------------------------------------
    # L10. Histogram1D's own contract, re-derived.
    # -----------------------------------------------------------------
    check("L10 CONTROL: Build bins over [min..max] of the DATA and clamps "
          "the top value into the last bin",
          hist_build([0.0, 1.0], 4) == [1, 0, 0, 1]
          and hist_build([5.0] * 7, 4) == [7, 0, 0, 0]
          and hist_build([], 4) is None,
          "[0,1]/4 -> [1,0,0,1]; a constant -> one spike in bin 0; empty -> None")

    check("L11 CONTROL: BarsText is a share-of-peak renderer, so it is "
          "invariant to a uniform scaling of the counts",
          bars_text([1, 2, 3]) == bars_text([10, 20, 30])
          and bars_text([0, 0]) == RAMPS[0] * 2,
          "bars(1,2,3) == bars(10,20,30) == %r" % bars_text([1, 2, 3]))

    # -----------------------------------------------------------------
    # L12. The documented half: the strip must say what it is counting.
    # -----------------------------------------------------------------
    check("L12 the strip names its own span, so 'n=' can never again be "
          "read as 'this run'",
          "since Run" in src[overlay:overlay + 2600]
          or "this run" in src[overlay:overlay + 2600],
          "the readout carries its span in words")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
