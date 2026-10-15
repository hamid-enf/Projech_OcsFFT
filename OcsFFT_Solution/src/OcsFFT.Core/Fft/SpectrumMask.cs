// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumMask.cs
// ---------------------------------------------------------------------------
// One-sided spectrum mask creators — the C# mirror of the FFTA mask
// library (ffta_mask.h / ffta_mask.c), transcribed formula-for-formula
// so stage 5.3's bit-exactness harness can compare against the native
// path. Masks are REAL gain arrays over bins 0..N/2 (values in [0,1]);
// the SpectrumEditor applies them to the one-sided editing domain.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>
    /// Transition shapes for spectrum masks — the FFTA_MaskShape family
    /// (ffta_types.h). smooth01 maps t in [0,1] to a 0..1 rise; the exact
    /// formulas are transcribed from libs/FFT_lib/src/ffta_mask.c so the
    /// host mirror stays bit-comparable with the native path (stage 5.3).
    /// S14-09 (the V2 audit's naming item, R47) — THE HONEST NAMES: two
    /// entries carry the FFTA wire enum's NAME but a lightweight monotone
    /// curve, NOT the spectral window family of the same name —
    /// FlatTop is the smootherstep 6t^5-15t^4+10t^3 and Kaiser is the
    /// cubic smoothstep 3t^2-2t^3 (the native library's own embedded-
    /// friendly approximations, kept verbatim for wire parity; renaming
    /// would break the FFTA contract).
    /// </summary>
    public enum MaskShape
    {
        Rectangular,
        Hann,
        Hamming,
        Blackman,
        FlatTop,
        Kaiser,
        Gaussian
    }

    /// <summary>
    /// One-sided spectrum mask creators — a C# mirror of the FFTA mask
    /// library (ffta_mask.h / ffta_mask.c). Every creator returns a real
    /// gain array of length N/2+1 (the one-sided spectrum, bins 0..N/2),
    /// with values in [0, 1]. Semantics match FFTA exactly:
    ///
    ///   * hard masks (transition = 0): brick walls with INCLUSIVE bounds
    ///     (low-pass keeps f &lt;= cutoff, band-pass keeps low &lt;= f &lt;= high);
    ///   * shaped masks (transition &gt; 0): 1 in the pass band, 0 beyond the
    ///     transition, smooth01 inside the transition band;
    ///   * high-pass with cutoff &gt; 0 forces the DC bin to 0 (FFTA does
    ///     this unconditionally — a high-pass has no DC path);
    ///   * band-stop is the exact complement of band-pass;
    ///   * notch(center, bw) is band-stop(center-bw/2, center+bw/2);
    ///   * delete/extract bin windows are clamped at both array ends.
    /// </summary>
    public static class SpectrumMask
    {
        /// <summary>Unity mask — leaves the spectrum untouched.</summary>
        public static double[] Unity(int length)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException("length");
            var mask = new double[length];
            for (int k = 0; k < length; k++) mask[k] = 1.0;
            return mask;
        }

        /// <summary>Unity except zeroed windows of ±widthBins around each bin (FFTA_CreateDeleteBinsMaskF32).</summary>
        public static double[] DeleteBins(int length, int[] bins, int widthBins)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException("length");
            if (bins == null) throw new ArgumentNullException("bins");
            if (widthBins < 0) throw new ArgumentOutOfRangeException("widthBins");
            var mask = Unity(length);
            MarkBins(mask, length, bins, widthBins, 0.0);
            return mask;
        }

        /// <summary>Zero except unity windows of ±widthBins around each bin (FFTA_CreateExtractBinsMaskF32).</summary>
        public static double[] ExtractBins(int length, int[] bins, int widthBins)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException("length");
            if (bins == null) throw new ArgumentNullException("bins");
            if (widthBins < 0) throw new ArgumentOutOfRangeException("widthBins");
            var mask = new double[length];
            MarkBins(mask, length, bins, widthBins, 1.0);
            return mask;
        }

        /// <summary>Low-pass mask (FFTA_CreateLowPassMaskF32): 1 for f &lt;= cutoff, 0 beyond cutoff+transition.</summary>
        public static double[] LowPass(int fftSize, double sampleRateHz, double cutoffHz,
                                       double transitionHz, MaskShape shape)
        {
            // S14-09 (R47, the finite-border family): a NaN cutoff made
            // `f <= cutoffHz` false for EVERY bin — the whole mask read
            // zero, silently. The border refuses non-finite bounds.
            if (double.IsNaN(cutoffHz) || double.IsInfinity(cutoffHz))
                throw new ArgumentOutOfRangeException("cutoffHz");
            if (double.IsNaN(transitionHz) || double.IsInfinity(transitionHz))
                throw new ArgumentOutOfRangeException("transitionHz");
            int bins = RequireConfig(fftSize, sampleRateHz);
            double transition = transitionHz > 0 ? transitionHz : 0;
            var mask = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double f = BinFrequency(k, fftSize, sampleRateHz);
                if (transition == 0) mask[k] = f <= cutoffHz ? 1.0 : 0.0;
                else if (f <= cutoffHz) mask[k] = 1.0;
                else if (f >= cutoffHz + transition) mask[k] = 0.0;
                else mask[k] = 1.0 - Smooth01((f - cutoffHz) / transition, shape);
            }
            return mask;
        }

        /// <summary>High-pass mask (FFTA_CreateHighPassMaskF32): 1 for f &gt;= cutoff; DC bin forced to 0 when cutoff &gt; 0.</summary>
        public static double[] HighPass(int fftSize, double sampleRateHz, double cutoffHz,
                                        double transitionHz, MaskShape shape)
        {
            // S14-09 (R47): the same finite border on the high-pass side
            if (double.IsNaN(cutoffHz) || double.IsInfinity(cutoffHz))
                throw new ArgumentOutOfRangeException("cutoffHz");
            if (double.IsNaN(transitionHz) || double.IsInfinity(transitionHz))
                throw new ArgumentOutOfRangeException("transitionHz");
            int bins = RequireConfig(fftSize, sampleRateHz);
            double transition = transitionHz > 0 ? transitionHz : 0;
            var mask = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double f = BinFrequency(k, fftSize, sampleRateHz);
                if (transition == 0) mask[k] = f >= cutoffHz ? 1.0 : 0.0;
                else if (f <= cutoffHz - transition) mask[k] = 0.0;
                else if (f >= cutoffHz) mask[k] = 1.0;
                else mask[k] = Smooth01((f - (cutoffHz - transition)) / transition, shape);
            }
            if (cutoffHz > 0) mask[0] = 0.0;
            return mask;
        }

        /// <summary>Band-pass mask (FFTA_CreateBandPassMaskF32): 1 inside [low, high], 0 outside the transition skirt.</summary>
        public static double[] BandPass(int fftSize, double sampleRateHz, double lowHz, double highHz,
                                        double transitionHz, MaskShape shape)
        {
            if (highHz < lowHz)
            {
                throw new ArgumentException("Band-pass high bound must be >= low bound (got " +
                    lowHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " .. " +
                    highHz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            // S14-09 (R47): `highHz < lowHz` is FALSE for NaN — the finite
            // border refuses a NaN band before the comparison can be
            // fooled (a NaN band zeroed the whole mask, silently)
            if (double.IsNaN(lowHz) || double.IsInfinity(lowHz))
                throw new ArgumentOutOfRangeException("lowHz");
            if (double.IsNaN(highHz) || double.IsInfinity(highHz))
                throw new ArgumentOutOfRangeException("highHz");
            if (double.IsNaN(transitionHz) || double.IsInfinity(transitionHz))
                throw new ArgumentOutOfRangeException("transitionHz");
            int bins = RequireConfig(fftSize, sampleRateHz);
            double transition = transitionHz > 0 ? transitionHz : 0;
            var mask = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double f = BinFrequency(k, fftSize, sampleRateHz);
                double m;
                if (transition == 0)
                {
                    m = (f >= lowHz && f <= highHz) ? 1.0 : 0.0;
                }
                else
                {
                    if (f < lowHz - transition || f > highHz + transition) m = 0.0;
                    else if (f >= lowHz && f <= highHz) m = 1.0;
                    else if (f < lowHz) m = Smooth01((f - (lowHz - transition)) / transition, shape);
                    else m = 1.0 - Smooth01((f - highHz) / transition, shape);
                }
                mask[k] = Clamp01(m);
            }
            return mask;
        }

        /// <summary>Band-stop mask (FFTA_CreateBandStopMaskF32): exact complement of band-pass.</summary>
        public static double[] BandStop(int fftSize, double sampleRateHz, double lowHz, double highHz,
                                        double transitionHz, MaskShape shape)
        {
            double[] pass = BandPass(fftSize, sampleRateHz, lowHz, highHz, transitionHz, shape);
            for (int k = 0; k < pass.Length; k++) pass[k] = 1.0 - pass[k];
            return pass;
        }

        /// <summary>Notch mask (FFTA_CreateNotchMaskF32): band-stop centered on centerHz with the given total bandwidth.</summary>
        public static double[] Notch(int fftSize, double sampleRateHz, double centerHz, double bandwidthHz,
                                     double transitionHz, MaskShape shape)
        {
            double half = 0.5 * (bandwidthHz > 0 ? bandwidthHz : 0);
            return BandStop(fftSize, sampleRateHz, centerHz - half, centerHz + half, transitionHz, shape);
        }

        /// <summary>R241: Gaussian notch (FFTA_CreateGaussianNotchMaskF32)
        /// — a smooth depth-dip at centerHz with the Gaussian sigma in Hz:
        /// mask = 1 - depth·exp(-0.5·((f-center)/sigma)^2), clamped to
        /// [0,1], depth clamped to [0,1]. The bell-shaped notch the hard
        /// band-stop cannot express.</summary>
        public static double[] GaussianNotch(int fftSize, double sampleRateHz,
                                             double centerHz, double sigmaHz, double depth)
        {
            int bins = RequireConfig(fftSize, sampleRateHz);
            if (sigmaHz <= 0) throw new ArgumentOutOfRangeException("sigmaHz");
            if (depth < 0) depth = 0;
            if (depth > 1) depth = 1;
            var mask = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double f = (double)k * sampleRateHz / fftSize;
                double z = (f - centerHz) / sigmaHz;
                mask[k] = Clamp01(1.0 - depth * Math.Exp(-0.5 * z * z));
            }
            return mask;
        }

        /// <summary>R241: the MULTI-notch (FFTA_CreateMultiNotchMaskF32) —
        /// the PRODUCT of the per-notch curves: several notches in one
        /// mask (e.g. 50 + 60 Hz hum with their own bandwidths), each with
        /// the shared transition width and shape.</summary>
        public static double[] MultiNotch(int fftSize, double sampleRateHz,
                                          double[] centersHz, double[] bandwidthsHz,
                                          double transitionHz, MaskShape shape)
        {
            int bins = RequireConfig(fftSize, sampleRateHz);
            if (centersHz == null || bandwidthsHz == null)
                throw new ArgumentNullException(centersHz == null ? "centersHz" : "bandwidthsHz");
            if (centersHz.Length != bandwidthsHz.Length)
                throw new ArgumentException("centersHz and bandwidthsHz must have equal length.");
            var mask = new double[bins];
            for (int k = 0; k < bins; k++)
            {
                double f = (double)k * sampleRateHz / fftSize;
                double m = 1.0;
                for (int i = 0; i < centersHz.Length; i++)
                {
                    double half = 0.5 * bandwidthsHz[i];
                    double low = centersHz[i] - half;
                    double high = centersHz[i] + half;
                    double local;
                    if (transitionHz <= 0)
                    {
                        local = (f >= low && f <= high) ? 0.0 : 1.0;
                    }
                    else if (f >= low && f <= high)
                    {
                        local = 0.0;
                    }
                    else if (f > low - transitionHz && f < low)
                    {
                        local = 1.0 - Smooth01((f - (low - transitionHz)) / transitionHz, shape);
                    }
                    else if (f > high && f < high + transitionHz)
                    {
                        local = Smooth01((f - high) / transitionHz, shape);
                    }
                    else
                    {
                        local = 1.0;
                    }
                    m *= Clamp01(local);
                }
                mask[k] = m;
            }
            return mask;
        }

        // ------------------------------------------------------------------
        // FFTA-exact helpers
        // ------------------------------------------------------------------
        private static int RequireConfig(int fftSize, double sampleRateHz)
        {
            if (fftSize <= 0) throw new ArgumentOutOfRangeException("fftSize");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            return fftSize / 2 + 1;
        }

        private static double BinFrequency(int k, int fftSize, double sampleRateHz)
        {
            return (double)k * sampleRateHz / fftSize;
        }

        private static void MarkBins(double[] mask, int length, int[] bins, int widthBins, double value)
        {
            for (int i = 0; i < bins.Length; i++)
            {
                int b = bins[i];
                if (b >= length) continue;
                int lo = b > widthBins ? b - widthBins : 0;
                int hi = b + widthBins < length ? b + widthBins : length - 1;
                for (int k = lo; k <= hi; k++) mask[k] = value;
            }
        }

        private static double Clamp01(double x)
        {
            if (x < 0) return 0;
            if (x > 1) return 1;
            return x;
        }

        /// <summary>Transition rise 0..1 over t in [0,1] — exact ffta_mask.c smooth01 transcription.</summary>
        private static double Smooth01(double t, MaskShape shape)
        {
            t = Clamp01(t);
            switch (shape)
            {
                case MaskShape.Rectangular:
                    return t >= 1.0 ? 1.0 : 0.0;
                case MaskShape.Hann:
                    return 0.5 - 0.5 * Math.Cos(Math.PI * t);
                case MaskShape.Hamming:
                    {
                        double raw = 0.54 - 0.46 * Math.Cos(Math.PI * t);
                        return Clamp01((raw - 0.08) / 0.92);
                    }
                case MaskShape.Blackman:
                    return Clamp01(0.42 - 0.5 * Math.Cos(Math.PI * t) + 0.08 * Math.Cos(2.0 * Math.PI * t));
                case MaskShape.FlatTop:
                    // Monotonic smoother used for transition compatibility.
                    return t * t * t * (10.0 - 15.0 * t + 6.0 * t * t);
                case MaskShape.Kaiser:
                    // Lightweight embedded-friendly approximation.
                    return t * t * (3.0 - 2.0 * t);
                case MaskShape.Gaussian:
                    {
                        const double sigma = 0.35;
                        double raw = Math.Exp(-0.5 * ((t - 1.0) / sigma) * ((t - 1.0) / sigma));
                        double raw0 = Math.Exp(-0.5 * (1.0 / sigma) * (1.0 / sigma));
                        return Clamp01((raw - raw0) / (1.0 - raw0));
                    }
                default:
                    return t;
            }
        }
    }
}
