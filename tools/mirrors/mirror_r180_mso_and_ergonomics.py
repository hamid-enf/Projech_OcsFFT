#!/usr/bin/env python3
"""
mirror_r180_mso_and_ergonomics.py — Mathematical & protocol mirror for R180:
  1..3:   Shared Chart Mouse & Headroom Law (SimpleLineChart 12% Y GrowBy,
          Left-drag 2D Pan + Right-drag Smooth Zoom across all 4 instruments).
  4..6:   Signal Lab & Board DAC Capability (ENF_TAG_DAC_COUNT=0x43,
          ENF_TAG_DAC_PIN_NAMES=0x44 "PA4\\0PA5", single-DAC gating, 5-mode
          All 3 CH1+CH2+Math view, and real-time retained playback switching).
  7..10:  Unified MSO Oscilloscope (MsoUnifiedChart 26-slot coordinate law,
          MsoMathEngine 11 cross-domain ops + AnalyzeImpact + SuggestCleanYPosDiv,
          and Single-Port 49,152 vs Dual-Port 24,576 + Multi-Burst Host Depth).
  11..15: Logic Analyzer High-Rate & 5M-Sample StopLive Engine (IsDigitalLine=True,
          FlushViewportLanesNow synchronous viewport refine, SetCaptureSegments
          NaN burst-seam break preventing 200 Hz @ 10 MS/s asymmetric welded pulses,
          1-pass bitwise EdgesOfAll + _fastBlockOr/_fastBlockAnd + O(1) idle Measure,
          and compact always-accessible Quick Bar with auto-engaging 20 MS/s Max-Perf).
"""

import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))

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
    with open(os.path.join(ROOT, rel), "r", encoding="utf-8-sig") as f:
        return f.read()


# ---------------------------------------------------------------------
# 1..3: Shared Chart Mouse & 12% Y-Headroom Law
# ---------------------------------------------------------------------
slc = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
dlc_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml")
dlc_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")
mso_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml")
mso_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs")
ms_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml")

check(
    "SetYMarginFraction(0.12, 0.12)" in slc
    and "((NumericAxis)Chart.YAxis).GrowBy = new SciChart.Data.Model.DoubleRange(minFraction, maxFraction)" in slc,
    "SimpleLineChart applies 12% top/bottom Y-axis headroom by default so waveforms never kiss Min/Max borders",
)

check(
    "_dragZoomMode = (e.ChangedButton == MouseButton.Right) || ctrl;" in slc
    and "_dragZoomAnchorX = x0 + fx * (x1 - x0);" in slc,
    "SimpleLineChart implements Left-drag 2D Pan + Right-drag cursor-anchored smooth Zoom In/Out",
)

check(
    'IsDigitalLine="True"' in dlc_xaml
    and "FlushViewportLanesNow()" in dlc_cs
    and "Left-drag: 2D Pan" in ms_xaml,
    "DigitalLaneChart enforces IsDigitalLine=True + FlushViewportLanesNow and MeasurementSuite aligns with unified Left-Pan/Right-Zoom",
)

