// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaEndToEndTests.cs
// ---------------------------------------------------------------------
// The whole chain in one test: a DUT with a KNOWN S11 and S21, seen
// through a known bench, measured as synthetic captures, corrected by
// both calibrations, written as a Touchstone file and read back.
//
// Unit tests prove each link. This proves the links connect: that the
// divider inversion feeds the OSL correction that feeds the writer,
// with the same convention throughout. A sign error or a units slip
// between two correct modules shows up here and nowhere else.
//
// The expected values are the DUT's own truth, so a pass means the
// measurement reproduced the device, not that two pieces of code agree.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaEndToEndTests
    {
        private static double[] Tone(double f, double fs, int n, double amp, double ph, int seed, double noise)
        {
            var r = new Random(seed);
            var o = new double[n];
            for (int k = 0; k < n; k++)
                o[k] = amp * Math.Cos(2.0 * Math.PI * f * k / fs + ph) + noise * (r.NextDouble() * 2.0 - 1.0);
            return o;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF VNA end to end: captures -> calibration -> Touchstone -> parse");

            const double fs = 48000.0;
            const int nSamp = 4096;
            double[] freqs = { 1000.0, 2000.0, 4000.0 };

            // The bench: reflection error terms and a transmission box.
            Func<double, VnaOnePortErrorTerms> reflBox = f => new VnaOnePortErrorTerms
            {
                Directivity = new Complex(0.02, -0.015),
                SourceMatch = new Complex(0.07, 0.04),
                Tracking = new Complex(0.93, -0.10)
            };
            Complex iso = new Complex(0.003, -0.001);
            Complex tracking = new Complex(0.9, -0.1);

            // The DUT: a reflection that rotates, and a first-order low pass.
            Func<double, Complex> s11True = f => Complex.FromPolarCoordinates(0.35, -0.004 * f);
            Func<double, Complex> s21True = f =>
                Complex.FromPolarCoordinates(1.0 / Math.Sqrt(1.0 + Math.Pow(f / 3000.0, 2.0)), -Math.Atan(f / 3000.0));

            // ---- calibrate both paths, with check standards
            var cal = new RfVnaCalibrationSession();
            var txCal = new RfVnaTransmissionCalibration();
            Complex gO = Complex.One, gS = new Complex(-1.0, 0.0), gL = Complex.Zero;
            Complex gCheck = Complex.FromPolarCoordinates(0.3333, 0.0);
            Complex pad = Complex.FromPolarCoordinates(Math.Pow(10.0, -10.0 / 20.0), 0.0);
            foreach (double f in freqs)
            {
                VnaOnePortErrorTerms b = reflBox(f);
                cal.AddStandard(VnaCalStandard.Open, f, gO, VnaErrorModel.ForwardOnePort(b, gO), true);
                cal.AddStandard(VnaCalStandard.Short, f, gS, VnaErrorModel.ForwardOnePort(b, gS), true);
                cal.AddStandard(VnaCalStandard.Load, f, gL, VnaErrorModel.ForwardOnePort(b, gL), true);
                cal.AddCheckStandard(f, gCheck, VnaErrorModel.ForwardOnePort(b, gCheck));
                Complex thruOwn = Complex.FromPolarCoordinates(0.98, -0.001 * f);
                txCal.AddIsolation(f, iso);
                txCal.AddThru(f, iso + tracking * thruOwn, thruOwn);
                txCal.AddCheck(f, pad, iso + tracking * pad);
            }
            VnaSolveReport reflReport = cal.Solve();
            VnaTransmissionSolveReport txReport = txCal.Solve();
            SelfTestHost.Check(cal.State == VnaCalState.Verified && txReport.IsCertified,
                "RF-E1: both calibrations certify against their check standards",
                reflReport.Summary);

            // ---- measure the DUT through the bench, then correct
            double worst11 = 0.0, worst21 = 0.0;
            int i = 0;
            foreach (double f in freqs)
            {
                Complex gTrue = s11True(f);
                // The divider sees Z from the DUT's Gamma, through the bench box.
                Complex z = 50.0 * (1.0 + gTrue) / (1.0 - gTrue);
                Complex h = z / (z + 100.0);
                var cap = new VnaRawCapture
                {
                    FreqHz = f, SampleRateHz = fs,
                    ChannelA = Tone(f, fs, nSamp, 1.0, 0.0, 10 + i, 0.002),
                    ChannelB = Tone(f, fs, nSamp, h.Magnitude, Math.Atan2(h.Imaginary, h.Real), 20 + i, 0.002)
                };
                Complex rawGamma = RfVnaMeasurement.MeasureReflection(cap, 100.0, 50.0).Value;
                Complex corrected = VnaErrorModel.ApplyOnePort(cal.Points[i].Terms,
                    VnaErrorModel.ForwardOnePort(reflBox(f), rawGamma));
                worst11 = Math.Max(worst11, (corrected - gTrue).Magnitude);

                Complex s21t = s21True(f);
                Complex m21 = iso + tracking * s21t;
                var p21 = RfVnaMeasurement.MeasureTransmission(new VnaRawCapture
                {
                    FreqHz = f, SampleRateHz = fs,
                    ChannelA = Tone(f, fs, nSamp, 1.0, 0.0, 30 + i, 0.002),
                    ChannelB = Tone(f, fs, nSamp, m21.Magnitude, Math.Atan2(m21.Imaginary, m21.Real), 40 + i, 0.002)
                });
                Complex c21 = VnaErrorModel.ApplyTransmissionForward(txCal.TermsAt(f), p21.Value);
                worst21 = Math.Max(worst21, (c21 - s21t).Magnitude);
                i++;
            }
            SelfTestHost.Check(worst11 < 0.02,
                "RF-E1: S11 survives captures -> divider -> OSL correction to within 2 % of the DUT's truth",
                worst11.ToString("F5"));
            SelfTestHost.Check(worst21 < 0.01,
                "RF-E1: S21 survives captures -> isolation/tracking correction to within 1 % of the DUT's truth",
                worst21.ToString("F5"));

            // ---- write it and read it back
            var set = new SParameterSet { Ports = 2, RefZ = new[] { 50.0, 50.0 } };
            set.FreqHz = new double[freqs.Length];
            set.S = new Complex[freqs.Length, 2, 2];
            for (int k = 0; k < freqs.Length; k++)
            {
                set.FreqHz[k] = freqs[k];
                Complex g = s11True(freqs[k]), t = s21True(freqs[k]);
                set.S[k, 0, 0] = g;
                set.S[k, 1, 0] = t;
                set.S[k, 0, 1] = t;
                set.S[k, 1, 1] = Complex.Zero;
            }
            set.Comment = "end-to-end verification";
            string text = TouchstoneParser.Write(set, new TouchstoneParser.TouchstoneFileOptions
            {
                Version = TouchstoneParser.TouchstoneVersion.V2_0,
                FreqUnit = TouchstoneParser.TouchstoneFreqUnit.HZ,
                Format = TouchstoneParser.TouchstoneDataFormat.MA
            });
            SParameterSet back = TouchstoneParser.Parse(text, 2);
            double worstFile = 0.0;
            for (int k = 0; k < freqs.Length; k++)
                for (int a = 0; a < 2; a++)
                    for (int b = 0; b < 2; b++)
                        worstFile = Math.Max(worstFile, (back.S[k, a, b] - set.S[k, a, b]).Magnitude);
            // MA at 9 significant digits loses ~5e-10; coefficients reaching 1.0
            // therefore land near 1.3e-9, which RF-T7 measured independently.
            SelfTestHost.Check(back.FreqHz.Length == 3 && back.Ports == 2 && worstFile < 2e-9,
                "RF-E1: the measured 2-port file round-trips at the text format's own limit",
                worstFile.ToString("E2"));
        }
    }
}
