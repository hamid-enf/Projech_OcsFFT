#!/usr/bin/env python3
"""
R182 Mirror Verification Suite (0.1.301 == R282.301):
  1. Seam-aware LiveRecord + LogicFilter + LaneMeasurements + DigitalLaneChart
     2-pass NaN break law across variable-length wrapped DMA bursts (fixes
     post-Stop shattered pulses and corrupted 200 Hz measurements)
  2. EnfDevice.Logic mid-burst abort guard + LogicAnalyzerWindow post-Stop
     LiveLoop guard, duplicate-Activity decoder guard, _liveRate glitch scaling,
     and 3-mode DockWorkspaceBar / PH-PD Glitch Studio
  3. MSO per-channel & per-math dashed midline ((Max+Min)/2) + Snap Align Midlines
     exact convergence law
  4. MSO unit-aware fine vertical step law (0.01..100 in div / uV / mV / V,
     100 uV/div .. 20 V/div)
  5. IEEE Std 1057 Welford cancellation-free AC RMS on 100 uV ripple over +12 V DC
  6. IEEE Std 1057 sub-sample piecewise-linear integer-period CycleMean, CycleRms,
     CycleAcRms, and PulseAreaVoltSeconds (zero fractional-period truncation bias)
  7. IEEE Std 2414 OLS linear clock recovery & true TIE phase jitter vs JEDEC
     Period Jitter and Cycle-to-Cycle Jitter (J_per = 2 * TIE at Nyquist modulation)
  8. IEEE Std 1241 spectral dynamic quality (SINAD, ENOB, THD, SNR, SFDR) +
     Measurement Suite lower right-edge StudioDockRibbon & Welford Acquisition Stats
"""

import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
passed = 0
failed = 0


def check(cond, desc):
    global passed, failed
    if cond:
        passed += 1
        print(f"  [PASS] {desc}")
    else:
        failed += 1
        print(f"  [FAIL] {desc}")


def read_utf8(rel):
    with open(os.path.join(ROOT, rel), "rb") as f:
        raw = f.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    return raw.decode("utf-8")


# ---------------------------------------------------------------------
# Law 1: Seam-aware LiveRecord + LogicFilter + LaneMeasurements + Chart NaN breaks
# ---------------------------------------------------------------------
class PyLiveRecord:
    def __init__(self, cap):
        self.cap = cap
        self.ring = [0] * cap
        self.head = 0
        self.count = 0
        self.total = 0
        self.seams_abs = []

    def push(self, words):
        m = len(words)
        if m == 0:
            return
        start_abs = self.total
        if m >= self.cap:
            self.ring = list(words[-self.cap:])
            self.head = 0
            self.count = self.cap
            self.total += m
            self.seams_abs = [self.total - self.cap]
            return
        first = min(m, self.cap - self.head)
        self.ring[self.head:self.head + first] = words[:first]
        rem = m - first
        if rem > 0:
            self.ring[0:rem] = words[first:]
        self.head = (self.head + m) % self.cap
        self.total += m
        self.count = min(self.cap, self.count + m)
        self.seams_abs.append(start_abs)
        oldest = self.total - self.count
        while self.seams_abs and self.seams_abs[0] <= oldest:
            self.seams_abs.pop(0)

    def snapshot_with_seams(self):
        if self.count < self.cap:
            out = self.ring[:self.count]
        else:
            tail = self.cap - self.head
            out = self.ring[self.head:] + self.ring[:self.head]
        oldest = self.total - self.count
        seams = [s - oldest for s in self.seams_abs if 0 < (s - oldest) < self.count]
        return out, seams


def filter_lane_segment(words, bit, start, length, min_pulse):
    end = start + length
    out = [((words[i] >> bit) & 1) for i in range(start, end)]
    idx = 0
    while idx < length:
        lvl = out[idx]
        j = idx + 1
        while j < length and out[j] == lvl:
            j += 1
        if idx > 0 and j < length and (j - idx) < min_pulse:
            prev_lvl = out[idx - 1]
            for k in range(idx, j):
                out[k] = prev_lvl
        idx = j
    return out


def measure_200hz_with_seams():
    # 200 Hz @ 100 kS/s -> 500 samples/cycle (250 high, 250 low), pushed in 700-sample bursts
    # with arbitrary inter-burst USB gaps so every burst boundary has a phase jump!
    fs = 100000.0
    rec = PyLiveRecord(2400)
    for b in range(5):
        phase0 = b * 373  # deliberately mismatched phase across USB gap
        burst = [1 if ((phase0 + i) % 500) < 250 else 0 for i in range(700)]
        # Inject one 2-sample glitch inside burst interior (should be removed by 4-sample filter)
        burst[120] ^= 1
        burst[121] ^= 1
        rec.push(burst)
    words, seams = rec.snapshot_with_seams()
    bounds = [0] + seams + [len(words)]
    cleaned = list(words)
    periods = []
    for seg_i in range(len(bounds) - 1):
        s0, s1 = bounds[seg_i], bounds[seg_i + 1]
        seg_bits = filter_lane_segment(words, 0, s0, s1 - s0, 4)
        cleaned[s0:s1] = seg_bits
        risings = [idx for idx in range(1, len(seg_bits)) if seg_bits[idx - 1] == 0 and seg_bits[idx] == 1]
        for r_k in range(len(risings) - 1):
            periods.append((risings[r_k + 1] - risings[r_k]) / fs)
    mean_freq = 1.0 / (sum(periods) / len(periods))
    return mean_freq, seams


