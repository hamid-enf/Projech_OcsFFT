// Pure-source tests for two-axis gestures and the separate digital row window.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void GestureMathTests()
    {
        double inverse;
        Check(NativeCursorMath.TryReciprocalTime(0, .25, out inverse) && inverse == 4
            && NativeCursorMath.TryReciprocalTime(.25, 0, out inverse) && inverse == 4
            && NativeCursorMath.TryReciprocalTime(-1, 1, out inverse) && inverse == .5,
            "cursor reciprocal uses absolute position spacing only");
        Check(!NativeCursorMath.TryReciprocalTime(0, 0, out inverse) && double.IsNaN(inverse)
            && !NativeCursorMath.TryReciprocalTime(double.NaN, 1, out inverse) && double.IsNaN(inverse)
            && !NativeCursorMath.TryReciprocalTime(1, double.PositiveInfinity, out inverse) && double.IsNaN(inverse)
            && !NativeCursorMath.TryReciprocalTime(-double.MaxValue, double.MaxValue, out inverse) && double.IsNaN(inverse)
            && !NativeCursorMath.TryReciprocalTime(0, double.Epsilon, out inverse) && double.IsNaN(inverse),
            "cursor reciprocal refuses zero, invalid, overflowing and unrepresentable spacing");
        bool reciprocalOracle = true; var reciprocalRng = new Random(375);
        for (int k = 0; k < 5000; k++)
        {
            double a = reciprocalRng.NextDouble() * 2 - 1, b = reciprocalRng.NextDouble() * 2 - 1;
            double expected = 1.0 / Math.Abs(a - b);
            reciprocalOracle &= NativeCursorMath.TryReciprocalTime(a, b, out inverse) && inverse == expected;
        }
        Check(reciprocalOracle, "5000 cursor reciprocals match independent position arithmetic");
        NativeViewport fit = View(0, 10, -1, 1), next, old;
        Check(NativeGestureMath.TryPan(fit, fit, 2, -.5, out next)
            && Near(next.XMin, 2) && Near(next.XMax, 12) && Near(next.YMin, -1.5) && Near(next.YMax, .5),
            "2D pan moves both coordinates even from full fit");
        Check(NativeGestureMath.TryPan(fit, fit, -1e10, 1e10, out next)
            && Near(next.XMin, -20) && Near(next.XMax, -10) && Near(next.YMin, 3) && Near(next.YMax, 5),
            "2D pan clamps to finite extended bounds");
        Check(!NativeGestureMath.TryPan(fit, fit, double.NaN, 0, out next)
            && Near(next.XMin, fit.XMin) && Near(next.YMin, fit.YMin), "invalid pan retains original");
        Check(NativeGestureMath.TryZoom(fit, fit, .5, .5, .5, .25, out next)
            && Near(next.XMin, 2.5) && Near(next.XMax, 7.5) && Near(next.YMin, -.25) && Near(next.YMax, .25),
            "2D zoom is anchored and independent per axis");
        Check(NativeGestureMath.TryZoom(fit, fit, .5, .5, 2, 2, out next)
            && Near(next.XMin, -5) && Near(next.XMax, 15) && Near(next.YMin, -2) && Near(next.YMax, 2),
            "zoom-out may expose blank space beyond the record");
        Check(!NativeGestureMath.TryZoom(fit, fit, .5, double.NaN, .5, .5, out next)
            && Near(next.XMin, fit.XMin) && Near(next.YMin, fit.YMin), "invalid zoom retains original");
        Check(!NativeGestureMath.TryZoom(fit, fit, 1.1, .5, .5, .5, out next)
            && !NativeGestureMath.TryZoom(fit, fit, .5, .5, 0, .5, out next), "invalid anchors and factors refused");
        old = View(1, 9, -.9, .9);
        Check(NativeGestureMath.TryZoom(old, fit, .23, .74, 1, .5, out next)
            && next.XMin == old.XMin && next.XMax == old.XMax, "axis-only zoom leaves other axis exact");
        bool anchored = true, spans = true;
        var rng = new Random(10474);
        for (int i = 0; i < 5000; i++)
        {
            double ax = rng.NextDouble(), ay = rng.NextDouble();
            double fx = .05 + .95 * rng.NextDouble(), fy = .05 + .95 * rng.NextDouble();
            if (!NativeGestureMath.TryZoom(fit, fit, ax, ay, fx, fy, out next)) { anchored = false; break; }
            anchored &= Math.Abs((fit.XMin + ax * fit.XSpan) - (next.XMin + ax * next.XSpan)) < 1e-10;
            anchored &= Math.Abs((fit.YMin + ay * fit.YSpan) - (next.YMin + ay * next.YSpan)) < 1e-10;
            spans &= Math.Abs(next.XSpan - fit.XSpan * fx) < 1e-10 && Math.Abs(next.YSpan - fit.YSpan * fy) < 1e-10;
        }
        Check(anchored && spans, "5000 independent zoom-anchor and span cases");
        var extreme = View(999999999.0, 1000000000.0, -.5, .5);
        Check(NativeGestureMath.TryPan(extreme, extreme, 1e8, 0, out next)
            && next.XMax <= NativeTrace.CoordinateLimit && next.IsValid, "coordinate limit clamps near +1e9");
        NativeLaneWindow lane = NativeLaneWindow.Full(16), lnext;
        Check(lane.TryZoom(16, .5, .25, out lnext) && Near(lnext.Start, 6) && Near(lnext.Span, 4),
            "digital row zoom anchors the center without changing 0/1 levels");
        lane = lnext;
        Check(lane.TryPan(16, 3, out lnext) && Near(lnext.Start, 9) && Near(lnext.Span, 4),
            "digital row pan uses row coordinates");
        Check(lane.TryPan(16, -1000, out lnext) && Near(lnext.Start, 0)
            && lane.TryPan(16, 1000, out lnext) && Near(lnext.Start, 12), "digital pan clamps to first and last row");
        Check(lane.TryZoom(16, 0, .00001, out lnext) && Near(lnext.Span, 1)
            && lane.TryZoom(16, .5, 1e200, out lnext) && Near(lnext.Start, 0) && Near(lnext.Span, 16),
            "digital row zoom is bounded from one row to all rows");
        Check(!lane.TryZoom(16, .5, double.NaN, out lnext) && Near(lnext.Start, lane.Start)
            && Near(lnext.Span, lane.Span), "invalid digital zoom retains original window");
        Check(!NativeLaneWindow.TryCreate(15, 2, 16, out lnext)
            && !NativeLaneWindow.TryCreate(0, .5, 16, out lnext)
            && !NativeLaneWindow.TryCreate(0, 1, 17, out lnext), "invalid digital window refused");

        var digital = new NativeTrace(new[] { 0.0, 1, 2, 3, 4, 5, 6, 7 },
            new[] { 0.0, 1, double.NaN, 0, 1, 0, 1, 0 },
            new[] { false, false, false, false, false, true, false, false }, NativeTraceMode.DigitalStep);
        double edge;
        Check(NativeDigitalEdges.TryNearest(digital, .99, .1, out edge) && edge == 1,
            "snap finds an actual changed sample timestamp");
        Check(!NativeDigitalEdges.TryNearest(digital, 3, .1, out edge) && double.IsNaN(edge)
            && !NativeDigitalEdges.TryNearest(digital, 5, .1, out edge),
            "snap never fabricates edges across a gap or explicit break");
        Check(NativeDigitalEdges.TryNearest(digital, 6.5, .5, out edge) && edge == 6,
            "equidistant snap chooses earlier actual edge");
        Check(!NativeDigitalEdges.TryNearest(digital, 1.3, .1, out edge) && double.IsNaN(edge),
            "snap refuses distant edge");
        Check(!NativeDigitalEdges.TryNearest(null, 1, 1, out edge)
            && !NativeDigitalEdges.TryNearest(digital, double.NaN, 1, out edge)
            && !NativeDigitalEdges.TryNearest(digital, 1, -1, out edge)
            && !NativeDigitalEdges.TryNearest(digital, 1, double.PositiveInfinity, out edge),
            "snap rejects invalid input");
        var analog = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog);
        Check(!NativeDigitalEdges.TryNearest(analog, 1, 10, out edge), "snap is digital-only");

        // Reference collects admissible sample indices first, then minimizes
        // distance separately; randomized seams/gaps exercise the real helper.
        bool edgeOracle = true;
        rng = new Random(23678);
        for (int trial = 0; trial < 2000; trial++)
        {
            int n = 4 + rng.Next(60);
            var xs = new double[n]; var ys = new double[n]; var seams = new bool[n];
            for (int i = 0; i < n; i++)
            {
                xs[i] = i * .01;
                int k = rng.Next(8); ys[i] = k == 0 ? double.NaN : (k & 1);
                seams[i] = rng.Next(13) == 0;
            }
            var input = new NativeTrace(xs, ys, seams, NativeTraceMode.DigitalStep);
            double target = (rng.NextDouble() * (n + 2) - 1) * .01;
            double radius = rng.NextDouble() * .04;
            var eligible = new System.Collections.Generic.List<int>();
            for (int i = 1; i < n; i++)
                if (!seams[i] && !double.IsNaN(ys[i - 1]) && !double.IsNaN(ys[i]) && ys[i - 1] != ys[i])
                    eligible.Add(i);
            double bestDistance = double.PositiveInfinity, expected = double.NaN;
            foreach (int index in eligible)
            {
                double distance = Math.Abs(xs[index] - target);
                if (distance < bestDistance) { bestDistance = distance; expected = xs[index]; }
            }
            bool expectedFound = bestDistance <= radius;
            bool found = NativeDigitalEdges.TryNearest(input, target, radius, out edge);
            edgeOracle &= found == expectedFound && (found ? edge == expected : double.IsNaN(edge));
        }
        Check(edgeOracle, "2000 independent random edge/gap/seam lookup cases");
        bool laneOracle = true; lane = NativeLaneWindow.Full(16); rng = new Random(4987);
        for (int i = 0; i < 5000; i++)
        {
            double anchor = rng.NextDouble(), f = Math.Exp((rng.NextDouble() - .5) * 4);
            double priorAnchor = lane.Start + anchor * lane.Span;
            if (!lane.TryZoom(16, anchor, f, out lnext)) { laneOracle = false; break; }
            double wanted = Math.Max(1.0, Math.Min(16.0, lane.Span * f));
            double unclampedStart = priorAnchor - anchor * wanted;
            double expectedStart = Math.Max(0.0, Math.Min(16.0 - wanted, unclampedStart));
            laneOracle &= Math.Abs(lnext.Start - expectedStart) < 1e-12 && Math.Abs(lnext.Span - wanted) < 1e-12;
            lane = lnext;
            double shift = (rng.NextDouble() - .5) * 20;
            double expectedPan = Math.Max(0.0, Math.Min(16.0 - lane.Span, lane.Start + shift));
            if (!lane.TryPan(16, shift, out lnext)) { laneOracle = false; break; }
            laneOracle &= Math.Abs(lnext.Start - expectedPan) < 1e-12 && lnext.Start <= 16.0 - lnext.Span;
            lane = lnext;
        }
        Check(laneOracle, "5000 randomized bounded lane zoom/pan cases");
    }
}
