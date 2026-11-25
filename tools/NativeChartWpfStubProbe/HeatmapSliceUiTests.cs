// Selected synthetic heatmap-column display using fake WPF, not STFT.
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
    private static void HeatmapSliceUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(element => element is NativeHeatmapSurface) as NativeHeatmapSurface;
        var slice = all.Find(element => element is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var fit = FindButton(all, "Slice fit"); var palette = FindButton(all, "Heat palette: COOL");
        Check(heat != null && slice != null && fit != null && palette != null && !fit.IsEnabled && slice.Column == null,
            "frequency slice is reachable but starts empty until a heatmap cell is selected");
        if (heat == null || slice == null || fit == null || palette == null) return;
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("no FFT/STFT or interpolation") && ((TextBlock)element).Text.Contains("Rose is unknown")),
            "slice explicitly disclaims FFT/STFT, interpolation and gap substitution");
        heat.FakeResize(900, 320); slice.FakeResize(900, 220);
        var hc = new DrawingContext(); heat.FakeRender(hc); var hp = PlotRecord(hc).Rect;
        double hx = hp.Left + hp.Width * (9.5 / 48), hy = hp.Bottom - hp.Height * (7.5 / 32);
        heat.FakeDown(Down(hx, hy)); heat.FakeUp(Up(hx, hy));
        var ctx = new DrawingContext(); slice.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        var bars = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5 && r.Color.B == 0xEC);
        Check(slice.Column != null && ReferenceEquals(slice.Column.Map, heat.Data) && slice.Column.Column == 9
            && slice.Column.FiniteCount == 32 && slice.Column.GapCount == 0 && fit.IsEnabled
            && bars.Count == 32 && ctx.Texts.Contains("0 kHz") && ctx.Texts.Contains("24 kHz")
            && ctx.Texts.Contains("-110 dB") && ctx.Texts.Contains("0 dB") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "finite selection draws exactly one bar per original frequency cell with explicit axis units");
        double expected = heat.Data.LevelAt(7, 9), height = (expected + 110) / 110 * plot.Height;
        Check(Near(bars[7].Rect.Left, plot.Left + 7 * plot.Width / 32) && Near(bars[7].Rect.Right, plot.Left + 8 * plot.Width / 32)
            && Near(bars[7].Rect.Top, plot.Bottom - height) && Near(bars[7].Rect.Bottom, plot.Bottom),
            "bar uses the supplied interval edges and selected cell level, not a fabricated frequency centre");
        var original = slice.Column; var before = slice.Viewport;
        double x = plot.Left + plot.Width / 2, y = plot.Top + plot.Height / 2;
        slice.FakeDown(Down(x, y)); slice.FakeMove(Move(x + plot.Width * .1, y + plot.Height * .1, MouseButtonState.Pressed));
        slice.FakeUp(Up(x + plot.Width * .1, y + plot.Height * .1));
        Check(Near(slice.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(slice.Viewport.YMin, before.YMin + .1 * before.YSpan) && ReferenceEquals(original, slice.Column),
            "slice left drag pans frequency and level without altering its original column");
        fit.FakeClick(); before = slice.Viewport;
        slice.FakeRightDown(RightDown(x, y)); slice.FakeMove(RightMove(x + 120, y - 120));
        slice.FakeRightUp(RightUp(x + 120, y - 120));
        Check(Near(slice.Viewport.XSpan, before.XSpan * Math.Exp(-.5)) && Near(slice.Viewport.YSpan, before.YSpan * Math.Exp(-.5)),
            "slice right/up drag independently zooms frequency and level");
        var clipped = new DrawingContext(); slice.FakeRender(clipped); var clippedPlot = PlotRecord(clipped).Rect;
        Check(clipped.ClipDepth == 0 && !clipped.NonFinitePoint && clipped.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5)
            .TrueForAll(r => r.Rect.Left >= clippedPlot.Left - 1e-8 && r.Rect.Right <= clippedPlot.Right + 1e-8
                && r.Rect.Top >= clippedPlot.Top - 1e-8 && r.Rect.Bottom <= clippedPlot.Bottom + 1e-8),
            "zoom clips finite bars to the visible frequency and level ranges");
        before = slice.Viewport; palette.FakeClick();
        heat.FakeDown(Down(hx, hp.Bottom - hp.Height * (10.5 / 32))); heat.FakeUp(Up(hx, hp.Bottom - hp.Height * (10.5 / 32)));
        Check(ReferenceEquals(original, slice.Column) && SameView(before, slice.Viewport),
            "palette changes and selection within the same column do not rebuild or reset the slice");
        hx = hp.Left + hp.Width * (10.5 / 48); heat.FakeDown(Down(hx, hy)); heat.FakeUp(Up(hx, hy));
        Check(slice.Column.Column == 10 && ReferenceEquals(slice.Column.Map, heat.Data) && SameView(before, slice.Viewport),
            "selecting another column of the same immutable map preserves slice navigation");
        fit.FakeClick(); hx = hp.Left + hp.Width * (21.5 / 48); heat.FakeDown(Down(hx, hy)); heat.FakeUp(Up(hx, hy));
        ctx = new DrawingContext(); slice.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        var unknown = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31);
        bars = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5 && r.Color.B == 0xEC);
        Check(slice.Column.Column == 21 && slice.Column.GapCount == 32 && unknown.Count == 32 && bars.Count == 0
            && unknown.TrueForAll(r => Near(r.Rect.Top, plot.Top) && Near(r.Rect.Bottom, plot.Bottom))
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
                && ((TextBlock)element).Text.Contains("0 finite · 32 UNKNOWN")), "all-unknown column never becomes zero-valued bars");
        bool refused = false; try { slice.SetColumn(null); } catch (ArgumentException) { refused = true; }
        Check(refused && slice.Column.Column == 21 && slice.Column.GapCount == 32, "invalid column leaves prior slice intact");
        var mixed = new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { 0.0, 100.0, 300.0, 1000.0 },
            new double[,] { { -30 }, { double.NaN }, { -70 } });
        slice.SetColumn(new NativeHeatmapColumn(mixed, 0)); ctx = new DrawingContext(); slice.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        unknown = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31);
        bars = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5 && r.Color.B == 0xEC);
        Check(slice.Viewport.XMax == 1000 && unknown.Count == 1 && bars.Count == 2
            && Near(unknown[0].Rect.Left, plot.Left + .1 * plot.Width) && Near(unknown[0].Rect.Right, plot.Left + .3 * plot.Width),
            "new map fits its nonuniform edges and shows a partial gap as a separate unknown interval");
        slice.FakeDown(Down(x, y)); slice.FakeLostCapture(); before = slice.Viewport;
        slice.FakeMove(Move(x + 100, y + 20, MouseButtonState.Pressed));
        Check(!slice.IsMouseCaptured && SameView(before, slice.Viewport), "lost capture cancels slice navigation");
        heat.SetData(ChartLabSamples.HeatmapDemo());
        Check(slice.Column == null && !fit.IsEnabled && !slice.Viewport.IsValid, "new heatmap clears stale selected column and slice state");
    }
}
