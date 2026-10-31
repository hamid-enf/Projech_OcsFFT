// Bounded trail controls and rendering tested against fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static int TrailLines(DrawingContext ctx)
    { return ctx.Lines.FindAll(l => (l.Color.R == 0x1C && l.Color.G == 0x41) || (l.Color.R == 0x26 && l.Color.G == 0x63)
        || (l.Color.R == 0x32 && l.Color.G == 0x84) || (l.Color.R == 0x42 && l.Color.G == 0xAD)).Count; }

    private static void XyTrailUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button trailTest = FindButton(all, "XY trail TEST"), xy = FindButton(all, "XY gaps TEST");
        Button trail = FindButton(all, "XY trail: OFF"), density = FindButton(all, "XY view: TRACE");
        Button analog = FindButton(all, "Analog clean"), fit = FindButton(all, "Fit view");
        Button mode = FindButton(all, "Analog: LINE"), zoom = FindButton(all, "Zoom in +");
        Check(trailTest != null && trail != null && !trail.IsEnabled, "trail fixture and initially disabled trail control are reachable");
        if (trailTest == null || trail == null) return;
        trailTest.FakeClick(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        var frames = ChartLabSamples.XyTrailFrames(); var view = surface.Viewport;
        Check(surface.IsXy && surface.XyFrameCount == 5 && surface.XyTrailVisible && trail.IsEnabled
            && trail.Content.ToString() == "XY trail: ON" && ctx.CyanLines == 971 && TrailLines(ctx) == 3884
            && state.Text.Contains("5125 samples total") && state.Text.Contains("4 older frames shown"),
            "XY trail draws four older frames before the latest without bridging gaps");
        int oldest = ctx.Lines.FindIndex(l => l.Color.R == 0x1C && l.Color.G == 0x41);
        int next = ctx.Lines.FindIndex(l => l.Color.R == 0x26 && l.Color.G == 0x63);
        int third = ctx.Lines.FindIndex(l => l.Color.R == 0x32 && l.Color.G == 0x84);
        int fourth = ctx.Lines.FindIndex(l => l.Color.R == 0x42 && l.Color.G == 0xAD);
        int latestLine = ctx.Lines.FindIndex(l => l.Color.R == 0x57 && l.Color.G == 0xD5);
        Check(oldest >= 0 && oldest < next && next < third && third < fourth && fourth < latestLine,
            "older trail shades are drawn oldest to newest below the current frame");
        Button palette = FindButton(all, "Palette: COOL");
        palette.FakeClick(); var warm = Render(surface);
        Check(warm.Lines.Exists(l => l.Color.R == 0x52 && l.Color.G == 0x30)
            && warm.Lines.Exists(l => l.Color.R == 0xCF && l.Color.G == 0x7F) && TrailLines(warm) == 0,
            "trail colors follow the selected palette without changing frame identity");
        palette.FakeClick(); palette.FakeClick();
        var legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null && ((TextBlock)e).Text.Contains("not timed decay")) as TextBlock;
        Check(legend != null && legend.Text.Contains("not timed decay or a hardware stream") && !ctx.NonFinitePoint,
            "trail legend discloses fixed shades and synthetic, non-streaming behavior");
        double oldX = plot.Left + (frames.FrameAt(0).XAt(0) - view.XMin) / view.XSpan * plot.Width;
        double oldY = plot.Bottom - (frames.FrameAt(0).YAt(0) - view.YMin) / view.YSpan * plot.Height;
        surface.FakeDown(Down(oldX, oldY)); surface.FakeUp(Up(oldX, oldY));
        int index; double x, y;
        Check(!surface.TryGetSelectedXySample(out index, out x, out y), "an old-frame-only point cannot be selected as a current pair");
        var latest = frames.FrameAt(4);
        double sx = plot.Left + (latest.XAt(0) - view.XMin) / view.XSpan * plot.Width;
        double sy = plot.Bottom - (latest.YAt(0) - view.YMin) / view.YSpan * plot.Height;
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        Check(surface.TryGetSelectedXySample(out index, out x, out y) && index == 0 && y == latest.YAt(0),
            "trail selection always refers to the latest original sample pair");
        trail.FakeClick(); ctx = Render(surface);
        Check(!surface.XyTrailEnabled && !surface.XyTrailVisible && TrailLines(ctx) == 0 && ctx.CyanLines == 971
            && surface.TryGetSelectedXySample(out index, out x, out y) && state.Text.Contains("older frames hidden"),
            "turning off trail preserves latest trace and selection");
        trail.FakeClick(); mode.FakeClick(); ctx = Render(surface);
        Check(surface.XyTrailVisible && surface.AnalogRenderMode == NativeAnalogRenderMode.Points
            && ctx.CyanLines == 0 && TrailLines(ctx) == 0 && ctx.EllipseRecords.Count == 4871,
            "POINTS mode shows actual samples from each frame plus selection ring");
        mode.FakeClick(); mode.FakeClick();
        density.FakeClick(); ctx = Render(surface);
        var expected = NativeXyDensity.Build(NativeXyProjection.Build(latest, surface.Viewport));
        Check(surface.IsXyDensity && surface.XyTrailEnabled && !surface.XyTrailVisible && !trail.IsEnabled
            && surface.XyDensityVisiblePairs == expected.VisiblePairs && surface.XyDensityOccupiedCells == expected.OccupiedCells
            && surface.XyDensityMaxCellCount == expected.MaxCellCount
            && ctx.CyanLines == 0 && TrailLines(ctx) == 0 && state.Text.Contains("latest frame only; trail hidden"),
            "density counts only the latest frame and temporarily hides the older trail");
        zoom.FakeClick(); density.FakeClick(); fit.FakeClick(); ctx = Render(surface);
        Check(surface.XyTrailVisible && surface.XyFrameCount == 5 && TrailLines(ctx) == 3884 && ctx.CyanLines == 971,
            "trail returns after density and navigation rebuilds all frames");
        surface.FakeMove(Move(sx, sy, MouseButtonState.Released)); surface.FakeDown(Down(sx, sy));
        NativeViewport badView; NativeViewport.TryCreate(0, 1e-9, 0, 1e-9, out badView);
        var extreme = new NativeXyTrace(new[] { -1e9, 1e9 }, new[] { -1e9, 1e9 }, null);
        bool refused = false;
        try { surface.SetXyFrames(new NativeXyFrameSet(new[] { extreme, latest }), badView); } catch (ArgumentException) { refused = true; }
        Check(refused && surface.IsMouseCaptured && surface.XyFrameCount == 5 && surface.XyTrailVisible
            && surface.TryGetSelectedXySample(out index, out x, out y) && index == 0 && surface.IsFullView,
            "unsafe multi-frame replacement leaves old frames, selected sample, capture and viewport intact");
        surface.FakeUp(Up(sx, sy)); xy.FakeClick();
        Check(surface.XyFrameCount == 1 && !surface.XyTrailEnabled && !trail.IsEnabled, "single XY snapshot drops old frames");
        trailTest.FakeClick(); analog.FakeClick();
        Check(surface.XyFrameCount == 0 && !surface.XyTrailEnabled && !trail.IsEnabled, "time-domain switch clears all XY trail state");
    }
}
