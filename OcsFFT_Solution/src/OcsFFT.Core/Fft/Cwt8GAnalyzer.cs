// Morlet scalogram overviews for in-memory waveforms.
// Small arrays are analyzed directly; larger arrays are boxcar-averaged to
// at most 250k samples. This API accepts double[], not an 8G streaming source.

using System;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Fft
{
    public static class Cwt8GAnalyzer
    {
        public const long MaxSamples8G = 8000000000L;
        public const int PreviewSamples = 250000; // 250k -> FFT len ~524k, fast and fits 8G overview

        /// <summary>Validate a decoded capture before treating it as one uniform
        /// scalogram timeline. No reported gaps is not proof of physical continuity.</summary>
        public static string DescribeCapture(CaptureData capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (capture.Samples == null || capture.Samples.Length == 0)
                throw new ArgumentException("Capture has no samples.", "capture");
            if (!(capture.SampleRateHz > 0.0) || !double.IsFinite(capture.SampleRateHz))
                throw new ArgumentException("Capture sample rate must be finite and positive.", "capture");
            if (capture.GapsTruncated || capture.GapsTotalMissing != 0 || (capture.Gaps != null && capture.Gaps.Length != 0))
                throw new ArgumentException("Capture has reported or unlocated gaps; a uniform scalogram would join discontinuous samples. Use a continuous segment.", "capture");
            bool assumed = capture.Provenance == null;
            var provenance = capture.Provenance ?? AcquisitionProvenance.AssumedRaw(capture.SampleRateHz, capture.SampleRateHz);
            var verdict = SpectrumEligibility.Evaluate(provenance);
            if (!verdict.SpectrumAllowed) throw new ArgumentException(verdict.Reason, "capture");
            return (assumed ? "assumed raw (legacy metadata)" : verdict.RepresentationName)
                + "; " + verdict.Disclaimer
                + (capture.Interrupted ? " Interrupted capture." : "")
                + (capture.Recovered ? " Recovered, unverified payload." : "")
                + " No reported gaps; physical continuity unverified.";
        }

        public static CwtResult AnalyzeSmart(double[] samples, double fs, int octaves, int voices, out string note)
        {
            note = "";
            if (samples == null) throw new ArgumentException("samples null");
            long n = samples.LongLength;
            if (n > MaxSamples8G) throw new ArgumentException("Scalogram 8G limit 8,000,000,000 samples, got " + n);
            if (n <= PreviewSamples) { note = "direct (no decimation)"; return CwtAnalysis.Analyze(samples, fs, octaves, voices); }
            int factor;
            double[] preview = CreateOverview(samples, out factor);
            double previewFs = fs / factor;
            note = "overview — boxcar averaged x" + factor + " to " + preview.Length.ToString("N0") + " @ " + previewFs.ToString("0.#") + " Hz (full " + n.ToString("N0") + " @ " + fs.ToString("0.#") + " Hz); time stamps are group centers, incomplete tail omitted; high-frequency detail is lost; boxcar filtering provides limited alias rejection";
            CwtResult result = CwtAnalysis.Analyze(preview, previewFs, octaves, voices);
            result.TimeOriginSec = OverviewTimeOrigin(factor, fs);
            return result;
        }

        internal static double OverviewTimeOrigin(int factor, double sampleRateHz)
        {
            return (factor - 1.0) / (2.0 * sampleRateHz);
        }

        // Non-overlapping equal-width windows keep a uniform output rate.
        // The incomplete final window is omitted rather than mislabelled in time.
        // A boxcar is inexpensive and suppresses aliases better than sample picking,
        // but is not a substitute for a high-rejection anti-alias FIR.
        internal static double[] CreateOverview(double[] samples, out int factor)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            factor = (int)Math.Max(1L, (samples.LongLength + PreviewSamples - 1) / PreviewSamples);
            if (factor == 1) return samples;
            int count = samples.Length / factor;
            var preview = new double[count];
            for (int i = 0; i < count; i++)
            {
                double sum = 0.0;
                int start = i * factor;
                for (int j = 0; j < factor; j++) sum += samples[start + j];
                preview[i] = sum / factor;
            }
            return preview;
        }

        public static CwtResult AnalyzeWindow(double[] samples, double fs, int octaves, int voices, int start, int length)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (start < 0 || length < 16 || start > samples.Length || length > samples.Length - start) throw new ArgumentException("window out of range");
            var win = new double[length];
            Array.Copy(samples, start, win, 0, length);
            CwtResult result = CwtAnalysis.Analyze(win, fs, octaves, voices);
            result.TimeOriginSec = start / fs;
            return result;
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
