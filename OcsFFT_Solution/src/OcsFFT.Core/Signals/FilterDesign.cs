// =====================================================================
// ENF OcsFFT — Core / Signals / FilterDesign.cs
// ---------------------------------------------------------------------
// R193 (batch 3 of the scan harvest, gap A6): USER-DEFINED FILTER
// DESIGN. The scan's finding: Tek sells a User-Defined Filter creation
// tool (5-UDFLT), MATLAB ships the Filter Designer app, R&S and VIRTINS
// list user-defined filtering — we had the preset composer (R185's
// lp/hp/movavg/bandpass) but NO place to design a windowed FIR or enter
// b/a coefficients. This engine is that place's Core half (the UI is
// the Filter Designer window; MathEngine exposes fir/firhp/bq so a
// designed filter applies AS A MATH FUNCTION).
//
// THE CONTRACT (the twin of mirror_r193.py's F pins):
//   * FIR: the windowed-sinc low-pass, SUM-NORMALIZED (DC gain exactly
//     1); the high-pass is the SPECTRAL INVERSION (impulse minus LP);
//     the window is the house WindowFunctions (Rect/Hann/Hamming/
//     BlackmanHarris/FlatTop — one window vocabulary everywhere);
//   * IIR: the RBJ audio-EQ-cookbook biquads (LP/HP), a0-normalized to
//     {b0,b1,b2,a1,a2}; the Butterworth q = 1/sqrt(2) reads -3.0103 dB
//     at fc (the analog corner within the bilinear pre-warp);
//   * RationalFilter.Apply: the general b/a difference equation —
//     "enter b/a coefficients" from the scan's own words.
//
// Refusals (ArgumentException, the messages exact — mirror_r193 F5):
//   "The FIR tap count must be an odd number of at least 3, got N."
//   "The sample rate must be positive."
//   "The cutoff must sit strictly between 0 and the Nyquist rate "
//   "(half the sample rate)."
//   "The filter coefficients must not be null or empty."
//   "The frequency must sit between 0 and the Nyquist rate (half the "
//   "sample rate)."
//   "The Q must be positive."
//   "The signal must not be null or empty."
//   "The numerator coefficients must not be null or empty."
//   "The denominator coefficients must not be null or empty."
//   "The denominator's first coefficient must not be zero."
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The windowed-sinc FIR designer + the polynomial
    /// magnitude evaluator.</summary>
    public static class FirDesign
    {
        /// <summary>The windowed-sinc low-pass: h[m] = sinc-normalized
        /// kernel times the house window, sum-normalized so the DC gain
        /// is exactly 1.</summary>
        public static double[] LowPass(int taps, double cutoffHz,
            double sampleRateHz, WindowKind window)
        {
            if (taps < 3 || taps % 2 == 0)
            {
                throw new ArgumentException("The FIR tap count must be an "
                    + "odd number of at least 3, got "
                    + taps.ToString(CultureInfo.InvariantCulture) + ".");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(cutoffHz > 0) || !(cutoffHz < sampleRateHz / 2.0))
            {
                throw new ArgumentException("The cutoff must sit strictly "
                    + "between 0 and the Nyquist rate (half the sample "
                    + "rate).");
            }
            int center = (taps - 1) / 2;
            var h = new double[taps];
            double sum = 0;
            for (int k = 0; k < taps; k++)
            {
                int p = k - center;
                double v;
                if (p == 0)
                {
                    v = 2.0 * cutoffHz / sampleRateHz;
                }
                else
                {
                    v = Math.Sin(2.0 * Math.PI * cutoffHz * p
                        / sampleRateHz) / (Math.PI * p);
                }
                // R107 (S17c2-04, his V2 audit): the SYMMETRIC window — the
                // periodic form (2*pi*k/N) left h[k] != h[N-1-k] and the
                // group delay drifted (5.24 instead of 5.00 at 11 taps): a
                // linear-phase filter needs the 2*pi*k/(N-1) form. Odd-tap
                // designs come out exactly symmetric now and the delay is
                // exactly (taps-1)/2.
                v *= WindowFunctions.SymmetricValue(window, k, taps);
                h[k] = v;
                sum += v;
            }
            for (int k = 0; k < taps; k++)
            {
                h[k] /= sum;
            }
            return h;
        }

        /// <summary>The high-pass by SPECTRAL INVERSION: the impulse
        /// minus the low-pass (valid for odd taps). DC gain exactly 0,
        /// Nyquist gain the LP's residue away from full.</summary>
        public static double[] HighPass(int taps, double cutoffHz,
            double sampleRateHz, WindowKind window)
        {
            double[] lp = LowPass(taps, cutoffHz, sampleRateHz, window);
            int center = (taps - 1) / 2;
            for (int k = 0; k < taps; k++)
            {
                lp[k] = -lp[k];
            }
            lp[center] += 1.0;
            return lp;
        }

        /// <summary>Windowed-sinc Band-Pass FIR (odd taps), normalized to unity
        /// passband gain at center frequency sqrt(low*high) or arithmetic midpoint.</summary>
        public static double[] BandPass(int taps, double lowCutoffHz, double highCutoffHz,
            double sampleRateHz, WindowKind window)
        {
            if (taps < 3 || taps % 2 == 0)
                throw new ArgumentException("The FIR tap count must be an odd number of at least 3, got " + taps.ToString(CultureInfo.InvariantCulture) + ".");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("The sample rate must be positive.");
            if (!(lowCutoffHz > 0) || !(highCutoffHz < sampleRateHz / 2.0) || !(lowCutoffHz < highCutoffHz))
                throw new ArgumentException("Band-pass cutoffs must satisfy 0 < low < high < fs/2.");

            double[] lpHi = LowPass(taps, highCutoffHz, sampleRateHz, window);
            double[] lpLo = LowPass(taps, lowCutoffHz, sampleRateHz, window);
            var bp = new double[taps];
            for (int k = 0; k < taps; k++) bp[k] = lpHi[k] - lpLo[k];

            double fCenter = 0.5 * (lowCutoffHz + highCutoffHz);
            double w = 2.0 * Math.PI * fCenter / sampleRateHz;
            double re = 0.0, im = 0.0;
            for (int k = 0; k < taps; k++)
            {
                re += bp[k] * Math.Cos(-w * k);
                im += bp[k] * Math.Sin(-w * k);
            }
            double mag = Math.Sqrt(re * re + im * im);
            if (mag > 1e-12)
                for (int k = 0; k < taps; k++) bp[k] /= mag;
            return bp;
        }

        /// <summary>Windowed-sinc Band-Stop (Notch) FIR via spectral inversion of Band-Pass.</summary>
        public static double[] BandStop(int taps, double lowCutoffHz, double highCutoffHz,
            double sampleRateHz, WindowKind window)
        {
            double[] bp = BandPass(taps, lowCutoffHz, highCutoffHz, sampleRateHz, window);
            int center = (taps - 1) / 2;
            for (int k = 0; k < taps; k++) bp[k] = -bp[k];
            bp[center] += 1.0;
            return bp;
        }

        /// <summary>Kaiser window coefficients (beta >= 0), symmetric about center.</summary>
        public static double[] KaiserWindow(int taps, double beta)
        {
            if (taps < 3) throw new ArgumentOutOfRangeException("taps");
            if (beta < 0.0 || double.IsNaN(beta) || double.IsInfinity(beta))
                throw new ArgumentOutOfRangeException("beta");
            double denom = BesselI0(beta);
            var w = new double[taps];
            double half = 0.5 * (taps - 1);
            for (int k = 0; k < taps; k++)
            {
                double r = (k - half) / half;
                double arg = beta * Math.Sqrt(Math.Max(0.0, 1.0 - r * r));
                w[k] = BesselI0(arg) / denom;
            }
            return w;
        }

        /// <summary>Kaiser-windowed FIR design supporting LowPass, HighPass, BandPass, BandStop.</summary>
        public static double[] DesignKaiser(int taps, FilterPassType passType,
            double fcLowHz, double fcHighHz, double sampleRateHz, double beta)
        {
            if (taps < 3 || taps % 2 == 0)
                throw new ArgumentException("The FIR tap count must be an odd number of at least 3, got " + taps.ToString(CultureInfo.InvariantCulture) + ".");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("The sample rate must be positive.");
            double[] win = KaiserWindow(taps, beta);
            int center = (taps - 1) / 2;

            Func<double, double[]> makeLp = delegate(double fc)
            {
                if (!(fc > 0) || !(fc < sampleRateHz / 2.0))
                    throw new ArgumentException("The cutoff must sit strictly between 0 and the Nyquist rate (half the sample rate).");
                var h = new double[taps];
                double sum = 0.0;
                for (int k = 0; k < taps; k++)
                {
                    int p = k - center;
                    double sinc = p == 0 ? (2.0 * fc / sampleRateHz) : (Math.Sin(2.0 * Math.PI * fc * p / sampleRateHz) / (Math.PI * p));
                    h[k] = sinc * win[k];
                    sum += h[k];
                }
                for (int k = 0; k < taps; k++) h[k] /= sum;
                return h;
            };

            if (passType == FilterPassType.LowPass) return makeLp(fcLowHz);
            if (passType == FilterPassType.HighPass)
            {
                double[] lp = makeLp(fcLowHz);
                for (int k = 0; k < taps; k++) lp[k] = -lp[k];
                lp[center] += 1.0;
                return lp;
            }
            if (!(fcLowHz > 0) || !(fcHighHz < sampleRateHz / 2.0) || !(fcLowHz < fcHighHz))
                throw new ArgumentException("Band cutoffs must satisfy 0 < low < high < fs/2.");
            double[] hi = makeLp(fcHighHz);
            double[] lo = makeLp(fcLowHz);
            var bp = new double[taps];
            for (int k = 0; k < taps; k++) bp[k] = hi[k] - lo[k];
            double fCenter = 0.5 * (fcLowHz + fcHighHz);
            double w = 2.0 * Math.PI * fCenter / sampleRateHz;
            double re = 0.0, im = 0.0;
            for (int k = 0; k < taps; k++) { re += bp[k] * Math.Cos(-w * k); im += bp[k] * Math.Sin(-w * k); }
            double mag = Math.Sqrt(re * re + im * im);
            if (mag > 1e-12) for (int k = 0; k < taps; k++) bp[k] /= mag;
            if (passType == FilterPassType.BandPass) return bp;
            for (int k = 0; k < taps; k++) bp[k] = -bp[k];
            bp[center] += 1.0;
            return bp;
        }

        private static double BesselI0(double x)
        {
            double ax = Math.Abs(x);
            double y = 1.0;
            double term = 1.0;
            double halfX = 0.5 * ax;
            for (int k = 1; k <= 32; k++)
            {
                term *= (halfX / k) * (halfX / k);
                y += term;
                if (term < 1e-16 * y) break;
            }
            return y;
        }

        /// <summary>Evaluate complex frequency response H(e^jw) of FIR taps at frequencyHz.</summary>
        public static void FrequencyResponse(IList<double> taps, double sampleRateHz, double frequencyHz,
            out double magDb, out double phaseDeg)
        {
            if (taps == null || taps.Count == 0)
                throw new ArgumentException("The filter coefficients must not be null or empty.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("The sample rate must be positive.");
            if (!(frequencyHz >= 0) || !(frequencyHz <= sampleRateHz / 2.0))
                throw new ArgumentException("The frequency must sit between 0 and the Nyquist rate (half the sample rate).");

            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            double accRe = 0.0, accIm = 0.0;
            double zRe = Math.Cos(-w), zIm = Math.Sin(-w);
            for (int m = taps.Count - 1; m >= 0; m--)
            {
                double nr = accRe * zRe - accIm * zIm + taps[m];
                accIm = accRe * zIm + accIm * zRe;
                accRe = nr;
            }
            double mag = Math.Sqrt(accRe * accRe + accIm * accIm);
            magDb = mag > 1e-18 ? 20.0 * Math.Log10(mag) : -360.0;
            phaseDeg = Math.Atan2(accIm, accRe) * (180.0 / Math.PI);
        }

        /// <summary>Analytical group delay (in samples) of FIR filter at frequencyHz.</summary>
        public static double GroupDelaySamples(IList<double> taps, double sampleRateHz, double frequencyHz)
        {
            if (taps == null || taps.Count == 0) return 0.0;
            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            double hRe = 0.0, hIm = 0.0, dhRe = 0.0, dhIm = 0.0;
            for (int n = 0; n < taps.Count; n++)
            {
                double c = Math.Cos(-w * n), s = Math.Sin(-w * n);
                hRe += taps[n] * c;
                hIm += taps[n] * s;
                dhRe += n * taps[n] * c;
                dhIm += n * taps[n] * s;
            }
            double mag2 = hRe * hRe + hIm * hIm;
            if (mag2 < 1e-24) return 0.5 * (taps.Count - 1);
            return (dhRe * hRe + dhIm * hIm) / mag2;
        }

        /// <summary>Cumulative sum step response of FIR taps.</summary>
        public static double[] StepResponse(IList<double> taps, int length)
        {
            if (taps == null || taps.Count == 0) throw new ArgumentException("The filter coefficients must not be null or empty.");
            if (length < 1) length = taps.Count;
            var step = new double[length];
            double acc = 0.0;
            for (int i = 0; i < length; i++)
            {
                if (i < taps.Count) acc += taps[i];
                step[i] = acc;
            }
            return step;
        }

        /// <summary>|H(e^jw)| in dB of FIR taps at f — the polynomial
        /// evaluation (a biquad is NOT a polynomial; use
        /// BiquadDesign.MagnitudeDb for that).</summary>
        public static double MagnitudeDb(IList<double> taps,
            double sampleRateHz, double frequencyHz)
        {
            if (taps == null || taps.Count == 0)
            {
                throw new ArgumentException("The filter coefficients must "
                    + "not be null or empty.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(frequencyHz >= 0)
                || !(frequencyHz <= sampleRateHz / 2.0))
            {
                throw new ArgumentException("The frequency must sit "
                    + "between 0 and the Nyquist rate (half the sample "
                    + "rate).");
            }
            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            // Horner in e^-jw: acc = acc*z + h[m], walked from the last
            // tap down (no complex type needed on this old C#).
            double accRe = 0, accIm = 0;
            double zRe = Math.Cos(-w), zIm = Math.Sin(-w);
            for (int m = taps.Count - 1; m >= 0; m--)
            {
                double nr = accRe * zRe - accIm * zIm + taps[m];
                accIm = accRe * zIm + accIm * zRe;
                accRe = nr;
            }
            double mag = Math.Sqrt(accRe * accRe + accIm * accIm);
            if (mag == 0)
            {
                return double.NegativeInfinity;
            }
            return 20.0 * Math.Log10(mag);
        }
    }

    /// <summary>The RBJ biquad designer + the transfer-function
    /// magnitude evaluator.</summary>
    public static class BiquadDesign
    {
        /// <summary>The RBJ low-pass biquad, a0-normalized:
        /// {b0, b1, b2, a1, a2}.</summary>
        public static double[] LowPass(double cutoffHz,
            double sampleRateHz, double q)
        {
            Validate(cutoffHz, sampleRateHz, q);
            double w0 = 2.0 * Math.PI * cutoffHz / sampleRateHz;
            double c = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha;
            return new[]
            {
                (1.0 - c) / 2.0 / a0, (1.0 - c) / a0, (1.0 - c) / 2.0 / a0,
                -2.0 * c / a0, (1.0 - alpha) / a0
            };
        }

        /// <summary>The RBJ high-pass biquad, a0-normalized.</summary>
        public static double[] HighPass(double cutoffHz,
            double sampleRateHz, double q)
        {
            Validate(cutoffHz, sampleRateHz, q);
            double w0 = 2.0 * Math.PI * cutoffHz / sampleRateHz;
            double c = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha;
            return new[]
            {
                (1.0 + c) / 2.0 / a0, -(1.0 + c) / a0, (1.0 + c) / 2.0 / a0,
                -2.0 * c / a0, (1.0 - alpha) / a0
            };
        }

        /// <summary>LX-05.1: RBJ constant-0-dB-peak Band-Pass biquad, a0-normalized.</summary>
        public static double[] BandPass(double centerHz, double sampleRateHz, double q)
        {
            Validate(centerHz, sampleRateHz, q);
            double w0 = 2.0 * Math.PI * centerHz / sampleRateHz;
            double c = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha;
            return new[]
            {
                alpha / a0, 0.0, -alpha / a0,
                -2.0 * c / a0, (1.0 - alpha) / a0
            };
        }

        /// <summary>LX-05.1: RBJ Band-Stop (Notch) biquad, a0-normalized.</summary>
        public static double[] BandStop(double centerHz, double sampleRateHz, double q)
        {
            Validate(centerHz, sampleRateHz, q);
            double w0 = 2.0 * Math.PI * centerHz / sampleRateHz;
            double c = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha;
            return new[]
            {
                1.0 / a0, -2.0 * c / a0, 1.0 / a0,
                -2.0 * c / a0, (1.0 - alpha) / a0
            };
        }

        /// <summary>LX-05.1: RBJ Peaking EQ biquad, a0-normalized.</summary>
        public static double[] Peaking(double centerHz, double sampleRateHz, double q, double dBgain)
        {
            Validate(centerHz, sampleRateHz, q);
            double a = Math.Pow(10.0, dBgain / 40.0);
            double w0 = 2.0 * Math.PI * centerHz / sampleRateHz;
            double c = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * q);
            double a0 = 1.0 + alpha / a;
            return new[]
            {
                (1.0 + alpha * a) / a0, -2.0 * c / a0, (1.0 - alpha * a) / a0,
                -2.0 * c / a0, (1.0 - alpha / a) / a0
            };
        }

        /// <summary>LX-05.1: RBJ Low-Shelf biquad (slope S > 0), a0-normalized.</summary>
        public static double[] LowShelf(double shelfHz, double sampleRateHz, double slopeS, double dBgain)
        {
            Validate(shelfHz, sampleRateHz, slopeS);
            double a = Math.Pow(10.0, dBgain / 40.0);
            double w0 = 2.0 * Math.PI * shelfHz / sampleRateHz;
            double c = Math.Cos(w0);
            double s = Math.Sin(w0);
            double alpha = s / 2.0 * Math.Sqrt((a + 1.0 / a) * (1.0 / slopeS - 1.0) + 2.0);
            double twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;
            double a0 = (a + 1.0) + (a - 1.0) * c + twoSqrtAAlpha;
            return new[]
            {
                a * ((a + 1.0) - (a - 1.0) * c + twoSqrtAAlpha) / a0,
                2.0 * a * ((a - 1.0) - (a + 1.0) * c) / a0,
                a * ((a + 1.0) - (a - 1.0) * c - twoSqrtAAlpha) / a0,
                -2.0 * ((a - 1.0) + (a + 1.0) * c) / a0,
                ((a + 1.0) + (a - 1.0) * c - twoSqrtAAlpha) / a0
            };
        }

        /// <summary>LX-05.1: RBJ High-Shelf biquad (slope S > 0), a0-normalized.</summary>
        public static double[] HighShelf(double shelfHz, double sampleRateHz, double slopeS, double dBgain)
        {
            Validate(shelfHz, sampleRateHz, slopeS);
            double a = Math.Pow(10.0, dBgain / 40.0);
            double w0 = 2.0 * Math.PI * shelfHz / sampleRateHz;
            double c = Math.Cos(w0);
            double s = Math.Sin(w0);
            double alpha = s / 2.0 * Math.Sqrt((a + 1.0 / a) * (1.0 / slopeS - 1.0) + 2.0);
            double twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;
            double a0 = (a + 1.0) - (a - 1.0) * c + twoSqrtAAlpha;
            return new[]
            {
                a * ((a + 1.0) + (a - 1.0) * c + twoSqrtAAlpha) / a0,
                -2.0 * a * ((a - 1.0) + (a + 1.0) * c) / a0,
                a * ((a + 1.0) + (a - 1.0) * c - twoSqrtAAlpha) / a0,
                2.0 * ((a - 1.0) - (a + 1.0) * c) / a0,
                ((a + 1.0) - (a - 1.0) * c - twoSqrtAAlpha) / a0
            };
        }

        /// <summary>Validate the shared design parameters (rate, cutoff
        /// in (0, fs/2), q positive) — the designers' front
        /// door.</summary>
        public static void Validate(double cutoffHz, double sampleRateHz,
            double q)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(cutoffHz > 0) || !(cutoffHz < sampleRateHz / 2.0))
            {
                throw new ArgumentException("The cutoff must sit strictly "
                    + "between 0 and the Nyquist rate (half the sample "
                    + "rate).");
            }
            if (!(q > 0))
            {
                throw new ArgumentException("The Q must be positive.");
            }
        }

        /// <summary>|H(e^jw)| in dB of a {b0,b1,b2,a1,a2} biquad at f —
        /// the TRANSFER FUNCTION (numerator over denominator), never the
        /// FIR polynomial sum (the mirror's F3 lesson).</summary>
        public static double MagnitudeDb(double[] biquad,
            double sampleRateHz, double frequencyHz)
        {
            if (biquad == null || biquad.Length != 5)
            {
                throw new ArgumentException("The biquad must carry "
                    + "b0,b1,b2,a1,a2.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (!(frequencyHz >= 0)
                || !(frequencyHz <= sampleRateHz / 2.0))
            {
                throw new ArgumentException("The frequency must sit "
                    + "between 0 and the Nyquist rate (half the sample "
                    + "rate).");
            }
            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            double cRe = Math.Cos(-w), cIm = Math.Sin(-w);
            // z = e^-jw; num = b0 + b1 z + b2 z^2; den = 1 + a1 z + a2 z^2
            double z2Re = cRe * cRe - cIm * cIm;
            double z2Im = 2.0 * cRe * cIm;
            double numRe = biquad[0] + biquad[1] * cRe + biquad[2] * z2Re;
            double numIm = biquad[1] * cIm + biquad[2] * z2Im;
            double denRe = 1.0 + biquad[3] * cRe + biquad[4] * z2Re;
            double denIm = biquad[3] * cIm + biquad[4] * z2Im;
            double num = Math.Sqrt(numRe * numRe + numIm * numIm);
            double den = Math.Sqrt(denRe * denRe + denIm * denIm);
            if (num == 0)
            {
                return double.NegativeInfinity;
            }
            return 20.0 * Math.Log10(num / den);
        }
    }

    /// <summary>The general b/a difference equation — "enter b/a
    /// coefficients" applied to a signal (the FIR convolution and the
    /// biquad recursion are both this).</summary>
    public static class RationalFilter
    {
        /// <summary>y[n] = (sum b[k] x[n-k] - sum a[k] y[n-k]) / a[0],
        /// causal, zero history.</summary>
        public static double[] Apply(double[] samples, double[] b, double[] a)
        {
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException(
                    "The signal must not be null or empty.");
            }
            if (b == null || b.Length == 0)
            {
                throw new ArgumentException("The numerator coefficients "
                    + "must not be null or empty.");
            }
            if (a == null || a.Length == 0)
            {
                throw new ArgumentException("The denominator coefficients "
                    + "must not be null or empty.");
            }
            if (a[0] == 0)
            {
                throw new ArgumentException("The denominator's first "
                    + "coefficient must not be zero.");
            }
            var y = new double[samples.Length];
            for (int n = 0; n < samples.Length; n++)
            {
                double acc = 0;
                for (int k = 0; k < b.Length; k++)
                {
                    if (n - k >= 0)
                    {
                        acc += b[k] * samples[n - k];
                    }
                }
                for (int k = 1; k < a.Length; k++)
                {
                    if (n - k >= 0)
                    {
                        acc -= a[k] * y[n - k];
                    }
                }
                y[n] = acc / a[0];
            }
            return y;
        }

        /// <summary>Evaluate complex frequency response H(e^jw) = B(e^-jw) / A(e^-jw) at frequencyHz.</summary>
        public static void FrequencyResponse(IList<double> b, IList<double> a, double sampleRateHz, double frequencyHz,
            out double magDb, out double phaseDeg)
        {
            if (b == null || b.Count == 0) throw new ArgumentException("The numerator coefficients must not be null or empty.");
            if (a == null || a.Count == 0) throw new ArgumentException("The denominator coefficients must not be null or empty.");
            if (a[0] == 0.0) throw new ArgumentException("The denominator's first coefficient must not be zero.");
            if (!(sampleRateHz > 0.0)) throw new ArgumentException("The sample rate must be positive.");

            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            double numRe = 0.0, numIm = 0.0;
            for (int k = 0; k < b.Count; k++)
            {
                numRe += b[k] * Math.Cos(-w * k);
                numIm += b[k] * Math.Sin(-w * k);
            }
            double denRe = 0.0, denIm = 0.0;
            for (int k = 0; k < a.Count; k++)
            {
                denRe += a[k] * Math.Cos(-w * k);
                denIm += a[k] * Math.Sin(-w * k);
            }
            double denMag2 = denRe * denRe + denIm * denIm;
            if (denMag2 < 1e-30) { magDb = 120.0; phaseDeg = 0.0; return; }
            double hRe = (numRe * denRe + numIm * denIm) / denMag2;
            double hIm = (numIm * denRe - numRe * denIm) / denMag2;
            double mag = Math.Sqrt(hRe * hRe + hIm * hIm);
            magDb = mag > 1e-18 ? 20.0 * Math.Log10(mag) : -360.0;
            phaseDeg = Math.Atan2(hIm, hRe) * (180.0 / Math.PI);
        }
    }
}
