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
//   * a PURE bin-centered tone reads its exact rms A/sqrt(2) on the
//     exact bin and leaves a NUMERICALLY ZERO residual — the split
//     explains the total: TJ = sqrt(PJ^2 + RJ^2);
//   * the spur search is k = 1..N2/2, the FIRST maximum wins;
//   * the PJ tone is reconstructed in the TIME domain from the bin's
//     complex value (the inverse-DFT relation for one conjugate pair),
//     then subtracted over the ORIGINAL N samples — the zero padding
//     never dilutes the estimate;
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

            var result = new JitterSplit();
            result.SpurBin = spur;
            result.PjFrequencyHz = spur * edgeRateHz / n2;
            result.PjRmsSeconds = Math.Sqrt(
                re[spur] * re[spur] + im[spur] * im[spur])
                * Math.Sqrt(2.0) / n2;

            // the PJ tone reconstructed in the time domain (the
            // inverse-DFT relation for one conjugate pair), subtracted
            // over the ORIGINAL N samples — the padding never dilutes
            double residualSq = 0, totalSq = 0;
            for (int i = 0; i < n; i++)
            {
                double angle = 2.0 * Math.PI * spur * i / n2;
                double pj = (2.0 / n2)
                    * (re[spur] * Math.Cos(angle)
                       - im[spur] * Math.Sin(angle));
                double residual = x[i] - pj;
                residualSq += residual * residual;
                totalSq += x[i] * x[i];
            }
            result.RjSeconds = Math.Sqrt(residualSq / n);
            result.TjRmsSeconds = Math.Sqrt(totalSq / n);
            return result;
        }
    }
}
