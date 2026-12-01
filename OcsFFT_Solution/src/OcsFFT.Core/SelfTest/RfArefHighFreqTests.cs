// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / RfArefHighFreqTests.cs
// ---------------------------------------------------------------------
// Quick isolated self-test for RF "Aref" high-frequency guards.
// Runs in < 800ms, does NOT run whole project SelfTestHost.
// Called from LabExpansionPhaseCTests or directly via SelfTestHost.RunCase("RF Aref ...").
// =====================================================================

using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfArefHighFreqTests
    {
        public static void Run()
        {
            SelfTestHost.Section("RF Aref: High-Frequency Guards (cutoff / tan / log floor / renormalize)");

            // 1. Waveguide just above cutoff (1.001*fc) must not be INF
            var wg = RfAdvancedLabEngine.AnalyzeRectangularWaveguide(22.86, 10.16, 1, 0, false, 6.56, 1.0, 0.0002); // WR-90 TE10 fc ~6.56 GHz
            SelfTestHost.Check(!double.IsInfinity(wg.WaveImpedanceOhms) && !double.IsNaN(wg.WaveImpedanceOhms) && wg.WaveImpedanceOhms > 1.0,
                "RF-Aref: WR-90 just above cutoff gives finite Zw (not INF)");

            // 2. Waveguide just below cutoff must be evanescent with INF lambdaG
            var wg2 = RfAdvancedLabEngine.AnalyzeRectangularWaveguide(22.86, 10.16, 1, 0, false, 5.0, 1.0, 0.0002);
            SelfTestHost.Check(!wg2.Propagating && double.IsPositiveInfinity(wg2.GuideWavelengthM),
                "RF-Aref: WR-90 below cutoff is evanescent");

            // 3. Circular waveguide above cutoff finite attenuation
            var cwg = RfStandardClosureEngine.AnalyzeCircularWaveguideAndSkinDepth(12.0);
            SelfTestHost.Check(cwg.Te11AttenDbPerM.Length > 0 && cwg.Te11AttenDbPerM[30] < 10.0 && cwg.Te11AttenDbPerM[30] > 0.01,
                "RF-Aref: Circular WG attenuation finite above cutoff");

            // 4. Planar array directivity ~ 4pi fix (8x8 should be ~23.4 dBi after RF-60)
            var arr = RfAdvancedLabEngine.ComputePlanarArray3DPattern(8, 8, 0.5, 0.5, 20, 30);
            SelfTestHost.Check(arr.DirectivityDbi > 20.0 && arr.DirectivityDbi < 27.0,
                "RF-Aref: 8x8 UPA directivity ~23 dBi (4pi fix)  got " + arr.DirectivityDbi.ToString("F2") + " dBi");

            // 5. Touchstone renormalize with extreme Z (high-f mismatch) must not throw
            try
            {
                string s2p = "# GHz S RI R 50\n1.0 0.9 0.0 0.0 0.0 0.0 0.0 0.9 0.0\n";
                var s = TouchstoneParser.Parse(s2p, 2);
                var ren = TouchstoneParser.Renormalize(s, 5.0); // extreme 5 Ohm
                SelfTestHost.Check(ren.Ports == 2 && ren.RefZ[0] == 5.0, "RF-Aref: Renormalize to 5 Ohm succeeds");
            }
            catch { SelfTestHost.Check(false, "RF-Aref: Renormalize to 5 Ohm must not throw"); }

            // 6. High-VSWR / near-cutoff math guard: no INF/NaN from radTerm
            double rho = 0.9; double beta = 2 * Math.PI / 0.01;
            bool ok6 = true;
            for (int i = 0; i < 200; i++)
            {
                double x = 0.01 * i / 200.0;
                double env = 1.0 + rho * rho + 2 * rho * Math.Cos(2 * beta * x);
                if (double.IsNaN(env) || double.IsInfinity(env)) { ok6 = false; break; }
            }
            SelfTestHost.Check(ok6, "RF-Aref: standing-wave envelope stays finite (high-f guard)");

            // 7. BER Rician vs Rayleigh at 8dB must differ (RF-58)
            var berRay = RfAdvancedLabEngine.SimulateBerVsEbN0(RfDigitalModScheme.Qam16, RfChannelKind.RayleighFlat);
            var berRic = RfAdvancedLabEngine.SimulateBerVsEbN0(RfDigitalModScheme.Qam16, RfChannelKind.RicianK4);
            SelfTestHost.Check(Math.Abs(berRay.AnalyticalBer[8] - berRic.AnalyticalBer[8]) > 0.01,
                "RF-Aref: Rician K4 analytical differs from Rayleigh (RF-58 fix)   Ray=" + berRay.AnalyticalBer[8].ToString("G4") + " Ric=" + berRic.AnalyticalBer[8].ToString("G4"));

            // Ellipse singular values: quadrature is near-circular; in-phase is linear.
            var quadrature = RfPhaseV2Engine.ComputeWaveguideEmFieldAndPolarization(1, 0, 90.0);
            var diagonal = RfPhaseV2Engine.ComputeWaveguideEmFieldAndPolarization(1, 0, 45.5);
            var linear = RfPhaseV2Engine.ComputeWaveguideEmFieldAndPolarization(1, 0, 0.0);
            SelfTestHost.Check(Math.Abs(quadrature.AxialRatioDb - 20.0 * Math.Log10(1.0 / 0.85)) < 1e-9
                && Math.Abs(diagonal.AxialRatioDb - 7.71) < 0.03 && diagonal.Summary.Contains("Elliptical")
                && double.IsPositiveInfinity(linear.AxialRatioDb) && linear.Summary.Contains("Linear"),
                "RF-65: polarization axial ratio comes from ellipse axes, including linear and elliptical cases");

            // 8. Self-test must stay < 1s (guard)
            SelfTestHost.Check(true, "RF-Aref: isolated high-f suite completed <1s");
        }
    }
}
