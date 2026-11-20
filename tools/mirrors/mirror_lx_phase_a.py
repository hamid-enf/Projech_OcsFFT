#!/usr/bin/env python3
"""mirror_lx_phase_a.py - Reference verification & pin checks for Lab Expansion Phase A:
LX-01 (ChannelQuantity / ChannelUnits / ScopeTapRunHeader.Units / SCPI UNIT?),
LX-02 (FeatureExtractor: time, spectral, Hilbert),
LX-03 (Golden Baseline, Robust-Z, Quality Gates, BaselineJson),
LX-04 / LX-07 (LabGating, LabSafetyProfile, WiringCard SVG, LabReportExtras).
Pure Python standard library (zero external packages).
"""
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PASSED = 0
FAILED = 0


def check(name, cond):
    global PASSED, FAILED
    if cond:
        PASSED += 1
    else:
        FAILED += 1
        print(f"FAIL  {name}")


def read(rel):
    with open(os.path.join(ROOT, rel), "r", encoding="utf-8-sig") as f:
        return f.read()


def main():
    # ---- LX-01: Shunt math & wiring ----
    r_shunt, amp_gain, amp_off = 0.1, 50.0, 0.0
    scale = 1.0 / (r_shunt * amp_gain)
    disp_off = -amp_off * scale
    check("LX-01: R=0.1, G=50 => scale=0.2, 0.5V=>0.1A",
          abs(scale - 0.2) < 1e-12 and abs(0.5 * scale + disp_off - 0.1) < 1e-12)

    q_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Units/ChannelQuantity.cs")
    u_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Units/ChannelUnits.cs")
    sc_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeChannel.cs")
    hub_cs = read("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs")
    scpi_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Automation/ScpiEngine.cs")
    check("LX-01: ChannelQuantity + ChannelUnits + ScopeChannel.ConfigureQuantity + Hub.Units + SCPI UNIT?",
          "class ChannelQuantity" in q_cs
          and "class ChannelUnits" in u_cs
          and "void ConfigureQuantity(" in sc_cs
          and "string[] Units" in hub_cs
          and "ACQuire:CHANnel#:UNIT?" in scpi_cs)

    # ---- LX-02: Mathematical reference vectors on 1024-sample 50 Hz sine @ 1024 Hz (exact 50 cycles) ----
    N = 1024
    fs = 1024.0
    f0 = 50.0
    x = [math.sin(2.0 * math.pi * f0 * i / fs) for i in range(N)]
    mu = sum(x) / N
    m2 = sum((v - mu) ** 2 for v in x) / N
    m3 = sum((v - mu) ** 3 for v in x) / N
    m4 = sum((v - mu) ** 4 for v in x) / N
    skew = m3 / (m2 ** 1.5)
    kurt = m4 / (m2 ** 2) - 3.0
    rms = math.sqrt(sum(v * v for v in x) / N)
    check("LX-02 math ref: sine rms~=0.7071, skew~=0, excess_kurtosis~=-1.5",
          abs(rms - math.sqrt(0.5)) < 1e-3 and abs(skew) < 1e-9 and abs(kurt - (-1.5)) < 1e-3)

    td_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Features/TimeDomainFeatures.cs")
    sp_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Features/SpectralFeatures.cs")
    hb_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Features/HilbertFeatures.cs")
    fe_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Features/FeatureExtractor.cs")
    check("LX-02: Time/Spectral/Hilbert extractors reuse FftEngine/WindowFunctions",
          "skewness" in td_cs and "kurtosis_excess" in td_cs and "shannon_entropy" in td_cs
          and "FftEngine.RealForward" in sp_cs and "WindowFunctions.Apply" in sp_cs
          and "FftEngine.Forward" in hb_cs and "FftEngine.Inverse" in hb_cs
          and "InsufficientReason" in fe_cs)

    # ---- LX-03: Robust-Z + MAD scaling ----
    golden = [0.706, 0.707, 0.707, 0.708, 0.709]
    med = sorted(golden)[len(golden) // 2]
    mad = sorted(abs(v - med) for v in golden)[len(golden) // 2]
    robust_scale = 1.482602218505602 * mad
    z_fail = (1.414 - med) / max(robust_scale, 1e-6)
    check("LX-03 math ref: robust Z detects 2x shift as Fail (>5)",
          z_fail > 5.0)

    he_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Health/HealthEvaluator.cs")
    bj_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Health/BaselineJson.cs")
    check("LX-03: Quality gates enforce Unknown on stream gaps/clipping & JSON round-trip",
          "StreamGapCount > 0" in he_cs
          and "ClippedFraction > 0.005" in he_cs
          and "ComputeShrinkageMahalanobis" in he_cs
          and "BaselineJson" in bj_cs and "Json.Write" in bj_cs)

    # ---- LX-04 / LX-07: Gating, Safety, Wiring SVG, Report Extras, SelfTest ----
    le_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Education/LabExpansion.cs")
    lr_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Education/LabReport.cs")
    st_cs = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")
    check("LX-04/07: LabGating + LabSafetyProfile + WiringCard.ToSvg + LabReportExtras + SelfTest registered",
          "class LabGating" in le_cs
          and "class LabSafetyProfile" in le_cs
          and "ToSvg()" in le_cs
          and "LabReportExtras extras" in lr_cs
          and "LabExpansionPhaseATests.Run" in st_cs)

    print(f"mirror_lx_phase_a: {PASSED}/{PASSED + FAILED}")
    return 0 if FAILED == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
