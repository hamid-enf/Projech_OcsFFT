// Independent XY input and clipping tests; no WPF or synchronization claim.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyTests()
    {
        double[] xs = { 0, 1, 1, 0, double.NaN, -1, 0, 1 };
        double[] ys = { 0, 0, 1, 1, 0, 0, 0, 0 };
        bool[] breaks = { false, false, false, false, false, false, true, false };
        var xy = new NativeXyTrace(xs, ys, breaks);
        xs[1] = 9; ys[1] = 9; breaks[6] = false;
        Check(xy.XAt(1) == 1 && xy.YAt(1) == 0 && xy.BreakBefore(6), "XY snapshot owns immutable pair and break arrays");
        Check(Throws(delegate { new NativeXyTrace(null, ys, null); })
            && Throws(delegate { new NativeXyTrace(new double[0], new double[0], null); })
            && Throws(delegate { new NativeXyTrace(new double[2], new double[1], null); })
            && Throws(delegate { new NativeXyTrace(new double[8193], new double[8193], null); })
            && Throws(delegate { new NativeXyTrace(new double[2], new double[2], new bool[1]); }),
            "XY rejects invalid lengths and enforces the pair cap");
        Check(Throws(delegate { new NativeXyTrace(new[] { 1000000001.0 }, new[] { 0.0 }, null); })
            && Throws(delegate { NativeXyProjection.Build(xy, default(NativeViewport)); }), "XY rejects out-of-range finite coordinates and invalid view");
        var g = NativeXyProjection.Build(xy, View(-1, 1, -1, 1));
        Check(g.SegmentCount == 4 && g.PointCount == 7 && g.PointAt(0).SampleIndex == 0
            && g.PointAt(4).SampleIndex == 5 && g.PointAt(6).SampleIndex == 7,
            "XY preserves reversed and repeated X order, excludes a missing pair, and never bridges the break");
        Check(Near(g.SegmentAt(0).X0, .5) && Near(g.SegmentAt(0).X1, 1)
            && Near(g.SegmentAt(1).X0, 1) && Near(g.SegmentAt(1).X1, 1)
            && Near(g.SegmentAt(2).X0, 1) && Near(g.SegmentAt(2).X1, .5),
            "XY draws adjacent pairs in their supplied order, not sorted by X");
        var one = NativeXyProjection.Build(new NativeXyTrace(new[] { .5 }, new[] { .75 }, null), View(0, 1, 0, 1));
        Check(one.SegmentCount == 0 && one.PointCount == 1 && one.PointAt(0).SampleIndex == 0,
            "isolated XY sample is one point and never an invented line");
        var missing = new NativeXyTrace(new[] { 0.0, .5, 1.0 }, new[] { 0.0, double.PositiveInfinity, 1.0 }, null);
        g = NativeXyProjection.Build(missing, View(0, 1, 0, 1));
        Check(g.SegmentCount == 0 && g.PointCount == 2, "non-finite Y interrupts both adjacent XY segments");
        var extreme = new NativeXyTrace(new[] { -1e9, 1e9 }, new[] { -1e9, 1e9 }, null);
        Check(Throws(delegate { NativeXyProjection.Build(extreme, View(0, 1e-9, 0, 1e-9)); }),
            "unsafe XY crossing refuses numerical collapse");
        int mismatches = 0, visible = 0;
        var rng = new Random(33701); var view = View(0, 1, 0, 1);
        for (int i = 0; i < 10000; i++)
        {
            double x0 = rng.NextDouble() * 8 - 4, y0 = rng.NextDouble() * 8 - 4;
            double x1 = rng.NextDouble() * 8 - 4, y1 = rng.NextDouble() * 8 - 4;
            var trace = new NativeXyTrace(new[] { x0, x1 }, new[] { y0, y1 }, null);
            var projected = NativeXyProjection.Build(trace, view);
            bool expected = Oracle(ref x0, ref y0, ref x1, ref y1);
            if (expected) visible++;
            if (projected.SegmentCount != (expected ? 1 : 0) || (expected
                && (!Near(projected.SegmentAt(0).X0, x0) || !Near(projected.SegmentAt(0).Y0, y0)
                    || !Near(projected.SegmentAt(0).X1, x1) || !Near(projected.SegmentAt(0).Y1, y1)))) mismatches++;
        }
        Check(mismatches == 0 && visible > 100, "10000 independently clipped arbitrary-order XY segments");
        Console.WriteLine("XY clip oracle: 10000 cases, " + visible + " visible, " + mismatches + " mismatches.");
        var fixture = ChartLabSamples.XyWithGaps();
        Check(fixture.Count == 1025 && !fixture.HasPair(275) && fixture.BreakBefore(750),
            "XY fixture labels a missing-pair run and explicit seam");
    }
}
