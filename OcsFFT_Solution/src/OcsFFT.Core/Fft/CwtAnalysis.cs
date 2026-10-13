// =====================================================================
// ENF OcsFFT — Core / Fft / CwtAnalysis.cs
// ---------------------------------------------------------------------
// R196 (batch 6 of the scan harvest, gap B4): THE MORLET SCALOGRAM —
// the scan's finding: MATLAB and REW ship wavelet spectrograms; we had
// the STFT spectrogram only. This is the continuous wavelet transform
// half: the Morlet wavelet (ω0 = 6, the standard), the direct
// correlation — the honest O(N·K) dot product, no FFT trick — at demo
// scale.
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
// HONEST SCOPE: the magnitude is UN-normalized (no 1/sqrt(a) energy
// correction) — the view half. The scales' rows are comparable as
// displayed heat, and the pins ride the ridge (argmax), which the
// normalization would not move (it is per-row constant). Stated in
// the window, never silently substituted.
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
        /// <summary>The sample rate the transform ran at.</summary>
        public double SampleRateHz;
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
            for (int m = 0; m < scaleCount; m++)
            {
                result.ScaleSamples[m] = 4.0
                    * Math.Pow(2.0, m / (double)voices);
                result.FrequencyHz[m] = ScaleFrequencyHz(
                    result.ScaleSamples[m], sampleRateHz);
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
            for (int m = 0; m < scaleCount; m++)
            {
                double a = result.ScaleSamples[m];
                int half = KernelHalf(a);
                var kr = new double[2 * half + 1];
                var ki = new double[2 * half + 1];
                for (int j = -half; j <= half; j++)
                {
                    double t = j / a;
                    double env = Math.Exp(-0.5 * t * t);
                    kr[j + half] = env * Math.Cos(Omega0 * t);
                    ki[j + half] = env * Math.Sin(Omega0 * t);
                }
                for (int b = 0; b < n; b++)
                {
                    double sr = 0, si = 0;
                    for (int j = -half; j <= half; j++)
                    {
                        int i = b + j;
                        if (i >= 0 && i < n)
                        {
                            // x[i] * conj(k): conj flips the imaginary sign
                            sr += samples[i] * kr[j + half];
                            si -= samples[i] * ki[j + half];
                        }
                    }
                    result.MagnitudeSq[m, b] = sr * sr + si * si;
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
