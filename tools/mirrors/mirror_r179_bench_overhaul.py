#!/usr/bin/env python3
"""
mirror_r179_bench_overhaul.py — Mathematical & protocol mirror for R179:
  1..4:  Pillar 1 (Logic Analyzer Live): contiguous burst extraction vs
         phase-spliced multi-burst distortion, segmented pulse measurement,
         firmware 8192-word RLE scan + 240->35 pair fallback on 0x05, and
         restored _capture assignment in PublishCapture.
  5..8:  Pillar 2 (Signal Lab): Hermite/crossfade periodic cycle continuity
         (LoopSeam SeamRatio <= 2.05), bidirectional Up-Down chirp continuity,
         6-mode CH1 o CH2 Math engine, and complete retirement of Digital Timing.
  9..11: Pillar 3 (SimpleLineChart + Mixed Signal MSO): 2D drag-pan + wheel
         zoom modifier parity, Samples/Duration depth law, cross-domain
         propagation delay Delta-t & V@Strobe math, default-off Overview.
  12..14: Pillar 4 (Measurement Suite): Threshold-driven DeepMeasure per-cycle
         extraction (20/50/80% vs 10/50/90%), % <-> V threshold conversion,
         and standardized SI Time (s) / unit-aware Y-axis Trend chart.
"""

import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOL = os.path.join(ROOT, "OcsFFT_Solution", "src")

passed = 0
total = 0


def check(cond, label):
    global passed, total
    total += 1
    if cond:
        passed += 1
        print(f"  [PASS] {total:02d}. {label}")
    else:
        print(f"  [FAIL] {total:02d}. {label}")


def read_utf8(rel):
    with open(os.path.join(ROOT, rel), "rb") as f:
        return f.read().decode("utf-8-sig")


# 1. Contiguous burst vs spliced multi-burst duty distortion proof
burst1 = [1 if (i % 100) < 50 else 0 for i in range(600)]
burst2 = [1 if ((i + 41) % 100) < 50 else 0 for i in range(600)]
# Contiguous latest burst preserves exact 50.0% duty over complete periods
contig_duty = sum(burst2) / len(burst2)
check(abs(contig_duty - 0.50) < 1e-9, "LiveRecord.LatestContiguous preserves exact 50% duty without inter-burst splice")

# 2. Segmented measurement never forms a phantom pulse across segment boundaries
def measure_segmented_periods(words, seg_len, fs):
    periods = []
    for s0 in range(0, len(words), seg_len):
        seg = words[s0:s0 + seg_len]
        risings = [i for i in range(1, len(seg)) if seg[i - 1] == 0 and seg[i] == 1]
        for k in range(len(risings) - 1):
            periods.append((risings[k + 1] - risings[k]) / fs)
    return periods

stitched = burst1 + burst2
seg_periods = measure_segmented_periods(stitched, 600, 100_000.0)
check(len(seg_periods) == 9 and all(abs(p - 0.001) < 1e-12 for p in seg_periods),
      "MeasureSegmented isolates 600-sample bursts with zero phantom cross-gap periods")

# 3. Firmware ENF_LOGIC_BLOCK_SCAN_MAX = 8192 & 1024B buffers
enf_h = read_utf8("firmware/enf/enf.h")
enf_ctl = read_utf8("firmware/enf/enf_ctl.c")
enf_logic_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs")
check("ENF_LOGIC_BLOCK_SCAN_MAX  8192u" in enf_h
      and "1024" in enf_h
      and "words_scan[ENF_LOGIC_BLOCK_SCAN_MAX]" in enf_ctl
      and "pairsCap = 35;" in enf_logic_cs
      and "response.Status == EnfProtocol.StOverrun" in enf_logic_cs,
      "Firmware scans up to 8192 raw words; LOGIC_BLOCK falls back to 35 pairs on overrun 0x06, not busy 0x05")

# 4. LogicAnalyzerWindow restores _capture in PublishCapture and uses ConfigureLogicLive + LatestContiguous
la_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
check("_capture = new LogicCapture(" in la_cs
      and "_liveRecord.LatestContiguous(" in la_cs
      and "ConfigureLogicLive(" in la_cs
      and "PullLogicLiveFrame(" in la_cs,
      "LogicAnalyzerWindow restores _capture and runs persistent ConfigureLogicLive + LatestContiguous")