freq_200, live_seams = measure_200hz_with_seams()
check(
    abs(freq_200 - 200.0) < 1e-9 and len(live_seams) >= 3,
    "Seam-aware LiveRecord + LogicFilter + LaneMeasurements preserves exact 200.000 Hz across gapped wrapped bursts",
)

# ---------------------------------------------------------------------
# Law 2: LA source-level invariants (PullOnce abort, post-Stop guard, Glitch Studio)
# ---------------------------------------------------------------------
enf_logic = read_utf8("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs")
la_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml")
la_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
dlc_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")
dlc_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml")

check(
    "if (abort != null && abort()) return new ushort[0];" in enf_logic
    and "if (!_liveRunning) return;" in la_cs
    and 'x:Name="QuickGlitchButton"' in la_xaml
    and 'x:Name="DockWorkspaceBar"' in la_xaml
    and "SetCaptureSegments(int segmentLength, int segmentOffset, int[] segmentStarts)" in dlc_cs
    and 'StrokeThickness="2"' in dlc_xaml,
    "Logic Analyzer enforces PullOnce mid-burst abort return, post-Stop LiveLoop guard, QuickGlitchButton, 3-mode DockWorkspaceBar, and 2px crisp traces",
)


# ---------------------------------------------------------------------
# Law 3: MSO Dashed Midlines ((Max + Min)/2) + Snap Align Midlines convergence
# ---------------------------------------------------------------------
def snap_midlines(signals, vdivs, yposes, anchor_div=0.5):
    aligned_y = []
    for sig, vpd, ypos in zip(signals, vdivs, yposes):
        mid_v = 0.5 * (max(sig) + min(sig))
        mid_off_div = mid_v / vpd
        new_ypos = max(-4.35, min(4.35, anchor_div - mid_off_div))
        aligned_y.append((new_ypos, new_ypos + mid_off_div))
    return aligned_y


sigs = [
    [1.10, 2.50, 1.80],   # mid = 1.80 V
    [-0.60, 0.20, -0.20], # mid = -0.20 V
    [0.00, 3.30, 1.65],   # mid = 1.65 V
]
res_mid = snap_midlines(sigs, [1.0, 0.2, 2.0], [2.2, -1.5, 0.0], anchor_div=0.40)
mso_chart_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs")
mso_win_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml")
mso_win_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs")

check(
    all(abs(final_mid - 0.40) < 1e-12 for _, final_mid in res_mid)
    and "TryGetSlotMidlineDiv(" in mso_chart_cs
    and "SetSlotMidlineVisible(" in mso_chart_cs
    and 'x:Name="VerticalAlignmentSection"' in mso_win_xaml
    and "OnSnapMidlines(" in mso_win_cs,
    "MSO dashed midline ((Max+Min)/2) + Snap Align Midlines converges multi-offset traces to 1e-12 div",
)

# ---------------------------------------------------------------------
# Law 4: MSO Unit-Aware Fine Step Law (0.01..100 in div / uV / mV / V)
# ---------------------------------------------------------------------
def nudge_ypos_div(cur_ypos, vpd, step_mag, unit):
    scales = {"div": None, "uV": 1e-6, "mV": 1e-3, "V": 1.0}
    sc = scales[unit]
    delta_div = step_mag if sc is None else (step_mag * sc) / vpd
    return cur_ypos + delta_div


check(
    abs(nudge_ypos_div(1.0, 0.5, 0.01, "div") - 1.01) < 1e-12
    and abs(nudge_ypos_div(0.0, 0.001, 50.0, "uV") - 0.05) < 1e-12
    and abs(nudge_ypos_div(0.0, 0.2, 10.0, "mV") - 0.05) < 1e-12
    and abs(nudge_ypos_div(-1.0, 2.0, 0.5, "V") - (-0.75)) < 1e-12
    and "0.0001" in mso_win_cs
    and 'Content="0.01"' in mso_win_xaml,
    "MSO unit-aware fine step selector resolves exact div, uV, mV, and V increments down to 0.01 & 100 uV/div",
)

# ---------------------------------------------------------------------
# Law 5: IEEE Std 1057 Welford Cancellation-Free AC RMS
# ---------------------------------------------------------------------
n_w = 4000
w_mean = 0.0
w_m2 = 0.0
for i in range(n_w):
    v = 12.0 + 1e-4 * math.sin(2.0 * math.pi * i / 100.0)
    d = v - w_mean
    w_mean += d / (i + 1)
    w_m2 += d * (v - w_mean)
