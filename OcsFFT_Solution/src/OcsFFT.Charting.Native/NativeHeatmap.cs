// Bounded immutable time-frequency display cells for Chart Lab only.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>A view of one explicit time column of an immutable map.
    /// No frequency centres, interpolation, FFT or STFT are inferred.</summary>
    public sealed class NativeHeatmapColumn
    {
        public NativeHeatmap Map { get; private set; }
        public int Column { get; private set; }
        public int Count { get { return Map.Rows; } }
        public int GapCount { get; private set; }
        public int FiniteCount { get { return Count - GapCount; } }
        public double TimeStart { get { return Map.TimeEdge(Column); } }
        public double TimeEnd { get { return Map.TimeEdge(Column + 1); } }
        public double FrequencyEdge(int index) { return Map.FrequencyEdge(index); }
        public double LevelAt(int row) { return Map.LevelAt(row, Column); }
        public NativeHeatmapColumn(NativeHeatmap map, int column)
        {
            if (map == null) throw new ArgumentNullException("map");
            if (column < 0 || column >= map.Columns) throw new ArgumentOutOfRangeException("column");
            int missing = 0;
            for (int row = 0; row < map.Rows; row++) if (double.IsNaN(map.LevelAt(row, column))) missing++;
            Map = map; Column = column; GapCount = missing;
        }
    }

    /// <summary>Intersection of one explicit cell and a viewport. Flags
    /// identify only actual supplied cell edges, never viewport-cut edges.
    /// Coordinates are normalized left-to-right and low-to-high frequency.</summary>
    public struct NativeHeatmapCellProjection
    {
        public double X0, X1, Y0, Y1;
        public bool HasTimeStart, HasTimeEnd, HasFrequencyStart, HasFrequencyEnd;

        public static bool TryCreate(NativeHeatmap map, int row, int column, NativeViewport view, out NativeHeatmapCellProjection projection)
        {
            projection = default(NativeHeatmapCellProjection);
            if (map == null || !view.IsValid || row < 0 || row >= map.Rows || column < 0 || column >= map.Columns) return false;
            double t0 = map.TimeEdge(column), t1 = map.TimeEdge(column + 1);
            double f0 = map.FrequencyEdge(row), f1 = map.FrequencyEdge(row + 1);
            double x0 = (Math.Max(t0, view.XMin) - view.XMin) / view.XSpan;
            double x1 = (Math.Min(t1, view.XMax) - view.XMin) / view.XSpan;
            double y0 = (Math.Max(f0, view.YMin) - view.YMin) / view.YSpan;
            double y1 = (Math.Min(f1, view.YMax) - view.YMin) / view.YSpan;
            if (!NativeTrace.IsFinite(x0) || !NativeTrace.IsFinite(x1) || !NativeTrace.IsFinite(y0) || !NativeTrace.IsFinite(y1)
                || x0 < 0 || x1 > 1 || y0 < 0 || y1 > 1 || x0 >= x1 || y0 >= y1) return false;
            projection = new NativeHeatmapCellProjection { X0 = x0, X1 = x1, Y0 = y0, Y1 = y1,
                HasTimeStart = t0 >= view.XMin, HasTimeEnd = t1 <= view.XMax,
                HasFrequencyStart = f0 >= view.YMin, HasFrequencyEnd = f1 <= view.YMax };
            return true;
        }
    }

    /// <summary>Caller supplies every time/frequency edge and cell value.
    /// NaN is a missing cell, not a low level. No STFT, interpolation, live
    /// acquisition or frequency calibration is performed here.</summary>
    public sealed class NativeHeatmap
    {
        /// <summary>Bounded display range only; never alters source cells.</summary>
        public static bool IsValidLevelRange(double floor, double ceiling)
        {
            return NativeTrace.IsFinite(floor) && NativeTrace.IsFinite(ceiling)
                && floor >= -1000 && ceiling <= 1000 && ceiling - floor >= 0.000001;
        }
        public const int MaxColumns = 128;
        public const int MaxRows = 129;
        private readonly double[] _times, _frequencies;
        private readonly double[,] _levels;
        public int Columns { get { return _times.Length - 1; } }
        public int Rows { get { return _frequencies.Length - 1; } }
        public NativeViewport Fit { get; private set; }
        public double TimeEdge(int index) { return _times[index]; }
        public double FrequencyEdge(int index) { return _frequencies[index]; }
        public double LevelAt(int row, int column) { return _levels[row, column]; }

        public NativeHeatmap(double[] timeEdges, double[] frequencyEdges, double[,] levels)
            : this(timeEdges, frequencyEdges, levels, false)
        {
        }

        public NativeHeatmap(double[] timeEdges, double[] frequencyEdges, double[,] levels, bool allowSignedY)
        {
            if (timeEdges == null) throw new ArgumentNullException("timeEdges");
            if (frequencyEdges == null) throw new ArgumentNullException("frequencyEdges");
            if (levels == null) throw new ArgumentNullException("levels");
            if (timeEdges.Length < 2 || timeEdges.Length > MaxColumns + 1
                || frequencyEdges.Length < 2 || frequencyEdges.Length > MaxRows + 1
                || levels.GetLength(0) != frequencyEdges.Length - 1 || levels.GetLength(1) != timeEdges.Length - 1)
                throw new ArgumentException("Heatmap dimensions exceed 128 time by 129 frequency cells or do not match edges.");
            var times = (double[])timeEdges.Clone(); var frequencies = (double[])frequencyEdges.Clone();
            var data = (double[,])levels.Clone();
            ValidateEdges(times, false); ValidateEdges(frequencies, !allowSignedY);
            for (int row = 0; row < data.GetLength(0); row++)
                for (int col = 0; col < data.GetLength(1); col++)
                    if (double.IsInfinity(data[row, col]) || (!double.IsNaN(data[row, col]) && !NativeTrace.IsBounded(data[row, col])))
                        throw new ArgumentException("Cell levels must be finite and bounded or NaN gaps.", "levels");
            NativeViewport fit;
            if (!NativeViewport.TryCreate(times[0], times[times.Length - 1], frequencies[0], frequencies[frequencies.Length - 1], out fit))
                throw new ArgumentException("Heatmap domain is too small or invalid.");
            _times = times; _frequencies = frequencies; _levels = data; Fit = fit;
        }

        private static void ValidateEdges(double[] edges, bool nonnegative)
        {
            for (int i = 0; i < edges.Length; i++)
                if (!NativeTrace.IsBounded(edges[i]) || (nonnegative && edges[i] < 0.0) || (i > 0 && edges[i] <= edges[i - 1]))
                    throw new ArgumentException("Cell edges must be finite, bounded and strictly increasing; frequencies must be nonnegative.");
        }

        /// <summary>Fit the supplied cell's exact time/frequency edges with
        /// display context targeting 12% per side, bounded to this page;
        /// a minimum span can add more. Unknown cells retain their geometry
        /// and remain unknown. This does not interpolate
        /// values, infer resolution or move to another page.</summary>
        public bool TryCellFit(int row, int column, out NativeViewport result)
        {
            result = default(NativeViewport);
            if (row < 0 || row >= Rows || column < 0 || column >= Columns) return false;
            double x0, x1, y0, y1;
            if (!TryCellAxisFit(TimeEdge(column), TimeEdge(column + 1), Fit.XMin, Fit.XMax, out x0, out x1)
                || !TryCellAxisFit(FrequencyEdge(row), FrequencyEdge(row + 1), Fit.YMin, Fit.YMax, out y0, out y1)) return false;
            return NativeViewport.TryCreate(x0, x1, y0, y1, out result);
        }
        private static bool TryCellAxisFit(double start, double end, double minimum, double maximum, out double lower, out double upper)
        {
            double span = maximum - minimum, cellWidth = end - start;
            double width = Math.Min(span, Math.Max(cellWidth * 1.24, Math.Max(NativeTrace.MinimumSpan, span / 10000.0)));
            double center = start + cellWidth * .5;
            lower = Math.Max(minimum, Math.Min(maximum - width, center - width * .5));
            upper = Math.Min(maximum, lower + width);
            lower = Math.Max(minimum, upper - width);
            // Roundoff at a page boundary can otherwise clip a supplied edge
            // by one ULP. The endpoints themselves are within this page.
            lower = Math.Min(lower, start); upper = Math.Max(upper, end);
            return NativeTrace.IsFinite(lower) && NativeTrace.IsFinite(upper)
                && lower <= start && upper >= end && upper > lower;
        }

        /// <summary>Explicit half-open cell ownership; the final edge belongs
        /// to the final cell. A selected NaN remains an unknown gap.</summary>
        public bool TryFindCell(double time, double frequency, out int row, out int column)
        {
            row = column = -1;
            if (!NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(frequency)
                || time < _times[0] || time > _times[_times.Length - 1]
                || frequency < _frequencies[0] || frequency > _frequencies[_frequencies.Length - 1]) return false;
            column = Find(_times, time); row = Find(_frequencies, frequency); return true;
        }
        private static int Find(double[] edges, double value)
        {
            if (value == edges[edges.Length - 1]) return edges.Length - 2;
            int lo = 0, hi = edges.Length - 1;
            while (lo + 1 < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (edges[mid] <= value) lo = mid; else hi = mid;
            }
            return lo;
        }
    }
}
