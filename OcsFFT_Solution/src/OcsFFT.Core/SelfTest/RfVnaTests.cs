// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaTests.cs
// ---------------------------------------------------------------------
// The VNA measurement chain, verified against physics rather than
// against itself. Every expectation below is derivable by hand:
//
//   A 100-ohm DUT behind a 100-ohm series resistor divides 2:1, so
//   Z = 100*0.5/(1-0.5) = 100 and S11 = (100-50)/(100+50) = 1/3.
//   A 50-ohm DUT behind 50 ohms divides 2:1, so Z = 50 and S11 = 0.
//   A response delayed by 90 degrees has phase -90 in the e^{+jwt}
//   convention S-parameters use.
//   An open makes H = 1 and Z undefined — that must refuse.
//   A tone at Nyquist cannot be represented — that must refuse.
//
// A synthetic capture with a known answer is the only honest way to
// test a measurement engine without hardware: it exercises the fit,
// the divider inversion and the Gamma definition end to end.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaTests
    {
        private static double[] Tone(double f, double fs, int n, double amp, double phaseRad, double offset, int seed)
        {
            var rng = new Random(seed);
            var o = new double[n];
            for (int k = 0; k < n; k++)
                o[k] = offset + amp * Math.Cos(2.0 * Math.PI * f * k / fs + phaseRad);
            return o;
        }

        private static double[] ToneWithNoise(double f, double fs, int n, double amp, double noise, int seed)
        {
            var rng = new Random(seed);
            var o = new double[n];
            for (int k = 0; k < n; k++)
                o[k] = amp * Math.Cos(2.0 * Math.PI * f * k / fs) + noise * (rng.NextDouble() * 2.0 - 1.0);
            return o;
        }

        private static VnaRawCapture Capture(double f, double fs, int n, double ampA, double phaseA,
            double ampB, double phaseB, double offset, int seed)
        {
            return new VnaRawCapture
            {
                FreqHz = f,
                SampleRateHz = fs,
                ChannelA = Tone(f, fs, n, ampA, phaseA, offset, seed),
                ChannelB = Tone(f, fs, n, ampB, phaseB, offset, seed + 1)
            };
        }

        public static void Run()
        {
            SelfTestHost.Section("RF VNA: 3-term/12-term error models and the DAC-ADC measurement engine");
            const double fs = 48000.0, f = 1000.0;
            const int n = 4096;

            // ---- Error models: solve, then prove the solve by reproducing the truth.

            var truth = new VnaOnePortErrorTerms
            {
                Directivity = new Complex(0.03, -0.02),
                SourceMatch = new Complex(0.08, 0.05),
                Tracking = new Complex(0.92, -0.11)
            };
            Complex gO = Complex.One, gS = new Complex(-1.0, 0.0), gL = Complex.Zero;
            Complex mO = VnaErrorModel.ForwardOnePort(truth, gO);
            Complex mS = VnaErrorModel.ForwardOnePort(truth, gS);
            Complex mL = VnaErrorModel.ForwardOnePort(truth, gL);
            var solved = VnaErrorModel.SolveOnePort(
                VnaStandard.Open("open", gO), mO,
                VnaStandard.Short("short", gS), mS,
                VnaStandard.Load("load", gL), mL);
            SelfTestHost.Check((solved.Directivity - truth.Directivity).Magnitude < 1e-12
                && (solved.SourceMatch - truth.SourceMatch).Magnitude < 1e-12
                && (solved.Tracking - truth.Tracking).Magnitude < 1e-12,
                "RF-V1: the 3-term solve recovers e00, e11 and tracking exactly from three standards");

            var gTrue = new Complex(0.35, -0.62);
            Complex gCal = VnaErrorModel.ApplyOnePort(solved, VnaErrorModel.ForwardOnePort(truth, gTrue));
            SelfTestHost.Check((gCal - gTrue).Magnitude < 1e-12,
                "RF-V1: a DUT measured through a known error box corrects back to its true Gamma",
                (gCal - gTrue).Magnitude.ToString("E2"));

            // Real standards are not exactly +1/-1/0; the solve must not assume they are.
            Complex gOpenReal = Complex.FromPolarCoordinates(0.985, -0.06);
            Complex gShortReal = Complex.FromPolarCoordinates(0.995, 3.08);
            var solvedReal = VnaErrorModel.SolveOnePort(
                VnaStandard.Open("open", gOpenReal), VnaErrorModel.ForwardOnePort(truth, gOpenReal),
                VnaStandard.Short("short", gShortReal), VnaErrorModel.ForwardOnePort(truth, gShortReal),
                VnaStandard.Load("load", new Complex(0.004, -0.002)), VnaErrorModel.ForwardOnePort(truth, new Complex(0.004, -0.002)));
            Complex gCalReal = VnaErrorModel.ApplyOnePort(solvedReal, VnaErrorModel.ForwardOnePort(truth, gTrue));
            SelfTestHost.Check((solvedReal.SourceMatch - truth.SourceMatch).Magnitude < 1e-12
                && (gCalReal - gTrue).Magnitude < 1e-12,
                "RF-V1: non-ideal standards (fringing open, lossy short) still solve and correct exactly",
                (gCalReal - gTrue).Magnitude.ToString("E2"));

            // Directivity is e00 tracked to the signal path, as a datasheet means it.
            double dirDb = 20.0 * Math.Log10(truth.Directivity.Magnitude / truth.Tracking.Magnitude);
            SelfTestHost.Check(Math.Abs(solved.DirectivityDb - dirDb) < 1e-12,
                "RF-V1: directivity is reported relative to tracking (the datasheet definition)",
                solved.DirectivityDb.ToString("F3"));

            // A calibration must be able to reproduce its own standards.
            SelfTestHost.Check(VnaErrorModel.Residual(solved,
                    new[] { VnaStandard.Open("o", gO), VnaStandard.Short("s", gS), VnaStandard.Load("l", gL) },
                    new[] { mO, mS, mL }) < 1e-12,
                "RF-V1: the solved model re-measures all three standards to < 1e-12");

            // Degenerate inputs refuse.
            bool refusedDup = false, refusedThru = false;
            try
            {
                VnaErrorModel.SolveOnePort(VnaStandard.Open("o", Complex.One), mO,
                    VnaStandard.Open("o2", Complex.One), mO, VnaStandard.Load("l", Complex.Zero), mL);
            }
            catch (VnaCalibrationException) { refusedDup = true; }
            try
            {
                VnaErrorModel.SolveOnePort(VnaStandard.Thru("t", Complex.One), mO,
                    VnaStandard.Short("s", gS), mS, VnaStandard.Load("l", gL), mL);
            }
            catch (VnaCalibrationException) { refusedThru = true; }
            SelfTestHost.Check(refusedDup && refusedThru,
                "RF-V1: repeated standards and a thru-in-the-wrong-place are refused, not solved");

            // ---- 12-term: the inversion must be the exact inverse of the forward model.

            var box = new VnaTwoPortErrorTerms
            {
                DirectivityF = new Complex(0.04, -0.03), SourceMatchF = new Complex(0.09, 0.06),
                TrackingF = new Complex(0.91, -0.12), LoadMatchF = new Complex(0.07, -0.04),
                IsolationF = new Complex(0.004, 0.002), TransTrackingF = new Complex(0.88, -0.18),
                DirectivityR = new Complex(0.03, 0.02), SourceMatchR = new Complex(0.08, -0.05),
                TrackingR = new Complex(0.93, -0.09), LoadMatchR = new Complex(0.06, 0.03),
                IsolationR = new Complex(0.003, -0.002), TransTrackingR = new Complex(0.89, -0.16)
            };
            Complex s11 = new Complex(0.21, -0.33), s21 = new Complex(0.72, 0.41);
            Complex s12 = new Complex(0.68, 0.44), s22 = new Complex(-0.15, 0.27);
            Complex m11, m21, m12, m22, c11, c21, c12, c22;
            VnaErrorModel.ForwardTwelveTerm(box, s11, s21, s12, s22, out m11, out m21, out m12, out m22);
            VnaErrorModel.ApplyTwelveTerm(box, m11, m21, m12, m22, out c11, out c21, out c12, out c22);
            double worst12 = Math.Max(Math.Max((c11 - s11).Magnitude, (c21 - s21).Magnitude),
                Math.Max((c12 - s12).Magnitude, (c22 - s22).Magnitude));
            SelfTestHost.Check(worst12 < 1e-12,
                "RF-V1: the 12-term de-embedding inverts its own forward model to < 1e-12",
                worst12.ToString("E2"));

            bool refusedIncomplete = false;
            var incomplete = new VnaTwoPortErrorTerms
            {
                TrackingF = Complex.One, TrackingR = Complex.One,
                TransTrackingF = Complex.Zero, TransTrackingR = Complex.One
            };
            try { VnaErrorModel.ApplyTwelveTerm(incomplete, m11, m21, m12, m22, out c11, out c21, out c12, out c22); }
            catch (VnaCalibrationException) { refusedIncomplete = true; }
            SelfTestHost.Check(refusedIncomplete, "RF-V1: an incomplete 12-term box is refused");

            // Transmission calibration: a thru must calibrate to exactly +1.
            Complex iso = new Complex(0.004, 0.002);
            Complex thruMeas = new Complex(0.88, -0.18);
            var txCal = VnaErrorModel.SolveTransmission(thruMeas, thruMeas, VnaStandard.Thru("thru", Complex.One), iso, iso);
            Complex thruCal = VnaErrorModel.ApplyTransmissionForward(txCal, thruMeas);
            Complex sTrue21 = new Complex(0.5, 0.0);
            Complex dutCal = VnaErrorModel.ApplyTransmissionForward(txCal, iso + (thruMeas - iso) * sTrue21);
            SelfTestHost.Check((thruCal - Complex.One).Magnitude < 1e-12
                && (dutCal - sTrue21).Magnitude < 1e-12,
                "RF-V2: isolation+thru calibration turns a thru into +1 and a 0.5 DUT into 0.5",
                dutCal.ToString());

            // ---- The measurement engine, checked against physics.

            var p100 = RfVnaMeasurement.MeasureReflection(
                Capture(f, fs, n, 1.0, 0.0, 0.5, 0.0, 1.65, 1), 100.0, 50.0);
            SelfTestHost.Check(!p100.Absent && Math.Abs(p100.Value.Real - 1.0 / 3.0) < 1e-9
                && Math.Abs(p100.Value.Imaginary) < 1e-9,
                "RF-V3: 100 ohm behind a 100 ohm Rref reads S11 = 1/3 (the divider, not a guess)",
                p100.Value.ToString());

            var p50 = RfVnaMeasurement.MeasureReflection(
                Capture(f, fs, n, 1.0, 0.0, 0.5, 0.0, 1.65, 3), 50.0, 50.0);
            SelfTestHost.Check(!p50.Absent && Math.Abs(p50.Value.Real) < 1e-9
                && Math.Abs(p50.Value.Imaginary) < 1e-9,
                "RF-V3: a matched 50 ohm load reads S11 = exactly 0", p50.Value.ToString());

            var pOpen = RfVnaMeasurement.MeasureReflection(
                Capture(f, fs, n, 1.0, 0.0, 1.0, 0.0, 1.65, 5), 100.0, 50.0);
            SelfTestHost.Check(pOpen.Absent && pOpen.AbsentReason.Length > 0,
                "RF-V3: an open (H=1) is refused as ill-conditioned, not reported as a huge impedance",
                pOpen.AbsentReason);

            // Phase convention: -90 degrees of delay reads -90 degrees.
            var pDelay = RfVnaMeasurement.MeasureTransmission(
                Capture(f, fs, n, 1.0, 0.0, 1.0, -Math.PI / 2.0, 0.0, 7));
            SelfTestHost.Check(!pDelay.Absent
                && Math.Abs(pDelay.Value.Phase * 180.0 / Math.PI + 90.0) < 0.01
                && Math.Abs(pDelay.Value.Magnitude - 1.0) < 1e-6,
                "RF-V3: a -90 deg delayed response reads -90 deg with unity gain",
                (pDelay.Value.Phase * 180.0 / Math.PI).ToString("F3"));

            // Nyquist is a refusal, not an alias.
            var pNyquist = RfVnaMeasurement.MeasureTransmission(new VnaRawCapture
            {
                FreqHz = fs / 2.0, SampleRateHz = fs,
                ChannelA = Tone(fs / 2.0, fs, n, 1.0, 0.0, 0.0, 9),
                ChannelB = Tone(fs / 2.0, fs, n, 1.0, 0.0, 0.0, 10)
            });
            SelfTestHost.Check(pNyquist.Absent
                && pNyquist.AbsentReason.IndexOf("Nyquist", StringComparison.Ordinal) >= 0,
                "RF-V3: a tone at Nyquist is refused rather than aliased into a confident wrong answer");

            // Noise must show up as an uncertainty, not disappear.
            var pClean = RfVnaMeasurement.MeasureTransmission(new VnaRawCapture
            {
                FreqHz = f, SampleRateHz = fs, ChannelA = Tone(f, fs, n, 1.0, 0.0, 0.0, 11), ChannelB = Tone(f, fs, n, 1.0, 0.0, 0.0, 12)
            });
            var pNoisy = RfVnaMeasurement.MeasureTransmission(new VnaRawCapture
            {
                FreqHz = f, SampleRateHz = fs, ChannelA = ToneWithNoise(f, fs, n, 1.0, 0.05, 13), ChannelB = ToneWithNoise(f, fs, n, 1.0, 0.05, 14)
            });
            SelfTestHost.Check(pClean.FitResidual < 1e-9 && pNoisy.FitResidual > 1e-3,
                "RF-V3: the fit residual is ~0 for a clean capture and real for a noisy one",
                pClean.FitResidual.ToString("E2") + " / " + pNoisy.FitResidual.ToString("E3"));

            var noisyRecord = new VnaMeasurementResult
            {
                S21 = new[] { pNoisy },
                S11 = new[] { p100 }
            }.ToRecord(0, "S21 magnitude");
            SelfTestHost.Check(noisyRecord.Terms.Count == 1
                && !double.IsNaN(noisyRecord.CombinedStandardUncertainty),
                "RF-V3: a measured point carries a Type A uncertainty from its own residual");

            // Assembly: what was not measured stays absent.
            var freqs = new[] { f, 2.0 * f };
            var refl = new[]
            {
                Capture(f, fs, n, 1.0, 0.0, 0.5, 0.0, 1.65, 15),
                Capture(2.0 * f, fs, n, 1.0, 0.0, 0.5, 0.0, 1.65, 16)
            };
            var onlyRefl = RfVnaMeasurement.Assembly(refl, 100.0, null, 50.0, freqs);
            SParameterSet onePort = onlyRefl.ToSParameterSet();
            SelfTestHost.Check(onlyRefl.Ports == 1 && onlyRefl.S21.Length == 0
                && onePort.Ports == 1 && onePort.FreqHz.Length == 2,
                "RF-V4: a reflection-only run assembles a 1-port set, not a 2-port set with invented S21",
                onePort.Ports.ToString() + " port, " + onePort.FreqHz.Length + " points");

            var tx = new[] { Capture(f, fs, n, 1.0, 0.0, 0.5, -Math.PI / 4.0, 0.0, 17) };
            var both = RfVnaMeasurement.Assembly(refl, 100.0, tx, 50.0, freqs);
            SelfTestHost.Check(both.Ports == 2 && both.S21.Length == 1,
                "RF-V4: adding a transmission capture makes it a 2-port measurement");

            SelfTestHost.Check(onlyRefl.Coverage.IndexOf("coupler", StringComparison.OrdinalIgnoreCase) >= 0,
                "RF-V4: the coverage note states why S11 needs a coupler or bridge, in the data itself");

            // No frequency ceiling: the engine must accept a point far above any
            // hardware band, because the band belongs to the device, not to this code.
            var pHigh = RfVnaMeasurement.MeasureTransmission(new VnaRawCapture
            {
                FreqHz = 2.4e9, SampleRateHz = 9.6e9,
                ChannelA = Tone(1000.0, 9600.0, 512, 1.0, 0.0, 0.0, 19),   // f/fs held constant
                ChannelB = Tone(1000.0, 9600.0, 512, 0.5, 0.0, 0.0, 20)
            });
            SelfTestHost.Check(!pHigh.Absent && Math.Abs(pHigh.Value.Magnitude - 0.5) < 1e-4,
                "RF-V4: a 2.4 GHz point is measured with no frequency ceiling in the engine",
                pHigh.Value.Magnitude.ToString("F6"));
        }
    }
}
