// ENF Chart Lab — bounded, immutable display documents. No WPF or hardware.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeChartLayout { AnalogOverlay, DigitalLanes }

    public sealed class NativeChartSeries
    {
        public string Name { get; private set; }
        public NativeTrace Trace { get; private set; }

        public NativeChartSeries(string name, NativeTrace trace)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 12 || name != name.Trim())
                throw new ArgumentException("Series name must be 1..12 nonblank characters without outer spaces.", "name");
            foreach (char c in name)
                if (char.IsControl(c)) throw new ArgumentException("Series name must not contain control characters.", "name");
            Name = name;
            Trace = trace;
        }
    }

    /// <summary>Display-only snapshot. Analog traces share one vertical scale;
    /// digital traces occupy separate visual lanes. Time domains are not
    /// assumed identical or physically synchronized. No input is resampled.</summary>
    public sealed class NativeChartDocument
    {
        public const int MaxAnalogSeries = 4;
        public const int MaxDigitalLanes = 16;
        private readonly NativeChartSeries[] _series;

        public NativeChartLayout Layout { get; private set; }
        public NativeViewport Fit { get; private set; }
        public int Count { get { return _series.Length; } }
        public int FullMask { get { return (1 << _series.Length) - 1; } }
        public NativeChartSeries SeriesAt(int index) { return _series[index]; }

        public NativeChartDocument(NativeChartLayout layout, NativeChartSeries[] series, double yMin, double yMax)
        {
            if (series == null) throw new ArgumentNullException("series");
            if (layout != NativeChartLayout.AnalogOverlay && layout != NativeChartLayout.DigitalLanes)
                throw new ArgumentOutOfRangeException("layout");
            int limit = layout == NativeChartLayout.AnalogOverlay ? MaxAnalogSeries : MaxDigitalLanes;
            if (series.Length < 1 || series.Length > limit)
                throw new ArgumentException("The document exceeds the experimental series limit.", "series");
            // Callers must not mutate the array concurrently with this copy.
            var copy = (NativeChartSeries[])series.Clone();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            double xMin = double.PositiveInfinity, xMax = double.NegativeInfinity;
            foreach (NativeChartSeries item in copy)
            {
                if (item == null) throw new ArgumentException("A series is null.", "series");
                if (!names.Add(item.Name)) throw new ArgumentException("Series names must be unique.", "series");
                bool isAnalog = item.Trace.Mode == NativeTraceMode.Analog;
                if ((layout == NativeChartLayout.AnalogOverlay) != isAnalog)
                    throw new ArgumentException("Series mode does not match document layout.", "series");
                xMin = Math.Min(xMin, item.Trace.XAt(0));
                xMax = Math.Max(xMax, item.Trace.XAt(item.Trace.Count - 1));
            }
            NativeViewport fit;
            if (!NativeViewport.TryCreate(xMin, xMax, yMin, yMax, out fit))
                throw new ArgumentException("Invalid document viewport.");
            _series = copy;
            Layout = layout;
            Fit = fit;
        }
    }
}
