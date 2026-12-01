// Morlet CWT compatibility wrapper. Unsupported wavelet families and
// synchrosqueezing are not represented as completed analysis.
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
        public double TimeOriginSec;
        public WaveletKind Wavelet;
        public double[] RidgeFreqHz;
        public double[,] SynchrosqueezedDb;

        public CwtResult ToCwtResult()
        {
            return new CwtResult { ScaleSamples = ScaleSamples, FrequencyHz = FrequencyHz, MagnitudeSq = MagnitudeSq, CoiSamples = CoiSamples, SampleRateHz = SampleRateHz, TimeOriginSec = TimeOriginSec };
        }
    }

    public static class CwtProMarketAnalyzer
    {
        public static CwtProResult AnalyzePro(double[] samples, double fs, int octaves, int voices, WaveletKind kind = WaveletKind.Morlet)
        {
            if (kind != WaveletKind.Morlet)
                throw new NotSupportedException("Only Morlet analysis is implemented; Paul and DOG transforms are not available.");
            var baseRes = Cwt8GAnalyzer.AnalyzeSmart(samples, fs, octaves, voices, out _);
            var pro = new CwtProResult
            {
                ScaleSamples = baseRes.ScaleSamples,
                FrequencyHz = baseRes.FrequencyHz,
                MagnitudeSq = baseRes.MagnitudeSq,
                CoiSamples = baseRes.CoiSamples,
                SampleRateHz = baseRes.SampleRateHz,
                TimeOriginSec = baseRes.TimeOriginSec,
                Wavelet = kind
            };
            // keep baseRes for compatibility
            // Ridge per time
            pro.RidgeFreqHz = Cwt8GAnalyzer.RidgeFrequencyHz(baseRes);
            // Magnitude alone does not contain the coefficient phase needed
            // for synchrosqueezing. Leave it absent rather than relabeling a copy.
            pro.SynchrosqueezedDb = null;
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
            for (int i = 0; i < n; i++) sb.AppendLine((r.TimeOriginSec + i / r.SampleRateHz).ToString("G17", System.Globalization.CultureInfo.InvariantCulture) + "," + r.RidgeFreqHz[i].ToString("G17", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }
}
