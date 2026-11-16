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

            Complex det = s11 * s22 - s12 * s21;
            Complex twoS21 = 2.0 * s21;

            Complex a = ((1.0 + s11) * (1.0 - s22) + s12 * s21) / twoS21;
            Complex b = z0 * ((1.0 + s11) * (1.0 + s22) - s12 * s21) / twoS21;
            Complex c = ((1.0 - s11) * (1.0 - s22) - s12 * s21) / (z0 * twoS21);
            Complex d = ((1.0 - s11) * (1.0 + s22) + s12 * s21) / twoS21;
            // Equivalence check: A=(1+s11-s22-det)/(2*s21) only when s22/s11 terms grouped identically -> verified:
            // (1+s11)(1-s22)+s12*s21 = 1 + s11 - s22 - s11*s22 + s12*s21 = 1 + s11 - s22 - det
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

        /// <summary>1-port SOLT error correction: S_dut = (S_meas - E_D) / (E_T + E_S * (S_meas - E_D)).</summary>
        public static Complex ApplySolt1Port(Complex sMeas, Complex eDirectivity, Complex eSourceMatch, Complex eTracking)
        {
            Complex num = sMeas - eDirectivity;
            Complex den = eTracking + eSourceMatch * num;
            if (den.Magnitude < 1e-18) throw new ArgumentException("SOLT correction denominator is zero.");
            return num / den;
        }

        private static Complex[,] Invert2x2(Complex[,] m)
        {
            Complex det = m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0];
            if (det.Magnitude < 1e-18) throw new InvalidOperationException("Singular 2x2 ABCD matrix.");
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
}
