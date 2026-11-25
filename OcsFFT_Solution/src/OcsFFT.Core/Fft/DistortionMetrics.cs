// =====================================================================
// ENF OcsFFT — Core / Fft / DistortionMetrics.cs
// ---------------------------------------------------------------------
// R195 (batch 5 of the scan harvest, gap B5): THE AUDIO DISTORTION
// SUITE — THD+N, SINAD, SFDR and twin-tone IMD as one-keystroke
// readings over re/im (the R194 preset convention: full N or the
// one-sided N/2+1 prefix — the analyzer's LIVE spectrum, bin edits
// included).
//
// HONEST SCOPE (documented divergence): REW/ARTA/APx measure the swept
// campaign (stepped-sine THD vs level/frequency). Our half is the
// READING half: the metrics on whatever spectrum is loaded — the
// campaign driver is the FRA window's pattern, a later round if ENF
// asks. THD+N here is the spectrum-analyzer form (the power in every
// non-fundamental bin above DC), not the time-domain notch residual —
// stated in the UI line, never silently substituted. IMD is the
// CCIF-family sum: the in-band 2nd-order (f2−f1, f1+f2) and 3rd-order
// (2f1−f2, 2f2−f1) products against the two tones.
//
// THE CONTRACT (the twin of mirror_r195.py's D pins):
//   * THD+N: the signal is the fundamental's bin group (peak ± 2),
//     everything else above DC is noise+distortion; SINAD is the same
//     ratio, sign-flipped;
//   * SFDR: the strongest bin OUTSIDE the fundamental's group against
//     the carrier, in dB (a lone tone refuses — no invented floor);
//   * IMD: the two-tone finder of the IP3 rules (≥ 8 bins apart, the
//     second ≥ 10 dB over the median floor), every product a single
//     bin (bin-centered tones), duplicates collapsed.
//
// Refusals (ArgumentException, the messages exact — mirror D4):
//   "The sample rate must be positive."
//   "THD+N needs a signal."
//   "SFDR needs a signal."
//   "SFDR needs a spur distinct from the signal."
//   "IMD needs two distinct tones - the second peak is not clearly
//   above the noise floor."
//   "IMD needs intermodulation products in the band."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The THD+N / SINAD reading.</summary>
    public sealed class ThdPlusNResult
    {
        /// <summary>The fundamental's frequency (the strongest bin).</summary>
        public double FundamentalHz;
        /// <summary>THD+N as a percent of the fundamental.</summary>
        public double ThdPlusNPercent;
        /// <summary>THD+N in dB (negative — the residue sits below the
        /// carrier).</summary>
        public double ThdPlusNDb;
        /// <summary>SINAD in dB (the sign-flipped THD+N, the receiver
        /// metric).</summary>
        public double SinadDb;
    }

    /// <summary>The spurious-free dynamic range reading.</summary>
    public sealed class SfdrResult
    {
        public double CarrierHz;
        public double SpurHz;
        /// <summary>Carrier dB − spur dB (larger is cleaner).</summary>
        public double SfdrDb;
    }

    /// <summary>The twin-tone intermodulation reading.</summary>
    public sealed class ImdResult
    {
        public double F1Hz;
        public double F2Hz;
        /// <summary>IMD as a percent of the two tones' combined power.</summary>
        public double ImdPercent;
        public double ImdDb;
        /// <summary>How many in-band products were counted.</summary>
        public int ProductCount;
    }

    /// <summary>The distortion suite: THD+N/SINAD, SFDR and twin-tone
    /// IMD over re/im — the R194 preset convention.</summary>
    public static class DistortionMetrics
    {
        /// <summary>THD+N and SINAD: the signal is the fundamental's bin
        /// group (peak ± 2), everything else above DC is the
        /// noise+distortion power. S14-03: this windowless overload keeps
        /// the historical Hann-width guard (±2) — pass the analysis window
        /// for the true lobe width.</summary>
        public static ThdPlusNResult ThdPlusNAnalyze(double[] re,
            double[] im, double sampleRateHz)
        {
            return ThdPlusNAnalyze(re, im, sampleRateHz, WindowKind.Hann, null);
        }

        /// <summary>S14-03 (the V2 audit's lobe item): the windowed core —
        /// the fundamental's group is the peak ± the WINDOW'S main-lobe
        /// half-width (MainLobeHalfWidthBins), not a fixed ±2. The fixed
        /// guard leaked the signal's own lobe into the noise+distortion on
        /// every wide window: an ideal tone read THD+N −27.3 dB on
        /// Blackman-Harris and −13.8 dB on FlatTop (the audit's table) —
        /// numbers below −33 dB were untrustworthy with ANY window.</summary>
        public static ThdPlusNResult ThdPlusNAnalyze(double[] re,
            double[] im, double sampleRateHz, WindowKind window, WindowParams windowParams)
        {
            int n, bins;
            SpectrumPresets.ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int peak = 1;
            for (int k = 2; k < bins; k++)
            {
                if (SpectrumPresets.PowerDb(re, im, k)
                    > SpectrumPresets.PowerDb(re, im, peak))
                {
                    peak = k;
                }
            }
            int guard = WindowFunctions.MainLobeHalfWidthBins(window, windowParams);
            double pSig = 0;
            for (int k = Math.Max(1, peak - guard);
                k <= Math.Min(bins - 1, peak + guard); k++)
            {
                pSig += re[k] * re[k] + im[k] * im[k];
            }
            if (pSig <= 0)
            {
                throw new ArgumentException("THD+N needs a signal.");
            }
            double pNd = 0;
            for (int k = 1; k < bins; k++)
            {
                if (Math.Abs(k - peak) > guard)
                {
                    pNd += re[k] * re[k] + im[k] * im[k];
                }
            }
            double ratio = pNd / pSig;
            var result = new ThdPlusNResult();
            result.FundamentalHz = peak * sampleRateHz / n;
            result.ThdPlusNPercent = 100.0 * Math.Sqrt(ratio);
            result.ThdPlusNDb = 10.0 * Math.Log10(ratio);
            result.SinadDb = -10.0 * Math.Log10(ratio);
            return result;
        }

        /// <summary>SFDR: the strongest bin outside the fundamental's
        /// group against the carrier.</summary>
        public static SfdrResult SfdrAnalyze(double[] re, double[] im,
            double sampleRateHz)
        {
            return SfdrAnalyze(re, im, sampleRateHz, WindowKind.Hann, null);
        }

        /// <summary>S14-03: the windowed core — the signal group rides the
        /// window's own main-lobe half-width (the fixed ±2 mis-sized the
        /// group on every wide window).</summary>
        public static SfdrResult SfdrAnalyze(double[] re, double[] im,
            double sampleRateHz, WindowKind window, WindowParams windowParams)
        {
            int n, bins;
            SpectrumPresets.ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int peak = 1;
            for (int k = 2; k < bins; k++)
            {
                if (SpectrumPresets.PowerDb(re, im, k)
                    > SpectrumPresets.PowerDb(re, im, peak))
                {
                    peak = k;
                }
            }
            double signal = SpectrumPresets.PowerDb(re, im, peak);
            if (double.IsNegativeInfinity(signal))
            {
                throw new ArgumentException("SFDR needs a signal.");
            }
            int guard = WindowFunctions.MainLobeHalfWidthBins(window, windowParams);
            int spur = 0;
            for (int k = 1; k < bins; k++)
            {
                if (Math.Abs(k - peak) > guard
                    && (spur == 0
                        || SpectrumPresets.PowerDb(re, im, k)
                            > SpectrumPresets.PowerDb(re, im, spur)))
                {
                    spur = k;
                }
            }
            if (spur == 0
                || double.IsNegativeInfinity(
                    SpectrumPresets.PowerDb(re, im, spur)))
            {
                throw new ArgumentException(
                    "SFDR needs a spur distinct from the signal.");
            }
            var result = new SfdrResult();
            result.CarrierHz = peak * sampleRateHz / n;
            result.SpurHz = spur * sampleRateHz / n;
            result.SfdrDb = signal - SpectrumPresets.PowerDb(re, im, spur);
            return result;
        }

        /// <summary>Twin-tone IMD: the in-band 2nd-order (f2−f1, f1+f2)
        /// and 3rd-order (2f1−f2, 2f2−f1) products against the two
        /// tones — the CCIF-family sum.</summary>
        public static ImdResult ImdAnalyze(double[] re, double[] im,
            double sampleRateHz)
        {
            return ImdAnalyze(re, im, sampleRateHz, WindowKind.Hann, null);
        }

        /// <summary>S14-03: the windowed core — the tone groups ride the
        /// window's main-lobe half-width (the tone-separation floor stays
        /// its own knob).</summary>
        public static ImdResult ImdAnalyze(double[] re, double[] im,
            double sampleRateHz, WindowKind window, WindowParams windowParams)
        {
            int n, bins;
            SpectrumPresets.ResolveBins(re, im, out n, out bins);
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int best1 = 0, best2 = 0;
            for (int k = 1; k < bins; k++)
            {
                if (best1 == 0
                    || SpectrumPresets.PowerDb(re, im, k)
                        > SpectrumPresets.PowerDb(re, im, best1))
                {
                    best1 = k;
                }
            }
            for (int k = 1; k < bins; k++)
            {
                if (Math.Abs(k - best1) >= 8
                    && (best2 == 0
                        || SpectrumPresets.PowerDb(re, im, k)
                            > SpectrumPresets.PowerDb(re, im, best2)))
                {
                    best2 = k;
                }
            }
            var all = new double[bins - 1];
            for (int k = 1; k < bins; k++)
            {
                all[k - 1] = SpectrumPresets.PowerDb(re, im, k);
            }
            double floor = SpectrumPresets.Median(all);
            double p2 = SpectrumPresets.PowerDb(re, im, best2);
            if (best2 == 0 || double.IsNegativeInfinity(p2)
                || (!double.IsNegativeInfinity(floor) && p2 <= floor + 10.0))
            {
                throw new ArgumentException("IMD needs two distinct tones "
                    + "- the second peak is not clearly above the noise "
                    + "floor.");
            }
            if (best1 > best2)
            {
                int swap = best1; best1 = best2; best2 = swap;
            }
            int[] candidates =
            {
                best2 - best1, best2 + best1, 2 * best1 - best2,
                2 * best2 - best1
            };
            var products = new System.Collections.Generic.List<int>();
            for (int i = 0; i < candidates.Length; i++)
            {
                int k = candidates[i];
                if (k >= 1 && k <= bins - 1
                    && Math.Abs(k - best1) > WindowFunctions.MainLobeHalfWidthBins(window, windowParams)
                    && Math.Abs(k - best2) > WindowFunctions.MainLobeHalfWidthBins(window, windowParams)
                    && !products.Contains(k))
                {
                    products.Add(k);
                }
            }
            double pIm = 0;
            for (int i = 0; i < products.Count; i++)
            {
                int k = products[i];
                // S14-10 (R47): the product's power is the MAX over its
                // +/-2 bin neighbourhood (PowerDbLocalMax's law, in power
                // units) — the exact integer bin sits up to a bin off for
                // non-coherent tones and under-reported the IM
                int lo = Math.Max(1, k - 2);
                int hi = Math.Min(bins - 1, k + 2);
                double best = 0.0;
                for (int w = lo; w <= hi; w++)
                {
                    double pw = re[w] * re[w] + im[w] * im[w];
                    if (pw > best) best = pw;
                }
                pIm += best;
            }
            double pTones = re[best1] * re[best1] + im[best1] * im[best1]
                + re[best2] * re[best2] + im[best2] * im[best2];
            if (pTones <= 0 || pIm <= 0)
            {
                throw new ArgumentException(
                    "IMD needs intermodulation products in the band.");
            }
            double ratio = pIm / pTones;
            var result = new ImdResult();
            result.F1Hz = best1 * sampleRateHz / n;
            result.F2Hz = best2 * sampleRateHz / n;
            result.ImdPercent = 100.0 * Math.Sqrt(ratio);
            result.ImdDb = 10.0 * Math.Log10(ratio);
            result.ProductCount = products.Count;
            return result;
        }
    }
}
