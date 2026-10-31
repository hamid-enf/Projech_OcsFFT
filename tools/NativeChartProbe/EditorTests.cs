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
    }
}
