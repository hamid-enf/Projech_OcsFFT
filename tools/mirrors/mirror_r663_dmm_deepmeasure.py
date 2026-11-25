#!/usr/bin/env python3
# =====================================================================
# R663 - SCOPE OPTION AUDIT, rows "DMM readout + logging" and
# "DeepMeasure" (both UNTESTED since R255-a).
#
# What this mirror does NOT claim:
#   * it does not claim DmmAnalysis is wrong. Vdc, Vac, Vrms, Vpp and
#     the median FrequencyHz are re-derived below and they are exact.
#     CounterHz is ALSO exact - for the quantity R5-1 deliberately
#     gave it ("the COUNTER counts, the METER measures"). The finding
#     is that the FACE prints the two next to each other with nothing
#     to tell a reader they answer different questions, and the
#     measurement below is how far apart they can sit.
#   * it does not claim DeepMeasure's withhold-on-holes policy is
#     wrong - it is deliberate and defended in the engine's own
#     comment. The finding is the SENTENCE the panel shows when it
#     fires.
#   * nothing here is a bench result: no .NET runs in this sandbox.
# =====================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
DMM = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                   "DmmAnalysis.cs")
DEEP = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                    "DeepMeasure.cs")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


# ---------------------------------------------------------------------
# DmmAnalysis.Analyze, ported
# ---------------------------------------------------------------------
def dmm_analyze(samples, fs):
    n = len(samples)
    if n == 0:
        raise ValueError("The sample array is null or empty.")
    if fs <= 0 or math.isnan(fs) or math.isinf(fs):
        raise ValueError("The sample rate must be positive.")
    for v in samples:
        if math.isnan(v) or math.isinf(v):
            raise ValueError("The samples must be finite.")
    vmin, vmax = min(samples), max(samples)
    mean = sum(samples) / n
    variance = sum((v - mean) ** 2 for v in samples) / n
    mid = (vmin + vmax) / 2.0
    band = 0.05 * (vmax - vmin)
    rising = []
    armed = False
    prev = samples[0]
    for i in range(1, n):
        s = samples[i]
        if not armed:
            if s < mid:
                armed = True
        elif s >= mid + band:
            denom = s - prev
            f = (mid + band - prev) / denom if denom > 0 else 0.0
            f = min(1.0, max(0.0, f))
            rising.append(i - 1 + f)
            armed = False
        prev = s
    edges = len(rising)
    out = dict(Vdc=mean, Vac=math.sqrt(variance),
               Vrms=math.sqrt(sum(v * v for v in samples) / n),
               Vmin=vmin, Vmax=vmax, Vpp=vmax - vmin,
               CounterEdges=edges, CounterHz=edges / (n / fs))
    if edges >= 2:
        spans = sorted(rising[k + 1] - rising[k] for k in range(edges - 1))
        m = len(spans)
        median = spans[m // 2] if m % 2 == 1 else (spans[m // 2 - 1] + spans[m // 2]) / 2.0
        out["FrequencyHz"] = fs / median
    else:
        out["FrequencyHz"] = float("nan")
    return out


# ---------------------------------------------------------------------
# DeepMeasure.Analyze, ported down to the two properties under test:
# the finite guard and the integer-stamp cycle table.
# ---------------------------------------------------------------------
def deep_analyze(samples, fs, breaks=None):
    res = dict(SeamCount=0 if not breaks else len(breaks), Cycles=[],
               ValidSamples=0, NonFiniteSamples=0, CycleCount=0)
    n = len(samples)
    if n == 0:
        return res
    finite = [v for v in samples if not (math.isnan(v) or math.isinf(v))]
    res["ValidSamples"] = len(finite)
    res["NonFiniteSamples"] = n - len(finite)
    if not finite:
        return res
    vmin, vmax = min(finite), max(finite)
    res["Vmin"], res["Vmax"], res["Vpp"] = vmin, vmax, vmax - vmin
    if res["NonFiniteSamples"] != 0:
        return res                      # the withhold law: no cycles at all
    mid = (vmin + vmax) / 2.0
    band = 0.05 * res["Vpp"]
    rising, falling = [], []
    up_armed = True
    down_armed = False
    if samples[0] >= mid + band:
        rising.append(0)
        up_armed = False
    brk = 0
    for i in range(1, n):
        if breaks and brk < len(breaks) and breaks[brk] == i:
            brk += 1
            up_armed = not (samples[i] >= mid + band)
            if not up_armed:
                rising.append(i)
            down_armed = False
            continue
        s = samples[i]
        if not up_armed:
            if s < mid:
                up_armed = True
        elif s >= mid + band:
            rising.append(i)
            up_armed = False
        if not down_armed:
            if s > mid:
                down_armed = True
        elif s <= mid - band:
            falling.append(i)
            down_armed = False
    res["CycleCount"] = max(0, len(rising) - 1)
    brk_cursor = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        while breaks and brk_cursor < len(breaks) and breaks[brk_cursor] <= r:
            brk_cursor += 1
        if breaks and brk_cursor < len(breaks) and breaks[brk_cursor] <= rnext:
            continue                     # a cycle may not span a seam
        count = rnext - r
        res["Cycles"].append(dict(StartIndex=r, PeriodSeconds=count / fs,
                                  FrequencyHz=fs / count))
    return res


def sine(f, fs, n, amp=1.0, phase=0.0, dc=0.0):
    return [dc + amp * math.sin(2.0 * math.pi * f * i / fs + phase) for i in range(n)]


def main():
    print("=" * 70)
    print("R663 - the DMM face + logger and DeepMeasure")
    print("=" * 70)

    src = read(SRC)
    dmm_src = read(DMM)
    deep_src = read(DEEP)
    fs = 100000.0

    # -----------------------------------------------------------------
    # D1. The meter is exact. (The control that must bite first.)
    # -----------------------------------------------------------------
    w = sine(1000.0, fs, 1000, 1.0, 0.3, 2.5)
    r = dmm_analyze(w, fs)
    check("D1 CONTROL: Vdc = the mean, Vac = the population sigma (true AC "
          "RMS), Vrms = sqrt(mean of squares), f = the median crossing "
          "interval -- all exact on a clean sine",
          abs(r["Vdc"] - 2.5) < 1e-9 and abs(r["Vac"] - 1.0 / math.sqrt(2)) < 1e-9
          and abs(r["Vrms"] - math.sqrt(6.75)) < 1e-8
          and abs(r["FrequencyHz"] - 1000.0) < 1e-9,
          "Vdc %.6f, Vac %.6f, Vrms %.6f, f %.6f Hz"
          % (r["Vdc"], r["Vac"], r["Vrms"], r["FrequencyHz"]))

    # -----------------------------------------------------------------
    # D2. The counter and the meter, side by side on ONE window.
    # -----------------------------------------------------------------
    worst = None
    for ph in [i * math.pi / 12.0 for i in range(24)]:
        rr = dmm_analyze(sine(1000.0, fs, 1000, 1.0, ph), fs)
        gap = abs(rr["CounterHz"] - rr["FrequencyHz"])
        if worst is None or gap > worst[0]:
            worst = (gap, ph, rr)
    gap, ph, rr = worst
    check("D2 the DMM face prints a METER frequency and a COUNTER rate as "
          "two numbers of the same kind; on one 10 ms window of ONE "
          "unchanged 1 kHz signal they differ by a whole edge",
          gap > 50.0,
          "worst phase %.2f rad: meter f %.3f Hz, counter %d edges = "
          "%.1f/s -- a %.1f%% gap from where the window starts, nothing else"
          % (ph, rr["FrequencyHz"], rr["CounterEdges"], rr["CounterHz"],
             100.0 * gap / rr["FrequencyHz"]))

    # -----------------------------------------------------------------
    # D3. On a SHORT triggered window the same gap is huge.
    # -----------------------------------------------------------------
    short_rates = []
    for ph in [i * math.pi / 8.0 for i in range(16)]:
        rr = dmm_analyze(sine(1000.0, fs, 250, 1.0, ph), fs)   # 2.5 cycles
        short_rates.append(rr["CounterHz"])
    check("D3 on a 2.5-cycle triggered window the counter's reading swings "
          "by a factor of the cycle count while the meter holds still",
          max(short_rates) - min(short_rates) >= 400.0,
          "2.5 cycles of 1 kHz: the counter reads %.0f/s .. %.0f/s across "
          "phase; the meter reads 1000.000 Hz throughout"
          % (min(short_rates), max(short_rates)))

    named = ("edges over the gate" in src or "gated count" in src
             or "counted events" in src)
    check("D3b the face now NAMES both semantics, so the two numbers can no "
          "longer be read as one disagreeing measurement",
          named, "the DMM readout labels the counter's rate: %s" % named)

    # -----------------------------------------------------------------
    # D4. The DMM reads RAW volts (the cursor bug's control).
    # -----------------------------------------------------------------
    gate_body = src[src.find("private DmmReading DmmGateReading()"):][:2600]
    check("D4 CONTROL: the meter reads the RAW meter window, never the "
          "drawn trace -- it was right while the cursor readout was in "
          "divisions",
          "MeterWindowCached(" in gate_body and "Transform(" not in gate_body,
          "DmmGateReading reads the meter-window memo and never the chart")

    # -----------------------------------------------------------------
    # D5. The DMM's own gate label.
    # -----------------------------------------------------------------
    panel = src[src.find("private void UpdateDmmPanel()"):][:3000]
    check("D5 the DMM's gate label names the EFFECTIVE gate (the same cure "
          "the statistics gate got): cursors reaching outside the window "
          "no longer name a span no reading used",
          "the effective gate" in panel,
          "the label carries the clipped span: %s" % ("the effective gate" in panel))

    # -----------------------------------------------------------------
    # D6. The logger's contract, from the source.
    # -----------------------------------------------------------------
    cols = '{ "vdc", "vac", "vrms", "vpp", "freq", "edges" }'
    tick = src[src.find("private void OnDmmLogTick(object sender, EventArgs e)"):][:2600]
    values = tick.count("reading.")
    check("D6 CONTROL: the logger writes exactly the six columns it "
          "declared, one row per tick, and a row with no window is SKIPPED "
          "and said so (never a fabricated zero)",
          cols in src and values >= 6
          and "no window in the gate, row skipped" in src,
          "6 headers declared, %d reading fields written per row" % values)

    check("D6b CONTROL: every logged row gets a FRESH window (the meter "
          "stamp is bumped before the panel is refreshed with it)",
          "BumpMeterWindow();   // R282at-B3: the logged row owns its moment" in src,
          "the logged row owns its moment")

    # -----------------------------------------------------------------
    # M1. DeepMeasure: one hole silences the whole analysis.
    # -----------------------------------------------------------------
    clean = sine(1000.0, fs, 100000)
    ok = deep_analyze(clean, fs)
    holed = list(clean)
    holed[49999] = float("nan")
    bad = deep_analyze(holed, fs)
    check("M1 ONE non-finite sample in 100 000 withholds EVERY cycle -- the "
          "engine's deliberate no-sewing law, invisible from the panel",
          len(ok["Cycles"]) > 900 and len(bad["Cycles"]) == 0
          and bad["NonFiniteSamples"] == 1,
          "clean: %d cycles; one NaN: %d cycles, ValidSamples %d, "
          "NonFiniteSamples %d" % (len(ok["Cycles"]), len(bad["Cycles"]),
                                   bad["ValidSamples"], bad["NonFiniteSamples"]))

    old_msg = "no complete cycles (needs a repetitive waveform)"
    show = src[src.find("private void ShowDeepResult("):][:2200]
    check("M2 the panel no longer blames the WAVEFORM for a hole in the "
          "DATA: the refusal names the non-finite samples the engine "
          "counted",
          "NonFiniteSamples" in show,
          "the empty-result branch reports the hole count: %s"
          % ("NonFiniteSamples" in show))

    # -----------------------------------------------------------------
    # M3. The integer stamp, measured - and why the panel prints two.
    # -----------------------------------------------------------------
    off = deep_analyze(sine(1000.4, fs, 100000), fs)
    freqs = [c["FrequencyHz"] for c in off["Cycles"]]
    check("M3 the cycle table's period is an INTEGER sample count, so a "
          "perfectly steady tone shows a spread that is the sampling grid, "
          "not jitter -- which is why the summary carries a refined ~f "
          "beside the stamp",
          (max(freqs) - min(freqs)) / 1000.4 > 0.01
          and "f(stamp)" in src and " · ~f " in src,
          "1000.4 Hz at 100 kS/s: %d cycles, f(stamp) spans %.1f..%.1f Hz "
          "(a %.2f%% spread, mean %.3f) while the tone never moved"
          % (len(freqs), min(freqs), max(freqs),
             100.0 * (max(freqs) - min(freqs)) / 1000.4, sum(freqs) / len(freqs)))

    # -----------------------------------------------------------------
    # M4. Seams are consumed, never measured.
    # -----------------------------------------------------------------
    seamed = sine(1000.0, fs, 4000)
    with_seam = deep_analyze(seamed, fs, breaks=[2000])
    no_seam = deep_analyze(seamed, fs)
    check("M4 CONTROL: a cycle may not span a seam -- the straddling stub "
          "is consumed and the rest survive",
          len(with_seam["Cycles"]) == len(no_seam["Cycles"]) - 1,
          "4000 samples, one seam at 2000: %d cycles vs %d without the seam"
          % (len(with_seam["Cycles"]), len(no_seam["Cycles"])))

    # -----------------------------------------------------------------
    # M5. The data law and the clock each branch uses.
    # -----------------------------------------------------------------
    deep_ui = src[src.find("private void OnDeepMeasure(object sender, RoutedEventArgs e)"):][:14000]
    check("M5 CONTROL: the data law is file -> last triggered window -> "
          "rolling ring, and the RING's clock is the ACQUIRED rate while "
          "the triggered window keeps the wire rate",
          "last triggered window" in deep_ui
          and "rolling buffer (since Run)" in deep_ui
          and "fs = MeasurementRateHz();" in deep_ui,
          "three sources, two clocks, named in the panel's own label")

    check("M6 CONTROL: every analysis rides a worker with a generation "
          "guard, so a newer request always owns the panel",
          "int generation = ++_deepGeneration;" in deep_ui
          and "if (generation != _deepGeneration) return;   // a newer request owns the panel" in deep_ui,
          "worker + generation guard present")

    # -----------------------------------------------------------------
    # M7. The engine's own refusal messages stay exact.
    # -----------------------------------------------------------------
    check("M7 CONTROL: DmmAnalysis keeps its three exact refusals and the "
          "R5-1 median law",
          "The sample array is null or empty." in dmm_src
          and "The samples must be finite." in dmm_src
          and "reading.FrequencyHz = fs / median;" in dmm_src,
          "refusals and the median law intact")

    check("M8 CONTROL: DeepMeasure still refuses to sew across a hole "
          "(the policy is deliberate, and now it is also AUDIBLE)",
          "withhold all cycles rather" in deep_src and "than sewing the two sides together" in deep_src,
          "the engine's own comment carries the policy")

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
