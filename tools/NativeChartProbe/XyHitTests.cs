// Independent XY original-sample hit testing; distances are in WPF-independent units.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyHitTests()
    {
        var view = View(0, 1, 0, 1);
        var trace = new NativeXyTrace(new[] { .5, .5, .59375, .99, double.NaN }, new[] { .5, .5, .5, .99, .5 }, null);
        var geometry = NativeXyProjection.Build(trace, view);
        NativeSamplePoint hit;
        Check(NativeXyHitTest.TryNearest(geometry, .5, .5, 128, 128, 12, out hit) && hit.SampleIndex == 0,
            "XY hit ties use the earliest original index, never fabricate an interpolated index");
        var edge = NativeXyProjection.Build(new NativeXyTrace(new[] { .59375 }, new[] { .5 }, null), view);
        Check(NativeXyHitTest.TryNearest(edge, .5, .5, 128, 128, 12, out hit) && hit.SampleIndex == 0
            && !NativeXyHitTest.TryNearest(edge, .5, .5, 128, 128, 11, out hit), "XY hit radius is inclusive in screen DIPs");
        var aspect = NativeXyProjection.Build(new NativeXyTrace(new[] { .51, .5 }, new[] { .5, .51 }, null), view);
        Check(NativeXyHitTest.TryNearest(aspect, .5, .5, 1000, 100, 12, out hit) && hit.SampleIndex == 1,
            "XY hit distance respects actual plot width and height, not equal normalized fractions");
        var line = NativeXyProjection.Build(new NativeXyTrace(new[] { 0.0, 1.0 }, new[] { .5, .5 }, null), view);
        Check(!NativeXyHitTest.TryNearest(line, .5, .5, 1000, 100, 12, out hit),
            "XY hit never selects an interpolated segment or off-screen sample");
        Check(!NativeXyHitTest.TryNearest(geometry, double.NaN, .5, 100, 100, 12, out hit)
            && !NativeXyHitTest.TryNearest(geometry, .5, .5, 0, 100, 12, out hit)
            && !NativeXyHitTest.TryNearest(geometry, 1.1, .5, 100, 100, 12, out hit)
            && !NativeXyHitTest.TryNearest(geometry, .5, .5, 100, double.PositiveInfinity, 12, out hit)
            && !NativeXyHitTest.TryNearest(geometry, .5, .5, 100, 100, 65, out hit)
            && Throws(delegate { NativeXyHitTest.TryNearest(null, .5, .5, 100, 100, 12, out hit); }),
            "XY hit rejects non-finite, out-of-bounds and excessive inputs");
        var rng = new Random(33801); int mismatch = 0, found = 0;
        for (int trial = 0; trial < 5000; trial++)
        {
            double[] xs = new double[30], ys = new double[30];
            for (int i = 0; i < xs.Length; i++)
            {
                xs[i] = rng.NextDouble() * 1.4 - .2; ys[i] = rng.NextDouble() * 1.4 - .2;
                if (i == 5 && trial % 3 == 0) ys[i] = double.NaN;
            }
            trace = new NativeXyTrace(xs, ys, null); geometry = NativeXyProjection.Build(trace, view);
            double x = rng.NextDouble(), y = rng.NextDouble(), w = 20 + rng.Next(981), h = 20 + rng.Next(981), radius = 1 + rng.Next(24);
            int bestIndex = -1; double best = radius * radius;
            for (int i = 0; i < xs.Length; i++)
            {
                if (double.IsNaN(ys[i]) || xs[i] < 0 || xs[i] > 1 || ys[i] < 0 || ys[i] > 1) continue;
                double dx = (xs[i] - x) * w, dy = (ys[i] - y) * h, d = dx * dx + dy * dy;
                if (d <= best && (bestIndex < 0 || d < best)) { best = d; bestIndex = i; }
            }
            bool result = NativeXyHitTest.TryNearest(geometry, x, y, w, h, radius, out hit);
            if (bestIndex >= 0) found++;
            if (result != (bestIndex >= 0) || (result && hit.SampleIndex != bestIndex)) mismatch++;
        }
        Check(mismatch == 0 && found > 50, "5000 independently calculated anisotropic XY nearest-sample cases");
        Console.WriteLine("XY hit oracle: 5000 cases, " + found + " hits, " + mismatch + " mismatches.");
    }
}
