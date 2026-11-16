// =====================================================================
// ENF OcsFFT — Core / Signals / FilterVerifier.cs
// ---------------------------------------------------------------------
// LX-05.10: Full filter verification loop (no MATLAB required):
//   * Compares reference C# output against FPGA/Vivado/STM32 target output
//   * Computes SQNR (dB), SNR (dB), MSE, RMSE, max abs error, Pearson r,
//     error FFT spectrum + spurious peak, and lag via cross-correlation
//   * Produces LX-03 VerdictStatus + actionable engineering findings
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class FilterVerificationOptions
    {
        public double PassSqnrDb = 70.0;
        public double SuspectSqnrDb = 55.0;
        public double MaxAcceptableDelayErrorSamples = 1;
        public double MinCorrelation = 0.999;
        public double SpuriousFailDbfs = -55.0;
    }

    public sealed class FilterVerificationResult
    {
        public double SnrDb;
        public double SqnrDb;
        public double Mse;
        public double Rmse;
        public double MaxAbsError;
        public int PeakErrorIndex;
        public double CorrelationCoeff;
        public double[] ErrorSpectrumDb = new double[0];
        public double SpuriousPeakDbfs = double.NegativeInfinity;
        public double SpuriousFreqHz;
        public int GroupDelayErrorSamples;
        public VerdictStatus Verdict = VerdictStatus.Unknown;
        public List<string> Findings = new List<string>();
    }

    public static class FilterVerifier
    {
        public static double[] RunReference(double[] firTaps, double[] input)
        {
            return RationalFilter.Apply(input, firTaps, new[] { 1.0 });
        }

        public static double[] RunReference(SosFilter sos, double[] input)
        {
            if (sos == null) throw new ArgumentNullException("sos");
            return sos.Apply(input);
        }

        public static FilterVerificationResult Compare(
            double[] referenceOutput,
            double[] targetOutput,
            double sampleRateHz,
            FilterVerificationOptions options = null)
        {
            if (referenceOutput == null) throw new ArgumentNullException("referenceOutput");
            if (targetOutput == null) throw new ArgumentNullException("targetOutput");
            if (referenceOutput.Length != targetOutput.Length || referenceOutput.Length < 4)
                throw new ArgumentException("Reference and target outputs must match and have >= 4 samples.");
            if (!(sampleRateHz > 0.0)) throw new ArgumentOutOfRangeException("sampleRateHz");

            FilterVerificationOptions opt = options ?? new FilterVerificationOptions();
            int n = referenceOutput.Length;
            var err = new double[n];

            double sumRefSq = 0.0, sumErrSq = 0.0;
            double maxErr = 0.0;
            int maxIdx = 0;
            double meanRef = 0.0, meanTgt = 0.0;
            for (int i = 0; i < n; i++)
            {
                meanRef += referenceOutput[i];
                meanTgt += targetOutput[i];
            }
            meanRef /= n;
            meanTgt /= n;

            double cov = 0.0, varRef = 0.0, varTgt = 0.0;
            for (int i = 0; i < n; i++)
            {
                double r = referenceOutput[i];
                double t = targetOutput[i];
                double e = r - t;
                err[i] = e;
                sumRefSq += r * r;
                sumErrSq += e * e;
                if (Math.Abs(e) > maxErr) { maxErr = Math.Abs(e); maxIdx = i; }

                double dr = r - meanRef;
                double dt = t - meanTgt;
                cov += dr * dt;
                varRef += dr * dr;
                varTgt += dt * dt;
            }

            double mse = sumErrSq / n;
            double rmse = Math.Sqrt(mse);
            double rmsRef = Math.Sqrt(sumRefSq / n);
            double sqnr = rmse > 1e-18 ? 20.0 * Math.Log10(rmsRef / rmse) : double.PositiveInfinity;
            double snr = sumErrSq > 1e-30 ? 10.0 * Math.Log10(sumRefSq / sumErrSq) : double.PositiveInfinity;
            double corr = (varRef > 1e-30 && varTgt > 1e-30) ? (cov / Math.Sqrt(varRef * varTgt)) : 0.0;

            // Error FFT spectrum (power-of-two)
            int nFft = 1;
            while (nFft < n) nFft <<= 1;
            if (nFft > n && n >= 16)
            {
                nFft >>= 1; // largest power-of-two <= n to avoid zero-pad step discontinuity
            }
            var errBlock = new double[nFft];
            Array.Copy(err, 0, errBlock, 0, Math.Min(n, nFft));
            double[] winErr = WindowFunctions.Apply(WindowKind.Hann, errBlock);
            int half = nFft / 2 + 1;
            var re = new double[half];
            var im = new double[half];
            FftEngine.RealForward(winErr, re, im);
            var errSpecDb = new double[half];
            double spurPeak = double.NegativeInfinity;
            double spurFreq = 0.0;
            double cg = WindowFunctions.CoherentGain(WindowKind.Hann);
            double scale = 1.0 / (nFft * cg);
            double refScale = Math.Max(rmsRef, 1e-12);

            for (int k = 0; k < half; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * scale * (k > 0 && k < nFft / 2 ? 2.0 : 1.0);
                double db = mag > 1e-18 ? 20.0 * Math.Log10(mag / refScale) : -360.0;
                errSpecDb[k] = db;
                if (db > spurPeak)
                {
                    spurPeak = db;
                    spurFreq = k * sampleRateHz / nFft;
                }
            }

            // Cross-correlation lag search over [-maxLag, +maxLag]
            int maxLag = Math.Min(64, n / 4);
            int bestLag = 0;
            double bestCorr = double.NegativeInfinity;
            for (int lag = -maxLag; lag <= maxLag; lag++)
            {
                double sum = 0.0;
                for (int i = 0; i < n; i++)
                {
                    int j = i + lag;
                    if (j >= 0 && j < n) sum += referenceOutput[i] * targetOutput[j];
                }
                if (sum > bestCorr)
                {
                    bestCorr = sum;
                    bestLag = lag;
                }
            }

            var findings = new List<string>();
            VerdictStatus verdict = VerdictStatus.Pass;
            if (!double.IsInfinity(sqnr) && sqnr < opt.SuspectSqnrDb)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("SQNR=" + sqnr.ToString("0.1", CultureInfo.InvariantCulture)
                    + " dB < " + opt.SuspectSqnrDb.ToString("0.0", CultureInfo.InvariantCulture)
                    + " dB — word length insufficient (e.g. upgrade Q12/Q15 -> Q18).");
            }
            else if (!double.IsInfinity(sqnr) && sqnr < opt.PassSqnrDb)
            {
                verdict = VerdictStatus.Suspect;
                findings.Add("SQNR=" + sqnr.ToString("0.1", CultureInfo.InvariantCulture)
                    + " dB is marginal (< " + opt.PassSqnrDb.ToString("0.0", CultureInfo.InvariantCulture) + " dB).");
            }

            if (Math.Abs(bestLag) > opt.MaxAcceptableDelayErrorSamples)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Group delay mismatch of " + bestLag.ToString(CultureInfo.InvariantCulture)
                    + " samples — check pipeline latency in FPGA/MCU implementation.");
            }
            if (spurPeak > opt.SpuriousFailDbfs)
            {
                if (verdict == VerdictStatus.Pass) verdict = VerdictStatus.Suspect;
                findings.Add("Spurious peak at " + spurFreq.ToString("0.0", CultureInfo.InvariantCulture)
                    + " Hz (" + spurPeak.ToString("0.1", CultureInfo.InvariantCulture)
                    + " dBFS) — check rounding mode (truncation vs round-to-nearest).");
            }
            if (corr < opt.MinCorrelation)
            {
                verdict = VerdictStatus.Fail;
                findings.Add("Low correlation (" + corr.ToString("F6", CultureInfo.InvariantCulture)
                    + ") — verify tap ordering, sign, or bit-width saturation.");
            }

            return new FilterVerificationResult
            {
                SnrDb = snr,
                SqnrDb = sqnr,
                Mse = mse,
                Rmse = rmse,
                MaxAbsError = maxErr,
                PeakErrorIndex = maxIdx,
                CorrelationCoeff = corr,
                ErrorSpectrumDb = errSpecDb,
                SpuriousPeakDbfs = spurPeak,
                SpuriousFreqHz = spurFreq,
                GroupDelayErrorSamples = bestLag,
                Verdict = verdict,
                Findings = findings
            };
        }
    }
}
