// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumPreprocess.cs
// ---------------------------------------------------------------------------
// R240: THE PREPROCESS PAIR — the software equivalent of FFTA's
// ffta_preprocess.c (FFTA_RemoveDcF32 / FFTA_DetrendLinearF32), ported
// formula-exact in double. FFTA mutates in place; the C# convention here
// returns a NEW array (the caller's block is never silently modified).
//
// THE HONEST-DEFAULT LAW (unchanged from R95): DC is REPORTED, never
// silently removed. These are OPTIONS the analyzer exposes explicitly —
// default OFF. When ON, the removed mean / the fitted trend line are
// reported back so nothing disappears silently.
//
// The least-squares detrend fits x[n] ~ a*n + b with double
// accumulators — FFTA's exact normal equations:
//   a = (N*sum(n*x) - sum(n)*sum(x)) / (N*sum(n^2) - sum(n)^2)
//   b = (sum(x) - a*sum(n)) / N
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class SpectrumPreprocess
    {
        /// <summary>Remove the mean: returns a new array plus the removed
        /// mean (FFTA_RemoveDcF32's contract, allocation-style).</summary>
        public static double[] RemoveDc(double[] samples, out double removedMean)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length == 0) throw new ArgumentException("The block is empty.");

            double sum = 0.0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i];
            double mean = sum / samples.Length;

            double[] output = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++) output[i] = samples[i] - mean;
            removedMean = mean;
            return output;
        }

        /// <summary>Remove the least-squares linear trend: returns a new
        /// array plus the fitted slope and intercept (the trend line that
        /// was subtracted — report it, never lose it silently).</summary>
        public static double[] DetrendLinear(double[] samples, out double slope, out double intercept)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length < 2) throw new ArgumentException("Linear detrend needs at least 2 samples.");

            double n = samples.Length;
            double sumN = 0.0, sumN2 = 0.0, sumX = 0.0, sumNX = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double nd = i;
                double xd = samples[i];
                sumN += nd;
                sumN2 += nd * nd;
                sumX += xd;
                sumNX += nd * xd;
            }

            double denom = n * sumN2 - sumN * sumN;
            if (denom == 0.0) throw new InvalidOperationException("The detrend denominator is zero.");

            double a = (n * sumNX - sumN * sumX) / denom;
            double b = (sumX - a * sumN) / n;

            double[] output = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                output[i] = samples[i] - (a * i + b);
            }
            slope = a;
            intercept = b;
            return output;
        }
    }
}
