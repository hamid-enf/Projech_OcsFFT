// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumAnalyzer.cs
// ---------------------------------------------------------------------------
// Block spectrum analysis, FFTA-aligned (capabilities: FftF32, Windows,
// PeakDetection, Harmonics, NoiseFloor, Rms, DcRemoval is reported not
// applied — DC is measured and shown, never silently removed).
//
// Pipeline (every number traces to real samples — nothing smoothed or
// invented silently):
//   samples (power-of-two block) -> window -> FFT ->
//   single-sided amplitude spectrum (CG-compensated) ->
//   measurements (fundamental, harmonics, THD, noise floor, DC, RMS).
//
// Honest-metrology notes (documented in the UI):
//   * bin resolution is fs/N — frequencies are quantized to it;
//   * the fundamental is the largest bin (peak detection, no sub-bin
//     interpolation in this stage — FFTA's PeakInterpolation arrives
//     with the native integration);
//   * THD covers harmonics 2..harmonicCount that fall below Nyquist;
//   * the noise floor is the MEDIAN of the single-sided dB spectrum —
//     a robust standard estimator that ignores a few strong tones.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Result of one spectrum analysis.</summary>
    public sealed class SpectrumResult
    {
        /// <summary>Analysis block length N (power of two).</summary>
        public int Length;
        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz;
        /// <summary>Window used.</summary>
        public WindowKind Window;

        /// <summary>Bin frequencies, k·fs/N (N/2+1 entries).</summary>
        public double[] Frequencies;
        /// <summary>Single-sided CG-compensated amplitudes (N/2+1 entries).</summary>
        public double[] Amplitudes;
        /// <summary>Amplitudes in dB (20·log10, floor -240 dB).</summary>
        public double[] Db;

        /// <summary>Full unscaled forward transform (editor/IFFT round-trip, stage 5.2).</summary>
        public double[] Re;
        /// <summary>Imaginary part of the same.</summary>
        public double[] Im;

        /// <summary>Measured DC offset (mean of the raw samples).</summary>
        public double DcOffset;
        /// <summary>RMS of the raw samples.</summary>
        public double TotalRms;
        /// <summary>Fundamental frequency (Hz) — largest non-DC bin.</summary>
        public double FundamentalHz;
        /// <summary>Fundamental amplitude.</summary>
        public double FundamentalAmplitude;
        /// <summary>Harmonic amplitudes, index h-2 = harmonic 2..harmonicCount (0 when above Nyquist).</summary>
        public double[] HarmonicAmplitudes;
        /// <summary>Total harmonic distortion, percent (0 when no fundamental found).</summary>
        public double ThdPercent;
        /// <summary>Median of the single-sided dB spectrum (robust noise-floor estimate).</summary>
        public double NoiseFloorDb;
        /// <summary>Bin resolution fs/N.</summary>
        public double BinWidthHz;
    }

    public static class SpectrumAnalyzer
    {
        /// <summary> dB floor for display (amplitude 0 maps here).</summary>
        public const double DbFloor = -240.0;

        /// <summary>
        /// Analyze one power-of-two block. Throws ArgumentException for a
        /// non-power-of-two length or a non-positive sample rate.
        /// </summary>
        public static SpectrumResult Analyze(double[] samples, double sampleRateHz,
                                             WindowKind window, int harmonicCount)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (!FftEngine.IsPowerOfTwo(samples.Length))
                throw new ArgumentException("Analysis block length must be a power of two, got " + samples.Length + ".");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (harmonicCount < 1) harmonicCount = 1;

            int n = samples.Length;

            // Window + FFT.
            double[] windowed = WindowFunctions.Apply(window, samples);
            double[] re = (double[])windowed.Clone();
            double[] im = new double[n];
            FftEngine.Forward(re, im);

            // Measurements — DC/RMS are computed inside on the RAW samples
            // (the waveform parameter IS the raw block here; the metrology
            // reference is the signal itself, never the windowed frame).
            // The result keeps the FULL transform for the editor.
            return MeasureFromSpectrum(re, im, samples, sampleRateHz, window, harmonicCount);
        }

        /// <summary>
        /// Compute the full measurement set directly from a forward
        /// transform — used by Analyze and by the spectrum editor to
        /// re-measure an EDITED spectrum without re-windowing. re/im must
        /// hold at least N/2+1 bins (full-length arrays are fine — only
        /// the one-sided prefix is read). DC/RMS come from the given
        /// waveform (raw samples for Analyze, the IFFT frame for editor
        /// results); pass null to skip them (reported as 0).
        /// </summary>
        public static SpectrumResult MeasureFromSpectrum(double[] re, double[] im,
                                                         double[] waveform,
                                                         double sampleRateHz,
                                                         WindowKind window, int harmonicCount)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            if (re.Length != im.Length) throw new ArgumentException("re/im must have equal length.");
            // Accept either a full N-bin transform (power of two) or a
            // one-sided N/2+1 buffer (the editor's domain).
            int n;
            if (FftEngine.IsPowerOfTwo(re.Length))
            {
                n = re.Length;
            }
            else
            {
                n = 2 * (re.Length - 1);
                if (n < 2 || !FftEngine.IsPowerOfTwo(n))
                {
                    throw new ArgumentException("Spectrum length must be N (power of two) or N/2+1, got " + re.Length + ".");
                }
            }
            int half = n / 2;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (harmonicCount < 1) harmonicCount = 1;

            double dc = 0;
            double rms = 0;
            if (waveform != null)
            {
                if (waveform.Length != n)
                {
                    throw new ArgumentException("Waveform must have one sample per FFT bin (N = " + n + ").");
                }
                double sum = 0;
                double sumSquares = 0;
                for (int i = 0; i < n; i++)
                {
                    sum += waveform[i];
                    sumSquares += waveform[i] * waveform[i];
                }
                dc = sum / n;
                rms = Math.Sqrt(sumSquares / n);
            }

            return MeasureCore(re, im, n, dc, rms, sampleRateHz, window, harmonicCount);
        }

        private static SpectrumResult MeasureCore(double[] re, double[] im, int n,
                                                  double dc, double rms,
                                                  double sampleRateHz,
                                                  WindowKind window, int harmonicCount)
        {
            int half = n / 2;

            // Single-sided CG-compensated amplitude spectrum.
            double cg = WindowFunctions.CoherentGain(window);
            var result = new SpectrumResult
            {
                Length = n,
                SampleRateHz = sampleRateHz,
                Window = window,
                Frequencies = new double[half + 1],
                Amplitudes = new double[half + 1],
                Db = new double[half + 1],
                Re = re,
                Im = im,
                DcOffset = dc,
                TotalRms = rms,
                BinWidthHz = sampleRateHz / n
            };

            for (int k = 0; k <= half; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                double scale = (k == 0 || k == half) ? 1.0 / n : 2.0 / n;
                result.Frequencies[k] = (double)k * result.BinWidthHz;
                result.Amplitudes[k] = mag * scale / cg;
                double amp = result.Amplitudes[k];
                // dB clamped at the documented display floor: exact zeros AND
                // numerically-tiny bins (clean captures can sit below -300 dB,
                // which would stretch any auto-ranged axis into uselessness).
                double db = amp > 0 ? 20.0 * Math.Log10(amp) : DbFloor;
                if (db < DbFloor) db = DbFloor;
                result.Db[k] = db;
            }

            // Peak detection: largest non-DC, non-Nyquist bin.
            int peakBin = -1;
            double peak = 0;
            for (int k = 1; k < half; k++)
            {
                if (result.Amplitudes[k] > peak)
                {
                    peak = result.Amplitudes[k];
                    peakBin = k;
                }
            }

            result.HarmonicAmplitudes = new double[Math.Max(0, harmonicCount - 1)];
            if (peakBin > 0 && peak > 0)
            {
                result.FundamentalHz = peakBin * result.BinWidthHz;
                result.FundamentalAmplitude = peak;

                double harmonicSquareSum = 0;
                for (int h = 2; h <= harmonicCount; h++)
                {
                    int bin = (int)Math.Round((double)peakBin * h);
                    double amplitude = 0;
                    if (bin >= 1 && bin < half)
                    {
                        amplitude = result.Amplitudes[bin];
                        harmonicSquareSum += amplitude * amplitude;
                    }
                    result.HarmonicAmplitudes[h - 2] = amplitude;
                }
                result.ThdPercent = 100.0 * Math.Sqrt(harmonicSquareSum) / peak;
            }
            else
            {
                result.FundamentalHz = 0;
                result.FundamentalAmplitude = 0;
                result.ThdPercent = 0;
            }

            // Noise floor: median of the dB spectrum over bins 1..half-1.
            var dbCopy = new double[Math.Max(1, half - 1)];
            for (int k = 1; k < half; k++)
            {
                dbCopy[k - 1] = result.Db[k];
            }
            Array.Sort(dbCopy);
            result.NoiseFloorDb = dbCopy[dbCopy.Length / 2];

            return result;
        }
    }
}
