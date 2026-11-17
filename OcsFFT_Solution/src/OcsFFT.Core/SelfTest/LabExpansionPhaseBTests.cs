// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabExpansionPhaseBTests.cs
// ---------------------------------------------------------------------
// Self-tests for Phase B of the Lab Expansion work packages:
//   * LX-10: CurrentAnalysis (Q/E trapezoid, inrush tau fit, states, burden, GUM k=2)
//   * LX-11: ImpedanceMetrics (RLC fit, SRF, ESR, C, L), DiodeMetrics,
//            RegulatorMetrics, BatteryMetrics
// =====================================================================

using System;
using System.Numerics;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.Core
{
    internal static class LabExpansionPhaseBTests
    {
        public static void RunLx10()
        {
            SelfTest.Section("LX-10: Current Analysis (Q/E, Inrush tau, States, Burden, GUM)");

            const double fs = 2000.0;
            const double dt = 1.0 / fs;
            const int n = 401; // duration = 0.200 s
            const double iSs = 0.05;
            const double a = 0.50;
            const double tau = 0.02;
            var current = new double[n];
            for (int k = 0; k < n; k++)
            {
                double t = k * dt;
                current[k] = iSs + a * Math.Exp(-t / tau);
            }

            double totalDuration = (n - 1) * dt;
            double analyticQ = iSs * totalDuration + a * tau * (1.0 - Math.Exp(-totalDuration / tau));

            var opt = new CurrentAnalysisOptions
            {
                ShuntOhms = 0.1,
                ShuntRatedWatts = 0.5,
                SupplyVolts = 3.3,
                BatteryCapacityMah = 1000.0
            };
            CurrentAnalysisResult res = CurrentAnalysis.Analyze(current, fs, null, opt);

            double relErrQ = Math.Abs(res.ChargeCoulombs - analyticQ) / analyticQ;
            SelfTest.Check(relErrQ < 0.001,
                "LX-10: trapezoidal Q matches analytic integral within 0.1% (err=" + relErrQ.ToString("E2") + ")");
            SelfTest.Check(Math.Abs(res.ChargeMilliAmpHours - res.ChargeCoulombs / 3.6) < 1e-12,
                "LX-10: mAh == Coulombs / 3.6");
            SelfTest.Check(res.Inrush.Detected && res.Inrush.TauFitAccepted,
                "LX-10: exponential inrush detected and tau regression accepted");
            double relErrTau = Math.Abs(res.Inrush.TauSeconds - tau) / tau;
            SelfTest.Check(relErrTau < 0.02,
                "LX-10: exponential tau recovered within 2% (tau=" + res.Inrush.TauSeconds.ToString("0.#####") + ")");

            // Offset drift audit
            var optOff = new CurrentAnalysisOptions { ZeroOffsetAmps = 0.01 };
            CurrentAnalysisResult resOff = CurrentAnalysis.Analyze(current, fs, null, optOff);
            SelfTest.Check(Math.Abs(resOff.OffsetDriftCoulombs - 0.01 * resOff.DurationSeconds) < 1e-12,
                "LX-10: offset drift ledger equals ZeroOffset * Duration");

            // Bimodal sleep/active segmentation (80% @ 10mA, 20% @ 200mA)
            var bimodal = new double[1000];
            for (int k = 0; k < 1000; k++) bimodal[k] = (k < 800) ? 0.01 : 0.20;
            CurrentAnalysisResult biRes = CurrentAnalysis.Analyze(bimodal, 1000.0, null, opt);
            SelfTest.Check(Math.Abs(biRes.States.SleepDutyFraction - 0.80) < 0.02
                && Math.Abs(biRes.States.ActiveDutyFraction - 0.20) < 0.02
                && Math.Abs(biRes.States.SleepMeanAmps - 0.01) < 1e-6
                && Math.Abs(biRes.States.ActiveMeanAmps - 0.20) < 1e-6
                && !double.IsNaN(biRes.States.EstimatedBatteryHours),
                "LX-10: bimodal sleep/active split + battery life estimate");

            // Burden warning & GUM k=2 uncertainty
            var hotOpt = new CurrentAnalysisOptions { ShuntOhms = 2.0, ShuntRatedWatts = 0.25, SupplyVolts = 3.3 };
            CurrentBurdenResult hotBurden = CurrentAnalysis.AssessBurden(1.0, 1.5, hotOpt);
            SelfTest.Check(hotBurden.Warnings.Count >= 2,
                "LX-10: burden voltage & self-heating exceedance flagged");
            SelfTest.Check(Math.Abs(res.Uncertainty.ExpandedUncertaintyAmps - 2.0 * res.Uncertainty.CombinedStandardUncertaintyAmps) < 1e-12
                && res.Uncertainty.FormatSummary().IndexOf("(k=2)", StringComparison.Ordinal) >= 0,
                "LX-10: GUM combined uncertainty expanded at k=2");
        }

        public static void RunLx11()
        {
            SelfTest.Section("LX-11: Component Health (Impedance, Diode, Regulator, Battery)");

            // 11.1 Impedance RLC sweep (R=2.5, L=10uH, C=1uF -> SRF ~= 50329.2 Hz)
            const double rTrue = 2.5;
            const double lTrue = 10e-6;
            const double cTrue = 1e-6;
            double fSrfTrue = 1.0 / (2.0 * Math.PI * Math.Sqrt(lTrue * cTrue));

            const int m = 60;
            var omega = new double[m];
            var z = new Complex[m];
            var vCh1 = new Complex[m];
            var vCh2 = new Complex[m];
            const double rRef = 100.0;
            for (int k = 0; k < m; k++)
            {
                double f = 5000.0 * Math.Pow(40.0, (double)k / (m - 1)); // 5 kHz .. 200 kHz
                double w = 2.0 * Math.PI * f;
                omega[k] = w;
                double x = w * lTrue - 1.0 / (w * cTrue);
                z[k] = new Complex(rTrue, x);
                vCh2[k] = new Complex(1.0, 0.0);
                vCh1[k] = vCh2[k] * (Complex.One + z[k] / rRef);
            }

            Complex[] zFromV = ImpedanceMetrics.ComputeZ(vCh1, vCh2, rRef);
            SelfTest.Check(Math.Abs(zFromV[10].Real - z[10].Real) < 1e-9
                && Math.Abs(zFromV[10].Imaginary - z[10].Imaginary) < 1e-9,
                "LX-11.1: ComputeZ recovers DUT impedance from divider voltages");

            double esr = ImpedanceMetrics.FindEsr(zFromV, omega);
            double srf = ImpedanceMetrics.FindSrfHz(zFromV, omega);
            double cap = ImpedanceMetrics.FindCapacitance(zFromV, omega);
            RlcFitResult fit = ImpedanceMetrics.FitRlcSeries(zFromV, omega);
            SelfTest.Check(Math.Abs(esr - rTrue) < 1e-9, "LX-11.1: FindEsr ~= 2.5 Ohm");
            SelfTest.Check(Math.Abs(srf - fSrfTrue) / fSrfTrue < 0.01, "LX-11.1: FindSrfHz within 1%");
            SelfTest.Check(cap > 0.8e-6 && cap < 1.5e-6, "LX-11.1: FindCapacitance in capacitive band");
            SelfTest.Check(fit.Converged
                && Math.Abs(fit.R - rTrue) / rTrue < 1e-5
                && Math.Abs(fit.L - lTrue) / lTrue < 1e-5
                && Math.Abs(fit.C - cTrue) / cTrue < 1e-5,
                "LX-11.1: FitRlcSeries matches R/L/C within 1e-5 relative error");
            SelfTest.Check(Math.Abs(ImpedanceMetrics.RecommendRref(10.0, 1000.0) - 100.0) < 1e-9,
                "LX-11.1: RecommendRref selects geometric mean 100 Ohm");

            // 11.2 Diode Shockley model
            const double isTrue = 1e-10;
            const double nTrue = 1.6;
            const double vt = DiodeMetrics.ThermalVoltageAt25C;
            var vd = new double[80];
            var id = new double[80];
            for (int k = 0; k < 80; k++)
            {
                double v = -2.0 + 2.8 * k / 79.0; // -2.0 V to +0.8 V
                vd[k] = v;
                id[k] = isTrue * (Math.Exp(v / (nTrue * vt)) - 1.0);
            }
            double nEst = DiodeMetrics.IdealityFactor(vd, id, vt);
            double vf = DiodeMetrics.ForwardVoltage(vd, id, 1e-3);
            double rd = DiodeMetrics.DynamicResistance(vd, id, 0.65);
            double expectedVf = nTrue * vt * Math.Log(1e-3 / isTrue + 1.0);
            SelfTest.Check(Math.Abs(nEst - nTrue) < 0.02, "LX-11.2: Shockley ideality factor recovered");
            SelfTest.Check(Math.Abs(vf - expectedVf) < 0.02, "LX-11.2: ForwardVoltage(1 mA) interpolated");
            SelfTest.Check(rd > 0.0 && rd < 1000.0, "LX-11.2: DynamicResistance positive in forward knee");

            DiodeIVCurve bufCurve = DiodeMetrics.ExtractIV(new[] { 10.0 }, new[] { 0.7 }, 1000.0);
            SelfTest.Check(bufCurve.RequiresExternalBuffer, "LX-11.2: >5 mA flags external op-amp buffer requirement");

            // 11.3 Regulator metrics
            double lineReg = RegulatorMetrics.LineRegulationPct(new[] { 5.0, 12.0 }, new[] { 3.300, 3.307 });
            double loadReg = RegulatorMetrics.LoadRegulationPct(3.300, 3.267);
            double psrr = RegulatorMetrics.PsrrDb(1.0, 0.001);
            var vStart = new double[100];
            for (int k = 0; k < 100; k++)
            {
                double t = k * 1e-4;
                vStart[k] = 3.3 * (1.0 - Math.Exp(-t / 0.001) * Math.Cos(2.0 * Math.PI * 200.0 * t));
            }
            RegulatorStartupResult stRes = RegulatorMetrics.StartupMetrics(vStart, 1e-4, 3.3);
            SelfTest.Check(Math.Abs(lineReg - 0.1) < 1e-9
                && Math.Abs(loadReg - 1.0) < 1e-9
                && Math.Abs(psrr - 60.0) < 1e-9
                && stRes.Settled && stRes.OvershootPct >= 0.0,
                "LX-11.3: Regulator Line/Load/PSRR/Startup metrics accurate");

            // 11.4 Battery metrics
            double dcir = BatteryMetrics.DcirOhm(new[] { 3.70, 3.70 }, new[] { 3.60, 3.60 }, 1.0);
            double soh = BatteryMetrics.SohProxyPct(1800.0, 2000.0);
            var ocvSamples = new double[100];
            for (int k = 0; k < 100; k++) ocvSamples[k] = 3.82 + ((k & 1) == 0 ? 0.0002 : -0.0002);
            OpenCircuitResult ocvOk = BatteryMetrics.OpenCircuitVoltage(ocvSamples, 20.0, 1800.0, 1.0);
            OpenCircuitResult ocvShort = BatteryMetrics.OpenCircuitVoltage(ocvSamples, 1.0, 1800.0, 1.0);
            SelfTest.Check(Math.Abs(dcir - 0.1) < 1e-12
                && Math.Abs(soh - 90.0) < 1e-12
                && ocvOk.IsRested && !ocvShort.IsRested,
                "LX-11.4: Battery DCIR, SoH proxy, and OCV rest gating verified");

            // High-side Rref impedance formula & CurrentAnalysis PeakToPeakAmps verification
            var vCh1High = new[] { new System.Numerics.Complex(2.0, 0.0) };
            var vCh2High = new[] { new System.Numerics.Complex(1.0, 0.0) };
            var zHigh = ImpedanceMetrics.ComputeZHighSideRef(vCh1High, vCh2High, 100.0);
            SelfTest.Check(Math.Abs(zHigh[0].Real - 100.0) < 1e-9,
                "LX-11.1: ComputeZHighSideRef recovers Rref when Vch2 == Vch1/2");

            var curSig = new double[256];
            for (int i = 0; i < curSig.Length; i++) curSig[i] = 0.5 + 0.25 * Math.Sin(2.0 * Math.PI * 4 * i / 256.0);
            CurrentAnalysisResult curRes = CurrentAnalysis.Analyze(curSig, 1000.0);
            SelfTest.Check(curRes.PeakAmps > 0.7 && curRes.PeakToPeakAmps > 0.45 && curRes.MinAmps < 0.3,
                "LX-10: CurrentAnalysis extracts valid PeakAmps, MinAmps and PeakToPeakAmps");
        }

        public static void Run()
        {
            RunLx10();
            RunLx11();
        }
    }
}
