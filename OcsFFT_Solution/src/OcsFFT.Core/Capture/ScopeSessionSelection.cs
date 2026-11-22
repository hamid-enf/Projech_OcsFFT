using System;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Pure FFT selection adapter shared by scope and self-tests. No UI or FFT worker
    /// dependence: the app passes its computed scalar snapshot in the declared order.</summary>
    public static class ScopeSessionSelection
    {
        public const int FftMetricCount = 14;
        private static readonly string[] Names = { "FFT block length", "FFT bin width", "Fundamental frequency",
            "Fundamental level", "Fundamental amplitude", "THD", "SNR", "SINAD", "ENOB (noise/SINAD fallback)", "SFDR",
            "Noise floor", "DC offset", "FFT RMS", "FFT sample rate" };
        private static readonly string[] Units = { "samples", "Hz", "Hz", "dB", null, "%", "dB",
            "dB", "bits", "dB", "dB", null, null, "Hz" };
        public static string MetricName(int index) { return Names[index]; }
        public static string MetricUnit(int index, string channelUnit) { return Units[index] ?? channelUnit; }
        /// <summary>The ENOB scalar's meaning depends on which FFT metric
        /// supplied it. Preserve that distinction in the recorded frame,
        /// not only in the scope's transient readout.</summary>
        public static string RecordedMetricName(int index, double[] metrics)
        {
            if (index != 8) return MetricName(index);
            if (metrics == null || metrics.Length != FftMetricCount)
                throw new ArgumentException("An ENOB name requires the full FFT metric snapshot.", "metrics");
            return !double.IsNaN(metrics[6]) && !double.IsInfinity(metrics[6])
                ? "ENOB (noise)" : "ENOBst (sine-test)";
        }

        public static void WriteFft(ScopeSessionWriter writer, int channel, double[] metrics,
            bool[] selected, bool spectrumSelected, double[] binsDb, double binWidthHz,
            string channelUnit, string window, long utcTicks)
        {
            if (writer == null) throw new ArgumentNullException("writer");
            if (metrics == null || metrics.Length != FftMetricCount
                || selected == null || selected.Length != FftMetricCount)
                throw new ArgumentException("FFT snapshot/selection must provide all 14 named metrics");
            if (spectrumSelected && binsDb != null)
            {
                for (int offset = 0; offset < binsDb.Length; offset += ScopeSessionFormat.MaxValues)
                {
                    int length = Math.Min(ScopeSessionFormat.MaxValues, binsDb.Length - offset);
                    // The queue copies its input before returning. Avoid a second
                    // allocation for ordinary FFT blocks (<= 65536 bins).
                    double[] slice = binsDb;
                    if (offset != 0 || length != binsDb.Length)
                    { slice = new double[length]; Array.Copy(binsDb, offset, slice, 0, length); }
                    writer.TryAdd(ScopeLogKind.FftDb, channel, slice, offset, binWidthHz,
                        "dB", "fft_" + (window ?? "unknown"), utcTicks);
                }
            }
            for (int i = 0; i < FftMetricCount; i++)
            {
                double value = metrics[i];
                if (!selected[i] || double.IsNaN(value) || double.IsInfinity(value)) continue;
                writer.TryAdd(ScopeLogKind.FftMetric, channel, new[] { value }, -1, 1,
                    MetricUnit(i, channelUnit), RecordedMetricName(i, metrics), utcTicks);
            }
        }
    }
}
