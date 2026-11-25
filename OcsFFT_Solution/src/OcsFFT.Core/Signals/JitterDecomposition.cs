// =====================================================================
// ENF OcsFFT — Core / Signals / JitterDecomposition.cs
// ---------------------------------------------------------------------
// R195 (batch 5 of the scan harvest, gap B1): THE JITTER DECOMPOSITION
// — the spectral RJ/PJ split over a TIE series. The scan's finding:
// Keysight EZJIT Plus separates Rj/Dj with spectral and tail-fit RJ
// extraction; we stopped at TIE/eye (the R126 engine).
//
// HONEST SCOPE (documented divergence): the classic Rj/DJ split needs
// pattern context (DDJ is data-dependent). Ours is the SPECTRAL half —
// the Keysight "spectral RJ extraction" family: remove the mean,
// zero-pad to the next power of two, the strongest spectral line is PJ
// (its frequency and rms amplitude), the residual after subtracting
// the reconstructed tone is RJ, the total sigma is TJ. DDJ rides
// inside both numbers unseparated — stated in the UI, never invented
// away.
//
// THE CONTRACT (the twin of mirror_r195.py's J pins):
//   * an observed pure bin-centered tone is fitted on the original
//     samples and leaves a numerically zero residual; PJ is the observed
//     rms of the centered fitted tone (including the unique Nyquist bin),
//     and TJ = sqrt(PJ^2 + RJ^2) within numerical precision;
//   * the spur search is k = 1..N2/2, the FIRST maximum wins;
//   * the FFT chooses a bin; a centered least-squares fit on the
//     ORIGINAL N samples reconstructs the tone without padding dilution;
//   * edgeRateHz is the AVERAGE edge rate of the TIE series (edges per
//     second) — the caller supplies it; the spur frequency is
//     k*·edgeRate/N2.
//
// Refusals (ArgumentException, the messages exact — mirror J2):
//   "The decomposition needs a TIE series."
//   "The edge rate must be positive."
//   "The decomposition needs at least 16 edges."
//   "The TIE values must be finite."
// =====================================================================

