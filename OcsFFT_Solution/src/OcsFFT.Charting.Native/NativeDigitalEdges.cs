// ENF Chart Lab — optional, sample-time-only edge lookup for a synthetic lane.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public static class NativeDigitalEdges
    {
        /// <summary>Find the nearest actual 0/1 change, within maxDistance.
        /// A seam or a non-finite neighbour is never an edge. Ties choose the
        /// earlier sample time. This is a display helper, not a decoder or a
        /// continuity/measurement claim.</summary>
        public static bool TryNearest(NativeTrace trace, double time, double maxDistance, out double edge)
        {
            edge = double.NaN;
            if (trace == null || trace.Mode != NativeTraceMode.DigitalStep || !NativeTrace.IsFinite(time)
                || !NativeTrace.IsFinite(maxDistance) || maxDistance < 0.0) return false;
            double best = maxDistance;
            bool found = false;
            for (int i = 1; i < trace.Count; i++)
            {
                double a = trace.YAt(i - 1), b = trace.YAt(i);
                if (trace.BreakBefore(i) || !NativeTrace.IsFinite(a) || !NativeTrace.IsFinite(b) || a == b) continue;
                double x = trace.XAt(i), distance = Math.Abs(x - time);
                if (distance <= best && (!found || distance < best))
                {
                    found = true; best = distance; edge = x;
                }
            }
            return found;
        }
    }
}
