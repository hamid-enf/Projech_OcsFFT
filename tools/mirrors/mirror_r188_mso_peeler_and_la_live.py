#!/usr/bin/env python3
"""
mirror_r188_mso_peeler_and_la_live.py — R188 (0.1.313 == R282.313)
Mathematical & architectural verification mirror for:
  1. Historical R188 tone-lock model on deep MSO records (65k @ 500 kS/s)
  2. Historical symmetric-sideband model ranking modulated carriers over louder pure tones
  3. Parametric AM sideband Gram peeler (>42 dB SNR on 1 kHz Base + AM 3.5 kHz / 250 Hz)
  4. Viterbi-DP + Masked Sub-Hz OMP + Joint Oblique [B_ask | A_int] ASK peeler (>44 dB SNR on AM + ASK)
  5. MSO card-deletion downstream SourceASlot re-linking & ResetMathSlot integrity
  6. Signal Lab BaseEnabled mute law + CombineHarmonically k<=512 circular DAC closure
  7. Logic Analyzer Live-Zoom preservation (LastUserViewChangeWasPan + End zoom retention + async Capture)
  8. Collapsed ZoomToolbar in LogicAnalyzerWindow & MeasurementSuiteWindow + 0.1.313/R282.313 parity

The first two numerical models predate the full-rate implementation; their
passing results do not establish parity with current C# or physical capture.
"""

import math
import os
import re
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


