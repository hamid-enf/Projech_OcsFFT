// =====================================================================
// ENF OcsFFT — Core / Fft / FftEngine.cs
// ---------------------------------------------------------------------------
// Host-side FFT engine (Phase 5, stage 5.1): iterative radix-2
// Cooley-Tukey in double precision, power-of-two lengths.
//
// Role per the ROADMAP Phase-5 decision gate: this is the C# MIRROR of
// the FFTA library's analysis semantics for UI-critical paths (FFTA =
// the C/CMSIS library in libs/FFT_lib, whose capability catalogue is
// FftaCapabilities.cs). Conventions are FFTA-aligned so results agree
// with the library and the H7 device when those paths go live:
//   * forward:  X[k] = sum_n x[n]·e^(-2πi·k·n/N)      (unscaled)
//   * inverse:  x[n] = (1/N)·sum_k X[k]·e^(+2πi·k·n/N)
//   * lengths:  powers of two only (radix-2; documented, not hidden).
// A bit-exact cross-verification harness against FFTA runs when the
// native library is integrated (stage 5.3).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class FftEngine
    {
        /// <summary>True when n is a power of two (and positive).</summary>
        public static bool IsPowerOfTwo(int n)
        {
            return n > 0 && (n & (n - 1)) == 0;
        }

        /// <summary>Smallest power of two >= n.</summary>
        public static int NextPowerOfTwo(int n)
        {
            if (n <= 1) return 1;
            int p = 1;
            while (p < n)
            {
                p <<= 1;
                if (p <= 0) throw new ArgumentOutOfRangeException("n", "Value too large for a power-of-two length.");
            }
            return p;
        }

        /// <summary>
        /// In-place forward complex FFT. re/im hold the signal on entry
        /// and the unscaled transform on return. Length must be a power
        /// of two.
        /// </summary>
        public static void Forward(double[] re, double[] im)
        {
            Transform(re, im, -1.0);
        }

        /// <summary>
        /// In-place inverse complex FFT (includes the 1/N scaling, so
        /// Inverse(Forward(x)) == x). Length must be a power of two.
        /// </summary>
        public static void Inverse(double[] re, double[] im)
        {
            Transform(re, im, +1.0);
            int n = re.Length;
            for (int i = 0; i < n; i++)
            {
                re[i] /= n;
                im[i] /= n;
            }
        }

        // ------------------------------------------------------------------
        // Iterative radix-2 Cooley-Tukey (bit-reversal + butterflies).
        // ------------------------------------------------------------------
        private static void Transform(double[] re, double[] im, double sign)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            if (re.Length != im.Length)
                throw new ArgumentException("re and im must have the same length.");
            int n = re.Length;
            if (!IsPowerOfTwo(n))
                throw new ArgumentException("FFT length must be a power of two, got " + n + ".");

            // Bit-reversal permutation.
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                while ((j & bit) != 0)
                {
                    j ^= bit;
                    bit >>= 1;
                }
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }

            // Butterflies, bottom-up.
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = sign * 2.0 * Math.PI / len;
                double wr = Math.Cos(ang);
                double wi = Math.Sin(ang);
                int half = len >> 1;
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1.0, ci = 0.0;
                    for (int k = 0; k < half; k++)
                    {
                        int a = i + k;
                        int b = a + half;
                        double tr = re[b] * cr - im[b] * ci;
                        double ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }
    }
}
