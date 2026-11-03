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

        /// <summary>Find a visible actual edge only within the same known
        /// continuous sample run as the cursor. No explicit break or
        /// non-finite interval may lie between target and edge. The legacy
        /// nearest-edge overloads retain their original distance-only contract.
        /// This is conservative display positioning, not proof of capture
        /// continuity or a measurement.</summary>
        public static bool TryNearestCovered(NativeTrace trace, double time, double maxDistance,
                                             double visibleMin, double visibleMax, out double edge)
        {
            edge = double.NaN;
            if (trace == null || trace.Mode != NativeTraceMode.DigitalStep
                || !NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(maxDistance) || maxDistance < 0.0
                || !NativeTrace.IsFinite(visibleMin) || !NativeTrace.IsFinite(visibleMax) || visibleMax < visibleMin
                || time < visibleMin || time > visibleMax || time < trace.XAt(0) || time > trace.XAt(trace.Count - 1))
                return false;
            // Upper-bound the target against the actual supplied timestamps.
            // No uniform clock or guessed bit boundaries are introduced.
            int lo = 0, hi = trace.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (trace.XAt(mid) <= time) lo = mid + 1; else hi = mid;
            }
            int left = lo - 1, right = left;
            if (!NativeTrace.IsFinite(trace.YAt(left))) return false;
            if (trace.XAt(left) != time)
            {
                if (!KnownSegment(trace, left)) return false;
                right++;
            }
            // Expand only until a gap or the search radius; a single extra
            // neighbour is harmless because the existing lookup rechecks the
            // exact distance. Work is linear in the bounded local run, not
            // quadratic in the number of candidate edges.
            while (left > 0 && time - trace.XAt(left) <= maxDistance && KnownSegment(trace, left - 1)) left--;
            while (right + 1 < trace.Count && trace.XAt(right) - time <= maxDistance && KnownSegment(trace, right)) right++;
            double coveredMin = Math.Max(visibleMin, trace.XAt(left));
            double coveredMax = Math.Min(visibleMax, trace.XAt(right));
            return TryNearestCore(trace, time, maxDistance, coveredMin, coveredMax, out edge);
        }

        private static bool KnownSegment(NativeTrace trace, int left)
        {
            return left >= 0 && left + 1 < trace.Count && !trace.BreakBefore(left + 1)
                && NativeTrace.IsFinite(trace.YAt(left)) && NativeTrace.IsFinite(trace.YAt(left + 1));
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
