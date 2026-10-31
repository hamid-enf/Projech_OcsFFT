// Synthetic editor table selection. The randomized oracle scans independently.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EditorTests()
    {
        var trace = new NativeTrace(new[] { 0.0, .2, .5, .8, 1.0 },
            new[] { -.3, .2, double.NaN, .4, 1.0 },
            new[] { false, false, false, true, false }, NativeTraceMode.Analog);
        var table = new NativeEditorSnapshot(trace);
        int index;
        Check(ReferenceEquals(table.Trace, trace) && trace.BreakBefore(3), "editor owns immutable trace and retains explicit seam");
        Check(Throws(delegate { new NativeEditorSnapshot(null); })
            && Throws(delegate { new NativeEditorSnapshot(ChartLabSamples.DigitalClean()); })
            && Throws(delegate { new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { -1.01, 0.0 }, null, NativeTraceMode.Analog)); })
            && Throws(delegate { new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.01 }, null, NativeTraceMode.Analog)); }),
            "editor accepts only bounded analog tables");
        Check(table.TryNearest(0, 0, out index) && index == 0
            && table.TryNearest(1, 0, out index) && index == 4
            && table.TryNearest(.1, .1, out index) && index == 0
            && table.TryNearest(.8, 0, out index) && index == 3,
            "editor selects endpoints, lower tie and finite sample at seam");
        Check(!table.TryNearest(.5, 10, out index) && index == -1
            && !table.TryNearest(.49, 10, out index) && index == -1
            && !table.TryNearest(-.01, 10, out index) && index == -1
            && !table.TryNearest(1.01, 10, out index) && index == -1
            && !table.TryNearest(.25, .01, out index) && index == -1,
            "editor selection does not skip nearest gap, exceed radius or extend table");
        Check(!table.TryNearest(double.NaN, 1, out index) && index == -1
            && !table.TryNearest(.2, double.PositiveInfinity, out index) && index == -1
            && !table.TryNearest(.2, -1, out index) && index == -1,
            "editor selection refuses invalid coordinate and radius");
        NativeTrace fixture = ChartLabSamples.EditorTable();
        Check(fixture.Count == 257 && fixture.XAt(0) == 0 && fixture.XAt(256) == 1
            && double.IsNaN(fixture.YAt(114)) && double.IsNaN(fixture.YAt(124))
            && NativeTrace.IsFinite(fixture.YAt(113)) && NativeTrace.IsFinite(fixture.YAt(125))
            && fixture.BreakBefore(188), "editor fixture makes gap and seam explicit");
        var random = new Random(34710); int mismatches = 0;
        for (int trial = 0; trial < 4000; trial++)
        {
            double time = random.NextDouble() * 1.4 - .2, radius = random.NextDouble() * .2;
            int expected = -1; double best = double.PositiveInfinity;
            if (time >= fixture.XAt(0) && time <= fixture.XAt(fixture.Count - 1))
            {
                for (int i = 0; i < fixture.Count; i++)
                {
                    double distance = Math.Abs(time - fixture.XAt(i));
                    if (distance < best) { best = distance; expected = i; }
                }
                if (best > radius || !NativeTrace.IsFinite(fixture.YAt(expected))) expected = -1;
            }
            bool found = new NativeEditorSnapshot(fixture).TryNearest(time, radius, out index);
            if (found != (expected >= 0) || index != expected) mismatches++;
        }
        Check(mismatches == 0, "editor nearest-time oracle scans 4000 positions");
        Console.WriteLine("Editor selection oracle: 4000 positions, " + mismatches + " mismatches.");
        EditorPaintTests();
    }

    private static void EditorPaintTests()
    {
        var x = new[] { 0.0, .1, .4, .7, 1.0 };
        var y = new[] { .1, .2, .3, .4, .5 };
        var source = new NativeEditorSnapshot(new NativeTrace(x, y, null, NativeTraceMode.Analog));
        x[1] = 99; y[2] = 99;
        NativeEditorSnapshot next;
        Check(source.TryPaintSegment(0, -.8, 3, .6, out next) && !ReferenceEquals(source, next)
            && Near(next.Trace.YAt(0), -.8) && Near(next.Trace.YAt(1), -.6)
            && Near(next.Trace.YAt(2), 0) && Near(next.Trace.YAt(3), .6)
            && Near(next.Trace.YAt(4), .5) && Near(source.Trace.YAt(2), .3),
            "editor paints by actual sample time without changing original snapshot");
        NativeEditorSnapshot reverse;
        Check(source.TryPaintSegment(3, .6, 0, -.8, out reverse)
            && Near(reverse.Trace.YAt(1), next.Trace.YAt(1)) && Near(reverse.Trace.YAt(2), next.Trace.YAt(2)),
            "editor reverse drag produces the same time-weighted values");
        Check(source.TryPaintSegment(2, -.1, 2, .25, out next) && Near(next.Trace.YAt(2), .25)
            && Near(next.Trace.YAt(1), .2), "editor same-index paint applies only the latest value");
        Check(source.TryPaintSegment(2, .3, 2, .3, out next) && ReferenceEquals(next, source),
            "editor no-op paint returns the original immutable snapshot");
        Check(!source.TryPaintSegment(-1, 0, 2, 0, out next) && ReferenceEquals(next, source)
            && !source.TryPaintSegment(0, 0, 5, 0, out next) && ReferenceEquals(next, source)
            && !source.TryPaintSegment(0, double.NaN, 2, 0, out next)
            && !source.TryPaintSegment(0, 0, 2, double.PositiveInfinity, out next)
            && !source.TryPaintSegment(0, -1.01, 2, 0, out next)
            && !source.TryPaintSegment(0, 0, 2, 1.01, out next),
            "editor refuses invalid indices and authoring values without clipping");
        var barrier = new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, .2, .4, .6, .8, 1.0 },
            new[] { 0.0, .1, double.NaN, .3, .4, .5 }, new[] { false, false, false, false, true, false }, NativeTraceMode.Analog));
        Check(!barrier.TryPaintSegment(1, -.2, 3, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(3, -.2, 1, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(3, -.2, 4, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(4, -.2, 3, .7, out next) && ReferenceEquals(next, barrier),
            "editor refuses complete segments crossing gap or seam in either direction");
        Check(barrier.TryPaintSegment(4, -.7, 5, .7, out next) && next.Trace.BreakBefore(4)
            && double.IsNaN(next.Trace.YAt(2)) && Near(next.Trace.YAt(3), .3),
            "editor can paint after a seam while retaining all gaps and markers");
        var rng = new Random(34810); int bad = 0;
        // Oracle calculates the line from the lower and higher time independently.
        for (int trial = 0; trial < 2000; trial++)
        {
            int a = rng.Next(source.Trace.Count), b = rng.Next(source.Trace.Count);
            double va = rng.NextDouble() * 2 - 1, vb = rng.NextDouble() * 2 - 1;
            if (!source.TryPaintSegment(a, va, b, vb, out next)) { bad++; continue; }
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            for (int i = 0; i < source.Trace.Count; i++)
            {
                double expected = source.Trace.YAt(i);
                if (i >= lo && i <= hi)
                {
                    if (lo == hi) expected = vb;
                    else
                    {
                        double lower = a < b ? va : vb, upper = a < b ? vb : va;
                        double f = (source.Trace.XAt(i) - source.Trace.XAt(lo)) / (source.Trace.XAt(hi) - source.Trace.XAt(lo));
                        expected = lower + f * (upper - lower);
                    }
                }
                if (Math.Abs(next.Trace.YAt(i) - expected) > 1e-12 || next.Trace.XAt(i) != source.Trace.XAt(i)
                    || next.Trace.BreakBefore(i) != source.Trace.BreakBefore(i)) bad++;
            }
        }
        Check(bad == 0, "editor paint oracle checks 2000 irregular-time segments");
        Console.WriteLine("Editor paint oracle: 2000 segments, " + bad + " mismatches.");
    }
}
