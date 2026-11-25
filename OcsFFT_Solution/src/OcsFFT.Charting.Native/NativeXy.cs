// ENF Chart Lab — bounded X/Y display snapshots and sample-order projection.
// These pairs are caller-supplied. They do not establish synchronization,
// voltage units, acquisition completeness, or measurement validity.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>X and Y are paired by index in caller-supplied order, not sorted by
    /// X. A non-finite value in either coordinate is a missing pair; explicit
    /// breaks interrupt the incoming segment without removing the sample.</summary>
    public sealed class NativeXyTrace
    {
        public const int MaxSamples = 8192;
        private readonly double[] _x, _y;
        private readonly bool[] _breakBefore;
        public NativeXyTrace(double[] x, double[] y, bool[] breakBefore)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            if (x.Length != y.Length || x.Length < 1 || x.Length > MaxSamples)
                throw new ArgumentException("XY requires 1..8192 paired values.");
            if (breakBefore != null && breakBefore.Length != x.Length)
                throw new ArgumentException("XY break markers must match the pair count.");
            _x = (double[])x.Clone(); _y = (double[])y.Clone();
            _breakBefore = breakBefore == null ? new bool[x.Length] : (bool[])breakBefore.Clone();
            for (int i = 0; i < _x.Length; i++)
            {
                if ((NativeTrace.IsFinite(_x[i]) && !NativeTrace.IsBounded(_x[i]))
                    || (NativeTrace.IsFinite(_y[i]) && !NativeTrace.IsBounded(_y[i])))
                    throw new ArgumentException("Finite XY coordinates exceed the lab limit.");
            }
        }
        public int Count { get { return _x.Length; } }
        public double XAt(int i) { return _x[i]; }
        public double YAt(int i) { return _y[i]; }
        public bool BreakBefore(int i) { return _breakBefore[i]; }
        public bool HasPair(int i) { return NativeTrace.IsFinite(_x[i]) && NativeTrace.IsFinite(_y[i]); }
    }

    /// <summary>Immutable display geometry; segments and points retain the
    /// original pair order and point indices. Not a synchronized capture.</summary>
    public sealed class NativeXyGeometry
    {
        private readonly NativeSegment[] _segments;
        private readonly NativeSamplePoint[] _points;
        internal NativeXyGeometry(NativeSegment[] segments, NativeSamplePoint[] points)
        { _segments = segments; _points = points; }
        public int SegmentCount { get { return _segments.Length; } }
        public int PointCount { get { return _points.Length; } }
        public NativeSegment SegmentAt(int i) { return _segments[i]; }
        public NativeSamplePoint PointAt(int i) { return _points[i]; }
    }

    /// <summary>Explicit, bounded caller-supplied snapshots, oldest to newest.
    /// A frame set is not a stream, clock, synchronized capture or persistence measurement.</summary>
    public sealed class NativeXyFrameSet
    {
        public const int MaxFrames = 5;
        private readonly NativeXyTrace[] _frames;
        public NativeXyFrameSet(NativeXyTrace[] frames)
        {
            if (frames == null) throw new ArgumentNullException("frames");
            if (frames.Length < 1 || frames.Length > MaxFrames) throw new ArgumentException("XY frame count must be 1..5.", "frames");
            _frames = (NativeXyTrace[])frames.Clone();
            for (int i = 0; i < _frames.Length; i++)
                if (_frames[i] == null) throw new ArgumentException("An XY frame cannot be null.", "frames");
        }
        public int Count { get { return _frames.Length; } }
        public NativeXyTrace FrameAt(int index) { return _frames[index]; }
    }

    /// <summary>All frame geometry for a single viewport, published together.</summary>
    public sealed class NativeXyFrameGeometry
    {
        private readonly NativeXyGeometry[] _frames;
        internal NativeXyFrameGeometry(NativeXyGeometry[] frames) { _frames = frames; }
        public int Count { get { return _frames.Length; } }
        public NativeXyGeometry FrameAt(int index) { return _frames[index]; }
        public static NativeXyFrameGeometry Build(NativeXyFrameSet set, NativeViewport view)
        {
            if (set == null) throw new ArgumentNullException("set");
            var frames = new NativeXyGeometry[set.Count];
            for (int i = 0; i < frames.Length; i++) frames[i] = NativeXyProjection.Build(set.FrameAt(i), view);
            return new NativeXyFrameGeometry(frames);
        }
    }

    /// <summary>Fixed, bounded occupancy of visible original pairs. Counts
    /// describe samples per XY cell, not elapsed time, power or measurement.</summary>
    public sealed class NativeXyDensity
    {
        public const int Columns = 48;
        public const int Rows = 32;
        private readonly int[] _counts;
        public int VisiblePairs { get; private set; }
        public int OccupiedCells { get; private set; }
        public int MaxCellCount { get; private set; }
        private NativeXyDensity(int[] counts, int visible, int occupied, int maximum)
        { _counts = counts; VisiblePairs = visible; OccupiedCells = occupied; MaxCellCount = maximum; }
        public int CountAt(int column, int row)
        {
            if (column < 0 || column >= Columns) throw new ArgumentOutOfRangeException("column");
            if (row < 0 || row >= Rows) throw new ArgumentOutOfRangeException("row");
            return _counts[row * Columns + column];
        }
        public static NativeXyDensity Build(NativeXyGeometry geometry)
        {
            if (geometry == null) throw new ArgumentNullException("geometry");
            int[] counts = new int[Columns * Rows];
            int occupied = 0, maximum = 0;
            for (int i = 0; i < geometry.PointCount; i++)
            {
                NativeSamplePoint point = geometry.PointAt(i);
                int column = Math.Min(Columns - 1, (int)(point.X * Columns));
                int row = Math.Min(Rows - 1, (int)(point.Y * Rows));
                int count = ++counts[row * Columns + column];
                if (count == 1) occupied++;
                if (count > maximum) maximum = count;
            }
            return new NativeXyDensity(counts, geometry.PointCount, occupied, maximum);
        }
    }

    /// <summary>A centered rectangle relative to a supplied available area.</summary>
    public struct NativeXyLayout
    {
        public double Left { get; internal set; }
        public double Top { get; internal set; }
        public double Width { get; internal set; }
        public double Height { get; internal set; }
    }

    /// <summary>Equal screen DIPs per unit on X and Y. This is geometry only,
    /// not a claim that either arbitrary-unit axis is physically calibrated.</summary>
    public static class NativeXyAspect
    {
        public const double MinimumPlotSize = 8.0;
        public static bool TryFit(NativeViewport view, double width, double height, out NativeXyLayout result)
        {
            result = default(NativeXyLayout);
            if (!view.IsValid || !NativeTrace.IsFinite(width) || !NativeTrace.IsFinite(height)
                || width < MinimumPlotSize || height < MinimumPlotSize
                || width > NativeTrace.CoordinateLimit || height > NativeTrace.CoordinateLimit) return false;
            double scale = Math.Min(width / view.XSpan, height / view.YSpan);
            double w = Math.Min(width, view.XSpan * scale), h = Math.Min(height, view.YSpan * scale);
            if (!NativeTrace.IsFinite(w) || !NativeTrace.IsFinite(h) || w < MinimumPlotSize || h < MinimumPlotSize) return false;
            result = new NativeXyLayout { Left = (width - w) / 2, Top = (height - h) / 2, Width = w, Height = h };
            return true;
        }
    }

    /// <summary>Find a visible original pair by screen distance, not an
    /// interpolated line endpoint. Ties retain the first input sample.</summary>
    public static class NativeXyHitTest
    {
        public static bool TryNearest(NativeXyGeometry geometry, double x, double y,
            double width, double height, double radius, out NativeSamplePoint sample)
        {
            sample = default(NativeSamplePoint);
            if (geometry == null) throw new ArgumentNullException("geometry");
            if (!NativeTrace.IsFinite(x) || !NativeTrace.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1
                || !NativeTrace.IsFinite(width) || !NativeTrace.IsFinite(height) || width <= 0 || height <= 0
                || width > NativeTrace.CoordinateLimit || height > NativeTrace.CoordinateLimit
                || !NativeTrace.IsFinite(radius) || radius <= 0 || radius > 64) return false;
            bool found = false;
            double best = radius * radius;
            for (int i = 0; i < geometry.PointCount; i++)
            {
                NativeSamplePoint candidate = geometry.PointAt(i);
                double dx = (candidate.X - x) * width, dy = (candidate.Y - y) * height;
                double distance = dx * dx + dy * dy;
                if (distance <= best && (!found || distance < best))
                { sample = candidate; best = distance; found = true; }
            }
            return found;
        }
    }

    public static class NativeXyProjection
    {
        public static NativeXyGeometry Build(NativeXyTrace trace, NativeViewport view)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (!view.IsValid) throw new ArgumentException("Invalid XY viewport.", "view");
            var segments = new List<NativeSegment>();
            var points = new List<NativeSamplePoint>();
            for (int i = 0; i < trace.Count; i++)
            {
                if (!trace.HasPair(i)) continue;
                double x = trace.XAt(i), y = trace.YAt(i);
                if (x >= view.XMin && x <= view.XMax && y >= view.YMin && y <= view.YMax)
                    points.Add(new NativeSamplePoint { SampleIndex = i, X = (x - view.XMin) / view.XSpan,
                        Y = (y - view.YMin) / view.YSpan });
                if (i == 0 || trace.BreakBefore(i) || !trace.HasPair(i - 1)) continue;
                NativeProjection.AddClipped(segments,
                    (trace.XAt(i - 1) - view.XMin) / view.XSpan, (trace.YAt(i - 1) - view.YMin) / view.YSpan,
                    (x - view.XMin) / view.XSpan, (y - view.YMin) / view.YSpan);
            }
            return new NativeXyGeometry(segments.ToArray(), points.ToArray());
        }
    }
}
