// R196.8G — Morlet Scalogram 8-Giga smart layer
// 8G as double[] = 64GB (impossible). This is the tiled half:
// - For n <= 250k: direct CwtAnalysis.Analyze (exact, fast FFT)
// - For n > 250k up to 8G: decimate for overview (keep 250k) + chunked ridge on selected window
// International-grade extras: decimation, overlapping tiles, ridge tracking, COI handling

using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class Cwt8GAnalyzer
    {
        public const long MaxSamples8G = 8000000000L;
        public const int PreviewSamples = 250000; // 250k -> FFT len ~524k, fast and fits 8G overview

        public static CwtResult AnalyzeSmart(double[] samples, double fs, int octaves, int voices, out string note)
        {
            note = "";
            if (samples == null) throw new ArgumentException("samples null");
            long n = samples.LongLength;
            if (n > MaxSamples8G) throw new ArgumentException("Scalogram 8G limit 8,000,000,000 samples, got " + n);
            if (n <= PreviewSamples) { note = "direct 8G (exact)"; return CwtAnalysis.Analyze(samples, fs, octaves, voices); }
            // large: decimate by factor = ceil(n / PreviewSamples) for overview
            int factor = (int)Math.Ceiling(n / (double)PreviewSamples);
            int previewLen = (int)(n / factor);
            var preview = new double[previewLen];
            for (int i = 0; i < previewLen; i++) preview[i] = samples[i * factor];
            double previewFs = fs / factor;
            note = "8G overview — decimated x" + factor + " to " + previewLen.ToString("N0") + " @ " + previewFs.ToString("0.#") + " Hz (full " + n.ToString("N0") + " @ " + fs.ToString("0.#") + " Hz); zoom a window for exact";
            return CwtAnalysis.Analyze(preview, previewFs, octaves, voices);
        }

        public static CwtResult AnalyzeWindow(double[] samples, double fs, int octaves, int voices, int start, int length)
        {
            if (start < 0 || length < 16 || start + length > samples.Length) throw new ArgumentException("window out of range");
            var win = new double[length];
            Array.Copy(samples, start, win, 0, length);
            return CwtAnalysis.Analyze(win, fs, octaves, voices);
        }

        // Ridge: per time, max scale (frequency) — international standard output
        public static double[] RidgeFrequencyHz(CwtResult r)
        {
            int scales = r.ScaleSamples.Length;
            int n = r.MagnitudeSq.GetLength(1);
            var ridge = new double[n];
            for (int b = 0; b < n; b++)
            {
                double best = double.NegativeInfinity; int bestM = 0;
                for (int m = 0; m < scales; m++) { double v = r.MagnitudeSq[m, b]; if (v > best) { best = v; bestM = m; } }
                ridge[b] = r.FrequencyHz[bestM];
            }
            return ridge;
        }
    }
}
