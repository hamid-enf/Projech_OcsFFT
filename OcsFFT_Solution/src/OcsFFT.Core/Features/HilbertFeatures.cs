// =====================================================================
// ENF OcsFFT — Core / Features / HilbertFeatures.cs
// ---------------------------------------------------------------------
// LX-02 §2.3: Analytic signal via FftEngine.Forward/Inverse + Marple
// discrete-time Hilbert multiplier, yielding instantaneous envelope and
// unwrapped instantaneous frequency.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Features
{
    public static class HilbertFeatures
    {
        public static void ComputeAnalytic(double[] x, int n, out double[] env, out double[] instPhase)
        {
            int fftN = FftEngine.NextPowerOfTwo(Math.Max(2, n));
            var re = new double[fftN];
            var im = new double[fftN];
            int copyLen = Math.Min(n, fftN);
            double mean = 0.0;
            for (int i = 0; i < copyLen; i++) mean += x[i];
            mean /= Math.Max(1, copyLen);
            for (int i = 0; i < copyLen; i++) re[i] = x[i] - mean;

            FftEngine.Forward(re, im);

            // H[k]: 1 for k=0 and k=N/2, 2 for 1<=k<N/2, 0 for N/2<k<N
            int half = fftN / 2;
            for (int k = 1; k < half; k++)
            {
                re[k] *= 2.0;
                im[k] *= 2.0;
            }
            for (int k = half + 1; k < fftN; k++)
            {
                re[k] = 0.0;
                im[k] = 0.0;
            }

            FftEngine.Inverse(re, im);

            env = new double[n];
            instPhase = new double[n];
            double prevWrapped = 0.0;
            double unwrapped = 0.0;
            for (int i = 0; i < n; i++)
            {
                double r = re[i];
                double m = im[i];
                env[i] = Math.Sqrt(r * r + m * m);
                double ph = Math.Atan2(m, r);
                if (i == 0)
                {
                    unwrapped = ph;
                    prevWrapped = ph;
                }
                else
                {
                    double diff = ph - prevWrapped;
                    while (diff > Math.PI) diff -= 2.0 * Math.PI;
                    while (diff < -Math.PI) diff += 2.0 * Math.PI;
                    unwrapped += diff;
                    prevWrapped = ph;
                }
                instPhase[i] = unwrapped;
            }
        }

        internal static void Compute(double[] x, int n, double fs, string unit, FeatureSet f)
        {
            string u = unit ?? "";
            if (n < 16 || !(fs > 0.0) || double.IsInfinity(fs))
            {
                f.AddInvalid("hilbert_env_mean", u);
                f.AddInvalid("hilbert_env_std", u);
                f.AddInvalid("hilbert_env_crest", "");
                f.AddInvalid("inst_freq_mean", "Hz");
                f.AddInvalid("inst_freq_std", "Hz");
                return;
            }

            double[] env;
            double[] phase;
            ComputeAnalytic(x, n, out env, out phase);

            double sumE = 0.0;
            double sumE2 = 0.0;
            double maxE = 0.0;
            for (int i = 0; i < n; i++)
            {
                double e = env[i];
                sumE += e;
                sumE2 += e * e;
                if (e > maxE) maxE = e;
            }
            double meanE = sumE / n;
            double rmsE = Math.Sqrt(sumE2 / n);
            double ssE = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = env[i] - meanE;
                ssE += d * d;
            }
            double stdE = Math.Sqrt(ssE / (n - 1));

            f.Add("hilbert_env_mean", u, meanE);
            f.Add("hilbert_env_std", u, stdE);
            if (rmsE > 0.0) f.Add("hilbert_env_crest", "", maxE / rmsE);
            else f.AddInvalid("hilbert_env_crest", "");

            // Trim 1 sample edge on each end for cleaner finite-difference instantaneous frequency
            int mCount = n - 1;
            int startIdx = mCount >= 4 ? 1 : 0;
            int endIdx = mCount >= 4 ? mCount - 1 : mCount;
            int usedCount = Math.Max(1, endIdx - startIdx);
            var instF = new double[usedCount];
            double scale = fs / (2.0 * Math.PI);
            double sumF = 0.0;
            for (int i = startIdx; i < endIdx; i++)
            {
                double fi = (phase[i + 1] - phase[i]) * scale;
                instF[i - startIdx] = fi;
                sumF += fi;
            }
            double meanF = sumF / usedCount;
            double ssF = 0.0;
            for (int i = 0; i < usedCount; i++)
            {
                double d = instF[i] - meanF;
                ssF += d * d;
            }
            double stdF = usedCount > 1 ? Math.Sqrt(ssF / (usedCount - 1)) : 0.0;

            f.Add("inst_freq_mean", "Hz", meanF);
            f.Add("inst_freq_std", "Hz", stdF);
        }
    }
}