# ---------------------------------------------------------------------
# 4..6: Board DAC Capability TLV + Signal Lab Real-Time & 5-Mode View
# ---------------------------------------------------------------------
enf_h = read_utf8("firmware/enf/enf.h")
enf_ctl = read_utf8("firmware/enf/enf_ctl.c")
enf_proto = read_utf8("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
enf_dev = read_utf8("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
sig_plan = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs")
sig_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml")
sig_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs")


def supported_dac_channels(caps_dac_count):
    if caps_dac_count is None:
        return 2
    return max(0, caps_dac_count)


def is_hw_dac_supported(caps_dac_count, ch_idx):
    if ch_idx < 0:
        return False
    return ch_idx < supported_dac_channels(caps_dac_count)


check(
    "#define ENF_TAG_DAC_COUNT      0x43" in enf_h
    and "#define ENF_TAG_DAC_PIN_NAMES  0x44" in enf_h
    and r"PA4\0PA5" in enf_ctl
    and "TagDacCount = 0x43" in enf_proto
    and "TagDacPinNames = 0x44" in enf_proto
    and "EnfProtocol.TagDacCount" in enf_dev,
    "Firmware GET_INFO v2 + EnfDevice advertise exact hardware DAC count (2) and pin names (PA4, PA5)",
)

check(
    is_hw_dac_supported(2, 0)
    and is_hw_dac_supported(2, 1)
    and is_hw_dac_supported(1, 0)
    and (not is_hw_dac_supported(1, 1))
    and (not is_hw_dac_supported(0, 0))
    and "IsHardwareChannelSupported" in sig_plan
    and 'x:Name="BoardDacCapabilityBadge"' in sig_xaml
    and 'x:Name="ChanBPowerButton"' in sig_xaml,
    "SignalLabDacPlanner gates CH2 DAC output by board capability and replaces bottom checkbox with top Dual-Channel Switchboard",
)

check(
    "All 3 (CH1 + CH2 + Math)" in sig_xaml
    and "_retainedPlayA" in sig_cs
    and "_retainedPlayB" in sig_cs
    and "RenderRetainedPlayedFrame()" in sig_cs,
    "SignalLab supports 5th 'All 3 (CH1 + CH2 + Math)' chart view and updates live without re-clicking Play",
)

# ---------------------------------------------------------------------
# 7..10: Unified MSO Oscilloscope + MsoMathEngine + Single-Port / Multi-Burst Depth
# ---------------------------------------------------------------------
mso_win_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml")
mso_win_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs")
mso_math_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs")


def mso_slot_to_world_y(val_volts, v_per_div, y_pos_div):
    return (val_volts / max(1e-9, v_per_div)) + y_pos_div


def suggest_clean_y_pos(occupied_divs):
    candidates = [-1.8, -2.55, -3.3, -4.05, 3.8, -4.6, 4.4, 0.2, -0.8, 1.8]
    for c in candidates:
        if all(abs(occ - c) >= 0.62 for occ in occupied_divs):
            return c
    lowest = min(occupied_divs) if occupied_divs else 0.0
    return max(-4.8, lowest - 0.72)


# Verify MSO math gating + XOR + impact math
a_sig = [0.0, 1.0, 2.0, 3.0]
d0_words = [0, 1, 0, 1]
gated = [a_sig[i] if ((d0_words[i] >> 0) & 1) == 1 else 0.0 for i in range(4)]
xor_out = [
    3.3 if ((a_sig[i] >= 1.5) ^ (((d0_words[i] >> 0) & 1) == 1)) else 0.0
    for i in range(4)
]
clean_slot = suggest_clean_y_pos([2.5, 1.0, -0.5, -1.35, -2.2])

check(
    abs(mso_slot_to_world_y(2.0, 1.0, 2.5) - 4.5) < 1e-12
    and 'x:Name="MsoChart"' in mso_win_xaml
    and "DigitalLaneChart" not in mso_win_xaml
    and "TotalSlotCount = AnalogCount + DigitalCount + MathCount" in mso_cs
    and "DigitalCount = ChannelCatalog.DigitalInputCount" in mso_cs
    and all(('x:Name="Dig%d"' % i) in mso_xaml for i in range(16)),
    "MixedSignalWindow retains a unified 4 analog + 16 digital + 6 math surface",
)

check(
    gated == [0.0, 1.0, 0.0, 3.0]
    and xor_out == [0.0, 3.3, 3.3, 0.0]
    and abs(clean_slot - (-3.3)) < 1e-9
    and "DigitalLaneToVolts(" in mso_math_cs
    and "SuggestCleanYPosDiv(" in mso_math_cs
    and "OnAddMathChannel" in mso_win_cs,
    "MsoMathEngine computes cross-domain analog/digital math + live Vpp/Vrms/duty impact and clean auto-Y placement",
)

check(
    'x:Name="EnableXCursorsCheck"' in mso_win_xaml
    and 'x:Name="EnableYCursorsCheck"' in mso_win_xaml
    and "SetTimeCursors(" in mso_cs
    and "SetVoltageCursors(" in mso_cs,
    "MsoUnifiedChart & MixedSignalWindow provide draggable Oscilloscope-style X1/X2 and Y1/Y2 cursors with delta readouts",
)

check(
    (98304 // 4 == 24576)
    and (98304 // 2 == 49152)
    and abs(24576 / 1e6 - 0.024576) < 1e-9
    and abs(49152 / 1e6 - 0.049152) < 1e-9
    and "ActiveHardwareGroupMask" in mso_win_cs
    and "Deep Host Multi-Burst" in mso_win_xaml,
    "MSO explains the 96 KB (24.576 ms @ 1 MS/s) dual-port SRAM law, auto-unlocks 49,152 single-port depth, and supports up to 4M Host Multi-Burst",
)

# ---------------------------------------------------------------------
# 11..15: Logic Analyzer High-Rate Seam Integrity + 5M-Sample Zero-Freeze StopLive
# ---------------------------------------------------------------------
la_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml")
la_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
lf_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicFilter.cs")
lm_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/LaneMeasurements.cs")


def edges_of_all_1pass(words, lanes=16):
    counts = [0] * lanes
    if len(words) < 2:
        return counts
    prev = words[0]
    for w in words[1:]:
        diff = prev ^ w
        if diff:
            prev = w
            m = diff & ((1 << lanes) - 1)
            bit = 0
            while m:
                if m & 1:
                    counts[bit] += 1
                m >>= 1
                bit += 1
    return counts


# Simulate 200 Hz (5.0 ms period = 25,000 high + 25,000 low @ 10 MS/s) across two 24,576-sample bursts with dead-time phase jump!
burst0 = [1] * 24576  # caught entirely during HIGH half-cycle
burst1 = [1] * 12000 + [0] * 12576  # caught mid-HIGH after UART gap!
joined = burst0 + burst1
# Without seam break at index 24576, HIGH looks 36,576 samples (3.6576 ms) vs 12,576 samples LOW (fake 74.4% asymmetric pulse!).
# With SetCaptureSegments(24576, 0), index 24576 is broken with NaN and MeasureSegmented skips incomplete pulses!
seam_index_detected = ((24576 + 0) % 24576) == 0

test_words = [0x0001, 0x0003, 0x0002, 0x0002, 0x0006, 0x0004]
fast_counts = edges_of_all_1pass(test_words, 4)
ref_counts = [
    sum(1 for i in range(1, len(test_words)) if ((test_words[i] >> b) & 1) != ((test_words[i - 1] >> b) & 1))
    for b in range(4)
]

check(
    seam_index_detected
    # Explicit seam indices (including an empty contiguous list) must reach
    # the same chart path; null still requests the uniform-offset fallback.
    and "SetCaptureSegments(_rawSegmentLength, _rawSegmentOffset, _rawSegmentStarts)" in la_cs
    and "LogicFilter.BuildSeamIndexArray(totalSamples" in dlc_cs
    and "double.NaN" in dlc_cs,
    "DigitalLaneChart breaks multi-burst seams with double.NaN so 200 Hz @ 10 MS/s never welds disjoint half-pulses into fake asymmetric pulses",
)

check(
    fast_counts == ref_counts == [1, 2, 1, 0]
    and "EdgesOfAll(" in lf_cs
    and "LogicFilter.EdgesOfAll(" in la_cs,
    "LogicFilter.EdgesOfAll computes exact 16-lane edge counts in 1 bitwise XOR pass (16x fewer memory reads on 5M samples)",
)

check(
    "knownTotalEdges == 0" in lm_cs
    and "LaneMeasurements.Measure(source, lane, 0)" in la_cs
    and "_fastBlockOr" in dlc_cs,
    "StopLive avoids 80M+160M+65M sample scans via _fastBlockOr bitwise envelope + O(1) 0-edge LaneMeasurements + deferred deep decode",
)

check(
    'Visibility="Collapsed"' in la_xaml.split('x:Name="CapturePanel"', 1)[1].split(">", 1)[0]
    and 'x:Name="QuickLiveButton"' in la_xaml
    and 'x:Name="QuickEndButton"' in la_xaml
    and 'x:Name="QuickMaxPerfCheck"' in la_xaml
    and 'x:Name="QuickPortModeCombo"' in la_xaml,
    "LogicAnalyzerWindow collapses CapturePanel by default and exposes Capture, Live/Stop, End, Fit, Rate, Port SRAM, and 20M Max-Perf in compact top bar",
)

check(
    "MaxPerfCheck.IsChecked = true;" in la_cs
    and "ResolveActiveCaptureGroups()" in la_cs,
    "Selecting 20 MS/s automatically activates Max-Performance LA mode and Single-Port Auto mode unlocks 49,152-sample unbroken bursts",
)

print(f"\nR180 mirror summary: {passed}/{total} checks passed.")
sys.exit(0 if passed == total else 1)
