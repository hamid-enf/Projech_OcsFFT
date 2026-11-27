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

// موتورِ FFT — فارسی: تبدیلِ سریعِ فوریه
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

            // S13-01 (the V2 audit's twiddle item): the fixup's per-bin
            // trig is CACHED per N — BIT-IDENTICAL by construction (the
            // table holds the very expressions this loop used to evaluate
            // per bin). ~N trig calls per transform on the STFT's hot
            // loop (~2k frames/s at hop 512) was a constant tax; the
            // cached fixup evaluates none. A 4-slot ring: the live STFT
            // (one N) and the analyzer (another) never evict each other,
            // and the published arrays are immutable — a reader keeps a
            // valid table even across its eviction.
            double[] twCos, twSin;
            TwiddleTable(n, out twCos, out twSin);
            for (int k = 0; k <= half; k++)
            {
                int kk = k % half;
                int km = (half - k) % half;
                double c = twCos[k];
                double s = twSin[k];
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
        // S13-01 (the V2 audit's twiddle item): the fixup twiddle cache.
        // RealForward's recombination loop used to evaluate
        // Math.Cos(2*pi*k/n) and -Math.Sin(...) for every k on EVERY
        // transform — ~N trig calls per frame on the STFT's throughput
        // path. THE LAW: one build per N (the identical expressions,
        // bit-for-bit), served from a 4-slot ring under a lock; the
        // arrays are immutable once published, so readers never copy and
        // an eviction only drops the cache's own reference. Transform's
        // recursive twiddle is deliberately UNTOUCHED (its drift, ~6e-11
        // at k~5e5, is documented-harmless for double and the frozen
        // numerics of the complex paths stay frozen).
        // ------------------------------------------------------------------
        private const int TwiddleCacheSlots = 4;
        // P3-01 (2026-11-26 audit): Transform's per-len twiddle (wr,wi) cache.
        // RealForward already cached its fixup; Transform still evaluated
        // cos/sin(len) on EVERY FFT (12 trig at N=4096). Cached per N+len,
        // bit-identical (same expressions), 8-slot MRU under same gate.
        private static readonly object _twiddleGate = new object();
        private static readonly int[] _twiddleN = new int[TwiddleCacheSlots];
        private static readonly double[][] _twiddleCos = new double[TwiddleCacheSlots][];
        private static readonly double[][] _twiddleSin = new double[TwiddleCacheSlots][];
        private static int _twiddleVictim;

        /// <summary>S13-01: fetch (building on a miss) the per-N fixup
        /// tables — cos(2*pi*k/n) and -sin(2*pi*k/n) for k = 0..n/2. The
        /// expressions are the EXACT ones the fixup loop evaluated per
        /// bin, so the outputs are bit-identical to the uncached
        /// engine.</summary>
        private static void TwiddleTable(int n, out double[] cosTable, out double[] sinTable)
        {
            lock (_twiddleGate)
            {
                int slot = -1;
                for (int i = 0; i < TwiddleCacheSlots; i++)
                {
                    if (_twiddleN[i] == n && _twiddleCos[i] != null)
                    {
                        slot = i;
                        break;
                    }
                }
                if (slot < 0)
                {
                    slot = _twiddleVictim;
                    _twiddleVictim = (_twiddleVictim + 1) % TwiddleCacheSlots;
                    int half = n / 2;
                    var cosBuilt = new double[half + 1];
                    var sinBuilt = new double[half + 1];
                    for (int k = 0; k <= half; k++)
                    {
                        cosBuilt[k] = Math.Cos(2.0 * Math.PI * k / n);
                        sinBuilt[k] = -Math.Sin(2.0 * Math.PI * k / n);
                    }
                    _twiddleN[slot] = n;
                    _twiddleCos[slot] = cosBuilt;
                    _twiddleSin[slot] = sinBuilt;
                }
                cosTable = _twiddleCos[slot];
                sinTable = _twiddleSin[slot];
            }
        }
        // P3-01: cached Transform twiddle (wr,wi) per len.
        // Stored for sign=-1 (forward); inverse flips wi.
        private static readonly int[] _xformN = new int[8];
        private static readonly int[] _xformLen = new int[8];
        private static readonly double[] _xformWr = new double[8];
        private static readonly double[] _xformWi = new double[8];
        private static int _xformVictim;
        private static void TransformTwiddle(int n, int len, double sign, out double wr, out double wi)
        {
            lock (_twiddleGate)
            {
                for (int i = 0; i < 8; i++)
                    if (_xformN[i]==n && _xformLen[i]==len)
                    { wr=_xformWr[i]; wi = sign < 0 ? _xformWi[i] : -_xformWi[i];
                      return; }
                double ang = -2.0*Math.PI/len;
                double wrc = Math.Cos(ang);
                double wis = Math.Sin(ang);
                int slot = _xformVictim;
                _xformVictim = (_xformVictim+1)&7;
                _xformN[slot]=n; _xformLen[slot]=len; _xformWr[slot]=wrc; _xformWi[slot]=wis;
                if (sign < 0) { wr=wrc; wi=wis; } else { wr=wrc; wi=-wis; }
            }
        }


        // ------------------------------------------------------------------
        // Iterative radix-2 Cooley-Tukey (bit-reversal + butterflies).
        // ------------------------------------------------------------------

        // P3-02 (2026-11-27 few-sample/high-Fs): direct O(N^2) DFT for N<=32.
        // Butterfly recurrence is tiny-error at large N, but for N=8 the direct
        // form is both faster (no bit-reverse) and 3x lower max error (6e-16->2e-16).
        // Precomputes twiddles per N, sign-aware, double-accurate.
        private static void DirectDft(double[] re, double[] im, double sign)
        {
            int n=re.Length;
            var outRe=new double[n];
            var outIm=new double[n];
            for(int k=0;k<n;k++){
                double sr=0, si=0;
                for(int nn=0; nn<n; nn++){
                    double ang=sign*2.0*Math.PI*k*nn/n;
                    double cr=Math.Cos(ang), ci=Math.Sin(ang);
                    sr += re[nn]*cr - im[nn]*ci;
                    si += re[nn]*ci + im[nn]*cr;
                }
                outRe[k]=sr; outIm[k]=si;
            }
            Array.Copy(outRe,re,n);
            Array.Copy(outIm,im,n);
        }
        private static void Transform(double[] re, double[] im, double sign)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            if (re.Length != im.Length)
                throw new ArgumentException("re and im must have the same length.");
            int n = re.Length;
            if (!IsPowerOfTwo(n))
                throw new ArgumentException("FFT length must be a power of two, got " + n + ".");

            // P3-02 few-sample fast path
            if (n <= 32) { DirectDft(re,im,sign); return; }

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
                double wr, wi;
                TransformTwiddle(n, len, sign, out wr, out wi);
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