using System;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The spectral RJ/PJ split of a TIE series.</summary>
    public sealed class JitterSplit
    {
        /// <summary>The random (residual) jitter, rms seconds.</summary>
        public double RjSeconds;
        /// <summary>The periodic jitter's rms amplitude, seconds.</summary>
        public double PjRmsSeconds;
        /// <summary>The periodic component's frequency, Hz.</summary>
        public double PjFrequencyHz;
        /// <summary>The total rms jitter of the series, seconds.</summary>
        public double TjRmsSeconds;
        /// <summary>The spectral line PJ was read from (bin index in the
        /// padded domain).</summary>
        public int SpurBin;
    }

    /// <summary>The spectral jitter decomposition.</summary>
    public static class JitterDecomposition
    {
        /// <summary>Only a uniformly spaced ideal-edge sequence is suitable
        /// for the edge-index FFT. Estimate its rate from edge timestamps,
        /// not capture duration, which can include long idle portions.</summary>
        public static bool TryUniformEdgeRate(double[] idealTimes, out double edgeRateHz)
        {
            edgeRateHz = double.NaN;
            if (idealTimes == null || idealTimes.Length < 2) return false;
            int n = idealTimes.Length;
            double first = idealTimes[0], last = idealTimes[n - 1];
            double step = (last - first) / (n - 1);
            if (!(step > 0.0) || double.IsInfinity(step) || double.IsNaN(first) || double.IsInfinity(first)) return false;
            for (int i = 1; i < n; i++)
            {
                double t = idealTimes[i];
                if (double.IsNaN(t) || double.IsInfinity(t) || !(t > idealTimes[i - 1])) return false;
                double expected = first + i * step;
                double tolerance = 1e-7 * step + 1e-14 * Math.Abs(expected);
                if (Math.Abs(t - expected) > tolerance) return false;
            }
            edgeRateHz = 1.0 / step;
            return !double.IsInfinity(edgeRateHz);
        }

        /// <summary>For irregular transitions, fit the measured TIE against
        /// the IDEAL timestamps of those transitions. A uniform FFT of only
        /// changed bits would falsely double the periodic frequency.</summary>
        public static JitterSplit AnalyzeTimed(double[] tieSeconds, double[] idealTimesSeconds,
            double bitRateHz)
        {
            if (tieSeconds == null || idealTimesSeconds == null
                || tieSeconds.Length != idealTimesSeconds.Length || tieSeconds.Length < 16
                || !(bitRateHz > 0) || double.IsNaN(bitRateHz) || double.IsInfinity(bitRateHz))
                throw new ArgumentException("Timed jitter requires >=16 matched edges and finite bit rate.");
            int n = tieSeconds.Length;
            double mean = 0;
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(tieSeconds[i]) || double.IsInfinity(tieSeconds[i])
                    || double.IsNaN(idealTimesSeconds[i]) || double.IsInfinity(idealTimesSeconds[i])
                    || (i > 0 && idealTimesSeconds[i] <= idealTimesSeconds[i-1]))
                    throw new ArgumentException("Timed edges must be finite and strictly increasing.");
                mean += tieSeconds[i];
            }
            mean /= n;
            double duration = idealTimesSeconds[n-1] - idealTimesSeconds[0];
            if (!(duration > 0)) throw new ArgumentException("Zero timestamp span.");
            // Candidate grid is set by elapsed time, not by the number of
            // transitions. Intercept is removed from both basis vectors.
            double bestPower = -1, bestF = double.NaN, bestA = 0, bestB = 0;
            double bestMeanCos = 0, bestMeanSin = 0;
            int candidates = (int)Math.Floor(0.48 * bitRateHz * duration * 8);
            for (int bin = 8; bin <= candidates; bin++)
            {
                double f = bin / (8.0 * duration);
                double mc = 0, ms = 0;
                for (int i = 0; i < n; i++)
                {
                    double phi = 2 * Math.PI * f * (idealTimesSeconds[i] - idealTimesSeconds[0]);
                    mc += Math.Cos(phi); ms += Math.Sin(phi);
                }
                mc /= n; ms /= n;
                double cc = 0, ss = 0, cs = 0, yc = 0, ys = 0;
                for (int i = 0; i < n; i++)
                {
                    double phi = 2 * Math.PI * f * (idealTimesSeconds[i] - idealTimesSeconds[0]);
                    double c = Math.Cos(phi) - mc, q = Math.Sin(phi) - ms;
                    cc += c*c; ss += q*q; cs += c*q;
                    yc += (tieSeconds[i]-mean)*c; ys += (tieSeconds[i]-mean)*q;
                }
                double det = cc*ss - cs*cs;
                if (det <= 1e-12) continue;
                double a = (yc*ss - ys*cs)/det, b = (ys*cc - yc*cs)/det;
                double explained = a*yc + b*ys;
                if (explained > bestPower)
                { bestPower = explained; bestF = f; bestA = a; bestB = b; bestMeanCos = mc; bestMeanSin = ms; }
            }
            double total = 0, residual = 0;
            for (int i = 0; i < n; i++)
            {
                double x = tieSeconds[i] - mean;
                double phi = 2*Math.PI*bestF*(idealTimesSeconds[i]-idealTimesSeconds[0]);
                // The fitted regressors were mean-centered, so remove the
                // same centered tone here; raw sin/cos restore a spurious DC
                // offset for irregularly distributed transition times.
                double r = x - (bestA * (Math.Cos(phi) - bestMeanCos)
                    + bestB * (Math.Sin(phi) - bestMeanSin));
                total += x*x; residual += r*r;
            }
            return new JitterSplit
            {
                PjFrequencyHz = bestF,
                PjRmsSeconds = Math.Sqrt((bestA*bestA+bestB*bestB)/2),
                RjSeconds = Math.Sqrt(residual/n), TjRmsSeconds = Math.Sqrt(total/n),
                SpurBin = -1 // irregular timestamps: no FFT bin
            };
        }

        /// <summary>Split a TIE series into RJ (residual) and PJ (the
        /// strongest spectral line), with the total.</summary>
        public static JitterSplit Analyze(double[] tieSeconds,
            double edgeRateHz)
        {
            if (tieSeconds == null || tieSeconds.Length == 0)
            {
                throw new ArgumentException(
                    "The decomposition needs a TIE series.");
            }
            if (!(edgeRateHz > 0))
            {
                throw new ArgumentException(
                    "The edge rate must be positive.");
            }
            int n = tieSeconds.Length;
            if (n < 16)
            {
                throw new ArgumentException(
                    "The decomposition needs at least 16 edges.");
            }
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(tieSeconds[i])
                    || double.IsInfinity(tieSeconds[i]))
                {
                    throw new ArgumentException(
                        "The TIE values must be finite.");
                }
            }

            double mean = 0;
            for (int i = 0; i < n; i++)
            {
                mean += tieSeconds[i];
            }
            mean /= n;

            int n2 = FftEngine.NextPowerOfTwo(n);
            var x = new double[n];              // the mean-removed series
            var re = new double[n2];
            var im = new double[n2];
            for (int i = 0; i < n; i++)
            {
                x[i] = tieSeconds[i] - mean;
                re[i] = x[i];                   // Forward is IN-PLACE -
            }                                   // x survives apart
            FftEngine.Forward(re, im);

            int spur = 1;
            for (int k = 2; k <= n2 / 2; k++)
            {
                if (Math.Sqrt(re[k] * re[k] + im[k] * im[k])
                    > Math.Sqrt(re[spur] * re[spur] + im[spur] * im[spur]))
                {
                    spur = k;
                }
            }

            // FFT chooses the spectral line, but fitting its amplitude
            // must use the N observed samples, not the padded FFT length.
            // Center both bases to fit the same intercept as x. Nyquist is
            // a single real cosine bin, not a conjugate pair.
            bool nyquist = spur == n2 / 2;
            double meanCos = 0.0, meanSin = 0.0;
            for (int i = 0; i < n; i++)
            {
                double angle = 2.0 * Math.PI * spur * i / n2;
                meanCos += Math.Cos(angle);
                if (!nyquist) meanSin += Math.Sin(angle);
            }
            meanCos /= n; meanSin /= n;
            double cc = 0.0, ss = 0.0, cs = 0.0, yc = 0.0, ys = 0.0;
            for (int i = 0; i < n; i++)
            {
                double angle = 2.0 * Math.PI * spur * i / n2;
                double c = Math.Cos(angle) - meanCos;
                double q = nyquist ? 0.0 : Math.Sin(angle) - meanSin;
                cc += c * c; ss += q * q; cs += c * q;
                yc += x[i] * c; ys += x[i] * q;
            }
            double a, b;
            if (nyquist)
            {
                a = yc / cc; b = 0.0;
            }
            else
            {
                double determinant = cc * ss - cs * cs;
                if (!(determinant > 0.0))
                    throw new ArgumentException("The selected spectral line cannot be fitted to this sample span.");
                a = (yc * ss - ys * cs) / determinant;
                b = (ys * cc - yc * cs) / determinant;
            }
            double residualSq = 0, totalSq = 0, pjSq = 0;
            for (int i = 0; i < n; i++)
            {
                double angle = 2.0 * Math.PI * spur * i / n2;
                double pj = a * (Math.Cos(angle) - meanCos)
                    + (nyquist ? 0.0 : b * (Math.Sin(angle) - meanSin));
                double residual = x[i] - pj;
                residualSq += residual * residual;
                totalSq += x[i] * x[i];
                pjSq += pj * pj;
            }
            return new JitterSplit {
                SpurBin = spur, PjFrequencyHz = spur * edgeRateHz / n2,
                PjRmsSeconds = Math.Sqrt(pjSq / n),
                RjSeconds = Math.Sqrt(residualSq / n), TjRmsSeconds = Math.Sqrt(totalSq / n)
            };
        }
    }
}
