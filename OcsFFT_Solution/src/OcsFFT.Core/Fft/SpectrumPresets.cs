// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumPresets.cs
// ---------------------------------------------------------------------
// R194 (batch 4 of the scan harvest, gap A9): THE SPECTRUM MEASUREMENT
// PRESETS — one-keystroke IP3, SNR and −3 dB WIDTH. The scan's finding:
// tinySA ships one-keystroke HARMONIC / OIP3 / SNR / −3DB-WIDTH modes;
// Signal Hound adds noise figure and phase-noise suites. We had THD/
// SFDR/channel-power/ACPR/99%-OBW — no two-tone IP3 and no one-keystroke
// SNR/width modes. This engine is that half's Core (the UI is the
// presets panel in the FFT Analyzer).
//
// THE CONTRACT (the twin of mirror_r194.py's P pins):
//   * input: a forward transform re/im (full N power-of-two OR the
//     one-sided N/2+1 prefix — the MeasureFromSpectrum convention);
//     bin power = 20·log10(|X[k]|) (never a normalised lie);
//   * IP3: the two strongest bins at least 8 bins apart are the tones;
//     the second must clear the MEDIAN floor by 10 dB; the IM3 products
//     at bins 2f1−f2 and 2f2−f1 must sit inside the band. The
//     intercept: OIP3 = P + (P − Q)/2 PER SIDE (the construction), the
//     reported OIP3 is the two sides' mean — asymmetric tones read
//     asymmetric intercepts, never an invented single number;
//   * SNR: the strongest bin against the MEDIAN of the other bins
//     (DC and peak±2 excluded) — the robust floor, the house
//     NoiseFloorDb convention; the signal must clear it by 6 dB;
//   * −3 dB width: the contiguous run of bins within 3.0103 dB of the
//     peak (the half-power definition), width = bins·fs/N — the
//     occupied-bandwidth convention (each bin owns its full width).
//
// Refusals (ArgumentException, the messages exact — mirror_r194 P4):
//   "re/im must have equal length."
//   "The sample rate must be positive."
//   "IP3 needs two distinct tones - the second peak is not clearly
//   above the noise floor."
//   "IP3 needs the IM3 products inside the measurement band (2f1-f2 or
//   2f2-f1 lands outside)."
//   "SNR needs a signal clearly above the noise floor."
//   "The -3 dB width needs a signal above the floor."
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The two-tone intermodulation reading.</summary>
    public sealed class Ip3Result
    {
        public double Fundamental1Hz;
        public double Fundamental2Hz;
        public double Im3LowHz;
        public double Im3HighHz;
        public double Power1Db;
        public double Power2Db;
        public double Im3LowDb;
        public double Im3HighDb;
        public double Imd3LowDb;
        public double Imd3HighDb;
        /// <summary>The low side's intercept: P1 + delta/2.</summary>
        public double Oip3LowDb;
        /// <summary>The high side's intercept: P2 + delta/2.</summary>
        public double Oip3HighDb;
        /// <summary>The mean of the two sides.</summary>
        public double Oip3Db;
    }

    /// <summary>The peak-vs-floor reading.</summary>
    public sealed class SnrResult
    {
        public double SignalHz;
        public double SignalDb;
        public double NoiseFloorDb;
        public double SnrDb;
    }

    /// <summary>The −3 dB width reading.</summary>
    public sealed class Width3DbResult
    {
        public double CenterHz;
        public double WidthHz;
        public double PeakDb;
    }

    /// <summary>The one-keystroke spectrum presets.</summary>
    public static class SpectrumPresets
    {
        /// <summary>Two-tone intermodulation: the tones, the IM3
        /// products, the intercept per side and its mean.</summary>
        public static Ip3Result Ip3Analyze(double[] re, double[] im,
            double sampleRateHz)
        {
            int n, bins;
            ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int best1 = 0, best2 = 0;
            for (int k = 1; k < bins; k++)
            {
                if (best1 == 0 || PowerDb(re, im, k) > PowerDb(re, im, best1))
                {
                    best1 = k;
                }
            }
            for (int k = 1; k < bins; k++)
            {
                if (Math.Abs(k - best1) >= 8
                    && (best2 == 0
                        || PowerDb(re, im, k) > PowerDb(re, im, best2)))
                {
                    best2 = k;
                }
            }
            // The mirror's floor: the median over ALL bins (1..bins-1,
            // no exclusions) — and the 10 dB tone test is SKIPPED when
            // the floor is -inf (a mostly-zero constructed spectrum has
            // no floor to rise above; the second tone's own finiteness
            // is the gate).
            double floor = Median(AllPowers(re, im, bins));
            double p2 = PowerDb(re, im, best2);
            bool secondOk = best2 > 0
                && !double.IsNegativeInfinity(p2)
                && (double.IsNegativeInfinity(floor) || p2 > floor + 10.0);
            if (!secondOk)
            {
                throw new ArgumentException("IP3 needs two distinct tones "
                    + "- the second peak is not clearly above the noise "
                    + "floor.");
            }
            if (best1 > best2)
            {
                int swap = best1; best1 = best2; best2 = swap;
            }
            int kLow = 2 * best1 - best2;
            int kHigh = 2 * best2 - best1;
            if (kLow < 1 || kHigh > bins - 1)
            {
                throw new ArgumentException("IP3 needs the IM3 products "
                    + "inside the measurement band (2f1-f2 or 2f2-f1 "
                    + "lands outside).");
            }
            double binWidth = sampleRateHz / n;
            double p1 = PowerDb(re, im, best1);
            // S14-10 (R47): the IM3 products read the +/-2 bin local max
            // (the exact-bin read under-reported by the scalloping)
            double qLow = PowerDbLocalMax(re, im, kLow);
            double qHigh = PowerDbLocalMax(re, im, kHigh);
            var result = new Ip3Result();
            result.Fundamental1Hz = best1 * binWidth;
            result.Fundamental2Hz = best2 * binWidth;
            result.Im3LowHz = kLow * binWidth;
            result.Im3HighHz = kHigh * binWidth;
            result.Power1Db = p1;
            result.Power2Db = p2;
            result.Im3LowDb = qLow;
            result.Im3HighDb = qHigh;
            result.Imd3LowDb = p1 - qLow;
            result.Imd3HighDb = p2 - qHigh;
            result.Oip3LowDb = p1 + result.Imd3LowDb / 2.0;
            result.Oip3HighDb = p2 + result.Imd3HighDb / 2.0;
            result.Oip3Db = 0.5 * (result.Oip3LowDb + result.Oip3HighDb);
            return result;
        }

        /// <summary>The strongest bin against the median noise floor
        /// (DC and peak±2 excluded — the robust house convention).</summary>
        public static SnrResult SnrAnalyze(double[] re, double[] im,
            double sampleRateHz)
        {
            return SnrAnalyze(re, im, sampleRateHz, WindowKind.Hann, null);
        }

        /// <summary>S14-03: the windowed core — the floor scan excludes the
        /// signal group at the WINDOW'S main-lobe half-width (the fixed ±2
        /// read the wide windows' own lobes as noise floor).</summary>
        public static SnrResult SnrAnalyze(double[] re, double[] im,
            double sampleRateHz, WindowKind window, WindowParams windowParams)
        {
            int n, bins;
            ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int peak = 1;
            for (int k = 2; k < bins; k++)
            {
                if (PowerDb(re, im, k) > PowerDb(re, im, peak))
                {
                    peak = k;
                }
            }
            double[] others = OthersPowers(re, im, bins, peak,
                WindowFunctions.MainLobeHalfWidthBins(window, windowParams));
            if (others.Length == 0)
            {
                throw new ArgumentException("SNR needs a signal clearly "
                    + "above the noise floor.");
            }
            // R7-2: the floor rides the SAME mean-power law as the
            // analyzer's NoiseFloorDb (the raw median read 1.59 dB below
            // the mean noise power — the SNR was 1.59 dB optimistic); no
            // clamp guard here: the preset's PowerDb has no display clamp
            // (-inf stays -inf, the refusal below already names it).
            double floor = Median(others) + SpectrumAnalyzer.RayleighMedianToMeanPowerDb;
            double signal = PowerDb(re, im, peak);
            if (double.IsNegativeInfinity(floor) || signal <= floor + 6.0)
            {
                throw new ArgumentException("SNR needs a signal clearly "
                    + "above the noise floor.");
            }
            var result = new SnrResult();
            result.SignalHz = peak * sampleRateHz / n;
            result.SignalDb = signal;
            result.NoiseFloorDb = floor;
            result.SnrDb = signal - floor;
            return result;
        }

        /// <summary>The −3.0103 dB (half-power) width around the
        /// strongest peak — the occupied-bandwidth convention.</summary>
        public static Width3DbResult Width3DbAnalyze(double[] re,
            double[] im, double sampleRateHz)
        {
            int n, bins;
            ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int peak = 1;
            for (int k = 2; k < bins; k++)
            {
                if (PowerDb(re, im, k) > PowerDb(re, im, peak))
                {
                    peak = k;
                }
            }
            double peakPower = PowerDb(re, im, peak);
            if (double.IsNegativeInfinity(peakPower))
            {
                throw new ArgumentException("The -3 dB width needs a "
                    + "signal above the floor.");
            }
            int left = peak;
            while (left > 1
                && PowerDb(re, im, left - 1) >= peakPower - 3.0103)
            {
                left--;
            }
            int right = peak;
            while (right < bins - 1
                && PowerDb(re, im, right + 1) >= peakPower - 3.0103)
            {
                right++;
            }
            double binWidth = sampleRateHz / n;
            var result = new Width3DbResult();
            result.CenterHz = (left + right) / 2.0 * binWidth;
            result.WidthHz = (right - left + 1) * binWidth;
            result.PeakDb = peakPower;
            return result;
        }

        /// <summary>Accept full N (power of two) or the one-sided
        /// N/2+1 prefix — the MeasureFromSpectrum convention.</summary>
        public static void ResolveBins(double[] re, double[] im,
            out int n, out int bins)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            if (re.Length != im.Length || re.Length < 4)
            {
                throw new ArgumentException(
                    "re/im must have equal length.");
            }
            int length = re.Length;
            if (FftEngine.IsPowerOfTwo(length))
            {
                n = length;
                bins = length / 2 + 1;
            }
            else
            {
                n = 2 * (length - 1);
                if (n < 2 || !FftEngine.IsPowerOfTwo(n))
                {
                    throw new ArgumentException(
                        "Spectrum length must be N (power of two) or "
                        + "N/2+1, got " + length.ToString(
                            System.Globalization.CultureInfo.InvariantCulture)
                        + ".");
                }
                bins = length;
            }
        }

        /// <summary>S14-10 (the V2 audit's IM item, R47): the product's
        /// power as the MAX over the +/-2 bin neighbourhood — the exact
        /// integer bin 2f1-f2 sits up to a bin off for non-coherent tones
        /// and the Rect scalloping under-reads by up to 3.9 dB, so the IM
        /// was UNDER-reported. The window is clamped to [1, bins-1]; an
        /// empty neighbourhood reads -inf (the honest absent).</summary>
        public static double PowerDbLocalMax(double[] re, double[] im, int k)
        {
            int bins = re.Length;
            int lo = Math.Max(1, k - 2);
            int hi = Math.Min(bins - 1, k + 2);
            double best = 0.0;
            for (int i = lo; i <= hi; i++)
            {
                double p = re[i] * re[i] + im[i] * im[i];
                if (p > best) best = p;
            }
            return best > 0.0 ? 10.0 * Math.Log10(best) : double.NegativeInfinity;
        }

        public static double PowerDb(double[] re, double[] im, int k)
        {
            double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            if (mag == 0)
            {
                return double.NegativeInfinity;
            }
            return 20.0 * Math.Log10(mag);
        }

        /// <summary>Every bin's power, 1..bins-1 (DC dropped, no other
        /// exclusion) — IP3's floor median rides this.</summary>
        private static double[] AllPowers(double[] re, double[] im,
            int bins)
        {
            var list = new List<double>();
            for (int k = 1; k < bins; k++)
            {
                list.Add(PowerDb(re, im, k));
            }
            return list.ToArray();
        }

        /// <summary>The other bins' powers (1..bins-1, the exclude bin
        /// and DC dropped).</summary>
        private static double[] OthersPowers(double[] re, double[] im,
            int bins, int exclude, int guard)
        {
            var list = new List<double>();
            for (int k = 1; k < bins; k++)
            {
                if (Math.Abs(k - exclude) > guard)
                {
                    list.Add(PowerDb(re, im, k));
                }
            }
            return list.ToArray();
        }

        public static double Median(double[] values)
        {
            var ordered = (double[])values.Clone();
            Array.Sort(ordered);
            int m = ordered.Length;
            if (m == 0)
            {
                return double.NegativeInfinity;
            }
            if (m % 2 == 1)
            {
                return ordered[m / 2];
            }
            return 0.5 * (ordered[m / 2 - 1] + ordered[m / 2]);
        }
    }
}
