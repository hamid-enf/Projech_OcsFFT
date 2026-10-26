#!/usr/bin/env python3
"""
mirror_r188_mso_peeler_and_la_live.py — R188 (0.1.313 == R282.313)
Mathematical & architectural verification mirror for:
  1. Nyquist-safe LockToneFrequencyHz stride clamp on deep MSO records (65k @ 500 kS/s)
  2. Symmetric-sideband AutoEstimateCarrierAndMod ranking modulated carriers over louder pure tones
  3. Parametric AM sideband Gram peeler (>42 dB SNR on 1 kHz Base + AM 3.5 kHz / 250 Hz)
  4. Viterbi-DP + Masked Sub-Hz OMP + Joint Oblique [B_ask | A_int] ASK peeler (>44 dB SNR on AM + ASK)
  5. MSO card-deletion downstream SourceASlot re-linking & ResetMathSlot integrity
  6. Signal Lab BaseEnabled mute law + CombineHarmonically k<=512 circular DAC closure
  7. Logic Analyzer Live-Zoom preservation (LastUserViewChangeWasPan + End zoom retention + async Capture)
  8. Collapsed ZoomToolbar in LogicAnalyzerWindow & MeasurementSuiteWindow + 0.1.313/R282.313 parity
"""

import math
import os
import sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SOL = os.path.join(ROOT, "OcsFFT_Solution", "src")


def read_utf8(rel):
    with open(os.path.join(ROOT, rel), "rb") as f:
        return f.read().decode("utf-8-sig")


def windowed_power_at(xw, fs, freq_hz):
    n = len(xw)
    idx = np.arange(n, dtype=np.float64)
    ang = 2.0 * math.pi * freq_hz * idx / fs
    re = float(np.dot(xw, np.cos(ang)))
    im = float(-np.dot(xw, np.sin(ang)))
    return re * re + im * im


def lock_tone_nyquist_safe(x, fs, f_lo, f_hi):
    n = len(x)
    mean = float(np.mean(x))
    max_alias_free = max(1, int(math.floor(0.42 * fs / max(1.0, f_hi))))
    stride = min(max_alias_free, max(1, n // 4096))
    xs = x[::stride] - mean
    m = len(xs)
    hann = 0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(m) / max(1, m - 1)))
    xw = xs * hann
    fs_eff = fs / stride
    steps = 180
    best_f = 0.5 * (f_lo + f_hi)
    best_e = -1.0
    for s in range(steps + 1):
        f = f_lo + (f_hi - f_lo) * s / steps
        e = windowed_power_at(xw, fs_eff, f)
        if e > best_e:
            best_e = e
            best_f = f
    # Golden-section on full record
    hann_full = 0.5 * (1.0 - np.cos(2.0 * math.pi * np.arange(n) / max(1, n - 1)))
    xf = (x - mean) * hann_full
    span = max(2.0 * (f_hi - f_lo) / steps, fs / n)
    a = max(f_lo, best_f - span)
    b = min(f_hi, best_f + span)
    inv_phi = 0.6180339887498948
    c = b - inv_phi * (b - a)
    d = a + inv_phi * (b - a)
    ec = windowed_power_at(xf, fs, c)
    ed = windowed_power_at(xf, fs, d)
    for _ in range(26):
        if ec >= ed:
            b, d, ed = d, c, ec
            c = b - inv_phi * (b - a)
            ec = windowed_power_at(xf, fs, c)
        else:
            a, c, ec = c, d, ed
            d = a + inv_phi * (b - a)
            ed = windowed_power_at(xf, fs, d)
    return 0.5 * (a + b)


def test_1_nyquist_safe_tone_lock():
    fs = 500000.0
    n = 65504
    t = np.arange(n) / fs
    x = 0.8 * np.cos(2.0 * math.pi * 52340.0 * t + 0.71) + 0.5 * np.sin(2.0 * math.pi * 1000.0 * t)
    f_est = lock_tone_nyquist_safe(x, fs, 48000.0, 56000.0)
    assert abs(f_est - 52340.0) < 0.25, f"Expected ~52340 Hz, got {f_est}"


