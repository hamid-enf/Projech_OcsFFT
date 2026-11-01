#!/usr/bin/env python3
"""
mirror_r184_calibration_and_handoff.py — Numerical & architectural mirror for R184 (0.1.306 == R282.306):
  1. STM32H743 silicon VREFINT (ADC3_INP19, 1.212 V @ 0x1FF1E860, 3.300000 V @ 30 C) exact rounded
     64-bit integer VDDA calculation (`ENF_CalcVrefUv`) and plausibility rail window `[1.60 V .. 3.80 V]`.
  2. Per-channel ADC 2-point & multi-point Ordinary Least Squares (OLS) calibration solvers
     (`V_dut = (V_raw * GainTrim + OffsetVolts) * ProbeTrim`) and fused sample conversion.
  3. Per-channel DAC (`PA4` / `PA5`) inverse pre-compensation (`V_cmd = (V_target - OffsetVolts) / GainTrim`)
     before 12-bit code quantization (`0..4095`).
  4. Portable `.enfcal` FNV-1a-64 canonical integrity hash & tamper detection.
  5. End-to-end structural verification across Firmware, `OcsFFT.Core`, `OcsFFT.Transport`, and `OcsFFT.App`
     (including `OscilloscopeWindow` Calibration Studio + `SignalLabWindow` <-> `ArbWaveEditorWindow` handoff).
"""

