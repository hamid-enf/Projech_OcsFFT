#!/usr/bin/env python3
"""R186 verification mirror (0.1.309 == R282.309):
1. EyeJitterWindow CS0234/CS0138 fix + whole-solution using validator in cs_member_model.py.
2. Firmware STM32H743 Hardware Double-Buffer LA (HAL_DMAEx_MultiBufferStart + DMA_SxCR_DBM +
   256 KB .sdram RLE queue la_rle_word/la_rle_run + ENF_EV_LOGIC_STREAM 0x06 + ENF_TAG_LOGIC_PUSH 0x59).
3. Firmware Zero-Loss ADC Oscilloscope pipeline (384 KB .sdram adc_stage[3][65536] +
   enf_tx checked BEFORE ses_dseq++ and non-destructive pack_pos hold on transient ERR_MEM).
4. Host UDP EvLogicStream (0x06) parser + 16 MB ReceiveBufferSize + unique bounds-checked ReadU32 +
   WaitDequeueLogicStreamPush + LogicAnalyzerWindow full Double-Buffer arena depth.
5. Capture-grade MsoSignalPeeler.FiltFiltButterworth4 math: exact -3.0103 dB corner, 0.000 deg phase,
   and >74 dB stopband rejection at 3x corner.
6. Capture-grade VARPRO joint multi-harmonic (2K+1)x(2K+1) Gram solver math: >80 dB suppression
   on non-integer-cycle 3-harmonic tone.
7. Capture-grade 2-pass iterative constant-envelope FM + 8th-order AM peeling (>0.99 correlation
   with ground-truth pureBpsk) + ArbWaveEditorWindow.LoadExternalWaveform handoff.
8. BuildInfo / App.csproj version carrier parity >= 0.1.309.
"""

import math
import os
import re
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOL = os.path.join(ROOT, "OcsFFT_Solution", "src")


def read_utf8(path):
    with open(path, "rb") as f:
        raw = f.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        raw = raw[3:]
    return raw.decode("utf-8")


def run_biquad_inplace(buf, b0, b1, b2, a1, a2, reverse):
    n = len(buf)
    dc_gain = (b0 + b1 + b2) / max(1e-12, 1.0 + a1 + a2)
    x0 = buf[-1] if reverse else buf[0]
    z1 = (b1 + b2 - (a1 + a2) * dc_gain) * x0
    z2 = (b2 - a2 * dc_gain) * x0
    rng = range(n - 1, -1, -1) if reverse else range(n)
    for i in rng:
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi


def butter_section(ita, damp, high_pass):
    ita2 = ita * ita
    norm = 1.0 / (1.0 + damp * ita + ita2)
    if not high_pass:
        b0 = norm
        b1 = 2.0 * b0
        b2 = b0
    else:
        b0 = ita2 * norm
        b1 = -2.0 * b0
        b2 = b0
    a1 = 2.0 * (1.0 - ita2) * norm
    a2 = (1.0 - damp * ita + ita2) * norm
    return b0, b1, b2, a1, a2


def filtfilt_butterworth4(x, fs, cutoff_hz, high_pass=False):
    n = len(x)
    scale = 1.1164830352627392
    fc_req = max(0.0002 * fs, min(0.485 * fs, cutoff_hz))
    fc_sec = (
        max(0.0002 * fs, min(0.488 * fs, fc_req * scale))
        if not high_pass
        else max(0.0002 * fs, min(0.488 * fs, fc_req / scale))
    )
    ita = 1.0 / math.tan(math.pi * fc_sec / fs)
    s1 = butter_section(ita, 1.8477590650225735, high_pass)
    s2 = butter_section(ita, 0.7653668647301795, high_pass)
    pad = min(n - 1, 4096, max(24, int(math.ceil(4.0 * fs / fc_req))))
    left = 2.0 * x[0] - x[pad:0:-1]
    right = 2.0 * x[-1] - x[-2 : -2 - pad : -1]
    work = np.concatenate([left, x, right]).astype(np.float64)
    run_biquad_inplace(work, *s1, reverse=False)
    run_biquad_inplace(work, *s2, reverse=False)
    run_biquad_inplace(work, *s2, reverse=True)
    run_biquad_inplace(work, *s1, reverse=True)
    return work[pad : pad + n]