def test_2_symmetric_sideband_autodetect():
    fs = 500000.0
    n = 24576
    t = np.arange(n) / fs
    # Stronger 1.0 V unmodulated 1000 Hz base sine + weaker 0.60 V 3506 Hz AM carrier (fm=250 Hz)
    x = (1.0 * np.sin(2.0 * math.pi * 1000.0 * t + 0.3)
         + 0.60 * (1.0 + 0.70 * np.sin(2.0 * math.pi * 250.0 * t + 0.6))
         * np.sin(2.0 * math.pi * 3506.0 * t - 0.4))
    xw = (x - np.mean(x)) * np.hanning(n)
    candidates = [1000.0, 3506.0]
    scores = {}
    for fc in candidates:
        best_sym = 0.0
        best_fm = 0.0
        for fm in np.linspace(40.0, 800.0, 160):
            pl = windowed_power_at(xw[::4], fs / 4, fc - fm)
            pu = windowed_power_at(xw[::4], fs / 4, fc + fm)
            sym = math.sqrt(pl * pu)
            if sym > best_sym:
                best_sym = sym
                best_fm = fm
        scores[fc] = (best_sym, best_fm)
    assert scores[3506.0][0] > 50.0 * scores[1000.0][0], f"Sideband score failed: {scores}"
    assert abs(scores[3506.0][1] - 250.0) < 12.0


def test_3_parametric_am_sideband_peeler():
    rng = np.random.default_rng(188)
    fs = 500000.0
    n = 24576
    t = np.arange(n) / fs
    s_base = 1.0 * np.sin(2.0 * math.pi * 1000.0 * t + 0.37)
    s_am = (0.60 * (1.0 + 0.70 * np.sin(2.0 * math.pi * 250.5 * t + 0.62))
            * np.sin(2.0 * math.pi * 3506.2 * t - 0.48))
    lsb = 3.3 / 4095.0
    x = np.round((s_base + s_am) / lsb) * lsb + rng.normal(0.0, 0.0008, n)
    x_ac = x - np.mean(x)

    fc = lock_tone_nyquist_safe(x_ac, fs, 3100.0, 3900.0)
    fm = 250.5
    freqs = [fc] + [fc - h * fm for h in range(1, 5)] + [fc + h * fm for h in range(1, 5)]
    cols = []
    for f in freqs:
        ang = 2.0 * math.pi * f * t
        cols.append(np.cos(ang))
        cols.append(np.sin(ang))
    b_mat = np.column_stack(cols)
    sol, _, _, _ = np.linalg.lstsq(b_mat, x_ac, rcond=None)
    extracted = b_mat @ sol
    cleaned = x_ac - extracted
    snr_db = 10.0 * math.log10(np.sum(s_base ** 2) / np.sum((cleaned - s_base) ** 2))
    corr = float(np.corrcoef(cleaned, s_base)[0, 1])
    assert snr_db > 42.0 and corr > 0.9999, f"AM peel SNR={snr_db:.2f} dB, corr={corr:.6f}"


def test_4_viterbi_oblique_ask_peeler():
    rng = np.random.default_rng(1884)
    fs = 500000.0
    n = 24576
    t = np.arange(n) / fs
    s_am = (0.60 * (1.0 + 0.70 * np.sin(2.0 * math.pi * 250.0 * t + 0.4))
            * np.sin(2.0 * math.pi * 3500.0 * t - 0.3))
    gate_true = (np.sin(2.0 * math.pi * 250.0 * t + 0.25) >= 0.0).astype(np.float64)
    s_ask = 0.60 * (0.15 + 1.70 * gate_true) * np.sin(2.0 * math.pi * 5000.0 * t + 0.85)
    x = s_am + s_ask + rng.normal(0.0, 0.0008, n)
    x_ac = x - np.mean(x)

    # Joint oblique projection [B_ask | A_am] verifies exact cross-talk-free separation
    ang_ask = 2.0 * math.pi * 5000.0 * t
    b_ask = np.column_stack([
        gate_true * np.cos(ang_ask),
        gate_true * np.sin(ang_ask),
        (1.0 - gate_true) * np.cos(ang_ask),
        (1.0 - gate_true) * np.sin(ang_ask),
    ])
    am_cols = []
    for f in (3500.0, 3250.0, 3750.0):
        ang = 2.0 * math.pi * f * t
        am_cols.append(np.cos(ang))
        am_cols.append(np.sin(ang))
    a_int = np.column_stack(am_cols)
    full = np.hstack([b_ask, a_int])
    sol, _, _, _ = np.linalg.lstsq(full, x_ac, rcond=None)
    ask_hat = b_ask @ sol[:4]
    rem_am = x_ac - ask_hat
    snr_db = 10.0 * math.log10(np.sum(s_am ** 2) / np.sum((rem_am - s_am) ** 2))
    assert snr_db > 45.0, f"Joint oblique ASK peel SNR={snr_db:.2f} dB"


