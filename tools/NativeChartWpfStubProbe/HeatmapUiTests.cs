// Fake-WPF heatmap draw, controls and gestures; not actual layout or STFT.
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
    private static void HeatmapUiTests()
    {
        var lab = new NativeChartLabWindow(); var scroll = lab.Content as ScrollViewer;
        if (scroll == null) { Check(false, "heatmap requires scroll host"); return; }
        var page = scroll.Content as StackPanel; var all = new List<UIElement>(); Collect(scroll, all);
        var heat = all.Find(x => x is NativeHeatmapSurface) as NativeHeatmapSurface;
        var jump = FindButton(all, "STFT TEST ↓"); var palette = FindButton(all, "Heat palette: COOL");
        var range = FindButton(all, "Heat range: -110..0 dB"); var fit = FindButton(all, "Heat fit");
        Check(page != null && page.Children.Count == 3 && heat != null && jump != null && palette != null && range != null && fit != null,
            "independent heatmap and controls are in the scrollable lab");
        if (page == null || page.Children.Count != 3 || heat == null || jump == null || palette == null || range == null || fit == null) return;
        jump.FakeClick();
        Check(((StackPanel)page.Children[1]).BroughtIntoView && page.Children[2] is StackPanel,
            "STFT jump requests middle section while 3D remains below it");
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
            && ((TextBlock)x).Text.Contains("not an STFT, live input, or measurement")), "heatmap explicitly disclaims STFT and live input");
        heat.FakeResize(900, 320); var ctx = new DrawingContext(); heat.FakeRender(ctx);
        var plot = PlotRecord(ctx).Rect;
        var gap = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31);
        Check(ctx.RectangleRecords.Count == 48 * 32 + 2 && gap.Count == 64 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "all finite and NaN cells draw exactly once with balanced clipping");
        Check(ctx.Texts.Contains("0 s") && ctx.Texts.Contains("1 s") && ctx.Texts.Contains("0 kHz") && ctx.Texts.Contains("24 kHz")
            && ctx.TextRecords.Exists(r => r.Text == "24 kHz" && r.Point.X > plot.Right), "heatmap axes show time below and frequency on the right");
        var original = heat.Data; double level = original.LevelAt(7, 9); var oldColor = ctx.RectangleRecords[2 + 7 * 48 + 9].Color;
        palette.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx); var newColor = ctx.RectangleRecords[2 + 7 * 48 + 9].Color;
        Check(heat.PaletteName == "WARM" && (oldColor.R != newColor.R || oldColor.G != newColor.G || oldColor.B != newColor.B)
            && ReferenceEquals(original, heat.Data) && heat.Data.LevelAt(7, 9) == level, "palette changes color only, not data");
        range.FakeClick(); var ranged = new DrawingContext(); heat.FakeRender(ranged); var rangeColor = ranged.RectangleRecords[2 + 7 * 48 + 9].Color;
        Check(heat.Floor == -90 && heat.Ceiling == -20
            && (rangeColor.R != newColor.R || rangeColor.G != newColor.G || rangeColor.B != newColor.B)
            && heat.Data.LevelAt(7, 9) == level, "floor/ceiling preset changes only color mapping");
        double px = plot.Left + plot.Width * (9.5 / 48), py = plot.Bottom - plot.Height * (7.5 / 32);
        heat.FakeDown(Down(px, py)); heat.FakeUp(Up(px, py));
        Check(heat.SelectedRow == 7 && heat.SelectedColumn == 9 && all.Exists(x => x is TextBlock
            && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("synthetic cell, not a measurement")
            && ((TextBlock)x).Text.Contains(" dB")), "click selects the original explicit finite cell");
        px = plot.Left + plot.Width * (21.5 / 48); py = plot.Bottom - plot.Height * (7.5 / 32);
        heat.FakeDown(Down(px, py)); heat.FakeUp(Up(px, py));
        Check(heat.SelectedRow == 7 && heat.SelectedColumn == 21 && all.Exists(x => x is TextBlock
            && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("UNKNOWN GAP")),
            "clicking a NaN cell reports unknown, never fabricated dB");
        var before = heat.Viewport; double cx = plot.Left + plot.Width / 2, cy = plot.Top + plot.Height / 2;
        heat.FakeDown(Down(cx, cy)); heat.FakeMove(Move(cx + plot.Width * .1, cy + plot.Height * .1, MouseButtonState.Pressed));
        heat.FakeUp(Up(cx + plot.Width * .1, cy + plot.Height * .1));
        Check(Near(heat.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(heat.Viewport.YMin, before.YMin + .1 * before.YSpan) && heat.SelectedColumn == 21,
            "left drag pans both heatmap axes without changing selected data cell");
        fit.FakeClick(); before = heat.Viewport;
        heat.FakeRightDown(RightDown(cx, cy)); heat.FakeMove(RightMove(cx + 120, cy - 120));
        heat.FakeRightUp(RightUp(cx + 120, cy - 120));
        Check(Near(heat.Viewport.XSpan, before.XSpan * Math.Exp(-.5))
            && Near(heat.Viewport.YSpan, before.YSpan * Math.Exp(-.5)), "right/up drag zooms both axes from press view");
        var zoomed = new DrawingContext(); heat.FakeRender(zoomed); plot = PlotRecord(zoomed).Rect;
        Check(!zoomed.NonFinitePoint && zoomed.ClipDepth == 0 && zoomed.RectangleRecords.FindAll(r => !r.HasPen)
            .TrueForAll(r => r.Color.R == 0x12 || (r.Rect.Left >= plot.Left - 1e-8 && r.Rect.Right <= plot.Right + 1e-8
                && r.Rect.Top >= plot.Top - 1e-8 && r.Rect.Bottom <= plot.Bottom + 1e-8)), "zoomed heat cells remain clipped to the viewport");
        fit.FakeClick(); before = heat.Viewport;
        heat.FakeDown(Down(cx, cy)); heat.FakeLostCapture();
        heat.FakeMove(Move(cx + 70, cy + 70, MouseButtonState.Pressed));
        Check(SameView(before, heat.Viewport) && !heat.IsMouseCaptured, "lost capture cannot continue a heatmap gesture");
        heat.FakeDown(Down(cx, cy)); heat.FakeResize(800, 320);
        Check(!heat.IsMouseCaptured, "resize cancels a stale heatmap gesture");
    }
}
