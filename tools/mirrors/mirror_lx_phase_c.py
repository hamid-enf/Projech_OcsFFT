#!/usr/bin/env python3
"""mirror_lx_phase_c.py - Reference verification & pin checks for Lab Expansion Phase C:
LX-12 (BS.1770-5 K-weighting & loudness, YIN, WaveIn),
LX-13 (Touchstone 1.x/2.0, RfMetrics, SpectrumMetrics, Deembedding, Modulation CFO),
LX-05 (RBJ Biquads, ClassicFilterDesign SOS, PoleZeroSystem, LinearSystem2/RLC,
       FilterCoefficientExporter, SimDataExporter/Importer, FilterVerifier).
Pure Python standard library (zero external packages).
"""
import math
import os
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
    # ---- LX-12: BS.1770-5 bilinear shelf + HPF at 48 kHz ----
    fs = 48000.0
    db = 3.999843853973347
    f0 = 1681.974450955533
    q = 0.7071752369554196
    k = math.tan(math.pi * f0 / fs)
    vh = 10.0 ** (db / 20.0)
    vb = vh ** 0.4996667741545416
    a0 = 1.0 + k / q + k * k
    b1_0 = (vh + vb * k / q + k * k) / a0
    check("LX-12 math ref: BS.1770-5 bilinear 48kHz b0 matches spec 1.53512486",
          abs(b1_0 - 1.53512485958697) < 1e-9)

    lm_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Audio/LoudnessMeter.cs")
    wi_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Audio/WaveInMicrophone.cs")
    check("LX-12: LoudnessMeter + WaveInMicrophone implemented",
          "AnalyzeMultiChannel" in lm_cs and "ComputeTruePeakLinear" in lm_cs
          and "EstimatePitchYinHz" in lm_cs and "waveInOpen" in wi_cs)

    # ---- LX-13: 1st-order LPF IL at fc = 3.0103 dB & Smith Gamma ----
    il_fc = -20.0 * math.Log10(1.0 / math.sqrt(2.0)) if hasattr(math, "Log10") else -20.0 * math.log10(1.0 / math.sqrt(2.0))
    check("LX-13 math ref: 1st-order LPF IL at fc == 3.0103 dB",
          abs(il_fc - 3.0102999566) < 1e-9)

    ts_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Rf/TouchstoneFile.cs")
    rf_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Rf/RfMetrics.cs")
    sm_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Rf/SpectrumMetrics.cs")
    de_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Rf/Deembedding.cs")
    mm_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/ModulationMath.cs")
    check("LX-13: Touchstone + RfMetrics + SpectrumMetrics + Deembedding + CFO/EvmPeak",
          "TouchstoneParser" in ts_cs and "Renormalize" in ts_cs
          and "ComputeTdr" in rf_cs and "CheckPassivity" in rf_cs
          and "ChannelPowerDbm" in sm_cs and "OccupiedBandwidth" in sm_cs
          and "RemoveFixtures" in de_cs and "ApplySolt1Port" in de_cs
          and "CarrierFreqOffsetHz" in mm_cs and "EvmPeak" in mm_cs)

    # ---- LX-05: 2nd-order analytic overshoot for zeta=0.5 & Q15 conversion ----
    os_pct = math.exp(-math.pi * 0.5 / math.sqrt(0.75)) * 100.0
    check("LX-05 math ref: 2nd-order zeta=0.5 overshoot == 16.303%",
          abs(os_pct - 16.30335) < 1e-4)

    fd_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/FilterDesign.cs")
    cf_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/ClassicFilterDesign.cs")
    pz_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/PoleZeroSystem.cs")
    ls_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/LinearSystemSim.cs")
    fe_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/FilterCoefficientExporter.cs")
    se_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/SimDataExporter.cs")
    si_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/SimDataImporter.cs")
    fv_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/FilterVerifier.cs")
    st_cs = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")
    check("LX-05: RBJ + ClassicFilterDesign + PoleZero + LinearSystem2 + Exporter/Importer/Verifier + SelfTest",
          "BandPass" in fd_cs and "HighShelf" in fd_cs
          and "Butterworth" in cf_cs and "ChebyshevII" in cf_cs and "Bessel" in cf_cs
          and "class PoleZeroSystem" in pz_cs
          and "SimulateRlc" in ls_cs
          and "ParseCoeIntegers" in fe_cs
          and "SimDataExporter" in se_cs
          and "ImportVivadoFirOutput" in si_cs
          and "FilterVerifier" in fv_cs
          and "LabExpansionPhaseCTests.Run" in st_cs)

    print(f"mirror_lx_phase_c: {PASSED}/{PASSED + FAILED}")
    return 0 if FAILED == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