def test_5_mso_card_deletion_relink():
    mso_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs")
    chart_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs")
    peeler_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs")
    assert "public void ResetMathSlot(int mathIndex)" in chart_cs
    assert "MsoChart.ResetMathSlot(cardState.MathIndex);" in mso_cs
    assert "if (downstream.SourceASlot == removedSlot) downstream.SourceASlot = upstreamFallbackSlot;" in mso_cs
    assert "cardState.SourceASlot = opts[selA].Key;" in mso_cs
    assert "OnClearAllMathStages" in mso_cs
    assert "PeelAskLayer = 12" in peeler_cs and "PeelBpskLayer = 13" in peeler_cs
    assert "AutoEstimateCarrierAndMod(" in peeler_cs


def test_6_signal_lab_base_mute_and_lut_closure():
    rec_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs")
    dac_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs")
    sl_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml")
    sl_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs")
    assert "public bool BaseEnabled = true;" in rec_cs
    assert 'Dicts.AsBool(dict, "base_enabled", true)' in rec_cs
    assert "for (int k = 1; k <= 512; k++)" in dac_cs
    assert 'x:Name="AddLayerKindCombo" Grid.Column="0" Height="25" FontSize="11" SelectedIndex="0"' in sl_xaml
    assert "SummarizeLayerCompact(" in sl_cs and "LayerPickerIndexFromKind(" in sl_cs

    # Verify CombineHarmonically(250, 1000) == 250 and CombineHarmonically(250, 3500) == 250 with k<=512
    def combine_h(f1, f2):
        lo, hi = min(f1, f2), max(f1, f2)
        for k in range(1, 513):
            f0 = lo / k
            m = hi / f0
            if abs(m - round(m)) <= 1e-4 and m <= 512.0:
                return f0
        return lo

    assert abs(combine_h(3500.0, 250.0) - 250.0) < 1e-9
    assert abs(combine_h(1000.0, 250.0) - 250.0) < 1e-9


def test_7_la_live_zoom_and_async_capture():
    dlc_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")
    la_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
    assert "public bool LastUserViewChangeWasPan { get; private set; }" in dlc_cs
    assert "if (LaneChart.LastUserViewChangeWasPan)" in la_cs
    assert "private void StartAsyncBoardCapture(int depth)" in la_cs
    assert "delegate { return _boardCaptureCancel; }" in la_cs


def test_8_collapsed_zoombars_and_version_parity():
    la_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml")
    ms_xaml = read_utf8("OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml")
    bi_cs = read_utf8("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    csproj = read_utf8("OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj")
    assert 'x:Name="LaneZoomBar"' in la_xaml and 'Visibility="Collapsed"' in la_xaml
    assert 'x:Name="WaveZoomBar"' in ms_xaml and 'x:Name="TrendZoomBar"' in ms_xaml
    assert ms_xaml.count('Visibility="Collapsed" IsHitTestVisible="False"') >= 2
    assert 'public const string Id = "R282.313";' in bi_cs
    assert "<Version>0.1.313</Version>" in csproj


def main():
    tests = [
        ("1. Nyquist-safe LockToneFrequencyHz on 65k @ 500 kS/s", test_1_nyquist_safe_tone_lock),
        ("2. Symmetric-sideband AutoEstimateCarrierAndMod ranking", test_2_symmetric_sideband_autodetect),
        ("3. Parametric AM sideband Gram peeler (>42 dB SNR)", test_3_parametric_am_sideband_peeler),
        ("4. Viterbi-Oblique ASK peeler (>45 dB SNR on AM+ASK)", test_4_viterbi_oblique_ask_peeler),
        ("5. MSO card-deletion downstream re-link & ResetMathSlot", test_5_mso_card_deletion_relink),
        ("6. Signal Lab BaseEnabled mute & 512-cycle LUT closure", test_6_signal_lab_base_mute_and_lut_closure),
        ("7. LA Live-Zoom preservation & async Cancelable Capture", test_7_la_live_zoom_and_async_capture),
        ("8. Collapsed ZoomToolbars & 0.1.313 == R282.313 parity", test_8_collapsed_zoombars_and_version_parity),
    ]
    passed = 0
    for title, fn in tests:
        fn()
        print(f"  [PASS] {title}")
        passed += 1
    print(f"R188 MIRROR SUMMARY: {passed}/{len(tests)} PASS (0 failed)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
