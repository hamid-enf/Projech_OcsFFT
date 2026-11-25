#!/usr/bin/env python3
"""R185 verification mirror (0.1.308 == R282.308):
1. Shared TIM6_TRGO 3-ADC synchronous pacing (0x52) + Expert Independent mode + TIM8/TIM3 ownership check.
2. Circular-DMA gapless Logic Analyzer live streaming (0x21 / 0x22) + DigitalLaneChart single-pass viewport emit & 6-point vertical discontinuity ticks.
3. MsoSignalPeeler mathematical mirror: 3-stage AM + FM + BPSK composite peeling & Costas bit recovery + multi-harmonic LS tone cancellation.
4. Calibrated LCR Impedance divider complex transfer equation Z_dut = R_ref * H / (1 - H).
5. Dual-Dirac 2nd/4th central moment separation (RJ, DJ, TJ @ BER 1e-12).
6. R184/R185 Hardware Calibration live DAC re-push & PA4 loopback helpers.
7. Instrument window wiring across Oscilloscope, LogicAnalyzer, MixedSignal, EyeJitter, FraAnalyzer, and ImpedanceAnalyzer.
8. BuildInfo / App.csproj version carrier parity >= 0.1.308.
"""

import math
import os
import sys
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOL = os.path.join(ROOT, "OcsFFT_Solution", "src")


def read_utf8(path):
    with open(path, "rb") as f:
        raw = f.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    return raw.decode("utf-8")


def test_1_firmware_shared_tim6_and_la_stream():
    enf_h = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf.h"))
    enf_logic = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_logic.c"))
    enf_ctl = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_ctl.c"))
    enf_port = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c"))
    assert "ENF_CMD_LOGIC_STREAM_ARM" in enf_h
    assert "ENF_CMD_LOGIC_STREAM_READ" in enf_h
    assert "ENF_TAG_ADC_PACING" in enf_h and "0x52" in enf_h
    assert "ENF_LogicStreamArm(" in enf_logic and "ENF_CMD_LOGIC_STREAM_READ" in enf_ctl
    assert "ADC_EXTERNALTRIG_T6_TRGO" in enf_port
    assert "ENF_STM32_AdcOwnsAuxTimers(" in enf_port
    assert "DMA_CIRCULAR" in enf_port


def test_2_transport_and_charting_gapless():
    proto = read_utf8(os.path.join(SOL, "OcsFFT.Transport", "EnfProtocol.cs"))
    logic_dev = read_utf8(os.path.join(SOL, "OcsFFT.Transport", "EnfDevice.Logic.cs"))
    lane_chart = read_utf8(os.path.join(SOL, "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs"))
    hm_chart = read_utf8(os.path.join(SOL, "OcsFFT.Charting", "Views", "SimpleHeatmapChart.xaml.cs"))
    la_win = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs"))

    assert "CmdLogicStreamArm = 0x21" in proto
    assert "CmdLogicStreamRead = 0x22" in proto
    assert "TagAdcPacing = 0x52" in proto
    assert "TryArmLogicStream(" in logic_dev and "ReadLogicStreamSlice(" in logic_dev
    assert "PrepareLiveViewport(" in lane_chart and "_liveViewportJustFlushed" in lane_chart
    assert "EnableInteractiveNavigation(" in hm_chart and "FitToHome(" in hm_chart
    assert "TryArmLogicStream(" in la_win and "ReadLogicStreamSlice(" in la_win
    assert "_liveStreamGapless" in la_win


def _lock_carrier_freq(x, fs, f_nom, tol_pct=8.0):
    n = len(x)
    t = np.arange(n, dtype=np.float64) / fs
    f_lo = max(10.0, f_nom * (1.0 - tol_pct / 100.0))
    f_hi = min(0.45 * fs, f_nom * (1.0 + tol_pct / 100.0))
    grid = np.linspace(f_lo, f_hi, 81)
    best_f = f_nom
    best_p = -1.0
    for f in grid:
        w = 2.0 * math.pi * f * t
        c = np.dot(x, np.cos(w))
        s = np.dot(x, np.sin(w))
        p = c * c + s * s
        if p > best_p:
            best_p = p
            best_f = f
    # golden refine
    a, b = max(f_lo, best_f - (f_hi - f_lo) / 20.0), min(f_hi, best_f + (f_hi - f_lo) / 20.0)
    gr = (math.sqrt(5.0) - 1.0) / 2.0
    for _ in range(22):
        f1 = b - gr * (b - a)
        f2 = a + gr * (b - a)
        p1 = np.dot(x, np.cos(2 * math.pi * f1 * t)) ** 2 + np.dot(x, np.sin(2 * math.pi * f1 * t)) ** 2
        p2 = np.dot(x, np.cos(2 * math.pi * f2 * t)) ** 2 + np.dot(x, np.sin(2 * math.pi * f2 * t)) ** 2
        if p1 > p2:
            b = f2
        else:
            a = f1
    return 0.5 * (a + b)


