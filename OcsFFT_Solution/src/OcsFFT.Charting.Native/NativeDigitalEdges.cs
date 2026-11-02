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
            // X is strictly increasing. Find the first sample whose actual
            // floating-point distance could fit the requested radius, rather
            // than rescanning all 8192 points on every cursor movement. Use
            // the same subtraction as the final test: time-radius can round
            // past an exactly admissible boundary at large offsets.
            int lo = 1, hi = trace.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                double x = trace.XAt(mid);
                if (x < time && Math.Abs(x - time) > maxDistance) lo = mid + 1;
                else hi = mid;
            }
            double best = maxDistance;
            bool found = false;
            for (int i = lo; i < trace.Count; i++)
            {
                double x = trace.XAt(i), distance = Math.Abs(x - time);
                if (x > time && distance > best) break;
                double a = trace.YAt(i - 1), b = trace.YAt(i);
                if (trace.BreakBefore(i) || !NativeTrace.IsFinite(a) || !NativeTrace.IsFinite(b) || a == b) continue;
                if (distance <= best && (!found || distance < best))
                {
                    found = true; best = distance; edge = x;
                }
            }
            return found;
        }
    }
}