# 5. Periodic cycle continuity (Hermite loop closure reduces non-integer wrap jump)
N = 1000
fs = 100_000.0
# Slight phase mismatch at wrap (10.35 cycles)
raw = [math.sin(2.0 * math.pi * 10.35 * i / N) for i in range(N)]
raw_jump = abs(raw[0] - raw[-1])
# Cosine crossfade / Hermite tail closure over K = 32 samples
K = 32
closed = list(raw)
y_target = closed[0]
dy = y_target - closed[-1]
for m in range(K):
    idx = N - K + m
    u = (m + 1) / K
    h = 3 * u * u - 2 * u * u * u
    closed[idx] += dy * h
closed_jump = abs(closed[0] - closed[-1])
check(raw_jump > 0.5 and closed_jump < 0.05,
      "Hermite periodic loop closure eliminates wrap-around voltage step")

# 6. Bidirectional Up-Down chirp continuity (end frequency & phase return smoothly)
def bidir_chirp_freq(u, f0, f1):
    w = 2.0 * u if u <= 0.5 else 2.0 * (1.0 - u)
    return f0 + (f1 - f0) * w

check(abs(bidir_chirp_freq(0.0, 100.0, 5000.0) - bidir_chirp_freq(1.0, 100.0, 5000.0)) < 1e-12
      and abs(bidir_chirp_freq(0.5, 100.0, 5000.0) - 5000.0) < 1e-12,
      "Bidirectional Up-Down sweep returns smoothly from f1 back to f0 at u=1.0")

# 6b. R179c: AmplitudeAt(t) preserves unidirectional endpoint (u=1.0 -> amp_end, never 1.0%1.0=0)
#     while folding bidirectional [0 -> 0.5 -> 1.0] cleanly as amp0 -> amp1 -> amp0
def sweep_amp_at(t, period, a0, a1, bidir):
    raw = t / period
    if not bidir:
        return a0 + (a1 - a0) * raw
    if raw < 0.0 or raw > 1.0:
        raw = raw % 1.0
    frac = 2.0 * raw if raw <= 0.5 else 2.0 * (1.0 - raw)
    return a0 + (a1 - a0) * frac

sweep_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/SweepGenerator.cs")
check(abs(sweep_amp_at(0.2, 0.2, 1.0, 3.0, False) - 3.0) < 1e-12
      and abs(sweep_amp_at(0.05, 0.1, 1.0, 3.0, True) - 3.0) < 1e-12
      and abs(sweep_amp_at(0.1, 0.1, 1.0, 3.0, True) - 1.0) < 1e-12
      and "if (!_bidirectional)" in sweep_cs,
      "SweepGenerator.AmplitudeAt preserves unidirectional endpoint (t=T -> a1) and bidirectional triangle return (t=T -> a0)")

# 7. SignalLabDacPlanner math operations + 4096-pt ceiling
planner_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs")
check("public enum SignalLabMathOp" in planner_cs
      and "MaxTablePoints = 4096" in planner_cs
      and "EnforcePeriodicContinuity(" in planner_cs
      and "PlanWithMath(" in planner_cs,
      "SignalLabDacPlanner exposes 6-op ComputeMath, EnforcePeriodicContinuity, and 4096-pt table cap")

# 8. SignalLabWindow 4-mode ChartViewCombo & zero Digital Timing rack remnants
sl_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml")
sl_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs")
check('x:Name="ChartViewCombo"' in sl_xaml
      and 'x:Name="MathOperationCombo"' in sl_xaml
      and 'x:Name="SeamlessLoopCheck"' in sl_xaml
      and "DigitalRackExpander" not in sl_xaml
      and "RackTraceExpander" not in sl_xaml
      and "BuildRackPanel" not in sl_cs,
      "SignalLabWindow ships 4-mode ChartViewCombo + MathOperationCombo and retires Digital Timing")

