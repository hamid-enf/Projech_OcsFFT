// CAP-D62..D65: declared-seam and non-finite-safe file trace projections.
// Synthetic Core only; not WPF, SciChart rendering, a board or continuity proof.
using System;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class CaptureTraceProjectionTests
    {
        private static bool AllNaN(double[] values, int from, int count)
        {
            for (int i = from; i < from + count; i++) if (!double.IsNaN(values[i])) return false;
            return true;
        }

        private static bool NoBridge(CaptureTracePoints points, int[] seams)
        {
            bool have = false; double previous = 0;
            for (int i = 0; i < points.Y.Length; i++)
            {
                if (double.IsNaN(points.Y[i])) { have = false; continue; }
                if (double.IsInfinity(points.Y[i]) || double.IsNaN(points.X[i]) || double.IsInfinity(points.X[i])) return false;
                if (have)
                    foreach (int seam in seams)
                        if (previous < seam && points.X[i] >= seam) return false;
                previous = points.X[i]; have = true;
            }
            return true;
        }

        public static void Run()
        {
            var source = new[] { 0.0, 1, 2, 3, 4, 5, 6, 7 };
            var edge = CaptureTraceProjection.Create(source, new[] { 4 }, 1, 0, 2);
            SelfTest.Check(edge.Y.Length == 8 && edge.EdgeBreakBuckets == 1 && edge.HiddenBuckets == 0,
                "CAP-D62: a seam exactly at a bucket boundary becomes an explicit break");
            SelfTest.Check(double.IsNaN(edge.Y[4]) && edge.Y[5] == 4 && edge.Y[7] == 7
                && NoBridge(edge, new[] { 4 }), "CAP-D62: an edge break precedes surviving post-seam values");
            var inner = CaptureTraceProjection.Create(source, new[] { 3 }, 1, 0, 2);
            SelfTest.Check(inner.HiddenBuckets == 1 && AllNaN(inner.Y, 0, 4) && NoBridge(inner, new[] { 3 }),
                "CAP-D62: an internal seam suppresses the whole coarse bucket");
            var many = CaptureTraceProjection.Create(source, new[] { 1, 2, 3, 4, 5, 6, 7 }, 1, 0, 1);
            SelfTest.Check(many.HiddenBuckets == 1 && AllNaN(many.Y, 0, many.Y.Length),
                "CAP-D62: more seams than the budget cannot produce a false line");
            var zoom = CaptureTraceProjection.Create(source, new[] { 4 }, 1, 0, source.Length);
            SelfTest.Check(zoom.EdgeBreakBuckets == 1 && zoom.HiddenBuckets == 0
                && double.IsNaN(zoom.Y[16]) && zoom.Y[17] == 4 && NoBridge(zoom, new[] { 4 }),
                "CAP-D62: single-sample zoom retains the first post-seam sample after a break");

            var order = CaptureTraceProjection.Create(new[] { 2.0, 8, -3, 4 }, null, 2, -1, 1);
            SelfTest.Check(order.X[0] == -1 && order.X[1] == -0.5 && order.X[2] == 0
                && order.X[3] == 0.5 && order.Y[1] == 8 && order.Y[2] == -3,
                "CAP-D63: endpoints and extrema use their real times in source order");
            var constant = CaptureTraceProjection.Create(new[] { 7.0, 7, 7, 7 }, null, 1, 0, 1);
            SelfTest.Check(constant.X[0] == 0 && constant.X[3] == 3 && constant.Y[0] == 7 && constant.Y[3] == 7,
                "CAP-D63: a constant bucket keeps both its real endpoints");
            var nan = CaptureTraceProjection.Create(new[] { 1.0, double.NaN, 2, 3, 4, 5 }, null, 1, 0, 2);
            SelfTest.Check(nan.HiddenBuckets == 1 && AllNaN(nan.Y, 0, 4) && nan.Y[7] == 5,
                "CAP-D63: a mixed NaN bucket is suppressed without hiding the next clean bucket");
            var infinity = CaptureTraceProjection.Create(new[] { 1.0, double.PositiveInfinity, -2, double.NegativeInfinity },
                null, 1, 0, 4);
            SelfTest.Check(infinity.HiddenBuckets == 2 && AllNaN(infinity.Y, 4, 4) && AllNaN(infinity.Y, 12, 4),
                "CAP-D63: positive and negative infinity become gaps, never chart values");
            SelfTest.Check(CaptureTraceProjection.ContainsNonFinite(new[] { 1.0, double.NaN })
                && CaptureTraceProjection.ContainsNonFinite(new[] { double.PositiveInfinity })
                && !CaptureTraceProjection.ContainsNonFinite(source), "CAP-D63: non-finite detection covers NaN and infinity");
            var firstAfter = CaptureTraceProjection.Create(new[] { 1.0, 10, 3 }, new[] { 1 }, 1, 0, 3);
            SelfTest.Check(double.IsNaN(firstAfter.Y[4]) && firstAfter.Y[5] == 10,
                "CAP-D63: an edge break does not replace the first post-gap value");

            var large = new double[100000]; large[300] = -77; large[301] = 88;
            var bounded = CaptureTraceProjection.Create(large, null, 1000, 0, CaptureTraceProjection.MaxBuckets);
            SelfTest.Check(bounded.X.Length == bounded.Y.Length && bounded.X.Length <= 16384,
                "CAP-D64: projection arrays stay under the fixed 16384-point bound");
            SelfTest.Check(Array.IndexOf(bounded.Y, -77.0) >= 0 && Array.IndexOf(bounded.Y, 88.0) >= 0,
                "CAP-D64: clean coarse buckets retain both extrema");
            SelfTest.Check(CaptureTraceProjection.Create(new double[0], null, 1, 0, 1).Y.Length == 0,
                "CAP-D64: an empty window allocates no points");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.Create(source, null, 1, 0, 0); },
                "CAP-D64: zero budget is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.Create(source, null, 1, 0, 4097); },
                "CAP-D64: an excessive projection budget is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.Create(source, null, double.NaN, 0, 1); },
                "CAP-D64: a non-finite rate is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.Create(source, null, double.Epsilon, 0, 1); },
                "CAP-D64: an overflowing time axis is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.Create(source, null, 1, double.PositiveInfinity, 1); },
                "CAP-D64: a non-finite time origin is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.Create(source, new[] { 3, 3 }, 1, 0, 2); },
                "CAP-D64: duplicate seams are refused by the projection");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.Create(source, new[] { 5, 2 }, 1, 0, 2); },
                "CAP-D64: unordered seams are refused by the projection");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.Create(source, new[] { 0 }, 1, 0, 2); },
                "CAP-D64: a non-internal seam is refused by the projection");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.Create(source, new[] { 8 }, 1, 0, 2); },
                "CAP-D64: a seam beyond the last sample is refused by the projection");

            var sliced = CaptureTraceProjection.SliceSeams(new[] { 2, 4, 6, 9 }, 10, 2, 5);
            SelfTest.Check(sliced.Length == 2 && sliced[0] == 2 && sliced[1] == 4,
                "CAP-D65: reference slice maps only internal seams to local indices");
            SelfTest.Check(CaptureTraceProjection.SliceSeams(new[] { 2, 6 }, 8, 2, 4).Length == 0,
                "CAP-D65: seams exactly at either slice edge do not split that view");
            SelfTest.Check(CaptureTraceProjection.SliceSeams(null, 8, 0, 8).Length == 0,
                "CAP-D65: an absent reference ledger produces an empty mapping, not a continuity claim");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.SliceSeams(new[] { 3, 3 }, 8, 0, 8); },
                "CAP-D65: duplicate source seams are refused");
            SelfTest.CheckThrows<ArgumentException>(delegate { CaptureTraceProjection.SliceSeams(new[] { 6, 2 }, 8, 2, 4); },
                "CAP-D65: unordered source seams are refused even outside the slice");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.SliceSeams(null, 8, 7, 2); },
                "CAP-D65: slice end cannot exceed the reference");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureTraceProjection.SliceSeams(null, 8, -1, 2); },
                "CAP-D65: a negative slice start is refused");
        }
    }
}
