// Bounded explicit XY frame set and projection; no timers or board input.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyTrailTests()
    {
        var first = new NativeXyTrace(new[] { 0.0, .5, 1.0 }, new[] { 0.0, double.NaN, 1.0 }, null);
        var last = new NativeXyTrace(new[] { 1.0, 0.0 }, new[] { .5, .5 }, null);
        var input = new[] { first, last }; var frames = new NativeXyFrameSet(input); input[0] = last;
        Check(frames.Count == 2 && Object.ReferenceEquals(frames.FrameAt(0), first) && Object.ReferenceEquals(frames.FrameAt(1), last),
            "XY frame set copies caller array and retains oldest-to-newest identities");
        Check(Throws(delegate { new NativeXyFrameSet(null); }) && Throws(delegate { new NativeXyFrameSet(new NativeXyTrace[0]); })
            && Throws(delegate { new NativeXyFrameSet(new[] { first, first, first, first, first, first }); })
            && Throws(delegate { new NativeXyFrameSet(new[] { first, null }); }), "XY frames reject null, empty and over-limit sets");
        var projection = NativeXyFrameGeometry.Build(frames, View(0, 1, 0, 1));
        Check(projection.Count == 2 && projection.FrameAt(0).SegmentCount == 0 && projection.FrameAt(0).PointCount == 2
            && projection.FrameAt(1).SegmentCount == 1 && projection.FrameAt(1).PointAt(0).SampleIndex == 0,
            "each XY frame projects independently without crossing missing pairs or frame boundaries");
        Check(Throws(delegate { NativeXyFrameGeometry.Build(null, View(0, 1, 0, 1)); })
            && Throws(delegate { NativeXyFrameGeometry.Build(frames, default(NativeViewport)); }), "XY frame projection rejects invalid input");
        var fixture = ChartLabSamples.XyTrailFrames(); var home = View(-1.1, 1.1, -1.1, 1.1);
        var all = NativeXyFrameGeometry.Build(fixture, home); var latest = ChartLabSamples.XyWithGaps();
        int segments = 0, points = 0; bool correctGaps = true;
        for (int i = 0; i < fixture.Count; i++)
        {
            var trace = fixture.FrameAt(i); var projected = all.FrameAt(i);
            correctGaps &= trace.Count == 1025 && !trace.HasPair(275) && trace.BreakBefore(750)
                && projected.SegmentCount == 971 && projected.PointCount == 974;
            segments += projected.SegmentCount; points += projected.PointCount;
        }
        Check(fixture.Count == 5 && correctGaps && segments == 4855 && points == 4870
            && fixture.FrameAt(0).YAt(0) != fixture.FrameAt(4).YAt(0)
            && fixture.FrameAt(4).XAt(0) == latest.XAt(0) && fixture.FrameAt(4).YAt(0) == latest.YAt(0),
            "synthetic trail has five distinct bounded frames, with identical explicit gaps and latest equal to XY fixture");
        var rng = new Random(34001); int mismatch = 0;
        for (int t = 0; t < 500; t++)
        {
            NativeViewport view = View(-1 + rng.NextDouble() * .5, .5 + rng.NextDouble() * .5,
                -1 + rng.NextDouble() * .5, .5 + rng.NextDouble() * .5);
            all = NativeXyFrameGeometry.Build(fixture, view);
            for (int i = 0; i < fixture.Count; i++)
            {
                var expected = NativeXyProjection.Build(fixture.FrameAt(i), view); var actual = all.FrameAt(i);
                if (actual.PointCount != expected.PointCount || actual.SegmentCount != expected.SegmentCount) mismatch++;
                for (int j = 0; j < expected.SegmentCount; j++)
                    if (!Near(actual.SegmentAt(j).X0, expected.SegmentAt(j).X0) || !Near(actual.SegmentAt(j).Y1, expected.SegmentAt(j).Y1)) mismatch++;
            }
        }
        Check(mismatch == 0, "500 views project all five XY frames independently and in order");
        Console.WriteLine("XY trail oracle: 500 views / 2500 frame projections, " + mismatch + " mismatches.");
    }
}
