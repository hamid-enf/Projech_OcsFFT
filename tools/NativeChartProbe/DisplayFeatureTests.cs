// Pure tests for truthful SI time labels, independent overlays and actual points.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void DisplayFeatureTests()
    {
        Check(NativeTimeTicks.Create(0, 1).Unit == "s"
            && NativeTimeTicks.Create(0, .1).Unit == "ms"
            && NativeTimeTicks.Create(0, .0001).Unit == "µs"
            && NativeTimeTicks.Create(0, .0000001).Unit == "ns", "time tick unit follows visible span");
        var t = NativeTimeTicks.Create(-.00000005, .00000005);
        Check(t.Unit == "ns" && t.LabelAt(0) == "-50 ns" && t.LabelAt(t.Count - 1) == "50 ns",
            "negative and positive time ticks include their common unit");
        Check(Throws(delegate { NativeTimeTicks.Create(0, 0); })
            && Throws(delegate { NativeTimeTicks.Create(double.NaN, 1); }), "invalid time axis rejected");
        var rng = new Random(33601); bool ticksHonest = true; int tested = 0;
        for (int trial = 0; trial < 5000; trial++)
        {
            double span = Math.Pow(10, -9 + 13 * rng.NextDouble());
            double offset = (rng.NextDouble() - .5) * (trial % 7 == 0 ? 1.99e9 : Math.Max(1, span * 100));
            NativeViewport view;
            if (!NativeViewport.TryCreate(offset, offset + span, -1, 1, out view)) continue;
            t = NativeTimeTicks.Create(view.XMin, view.XMax); tested++;
            double step = double.PositiveInfinity, previous = double.NegativeInfinity;
            for (int i = 1; i < t.Count; i++) step = Math.Min(step, t.ValueAt(i) - t.ValueAt(i - 1));
            for (int i = 0; i < t.Count; i++)
            {
                string suffix = " " + t.Unit; string label = t.LabelAt(i);
                double parsed = double.NaN;
                bool ok = label.EndsWith(suffix, StringComparison.Ordinal)
                    && double.TryParse(label.Substring(0, label.Length - suffix.Length), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out parsed);
                ticksHonest &= ok && parsed > previous && Math.Abs(parsed * t.ScaleSeconds - t.ValueAt(i)) <= step * .010001;
                previous = parsed;
            }
        }
        Check(ticksHonest && tested > 4500, "5000 random time-axis cases keep labels distinct and accurate or fall back");
        var huge = NativeTimeTicks.Create(1e9 - 1e-6, 1e9);
        Check(huge.LabelAt(0) != huge.LabelAt(huge.Count - 1), "large-offset tiny-span time labels remain distinct");
        double maxAtOffset = 1e9;
        double sevenUlpMin = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(maxAtOffset) - 7);
        NativeAxisTicks irregular = NativeAxisTicks.Create(sevenUlpMin, maxAtOffset);
        NativeTimeTicks irregularTime = NativeTimeTicks.Create(sevenUlpMin, maxAtOffset);
        bool ticksAtDataCoordinates = irregular.Count == 5 && irregularTime.Count == 5;
        for (int i = 0; i < irregular.Count; i++)
        {
            double actualFraction = (irregular.ValueAt(i) - sevenUlpMin) / (maxAtOffset - sevenUlpMin);
            ticksAtDataCoordinates &= irregular.FractionAt(i) == actualFraction
                && irregularTime.FractionAt(i) == actualFraction;
        }
        Check(ticksAtDataCoordinates, "large-offset seven-ULP axis labels sit at their represented data coordinates");
        bool ulpOracle = true; rng = new Random(33604);
        for (int trial = 0; trial < 2000; trial++)
        {
            double end = 1e7 + rng.NextDouble() * 9.9e8;
            double start = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(end) - rng.Next(1, 1000));
            var axis = NativeAxisTicks.Create(start, end);
            for (int i = 0; i < axis.Count; i++)
                ulpOracle &= axis.FractionAt(i) == (axis.ValueAt(i) - start) / (end - start);
        }
        Check(ulpOracle, "2000 large-offset ULP ranges place every tick at its representable coordinate");

        Check(Throws(delegate { NativeAnnotation.Marker(double.NaN, "bad"); })
            && Throws(delegate { NativeAnnotation.Region(1, 1, "bad"); })
            && Throws(delegate { NativeAnnotation.Region(2, 1, "bad"); })
            && Throws(delegate { NativeAnnotation.Guide(double.PositiveInfinity, "bad"); })
            && Throws(delegate { NativeAnnotation.Marker(0, " bad"); })
            && Throws(delegate { NativeAnnotation.Marker(0, "bad\ntext"); }), "invalid annotation coordinates and labels rejected");
        var marker = NativeAnnotation.Marker(2, "mark");
        var region = NativeAnnotation.Region(-5, 5, "region");
        var guide = NativeAnnotation.Guide(0, "guide");
        var items = new[] { marker, region, guide }; var set = new NativeAnnotationSet(items);
        items[0] = null;
        Check(set.Count == 3 && ReferenceEquals(set.At(0), marker), "annotation set owns a bounded copied array");
        Check(Throws(delegate { new NativeAnnotationSet(new NativeAnnotation[33]); })
            && Throws(delegate { new NativeAnnotationSet(new NativeAnnotation[] { null }); }), "annotation capacity and nulls rejected");
        NativeAnnotationProjection projection; var v = View(0, 4, -2, 2);
        Check(NativeAnnotationProjection.TryCreate(marker, v, out projection) && Near(projection.Start, .5)
            && Near(projection.End, .5), "vertical marker is projected at supplied data coordinate");
        Check(NativeAnnotationProjection.TryCreate(region, v, out projection) && Near(projection.Start, 0)
            && Near(projection.End, 1), "region is clipped to the current viewport");
        Check(NativeAnnotationProjection.TryCreate(guide, v, out projection) && Near(projection.Start, .5),
            "horizontal guide is projected in Y units");
        Check(!NativeAnnotationProjection.TryCreate(NativeAnnotation.Marker(5, "off"), v, out projection)
            && !NativeAnnotationProjection.TryCreate(NativeAnnotation.Region(4, 5, "off"), v, out projection)
            && !NativeAnnotationProjection.TryCreate(NativeAnnotation.Guide(3, "off"), v, out projection)
            && !NativeAnnotationProjection.TryCreate(null, v, out projection)
            && !NativeAnnotationProjection.TryCreate(marker, default(NativeViewport), out projection),
            "offscreen, invalid, and merely touching annotations are omitted");
        bool regions = true; rng = new Random(33602);
        for (int i = 0; i < 3000; i++)
        {
            double a = rng.NextDouble() * 30 - 15, b = a + .01 + rng.NextDouble() * 12;
            var ann = NativeAnnotation.Region(a, b, "r");
            bool expected = b > 0 && a < 4;
            bool actual = NativeAnnotationProjection.TryCreate(ann, v, out projection);
            regions &= actual == expected;
            if (actual) regions &= Math.Abs(projection.Start - Math.Max(0, a) / 4) < 1e-12
                && Math.Abs(projection.End - Math.Min(4, b) / 4) < 1e-12;
        }
        Check(regions, "3000 independent region clipping cases");

        var trace = new NativeTrace(new[] { 0.0, 1, 2, 3, 4, 5 },
            new[] { 0.0, double.NaN, 2.0, double.PositiveInfinity, 4.0, 5.0 },
            new[] { false, false, true, false, true, false }, NativeTraceMode.Analog);
        var pts = NativePointProjection.Build(trace, View(.5, 4.5, 1, 5));
        Check(pts.Length == 2 && pts[0].SampleIndex == 2 && pts[1].SampleIndex == 4
            && Near(pts[0].X, .375) && Near(pts[0].Y, .25),
            "actual finite samples remain points even when isolated by gaps or seams");
        var crossing = new NativeTrace(new[] { 0.0, 10.0 }, new[] { 0.0, 10.0 }, null, NativeTraceMode.Analog);
        Check(NativePointProjection.Build(crossing, View(4, 6, 0, 10)).Length == 0,
            "clipped-line intersections are not fabricated as sample points");
        var digital = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep);
        Check(Throws(delegate { NativePointProjection.Build(digital, View(0, 1, 0, 1)); })
            && Throws(delegate { NativePointProjection.Build(trace, default(NativeViewport)); }), "point mode rejects digital and invalid view");
        var dense = new NativeDenseAnalog(new[] { 0.0, 1, 2, 3, 4 },
            new[] { double.NaN, 1.0, double.NaN, 3.0, 4.0 }, new[] { false, false, false, true, false });
        pts = NativePointProjection.BuildDense(dense, View(0, 4, 0, 4));
        Check(pts.Length == 3 && pts[0].SampleIndex == 1 && pts[1].SampleIndex == 3 && pts[2].SampleIndex == 4
            && double.IsNaN(dense.YAt(2)) && dense.BreakBefore(3), "dense detail points preserve original indices and source");
        Check(Throws(delegate { NativePointProjection.BuildDense(Sequence(2049), View(0, 1, -1, 2)); }),
            "dense point mode refuses over-limit data instead of sampling");
        bool pointOracle = true; rng = new Random(33603);
        for (int trial = 0; trial < 2000; trial++)
        {
            int n = 2 + rng.Next(60); var xs = new double[n]; var ys = new double[n]; var seams = new bool[n];
            for (int i = 0; i < n; i++) { xs[i] = i * .1; ys[i] = rng.Next(5) == 0 ? double.NaN : rng.NextDouble() * 4 - 2; seams[i] = rng.Next(7) == 0; }
            var sample = new NativeTrace(xs, ys, seams, NativeTraceMode.Analog);
            double x0 = rng.NextDouble() * xs[n - 1], x1 = x0 + .01 + rng.NextDouble() * 2;
            var window = View(x0, x1, -.5, .5); pts = NativePointProjection.Build(sample, window);
            var indices = new List<int>();
            for (int i = 0; i < n; i++) if (xs[i] >= x0 && xs[i] <= x1 && !double.IsNaN(ys[i]) && ys[i] >= -.5 && ys[i] <= .5) indices.Add(i);
            if (pts.Length != indices.Count) { pointOracle = false; break; }
            for (int i = 0; i < pts.Length; i++) pointOracle &= pts[i].SampleIndex == indices[i]
                && Math.Abs(pts[i].X - (xs[indices[i]] - x0) / (x1 - x0)) < 1e-12
                && Math.Abs(pts[i].Y - (ys[indices[i]] + .5)) < 1e-12;
        }
        Check(pointOracle, "2000 random point projections match independent original-sample filter");
    }
}