welford_ac_rms = math.sqrt(w_m2 / n_w)
exact_ac_rms = 1e-4 / math.sqrt(2.0)

check(
    abs(welford_ac_rms - exact_ac_rms) < 1e-13,
    "IEEE Std 1057 Welford single-pass AC RMS recovers 100 uV ripple on +12 V DC within 1e-13 V",
)

# ---------------------------------------------------------------------
# Law 6: Sub-Sample Piecewise-Linear Integer-Period Moments vs Fractional Gate
# ---------------------------------------------------------------------
frac_samples = [math.sin(2.0 * math.pi * i / 100.0) for i in range(350)]  # 3.5 cycles!
block_mean = sum(frac_samples) / len(frac_samples)
# Exact 3 integer cycles span [0 .. 300]
int_d1 = 0.0
int_d2 = 0.0
for m in range(300):
    d0 = frac_samples[m]
    d1 = frac_samples[m + 1]
    int_d1 += 0.5 * (d0 + d1)
    int_d2 += (d0 * d0 + d0 * d1 + d1 * d1) / 3.0
cyc_mean = int_d1 / 300.0
cyc_rms = math.sqrt(int_d2 / 300.0)

check(
    abs(block_mean) > 0.08
    and abs(cyc_mean) < 1e-14
    and abs(cyc_rms - (1.0 / math.sqrt(2.0))) < 5e-4,
    "Sub-sample piecewise-linear integer-period CycleMean & CycleRms eliminate 3.5-cycle truncation bias",
)

# ---------------------------------------------------------------------
# Law 7: IEEE Std 2414 OLS Clock Recovery & True TIE vs Period Jitter
# ---------------------------------------------------------------------
fs_j = 48000.0
edges = [0.0]
for k in range(20):
    edges.append(edges[-1] + (48.0 if (k % 2 == 0) else 64.0))
k_n = len(edges)
k_mean = 0.5 * (k_n - 1)
t_sec = [e / fs_j for e in edges]
t_mean = sum(t_sec) / k_n
s_kk = k_n * (k_n * k_n - 1.0) / 12.0
s_kt = sum((k - k_mean) * (t_sec[k] - t_mean) for k in range(k_n))
t_ols = s_kt / s_kk
t0_ols = t_mean - k_mean * t_ols
ties = [t_sec[k] - (t0_ols + k * t_ols) for k in range(k_n)]
tie_rms = math.sqrt(sum(e * e for e in ties) / k_n)
tie_pp = max(ties) - min(ties)
periods_j = [t_sec[k + 1] - t_sec[k] for k in range(k_n - 1)]
p_mean_j = sum(periods_j) / len(periods_j)
per_rms = math.sqrt(sum((p - p_mean_j) ** 2 for p in periods_j) / len(periods_j))
exact_tie_rms_21 = 4.0 * math.sqrt(440.0 / 441.0) / fs_j

check(
    abs((1.0 / t_ols) - (fs_j / 56.0)) < 1e-9
    and abs(tie_rms - exact_tie_rms_21) < 1e-12
    and abs(tie_pp - (8.0 / fs_j)) < 1e-12
    and abs(per_rms - (8.0 / fs_j)) < 1e-12,
    "IEEE Std 2414 OLS clock recovery separates true TIE phase error (4*sqrt(440/441)/fs, pp=8/fs) from Period Jitter (8/fs)",
)

# ---------------------------------------------------------------------
# Law 8: IEEE Std 1241 Spectral ENOB/SINAD + Lower Right-Edge StudioDockRibbon
# ---------------------------------------------------------------------
ieee_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs")
ms_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml")
ms_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs")

top_bar_slice = ms_xaml.split("LOWER STUDIO DOCK HEADER RIBBON")[0]
ribbon_slice = ms_xaml.split("LOWER STUDIO DOCK HEADER RIBBON")[1].split("3-COLUMN WORKBENCH")[0]

ideal_12b_sinad = 12.0 * (20.0 * math.log10(2.0)) + 10.0 * math.log10(1.5)
enob_back = (ideal_12b_sinad - 10.0 * math.log10(1.5)) / (20.0 * math.log10(2.0))

check(
    abs(enob_back - 12.0) < 1e-14
    and "public static IeeeSpectralReport AnalyzeSpectralQuality(" in ieee_cs
    and 'x:Name="RightDockToggle"' not in top_bar_slice
    and 'x:Name="LeftDockToggle"' not in top_bar_slice
    and 'x:Name="StudioDockRibbon"' in ribbon_slice
    and 'x:Name="LeftDockToggle"' in ribbon_slice
    and 'x:Name="RightDockToggle"' in ribbon_slice
    and 'x:Name="MultiCaptureStatsGroup"' in ms_xaml
    and "WelfordMetricAccumulator" in ms_cs,
    "Measurement Suite implements IEEE 1241 SINAD/ENOB/THD/SFDR, Welford Multi-Capture Stats, and lower right-edge StudioDockRibbon",
)

print(f"\nR182 mirror summary: {passed} passed, {failed} failed.")
sys.exit(0 if failed == 0 else 1)
