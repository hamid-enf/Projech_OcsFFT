#!/usr/bin/env python3
"""mirror_lx_phase_b.py - Reference verification & pin checks for Lab Expansion Phase B:
LX-10 (CurrentAnalysis: Q/E trapezoid, exponential inrush tau, burden, GUM k=2),
LX-11 (ImpedanceMetrics, DiodeMetrics, RegulatorMetrics, BatteryMetrics).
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
    # ---- LX-10 math reference: exponential inrush Q & tau ----
    fs = 2000.0
    dt = 1.0 / fs
    n = 401
    i_ss, a, tau = 0.05, 0.50, 0.02
    cur = [i_ss + a * math.exp(-(k * dt) / tau) for k in range(n)]
    q_trap = sum(0.5 * (cur[k] + cur[k + 1]) * dt for k in range(n - 1))
    total_dur = (n - 1) * dt
    q_analytic = i_ss * total_dur + a * tau * (1.0 - math.exp(-total_dur / tau))
    check("LX-10 math ref: trapezoid Q error < 0.1%", abs(q_trap - q_analytic) / q_analytic < 0.001)

    ca_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Power/CurrentAnalysis.cs")
    check("LX-10: CurrentAnalysis reuses FeatureExtractor & implements Inrush/States/Burden/GUM",
          "FeatureExtractor.Compute" in ca_cs
          and "AnalyzeInrush" in ca_cs
          and "AnalyzeStates" in ca_cs
          and "AssessBurden" in ca_cs
          and "ComputeUncertainty" in ca_cs)

    # ---- LX-11.1 math reference: RLC series SRF ----
    l_true, c_true = 10e-6, 1e-6
    f_srf = 1.0 / (2.0 * math.pi * math.sqrt(l_true * c_true))
    check("LX-11.1 math ref: 10uH + 1uF SRF ~= 50.33 kHz", abs(f_srf - 50329.2121) < 0.1)

    imp_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Health/ImpedanceMetrics.cs")
    dio_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Health/DiodeMetrics.cs")
    reg_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Power/RegulatorMetrics.cs")
    bat_cs = read("OcsFFT_Solution/src/OcsFFT.Core/Health/BatteryMetrics.cs")
    st_cs = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")

    check("LX-11.1..4: ImpedanceMetrics + DiodeMetrics + RegulatorMetrics + BatteryMetrics present",
          "FitRlcSeries" in imp_cs and "FindSrfHz" in imp_cs
          and "IdealityFactor" in dio_cs and "ZenerVoltage" in dio_cs
          and "LineRegulationPct" in reg_cs and "StartupMetrics" in reg_cs
          and "DcirOhm" in bat_cs and "OpenCircuitVoltage" in bat_cs
          and "LabExpansionPhaseBTests.Run" in st_cs)

    # ---- LX-11.4 math reference: DCIR & SoH ----
    dcir = (3.70 - 3.60) / 1.0
    soh = (1800.0 / 2000.0) * 100.0
    check("LX-11.4 math ref: DCIR=0.1 Ohm, SoH=90%", abs(dcir - 0.1) < 1e-12 and abs(soh - 90.0) < 1e-12)

    print(f"mirror_lx_phase_b: {PASSED}/{PASSED + FAILED}")
    return 0 if FAILED == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
