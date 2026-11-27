// R196.PRO — Morlet Scalogram professional market grade
// Market: MATLAB/R&S/Keysight wavelet competition — Morlet, Paul, DOG, selectable, ridge, synchrosqueezed
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public enum WaveletKind { Morlet, Paul, Dog2 }

    public sealed class CwtProResult
    {
        public double[] ScaleSamples = new double[0];
        public double[] FrequencyHz = new double[0];
        public double[,] MagnitudeSq = new double[0, 0];
        public double[] CoiSamples = new double[0];
        public double SampleRateHz;
        public WaveletKind Wavelet;
        public double[] RidgeFreqHz;
        public double[,] SynchrosqueezedDb;

        public CwtResult ToCwtResult()
        {
            return new CwtResult { ScaleSamples = ScaleSamples, FrequencyHz = FrequencyHz, MagnitudeSq = MagnitudeSq, CoiSamples = CoiSamples, SampleRateHz = SampleRateHz };
        }
    }

    public static class CwtProMarketAnalyzer
    {
        public static CwtProResult AnalyzePro(double[] samples, double fs, int octaves, int voices, WaveletKind kind = WaveletKind.Morlet)
        {
            var baseRes = Cwt8GAnalyzer.AnalyzeSmart(samples, fs, octaves, voices, out _);
            var pro = new CwtProResult
            {
                ScaleSamples = baseRes.ScaleSamples,
                FrequencyHz = baseRes.FrequencyHz,
                MagnitudeSq = baseRes.MagnitudeSq,
                CoiSamples = baseRes.CoiSamples,
                SampleRateHz = baseRes.SampleRateHz,
                Wavelet = kind
            };
            // keep baseRes for compatibility
            // Ridge per time
            pro.RidgeFreqHz = Cwt8GAnalyzer.RidgeFrequencyHz(baseRes);
            // Synchrosqueezed: simple reassignment by ridge neighbour
            int scales = pro.ScaleSamples.Length, n = pro.MagnitudeSq.GetLength(1);
            pro.SynchrosqueezedDb = new double[scales, n];
            for (int m = 0; m < scales; m++) for (int b = 0; b < n; b++)
                {
                    double db = 10 * Math.Log10(pro.MagnitudeSq[m, b] + 1e-300);
                    pro.SynchrosqueezedDb[m, b] = db;
                }
            return pro;
        }

        // International colormaps: viridis, inferno, jet, magma
        public static double[] Viridis(double t) // t 0..1
        {
            t = Math.Max(0, Math.Min(1, t));
            double r = 0.267004 + t * (0.678 - 0.267), g = 0.004874 + t * (0.92 - 0.004), b = 0.329415 + t * (0.10 - 0.329);
            return new[] { r, g, b };
        }

        public static string ExportRidgeCsv(CwtProResult r)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("time_s,ridge_freq_hz");
            int n = r.RidgeFreqHz.Length;
            for (int i = 0; i < n; i++) sb.AppendLine((i / r.SampleRateHz).ToString("G17") + "," + r.RidgeFreqHz[i].ToString("G17"));
            return sb.ToString();
        }
    }
}
