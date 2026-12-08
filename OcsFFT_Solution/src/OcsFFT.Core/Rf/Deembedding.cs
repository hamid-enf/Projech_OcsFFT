// =====================================================================
// ENF OcsFFT — Core / Rf / Deembedding.cs
// ---------------------------------------------------------------------
// LX-13.5: 2-port ABCD cascade fixture de-embedding and 1-port SOLT
// 3-term error-box correction (Directivity, Source Match, Tracking).
// =====================================================================

using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    public static class Deembedding
    {
        /// <summary>Convert 2x2 S-parameters at reference z0 to 2x2 ABCD matrix.</summary>
        public static Complex[,] StoAbcd(Complex[,] s, double z0 = 50.0)
        {
            Validate2x2(s, z0);
            Complex s11 = s[0, 0], s12 = s[0, 1], s21 = s[1, 0], s22 = s[1, 1];
            if (s21.Magnitude < 1e-18) throw new ArgumentException("S21 is zero; ABCD conversion is singular.");

            // RFA-18 (RF audit): the determinant was allocated and never read; the
            // equivalence comment below shows A is computed from the raw products.
            Complex twoS21 = 2.0 * s21;

            Complex a = ((1.0 + s11) * (1.0 - s22) + s12 * s21) / twoS21;
            Complex b = z0 * ((1.0 + s11) * (1.0 + s22) - s12 * s21) / twoS21;
            Complex c = ((1.0 - s11) * (1.0 - s22) - s12 * s21) / (z0 * twoS21);
            Complex d = ((1.0 - s11) * (1.0 + s22) + s12 * s21) / twoS21;
            // Equivalence check: A=(1+s11-s22-(s11*s22-s12*s21))/(2*s21) when the terms group identically:
            // (1+s11)(1-s22)+s12*s21 = 1 + s11 - s22 - s11*s22 + s12*s21
            var abcd = new Complex[2, 2];
            abcd[0, 0] = a;
            abcd[0, 1] = b;
            abcd[1, 0] = c;
            abcd[1, 1] = d;
            return abcd;
        }

        /// <summary>Convert 2x2 ABCD matrix back to 2x2 S-parameters at reference z0.</summary>
        public static Complex[,] AbcdToS(Complex[,] abcd, double z0 = 50.0)
        {
            Validate2x2(abcd, z0);
            Complex a = abcd[0, 0], b = abcd[0, 1], c = abcd[1, 0], d = abcd[1, 1];
            Complex bz = b / z0;
            Complex cz = c * z0;
            Complex denom = a + bz + cz + d;
            if (denom.Magnitude < 1e-18) throw new ArgumentException("ABCD denominator is zero.");

            var s = new Complex[2, 2];
            s[0, 0] = (a + bz - cz - d) / denom;
            s[0, 1] = 2.0 * (a * d - b * c) / denom;
            s[1, 0] = 2.0 / denom;
            s[1, 1] = (-a + bz - cz + d) / denom;
            return s;
        }

        /// <summary>Remove left (fixA) and right (fixB) 2-port fixtures from measured S:
        /// ABCD_dut = inv(ABCD_fixA) * ABCD_meas * inv(ABCD_fixB).</summary>
        public static Complex[,] RemoveFixtures(Complex[,] meas, Complex[,] fixA, Complex[,] fixB, double z0 = 50.0)
        {
            Complex[,] mAbcd = StoAbcd(meas, z0);
            Complex[,] aAbcd = StoAbcd(fixA, z0);
            Complex[,] bAbcd = StoAbcd(fixB, z0);

            Complex[,] invA = Invert2x2(aAbcd);
            Complex[,] invB = Invert2x2(bAbcd);
            Complex[,] dutAbcd = Multiply2x2(Multiply2x2(invA, mAbcd), invB);
            return AbcdToS(dutAbcd, z0);
        }

        /// <summary>1-port SOLT error correction: S_dut = (S_meas - E_D) / (E_R + E_S * (S_meas - E_D)).</summary>
        public static Complex ApplySolt1Port(Complex sMeas, Complex eDirectivity, Complex eSourceMatch, Complex eReflectionTracking)
        {
            if (IsNonFinite(sMeas) || IsNonFinite(eDirectivity) || IsNonFinite(eSourceMatch) || IsNonFinite(eReflectionTracking))
                throw new ArgumentException("SOLT inputs must be finite complex values.");
            Complex num = sMeas - eDirectivity;
            Complex den = eReflectionTracking + eSourceMatch * num;
            if (den.Magnitude < 1e-18) throw new ArgumentException("SOLT correction denominator is zero.");
            Complex res = num / den;
            if (IsNonFinite(res)) throw new InvalidOperationException("SOLT correction produced non-finite result.");
            return res;
        }

        /// <summary>De-embed a full 2-port sweep without aborting on singular stop-band bins (|S21| &lt; 1e-18).</summary>
        public static DeembedSweepResult RemoveFixturesSweep(SParameterSet meas, SParameterSet fixA, SParameterSet fixB)
        {
            if (meas == null) throw new ArgumentNullException("meas");
            if (fixA == null) throw new ArgumentNullException("fixA");
            if (fixB == null) throw new ArgumentNullException("fixB");
            if (meas.Ports != 2 || fixA.Ports != 2 || fixB.Ports != 2)
                throw new ArgumentException("2-port S-parameter sets are required for fixture de-embedding.");
            if (meas.FreqHz == null || meas.FreqHz.Length == 0)
                throw new ArgumentException("Measured sweep frequency grid is empty.", "meas");
            if (fixA.FreqHz == null || fixA.FreqHz.Length == 0)
                throw new ArgumentException("Fixture A frequency grid is empty.", "fixA");
            if (fixB.FreqHz == null || fixB.FreqHz.Length == 0)
                throw new ArgumentException("Fixture B frequency grid is empty.", "fixB");

            double z0 = (meas.RefZ != null && meas.RefZ.Length > 0) ? meas.RefZ[0] : 50.0;
            SParameterSet measNorm = EnsureUniformRefZ(meas, z0);
            SParameterSet fixANorm = EnsureUniformRefZ(fixA, z0);
            SParameterSet fixBNorm = EnsureUniformRefZ(fixB, z0);

            int fCount = measNorm.FreqHz.Length;
            var outS = new Complex[fCount, 2, 2];
            var failed = new System.Collections.Generic.List<int>();
            var validMask = new bool[fCount];
            var outOfCoverage = new bool[fCount];
            var reasons = new string[fCount];

            double aMin = fixANorm.FreqHz[0], aMax = fixANorm.FreqHz[fixANorm.FreqHz.Length - 1];
            double bMin = fixBNorm.FreqHz[0], bMax = fixBNorm.FreqHz[fixBNorm.FreqHz.Length - 1];

            for (int f = 0; f < fCount; f++)
            {
                double freq = measNorm.FreqHz[f];
                bool outside = freq < aMin || freq > aMax || freq < bMin || freq > bMax;
                outOfCoverage[f] = outside;
                if (outside)
                {
                    failed.Add(f);
                    reasons[f] = "Out of fixture coverage (extrapolation disallowed)";
                    outS[f, 0, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 0, 1] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 1] = new Complex(double.NaN, double.NaN);
                    continue;
                }

                Complex[,] mMat = Slice2x2(measNorm, f);
                Complex[,] aMat = Interpolate2x2(fixANorm, freq);
                Complex[,] bMat = Interpolate2x2(fixBNorm, freq);

                if (mMat[1, 0].Magnitude < 1e-18 || aMat[1, 0].Magnitude < 1e-18 || bMat[1, 0].Magnitude < 1e-18)
                {
                    failed.Add(f);
                    reasons[f] = "Singular S21 (< 1e-18)";
                    outS[f, 0, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 0, 1] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 1] = new Complex(double.NaN, double.NaN);
                    continue;
                }
                try
                {
                    Complex[,] dMat = RemoveFixtures(mMat, aMat, bMat, z0);
                    if (IsNonFinite(dMat[0, 0]) || IsNonFinite(dMat[0, 1]) || IsNonFinite(dMat[1, 0]) || IsNonFinite(dMat[1, 1]))
                        throw new InvalidOperationException("Non-finite de-embedded S-parameter.");
                    outS[f, 0, 0] = dMat[0, 0];
                    outS[f, 0, 1] = dMat[0, 1];
                    outS[f, 1, 0] = dMat[1, 0];
                    outS[f, 1, 1] = dMat[1, 1];
                    validMask[f] = true;
                    reasons[f] = "Valid";
                }
                catch (Exception ex)
                {
                    failed.Add(f);
                    reasons[f] = ex.Message;
                    outS[f, 0, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 0] = new Complex(double.NaN, double.NaN);
                    outS[f, 0, 1] = new Complex(double.NaN, double.NaN);
                    outS[f, 1, 1] = new Complex(double.NaN, double.NaN);
                }
            }

            return new DeembedSweepResult
            {
                Dut = new SParameterSet
                {
                    Ports = 2,
                    RefZ = new[] { z0, z0 },
                    FreqHz = (double[])measNorm.FreqHz.Clone(),
                    S = outS,
                    Comment = failed.Count == 0 ? "De-embedded DUT" : "De-embedded DUT (partial/failed bins)"
                },
                FailedIndices = failed.ToArray(),
                ValidMask = validMask,
                OutOfCoverageMask = outOfCoverage,
                FailureReasons = reasons
            };
        }

        private static SParameterSet EnsureUniformRefZ(SParameterSet s, double targetZ0)
        {
            if (s.RefZ == null || s.RefZ.Length == 0) return s;
            bool match = true;
            for (int p = 0; p < s.Ports; p++)
            {
                double rz = p < s.RefZ.Length ? s.RefZ[p] : s.RefZ[0];
                if (Math.Abs(rz - targetZ0) > 1e-9 * Math.Max(1.0, targetZ0))
                {
                    match = false;
                    break;
                }
            }
            return match ? s : TouchstoneParser.Renormalize(s, targetZ0);
        }

        private static bool IsNonFinite(Complex c)
        {
            return double.IsNaN(c.Real) || double.IsNaN(c.Imaginary)
                || double.IsInfinity(c.Real) || double.IsInfinity(c.Imaginary);
        }

        private static Complex[,] Slice2x2(SParameterSet s, int f)
        {
            return new Complex[2, 2]
            {
                { s.S[f, 0, 0], s.S[f, 0, 1] },
                { s.S[f, 1, 0], s.S[f, 1, 1] }
            };
        }

        private static Complex[,] Interpolate2x2(SParameterSet s, double freqHz)
        {
            int n = s.FreqHz.Length;
            if (n == 1 || freqHz <= s.FreqHz[0]) return Slice2x2(s, 0);
            if (freqHz >= s.FreqHz[n - 1]) return Slice2x2(s, n - 1);
            for (int i = 0; i < n - 1; i++)
            {
                if (freqHz >= s.FreqHz[i] && freqHz <= s.FreqHz[i + 1])
                {
                    double t = (freqHz - s.FreqHz[i]) / Math.Max(1e-18, s.FreqHz[i + 1] - s.FreqHz[i]);
                    return new Complex[2, 2]
                    {
                        { InterpolateComplexPolar(s.S[i, 0, 0], s.S[i + 1, 0, 0], t), InterpolateComplexPolar(s.S[i, 0, 1], s.S[i + 1, 0, 1], t) },
                        { InterpolateComplexPolar(s.S[i, 1, 0], s.S[i + 1, 1, 0], t), InterpolateComplexPolar(s.S[i, 1, 1], s.S[i + 1, 1, 1], t) }
                    };
                }
            }
            return Slice2x2(s, n - 1);
        }

        private static Complex InterpolateComplexPolar(Complex a, Complex b, double t)
        {
            double ma = a.Magnitude, mb = b.Magnitude;
            if (ma < 1e-9 || mb < 1e-9) return a + t * (b - a);
            double pa = Math.Atan2(a.Imaginary, a.Real);
            double pb = Math.Atan2(b.Imaginary, b.Real);
            double dp = pb - pa;
            while (dp > Math.PI) dp -= 2.0 * Math.PI;
            while (dp < -Math.PI) dp += 2.0 * Math.PI;
            double m = ma + t * (mb - ma);
            double p = pa + t * dp;
            return Complex.FromPolarCoordinates(m, p);
        }

        private static Complex[,] Invert2x2(Complex[,] m)
        {
            Complex det = m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0];
            double normSq = m[0, 0].Magnitude * m[1, 1].Magnitude + m[0, 1].Magnitude * m[1, 0].Magnitude;
            if (det.Magnitude < 1e-18 || (normSq > 0.0 && det.Magnitude / normSq < 1e-12))
                throw new InvalidOperationException("Ill-conditioned or singular 2x2 ABCD matrix.");
            var inv = new Complex[2, 2];
            inv[0, 0] = m[1, 1] / det;
            inv[0, 1] = -m[0, 1] / det;
            inv[1, 0] = -m[1, 0] / det;
            inv[1, 1] = m[0, 0] / det;
            return inv;
        }

        private static Complex[,] Multiply2x2(Complex[,] a, Complex[,] b)
        {
            var r = new Complex[2, 2];
            r[0, 0] = a[0, 0] * b[0, 0] + a[0, 1] * b[1, 0];
            r[0, 1] = a[0, 0] * b[0, 1] + a[0, 1] * b[1, 1];
            r[1, 0] = a[1, 0] * b[0, 0] + a[1, 1] * b[1, 0];
            r[1, 1] = a[1, 0] * b[0, 1] + a[1, 1] * b[1, 1];
            return r;
        }

        private static void Validate2x2(Complex[,] m, double z0)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (m.GetLength(0) != 2 || m.GetLength(1) != 2)
                throw new ArgumentException("Expected a 2x2 complex matrix.");
            if (!(z0 > 0.0)) throw new ArgumentOutOfRangeException("z0");
        }
    }

    public sealed class DeembedSweepResult
    {
        public SParameterSet Dut;
        public int[] FailedIndices = new int[0];
        public bool[] ValidMask = new bool[0];
        public bool[] OutOfCoverageMask = new bool[0];
        public string[] FailureReasons = new string[0];
    }

    public sealed class SoltErrorTerms
    {
        public double[] FreqHz = new double[0];
        public Complex[] Directivity = new Complex[0];
        public Complex[] SourceMatch = new Complex[0];
        public Complex[] ReflectionTracking = new Complex[0];
    }

    public sealed class SoltStandards
    {
        public SParameterSet OpenMeasured;
        public SParameterSet ShortMeasured;
        public SParameterSet LoadMeasured;
        public Complex OpenIdeal = Complex.One;
        public Complex ShortIdeal = -Complex.One;
        public Complex LoadIdeal = Complex.Zero;
    }

    /// <summary>1-port 3-term SOLT error-box solver: S_meas = eD + (eR * Gamma) / (1 - eS * Gamma).</summary>
    public static class SoltCalibration
    {
        public static SoltErrorTerms Solve(SoltStandards std)
        {
            if (std == null || std.OpenMeasured == null || std.ShortMeasured == null || std.LoadMeasured == null)
                throw new ArgumentNullException("std");
            int n = std.OpenMeasured.FreqHz.Length;
            if (n == 0 || std.ShortMeasured.FreqHz.Length != n || std.LoadMeasured.FreqHz.Length != n)
                throw new ArgumentException("Open, Short, and Load sweeps must have matching non-empty frequency grids.");

            for (int k = 0; k < n; k++)
            {
                double fO = std.OpenMeasured.FreqHz[k];
                double fS = std.ShortMeasured.FreqHz[k];
                double fL = std.LoadMeasured.FreqHz[k];
                double tol = 1e-6 * Math.Max(1.0, Math.Abs(fO));
                if (Math.Abs(fO - fS) > tol || Math.Abs(fO - fL) > tol)
                    throw new ArgumentException("Open, Short, and Load frequency grids do not match at bin " + k + ".");
            }

            var ed = new Complex[n];
            var es = new Complex[n];
            var er = new Complex[n];

            Complex gO = std.OpenIdeal;
            Complex gS = std.ShortIdeal;
            Complex gL = std.LoadIdeal;

            for (int k = 0; k < n; k++)
            {
                Complex mO = std.OpenMeasured.S[k, 0, 0];
                Complex mS = std.ShortMeasured.S[k, 0, 0];
                Complex mL = std.LoadMeasured.S[k, 0, 0];

                // Linear 3x3 system:
                // eD + Gamma_i * (Gamma_i * eS * m_i ...):
                // m_i = eD + eS * Gamma_i * m_i - Delta_e * Gamma_i   where Delta_e = eD*eS - eR
                Complex[,] A =
                {
                    { Complex.One, gO * mO, -gO },
                    { Complex.One, gS * mS, -gS },
                    { Complex.One, gL * mL, -gL }
                };
                Complex[] b = { mO, mS, mL };
                Complex[] sol = Solve3x3(A, b);
                ed[k] = sol[0];
                es[k] = sol[1];
                er[k] = ed[k] * es[k] - sol[2];
            }

            return new SoltErrorTerms
            {
                FreqHz = (double[])std.OpenMeasured.FreqHz.Clone(),
                Directivity = ed,
                SourceMatch = es,
                ReflectionTracking = er
            };
        }

        public static SParameterSet Apply1Port(SParameterSet meas, SoltErrorTerms err)
        {
            if (meas == null) throw new ArgumentNullException("meas");
            if (err == null) throw new ArgumentNullException("err");
            int n = meas.FreqHz.Length;
            if (err.FreqHz.Length != n) throw new ArgumentException("Frequency grid length mismatch.");
            for (int k = 0; k < n; k++)
            {
                double tol = 1e-6 * Math.Max(1.0, Math.Abs(err.FreqHz[k]));
                if (Math.Abs(meas.FreqHz[k] - err.FreqHz[k]) > tol)
                    throw new ArgumentException("Measured frequency grid does not match calibration grid at bin " + k + ".");
            }
            var outS = (Complex[,,])meas.S.Clone();
            for (int k = 0; k < n; k++)
            {
                // ApplySolt1Port uses S_dut = (S_meas - eD) / (eR + eS*(S_meas - eD))
                // Notice in S_meas = eD + eR*G/(1 - eS*G): G = (S_meas - eD) / (eR + eS*(S_meas - eD))
                outS[k, 0, 0] = Deembedding.ApplySolt1Port(meas.S[k, 0, 0], err.Directivity[k], err.SourceMatch[k], err.ReflectionTracking[k]);
            }
            return new SParameterSet
            {
                Ports = meas.Ports,
                RefZ = (double[])meas.RefZ.Clone(),
                FreqHz = (double[])meas.FreqHz.Clone(),
                S = outS,
                Comment = meas.Ports > 1
                    ? "1-port SOLT calibrated (S11 only; multiport transmission terms uncalibrated)"
                    : "SOLT-calibrated"
            };
        }

        private static Complex[] Solve3x3(Complex[,] a, Complex[] b)
        {
            var aug = new Complex[3, 4];
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) aug[r, c] = a[r, c];
                aug[r, 3] = b[r];
            }
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++)
                {
                    if (aug[r, col].Magnitude > aug[piv, col].Magnitude) piv = r;
                }
                if (aug[piv, col].Magnitude < 1e-18)
                    throw new InvalidOperationException("Singular SOLT calibration matrix (standards degenerate).");
                if (piv != col)
                {
                    for (int c = col; c < 4; c++)
                    {
                        Complex tmp = aug[col, c];
                        aug[col, c] = aug[piv, c];
                        aug[piv, c] = tmp;
                    }
                }
                Complex d = aug[col, col];
                for (int c = col; c < 4; c++) aug[col, c] /= d;
                for (int r = 0; r < 3; r++)
                {
                    if (r == col) continue;
                    Complex f = aug[r, col];
                    for (int c = col; c < 4; c++) aug[r, c] -= f * aug[col, c];
                }
            }
            return new[] { aug[0, 3], aug[1, 3], aug[2, 3] };
        }
    }
}
