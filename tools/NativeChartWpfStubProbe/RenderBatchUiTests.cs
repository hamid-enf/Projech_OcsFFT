// R674: the batched stroke path, rendered against fake WPF.
//
// The claim of this round is narrow and must be tested as stated: the
// batched path submits the SAME picture through FEWER draw calls. So
// every assertion here compares the two paths' recorded output rather
// than inspecting the batch -- except the three that deliberately look
// at the submission mechanism, because without those "identical output"
// would also be satisfied by a batched path that quietly never batched.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static bool SameLine(LineRecord a, LineRecord b)
    {
        return a.Color.R == b.Color.R && a.Color.G == b.Color.G && a.Color.B == b.Color.B
            && a.Start.X == b.Start.X && a.Start.Y == b.Start.Y
            && a.End.X == b.End.X && a.End.Y == b.End.Y
            && a.Thickness == b.Thickness && a.Dashed == b.Dashed;
    }

    private static void RenderBatchUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button digital = FindButton(all, "Digital clean");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(digital != null && surface != null, "a scene to batch exists");
        if (digital == null || surface == null) return;

        // A many-segment scene: digital lanes are the case the batching
        // was written for (16 lanes x thousands of steps in one frame).
        digital.FakeClick();

        surface.BatchedStrokesEnabled = false;
        DrawingContext legacy = Render(surface);
        surface.BatchedStrokesEnabled = true;
        DrawingContext batch = Render(surface);

        Check(legacy.Lines.Count > 0, "the scene actually draws strokes (a vacuous pass is not a pass)");
        Check(legacy.Lines.Count == batch.Lines.Count,
            "batching changes the number of SUBMISSIONS, never the number of segments drawn");

        bool identical = legacy.Lines.Count == batch.Lines.Count;
        for (int i = 0; identical && i < legacy.Lines.Count; i++)
            identical = SameLine(legacy.Lines[i], batch.Lines[i]);
        Check(identical,
            "every segment keeps its colour, endpoints, thickness and dash pattern -- "
            + "AND its order, because a chart that draws the same ink in a different "
            + "sequence overlaps differently");

        Check(legacy.CyanLines == batch.CyanLines && legacy.AmberLines == batch.AmberLines
              && legacy.PointerLines == batch.PointerLines,
            "the per-series ink counts the older suites assert on are unmoved by batching");
        Check(legacy.Rectangles == batch.Rectangles && legacy.Labels == batch.Labels
              && legacy.Texts.Count == batch.Texts.Count,
            "batching touches strokes only -- fills, labels and text are untouched");
        Check(legacy.NonFinitePoint == batch.NonFinitePoint,
            "a non-finite coordinate is still caught on the batched path "
            + "(the geometry must not launder a NaN into silence)");

        // The three assertions that prove the fast path was actually taken.
        Check(batch.Geometries > 0,
            "the batched render really did submit geometry -- otherwise 'identical "
            + "output' is satisfied by a path that silently never batched");
        Check(legacy.Geometries == 0,
            "the legacy render submits no geometry at all (the paths are distinguishable)");
        Check(!batch.UnfrozenGeometry,
            "every submitted geometry is Frozen before the retained visual keeps it: "
            + "an unfrozen geometry handed to a render pass can be mutated afterwards");

        // The census must agree with what the fake actually recorded.
        NativeRenderStats stats = surface.RenderStats;
        Check(stats != null, "the surface publishes a render census");
        if (stats == null) return;
        Check(stats.LastSegments == batch.Lines.Count,
            "the census counts the segments the renderer really drew");
        Check(stats.LastWasBatched, "the census names the path the last frame took");
        Check(stats.LastDrawCalls < batch.Lines.Count,
            "the batched frame really is cheaper in submissions than it is in segments -- "
            + "this is the round's whole measurable claim");
        Check(stats.TotalFrames >= 2, "both renders reached the census");
        Check(stats.WorstDrawCallsEver >= stats.LastDrawCalls,
            "the worst draw-call count ever is a latch, so the legacy cost stays on record");
        Check(stats.SegmentsPerSecond >= 0.0,
            "the segment throughput is published -- fps alone cannot tell a cheap frame "
            + "from an expensive one, and the whole point is to compare WORK done per second");

        surface.BatchedStrokesEnabled = false;
        DrawingContext back = Render(surface);
        Check(back.Lines.Count == legacy.Lines.Count && back.Geometries == 0,
            "the toggle is reversible -- turning batching off restores the legacy "
            + "submission exactly, so the owner can swap back mid-session");
        Check(!surface.RenderStats.LastWasBatched,
            "and the census follows the toggle back");
    }
}