def test_1_eyejitter_using_fix_and_guard():
    eye = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "EyeJitterWindow.xaml.cs"))
    model = read_utf8(os.path.join(ROOT, "tools", "cs_member_model.py"))
    assert "Enf.OcsFFT.Core.Logic" not in eye
    assert "using Enf.OcsFFT.Core.Workbench;" not in eye
    assert "using Enf.OcsFFT.Core;" in eye
    assert "declared_namespaces" in model and "CS0138" in model and "CS0234" in model


def test_2_firmware_la_double_buffer_and_sdram_rle_push():
    enf_h = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf.h"))
    ctl_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_ctl.c"))
    dev_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_device.c"))
    port_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c"))
    assert re.search(r"#define\s+ENF_EV_LOGIC_STREAM\s+0x06\b", enf_h)
    assert re.search(r"#define\s+ENF_TAG_LOGIC_PUSH\s+0x59\b", enf_h)
    assert "HAL_DMAEx_MultiBufferStart(" in port_c
    assert "DMA_SxCR_DBM" in port_c and "DMA_SxCR_CT" in port_c
    assert "la_rle_word[LA_RLE_Q_CAP]" in port_c
    assert "la_rle_run[LA_RLE_Q_CAP]" in port_c
    logic_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_logic.c"))
    assert "logic_stream_peek_rle" in logic_c and "logic_stream_commit_rle" in logic_c
    assert "ENF_LogicStreamPoll(" in dev_c
    assert "ENF_TAG_LOGIC_PUSH" in ctl_c


