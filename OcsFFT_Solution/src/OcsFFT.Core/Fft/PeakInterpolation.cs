// =====================================================================
// ENF OcsFFT — Core / Fft / PeakInterpolation.cs
// ---------------------------------------------------------------------------
// R240: SUB-BIN PEAK INTERPOLATION — the complete software equivalent of
// FFTA's ffta_interpolation.c, ported formula-exact in double. ENF's
// verdict: «تو همین نرم‌افزار FFT رو سریع‌تر می‌تونیم حسابش کنیم و با
// دقت بالاتری هم می‌تونیم حسابش کنیم» — the hardware supplies samples;
// every spectral computation happens here.
//
// The four FFTA methods:
//   * None      — the raw bin (quantised to fs/N);
//   * Parabolic — the 3-point parabola on LINEAR magnitudes, with FFTA's
//                 amplitude correction amp = b - 0.25*(a-g)*delta (floored
//                 at b when the correction would go negative);
//   * Jacobsen  — Re[(X[k-1]-X[k+1]) / (2X[k]-X[k-1]-X[k+1])] on the
//                 complex bins — near-exact for the rectangular kernel;
//   * Quinn-2   — Quinn's second estimator: the two complex ratios, the
//                 d-terms, and the tau correction with FFTA's exact
//                 constants (sqrt(2/3), sqrt(6)/24).
//
// The honest bias law (documented, kept — FFTA behaves the same): the
// complex estimators assume the RECTANGULAR-window sinc kernel; under
// Hann/Hamming/Blackman they inherit a window bias of a fraction of a
// bin. Still far better than the raw bin; never silently "corrected".
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Sub-bin peak interpolation methods (the FFTA set).</summary>
    public enum InterpolationMethod
    {
        /// <summary>The raw bin (quantised to fs/N).</summary>
        None = 0,
        /// <summary>3-point parabola on linear magnitudes.</summary>
        Parabolic,
        /// <summary>Complex-ratio estimator (near-exact for the rect kernel).</summary>
        Jacobsen,
        /// <summary>Quinn's second estimator (the tau-corrected form).</summary>
        QuinnSecond
    }

    /// <summary>The interpolation settings (FFTA's InterpolationConfig).</summary>
    public struct InterpolationConfig
    {
        /// <summary>The estimator.</summary>
        public InterpolationMethod Method;
        /// <summary>Clamp the delta to plus/minus half a bin (FFTA's clampDelta).</summary>
        public bool ClampDelta;
    }

    public static class PeakInterpolation
    {
        /// <summary>Quinn's tau function, FFTA's exact constants.</summary>
        public static double TauQuinn(double x)
        {
            if (x < 0.0) x = 0.0;
            const double a = 0.8164965809277260;             // sqrt(2/3)
            double term1 = 0.25 * Math.Log(3.0 * x * x + 6.0 * x + 1.0);
            double num = x + 1.0 - a;
            double den = x + 1.0 + a;
            if (num <= 0.0 || den <= 0.0) return term1;
            double term2 = 0.10206207261596575 * Math.Log(num / den);   // sqrt(6)/24
            return term1 - term2;
        }

        private static double ClampDelta(double d, bool enabled)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return 0.0;
            if (!enabled) return d;
            if (d > 0.5) return 0.5;
            if (d < -0.5) return -0.5;
            return d;
        }

        /// <summary>The sub-bin delta for the peak at bin k (one-sided
        /// spectra; k must not be an edge bin — the caller checks, and
        /// edge/None cases return 0 exactly as FFTA does).</summary>
        public static double EstimateDelta(double[] re, double[] im, double[] magnitudes,
                                           int k, InterpolationMethod method, bool clampDelta)
        {
            if (re == null || im == null || magnitudes == null)
                throw new ArgumentNullException();
            if (method == InterpolationMethod.None || k <= 0 || k + 1 >= magnitudes.Length)
            {
                return 0.0;
            }

            double delta = 0.0;
            if (method == InterpolationMethod.Parabolic)
            {
                double alpha = magnitudes[k - 1];
                double beta = magnitudes[k];
                double gamma = magnitudes[k + 1];
                double denom = alpha - 2.0 * beta + gamma;
                if (Math.Abs(denom) > 1e-30)
                {
                    delta = 0.5 * (alpha - gamma) / denom;
                }
                delta = ClampDelta(delta, clampDelta);
            }
            else if (method == InterpolationMethod.Jacobsen)
            {
                // Re[(Xm - Xp) / (2*X0 - Xm - Xp)]
                double numRe = re[k - 1] - re[k + 1];
                double numIm = im[k - 1] - im[k + 1];
                double denRe = 2.0 * re[k] - re[k - 1] - re[k + 1];
                double denIm = 2.0 * im[k] - im[k - 1] - im[k + 1];
                double den = denRe * denRe + denIm * denIm;
                if (den > 1e-30)
                {
                    delta = (numRe * denRe + numIm * denIm) / den;
                }
                delta = ClampDelta(delta, clampDelta);
            }
            else if (method == InterpolationMethod.QuinnSecond)
            {
                double r0 = re[k], i0 = im[k];
                double x0Abs2 = r0 * r0 + i0 * i0;
                if (x0Abs2 > 1e-30)
                {
                    double ap = ComplexRatioRe(re[k + 1], im[k + 1], r0, i0);
                    double am = ComplexRatioRe(re[k - 1], im[k - 1], r0, i0);
                    double dp = Math.Abs(1.0 - ap) > 1e-30 ? -ap / (1.0 - ap) : 0.0;
                    double dm = Math.Abs(1.0 - am) > 1e-30 ? am / (1.0 - am) : 0.0;
                    delta = 0.5 * (dp + dm) + TauQuinn(dp * dp) - TauQuinn(dm * dm);
                    delta = ClampDelta(delta, clampDelta);
                }
            }
            return delta;
        }

        private static double ComplexRatioRe(double ar, double ai, double br, double bi)
        {
            double den = br * br + bi * bi;
            return (ar * br + ai * bi) / den;
        }

        /// <summary>FFTA's parabolic amplitude correction:
        /// amp = beta - 0.25*(alpha - gamma)*delta, floored at beta.</summary>
        public static double ParabolicAmplitude(double alpha, double beta, double gamma, double delta)
        {
            double amp = beta - 0.25 * (alpha - gamma) * delta;
            return amp < 0.0 ? beta : amp;
        }
    }
}
