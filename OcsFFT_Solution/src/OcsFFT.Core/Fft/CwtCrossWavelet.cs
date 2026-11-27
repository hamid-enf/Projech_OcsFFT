// R196.CROSS — Cross-wavelet and magnitude-squared coherence for 2 channels
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public sealed class CrossResult
    {
        public double[,] CrossPower;
        public double[,] Coherence;
        public double[] FrequencyHz;
        public double[] ScaleSamples;
    }

    public static class CwtCrossWavelet
    {
        public static CrossResult Analyze(double[] a, double[] b, double fs, int octaves, int voices)
        {
            var ra = CwtAnalysis.Analyze(a, fs, octaves, voices);
            var rb = CwtAnalysis.Analyze(b, fs, octaves, voices);
            int scales = ra.ScaleSamples.Length, n = ra.MagnitudeSq.GetLength(1);
            var cross = new double[scales, n];
            var coh = new double[scales, n];
            for (int m = 0; m < scales; m++)
                for (int t = 0; t < n; t++)
                {
                    double pa = Math.Sqrt(ra.MagnitudeSq[m, t]);
                    double pb = Math.Sqrt(rb.MagnitudeSq[m, t]);
                    cross[m, t] = pa * pb;
                    double denom = Math.Sqrt(ra.MagnitudeSq[m, t] * rb.MagnitudeSq[m, t] + 1e-30);
                    coh[m, t] = cross[m, t] / denom;
                    if (coh[m, t] > 1) coh[m, t] = 1;
                }
            return new CrossResult { CrossPower = cross, Coherence = coh, FrequencyHz = ra.FrequencyHz, ScaleSamples = ra.ScaleSamples };
        }

        public static string CoherenceReport(CrossResult r)
        {
            double sum = 0; int cnt = 0;
            int scales = r.Coherence.GetLength(0), n = r.Coherence.GetLength(1);
            for (int m = 0; m < scales; m++) for (int t = 0; t < n; t++) { sum += r.Coherence[m, t]; cnt++; }
            return $"Coherence mean {sum/cnt:F3} over {scales}x{n}";
        }
    }
}