import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def calc_vref_uv(vrefint_cal: int, vrefint_raw: int) -> int:
    if vrefint_cal <= 0 or vrefint_raw <= 0:
        return 0
    num = 3300000 * vrefint_cal + (vrefint_raw // 2)
    uv = num // vrefint_raw
    if uv < 1600000 or uv > 3800000:
        return 0
    return uv


def fnv1a64_hex(text: str) -> str:
    h = 14695981039346656037
    for b in text.encode("utf-8"):
        h ^= b
        h = (h * 1099511628211) & 0xFFFFFFFFFFFFFFFF
    return f"{h:016X}"


def test_1_stm32h7_vrefint_exact_integer_math():
    assert calc_vref_uv(24075, 24075) == 3300000
    assert calc_vref_uv(24075, 24222) == 3279973
    assert calc_vref_uv(0, 24075) == 0
    assert calc_vref_uv(24075, 0) == 0
    assert calc_vref_uv(24075, 500) == 0      # > 3.80 V rail fault rejected
    assert calc_vref_uv(24075, 65000) == 0    # < 1.60 V brownout rejected


def test_2_adc_two_point_and_ols_metrology_solvers():
    # Two-point exact solver with 10x probe trim
    m_low, d_low = 0.105, 1.000
    m_high, d_high = 3.005, 30.000
    probe = 10.0
    pin_low = d_low / probe
    pin_high = d_high / probe
    gain = (pin_high - pin_low) / (m_high - m_low)
    offset = pin_low - gain * m_low
    assert abs(((m_low * gain + offset) * probe) - d_low) < 1e-12
    assert abs(((m_high * gain + offset) * probe) - d_high) < 1e-12

    # Multi-point OLS linear regression
    xs = [0.200, 1.000, 2.000, 3.000]
    ys = [0.210, 1.018, 2.028, 3.038]  # exact line y = 1.01 * x + 0.008
    mx = sum(xs) / len(xs)
    my = sum(ys) / len(ys)
    sxx = sum((x - mx) ** 2 for x in xs)
    sxy = sum((x - mx) * (y - my) for x, y in zip(xs, ys))
    g_ols = sxy / sxx
    o_ols = my - g_ols * mx
    max_res_mv = max(abs((x * g_ols + o_ols) - y) * 1000.0 for x, y in zip(xs, ys))
    assert abs(g_ols - 1.01) < 1e-12
    assert abs(o_ols - 0.008) < 1e-12
    assert max_res_mv < 1e-9


def test_3_dac_precompensation_and_code_quantization():
    # Physical DAC exhibits gain 1.010 and offset +0.005 V: V_pin = V_cmd * 1.01 + 0.005
    cmd_low, dmm_low = 0.500, 0.510
    cmd_high, dmm_high = 2.500, 2.530
    gain = (dmm_high - dmm_low) / (cmd_high - cmd_low)
    offset = dmm_low - gain * cmd_low
    assert abs(gain - 1.01) < 1e-12
    assert abs(offset - 0.005) < 1e-12

    vref = 3.280
    target_v = 2.000
    v_cmd = (target_v - offset) / gain
    assert abs((v_cmd * gain + offset) - target_v) < 1e-12
    code_uncal = max(0, min(4095, int(round((target_v / vref) * 4095.0))))
    code_cal = max(0, min(4095, int(round((v_cmd / vref) * 4095.0))))
    assert code_cal != code_uncal
    # Quantized pin voltage after pre-compensation is within 0.5 LSB of 2.000 V!
    v_quant_pin = ((code_cal / 4095.0) * vref) * gain + offset
    lsb_v = vref / 4095.0
    assert abs(v_quant_pin - target_v) <= 0.55 * lsb_v * gain


def test_4_enfcal_fnv1a64_integrity_and_tamper_detection():
    canonical = "enf.cal/v1|STM32H743IIT6|2026-10-25T12:00:00Z|3.3|3.284|1|CH1:1.002:-0.0012:1;|0:1.001:0.002;"
    digest = fnv1a64_hex(canonical)
    assert len(digest) == 16
    tampered = canonical.replace("3.284", "3.285")
    assert fnv1a64_hex(tampered) != digest


def test_5_end_to_end_calibration_and_handoff_wiring():
    enf_h = open(os.path.join(ROOT, "firmware", "enf", "enf.h"), encoding="utf-8").read()
    assert "#define ENF_TAG_VREF_MEAS_UV" in enf_h
    assert "ENF_CalcVrefUv" in enf_h
    assert "vref_measure_uv" in enf_h

    port_c = open(os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c"), encoding="utf-8").read()
    assert "port_vref_measure_uv" in port_c
    assert "ADC_CHANNEL_VREFINT" in port_c
    assert "ADC_SAMPLETIME_810CYCLES_5" in port_c

    cal_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Calibration", "HardwareCalibration.cs"), encoding="utf-8-sig").read()
    for token in ("CalibrationSourceKind", "AdcChannelCal", "DacChannelCal", "CalTable", "EnfCalFile", "SolveTwoPoint", "SolveLeastSquares", "CompensateDacTable"):
        assert token in cal_cs, f"Missing {token} in HardwareCalibration.cs"

    dev_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfDevice.cs"), encoding="utf-8-sig").read()
    assert "ApplyCalibration(" in dev_cs
    assert "TagVrefMeasUv" in dev_cs

    osc_xaml = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml"), encoding="utf-8-sig").read()
    assert 'x:Name="CalJumpButton"' in osc_xaml
    assert 'x:Name="HardwareCalibrationExpander"' in osc_xaml

    lab_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs"), encoding="utf-8-sig").read()
    arb_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs"), encoding="utf-8-sig").read()
    assert "OnSendToArbEditor" in lab_cs and "OnSendPairToArbEditor" in lab_cs
    assert "public void LoadExternalWave(" in arb_cs and "public void LoadExternalPair(" in arb_cs


def tamper_fixture_is_guarded(source):
    # R441: fixture edits a parsed value while preserving the old hash. Check
    # this sequence, not a serializer-dependent spelling like literal 3.3.
    steps = (
        'var tamperedRoot = Json.Read(jsonText) as IDictionary<string, object>;',
        'tamperedRoot.ContainsKey("nominal_vref_v")',
        'tamperedRoot.ContainsKey("integrity_fnv1a64")',
        'tamperedRoot["nominal_vref_v"] = 3.25;',
        'string tampered = Json.Write(tamperedRoot);',
        'EnfCalFile.Deserialize(tampered);',
        'ex.Message.IndexOf("FNV-1a-64 mismatch", StringComparison.Ordinal) >= 0;',
        'SelfTest.Check(tamperCaught,',
    )
    positions = [source.find(step) for step in steps]
    return (min(positions) >= 0 and positions == sorted(positions)
            and 'tamperedRoot["integrity_fnv1a64"] =' not in source
            and 'tamperedRoot.Remove("integrity_fnv1a64")' not in source)


def test_6_r184a_cross_runtime_json_dicts_and_arb_undo_arity():
    cal_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Calibration", "HardwareCalibration.cs"), encoding="utf-8-sig").read()
    for forbidden in ("Json.ReadObject", "Json.GetString", "Json.GetDouble", "Json.GetBool", "Json.GetInt", 'ToString("R"'):
        assert forbidden not in cal_cs, f"Forbidden R184a token {forbidden} found in HardwareCalibration.cs"
    assert "Json.Read(" in cal_cs and "Dicts.AsDouble(" in cal_cs and 'ToString("G12"' in cal_cs

    st_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs"), encoding="utf-8-sig").read()
    assert "ToneComponent" not in st_cs
    assert tamper_fixture_is_guarded(st_cs)
    for token in ('tamperedRoot["nominal_vref_v"] = 3.25;',
                  'tamperedRoot.ContainsKey("integrity_fnv1a64")',
                  'ex.Message.IndexOf("FNV-1a-64 mismatch", StringComparison.Ordinal) >= 0;',
                  'SelfTest.Check(tamperCaught,'):
        assert st_cs.count(token) == 1 and not tamper_fixture_is_guarded(st_cs.replace(token, '', 1))

    arb_cs = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs"), encoding="utf-8-sig").read()
    assert "_undoA.Push(_chA.Table)" not in arb_cs
    assert "_undoB.Push(_chB.Table)" not in arb_cs
    # R282.432: hand-off history also carries the old rate and provenance;
    # the old two-argument anchors can no longer restore a consistent table.
    assert '_undoA.Push(_chA.Table, "load Signal Lab wave", _chA.Fs, _chA.SourceNote)' in arb_cs
    assert '_undoA.Push(_chA.Table, "load Signal Lab pair", _chA.Fs, _chA.SourceNote)' in arb_cs
    assert '_undoB.Push(_chB.Table, "load Signal Lab pair", _chB.Fs, _chB.SourceNote)' in arb_cs


def main():
    tests = [
        test_1_stm32h7_vrefint_exact_integer_math,
        test_2_adc_two_point_and_ols_metrology_solvers,
        test_3_dac_precompensation_and_code_quantization,
        test_4_enfcal_fnv1a64_integrity_and_tamper_detection,
        test_5_end_to_end_calibration_and_handoff_wiring,
        test_6_r184a_cross_runtime_json_dicts_and_arb_undo_arity,
    ]
    for fn in tests:
        fn()
    print(f"mirror_r184_calibration_and_handoff: {len(tests)}/{len(tests)} metrology, firmware & handoff laws PASSED")


if __name__ == "__main__":
    main()
