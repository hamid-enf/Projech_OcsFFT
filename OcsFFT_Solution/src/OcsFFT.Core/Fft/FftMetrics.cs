// =====================================================================
// ENF OcsFFT — Core / Fft / FftMetrics.cs
// ---------------------------------------------------------------------------
// R241: THE METRICS SET — the software equivalent of FFTA's
// ffta_metrics.c (FFTA_ComputeMetricsF32 + FFTA_CrestFactorF32), ported
// formula-exact in double (FFTA's own double-accumulator path). The R240
// audit found the C# side had THD/SNR/SINAD/SFDR scattered across three
// files with three conventions; FFTA's set is ONE coherent report:
//   THD / THD% / THDdB from the FOUND harmonics (order >= 2);
//   SNR  = 10·log10(signalPower / noisePower)   (signal = A1²/2);
//   SINAD = 10·log10(signalPower / (noise + distortion));
//   SNDR = SINAD (the ADC convention, same number, both names);
//   ENOB = (SINAD − 1.76) / 6.02;
//   SFDR = 20·log10(A1 / largestSpur)  — the spur scan SKIPS the
//     excluded bins (a harmonic is not a spur);
//   CrestFactor = peak/RMS of the TIME samples;
//   NoiseFloor = the MEAN magnitude over the un-excluded bins.
// THE EXCLUSION LAW (the audit's real find): ±exclusionBins around DC,
// the fundamental and every FOUND harmonic are excluded from the noise
// and spur scans — FFTA builds a bitmap for O(1) per-bin tests.
//
// R7-3..R7-5 (the audit's dead-code family), voted on the C sources in
// libs/FFT_lib before a line moved: this class is NOT dead weight — it
// is the parity twin of FFTA_ComputeMetricsF32 (the R240/R241
// architectural directive; the UI rides its own EXTRA forms — the
// presets and DistortionMetrics). The R7-3..R7-5 round's own find, fixed
// here: the two bin conversions now ride lroundf's exact law (half away
// from zero — Math.Round's default half-to-even picked the wrong bin at
// exactly x.5-bin targets, mis-excluding the spur the C excludes).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The metrics configuration (FFTA's MetricsConfig).</summary>
    public struct FftMetricsConfig
    {
        /// <summary>How many found harmonics feed the distortion sums.</summary>
        public int HarmonicCount;
        /// <summary>The exclusion half-width in bins around DC, the
        /// fundamental and every found harmonic.</summary>
        public int ExclusionBins;
    }

    /// <summary>The full metrics report (FFTA_Result's metric fields).</summary>
    public sealed class FftMetricsResult
    {
        /// <summary>Total harmonic distortion (ratio).</summary>
        public double Thd;
        /// <summary>THD in percent.</summary>
        public double ThdPercent;
        /// <summary>THD in dB (negative; -inf when there is no fundamental).</summary>
        public double ThdDb;
        /// <summary>Signal-to-noise ratio (dB).</summary>
        public double Snr;
        /// <summary>Signal to noise + distortion (dB).</summary>
        public double Sinad;
        /// <summary>Same as SINAD (the ADC's name for it).</summary>
        public double Sndr;
        /// <summary>Effective number of bits = (SINAD - 1.76) / 6.02.</summary>
        public double Enob;
        /// <summary>Spurious-free dynamic range (dB).</summary>
        public double Sfdr;
        /// <summary>peak/RMS of the time samples.</summary>
        public double CrestFactor;
        /// <summary>The MEAN magnitude over the un-excluded bins.</summary>
        public double NoiseFloor;
    }

    public static class FftMetrics
    {
        /// <summary>FFTA_CrestFactorF32 — peak/RMS with double accumulators.</summary>
        public static double CrestFactor(double[] samples)
        {
            if (samples == null || samples.Length == 0) return 0.0;
            double sumSq = 0.0;
            double peak = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double a = Math.Abs(samples[i]);
                if (a > peak) peak = a;
                sumSq += (double)samples[i] * samples[i];
            }
            double rms = Math.Sqrt(sumSq / samples.Length);
            return rms > 0.0 ? peak / rms : 0.0;
        }

        private static double Db10(double x)
        {
            return x > 0 ? 10.0 * Math.Log10(x) : double.NegativeInfinity;
        }

        private static double Db20(double x)
        {
            return x > 0 ? 20.0 * Math.Log10(x) : double.NegativeInfinity;
        }

        /// <summary>AC power of a peak amplitude: A²/2.</summary>
        private static double AcPower(double peakAmp)
        {
            return 0.5 * peakAmp * peakAmp;
        }

        /// <summary>The full report. timeSamples may be null (crest = 0);
        /// magnitude is the one-sided array; harmonics come from
        /// FftHarmonics.Extract (Found drives everything).</summary>
        public static FftMetricsResult Compute(double[] timeSamples,
                                               double[] magnitude,
                                               IList<FftHarmonic> harmonics,
                                               double fundamentalAmplitude,
                                               double fundamentalFrequency,
                                               double sampleRateHz,
                                               int fftSize,
                                               FftMetricsConfig cfg)
        {
            if (magnitude == null || magnitude.Length == 0)
                throw new ArgumentException("The magnitude array is empty.");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            var result = new FftMetricsResult();
            double df = sampleRateHz / fftSize;
            int spectrumLength = magnitude.Length;

            // R7-5: lroundf's law — half AWAY FROM ZERO (the C's bin
            // conversion; half-to-even excluded the WRONG bin at exactly
            // x.5-bin fundamentals — proven in tools/mirrors/mirror_r73.py)
            int fundamentalBin = (int)Math.Round(fundamentalFrequency / df, MidpointRounding.AwayFromZero);
            if (fundamentalBin >= spectrumLength) fundamentalBin = spectrumLength - 1;

            // The exclusion centres: DC, the fundamental, every FOUND harmonic.
            int maxCentres = FftHarmonics.MaxHarmonicsCapacity + 2;
            var centres = new int[maxCentres];
            int centreCount = 0;
            centres[centreCount++] = 0;
            centres[centreCount++] = fundamentalBin;
            int harmonicCount = harmonics != null ? harmonics.Count : 0;
            if (cfg.HarmonicCount > 0 && harmonicCount > cfg.HarmonicCount)
            {
                harmonicCount = cfg.HarmonicCount;
            }
            for (int i = 0; i < harmonicCount && centreCount < maxCentres; i++)
            {
                FftHarmonic h = harmonics[i];
                if (h.Found)
                {
                    // R7-5: the same away-from-zero law (Extract's
                    // frequencies invert to exact integer bins, so this
                    // site sees a fraction only from hand-built inputs)
                    centres[centreCount++] = (int)Math.Round(h.Frequency / df, MidpointRounding.AwayFromZero);
                }
            }

            // The distortion sums (orders >= 2, found only).
            double distortionSq = 0.0;
            double distortionPower = 0.0;
            for (int i = 0; i < harmonicCount; i++)
            {
                FftHarmonic h = harmonics[i];
                if (h.Order >= 2 && h.Found)
                {
                    distortionSq += h.AmplitudePeak * h.AmplitudePeak;
                    distortionPower += AcPower(h.AmplitudePeak);
                }
            }

            double fundAmp = fundamentalAmplitude;
            if (fundAmp > 0)
            {
                result.Thd = Math.Sqrt(distortionSq) / fundAmp;
                result.ThdPercent = 100.0 * result.Thd;
                result.ThdDb = Db20(result.Thd);
            }
            else
            {
                result.Thd = 0;
                result.ThdPercent = 0;
                result.ThdDb = double.NegativeInfinity;
            }

            // The exclusion bitmap: ±exclusionBins around every centre.
            var excluded = new bool[spectrumLength];
            for (int e = 0; e < centreCount; e++)
            {
                int lo = centres[e] > cfg.ExclusionBins ? centres[e] - cfg.ExclusionBins : 0;
                int hi = centres[e] + cfg.ExclusionBins < spectrumLength
                    ? centres[e] + cfg.ExclusionBins
                    : spectrumLength - 1;
                for (int k = lo; k <= hi; k++) excluded[k] = true;
            }

            // One pass: noise power/mean + the largest spur (excluded bins skipped).
            double largestSpur = 0.0;
            double noisePower = 0.0;
            double noiseAmpSum = 0.0;
            int noiseCount = 0;
            for (int k = 1; k < spectrumLength; k++)
            {
                if (excluded[k]) continue;
                double amp = magnitude[k];
                noisePower += 0.5 * amp * amp;
                noiseAmpSum += amp;
                noiseCount++;
                if (amp > largestSpur) largestSpur = amp;
            }
            result.NoiseFloor = noiseCount > 0 ? noiseAmpSum / noiseCount : 0.0;

            double signalPower = AcPower(fundAmp);
            if (signalPower > 0)
            {
                result.Snr = noisePower > 0 ? Db10(signalPower / noisePower) : double.PositiveInfinity;
                double nd = noisePower + distortionPower;
                result.Sinad = nd > 0 ? Db10(signalPower / nd) : double.PositiveInfinity;
                result.Sndr = result.Sinad;
                result.Enob = !double.IsInfinity(result.Sinad)
                    ? (result.Sinad - 1.76) / 6.02
                    : double.PositiveInfinity;
            }
            else
            {
                result.Snr = result.Sinad = result.Sndr = result.Enob = double.PositiveInfinity;
            }

            result.Sfdr = largestSpur > 0 && fundAmp > 0
                ? Db20(fundAmp / largestSpur)
                : double.PositiveInfinity;
            result.CrestFactor = timeSamples != null ? CrestFactor(timeSamples) : 0.0;
            return result;
        }
    }
}