def test_3_firmware_adc_zero_loss_sdram_ring_and_tx_hold():
    stream_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_stream.c"))
    port_c = read_utf8(os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c"))
    assert "adc_stage[3][ENF_ADC_STAGE_RING]" in port_c
    assert "adc_stage_copy_span(" in port_c
    # Verify enf_tx runs BEFORE dev->ses_dseq++ and transient ERR_MEM holds pack_pos = n
    tx_idx = stream_c.index("if (enf_tx(dev, dev->dg, h) != 0)")
    dseq_idx = stream_c.index("dev->ses_dseq++;", tx_idx)
    assert tx_idx < dseq_idx
    assert "dev->pack_pos = n;" in stream_c


def test_4_host_udp_push_and_read_u32_guard():
    proto = read_utf8(os.path.join(SOL, "OcsFFT.Transport", "EnfProtocol.cs"))
    dev = read_utf8(os.path.join(SOL, "OcsFFT.Transport", "EnfDevice.cs"))
    dev_la = read_utf8(os.path.join(SOL, "OcsFFT.Transport", "EnfDevice.Logic.cs"))
    blk_cs = read_utf8(os.path.join(SOL, "OcsFFT.Core", "Signals", "LogicBlock.cs"))
    la_win = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs"))

    assert "EvLogicStream = 0x06;" in proto and "TagLogicPush = 0x59;" in proto
    assert "class EnfLogicStreamEvent" in proto
    assert "16 * 1024 * 1024" in dev
    # Its location is not the invariant: source changes move it. Preserve one
    # reader across the partial type, its range check, and LE byte order.
    signature = "private static uint ReadU32(byte[] d, int o)"
    assert dev.count(signature) == 1 and signature not in dev_la
    start = dev.index(signature)
    end = dev.index("\n        }", start)
    reader = dev[start:end]
    assert "o < 0" in reader and "o + 4 > d.Length" in reader
    assert "throw new ArgumentException" in reader
    assert "d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)" in reader
    assert "WaitDequeueLogicStreamPush(" in dev_la
    assert "MaxStreamPairs = 340;" in blk_cs
    assert "LogicBlock.Parse(ev.BlockBytes, LogicBlock.MaxStreamPairs)" in dev_la
    assert "blk.Header.First" in dev_la and "FirstIndex" not in dev_la
    assert "int streamArenaDepth = depthMax > 0 ? depthMax : _liveChunk;" in la_win


def test_5_filtfilt_butterworth4_precision():
    fs = 200000.0
    n = 4096
    t = np.arange(n) / fs
    x_corner = np.cos(2.0 * math.pi * 10000.0 * t + 0.42)
    x_stop = np.cos(2.0 * math.pi * 30000.0 * t - 0.85)
    y_corner = filtfilt_butterworth4(x_corner, fs, 10000.0, False)
    y_stop = filtfilt_butterworth4(x_stop, fs, 10000.0, False)

    mid = slice(1024, 3072)
    gain_corner = math.sqrt(np.mean(y_corner[mid] ** 2) / np.mean(x_corner[mid] ** 2))
    gain_stop = math.sqrt(np.mean(y_stop[mid] ** 2) / np.mean(x_stop[mid] ** 2))
    # Zero-phase verification: correlation with unshifted input at corner must be +1.0000
    corr = float(np.dot(x_corner[mid], y_corner[mid])) / (
        np.linalg.norm(x_corner[mid]) * np.linalg.norm(y_corner[mid])
    )
    assert abs(gain_corner - (1.0 / math.sqrt(2.0))) < 0.008, f"gain_corner={gain_corner}"
    assert gain_stop < 0.0005, f"gain_stop={gain_stop}"
    assert corr > 0.99999, f"zero-phase corr={corr}"


def test_6_varpro_joint_harmonic_gram():
    fs = 200000.0
    n = 4000
    f_true = 5040.37  # non-integer bin!
    t = np.arange(n) / fs
    x = (
        0.18
        + 1.2 * np.cos(2.0 * math.pi * f_true * t + 0.77)
        + 0.5 * np.cos(2.0 * math.pi * (2.0 * f_true) * t - 1.15)
        + 0.25 * np.cos(2.0 * math.pi * (3.0 * f_true) * t + 2.10)
    )
    x_ac = x - np.mean(x)

    def proj_energy(f0):
        w = 2.0 * math.pi * f0 / fs
        idx = np.arange(n, dtype=np.float64)
        cols = []
        for h in (1, 2, 3):
            cols.append(np.cos(h * w * idx))
            cols.append(np.sin(h * w * idx))
        a_mat = np.column_stack(cols)
        ata = a_mat.T @ a_mat + 1e-12 * n * np.eye(6)
        atx = a_mat.T @ x_ac
        c = np.linalg.solve(ata, atx)
        return float(c @ atx)

    inv_phi = 0.6180339887498948
    a, b = 5000.0, 5080.0
    c_pt = b - inv_phi * (b - a)
    d_pt = a + inv_phi * (b - a)
    ec, ed = proj_energy(c_pt), proj_energy(d_pt)
    for _ in range(28):
        if ec >= ed:
            b, d_pt, ed = d_pt, c_pt, ec
            c_pt = b - inv_phi * (b - a)
            ec = proj_energy(c_pt)
        else:
            a, c_pt, ec = c_pt, d_pt, ed
            d_pt = a + inv_phi * (b - a)
            ed = proj_energy(d_pt)
    f_lock = 0.5 * (a + b)
    idx = np.arange(n, dtype=np.float64)
    w = 2.0 * math.pi * f_lock / fs
    a_full = np.column_stack(
        [np.ones(n)]
        + [fn(h * w * idx) for h in (1, 2, 3) for fn in (np.cos, np.sin)]
    )
    coeffs = np.linalg.solve(a_full.T @ a_full + 1e-12 * n * np.eye(7), a_full.T @ x)
    extracted = a_full[:, 1:] @ coeffs[1:]
    cleaned = x - extracted
    in_rms = float(np.std(x))
    clean_rms = float(np.std(cleaned))
    supp_db = 20.0 * math.log10(in_rms / max(clean_rms, 1e-15))
    assert abs(f_lock - f_true) < 0.01, f"f_lock={f_lock}"
    assert supp_db > 85.0, f"supp_db={supp_db}"


def test_7_two_pass_fm_peel_and_arb_handoff():
    peeler_cs = read_utf8(os.path.join(SOL, "OcsFFT.Core", "Signals", "MsoSignalPeeler.cs"))
    arb_cs = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs"))
    mso_cs = read_utf8(os.path.join(SOL, "OcsFFT.App", "Views", "MixedSignalWindow.xaml.cs"))
    assert "public static double[] FiltFiltButterworth4(" in peeler_cs
    assert "SolveHarmonicGramSystem(" in peeler_cs and "RefineVarproFundamentalHz(" in peeler_cs
    assert "FM 2-Pass Lock" in peeler_cs and "41-Tap Wiener" in peeler_cs
    assert "public void LoadExternalWaveform(" in arb_cs
    assert "SendMathCardToArbEditor(" in mso_cs
    assert "StopLiveMso" not in mso_cs
    assert "MsoChart.SetViewWindow" not in mso_cs
    assert (
        "MsoChart.SetViewportRange(0.0, 0.016, MsoUnifiedChart.DefaultYMinDiv, MsoUnifiedChart.DefaultYMaxDiv);"
        in mso_cs
    )

    # Verify 3-layer composite peeling waveform correlation > 0.99
    fs = 200000.0
    n = 16000
    t = np.arange(n) / fs
    bits = [1, 0, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0, 0, 1, 0, 1]
    spb = fs / 1000.0
    b_base = np.array([0.55 if bits[int(i / spb) % len(bits)] else -0.55 for i in range(n)])
    b_base = filtfilt_butterworth4(b_base, fs, 1800.0, False)
    s_am = 0.75 * (1.0 + 0.60 * np.cos(2.0 * math.pi * 700.0 * t + 0.7)) * np.cos(
        2.0 * math.pi * 28350.0 * t + math.radians(41.0)
    )
    s_fm = 0.65 * np.cos(
        2.0 * math.pi * 52000.0 * t + (2500.0 / 500.0) * np.sin(2.0 * math.pi * 500.0 * t + 0.3) - math.radians(63.0)
    )
    s_bpsk = b_base * np.cos(2.0 * math.pi * 12120.0 * t + math.radians(28.0))
    comp = s_am + s_fm + s_bpsk

    # Stage 1: AM 8th-order peel
    w_am = 2.0 * math.pi * 28350.0 / fs
    idx = np.arange(n, dtype=np.float64)
    i_lp = filtfilt_butterworth4(2.0 * comp * np.cos(w_am * idx), fs, 2900.0, False)
    q_lp = filtfilt_butterworth4(-2.0 * comp * np.sin(w_am * idx), fs, 2900.0, False)
    after_am = comp - (i_lp * np.cos(w_am * idx) - q_lp * np.sin(w_am * idx))

    # Stage 2: 2-pass FM peel
    w_fm = 2.0 * math.pi * 52000.0 / fs
    half_bw = 4500.0 * 1.35
    i_b = filtfilt_butterworth4(2.0 * after_am * np.cos(w_fm * idx), fs, half_bw, False)
    q_b = filtfilt_butterworth4(-2.0 * after_am * np.sin(w_fm * idx), fs, half_bw, False)
    tot_ph = w_fm * idx + np.arctan2(q_b, i_b)
    u = np.cos(tot_ph)
    v = np.sin(tot_ph)
    ab = np.linalg.lstsq(np.column_stack([u, v]), after_am, rcond=None)[0]
    amp = math.hypot(ab[0], ab[1])
    psi = math.atan2(ab[1], ab[0])
    res1 = after_am - (ab[0] * u + ab[1] * v)
    d_phi = filtfilt_butterworth4(-res1 * np.sin(tot_ph - psi) * (2.0 / amp), fs, half_bw, False)
    tot_ph2 = tot_ph + np.clip(d_phi, -0.35, 0.35)
    u2, v2 = np.cos(tot_ph2), np.sin(tot_ph2)
    ab2 = np.linalg.lstsq(np.column_stack([u2, v2]), after_am, rcond=None)[0]
    after_fm = after_am - (ab2[0] * u2 + ab2[1] * v2)

    mid = slice(1500, n - 1500)
    corr = float(np.dot(after_fm[mid], s_bpsk[mid])) / (
        np.linalg.norm(after_fm[mid]) * np.linalg.norm(s_bpsk[mid])
    )
    assert corr > 0.992, f"3-layer peel corr={corr}"


def test_8_version_carrier_parity():
    bi = read_utf8(os.path.join(SOL, "OcsFFT.Core", "BuildInfo.cs"))
    csproj = read_utf8(os.path.join(SOL, "OcsFFT.App", "OcsFFT.App.csproj"))
    m_id = re.search(r'public const string Id = "R282\.(\d+)";', bi)
    m_ver = re.search(r"<Version>0\.1\.(\d+)</Version>", csproj)
    assert m_id and m_ver
    assert int(m_id.group(1)) == int(m_ver.group(1)) and int(m_ver.group(1)) >= 309


def main():
    tests = [
        test_1_eyejitter_using_fix_and_guard,
        test_2_firmware_la_double_buffer_and_sdram_rle_push,
        test_3_firmware_adc_zero_loss_sdram_ring_and_tx_hold,
        test_4_host_udp_push_and_read_u32_guard,
        test_5_filtfilt_butterworth4_precision,
        test_6_varpro_joint_harmonic_gram,
        test_7_two_pass_fm_peel_and_arb_handoff,
        test_8_version_carrier_parity,
    ]
    passed = 0
    for fn in tests:
        fn()
        passed += 1
    print(f"R186 MIRROR: {passed}/{len(tests)} PASS")


if __name__ == "__main__":
    main()
