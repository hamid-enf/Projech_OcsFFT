// ENF Chart Lab — bounded, display-only time persistence. No WPF or hardware.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>A trace and its caller-supplied monotonic presentation time.
    /// The time is not a sample timestamp or proof of acquisition timing.</summary>
    public sealed class NativePersistenceFrame
    {
        internal NativePersistenceFrame(NativeTrace trace, double time)
        { Trace = trace; Time = time; }
        public NativeTrace Trace { get; private set; }
        public double Time { get; private set; }
    }

    /// <summary>Immutable, ordered display history. The oldest frame is
    /// explicitly evicted at the limit; the input traces are never modified.</summary>
    public sealed class NativePersistenceHistory
    {
        public const int MaxFrames = 16;
        private readonly NativePersistenceFrame[] _frames;
        public NativePersistenceHistory() : this(new NativePersistenceFrame[0], 0) { }
        private NativePersistenceHistory(NativePersistenceFrame[] frames, long evicted)
        { _frames = frames; Evicted = evicted; }
        public int Count { get { return _frames.Length; } }
        public long Evicted { get; private set; }
        public NativePersistenceFrame FrameAt(int index) { return _frames[index]; }

        public NativePersistenceHistory Append(NativeTrace trace, double time)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (trace.Mode != NativeTraceMode.Analog) throw new ArgumentException("Analog frames only.", "trace");
            if (!NativeTrace.IsBounded(time) || time < 0 || (Count > 0 && time < _frames[Count - 1].Time))
                throw new ArgumentOutOfRangeException("time", "Presentation times must be nonnegative and monotonic.");
            bool evict = Count == MaxFrames;
            if (evict && Evicted == long.MaxValue) throw new InvalidOperationException("Eviction counter exhausted.");
            var copy = new NativePersistenceFrame[evict ? MaxFrames : Count + 1];
            Array.Copy(_frames, evict ? 1 : 0, copy, 0, evict ? Count - 1 : Count);
            copy[copy.Length - 1] = new NativePersistenceFrame(trace, time);
            return new NativePersistenceHistory(copy, Evicted + (evict ? 1 : 0));
        }
    }

    /// <summary>Original finite points from the latest retained sweep only.
    /// Masked counts refer to visible finite points hidden by gap columns.</summary>
    public sealed class NativePersistenceOverlay
    {
        private readonly NativeSamplePoint[] _points;
        internal NativePersistenceOverlay(NativeSamplePoint[] points, int masked)
        { _points = points; Masked = masked; }
        public int Count { get { return _points.Length; } }
        public int Masked { get; private set; }
        public NativeSamplePoint PointAt(int index)
        {
            if (index < 0 || index >= _points.Length) throw new ArgumentOutOfRangeException("index");
            return _points[index];
        }
    }

    /// <summary>A fixed 64×48 sample-hit map, reprojected from retained
    /// snapshots. A cell contains exponentially weighted actual sample hits,
    /// not interpolated lines, voltages, probabilities or measurements.
    /// Any retained frame's gap/break conservatively masks whole X columns.</summary>
    public sealed class NativePersistenceMap
    {
        public const int Columns = 64;
        public const int Rows = 48;
        private readonly double[] _weights;
        private readonly bool[] _gaps;
        private readonly NativePersistenceHistory _history;
        private readonly NativeViewport _view;
        private NativePersistenceMap(NativePersistenceHistory history, NativeViewport view,
            double[] weights, bool[] gaps, int eligible, int masked, int visible, int gapColumns)
        { _history = history; _view = view; _weights = weights; _gaps = gaps; EligibleSamples = eligible; MaskedSamples = masked; VisibleCells = visible; GapColumns = gapColumns; }
        public int EligibleSamples { get; private set; }
        public int MaskedSamples { get; private set; }
        public int VisibleCells { get; private set; }
        public int GapColumns { get; private set; }
        public bool GapAt(int column)
        {
            if (column < 0 || column >= Columns) throw new ArgumentOutOfRangeException("column");
            return _gaps[column];
        }
        public double WeightAt(int column, int row)
        {
            if (column < 0 || column >= Columns) throw new ArgumentOutOfRangeException("column");
            if (row < 0 || row >= Rows) throw new ArgumentOutOfRangeException("row");
            return _weights[row * Columns + column];
        }
        // Absolute, fixed thresholds: an idle history actually darkens. They
        // are display choices, not relative normalization or physical intensity.
        public static int Level(double weight)
        {
            if (!NativeTrace.IsFinite(weight) || weight < 0) throw new ArgumentOutOfRangeException("weight");
            if (weight < 0.0625) return 0;
            if (weight < 0.25) return 1;
            if (weight < 1.0) return 2;
            return weight < 4.0 ? 3 : 4;
        }
        private static int Bin(double fraction, int count)
        { return Math.Min(count - 1, Math.Max(0, (int)(fraction * count))); }

        /// <summary>Map in-plot fractions to a cell; Y is measured upward.
        /// The outer maximum belongs to the last cell. No hit or data is implied.</summary>
        public static bool TryCell(double xFraction, double yFraction, out int column, out int row)
        {
            column = row = -1;
            if (!NativeTrace.IsFinite(xFraction) || !NativeTrace.IsFinite(yFraction)
                || xFraction < 0 || xFraction > 1 || yFraction < 0 || yFraction > 1) return false;
            column = Bin(xFraction, Columns); row = Bin(yFraction, Rows);
            return true;
        }

        /// <summary>Project the latest retained sweep from this exact map's
        /// immutable history and view. Points do not fade; masked columns never
        /// emit points. No source sample is modified or interpolated.</summary>
        public NativePersistenceOverlay BuildLatestOverlay()
        {
            if (_history.Count == 0) return new NativePersistenceOverlay(new NativeSamplePoint[0], 0);
            NativeTrace latest = _history.FrameAt(_history.Count - 1).Trace;
            NativeSamplePoint[] candidates = NativePointProjection.Build(latest, _view);
            var points = new List<NativeSamplePoint>(candidates.Length);
            int masked = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                NativeSamplePoint point = candidates[i];
                if (_gaps[Bin(point.X, Columns)]) { masked++; continue; }
                points.Add(point);
            }
            return new NativePersistenceOverlay(points.ToArray(), masked);
        }

        private static bool DistinctEdges(double min, double span, int count)
        {
            double previous = min;
            for (int i = 1; i <= count; i++)
            {
                double next = min + span * i / count;
                if (!(next > previous)) return false;
                previous = next;
            }
            return true;
        }

        public static NativePersistenceMap Build(NativePersistenceHistory history, NativeViewport view, double now, double halfLife)
        {
            if (history == null) throw new ArgumentNullException("history");
            if (!view.IsValid || !DistinctEdges(view.XMin, view.XSpan, Columns) || !DistinctEdges(view.YMin, view.YSpan, Rows))
                throw new ArgumentException("Viewport bin edges are not representable.", "view");
            if (!NativeTrace.IsBounded(now) || now < 0 || (history.Count > 0 && now < history.FrameAt(history.Count - 1).Time))
                throw new ArgumentOutOfRangeException("now", "Presentation time must not precede a frame.");
            if (!(halfLife > 0) || (!NativeTrace.IsFinite(halfLife) && !double.IsPositiveInfinity(halfLife)))
                throw new ArgumentOutOfRangeException("halfLife");
            var gaps = new bool[Columns];
            // Include intervals touching the view boundary. Coarse columns may
            // mask valid samples; this never fills missing acquisition data.
            for (int f = 0; f < history.Count; f++)
            {
                NativeTrace trace = history.FrameAt(f).Trace;
                for (int i = 1; i < trace.Count; i++)
                {
                    if (!trace.BreakBefore(i) && NativeTrace.IsFinite(trace.YAt(i - 1)) && NativeTrace.IsFinite(trace.YAt(i))) continue;
                    double left = trace.XAt(i - 1), right = trace.XAt(i);
                    if (right < view.XMin || left > view.XMax) continue;
                    int first = Bin((Math.Max(left, view.XMin) - view.XMin) / view.XSpan, Columns);
                    int last = Bin((Math.Min(right, view.XMax) - view.XMin) / view.XSpan, Columns);
                    for (int col = first; col <= last; col++) gaps[col] = true;
                }
            }
            int gapColumns = 0;
            for (int col = 0; col < Columns; col++) if (gaps[col]) gapColumns++;
            var weights = new double[Columns * Rows];
            int eligible = 0, masked = 0;
            for (int f = 0; f < history.Count; f++)
            {
                NativePersistenceFrame frame = history.FrameAt(f);
                double weight = double.IsPositiveInfinity(halfLife) ? 1.0
                    : Math.Exp(-Math.Log(2.0) * (now - frame.Time) / halfLife);
                NativeTrace trace = frame.Trace;
                for (int i = 0; i < trace.Count; i++)
                {
                    double x = trace.XAt(i), y = trace.YAt(i);
                    if (!NativeTrace.IsFinite(y) || x < view.XMin || x > view.XMax || y < view.YMin || y > view.YMax) continue;
                    int col = Bin((x - view.XMin) / view.XSpan, Columns);
                    if (gaps[col]) { masked++; continue; }
                    int row = Bin((y - view.YMin) / view.YSpan, Rows);
                    weights[row * Columns + col] += weight;
                    eligible++;
                }
            }
            int visible = 0;
            for (int i = 0; i < weights.Length; i++) if (Level(weights[i]) != 0) visible++;
            return new NativePersistenceMap(history, view, weights, gaps, eligible, masked, visible, gapColumns);
        }
    }
}
