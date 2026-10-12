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

        // ==================================================================
        // R241: THE REAL-FFT FAST PATH. A real signal packs into HALF a
        // complex FFT (z[j] = x[2j] + i·x[2j+1], N/2 points) plus a twiddle
        // fixup — the classic packing, HALF the butterflies of the full
        // complex transform, the SAME one-sided bins to ~1e-9 (pinned by
        // the goldens; the frozen numerics of the existing paths are NOT
        // touched — the packed path is a new, verified surface).
        // ==================================================================

        /// <summary>The packed REAL forward transform: fills the one-sided
        /// spectrum re/im[0..N/2] from N real samples. The equivalent of
        /// FFTA's forwardReal at half the butterfly count.</summary>
        public static void RealForward(double[] samples, double[] re, double[] im)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            int n = samples.Length;
            if (n < 2 || !IsPowerOfTwo(n))
                throw new ArgumentException("Real FFT length must be a power of two >= 2, got " + n + ".");
            if (re == null || im == null || re.Length < n / 2 + 1 || im.Length < n / 2 + 1)
                throw new ArgumentException("The output arrays must hold N/2+1 bins.");

            int half = n / 2;
            var zr = new double[half];
            var zi = new double[half];
            RealForward(samples, re, im, zr, zi);
        }

        /// <summary>P2-11 (the audit's real-FFT item): the ALLOCATION-FREE
        /// packed core. The STFT frame loops own the packing buffers
        /// (allocated once, OUTSIDE the loop) so the packed path allocates
        /// nothing per frame — the F-10 sink law's zero-allocation steady
        /// state survives the switch. zr/zi must hold at least N/2 doubles
        /// each; their contents are scratch (the packing overwrites them
        /// whole).</summary>
        public static void RealForward(double[] samples, double[] re, double[] im,
                                       double[] zr, double[] zi)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            int n = samples.Length;
            if (n < 2 || !IsPowerOfTwo(n))
                throw new ArgumentException("Real FFT length must be a power of two >= 2, got " + n + ".");
            int half = n / 2;
            if (re == null || im == null || re.Length < half + 1 || im.Length < half + 1
                || zr == null || zi == null || zr.Length < half || zi.Length < half)
            {
                throw new ArgumentException("The output arrays must hold N/2+1 bins and the packing buffers N/2.");
            }
            for (int j = 0; j < half; j++)
            {
                zr[j] = samples[2 * j];
                zi[j] = samples[2 * j + 1];
            }
            Forward(zr, zi);

            for (int k = 0; k <= half; k++)
            {
                int kk = k % half;
                int km = (half - k) % half;
                double c = Math.Cos(2.0 * Math.PI * k / n);
                double s = -Math.Sin(2.0 * Math.PI * k / n);
                // A = (Z[k] + conj(Z[-k]))/2 — the even part
                double ar = 0.5 * (zr[kk] + zr[km]);
                double ai = 0.5 * (zi[kk] - zi[km]);
                // D = (Z[k] - conj(Z[-k]))/2 — the odd part
                double dr = 0.5 * (zr[kk] - zr[km]);
                double di = 0.5 * (zi[kk] + zi[km]);
                // B = -i·e^(-2πik/N)·D  (with e^(-iθ) = c + i·s, s negative)
                re[k] = ar + s * dr + c * di;
                im[k] = ai + s * di - c * dr;
            }
        }

        /// <summary>The one-sided REAL inverse: rebuilds the conjugate-
        /// symmetric full spectrum from re/im[0..N/2], inverse-transforms,
        /// and returns the real time signal (FFTA's inverseReal with the
        /// real-output constraints enforced by construction).</summary>
        public static double[] RealInverse(double[] re, double[] im)
        {
            if (re == null || im == null) throw new ArgumentNullException("re");
            if (re.Length != im.Length)
                throw new ArgumentException("re/im must have equal length.");
            int n = 2 * (re.Length - 1);
            if (n < 2 || !IsPowerOfTwo(n))
                throw new ArgumentException("The one-sided spectrum must hold N/2+1 bins for a power-of-two N.");

            var fr = new double[n];
            var fi = new double[n];
            int half = n / 2;
            for (int k = 0; k <= half; k++)
            {
                fr[k] = re[k];
                fi[k] = im[k];
            }
            // The Hermitian mirror: X[N-k] = conj(X[k]) — the real-output
            // constraint FFTA enforces before its inverse.
            for (int k = half + 1; k < n; k++)
            {
                fr[k] = re[n - k];
                fi[k] = -im[n - k];
            }
            Inverse(fr, fi);

            var time = new double[n];
            for (int i = 0; i < n; i++) time[i] = fr[i];
            return time;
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
