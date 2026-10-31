// ENF Chart Lab — actual finite sample points, not clipped-line endpoints.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeAnalogRenderMode { Line, Points, LineAndPoints }

    public struct NativeSamplePoint
    {
        public int SampleIndex { get; internal set; }
        public double X { get; internal set; }
        public double Y { get; internal set; }
    }

    public static class NativePointProjection
    {
        /// <summary>Only original, finite, in-view samples are emitted; gaps
        /// and isolated samples are not bridged or invented.</summary>
        public static NativeSamplePoint[] Build(NativeTrace trace, NativeViewport view)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (trace.Mode != NativeTraceMode.Analog) throw new ArgumentException("Point mode is analog-only.", "trace");
            if (!view.IsValid) throw new ArgumentException("Invalid chart viewport.", "view");
            int lo = 0, hi = trace.Count;
            while (lo < hi) { int mid = lo + (hi - lo) / 2; if (trace.XAt(mid) < view.XMin) lo = mid + 1; else hi = mid; }
            var points = new List<NativeSamplePoint>();
            for (int i = lo; i < trace.Count && trace.XAt(i) <= view.XMax; i++)
                Add(points, i, trace.XAt(i), trace.YAt(i), view);
            return points.ToArray();
        }

        /// <summary>Dense points are offered only at detail density; over-limit
        /// calls fail rather than silently decimating or pretending ranges are
        /// exact sample times. Original sample indices are retained.</summary>
        public static NativeSamplePoint[] BuildDense(NativeDenseAnalog record, NativeViewport view)
        {
            if (record == null) throw new ArgumentNullException("record");
            if (!view.IsValid) throw new ArgumentException("Invalid chart viewport.", "view");
            int first = NativeEnvelopeProjection.LowerBound(record, view.XMin);
            int after = NativeEnvelopeProjection.UpperBound(record, view.XMax);
            if (after - first > NativeDenseView.MaxDetailSamples)
                throw new ArgumentException("Dense view has too many samples for exact point mode.", "view");
            var points = new List<NativeSamplePoint>();
            for (int i = first; i < after; i++) Add(points, i, record.XAt(i), record.YAt(i), view);
            return points.ToArray();
        }

        private static void Add(List<NativeSamplePoint> points, int i, double x, double y, NativeViewport view)
        {
            if (!NativeTrace.IsFinite(y) || y < view.YMin || y > view.YMax) return;
            double nx = (x - view.XMin) / view.XSpan, ny = (y - view.YMin) / view.YSpan;
            points.Add(new NativeSamplePoint { SampleIndex = i,
                X = Math.Max(0.0, Math.Min(1.0, nx)), Y = Math.Max(0.0, Math.Min(1.0, ny)) });
        }
    }
}