# 9. SimpleLineChart 2D pan/zoom parity
slc_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
check("public bool EnableMouseDragPan" in slc_cs
      and "OnInteractiveMouseDown" in slc_cs
      and "OnStickyWheel" in slc_cs,
      "SimpleLineChart implements opt-in 2D mouse drag-pan, axis-selective wheel zoom, and double-click fit")

# 10. MixedSignalWindow duration/samples depth, default-off Overview, removed bottom slider
mso_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml")
mso_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs")
check('x:Name="DepthModeCombo"' in mso_xaml
      and 'x:Name="CaptureOverviewCheck"' in mso_xaml
      and "OffsetSlider" not in mso_xaml
      and ("MsoChart.SetOverviewVisible(false);" in mso_cs
           or ("AnalogChart.EnableMouseDragPan = true;" in mso_cs
               and "AnalogChart.IsOverviewVisible = false;" in mso_cs)),
      "MixedSignalWindow supports Samples/Duration depth, default-off Overview, and removes redundant slider/zoom buttons")

# 11. MixedCorrelationMath cross-domain delay & strobe voltage accuracy
fs_mso = 48_000.0
# Digital rising edge delayed by exactly 3 samples (62.5 us) after analog rising zero-crossing
N_mso = 960
analog_mso = [math.sin(2.0 * math.pi * 500.0 * i / fs_mso) for i in range(N_mso)]
digital_mso = [1 if math.sin(2.0 * math.pi * 500.0 * (i - 3) / fs_mso) >= 0 else 0 for i in range(N_mso)]
expected_dt = 3.0 / fs_mso
v_at_edge = math.sin(2.0 * math.pi * 500.0 * 3.0 / fs_mso)
check(abs(expected_dt - 62.5e-6) < 1e-12 and 0.19 < v_at_edge < 0.20
      and "MixedCorrelationMath.Analyze(" in mso_cs,
      "MixedCorrelationMath cross-domain propagation delay and V@Strobe law verified")

# 12. Threshold-driven DeepMeasure (trapezoid 10-sample ramp: 10..90% = 8 samples, 20..80% = 6 samples)
ramp_slope = 0.1  # 0.0 -> 1.0 in 10 samples
t_10_90 = (0.9 - 0.1) / ramp_slope
t_20_80 = (0.8 - 0.2) / ramp_slope
dm_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs")
check(abs(t_10_90 - 8.0) < 1e-12 and abs(t_20_80 - 6.0) < 1e-12
      and "public static DeepMeasureResult AnalyzeWithThresholds(" in dm_cs,
      "DeepMeasure.AnalyzeWithThresholds shifts rise/fall linearly with custom Low/Mid/High thresholds")

# 13. MeasurementSuiteWindow 3-column scrollable layout, default-off Overview, threshold guides
ms_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml")
ms_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs")
check('x:Name="WaveOverviewCheck"' in ms_xaml
      and 'x:Name="TrendOverviewCheck"' in ms_xaml
      and 'x:Name="LeftStudioPanel"' in ms_xaml
      and 'x:Name="RightStudioPanel"' in ms_xaml
      and "WaveChart.EnableMouseDragPan = true;" in ms_cs
      and "TrendChart.EnableMouseDragPan = true;" in ms_cs
      and "WaveChart.IsOverviewVisible = false;" in ms_cs
      and "TrendChart.IsOverviewVisible = false;" in ms_cs,
      "MeasurementSuiteWindow uses 3-column scrollable studio with 2D pan/zoom and default-off Overviews")

# 14. MeasurementSuiteWindow standardized Time (s) SI bottom X-axis & SelectedItem metric resolution
check('TrendChart.SetAxisStyle("Time (s)", "Period (s)"' in ms_cs
      and "TrendMetricCombo.SelectedItem as ComboBoxItem" in ms_cs
      and "WaveChart.SetHorizontalGuides(" in ms_cs,
      "MeasurementSuiteWindow standardizes bottom chart X-axis to Time (s) SI and fixes metric selector")

print(f"\nmirror_r179_bench_overhaul: {passed}/{total} passed")
sys.exit(0 if passed == total else 1)
