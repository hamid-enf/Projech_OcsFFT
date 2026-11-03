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
            return TryNearestCore(trace, time, maxDistance, double.NegativeInfinity, double.PositiveInfinity, out edge);
        }

        /// <summary>Viewport-aware variant. Only edges whose sample time is
        /// inside the inclusive visible interval may attract a cursor. An edge
        /// immediately outside it is not a visible edge, even within radius.</summary>
        public static bool TryNearest(NativeTrace trace, double time, double maxDistance,
                                      double visibleMin, double visibleMax, out double edge)
        {
            edge = double.NaN;
            if (!NativeTrace.IsFinite(visibleMin) || !NativeTrace.IsFinite(visibleMax) || visibleMax < visibleMin)
                return false;
            return TryNearestCore(trace, time, maxDistance, visibleMin, visibleMax, out edge);
        }

        private static bool TryNearestCore(NativeTrace trace, double time, double maxDistance,
                                           double visibleMin, double visibleMax, out double edge)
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
                if (x < visibleMin || (x < time && Math.Abs(x - time) > maxDistance)) lo = mid + 1;
                else hi = mid;
            }
            double best = maxDistance;
            bool found = false;
            for (int i = lo; i < trace.Count; i++)
            {
                double x = trace.XAt(i), distance = Math.Abs(x - time);
                if (x > visibleMax || (x > time && distance > best)) break;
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
