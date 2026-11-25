// Equal XY scale, letterbox input and rendering tested against fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static bool EqualXyScale(Rect plot, NativeViewport view)
    { return Math.Abs(plot.Width / view.XSpan - plot.Height / view.YSpan) < 1e-8; }

    private static void XyAspectUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button xy = FindButton(all, "XY gaps TEST"), scale = FindButton(all, "XY scale: FREE");
        Button density = FindButton(all, "XY view: TRACE"), trail = FindButton(all, "XY trail TEST");
        Button dense = FindButton(all, "Dense 64k TEST"), fit = FindButton(all, "Fit view");
        Button analog = FindButton(all, "Analog clean");
        Check(scale != null && !scale.IsEnabled, "equal-scale control is disabled outside XY");
        if (scale == null) return;
        surface.FakeResize(900, 480); xy.FakeClick(); var ctx = Render(surface); Rect outer = PlotRecord(ctx).Rect;
        var fixture = ChartLabSamples.XyWithGaps(); var before = surface.Viewport;
        double sx = outer.Left + (fixture.XAt(0) - before.XMin) / before.XSpan * outer.Width;
        double sy = outer.Bottom - (fixture.YAt(0) - before.YMin) / before.YSpan * outer.Height;
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        surface.FakeMove(Move(sx, sy, MouseButtonState.Released)); surface.FakeDown(Down(sx, sy));
        scale.FakeClick(); ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        int index; double x, y;
        Check(surface.XyEqualScale && surface.XyEqualScaleFits && scale.Content.ToString() == "XY scale: EQUAL"
            && SameView(before, surface.Viewport) && !surface.IsMouseCaptured && !surface.TryGetPointer(out x, out y)
            && surface.TryGetSelectedXySample(out index, out x, out y) && index == 0 && state.Text.Contains("XY scale EQUAL"),
            "equal scale preserves data, selection and view while canceling stale input");
        Check(EqualXyScale(plot, surface.Viewport) && Near(plot.Width, plot.Height)
            && Near(plot.Top, outer.Top) && Near(plot.Left - outer.Left, outer.Right - plot.Right),
            "equal spans make a centered square in a wide plot");
        var yTitle = ctx.TextRecords.Find(r => r.Text == "Y (a.u.)");
        Check(yTitle != null && yTitle.Point.X + yTitle.Width <= plot.Left && yTitle.Point.X >= plot.Left - yTitle.Width - 6,
            "left Y title follows the letterboxed axis, not the outer window edge");
        double barX = outer.Left + 2, barY = (outer.Top + outer.Bottom) / 2;
        surface.FakeMove(Move(barX, barY, MouseButtonState.Released)); surface.FakeDown(Down(barX, barY));
        Check(!surface.TryGetPointer(out x, out y) && !surface.IsMouseCaptured, "letterbox margins cannot select or start a gesture");
        double cx = (plot.Left + plot.Right) / 2, cy = (plot.Top + plot.Bottom) / 2;
        surface.FakeDown(Down(cx, cy)); surface.FakeMove(Move(cx + 40, cy + 20, MouseButtonState.Pressed)); surface.FakeUp(Up(cx + 40, cy + 20));
        Check(Near(surface.Viewport.XMin, before.XMin - 40 / plot.Width * before.XSpan)
            && Near(surface.Viewport.YMin, before.YMin + 20 / plot.Height * before.YSpan), "equal-scale XY left drag retains two-axis pan");
        fit.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect; before = surface.Viewport;
        cx = (plot.Left + plot.Right) / 2; cy = (plot.Top + plot.Bottom) / 2;
        surface.FakeRightDown(RightDown(cx, cy)); surface.FakeMove(RightMove(cx + 120, cy)); surface.FakeRightUp(RightUp(cx + 120, cy));
        ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(Near(surface.Viewport.XSpan, before.XSpan * Math.Exp(-.5)) && Near(surface.Viewport.YSpan, before.YSpan)
            && EqualXyScale(plot, surface.Viewport) && plot.Width < plot.Height,
            "right drag keeps independent X/Y zoom while letterbox readjusts to equal scale");
        sx = plot.Left + (fixture.XAt(0) - surface.Viewport.XMin) / surface.Viewport.XSpan * plot.Width;
        sy = plot.Bottom - (fixture.YAt(0) - surface.Viewport.YMin) / surface.Viewport.YSpan * plot.Height;
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        Check(surface.TryGetSelectedXySample(out index, out x, out y) && index == 0, "sample hit testing uses the adjusted inner plot");
        density.FakeClick(); ctx = Render(surface);
        Check(surface.IsXyDensity && EqualXyScale(PlotRecord(ctx).Rect, surface.Viewport)
            && surface.XyDensityVisiblePairs > 0, "density uses the same equal-scale plot");
        density.FakeClick(); fit.FakeClick(); surface.FakeResize(500, 700); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(EqualXyScale(plot, surface.Viewport) && Near(plot.Width, plot.Height) && plot.Top > 10,
            "a tall window centers the equal-scale plot vertically");
        surface.FakeResize(900, 480); trail.FakeClick();
        Check(!surface.XyEqualScale && surface.XyFrameCount == 5, "new trail record resets equal-scale mode");
        scale.FakeClick(); ctx = Render(surface);
        Check(surface.XyTrailVisible && EqualXyScale(PlotRecord(ctx).Rect, surface.Viewport) && TrailLines(ctx) == 3884,
            "five-frame trail follows the equal-scale plot");
        dense.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(surface.IsDense && !surface.XyEqualScale && surface.DenseBinCount == (int)Math.Floor(plot.Width / 2),
            "switching from equal XY to dense Y–T uses the full dense plot width");
        xy.FakeClick(); scale.FakeClick(); bool refused = false; NativeViewport last = surface.Viewport;
        for (int i = 0; i < 15; i++)
        {
            last = surface.Viewport;
            if (!surface.ZoomIn()) { refused = true; break; }
        }
        Check(refused && SameView(last, surface.Viewport) && surface.XyEqualScale
            && surface.NavigationMessage.Contains("view unchanged"), "extreme equal-scale zoom is refused atomically before the plot becomes too thin");
        fit.FakeClick(); surface.FakeResize(60, 50); ctx = Render(surface);
        Check(!surface.XyEqualScaleFits && ctx.Rectangles == 1 && state.Text.Contains("plot too small") && scale.IsEnabled,
            "small resized window is reported and leaves the scale control available for recovery");
        scale.FakeClick(); surface.FakeResize(900, 480); ctx = Render(surface);
        Check(!surface.XyEqualScale && PlotRecord(ctx) != null && ctx.CyanLines == 971, "turning equal scale off recovers the plot");
        NativeViewport extreme; NativeViewport.TryCreate(0, 1e-9, 0, 1e9, out extreme);
        surface.SetXyTrace(new NativeXyTrace(new[] { 0.0, 1e-9 }, new[] { 0.0, 1e9 }, null), extreme);
        surface.ToggleXyEqualScale();
        Check(!surface.XyEqualScale && SameView(extreme, surface.Viewport) && surface.NavigationMessage.Contains("less extreme axis ratio"),
            "enabling equal scale refuses an extreme ratio without changing the record or viewport");
        analog.FakeClick(); Check(!scale.IsEnabled && !surface.XyEqualScale, "Y–T mode clears and disables equal XY scale");
    }
}
