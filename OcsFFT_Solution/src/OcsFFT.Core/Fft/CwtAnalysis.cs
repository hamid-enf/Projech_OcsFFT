// =====================================================================
// ENF OcsFFT — Core / Fft / CwtAnalysis.cs
// ---------------------------------------------------------------------
// R196 (batch 6 of the scan harvest, gap B4): THE MORLET SCALOGRAM —
// the scan's finding: MATLAB and REW ship wavelet spectrograms; we had
// the STFT spectrogram only. This is the continuous wavelet transform
// half: the Morlet wavelet (ω0 = 6, the standard).
//
// R40 (the V2 audit's S14-07): the transform's three laws.
//   (a) THE FFT CORRELATION — W(b) = IFFT(FFT(x)·conj(FFT(ψ))) at
//       L = pow2 ≥ N + half(kernel): mathematically the SAME sum as
//       the old direct dot product (pinned against it, rel < 1e-9) at
//       O(S·L log L) instead of O(S·N·kernel). The old direct pass was
//       ~1.4e10 MACs at the worst legal setting (96 scales × 32768
//       samples) — tens of seconds. The pad law is exact: L ≥ N + half
//       keeps every negative-tap read inside x's zero pad; L == N
//       wraps the kernel's tail onto real samples (the mirror pins the
//       break).
//   (b) THE 1/a L1 NORMALIZATION — the Morlet response to an
//       equal-amplitude tone grows ∝ a, so the un-normalized heat
//       brightened 20·log10(a) dB toward the coarse rows (≈ 6 dB per
//       octave): a flat spectrum read as "low frequencies louder".
//       The kernel now carries 1/a; two equal-amplitude tones an
//       octave apart read within 1 dB (pinned). The ridge positions
//       (argmax) are per-row constants away — the R196 pins ride on.
//   (c) THE CONE OF INFLUENCE — CwtResult.CoiSamples[m] = √2·a (the
//       Torrence-Compo e-folding): within that many samples of an edge
//       the correlation is missing kernel mass and the reading is
//       untrustworthy. The window draws the cone; the analysis reports
//       it.
//
// THE CONTRACT (the twin of mirror_r196.py's C pins):
//   * the scale-frequency map: f(a) = ω0·fs/(2π·a) — a pure formula,
//     exact; the scales run a = 4·2^(m/voices), m = 0..octaves·voices
//     − 1 (4 samples at the finest scale — the two-samples bench
//     rule's wavelet cousin);
//   * a tone built EXACTLY at a scale's map frequency peaks on that
//     scale (the neighbours sit a quarter-octave away);
//   * a delta's scalogram peaks at EXACTLY the delta's time on every
//     scale (the Morlet envelope is symmetric — the correlation of a
//     delta with a symmetric kernel is the kernel itself);
//   * the chirp ridge tracks the TRUE instantaneous frequency (the
//     quadratic-phase lesson: f_inst = f1 + 2·(f2−f1)·i/n) within one
//     voice.
//
// HONEST SCOPE (R40 amendment): the magnitude IS L1-normalized (the
// 1/a in the kernel — equal-amplitude tones read equal across scales);
// the view half owns the colour floor. The pins ride the ridge
// (argmax), which a per-row constant never moves.
//
// Refusals (ArgumentException, the messages exact — mirror C5):
//   "The scalogram needs at least 16 samples."
//   "The sample rate must be positive."
//   "The octaves must sit between 1 and 8."
//   "The voices per octave must sit between 1 and 12."
//   "The largest wavelet needs at least N samples, got M."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The Morlet scalogram: one magnitude-squared row per
    /// scale, the scale-frequency map alongside.</summary>
    public sealed class CwtResult
    {
        /// <summary>The scales, samples (4·2^(m/voices)).</summary>
        public double[] ScaleSamples = new double[0];
        /// <summary>Each scale's map frequency, Hz (ω0·fs/2πa).</summary>
        public double[] FrequencyHz = new double[0];
        /// <summary>|W(a, b)|² per (scale, time).</summary>
        public double[,] MagnitudeSq = new double[0, 0];
        /// <summary>S14-07: the cone of influence per scale — √2·a
        /// samples (the Torrence-Compo e-folding). Within that many
        /// samples of either edge the correlation is missing kernel
        /// mass (the zero pad) and the reading is untrustworthy.</summary>
        public double[] CoiSamples = new double[0];
        /// <summary>The sample rate the transform ran at.</summary>
        public double SampleRateHz;
        /// <summary>Time of column zero, in seconds relative to the input origin.</summary>
        public double TimeOriginSec;
    }

    /// <summary>The Morlet continuous wavelet transform.</summary>
    public static class CwtAnalysis
    {
        /// <summary>The Morlet central frequency (the standard).</summary>
        public const double Omega0 = 6.0;

        /// <summary>The scale-frequency map: f(a) = ω0·fs/(2π·a).</summary>
        public static double ScaleFrequencyHz(double scaleSamples,
            double sampleRateHz)
        {
            return Omega0 * sampleRateHz / (2.0 * Math.PI * scaleSamples);
        }

        /// <summary>Analyze: one magnitude-squared row per scale of
        /// a = 4·2^(m/voices), the direct correlation.</summary>
        public static CwtResult Analyze(double[] samples,
            double sampleRateHz, int octaves, int voices)
        {
            if (samples == null || samples.Length < 16)
            {
                throw new ArgumentException(
                    "The scalogram needs at least 16 samples.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (octaves < 1 || octaves > 8)
            {
                throw new ArgumentException(
                    "The octaves must sit between 1 and 8.");
            }
            if (voices < 1 || voices > 12)
            {
                throw new ArgumentException(
                    "The voices per octave must sit between 1 and 12.");
            }
            int n = samples.Length;
            int scaleCount = octaves * voices;
            var result = new CwtResult();
            result.SampleRateHz = sampleRateHz;
            result.ScaleSamples = new double[scaleCount];
            result.FrequencyHz = new double[scaleCount];
            result.CoiSamples = new double[scaleCount];
            for (int m = 0; m < scaleCount; m++)
            {
                result.ScaleSamples[m] = 4.0
                    * Math.Pow(2.0, m / (double)voices);
                result.FrequencyHz[m] = ScaleFrequencyHz(
                    result.ScaleSamples[m], sampleRateHz);
                result.CoiSamples[m] = Math.Sqrt(2.0) * result.ScaleSamples[m];
            }
            double largest = result.ScaleSamples[scaleCount - 1];
            int need = 2 * KernelHalf(largest) + 1;
            if (need > n)
            {
                throw new ArgumentException("The largest wavelet needs at "
                    + "least " + need.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " samples, got " + n.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                    + ".");
            }
            result.MagnitudeSq = new double[scaleCount, n];

            // S14-07a: the FFT correlation. L >= n + half(max) — the pad
            // law (a smaller L wraps the kernel's negative taps onto real
            // samples). The signal transforms ONCE; each scale transforms
            // its own (wrapped, 1/a-normalized) kernel, and the product
            // X·conj(K) inverts to W(b) at [0..n-1] — the same sum the
            // direct dot product computed (the equivalence is pinned).
            int hmax = KernelHalf(largest);
            int len = FftEngine.NextPowerOfTwo(n + hmax);
            var xr = new double[len];
            var xi = new double[len];
            Array.Copy(samples, xr, n);
            FftEngine.Forward(xr, xi);
            var kr = new double[len];
            var ki = new double[len];
            var pr = new double[len];
            var pi = new double[len];
            for (int m = 0; m < scaleCount; m++)
            {
                double a = result.ScaleSamples[m];
                int half = KernelHalf(a);
                Array.Clear(kr, 0, len);
                Array.Clear(ki, 0, len);
                for (int j = -half; j <= half; j++)
                {
                    double t = j / a;
                    // S14-07b: the 1/a L1 normalization rides the kernel
                    double env = Math.Exp(-0.5 * t * t) / a;
                    int idx = j >= 0 ? j : len + j;
                    kr[idx] = env * Math.Cos(Omega0 * t);
                    ki[idx] = env * Math.Sin(Omega0 * t);
                }
                FftEngine.Forward(kr, ki);
                // P = X * conj(K)
                for (int k = 0; k < len; k++)
                {
                    pr[k] = xr[k] * kr[k] + xi[k] * ki[k];
                    pi[k] = xi[k] * kr[k] - xr[k] * ki[k];
                }
                FftEngine.Inverse(pr, pi);
                for (int b = 0; b < n; b++)
                {
                    result.MagnitudeSq[m, b] = pr[b] * pr[b] + pi[b] * pi[b];
                }
            }
            return result;
        }

        /// <summary>The kernel's half width — the Gaussian truncation
        /// at 1e-4 of the peak (sqrt(2·ln(1e4)) ≈ 4.292 scales).</summary>
        private static int KernelHalf(double scaleSamples)
        {
            return (int)Math.Ceiling(
                scaleSamples * Math.Sqrt(2.0 * Math.Log(1.0 / 1e-4)));
        }
    }
}
