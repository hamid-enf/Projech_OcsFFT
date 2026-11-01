// Bounded, immutable, display-only time-series snapshot. No acquisition authority.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Copies original, equally sampled analog series using the source's
    /// source-index/fs coordinates (zero-based by default). The common Y fit covers finite values only;
    /// non-finite values and explicit breaks remain gaps, never replacement
    /// samples. The caller must not mutate inputs while this constructor runs.
    /// This is neither an acquisition buffer nor a measurement.</summary>
    public sealed class NativeTimeSnapshot
    {
        private readonly int[] _nonFiniteCounts;
        private readonly int[] _breakCounts;

        public NativeChartDocument Document { get; private set; }
        public double SampleRateHz { get; private set; }
        public int SampleCount { get; private set; }
        public long FirstSampleIndex { get; private set; }
        public int SeriesCount { get { return Document.Count; } }
        public bool HasFiniteValues { get; private set; }
        public int NonFiniteCountAt(int series) { return _nonFiniteCounts[series]; }
        public int BreakCountAt(int series) { return _breakCounts[series]; }

        public NativeTimeSnapshot(double sampleRateHz, string[] names, double[][] values, bool[][] breaks)
            : this(sampleRateHz, 0, names, values, breaks) { }

        public NativeTimeSnapshot(double sampleRateHz, long firstSampleIndex,
            string[] names, double[][] values, bool[][] breaks)
        {
            if (firstSampleIndex < 0) throw new ArgumentOutOfRangeException("firstSampleIndex");
            if (!NativeTrace.IsFinite(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (names == null) throw new ArgumentNullException("names");
            if (values == null) throw new ArgumentNullException("values");
            if (names.Length < 1 || names.Length > NativeChartDocument.MaxAnalogSeries || names.Length != values.Length)
                throw new ArgumentException("One name is required for each of 1..4 analog series.");
            if (breaks != null && breaks.Length != values.Length)
                throw new ArgumentException("Break arrays must match the series count.", "breaks");
            if (values[0] == null) throw new ArgumentException("A series is null.", "values");
            int count = values[0].Length;
            if (count < 2 || count > NativeTrace.MaxSamples)
                throw new ArgumentException("Each series requires 2..8192 original samples.", "values");
            if (firstSampleIndex > long.MaxValue - (count - 1))
                throw new ArgumentOutOfRangeException("firstSampleIndex", "The source index range overflows.");
            var times = new double[count];
            for (int i = 0; i < count; i++) times[i] = (firstSampleIndex + i) / sampleRateHz;

            var series = new NativeChartSeries[values.Length];
            var nonFinite = new int[values.Length];
            var explicitBreaks = new int[values.Length];
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int row = 0; row < values.Length; row++)
            {
                if (values[row] == null || values[row].Length != count)
                    throw new ArgumentException("All series must have the same sample count.", "values");
                bool[] rowBreaks = breaks == null ? null : breaks[row];
                var trace = new NativeTrace(times, values[row], rowBreaks, NativeTraceMode.Analog);
                series[row] = new NativeChartSeries(names[row], trace);
                for (int i = 0; i < count; i++)
                {
                    if (trace.BreakBefore(i)) explicitBreaks[row]++;
                    double value = trace.YAt(i);
                    if (!NativeTrace.IsFinite(value)) { nonFinite[row]++; continue; }
                    low = Math.Min(low, value); high = Math.Max(high, value);
                }
            }
            bool anyFinite = !double.IsPositiveInfinity(low);
            if (!anyFinite) { low = -1.0; high = 1.0; } // empty display view, not data
            else
            {
                double margin = Math.Max(NativeTrace.MinimumSpan, Math.Max((high - low) * 0.05,
                    Math.Max(Math.Abs(low), Math.Abs(high)) * 0.01));
                low = Math.Max(-NativeTrace.CoordinateLimit, low - margin);
                high = Math.Min(NativeTrace.CoordinateLimit, high + margin);
            }
            // Construct and validate every series and the complete view before publishing.
            var document = new NativeChartDocument(NativeChartLayout.AnalogOverlay, series, low, high);
            Document = document;
            SampleRateHz = sampleRateHz;
            SampleCount = count;
            FirstSampleIndex = firstSampleIndex;
            HasFiniteValues = anyFinite;
            _nonFiniteCounts = nonFinite;
            _breakCounts = explicitBreaks;
        }
    }
}
