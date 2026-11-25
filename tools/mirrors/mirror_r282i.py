#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r282i.py — the R282i round's own twin (his bench verdicts: the
DeepMeasure CH2 hang, the marker labels' ladder, the windows' taskbar
citizenship, the firewall rule, the STFT knob arming, the detrend number).

THE CH2 HANG (his words: «روی چنل دو کمی سنگینه … هر بار که میزنمش بیشتر
وای میسته … دفعه سوم تقریبا داره هنگ میکنه»): TWO roots, both real.
(1) The engine's crossing searches rescanned the falling list FROM INDEX
ZERO for EVERY cycle — O(cycles x crossings). CH1's low frequency hid it;
CH2's higher frequency made it quadratic (his own observation: it scales
with the frequency), and each press analyzed a fuller rolling buffer.
(2) The worker gate was >2M samples — the deep ring caps at 1M, so a
rolling run ALWAYS analyzed synchronously ON THE UI THREAD.

Run: python3 tools/mirrors/mirror_r282i.py
"""

import glob
import os
import sys

import numpy as np

PASS = 0
TOTAL = 0
FAILURES = []


def check(name, cond, detail=""):
    global PASS, TOTAL
    TOTAL += 1
    ok = bool(cond)
    if ok:
        PASS += 1
    else:
        FAILURES.append(name)
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name,
                        ("   [%s]" % detail) if detail else ""))


ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def src(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---------------------------------------------------------------------------
# §A the linear-cursor law, numerically: the naive scan (the old law's
#    semantics) vs the monotone cursor, on a mixed-frequency block
# ---------------------------------------------------------------------------
def law_a_cursor():
    N = 60000
    FS = 100000.0
    i = np.arange(N)
    t = i / FS
    f = np.where(i < 20000, 700.0, np.where(i < 45000, 1900.0, 1100.0))
    amp = np.where(i < 45000, 1.0, 0.55)
    x = amp * np.sin(2 * np.pi * f * t) + 0.05 * np.sin(2 * np.pi * 137.0 * t)

    mid = (x.min() + x.max()) / 2.0
    rising = []
    falling = []
    for k in range(1, N):
        if x[k - 1] < mid <= x[k]:
            rising.append(k)
        elif x[k - 1] >= mid > x[k]:
            falling.append(k)
    rising = np.array(rising)
    falling = np.array(falling)

    # the naive scan (the OLD algorithm — the test's oracle)
    duty_naive = []
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        f_first = -1
        for fi in falling:
            if fi > r:
                if fi < rnext:
                    f_first = fi
                break
        duty_naive.append((f_first - r) / (rnext - r) if f_first >= 0 else None)

    # the monotone cursor (the NEW law)
    duty_cursor = []
    fall_cursor = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        while fall_cursor < len(falling) and falling[fall_cursor] <= r:
            fall_cursor += 1
        f_new = falling[fall_cursor] if (fall_cursor < len(falling)
                                         and falling[fall_cursor] < rnext) else -1
        duty_cursor.append((f_new - r) / (rnext - r) if f_new >= 0 else None)

    same = len(duty_naive) == len(duty_cursor)
    if same:
        for a, b in zip(duty_naive, duty_cursor):
            if (a is None) != (b is None) or (a is not None and abs(a - b) > 1e-12):
                same = False
                break
    check("A1 the cursor walk matches the naive scan on EVERY cycle (mixed frequencies)",
          same and len(duty_naive) > 100,
          "cycles=%d" % len(duty_naive))

    # the CH2 class: 20k cycles — the naive scan's INNER ITERATION count vs
    # the cursor's (the number his third press paid), on the fixture's OWN
    # crossing count (~2 x n^2 / 2 vs one pass)
    many = np.sin(2 * np.pi * 5000.0 * np.arange(400000) / 100000.0 + 0.3)
    mid2 = 0.0
    rising2 = [k for k in range(1, len(many)) if many[k - 1] < mid2 <= many[k]]
    n_cycles = len(rising2) - 1
    crossings = 2 * n_cycles
    naive_iters = n_cycles * crossings
    cursor_iters = crossings
    check("A2 the 20k-cycle class: the naive scan pays %.0fM inner iterations, the cursor %d (one pass)"
          % (naive_iters / 1e6, cursor_iters),
          naive_iters > 100e6 and cursor_iters < 60000,
          "naive=%.0fM cursor=%d" % (naive_iters / 1e6, cursor_iters))

    # the fixture's own law: 5 kHz at 100 kS/s = exactly 20 samples/period
    # (the +0.3 phase keeps every crossing off the sine's float-noise
    # zeros — without it the crossings shift by a sample and the row would
    # fail on his bench; python: duty worst 0.05 without, 0.0 with)
    spacings = np.diff(rising2)
    check("A3 the 20k-cycle fixture (phase 0.3): every cycle exactly 20 samples (5 kHz), count ~19998",
          n_cycles >= 19000 and np.all(spacings == 20),
          "cycles=%d spacing_min=%d spacing_max=%d" % (n_cycles, spacings.min(), spacings.max()))


# ---------------------------------------------------------------------------
# §B the marker label ladder — his five-height cycle, numerically
# ---------------------------------------------------------------------------
def law_b_ladder():
    # R282k evolution: the five-height ORDER cycle became the DISTANCE-AWARE
    # lane law (his new order — «خودش تشخیص بده بر حسب اینکه چقدر از هم
    # فاصله دارن» — clustered peaks still collided under the cycle, and a
    # 3.5% pitch vertically overlapped on short charts). The twin walks the
    # C# algorithm: chips claim their estimated pixel spans, each takes the
    # LOWEST lane it does not touch.
    def lane_assign(xs, labels, width=800.0, height=400.0):
        x_min, x_max = min(xs), max(xs)
        if not (x_max > x_min):
            x_min, x_max = x_min - 0.5, x_max + 0.5
        span_inv = 1.0 / (x_max - x_min)
        pitch = 19.0 / height
        max_lane = int((0.45 - 0.02) // pitch)
        left = [ (x - x_min) * span_inv - (len(t) * 6.6 + 12.0) / (2.0 * width) for x, t in zip(xs, labels) ]
        right = [ (x - x_min) * span_inv + (len(t) * 6.6 + 12.0) / (2.0 * width) for x, t in zip(xs, labels) ]
        lane = []
        for i in range(len(xs)):
            chosen = -1
            for l in range(max_lane + 1):
                if all(not (lane[j] == l and left[i] < right[j] and left[j] < right[i]) for j in range(i)):
                    chosen = l
                    break
            if chosen < 0:
                chosen = 0  # the pile-up fallback (least-crowded; density beats geometry)
            lane.append(chosen)
        return lane, pitch, left, right

    # B1: the algorithm's GUARANTEE — every pair of chips that overlaps
    # horizontally sits in DIFFERENT lanes (his «روی همدیگه نیفتن روی پیک
    # قبلی یا بعدی»), and chips far enough apart (beyond one chip width)
    # SHARE lane 0 (no pointless climbing). Measured, not assumed: the
    # first draft of this very check claimed 12 packed markers climb 12
    # distinct lanes — the mirror measured those 137px chips needing 57%
    # of a 400px chart and refused: beyond the 45% budget the pile-up
    # fallback fires BY DESIGN (placing beats falling off the chart).
    def lane_spans(xs, labels, width=800.0, height=400.0):
        lane, pitch, left, right = lane_assign(xs, labels, width, height)
        return lane, pitch, left, right

    labels8 = ["M%d 1.2 kHz -12.3dB" % (i + 1) for i in range(8)]
    xs_cluster = [0.02 * i for i in range(8)]
    lanes_cluster, pitch, left8, right8 = lane_spans(xs_cluster, labels8)
    overlap_pairs_ok = True
    for a in range(8):
        for b in range(a + 1, 8):
            if left8[a] < right8[b] and left8[b] < right8[a] and lanes_cluster[a] == lanes_cluster[b]:
                overlap_pairs_ok = False   # an overlapping pair shares a lane — a real collision
    xs_far = [0.2 * i for i in range(5)]
    lanes_far, _, leftf, rightf = lane_spans(xs_far, ["M%d 1.2 kHz -12.3dB" % (i + 1) for i in range(5)])
    far_really_apart = all(leftf[a] >= rightf[b] or leftf[b] >= rightf[a]
                           for a in range(5) for b in range(a + 1, 5))
    # and the pile-up fallback: 12 chips at ONE x still all place (the
    # 45% budget exhausts, the least-crowded lane takes the rest)
    lanes_pile, _, _, _ = lane_spans([0.5] * 12, ["M%d 1.2 kHz -12.3dB" % (i + 1) for i in range(12)])
    check("B1 the lane law is distance-aware (overlapping pairs never share a lane; far-apart chips share lane 0)",
          overlap_pairs_ok and far_really_apart and set(lanes_far) == {0}
          and all(0 <= l <= int((0.45 - 0.02) // pitch) for l in lanes_pile),
          "cluster=%s far=%s pile12=%s" % (lanes_cluster, lanes_far, lanes_pile))
    # B2: the pixel-exact pitch (a 19px chip on a 400px chart) means NO
    # vertical overlap between adjacent lanes, and the ladder never leaves
    # the top 45% budget (the old 12-marker march ate 40% of the chart).
    check("B2 the lane pitch is pixel-exact and the stack stays in the top 45% band",
          abs(pitch - 19.0 / 400.0) < 1e-12
          and (0.02 + max(lanes_cluster) * pitch) <= 0.451,
          "pitch=%.4f top=%.3f" % (pitch, 0.02 + max(lanes_cluster) * pitch))


# ---------------------------------------------------------------------------
# §C the text pins — where the fixes live
# ---------------------------------------------------------------------------
def law_c_pins():
    dm = src("OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs")
    check("C1 the engine's cursor walk is in (and the per-cycle rescan is out)",
          "int fallCursor = 0;" in dm
          and "while (fallCursor < falling.Count && falling[fallCursor] <= r)" in dm
          and "for (int fi = 0; fi < falling.Count; fi++)" not in dm)

    win = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("C2 EVERY DeepMeasure rides the worker (the 2M gate is gone)",
          "EVERY analysis rides the worker" in win
          and "data.Length > 2000000" not in win)
    check("C3 the firewall offer rides the ENF open failure",
          "UdpInboundAllowed(link.UdpListenPort)" in win
          and "LaunchElevatedRuleAdd(link.UdpListenPort)" in win)

    gate = src("OcsFFT_Solution/src/OcsFFT.App/Services/FirewallGate.cs")
    check("C4 the firewall gate: the unelevated query + the elevated add + the UAC relaunch",
          'Type.GetTypeFromProgID("HNetCfg.FwPolicy2")' in gate
          and 'Type.GetTypeFromProgID("HNetCfg.FWRule")' in gate
          and "public static bool? UdpInboundAllowed(int port)" in gate
          and "public static string TryAddInboundUdpRule(int port)" in gate
          and "public static bool LaunchElevatedRuleAdd(int port)" in gate
          and '"--add-enf-firewall-rule "' in gate
          and "System.Runtime.InteropServices" in gate)

    app = src("OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs")
    check("C5 the elevated helper mode runs before any window exists",
          '"--add-enf-firewall-rule"' in app
          and "TryAddInboundUdpRule(rulePort)" in app)

    taskbar_true = []
    taskbar_false = []
    for f in glob.glob(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/*.xaml")):
        text = open(f, encoding="utf-8-sig").read()
        name = os.path.basename(f)
        if 'ShowInTaskbar="True"' in text:
            taskbar_true.append(name)
        if 'ShowInTaskbar="False"' in text:
            taskbar_false.append(name)
    check("C6 every instrument window is a taskbar citizen (his «برای رسیدن به قبلی‌ها باید کل برنامه رو مینیمایز کنم»)",
          len(taskbar_true) >= 16 and len(taskbar_false) == 0,
          "taskbar=True: %d windows, still False: %s" % (len(taskbar_true), taskbar_false or "none"))

    main = src("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")
    check("C7 the rail dot names its own state (open lights at 0.6, busy at 1.0)",
          "dot.Opacity = busy ? 1.0 : (isOpen ? 0.6 : 0.25);" in main)

    chart = src("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    check("C8 the marker chips ride the distance-aware lane law (the R282k evolution of the five-height cycle)",
          "Y1 = topMargin + lane[i] * lanePitch," in chart
          and "double lanePitch = chipPx / surfaceHeight;" in chart)

    fft = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    check("C9 the peak chips compact (no phantom entries at 0 Hz)",
          "var peakXList = new List<double>(peaks.Length);" in fft
          and "peakXList.Add(hz);" in fft
          and "SetPointMarkers(peakXList.ToArray(), peakLabelList.ToArray())" in fft)
    check("C10 the detrend knob says its number (the measured slope, or an honest 'no trend')",
          '"detrend "' in fft
          and "no measurable trend (" in fft
          and "V/s (Δ " in fft)

    stft = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs")
    stftx = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml")
    check("C11 the STFT parametric knobs arm with their window (like the FFT)",
          "private void UpdateParamKnobArmed()" in stft
          and "KaiserBetaBox.IsEnabled = WindowCombo != null && WindowCombo.SelectedIndex == 6;" in stft
          and "GaussianSigmaBox.IsEnabled = WindowCombo != null && WindowCombo.SelectedIndex == 7;" in stft
          and 'SelectionChanged="OnWindowChanged"' in stftx
          and "private void OnWindowChanged(object sender, SelectionChangedEventArgs e)" in stft)

    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    check("C12 the console rows ride the law (the equivalence oracle + the 20k-cycle class)",
          "R282i the linear-cursor equivalence: the cursor walk matches the naive scan's duty on EVERY cycle" in cases
          and "R282i the CH2 class: ~20k cycles analyze in ONE pass" in cases)


def main():
    print("mirror_r282i — the CH2 hang + the marker ladder + the taskbar + the firewall")
    print()
    law_a_cursor()
    law_b_ladder()
    law_c_pins()
    print()
    print("=" * 64)
    if FAILURES:
        print("RESULT: %d/%d  (FAILURES: %s)" % (PASS, TOTAL, ", ".join(FAILURES)))
        return 1
    print("RESULT: %d/%d" % (PASS, TOTAL))
    return 0


if __name__ == "__main__":
    sys.exit(main())
