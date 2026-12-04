// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaTwoPortTests.cs
// ---------------------------------------------------------------------
// The 12-term two-port calibration, tested against a box whose terms are
// KNOWN and ASYMMETRIC — port 1 and port 2 differ in every term. A
// symmetric test box would have hidden the two bugs this file found:
//
//   1. The load match was copied from the far port's source match. That
//      is only true for a perfect thru; here it was 8.2e-2 wrong.
//   2. The closed form for the load match omitted the (1 + eS*n11)
//      factor. That was 4.9e-3 wrong, and its own "verification" passed
//      because the test kept only ONE direction and never compared the
//      reverse port at all.
//
// Both were caught by a test that measures a DUT through the box and
// asks for the DUT back. That is the only test that can catch them.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaTwoPortTests
    {
        private static void ForwardOnePort(Complex dir, Complex src, Complex trk, Complex g, out Complex m)
        {
            m = dir + trk * g / (Complex.One - src * g);
        }

        public static void Run()
        {
            SelfTestHost.Section("RF VNA two-port: 12-term solve against a known asymmetric box");

            var truth = new VnaTwoPortErrorTerms
            {
                DirectivityF = new Complex(0.030, -0.020), SourceMatchF = new Complex(0.080, 0.050),
                TrackingF = new Complex(0.920, -0.100), LoadMatchF = new Complex(0.060, -0.030),
                TransTrackingF = new Complex(0.880, -0.150),
                DirectivityR = new Complex(0.025, 0.018), SourceMatchR = new Complex(0.090, -0.040),
                TrackingR = new Complex(0.910, 0.120), LoadMatchR = new Complex(0.055, 0.025),
                TransTrackingR = new Complex(0.870, 0.140)
            };
            Complex thru = new Complex(0.94, -0.15);   // a real thru: lossy and with phase

            Complex mO1, mS1, mL1, mO2, mS2, mL2;
            ForwardOnePort(truth.DirectivityF, truth.SourceMatchF, truth.TrackingF, Complex.One, out mO1);
            ForwardOnePort(truth.DirectivityF, truth.SourceMatchF, truth.TrackingF, -Complex.One, out mS1);
            ForwardOnePort(truth.DirectivityF, truth.SourceMatchF, truth.TrackingF, Complex.Zero, out mL1);
            ForwardOnePort(truth.DirectivityR, truth.SourceMatchR, truth.TrackingR, Complex.One, out mO2);
            ForwardOnePort(truth.DirectivityR, truth.SourceMatchR, truth.TrackingR, -Complex.One, out mS2);
            ForwardOnePort(truth.DirectivityR, truth.SourceMatchR, truth.TrackingR, Complex.Zero, out mL2);

            Complex m11, m21, m12, m22;
            VnaErrorModel.ForwardTwelveTerm(truth, Complex.Zero, thru, thru, Complex.Zero,
                out m11, out m21, out m12, out m22);

            var point = new VnaTwoPortCalPoint
            {
                FreqHz = 1e6,
                HasOpen = true, HasShort = true, HasLoad = true,
                HasOpen2 = true, HasShort2 = true, HasLoad2 = true,
                HasThru21 = true, HasThru12 = true, HasIsolation = true,
                MeasuredOpen = mO1, MeasuredShort = mS1, MeasuredLoad = mL1,
                MeasuredOpen2 = mO2, MeasuredShort2 = mS2, MeasuredLoad2 = mL2,
                ThruMeasured11 = m11, ThruMeasured21 = m21,
                ThruMeasured12 = m12, ThruMeasured22 = m22,
                ThruTrue21 = thru, ThruTrue12 = thru
            };

            var cal = new RfVnaTwoPortCalibration();
            VnaTwoPortSolveReport report = cal.Solve(new[] { point });
            SelfTestHost.Check(report.SolvedPoints == 1,
                "RF-T1: a frequency with both ports' OSL and a two-way thru solves",
                report.SolvedPoints + " solved" + (report.Skipped.Count > 0 ? "; " + report.Skipped[0] : ""));

            if (report.SolvedPoints == 1)
            {
                VnaTwoPortErrorTerms t = cal.Points[0].Terms;
                // Every term, including the two the first draft got wrong.
                SelfTestHost.Check(
                    (t.DirectivityF - truth.DirectivityF).Magnitude < 1e-12
                    && (t.SourceMatchF - truth.SourceMatchF).Magnitude < 1e-12
                    && (t.TrackingF - truth.TrackingF).Magnitude < 1e-12
                    && (t.LoadMatchF - truth.LoadMatchF).Magnitude < 1e-12
                    && (t.TransTrackingF - truth.TransTrackingF).Magnitude < 1e-12,
                    "RF-T1: all five forward terms recovered from measured standards",
                    "eLf error " + (t.LoadMatchF - truth.LoadMatchF).Magnitude.ToString("E2"));

                SelfTestHost.Check(
                    (t.DirectivityR - truth.DirectivityR).Magnitude < 1e-12
                    && (t.SourceMatchR - truth.SourceMatchR).Magnitude < 1e-12
                    && (t.TrackingR - truth.TrackingR).Magnitude < 1e-12
                    && (t.LoadMatchR - truth.LoadMatchR).Magnitude < 1e-12
                    && (t.TransTrackingR - truth.TransTrackingR).Magnitude < 1e-12,
                    "RF-T1: all five reverse terms recovered on an ASYMMETRIC board",
                    "eRr error " + (t.TrackingR - truth.TrackingR).Magnitude.ToString("E2"));

                // The test that catches a wrong closed form.
                var s11 = new Complex(0.35, -0.42);
                var s21 = new Complex(0.55, 0.30);
                var s12 = new Complex(0.50, 0.25);
                var s22 = new Complex(-0.20, 0.15);
                Complex a, b, c, d;
                VnaErrorModel.ForwardTwelveTerm(truth, s11, s21, s12, s22, out a, out b, out c, out d);
                Complex c11, c21, c12, c22;
                cal.ApplyAt(1e6, a, b, c, d, 1.0, out c11, out c21, out c12, out c22);
                double worst = Math.Max(
                    Math.Max((c11 - s11).Magnitude, (c21 - s21).Magnitude),
                    Math.Max((c12 - s12).Magnitude, (c22 - s22).Magnitude));
                SelfTestHost.Check(worst < 1e-12,
                    "RF-T1: a DUT measured through the box comes back to its true S-parameters",
                    worst.ToString("E2"));
            }

            // ---- Refusals: the solver must not fill a gap with an assumption.
            var port1Only = new VnaTwoPortCalPoint
            {
                FreqHz = 1e6,
                HasOpen = true, HasShort = true, HasLoad = true,
                HasThru21 = true, HasThru12 = true,
                MeasuredOpen = mO1, MeasuredShort = mS1, MeasuredLoad = mL1,
                MeasuredOpen2 = mO2, MeasuredShort2 = mS2, MeasuredLoad2 = mL2,
                ThruTrue21 = thru, ThruTrue12 = thru
            };
            VnaTwoPortSolveReport r2 = new RfVnaTwoPortCalibration().Solve(new[] { port1Only });
            SelfTestHost.Check(r2.SolvedPoints == 0 && r2.Skipped.Count == 1
                && r2.Skipped[0].IndexOf("port 2", StringComparison.Ordinal) >= 0,
                "RF-T2: no port-2 standards means no solve, not an assumed symmetric board",
                r2.Skipped.Count > 0 ? r2.Skipped[0] : "(nothing skipped)");

            var oneWay = new VnaTwoPortCalPoint
            {
                FreqHz = 1e6,
                HasOpen = true, HasShort = true, HasLoad = true,
                HasOpen2 = true, HasShort2 = true, HasLoad2 = true,
                HasThru21 = true, HasThru12 = false,
                ThruTrue21 = thru, ThruTrue12 = thru
            };
            VnaTwoPortSolveReport r3 = new RfVnaTwoPortCalibration().Solve(new[] { oneWay });
            SelfTestHost.Check(r3.SolvedPoints == 0 && r3.Skipped.Count == 1
                && r3.Skipped[0].IndexOf("BOTH", StringComparison.Ordinal) >= 0,
                "RF-T2: a thru measured in one direction only is refused",
                r3.Skipped.Count > 0 ? r3.Skipped[0] : "(nothing skipped)");

            // ---- An ideal thru is a stated assumption, never a silent one.
            var ideal = new VnaTwoPortCalPoint
            {
                FreqHz = 1e6,
                HasOpen = true, HasShort = true, HasLoad = true,
                HasOpen2 = true, HasShort2 = true, HasLoad2 = true,
                HasThru21 = true, HasThru12 = true,
                MeasuredOpen = mO1, MeasuredShort = mS1, MeasuredLoad = mL1,
                MeasuredOpen2 = mO2, MeasuredShort2 = mS2, MeasuredLoad2 = mL2,
                ThruMeasured11 = m11, ThruMeasured21 = m21,
                ThruMeasured12 = m12, ThruMeasured22 = m22,
                ThruTrue21 = Complex.One, ThruTrue12 = Complex.One
            };
            VnaTwoPortSolveReport r4 = new RfVnaTwoPortCalibration().Solve(new[] { ideal });
            SelfTestHost.Check(r4.AssumedIdealThru && r4.Warnings.Count > 0,
                "RF-T3: leaving the thru ideal is reported, not assumed in silence",
                r4.Warnings.Count > 0 ? r4.Warnings[0].Substring(0, 58) + "..." : "no warning issued");

            // ---- Certification: only an unseen standard can certify.
            var cert = new RfVnaTwoPortCalibration();
            cert.Solve(new[] { point });
            SelfTestHost.Check(!cert.IsCertified, "RF-T3: solved is not the same as certified");

            var q11 = new Complex(0.20, 0.00);
            var q21 = new Complex(0.60, 0.10);
            var q12 = new Complex(0.60, 0.10);
            var q22 = new Complex(0.10, 0.00);
            Complex w, x, y, z;
            VnaErrorModel.ForwardTwelveTerm(truth, q11, q21, q12, q22, out w, out x, out y, out z);
            cert.AddCheck(1e6, q11, q21, q12, q22, w, x, y, z);
            SelfTestHost.Check(cert.IsCertified,
                "RF-T3: an unseen standard that agrees certifies the calibration");

            var bad = new RfVnaTwoPortCalibration();
            bad.Solve(new[] { point });
            bad.AddCheck(1e6, q11, q21, q12, q22, w, x * 1.1, y, z);   // 10 % wrong
            SelfTestHost.Check(!bad.IsCertified,
                "RF-T3: a check standard that disagrees refuses certification");

            // ---- Applying with no solve must throw rather than pass data through.
            bool refused = false;
            try
            {
                Complex s1, s2, s3, s4;
                new RfVnaTwoPortCalibration().ApplyAt(1e6, Complex.Zero, Complex.Zero, Complex.Zero, Complex.Zero,
                    1.0, out s1, out s2, out s3, out s4);
            }
            catch (VnaCalibrationException) { refused = true; }
            SelfTestHost.Check(refused, "RF-T3: correcting with no solved calibration throws");
        }
    }
}