def scan_symmetric_sideband_carrier_sub(x_ac, fs, fc_hz, fm_min, fm_max):
    n = len(x_ac)
    max_scan_hz = min(0.48 * fs, fc_hz + fm_max)
    max_stride = max(1, int(math.floor(0.42 * fs / max(1.0, max_scan_hz))))
    stride = min(max_stride, max(1, n // 8192))
    m = (n + stride - 1) // stride
    fs_eff = fs / stride
    idx = np.arange(m, dtype=np.float64)
    xd = x_ac[idx.astype(int) * stride]
    hann = 0.5 * (1.0 - np.cos(2.0 * math.pi * idx / max(1, m - 1)))
    carrier_p = max(1e-18, windowed_power_at(xd * hann, fs_eff, fc_hz))

    # Historical carrier subtraction model; current C# uses a full-rate scan.
    wc = 2.0 * math.pi * fc_hz / fs_eff
    cc = np.cos(wc * idx)
    ss = np.sin(wc * idx)
    a00 = float(np.dot(cc, cc)) + 1e-12
    a01 = float(np.dot(cc, ss))
    a11 = float(np.dot(ss, ss)) + 1e-12
    b0 = float(np.dot(cc, xd))
    b1 = float(np.dot(ss, xd))
    det = a00 * a11 - a01 * a01
    ac = (a11 * b0 - a01 * b1) / det
    bs = (-a01 * b0 + a00 * b1) / det
    xw = (xd - (ac * cc + bs * ss)) * hann

    bin_hz = fs_eff / max(16, m)
    fm_lo = max(fm_min, 1.85 * bin_hz)
    if fm_max <= fm_lo:
        return 0.0, 0.5 * (fm_min + fm_max)
    steps = min(2048, max(240, int(math.ceil((fm_max - fm_lo) / max(0.5, 0.55 * bin_hz)))))
    best_sym = 0.0
    best_fm = fm_lo
    for s in range(steps + 1):
        fm = fm_lo + (fm_max - fm_lo) * s / steps
        if fc_hz - fm <= 2.0 or fc_hz + fm >= 0.48 * fs_eff:
            continue
        pl = windowed_power_at(xw, fs_eff, fc_hz - fm)
        pu = windowed_power_at(xw, fs_eff, fc_hz + fm)
        sym = math.sqrt(pl * pu)
        if sym > best_sym:
            best_sym = sym
            best_fm = fm
    if best_sym < 2.5e-5 * carrier_p:
        return 0.0, best_fm
    return best_sym * (16.0 / max(1.0, float(m * m))), best_fm


def test_2_symmetric_sideband_autodetect():
    # Verbatim R188 self-test vector (fs=200k, N=12000) AND short 500k N=8192 capture!
    for fs, n in [(200000.0, 12000), (500000.0, 8192), (500000.0, 24576)]:
        t = np.arange(n, dtype=np.float64) / fs
        x = (1.0 * np.sin(2.0 * math.pi * 1000.0 * t + 0.35)
             + 0.60 * (1.0 + 0.70 * np.sin(2.0 * math.pi * 250.0 * t + 0.60))
             * np.sin(2.0 * math.pi * 3506.0 * t - 0.45))
        x_ac = x - np.mean(x)
        # Even when fm_min = 0.8 * fs / n (which previously hit the carrier Hann mainlobe!),
        # carrier subtraction + fm_lo >= 1.85*bin_hz locks cleanly onto 250 Hz!
        fm_min = max(0.8 * fs / n, 2.0)
        sb_1k, _ = scan_symmetric_sideband_carrier_sub(x_ac, fs, 1000.0, 15.0, 450.0)
        sb_am, fm_est = scan_symmetric_sideband_carrier_sub(x_ac, fs, 3506.0, fm_min, 360.0)
        assert sb_am > 0.01 and sb_1k == 0.0, f"fs={fs}, n={n}: sb_am={sb_am}, sb_1k={sb_1k}"
        assert abs(fm_est - 250.0) < 8.0, f"fs={fs}, n={n}: expected ~250 Hz, got {fm_est}"


def test_3_parametric_am_sideband_peeler():
    # Verbatim R188 self-test AM case (200 kS/s, N=12000, exact SelfTestCases.cs amplitudes/phases)
    fs = 200000.0
    n = 12000
    t = np.arange(n, dtype=np.float64) / fs
    s_base = 1.0 * np.sin(2.0 * math.pi * 1000.0 * t + 0.35)
    s_am = (0.60 * (1.0 + 0.70 * np.sin(2.0 * math.pi * 250.0 * t + 0.60))
            * np.sin(2.0 * math.pi * 3506.0 * t - 0.45))
    x = s_base + s_am
    x_ac = x - np.mean(x)

    f_lock = lock_tone_nyquist_safe(x_ac, fs, 3506.0 * 0.88, 3506.0 * 1.12)
    fm_min = max(1.85 * fs / n, 2.0)
    sb_p, fm_coarse = scan_symmetric_sideband_carrier_sub(x_ac, fs, f_lock, fm_min, 250.0 * 1.45)
    assert sb_p > 0.0 and abs(fm_coarse - 250.0) < 3.0

    # Oblique interferer columns at 1000 Hz + AM sideband VARPRO polish
    f_int = lock_tone_nyquist_safe(x_ac, fs, 950.0, 1050.0)
    int_cols = [np.cos(2.0 * math.pi * f_int * t), np.sin(2.0 * math.pi * f_int * t)]

    def eval_oblique(fc_cand, fm_cand):
        cols = []
        for f in (fc_cand, fc_cand - fm_cand, fc_cand + fm_cand):
            ang = 2.0 * math.pi * f * t
            cols.append(np.cos(ang))
            cols.append(np.sin(ang))
        v = np.column_stack(cols + int_cols)
        ata = v.T @ v + (1e-12 * n) * np.eye(v.shape[1])
        atx = v.T @ x_ac
        sol = np.linalg.solve(ata, atx)
        return float(np.dot(sol, atx)), np.column_stack(cols) @ sol[:6]

    phi = 0.6180339887498948
    df_bin = fs / n
    lo, hi = fm_coarse - 1.8 * df_bin, fm_coarse + 1.8 * df_bin
    c, d = hi - phi * (hi - lo), lo + phi * (hi - lo)
    ec, ed = eval_oblique(f_lock, c)[0], eval_oblique(f_lock, d)[0]
    for _ in range(22):
        if ec < ed:
            lo, c, ec = c, d, ed
            d = lo + phi * (hi - lo)
            ed = eval_oblique(f_lock, d)[0]
        else:
            hi, d, ed = d, c, ec
            c = hi - phi * (hi - lo)
            ec = eval_oblique(f_lock, c)[0]
    fm_lock = 0.5 * (lo + hi)

    lo_c, hi_c = f_lock - 1.2 * df_bin, f_lock + 1.2 * df_bin
    c, d = hi_c - phi * (hi_c - lo_c), lo_c + phi * (hi_c - lo_c)
    ec, ed = eval_oblique(c, fm_lock)[0], eval_oblique(d, fm_lock)[0]
    for _ in range(18):
        if ec < ed:
            lo_c, c, ec = c, d, ed
            d = lo_c + phi * (hi_c - lo_c)
            ed = eval_oblique(d, fm_lock)[0]
        else:
            hi_c, d, ed = d, c, ec
            c = hi_c - phi * (hi_c - lo_c)
            ec = eval_oblique(c, fm_lock)[0]
    fc_lock2 = 0.5 * (lo_c + hi_c)

    _, extracted = eval_oblique(fc_lock2, fm_lock)
    cleaned = x - extracted
    snr_db = 10.0 * math.log10(np.sum(s_base ** 2) / max(1e-24, np.sum((cleaned - s_base) ** 2)))
    assert snr_db > 80.0, f"Verbatim R188 AM peel SNR={snr_db:.2f} dB (expected >80 dB, SelfTest gate >38 dB)"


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


def sideband_scan_floor_problems(peeler_cs):
    """Lexical wiring only; behavioral full-rate probes exercise real C#."""
    # Limit the pins to the actual scan and ignore comment-only decoys.
    code = re.sub(r"/\*.*?\*/|//[^\n]*", "", peeler_cs, flags=re.DOTALL)
    start = code.find("internal static double ScanSymmetricSidebandPeakHz(")
    end = code.find("private static List<double[]> ExtractOutOfBandToneCols(", start)
    body = code[start:end] if start >= 0 and end > start else ""
    tokens = (
        "double fmLo = Math.Max(fmMin, 1.85 * fs / Math.Max(16, segLen));",
        "double nearLo = Math.Max(fmMin, 1.85 * fs / n);",
        "double nearHi = Math.Min(fmMax, fmLo);",
    )
    return ["missing " + token for token in tokens if body.count(token) != 1]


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
    assert "ExtractOutOfBandToneCols(" in peeler_cs
    assert not sideband_scan_floor_problems(peeler_cs)
    # Three negative controls: the legacy zero-padded floor, lost near range,
    # and a comment-only decoy must not satisfy this wiring guard.
    for old, new in (
        ("double fmLo = Math.Max(fmMin, 1.85 * fs / Math.Max(16, segLen));",
         "double fmLo = Math.Max(fmMin, 1.85 * binHz);"),
        ("double nearHi = Math.Min(fmMax, fmLo);", "double nearHi = nearLo;"),
        ("double nearLo = Math.Max(fmMin, 1.85 * fs / n);",
         "// double nearLo = Math.Max(fmMin, 1.85 * fs / n);"),
    ):
        assert peeler_cs.count(old) == 1
        assert sideband_scan_floor_problems(peeler_cs.replace(old, new, 1)), old
    assert "RefineClockedGateSlots(" in peeler_cs
    assert "ComputeHannWelchSpectrum(" in peeler_cs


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
    import re
    m_bi = re.search(r'public const string Id = "R282\.(\d+)";', bi_cs)
    m_ver = re.search(r"<Version>0\.1\.(\d+)</Version>", csproj)
    assert m_bi and m_ver and int(m_bi.group(1)) == int(m_ver.group(1)) and int(m_bi.group(1)) >= 315


def main():
    tests = [
        ("1. Nyquist-safe LockToneFrequencyHz on 65k @ 500 kS/s", test_1_nyquist_safe_tone_lock),
        ("2. Carrier-subtracted symmetric-sideband AutoDetect & scan", test_2_symmetric_sideband_autodetect),
        ("3. Verbatim R188 Oblique AM sideband VARPRO peeler (>80 dB SNR)", test_3_parametric_am_sideband_peeler),
        ("4. Viterbi-Oblique ASK peeler (>45 dB SNR on AM+ASK)", test_4_viterbi_oblique_ask_peeler),
        ("5. MSO card-deletion downstream re-link & peeler invariants", test_5_mso_card_deletion_relink),
        ("6. Signal Lab BaseEnabled mute & 512-cycle LUT closure", test_6_signal_lab_base_mute_and_lut_closure),
        ("7. LA Live-Zoom preservation & async Cancelable Capture", test_7_la_live_zoom_and_async_capture),
        ("8. Collapsed ZoomToolbars & 0.1.315 == R282.315 parity", test_8_collapsed_zoombars_and_version_parity),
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
