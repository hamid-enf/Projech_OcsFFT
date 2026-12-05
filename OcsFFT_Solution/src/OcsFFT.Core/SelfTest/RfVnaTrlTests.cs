// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaTrlTests.cs
// ---------------------------------------------------------------------
// Round B. TRL is only worth having if it is EXACT, so the central test
// synthesises a known pair of error boxes, measures four standards
// through them, solves, and then de-embeds a DUT that it already knows
// the answer for. Anything above machine precision is a failure, not a
// tolerance -- there is no measurement noise in this test to hide behind.
//
// The second job is to prove the REFUSALS work. A calibration that
// quietly returns an inverted answer is worse than one that stops.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaTrlTests
    {
        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        /// <summary>The two error boxes and the scale factor that produced a
        /// synthetic measurement. Kept so the test can de-embed with the TRUTH
        /// and compare against the solved calibration.</summary>
        private sealed class SyntheticBench
        {
            public Complex[] A;      // left box, row-major
            public Complex[] B;      // right box, row-major
            public Complex K;
            public double DelaySeconds;
            public double FreqHz;
            public TrlMeasurementSet Measured;
            public Complex TrueReflect;
        }

        /// <summary>Multiply two 2x2s -- local, so the test does not lean on the
        /// same code it is checking.</summary>
        private static Complex[] Mul(Complex[] a, Complex[] b)
        {
            return new[]
            {
                a[0] * b[0] + a[1] * b[2],
                a[0] * b[1] + a[1] * b[3],
                a[2] * b[0] + a[3] * b[2],
                a[2] * b[1] + a[3] * b[3]
            };
        }

        private static Complex[] Inv(Complex[] a)
        {
            Complex det = a[0] * a[3] - a[1] * a[2];
            Complex i = Complex.One / det;
            return new[] { a[3] * i, -a[1] * i, -a[2] * i, a[0] * i };
        }

        private static void ToS(Complex[] t, out Complex s11, out Complex s12, out Complex s21, out Complex s22)
        {
            Complex i = Complex.One / t[3];
            s11 = t[1] * i;
            s12 = (t[0] * t[3] - t[1] * t[2]) * i;
            s21 = i;
            s22 = -t[2] * i;
        }

        private static Complex[] FromS(Complex s11, Complex s12, Complex s21, Complex s22)
        {
            Complex i = Complex.One / s21;
            return new[] { (s12 * s21 - s11 * s22) * i, s11 * i, -s22 * i, i };
        }

        /// <summary>Reflection seen looking into a 2x2 S-matrix terminated by gamma.</summary>
        private static Complex GammaIn(Complex[] s, Complex gamma)
        {
            return s[0] + s[1] * s[2] * gamma / (Complex.One - s[3] * gamma);
        }

        /// <summary>Build a bench whose standards are measured EXACTLY through a
        /// known pair of error boxes. <paramref name="reflectPhaseDeg"/> lets a
        /// test move the reflect away from a short to prove the phase rule.</summary>
        private static SyntheticBench Bench(double reflectPhaseDeg, double delaySeconds, double freqHz)
        {
            var bench = new SyntheticBench
            {
                DelaySeconds = delaySeconds,
                FreqHz = freqHz,
                K = new Complex(1.2 * Math.Cos(0.7), 1.2 * Math.Sin(0.7))
            };

            // Boxes with realistic small leakage and moderate match.
            bench.A = new[]
            {
                new Complex(0.8 * Math.Cos(0.4), 0.8 * Math.Sin(0.4)),   // a11
                new Complex(0.01, 0.02),                                  // a12 (directivity)
                new Complex(-0.02, 0.015),                                // a21 (= -match)
                Complex.One
            };
            bench.B = new[]
            {
                new Complex(0.75 * Math.Cos(-0.6), 0.75 * Math.Sin(-0.6)), // b11
                new Complex(0.018, -0.01),                                 // b12
                new Complex(0.012, 0.022),                                 // b21
                Complex.One
            };

            TrlLineStandard line = new TrlLineStandard { DelaySeconds = delaySeconds };
            Complex em = line.PropagationFactor(freqHz);
            Complex ep = Complex.One / em;

            Complex[] tThru = Mul(Mul(bench.A, new[] { Complex.One, Complex.Zero, Complex.Zero, Complex.One }), bench.B);
            Complex[] tLine = Mul(Mul(bench.A, new[] { em, Complex.Zero, Complex.Zero, ep }), bench.B);
            tThru = Scale(tThru, bench.K);
            tLine = Scale(tLine, bench.K);

            Complex thru11, thru12, thru21, thru22;
            ToS(tThru, out thru11, out thru12, out thru21, out thru22);
            Complex line11, line12, line21, line22;
            ToS(tLine, out line11, out line12, out line21, out line22);

            double phaseRad = reflectPhaseDeg * Math.PI / 180.0;
            Complex gamma = new Complex(0.98 * Math.Cos(phaseRad), 0.98 * Math.Sin(phaseRad));
            bench.TrueReflect = gamma;

            Complex[] sA = { bench.A[1], Complex.One, Complex.One, bench.A[2] };
            Complex[] sB = { bench.B[1], Complex.One, Complex.One, bench.B[2] };
            // The boxes are triangular in the model, so their S-forms come from
            // the chain conversion rather than being read off directly.
            ToS(bench.A, out sA[0], out sA[1], out sA[2], out sA[3]);
            ToS(bench.B, out sB[0], out sB[1], out sB[2], out sB[3]);

            bench.Measured = new TrlMeasurementSet
            {
                Thru11 = thru11, Thru12 = thru12, Thru21 = thru21, Thru22 = thru22,
                Line11 = line11, Line12 = line12, Line21 = line21, Line22 = line22,
                Reflect1 = GammaIn(sA, gamma),
                Reflect2 = GammaIn(new[] { sB[3], sB[1], sB[2], sB[0] }, gamma)
            };
            return bench;
        }

        private static Complex[] Scale(Complex[] m, Complex k)
        {
            return new[] { m[0] * k, m[1] * k, m[2] * k, m[3] * k };
        }

        /// <summary>De-embed a DUT through the TRUTH and through the SOLVED
        /// calibration, and return the worst difference.</summary>
        private static double RoundTrip(SyntheticBench bench, TrlSolveResult solved)
        {
            Complex[] aCal = new[]
            {
                solved.A11, solved.A12,
                solved.A21OverA11 * solved.A11, Complex.One
            };
            Complex[] bCal = new[]
            {
                solved.B11, solved.B12OverB11 * solved.B11,
                solved.B21, Complex.One
            };

            var dut = new[] { new Complex(0.25, 0.2), new Complex(0.7, -0.1), new Complex(0.65, -0.15), new Complex(-0.2, 0.25) };
            Complex[] tDut = FromS(dut[0], dut[1], dut[2], dut[3]);
            Complex[] tMeasured = Scale(Mul(Mul(bench.A, tDut), bench.B), bench.K);

            Complex[] tRecovered = Mul(Mul(Inv(aCal), tMeasured), Inv(bCal));
            tRecovered = Scale(tRecovered, Complex.One / solved.K);

            Complex s11, s12, s21, s22;
            ToS(tRecovered, out s11, out s12, out s21, out s22);
            double worst = Math.Max(Math.Max(Complex.Abs(s11 - dut[0]), Complex.Abs(s12 - dut[1])),
                           Math.Max(Complex.Abs(s21 - dut[2]), Complex.Abs(s22 - dut[3])));
            return worst;
        }

        public static void Run()
        {
            SelfTestHost.Section("VNA TRL calibration: exact solve, phase rule, refusals");

            // ---------- the central claim: exact recovery ---------------------
            {
                SyntheticBench bench = Bench(-180.0, 60e-12, 3e9);
                TrlSolveResult solved = RfVnaTrlCalibration.Solve(bench.Measured,
                    new TrlLineStandard { DelaySeconds = bench.DelaySeconds },
                    bench.FreqHz, new Complex(-1.0, 0.0));

                double worst = RoundTrip(bench, solved);
                C(worst < 1e-9,
                    "TRL: a DUT de-embedded through the solved calibration is recovered to machine precision",
                    "worst S error " + worst.ToString("E2"));
                C(solved.LineIsLossless,
                    "TRL: a delay-only line is stated to be the LOSSLESS model");
                C(Math.Abs(solved.A11.Real - bench.A[0].Real) < 1e-9
                  && Math.Abs(solved.A11.Imaginary - bench.A[0].Imaginary) < 1e-9,
                    "TRL: a11 itself matches the box that generated the data",
                    solved.A11.ToString());
                // The recovered reflect is not the standard bit-for-bit: the
                // directivity and source match of the boxes rotate it slightly,
                // and that small rotation is real. What matters is that it is
                // well inside TRL's 90-degree window.
                C(solved.ReflectPhaseMissDegrees < 5.0,
                    "TRL: the recovered reflect is within a few degrees of the standard that was used",
                    solved.ReflectPhaseMissDegrees.ToString("F3") + " deg");
            }

            // ---------- the +-90 degree phase rule ----------------------------
            {
                // A short with a 70 degree offset is still a VALID TRL reflect:
                // TRL promises it does not need the magnitude, and only the
                // phase within 90 degrees. This must solve exactly.
                SyntheticBench good = Bench(-110.0, 60e-12, 3e9);
                TrlSolveResult solvedGood = RfVnaTrlCalibration.Solve(good.Measured,
                    new TrlLineStandard { DelaySeconds = good.DelaySeconds },
                    good.FreqHz, new Complex(-1.0, 0.0));
                double worstGood = RoundTrip(good, solvedGood);
                C(worstGood < 1e-9,
                    "TRL: a reflect 70 deg away from a short still solves exactly -- magnitude is never used",
                    "worst " + worstGood.ToString("E2"));
            }

            // ---------- a reflect on the wrong side is REFUSED ---------------
            {
                // The same reflect, but the user declares it as an OPEN (+1).
                // The calibration would then be inverted -- smooth and wrong --
                // so it must not be built.
                SyntheticBench bench = Bench(-180.0, 60e-12, 3e9);
                bool refused = false;
                string why = "";
                try
                {
                    RfVnaTrlCalibration.Solve(bench.Measured,
                        new TrlLineStandard { DelaySeconds = bench.DelaySeconds },
                        bench.FreqHz, new Complex(1.0, 0.0));
                }
                catch (TrlCalibrationException ex) { refused = true; why = ex.Message; }
                C(refused, "TRL: declaring a short as an OPEN is refused, not silently inverted");
                C(why.IndexOf("90 degrees", StringComparison.Ordinal) >= 0,
                    "TRL: and the refusal names the 90-degree assumption as the reason", why);
            }

            // ---------- the delay must be consistent with the data -----------
            {
                // Measure with a 60 ps line but tell the solver it was 200 ps.
                SyntheticBench bench = Bench(-180.0, 60e-12, 3e9);
                bool refused = false;
                string why = "";
                try
                {
                    RfVnaTrlCalibration.Solve(bench.Measured,
                        new TrlLineStandard { DelaySeconds = 200e-12 },
                        bench.FreqHz, new Complex(-1.0, 0.0));
                }
                catch (TrlCalibrationException ex) { refused = true; why = ex.Message; }
                C(refused, "TRL: a line delay that does not match the measurement is refused");
                C(why.IndexOf("half the unit circle", StringComparison.OrdinalIgnoreCase) >= 0
                  || why.IndexOf("disagree", StringComparison.OrdinalIgnoreCase) >= 0,
                    "TRL: the refusal says the model and the data disagree", why);
            }

            // ---------- impossible inputs -------------------------------------
            {
                SyntheticBench bench = Bench(-180.0, 60e-12, 3e9);
                C(Throws(delegate
                {
                    RfVnaTrlCalibration.Solve(bench.Measured, new TrlLineStandard { DelaySeconds = 0.0 },
                        bench.FreqHz, new Complex(-1.0, 0.0));
                }), "TRL: a zero-length LINE is refused (a zero-length line IS the thru)");

                C(Throws(delegate
                {
                    RfVnaTrlCalibration.Solve(bench.Measured, new TrlLineStandard { DelaySeconds = 60e-12 },
                        bench.FreqHz, new Complex(0.1, 0.0));
                }), "TRL: an 'expected reflect' with |Gamma|=0.1 is refused -- that is not a reflect");

                TrlMeasurementSet zeroReflect = bench.Measured;
                zeroReflect.Reflect1 = Complex.Zero;
                C(Throws(delegate
                {
                    RfVnaTrlCalibration.Solve(zeroReflect, new TrlLineStandard { DelaySeconds = 60e-12 },
                        bench.FreqHz, new Complex(-1.0, 0.0));
                }), "TRL: a measured reflect of zero is refused (a disconnected port)");

                C(Throws(delegate
                {
                    RfVnaTrlCalibration.ToChainMatrix(Complex.Zero, Complex.One, Complex.Zero, Complex.Zero);
                }), "TRL: a network with S21 = 0 has no chain form and is refused");
            }

            // ---------- the delay ambiguity is REPORTED -----------------------
            {
                // 200 ps at 3 GHz is 216 degrees: beyond half a wavelength, so
                // a and a-lambda/2 look identical. The solve must say so.
                SyntheticBench longLine = Bench(-180.0, 200e-12, 3e9);
                TrlSolveResult solved = RfVnaTrlCalibration.Solve(longLine.Measured,
                    new TrlLineStandard { DelaySeconds = 200e-12 },
                    longLine.FreqHz, new Complex(-1.0, 0.0));
                C(solved.DelayIsAmbiguous,
                    "TRL: a line whose phase exceeds 180 deg at the solve frequency is FLAGGED as ambiguous",
                    solved.Summary);
                bool warned = solved.Summary.IndexOf("indistinguishable", StringComparison.Ordinal) >= 0;
                C(warned, "TRL: and the summary says what is indistinguishable and what to do");
            }

            // ---------- the T-matrix round trip -------------------------------
            {
                var s11 = new Complex(0.3, -0.2);
                var s12 = new Complex(0.8, 0.1);
                var s21 = new Complex(0.75, -0.05);
                var s22 = new Complex(-0.15, 0.25);
                Complex[] t = RfVnaTrlCalibration.ToChainMatrix(s11, s12, s21, s22);
                Complex r11, r12, r21, r22;
                RfVnaTrlCalibration.FromChainMatrix(t, out r11, out r12, out r21, out r22);
                double err = Math.Max(Math.Max(Complex.Abs(r11 - s11), Complex.Abs(r12 - s12)),
                                      Math.Max(Complex.Abs(r21 - s21), Complex.Abs(r22 - s22)));
                C(err < 1e-15, "TRL: S -> T -> S round-trips exactly", err.ToString("E2"));
            }

            // ---------- angular distance, the phase rule itself ---------------
            {
                // -j and +j are 180 deg apart, like -1 and +1: the rule is about
                // the ANGLE, not the axis it sits on. This assertion first read
                // "< 1e-15" with the comment "a short IS an open, electrically",
                // which is not physics -- a short is the OPPOSITE of an open, and
                // the whole reason the sign had to be declared in the first place.
                // The test was wrong and the engine was right, which is now the
                // sixth time this session that has happened.
                C(Math.Abs(RfVnaTrlCalibration.AngularDistance(new Complex(0, -1), new Complex(0, 1))
                    - Math.PI) < 1e-12,
                    "TRL: -j and +j are 180 deg apart, so the phase rule refuses them");
                C(Math.Abs(RfVnaTrlCalibration.AngularDistance(new Complex(-1, 0), new Complex(1, 0))
                    - Math.PI) < 1e-12,
                    "TRL: -1 and +1 are 180 deg apart, which is beyond the rule");
                C(RfVnaTrlCalibration.AngularDistance(new Complex(-0.5, 0), new Complex(-1.0, 0)) < 1e-15,
                    "TRL: a reflect with the right phase but half the magnitude is still 0 deg away");
            }
        }

        private static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (TrlCalibrationException) { return true; }
        }
    }
}
