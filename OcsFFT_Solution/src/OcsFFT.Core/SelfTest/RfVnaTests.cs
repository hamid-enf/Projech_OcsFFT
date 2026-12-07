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

            // ---- Averaging: the phase-wrap trap and the 1/sqrt(n) claim.

            var wrap = new System.Collections.Generic.List<Complex>
            {
                Complex.FromPolarCoordinates(1.0, 179.0 * Math.PI / 180.0),
                Complex.FromPolarCoordinates(1.0, -179.0 * Math.PI / 180.0)
            };
            double wrapScatter;
            Complex wrapMean = VnaAveraging.Mean(wrap, out wrapScatter);
            SelfTestHost.Check(Math.Abs(Math.Abs(wrapMean.Phase * 180.0 / Math.PI) - 180.0) < 1e-6,
                "RF-V5: +179 and -179 degrees average to 180, not to 0 (phasor mean, not angle mean)",
                (wrapMean.Phase * 180.0 / Math.PI).ToString("F4"));

            SelfTestHost.Check(Math.Abs(RfVnaSweepPlanner.StandardErrorOfMean(0.4, 16) - 0.1) < 1e-12,
                "RF-V5: the standard error of the mean is sigma/sqrt(n): 0.4 over 16 is 0.1",
                RfVnaSweepPlanner.StandardErrorOfMean(0.4, 16).ToString("G6"));

            // Averaging noisy captures must land on the truth and report scatter.
            var noisyCaptures = new System.Collections.Generic.List<VnaRawCapture>();
            for (int i = 0; i < 16; i++)
                noisyCaptures.Add(new VnaRawCapture
                {
                    FreqHz = f, SampleRateHz = fs,
                    ChannelA = ToneWithNoise(f, fs, n, 1.0, 0.05, 100 + i),
                    ChannelB = ToneWithNoise(f, fs, n, 0.5, 0.05, 200 + i)
                });
            var averaged = VnaAveraging.AverageTransmission(noisyCaptures);
            SelfTestHost.Check(!averaged.Absent
                && Math.Abs(averaged.Value.Magnitude - 0.5) < 0.01
                && averaged.FitResidual > 0.0,
                "RF-V5: 16 averaged noisy captures recover 0.5 magnitude and report their own scatter",
                averaged.Value.Magnitude.ToString("F6") + " resid " + averaged.FitResidual.ToString("E3"));

            // ---- Planning: the ceiling is the device's, and it says so.

            var unlimited = new VnaDeviceLimits
            {
                MaxFrequencyHz = double.PositiveInfinity,
                SampleRatesHz = new[] { 48e3, 96e3, 192e3, 480e3, 1e6, 3e6 },
                MaxSamplesPerCapture = 262144
            };
            var planFastDevice = RfVnaSweepPlanner.Plan(new[] { 2.4e9 },
                new VnaDeviceLimits
                {
                    MaxFrequencyHz = double.PositiveInfinity,
                    SampleRatesHz = new[] { 48e3, 10e9 },
                    MaxSamplesPerCapture = 65536
                }, 0.01, 0.001, 64);
            SelfTestHost.Check(planFastDevice.MeasurableCount == 1,
                "RF-V5: a 10 GS/s device plans a 2.4 GHz point — the planner has no ceiling of its own",
                planFastDevice.Summary);

            var limited = new VnaDeviceLimits
            {
                MaxFrequencyHz = 500e3,
                SampleRatesHz = new[] { 48e3, 192e3, 1e6, 3e6 },
                MaxSamplesPerCapture = 262144
            };
            var planLimited = RfVnaSweepPlanner.Plan(new[] { 1e3, 100e3, 1e6 }, limited, 0.01, 0.001, 64);
            SelfTestHost.Check(planLimited.MeasurableCount == 2 && planLimited.Refusals.Count == 1
                && planLimited.Refusals[0].IndexOf("device reports", StringComparison.Ordinal) >= 0,
                "RF-V5: with a 500 kHz device the 1 MHz point is refused and the refusal blames the device",
                planLimited.Refusals.Count > 0 ? planLimited.Refusals[0] : "(none)");

            // Averages come from the stated noise, not from a constant.
            var planA = RfVnaSweepPlanner.Plan(new[] { 1e3 }, limited, 0.01, 0.0025, 64);
            var planB = RfVnaSweepPlanner.Plan(new[] { 1e3 }, limited, 0.01, 0.001, 64);
            SelfTestHost.Check(planA.Points[0].Averages == 16 && planB.Points[0].Averages == 64,
                "RF-V5: (0.01/0.0025)^2 = 16 averages, and a 10x tighter target hits the caller's cap of 64",
                planA.Points[0].Averages + " / " + planB.Points[0].Averages);

            double coherent = RfVnaSweepPlanner.NearestCoherentFrequency(1000.7, 48000.0, 4800);
            double cycles = 4800 * coherent / 48000.0;
            SelfTestHost.Check(Math.Abs(cycles - Math.Round(cycles)) < 1e-9
                && Math.Abs(coherent - 1000.7) < 5.0,
                "RF-V5: the nearest coherent frequency is a whole cycle count and stays near the request",
                coherent.ToString("F3"));

            // ---- Averaging through the engine's own Repeats field, so the board
            //      runner and the tests travel the same code path.

            var repeats = new System.Collections.Generic.List<VnaRawCapture>();
            for (int i = 0; i < 8; i++)
                repeats.Add(new VnaRawCapture
                {
                    FreqHz = f, SampleRateHz = fs,
                    ChannelA = ToneWithNoise(f, fs, n, 1.0, 0.05, 300 + i),
                    ChannelB = ToneWithNoise(f, fs, n, 0.6, 0.05, 400 + i)
                });
            VnaRawCapture firstOfMany = repeats[0];
            firstOfMany.Repeats = repeats.GetRange(1, repeats.Count - 1);
            VnaMeasuredPoint pAveraged = RfVnaMeasurement.MeasureTransmission(firstOfMany);
            SelfTestHost.Check(!pAveraged.Absent
                && Math.Abs(pAveraged.Value.Magnitude - 0.6) < 0.006
                && pAveraged.Samples == n * 8
                && pAveraged.FitResidual > 0.0,
                "RF-V6: 8 captures averaged through Repeats recover the gain, count every capture, and keep the noise visible",
                pAveraged.Value.Magnitude.ToString("F5") + " resid " + pAveraged.FitResidual.ToString("E3"));

            VnaRawCapture singleCap = new VnaRawCapture
            {
                FreqHz = f, SampleRateHz = fs,
                ChannelA = Tone(f, fs, n, 1.0, 0.0, 0.0, 500),
                ChannelB = Tone(f, fs, n, 0.6, -Math.PI / 4.0, 0.0, 501)
            };
            VnaMeasuredPoint pSingle = RfVnaMeasurement.MeasureTransmission(singleCap);
            SelfTestHost.Check(Math.Abs(pSingle.Value.Magnitude - 0.6) < 1e-6
                && pSingle.Samples == n
                && pSingle.Path.IndexOf("averaged", StringComparison.Ordinal) < 0,
                "RF-V6: a single capture takes the unaveraged path unchanged",
                pSingle.Path + " / " + pSingle.Samples);

            // ---- Calibration session: the state machine and the one check
            //      standard that can actually certify a 3-term calibration.

            var calFreqs = new[] { 1e3, 1e4, 1e5 };
            Func<double, VnaOnePortErrorTerms> boxAt = f => new VnaOnePortErrorTerms
            {
                Directivity = new Complex(0.02 + 0.001 * Math.Log10(f), -0.015),
                SourceMatch = new Complex(0.07, 0.04),
                Tracking = new Complex(0.93, -0.10)
            };
            Complex cO = Complex.One, cS = new Complex(-1.0, 0.0), cL = Complex.Zero;

            // A 3-term fit to its own three standards is EXACT by construction.
            // This is the fact that makes a self-residual meaningless, and it is
            // asserted here so nobody "improves" the check into one that passes.
            var selfFit = VnaErrorModel.SolveOnePort(
                VnaStandard.Open("o", cO), new Complex(0.9, 0.05),
                VnaStandard.Short("s", cS), new Complex(-0.9, -0.05),
                VnaStandard.Load("l", cL), new Complex(0.02, 0.01));
            SelfTestHost.Check(VnaErrorModel.Residual(selfFit,
                    new[] { VnaStandard.Open("o", cO), VnaStandard.Short("s", cS), VnaStandard.Load("l", cL) },
                    new[] { new Complex(0.9, 0.05), new Complex(-0.9, -0.05), new Complex(0.02, 0.01) }) < 1e-12,
                "RF-V7: a 3-term model fits ANY three standards exactly — its self-residual proves nothing");

            // A check standard it never saw DOES prove something.
            Complex gCheck = new Complex(0.3333, 0.0);
            var goodSession = new RfVnaCalibrationSession();
            foreach (double calF in calFreqs)
            {
                VnaOnePortErrorTerms b = boxAt(calF);
                goodSession.AddStandard(VnaCalStandard.Open, calF, cO, VnaErrorModel.ForwardOnePort(b, cO), true);
                goodSession.AddStandard(VnaCalStandard.Short, calF, cS, VnaErrorModel.ForwardOnePort(b, cS), true);
                goodSession.AddStandard(VnaCalStandard.Load, calF, cL, VnaErrorModel.ForwardOnePort(b, cL), true);
                goodSession.AddCheckStandard(calF, gCheck, VnaErrorModel.ForwardOnePort(b, gCheck));
            }
            VnaSolveReport goodReport = goodSession.Solve();
            SelfTestHost.Check(goodSession.State == VnaCalState.Verified
                && goodReport.PointsWithCheckStandard == 3
                && goodReport.WorstResidual < 1e-12,
                "RF-V7: a bench that predicts its check standard exactly is VERIFIED",
                goodSession.State + " worst " + goodReport.WorstResidual.ToString("E2"));

            var noCheck = new RfVnaCalibrationSession();
            foreach (double calF in calFreqs)
            {
                VnaOnePortErrorTerms b = boxAt(calF);
                noCheck.AddStandard(VnaCalStandard.Open, calF, cO, VnaErrorModel.ForwardOnePort(b, cO), true);
                noCheck.AddStandard(VnaCalStandard.Short, calF, cS, VnaErrorModel.ForwardOnePort(b, cS), true);
                noCheck.AddStandard(VnaCalStandard.Load, calF, cL, VnaErrorModel.ForwardOnePort(b, cL), true);
            }
            VnaSolveReport noCheckReport = noCheck.Solve();
            SelfTestHost.Check(noCheck.State == VnaCalState.Solved
                && noCheckReport.Summary.IndexOf("NO CHECK STANDARD", StringComparison.Ordinal) >= 0,
                "RF-V7: without a check standard the session says SOLVED and states it cannot certify itself",
                noCheck.State.ToString());

            var badSession = new RfVnaCalibrationSession();
            foreach (double calF in calFreqs)
            {
                double k = 1.0 + 0.15 * Math.Log10(calF / 1e3);
                badSession.AddStandard(VnaCalStandard.Open, calF, cO, new Complex(0.90 * k, 0.05), true);
                badSession.AddStandard(VnaCalStandard.Short, calF, cS, new Complex(-0.90, -0.05 * k), true);
                badSession.AddStandard(VnaCalStandard.Load, calF, cL, new Complex(0.02, 0.01), true);
                badSession.AddCheckStandard(calF, gCheck, new Complex(0.27 * k, 0.02));
            }
            VnaSolveReport badReport = badSession.Solve();
            SelfTestHost.Check(badSession.State == VnaCalState.SolvedButUnverified
                && badReport.WorstResidual > 0.02
                && badReport.Summary.IndexOf("FAILED its check", StringComparison.Ordinal) >= 0,
                "RF-V7: an inconsistent bench fails its check standard and is not certified",
                badReport.WorstResidual.ToString("F4"));

            // The state must not claim "Solved" before a solve has run.
            var measuredOnly = new RfVnaCalibrationSession();
            foreach (double calF in calFreqs)
            {
                measuredOnly.AddStandard(VnaCalStandard.Open, calF, cO, new Complex(0.9, 0.0), true);
                measuredOnly.AddStandard(VnaCalStandard.Short, calF, cS, new Complex(-0.9, 0.0), true);
                measuredOnly.AddStandard(VnaCalStandard.Load, calF, cL, new Complex(0.01, 0.0), true);
            }
            bool incompleteBeforeSolve = measuredOnly.State == VnaCalState.Incomplete && !measuredOnly.IsSolved;
            measuredOnly.Solve();
            bool solvedAfter = measuredOnly.State != VnaCalState.Incomplete;
            measuredOnly.AddStandard(VnaCalStandard.Load, 2e3, cL, new Complex(0.01, 0.0), true);
            SelfTestHost.Check(incompleteBeforeSolve && solvedAfter && !measuredOnly.IsSolved,
                "RF-V7: measured-but-unsolved is Incomplete, and a new standard invalidates the old solve",
                measuredOnly.State.ToString());

            // A calibrated measurement must land on the truth: 75 ohm -> Gamma 0.2.
            Complex gTrue75 = new Complex(0.2, 0.0);
            Complex calibratedFromSession;
            goodSession.ApplyAt(1e4, VnaErrorModel.ForwardOnePort(boxAt(1e4), gTrue75), 1.0, out calibratedFromSession);
            SelfTestHost.Check((calibratedFromSession - gTrue75).Magnitude < 1e-12,
                "RF-V7: a 75 ohm load calibrates to Gamma = 0.2 through the session",
                calibratedFromSession.ToString());

            // ---- Transmission calibration: the lossy thru trap.

            Complex txIso = new Complex(0.003, -0.001);
            Complex txTracking = new Complex(0.9, -0.1);
            Complex thruOwn = new Complex(0.955, -0.13);
            Complex mThru = txIso + txTracking * thruOwn;
            Complex txTrue21 = Complex.FromPolarCoordinates(0.5, -30.0 * Math.PI / 180.0);
            Complex mDut21 = txIso + txTracking * txTrue21;

            var txGood = new RfVnaTransmissionCalibration();
            txGood.AddIsolation(1e6, txIso);
            txGood.AddThru(1e6, mThru, thruOwn);
            txGood.Solve();
            Complex txCorr = VnaErrorModel.ApplyTransmissionForward(txGood.TermsAt(1e6), mDut21);
            // The measured error here is HALF AN ULP (5.55e-17 for a 0.5 value).
            // A complex multiply, add and divide round at most a couple of ulp, so
            // the tolerance is stated in ulp terms rather than pretending a tighter
            // bound is achievable.
            SelfTestHost.Check((txCorr - txTrue21).Magnitude < 1e-15,
                "RF-V8: stating the thru's real transmission recovers S21 exactly",
                txCorr.ToString());

            // The mistake this exists to prevent: treating the thru as ideal folds
            // the cable's loss into the correction and flatters every DUT.
            var txNaive = new RfVnaTransmissionCalibration();
            txNaive.AddIsolation(1e6, txIso);
            txNaive.AddThru(1e6, mThru, Complex.One);
            txNaive.Solve();
            Complex txWrong = VnaErrorModel.ApplyTransmissionForward(txNaive.TermsAt(1e6), mDut21);
            double optimisticDb = 20.0 * Math.Log10(txWrong.Magnitude / txTrue21.Magnitude);
            SelfTestHost.Check(optimisticDb > 0.2,
                "RF-V8: assuming an ideal thru reports the DUT ~0.3 dB better than it is",
                "+" + optimisticDb.ToString("F2") + " dB");

            // A known pad, measured but not solved, is what certifies the correction.
            Complex padTrue = Complex.FromPolarCoordinates(0.3162, -5.0 * Math.PI / 180.0);
            var txChecked = new RfVnaTransmissionCalibration();
            txChecked.AddIsolation(1e6, txIso);
            txChecked.AddThru(1e6, mThru, thruOwn);
            txChecked.AddCheck(1e6, padTrue, txIso + txTracking * padTrue);
            VnaTransmissionSolveReport txReport = txChecked.Solve();
            SelfTestHost.Check(txReport.CheckCount == 1 && txReport.IsCertified
                && txReport.WorstCheckResidual < 1e-12,
                "RF-V8: a known 10 dB pad certifies the transmission correction",
                txReport.Summary);

            var txBadCheck = new RfVnaTransmissionCalibration();
            txBadCheck.AddIsolation(1e6, txIso);
            txBadCheck.AddThru(1e6, mThru, thruOwn);
            txBadCheck.AddCheck(1e6, padTrue,
                txIso + txTracking * Complex.FromPolarCoordinates(0.36, -5.0 * Math.PI / 180.0));
            VnaTransmissionSolveReport txBadReport = txBadCheck.Solve();
            SelfTestHost.Check(!txBadReport.IsCertified && txBadReport.CheckCount == 1,
                "RF-V8: a pad that misses by 0.04 fails the check and the correction is not certified",
                txBadReport.WorstCheckResidual.ToString("F4"));

            // A check at a frequency the calibration never solved is NOT a check:
            // the old code silently pulled the NEAREST term and called the pad
            // "checked" — the exact mislabel RF-03 fixed.
            var txOffGrid = new RfVnaTransmissionCalibration();
            txOffGrid.AddIsolation(1e6, txIso);
            txOffGrid.AddThru(1e6, mThru, thruOwn);
            txOffGrid.AddCheck(7e6, padTrue, txIso + txTracking * padTrue);
            VnaTransmissionSolveReport txOffGridReport = txOffGrid.Solve();
            SelfTestHost.Check(!txOffGridReport.IsCertified && txOffGridReport.CheckCount == 0
                && txOffGridReport.Skipped.Count >= 1,
                "RF-V8: a pad measured at an unsolved frequency is skipped, not waved through",
                txOffGridReport.Skipped.Count > 0 ? txOffGridReport.Skipped[0] : "(none)");

            // Re-measuring a pad REPLACES the earlier reading (the stale one
            // must not survive invisibly and win the nearest-match race), and
            // registering new check data invalidates the stored verdict.
            var txRecheck = new RfVnaTransmissionCalibration();
            txRecheck.AddIsolation(1e6, txIso);
            txRecheck.AddThru(1e6, mThru, thruOwn);
            txRecheck.AddCheck(1e6, padTrue,
                txIso + txTracking * Complex.FromPolarCoordinates(0.36, -5.0 * Math.PI / 180.0));
            txRecheck.Solve();
            bool staleBefore = txRecheck.LastCheckCertified == false;
            txRecheck.AddCheck(1e6, padTrue, txIso + txTracking * padTrue);
            bool nulledAfterAdd = txRecheck.LastCheckCertified == null;
            VnaTransmissionSolveReport txRecheckReport = txRecheck.Solve();
            SelfTestHost.Check(staleBefore && nulledAfterAdd
                && txRecheck.LastCheckCertified == true && txRecheckReport.CheckCount == 1,
                "RF-V8: a re-measured pad replaces the old reading; the verdict stays null until re-solved, then certifies",
                "stale=" + staleBefore + " nulled=" + nulledAfterAdd
                    + " certified=" + (txRecheck.LastCheckCertified.HasValue ? txRecheck.LastCheckCertified.ToString() : "null")
                    + " checks=" + txRecheckReport.CheckCount);

            var txNoThru = new RfVnaTransmissionCalibration();
            txNoThru.AddIsolation(1e6, txIso);
            VnaTransmissionSolveReport txNoThruReport = txNoThru.Solve();
            SelfTestHost.Check(txNoThruReport.Skipped.Count == 1 && !txNoThruReport.IsCertified,
                "RF-V8: isolation without a thru solves nothing instead of guessing a tracking",
                txNoThruReport.Skipped.Count > 0 ? txNoThruReport.Skipped[0] : "(none)");

            // The inverse state is just as wrong and much quieter: a calibration
            // that has usable terms but reports IsSolved = false makes the window
            // skip the correction and print raw numbers under a solved
            // calibration. This check exists because that is exactly what
            // happened (IsSolved was set to "no terms", not "terms").
            SelfTestHost.Check(txGood.IsSolved && !txNoThru.IsSolved,
                "RF-V8: IsSolved is true with terms and false without — the window branches on it",
                "solved=" + txGood.IsSolved + ", no-thru solved=" + txNoThru.IsSolved);

            // ---- 2-port assembly: reciprocity is an assumption, so it must be asked for.

            var reflRun = RfVnaMeasurement.Assembly(
                new[] { Capture(f, fs, n, 1.0, 0.0, 0.5, 0.0, 1.65, 21) }, 100.0, null, 50.0, new[] { f });
            var txRun = RfVnaMeasurement.Assembly(null, 0.0,
                new[] { Capture(f, fs, n, 1.0, 0.0, 0.5, -Math.PI / 4.0, 0.0, 22) }, 50.0, new[] { f });
            SelfTestHost.Check(reflRun.S11.Length == 1 && reflRun.S21.Length == 0
                && txRun.S11.Length == 0 && txRun.S21.Length == 1,
                "RF-V9: each acquisition path leaves its unmeasured parameter array empty",
                "reflection S11/S21=" + reflRun.S11.Length + "/" + reflRun.S21.Length
                    + "; insertion S11/S21=" + txRun.S11.Length + "/" + txRun.S21.Length);

            bool refusedNoReciprocity = false;
            try
            {
                string ignored;
                RfVnaMeasurement.AssembleTwoPort(reflRun, txRun, 50.0, false, out ignored);
            }
            catch (InvalidOperationException) { refusedNoReciprocity = true; }
            SelfTestHost.Check(refusedNoReciprocity,
                "RF-V9: assembling a 2-port set without accepting the reciprocity assumption is refused");

            string statement;
            SParameterSet twoPort = RfVnaMeasurement.AssembleTwoPort(reflRun, txRun, 50.0, true, out statement);
            SelfTestHost.Check(twoPort.Ports == 2 && twoPort.FreqHz.Length == 1
                && Math.Abs(twoPort.S[0, 0, 1].Magnitude - twoPort.S[0, 1, 0].Magnitude) < 1e-12,
                "RF-V9: S12 is set equal to S21 only under the stated assumption",
                twoPort.S[0, 0, 1].ToString());

            SelfTestHost.Check(statement.IndexOf("S22 was NOT measured", StringComparison.Ordinal) >= 0
                && statement.IndexOf("reciprocal", StringComparison.Ordinal) >= 0
                && twoPort.Comment.IndexOf("S22 was NOT measured", StringComparison.Ordinal) >= 0,
                "RF-V9: the file's own comment says S22 was not measured — zero is not a matched port",
                statement);

            // A transmission point at a different frequency must not be paired.
            var farTx = RfVnaMeasurement.Assembly(null, 0.0,
                new[] { Capture(2.0 * f, fs, n, 1.0, 0.0, 0.5, 0.0, 0.0, 23) }, 50.0, new[] { 2.0 * f });
            string st2;
            SParameterSet mismatched = RfVnaMeasurement.AssembleTwoPort(reflRun, farTx, 50.0, true, out st2);
            SelfTestHost.Check(mismatched.S[0, 1, 0].Magnitude < 1e-15,
                "RF-V9: an S21 measured at another frequency is not paired with this S11",
                mismatched.S[0, 1, 0].ToString());
        }
    }
}
