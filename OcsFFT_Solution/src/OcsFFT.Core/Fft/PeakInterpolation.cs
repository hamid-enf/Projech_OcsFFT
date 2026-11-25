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
        QuinnSecond,
        /// <summary>R270: the window's OWN main lobe, fit to the measured
        /// bin ratio — exact for every cosine-sum window (see
        /// EstimateDeltaWindowMatched).</summary>
        WindowMatched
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
        /// <summary>R270 (his precision verdict: «نمی‌شه که توی یه معادله
        /// ساده فرکانس دقیق در بیاد ولی توی FFT فرکانس دقیق در نیاد»):
        /// THE WINDOW-MATCHED ESTIMATOR. The classic estimators assume the
        /// rectangular sinc kernel — under Blackman his 50 Hz tone (bin
        /// 20.48 at 10 kS/s, 4096) read 48.8: HALF A BIN of window bias,
        /// the raw bin wearing an estimator's name. This estimator knows
        /// the window's OWN main lobe: a cosine-sum window with
        /// coefficients c0..cK has the amplitude profile
        /// P(m, d) = |sum (ci/2)(sinc(m-d-i) + sinc(m+d... symmetric))|
        /// so the NEIGHBOUR RATIO |X[k-1]|/|X[k+1]| is a monotone function
        /// of the sub-bin offset d over (-0.5, 0.5) — solved by bisection
        /// (60 iterations of a K+1-term sum, exact to ~1e-4 bin at
        /// N >= 1024). Scale-free and phase-free (a pure magnitude ratio),
        /// correct for ANY cosine-sum window (Rect/Hann/Hamming/Blackman/
        /// Harris/FlatTop); the parametric windows (Kaiser/Gaussian) have
        /// no coefficients — the caller falls back to Jacobsen.
        /// R270a (his console run caught it — both off-bin laws read the
        /// raw bin, delta 0.0000): the kernel here is the CENTERED
        /// window's lobe, so the coefficients carry the centering flip
        /// c_i*(-1)^i (see the kernel construction below). The raw
        /// time-domain signs model a lobe with an INTERIOR zero inside
        /// the neighbour band (0.5..1.5 bins) — the measured ratio then
        /// never brackets and every off-bin tone honestly falls back to
        /// the raw bin.</summary>
        public static double EstimateDeltaWindowMatched(double[] re, double[] im,
                                                        int k, double[] coefficients,
                                                        bool clampDelta,
                                                        out double fittedAmplitude)
        {
            // R272: the fitted scale IS the tone's amplitude (0 on every
            // early exit — the caller falls back to the peak-bin law).
            fittedAmplitude = 0.0;
            if (re == null || im == null || coefficients == null)
            {
                throw new ArgumentNullException();
            }
            if (k <= 0 || k + 1 >= re.Length || coefficients.Length == 0)
            {
                return 0.0;
            }
            double mLeft = Math.Sqrt(re[k - 1] * re[k - 1] + im[k - 1] * im[k - 1]);
            double mRight = Math.Sqrt(re[k + 1] * re[k + 1] + im[k + 1] * im[k + 1]);
            if (!(mLeft > 1e-30) || !(mRight > 1e-30))
            {
                return 0.0;   // a one-sided lobe (nothing to ratio)
            }
            // R272: the amplitude law needs the true transform length (the
            // full N-point arrays every caller passes; a non-power-of-two
            // length cannot be a transform — the honest no-fit exit).
            bool lengthIsTransform = re.Length > 2 && (re.Length & (re.Length - 1)) == 0;
            double ratio = mLeft / mRight;
            // R270a (his console run caught it — both off-bin laws read
            // the RAW bin, delta=0.0000): the leakage kernel is the
            // CENTERED window's response, not the time-domain series.
            // Centering flips every other coefficient —
            // cos(2*PI*i*(n-N/2)/N) = (-1)^i * cos(2*PI*i*n/N) — so the
            // kernel's coefficients are c_i * (-1)^i. Fed the causal
            // signs, the modeled lobe grows a spurious INTERIOR zero
            // (~0.68 bins under Blackman) inside the neighbour band
            // (0.5..1.5): the measured ratio then never brackets and the
            // estimator honestly returns the raw bin — his bench number
            // laundered through a different fallback (mirror_r270a).
            double[] kernel = new double[coefficients.Length];
            for (int i = 0; i < coefficients.Length; i++)
            {
                kernel[i] = (i & 1) == 0 ? coefficients[i] : -coefficients[i];
            }
            double lo = -0.5, hi = 0.5;
            double flo = ProfileRatio(kernel, lo) - ratio;
            double fhi = ProfileRatio(kernel, hi) - ratio;
            if (flo == 0.0) return ClampDelta(lo, clampDelta);
            if (fhi == 0.0) return ClampDelta(hi, clampDelta);
            if ((flo > 0.0) == (fhi > 0.0))
            {
                return 0.0;   // not bracketed (noise or a neighbour tone) — the honest raw bin
            }
            double converged = 0.5 * (lo + hi);
            for (int it = 0; it < 60; it++)
            {
                double mid = 0.5 * (lo + hi);
                double fm = ProfileRatio(kernel, mid) - ratio;
                if ((fm > 0.0) == (flo > 0.0))
                {
                    lo = mid;
                    flo = fm;
                }
                else
                {
                    hi = mid;
                }
            }
            converged = 0.5 * (lo + hi);   // R272a (his console caught it — 2776/3): the loop's PRODUCT — the pre-loop seed was STALE (the loop narrows lo/hi, never converged), so every bracketed fit returned delta 0 and the amplitude read Lobe(1-0)
            // R272 (his «1.5 dB» chip vs the panel's line — the peak-bin
            // magnitude is SCALLOPED off-bin; the Db array compensates the
            // window's coherent gain but not the scalloping): the lobe model
            // already knows the tone's true amplitude — the fit's scale.
            // A = |X[k+1]| / ((N/2) * |Lobe(1-delta)|)  (the lobe carries
            // BOTH frequency images — no extra factor of two; mirror_r272:
            // 1.000 V recovered at bin 20.48 under Blackman where the
            // peak-bin compensated law reads 0.89).
            if (lengthIsTransform)
            {
                double lobeRight = Math.Abs(Lobe(kernel, 1.0 - converged));
                if (lobeRight > 1e-12)
                {
                    fittedAmplitude = mRight / (0.5 * re.Length * lobeRight);
                }
            }
            return ClampDelta(converged, clampDelta);
        }

        /// <summary>The window's own neighbour-bin magnitude ratio
        /// |X[k-1]|/|X[k+1]| for a tone at sub-bin offset delta.</summary>
        private static double ProfileRatio(double[] c, double delta)
        {
            double left = Lobe(c, -1.0 - delta);
            double right = Lobe(c, 1.0 - delta);
            double al = Math.Abs(left), ar = Math.Abs(right);
            if (al < 1e-30 || ar < 1e-30) return 1e30;
            return al / ar;
        }

        /// <summary>The windowed kernel's amplitude at bin offset s from
        /// the tone: sum (ci/2)(sinc(s-i) + sinc(s+i)) — the cosine-sum
        /// main lobe (the large-N Dirichlet approximation, O(1/N) error).</summary>
        private static double Lobe(double[] c, double s)
        {
            double sum = 0.0;
            for (int i = 0; i < c.Length; i++)
            {
                sum += 0.5 * c[i] * (Sinc(s - i) + Sinc(s + i));
            }
            return sum;
        }

        private static double Sinc(double x)
        {
            if (Math.Abs(x) < 1e-9) return 1.0;
            double p = Math.PI * x;
            return Math.Sin(p) / p;
        }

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
                // R60 (S13-06 — the linear-domain bias): the three points
                // enter as logarithms. Window main lobes are Gaussian-like,
                // and the parabola fits ln|X| far better than |X| — the
                // measured errors on the 21.25-bin tone (mirror_r60):
                // rect 0.2040 -> 0.1546, Hann 0.0500 -> 0.0155, Gaussian
                // 0.0744 -> 0.0278 bins (the audit's direction; its
                // '<0.01 bin' was the continuous-Gaussian hope — the
                // DFT-sampled lobe is Dirichlet*window, never a pure
                // Gaussian). The 1e-30 floor keeps zeros finite; a NaN
                // magnitude fails the denom guard exactly as before
                // (|NaN| > 1e-30 is false) and ClampDelta remains the
                // last line of defence. ParabolicAmplitude keeps its
                // linear vertex — the audit scoped the DELTA (the
                // frequency was the biased one).
                double alpha = Math.Log(Math.Max(magnitudes[k - 1], 1e-30));
                double beta = Math.Log(Math.Max(magnitudes[k], 1e-30));
                double gamma = Math.Log(Math.Max(magnitudes[k + 1], 1e-30));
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

        /// <summary>R7-1/F-08: the CENTERED lobe kernel (the R270a law:
        /// every odd coefficient sign-flipped — the leakage kernel is the
        /// CENTERED window's response, cos(2*PI*i*(n-N/2)/N) flips every
        /// other coefficient; the causal signs grow a spurious interior
        /// zero that breaks the lobe model). The caller divides the raw
        /// harmonic bins by the kernel's own gain at each harmonic's
        /// sub-bin offset — the same lobe model the WindowMatched fit
        /// applies at the fundamental (THD's ratio is ONE law).</summary>
        public static double[] CenteredLobeKernel(double[] coefficients)
        {
            if (coefficients == null) throw new ArgumentNullException("coefficients");
            double[] kernel = new double[coefficients.Length];
            for (int i = 0; i < coefficients.Length; i++)
            {
                kernel[i] = (i & 1) == 0 ? coefficients[i] : -coefficients[i];
            }
            return kernel;
        }

        /// <summary>R7-1/F-08: the window's own main-lobe gain at a sub-bin
        /// offset — |Lobe(kernel, offset)| / |Lobe(kernel, 0)| (1.0 on-bin;
        /// the scalloping a raw off-bin bin carries). The raw harmonic bin
        /// divided by this gain is the tone's amplitude under the same
        /// lobe model the fit uses at the fundamental. The honest
        /// degenerate exits (no DC response, or the offset sits on the
        /// lobe's null) return 1.0 — the raw bin stands, never a
        /// corrected-by-garbage number.</summary>
        public static double WindowLobeGain(double[] kernel, double offsetBins)
        {
            if (kernel == null) throw new ArgumentNullException("kernel");
            double peak = Math.Abs(Lobe(kernel, 0.0));
            if (peak < 1e-12) return 1.0;
            double at = Math.Abs(Lobe(kernel, offsetBins));
            return at < 1e-12 ? 1.0 : at / peak;
        }
    }
}
