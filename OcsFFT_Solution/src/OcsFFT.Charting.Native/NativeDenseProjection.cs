// ENF Chart Lab — bounded dense-analog display, never an acquisition buffer.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>One time bucket. Min/Max are actual finite sample extrema,
    /// not the times or order of those extrema. Gap buckets expose no range.</summary>
    public struct NativeEnvelopeBin
    {
        public bool IsGap { get; private set; }
        public bool HasRange { get; private set; }
        public double Min { get; private set; }
        public double Max { get; private set; }
        public int FiniteSampleCount { get; private set; }

        internal NativeEnvelopeBin(bool gap, int count, double min, double max)
        {
            IsGap = gap;
            HasRange = !gap && count > 0;
            Min = HasRange ? min : double.NaN;
            Max = HasRange ? max : double.NaN;
            FiniteSampleCount = HasRange ? count : 0;
        }
    }

    public sealed class NativeEnvelope
    {
        private readonly NativeEnvelopeBin[] _bins;
        internal NativeEnvelope(NativeEnvelopeBin[] bins, int visible, int ranges, int gaps, int masked)
        { _bins = bins; VisibleSampleCount = visible; RangeCount = ranges; GapCount = gaps; MaskedFiniteSamples = masked; }
        public int BinCount { get { return _bins.Length; } }
        public int VisibleSampleCount { get; private set; }
        public int RangeCount { get; private set; }
        public int GapCount { get; private set; }
        public int MaskedFiniteSamples { get; private set; }
        public NativeEnvelopeBin BinAt(int index) { return _bins[index]; }
    }

    public static class NativeEnvelopeProjection
    {
        public const int MaxBins = 2048;

        /// <summary>Summarize only actual samples in each bucket. Each NaN,
        /// infinity or explicit break marks the entire intersecting bucket(s)
        /// as uncertain; finite samples there are deliberately hidden rather
        /// than merging disconnected runs. Empty buckets are not interpolated.
        /// Adjacent finite samples are NOT connected in this representation.</summary>
        public static NativeEnvelope Build(NativeDenseAnalog record, NativeViewport view, int binCount)
        {
            if (record == null) throw new ArgumentNullException("record");
            if (!view.IsValid) throw new ArgumentException("Invalid viewport.", "view");
            if (binCount < 1 || binCount > MaxBins) throw new ArgumentOutOfRangeException("binCount");
            int first = LowerBound(record, view.XMin), after = UpperBound(record, view.XMax);
            var counts = new int[binCount];
            var mins = new double[binCount];
            var maxs = new double[binCount];
            var gapDiff = new int[binCount + 1];
            for (int i = first; i < after; i++)
            {
                double y = record.YAt(i);
                if (!NativeTrace.IsFinite(y)) continue;
                int bin = BinOf(record.XAt(i), view, binCount);
                if (counts[bin] == 0) mins[bin] = maxs[bin] = y;
                else { mins[bin] = Math.Min(mins[bin], y); maxs[bin] = Math.Max(maxs[bin], y); }
                counts[bin]++;
            }
            // Include the neighbours outside the view: an interrupted interval
            // can cover the whole viewport without containing any sample.
            int lastEdge = Math.Min(record.Count, after + 1);
            for (int i = Math.Max(1, first); i < lastEdge; i++)
            {
                double a = record.XAt(i - 1), b = record.XAt(i);
                if (b < view.XMin || a > view.XMax) continue;
                if (record.BreakBefore(i) || !NativeTrace.IsFinite(record.YAt(i - 1))
                    || !NativeTrace.IsFinite(record.YAt(i)))
                {
                    int start = BinOf(Math.Max(a, view.XMin), view, binCount);
                    int end = BinOf(Math.Min(b, view.XMax), view, binCount);
                    gapDiff[start]++;
                    gapDiff[end + 1]--;
                }
            }
            var bins = new NativeEnvelopeBin[binCount];
            int active = 0, ranges = 0, gaps = 0, masked = 0;
            for (int i = 0; i < binCount; i++)
            {
                active += gapDiff[i];
                bool gap = active > 0;
                bins[i] = new NativeEnvelopeBin(gap, counts[i], mins[i], maxs[i]);
                if (gap) { gaps++; masked += counts[i]; }
                else if (counts[i] > 0) ranges++;
            }
            return new NativeEnvelope(bins, after - first, ranges, gaps, masked);
        }

        internal static int LowerBound(NativeDenseAnalog record, double x)
        {
            int lo = 0, hi = record.Count;
            while (lo < hi) { int mid = lo + (hi - lo) / 2; if (record.XAt(mid) < x) lo = mid + 1; else hi = mid; }
            return lo;
        }
        internal static int UpperBound(NativeDenseAnalog record, double x)
        {
            int lo = 0, hi = record.Count;
            while (lo < hi) { int mid = lo + (hi - lo) / 2; if (record.XAt(mid) <= x) lo = mid + 1; else hi = mid; }
            return lo;
        }
        private static int BinOf(double x, NativeViewport view, int bins)
        {
            if (x <= view.XMin) return 0;
            if (x >= view.XMax) return bins - 1;
            int index = (int)(((x - view.XMin) / view.XSpan) * bins);
            return Math.Max(0, Math.Min(bins - 1, index));
        }
    }

    /// <summary>At low density, project original adjacent samples. Otherwise
    /// show disconnected min/max buckets; neither is a measurement result.</summary>
    public sealed class NativeDenseView
    {
        public const int MaxDetailSamples = 2048; // includes outside neighbours
        private readonly NativeSegment[] _segments;
        private NativeDenseView(NativeEnvelope envelope, NativeSegment[] segments, bool detailUnavailable)
        { BucketSummary = envelope; _segments = segments; DetailUnavailable = detailUnavailable; }
        public NativeEnvelope BucketSummary { get; private set; }
        public bool IsDetail { get { return _segments != null; } }
        public bool DetailUnavailable { get; private set; }
        public int SegmentCount { get { return _segments == null ? 0 : _segments.Length; } }
        public NativeSegment SegmentAt(int index) { return _segments[index]; }

        public static NativeDenseView Build(NativeDenseAnalog record, NativeViewport view, int bins)
        {
            // Build validates inputs first and provides gap bands in both modes.
            NativeEnvelope envelope = NativeEnvelopeProjection.Build(record, view, bins);
            int first = NativeEnvelopeProjection.LowerBound(record, view.XMin);
            int after = NativeEnvelopeProjection.UpperBound(record, view.XMax);
            int lo = Math.Max(0, first - 1), hi = Math.Min(record.Count, after + 1), count = hi - lo;
            bool candidate = count >= 2 && count <= MaxDetailSamples;
            if (candidate && record.XAt(hi - 1) - record.XAt(lo) >= NativeTrace.MinimumSpan)
            {
                var x = new double[count]; var y = new double[count]; var breaks = new bool[count];
                for (int i = 0; i < count; i++)
                { x[i] = record.XAt(lo + i); y[i] = record.YAt(lo + i); breaks[i] = record.BreakBefore(lo + i); }
                var trace = new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
                try
                {
                    List<NativeSegment> segments = NativeProjection.Build(trace, view);
                    return new NativeDenseView(envelope, segments.ToArray(), false);
                }
                catch (ArgumentException)
                {
                    // Extreme off-view endpoints may make clipping numerically
                    // unreliable. Conservative sample buckets do not interpolate.
                }
            }
            return new NativeDenseView(envelope, null, candidate);
        }
    }
}