def _sinc_lpf_zero_phase(x, fs, fc):
    X = np.fft.rfft(x)
    freqs = np.fft.rfftfreq(len(x), d=1.0 / fs)
    H = 1.0 / (1.0 + (freqs / max(1.0, fc)) ** 8)
    return np.fft.irfft(X * H, n=len(x))


def test_3_peeler_am_fm_bpsk_composite_math():
    fs = 200000.0
    n = 16000
    t = np.arange(n, dtype=np.float64) / fs
    bits = np.array([1, 0, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0, 0, 1, 0, 1], dtype=np.int32)
    spb = int(fs / 1000.0)
    bit_idx = (np.arange(n) // spb) % len(bits)
    nrz = np.where(bits[bit_idx] > 0, 1.0, -1.0)

    # Layer 1: AM at 28,350 Hz, +41 deg
    phi_am = math.radians(41.0)
    am_layer = 0.85 * (1.0 + 0.55 * np.sin(2.0 * math.pi * 700.0 * t + 0.3)) * np.cos(2.0 * math.pi * 28350.0 * t + phi_am)
    # Layer 2: FM at 52,000 Hz, -63 deg
    phi_fm = math.radians(-63.0)
    fm_layer = 0.70 * np.cos(2.0 * math.pi * 52000.0 * t - (2600.0 / 900.0) * np.cos(2.0 * math.pi * 900.0 * t) + phi_fm)
    # Layer 3: BPSK at 12,120 Hz, +28 deg
    phi_bpsk = math.radians(28.0)
    bpsk_layer = 0.55 * nrz * np.cos(2.0 * math.pi * 12120.0 * t + phi_bpsk)

    comp = am_layer + fm_layer + bpsk_layer

    # Stage 1: Peel AM from approximate 28 kHz
    f_am_lock = _lock_carrier_freq(comp, fs, 28000.0, 8.0)
    assert abs(f_am_lock - 28350.0) < 5.0, f"AM lock {f_am_lock}"
    i_am = 2.0 * _sinc_lpf_zero_phase(comp * np.cos(2.0 * math.pi * f_am_lock * t), fs, 2000.0)
    q_am = -2.0 * _sinc_lpf_zero_phase(comp * np.sin(2.0 * math.pi * f_am_lock * t), fs, 2000.0)
    am_est = i_am * np.cos(2.0 * math.pi * f_am_lock * t) - q_am * np.sin(2.0 * math.pi * f_am_lock * t)
    res1 = comp - am_est

    # Stage 2: Peel FM around 52 kHz
    i_fm = 2.0 * _sinc_lpf_zero_phase(res1 * np.cos(2.0 * math.pi * 52000.0 * t), fs, 5500.0)
    q_fm = -2.0 * _sinc_lpf_zero_phase(res1 * np.sin(2.0 * math.pi * 52000.0 * t), fs, 5500.0)
    fm_est = i_fm * np.cos(2.0 * math.pi * 52000.0 * t) - q_fm * np.sin(2.0 * math.pi * 52000.0 * t)
    res2 = res1 - fm_est

    err_rms = math.sqrt(np.mean((res2[400:-400] - bpsk_layer[400:-400]) ** 2))
    bpsk_rms = math.sqrt(np.mean(bpsk_layer[400:-400] ** 2))
    assert err_rms < 0.12 * bpsk_rms, f"Residual BPSK error too high: {err_rms} vs {bpsk_rms}"

    # Stage 3: Costas squared-carrier lock at ~12 kHz
    f2_lock = _lock_carrier_freq(res2 * res2 - np.mean(res2 * res2), fs, 24000.0, 8.0)
    f_bpsk_lock = 0.5 * f2_lock
    assert abs(f_bpsk_lock - 12120.0) < 5.0, f"BPSK lock {f_bpsk_lock}"
    i_b = 2.0 * _sinc_lpf_zero_phase(res2 * np.cos(2.0 * math.pi * f_bpsk_lock * t), fs, 2500.0)
    q_b = -2.0 * _sinc_lpf_zero_phase(res2 * np.sin(2.0 * math.pi * f_bpsk_lock * t), fs, 2500.0)
    theta = 0.5 * math.atan2(np.mean(2.0 * i_b * q_b), np.mean(i_b * i_b - q_b * q_b))
    baseband = i_b * math.cos(theta) + q_b * math.sin(theta)
    rec_bits = np.array([1 if np.mean(baseband[k * spb + 30:(k + 1) * spb - 30]) >= 0 else 0 for k in range(16)])
    match_direct = np.sum(rec_bits == bits)
    match_inv = np.sum((1 - rec_bits) == bits)
    assert max(match_direct, match_inv) == 16, f"Decoded bits mismatch: {rec_bits} vs {bits}"


def test_4_harmonic_ls_cancellation():
    fs = 200000.0
    n = 4000
    t = np.arange(n, dtype=np.float64) / fs
    f0 = 5040.0
    sig = (1.2 * np.cos(2 * math.pi * f0 * t + 0.77)
           + 0.5 * np.cos(4 * math.pi * f0 * t - 1.15)
           + 0.25 * np.cos(6 * math.pi * f0 * t + 2.10))
    cols = []
    for h in (1, 2, 3):
        cols.append(np.cos(2 * math.pi * h * f0 * t))
        cols.append(np.sin(2 * math.pi * h * f0 * t))
    A = np.column_stack(cols)
    w, _, _, _ = np.linalg.lstsq(A, sig, rcond=None)
    res = sig - A @ w
    supp_db = 20.0 * math.log10(np.sqrt(np.mean(sig ** 2)) / max(1e-15, np.sqrt(np.mean(res ** 2))))
    assert supp_db > 100.0, f"Expected >100 dB LS cancellation, got {supp_db}"


def test_5_lcr_divider_impedance_law():
    r_ref = 100.0
    f0 = 1.0 / (2.0 * math.pi * math.sqrt(1e-3 * 1e-6))
    for f, z_true in [
        (1000.0, 100.0 + 0j),
        (1000.0, 0.0 - 1j / (2.0 * math.pi * 1000.0 * 1e-6)),
        (4000.0, 0.0 + 1j * (2.0 * math.pi * 4000.0 * 1e-3)),
        (f0, 10.0 + 0j),
    ]:
        H = z_true / (r_ref + z_true)
        hr, hi = H.real, H.imag
        den = (1.0 - hr) ** 2 + hi ** 2
        h2 = hr * hr + hi * hi
        z_rec = complex(r_ref * (hr - h2) / den, r_ref * hi / den)
        assert abs(z_rec - z_true) < 1e-9, f"Z mismatch: {z_rec} vs {z_true}"


def test_6_dual_dirac_moments():
    rng = np.random.default_rng(185)
    sigma_true = 15e-12
    delta_true = 40e-12  # DJ_pp = 80 ps
    n = 40000
    signs = np.where(rng.integers(0, 2, size=n) == 0, -1.0, 1.0)
    tie = signs * delta_true + rng.normal(0.0, sigma_true, size=n)
    d = tie - np.mean(tie)
    m2 = np.mean(d ** 2)
    m4 = np.mean(d ** 4)
    delta4 = max(0.0, 0.5 * (3.0 * m2 * m2 - m4))
    delta_est = delta4 ** 0.25
    dj_pp = 2.0 * delta_est
    rj_rms = math.sqrt(max(0.0, m2 - delta_est ** 2))
    tj_12 = dj_pp + 14.069 * rj_rms
    assert abs(dj_pp - 80e-12) < 4e-12, f"DJ_pp={dj_pp}"
    assert abs(rj_rms - 15e-12) < 2e-12, f"RJ_rms={rj_rms}"
    assert tj_12 > dj_pp + 10.0 * rj_rms


def test_7_instrument_windows_wired():
    osc = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs"))
    mso = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "MixedSignalWindow.xaml.cs"))
    eye = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "EyeJitterWindow.xaml.cs"))
    fra = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "FraAnalyzerWindow.xaml.cs"))
    imp = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "ImpedanceAnalyzerWindow.xaml.cs"))

    assert "ReapplyActiveDacTrims(" in osc and "SetIndependentAdcTimers(" in osc
    assert "MsoSignalPeeler.Process(" in mso and "OnLoadPeelerCompositeDemo(" in mso
    assert "JitterClockRecovery.RecoverBitRateHz(" in eye and "DecomposeDualDirac(" in eye
    assert "HardwareSweepRunner.RunCalibratedSweep(" in fra
    assert "HardwareSweepRunner.RunCalibratedSweep(" in imp and "DividerTransferToImpedance(" in imp


def test_8_version_carrier_parity():
    import re
    bi = read_utf8(os.path.join(SOL, "OcsFFT.Core", "BuildInfo.cs"))
    csproj = read_utf8(os.path.join(SOL, "OcsFFT.App", "OcsFFT.App.csproj"))
    m_id = re.search(r'public const string Id = "R282\.(\d+)";', bi)
    m_ver = re.search(r"<Version>0\.1\.(\d+)</Version>", csproj)
    assert m_id and m_ver, "missing BuildInfo.Id or App.csproj Version"
    assert int(m_id.group(1)) == int(m_ver.group(1)) and int(m_ver.group(1)) >= 308


def main():
    tests = [
        test_1_firmware_shared_tim6_and_la_stream,
        test_2_transport_and_charting_gapless,
        test_3_peeler_am_fm_bpsk_composite_math,
        test_4_harmonic_ls_cancellation,
        test_5_lcr_divider_impedance_law,
        test_6_dual_dirac_moments,
        test_7_instrument_windows_wired,
        test_8_version_carrier_parity,
    ]
    passed = 0
    for fn in tests:
        fn()
        passed += 1
    print(f"R185 MIRROR: {passed}/{len(tests)} PASS")


if __name__ == "__main__":
    main()
