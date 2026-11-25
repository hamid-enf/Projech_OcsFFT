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
        Check(page != null && page.Children.Count == 4 && heat != null && jump != null && palette != null && range != null && fit != null,
            "independent heatmap and controls are in the scrollable lab");
        if (page == null || page.Children.Count != 4 || heat == null || jump == null || palette == null || range == null || fit == null) return;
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
        var otherLab = new NativeChartLabWindow(); var controls = new List<UIElement>(); Collect((UIElement)otherLab.Content, controls);
        var secondHeat = controls.Find(e => e is NativeHeatmapSurface) as NativeHeatmapSurface;
        var secondSlice = controls.Find(e => e is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var apply = FindButton(controls, "Apply heat range");
        var floor = controls.Find(e => e is TextBox && object.Equals(((TextBox)e).ToolTip, "Heat floor dB")) as TextBox;
        var ceiling = controls.Find(e => e is TextBox && object.Equals(((TextBox)e).ToolTip, "Heat ceiling dB")) as TextBox;
        Check(secondHeat != null && secondSlice != null && apply != null && floor != null && ceiling != null,
            "manual finite heatmap floor and ceiling controls are reachable");
        if (secondHeat == null || secondSlice == null || apply == null || floor == null || ceiling == null) return;
        secondHeat.FakeResize(900, 320); var h = new DrawingContext(); secondHeat.FakeRender(h); var p = PlotRecord(h).Rect;
        double xx = p.Left + p.Width * (9.5 / 48), yy = p.Bottom - p.Height * (7.5 / 32);
        secondHeat.FakeDown(Down(xx, yy)); secondHeat.FakeUp(Up(xx, yy));
        secondSlice.FakeResize(900, 220); var sliceCtx = new DrawingContext(); secondSlice.FakeRender(sliceCtx);
        var slicePlot = PlotRecord(sliceCtx).Rect; double sx = slicePlot.Left + slicePlot.Width / 2, sy = slicePlot.Top + slicePlot.Height / 2;
        secondSlice.FakeRightDown(RightDown(sx, sy)); secondSlice.FakeMove(RightMove(sx + 80, sy)); secondSlice.FakeRightUp(RightUp(sx + 80, sy));
        double zoomMin = secondSlice.Viewport.XMin, zoomMax = secondSlice.Viewport.XMax;
        var data = secondHeat.Data; double sourceLevel = data.LevelAt(7, 9);
        floor.Text = "-105.5"; ceiling.Text = "-15.25"; apply.FakeClick();
        Check(secondHeat.Floor == -105.5 && secondHeat.Ceiling == -15.25 && ReferenceEquals(data, secondHeat.Data)
            && data.LevelAt(7, 9) == sourceLevel && secondHeat.SelectedColumn == 9 && secondSlice.Column != null
            && secondSlice.Viewport.YMin == -105.5 && secondSlice.Viewport.YMax == -15.25
            && Near(secondSlice.Viewport.XMin, zoomMin) && Near(secondSlice.Viewport.XMax, zoomMax)
            && FindButton(controls, "Heat range: -105.5..-15.25 dB") != null,
            "manual heat range recolors only and synchronizes selected slice level axis");
        foreach (string invalid in new[] { "NaN", "Infinity", "", "-1001" })
        {
            floor.Text = invalid; ceiling.Text = "0"; apply.FakeClick();
            Check(secondHeat.Floor == -105.5 && secondHeat.Ceiling == -15.25
                && secondSlice.Viewport.YMin == -105.5 && secondSlice.Viewport.YMax == -15.25,
                "invalid heat range is rejected atomically: " + invalid);
        }
        floor.Text = "not-a-number"; ceiling.Text = "10"; apply.FakeClick();
        Check(secondHeat.Floor == -105.5 && secondHeat.Ceiling == -15.25,
            "unparseable floor cannot become zero even with a valid higher ceiling");
        var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var commaCulture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
            commaCulture.NumberFormat.NumberDecimalSeparator = ",";
            System.Globalization.CultureInfo.CurrentCulture = commaCulture;
            floor.Text = "-105,25"; ceiling.Text = "-12,75"; apply.FakeClick();
            Check(secondHeat.Floor == -105.25 && secondHeat.Ceiling == -12.75,
                "manual heat range accepts current-culture decimal separators");
            floor.Text = "-105.5"; ceiling.Text = "-15.25"; apply.FakeClick();
            Check(secondHeat.Floor == -105.5 && secondHeat.Ceiling == -15.25,
                "manual heat range also accepts invariant decimals when current culture differs");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previousCulture; }
        floor.Text = "-5"; ceiling.Text = "-10"; apply.FakeClick();
        Check(secondHeat.Floor == -105.5 && secondHeat.Ceiling == -15.25
            && controls.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Invalid heat range")), "reversed manual limits are reported without changing state");
        Check(!secondSlice.TrySetLevelRange(double.NaN, 0) && !secondSlice.TrySetLevelRange(-1, -1)
            && secondSlice.Viewport.YMin == -105.5 && secondSlice.Viewport.YMax == -15.25,
            "invalid direct slice range preserves its column and viewport");
        var loadPage = FindButton(controls, "STFT 1024 PAGE");
        if (loadPage != null) loadPage.FakeClick();
        h = new DrawingContext(); secondHeat.FakeRender(h); p = PlotRecord(h).Rect;
        xx = p.Left + p.Width * .5; yy = p.Bottom - p.Height * .5;
        secondHeat.FakeDown(Down(xx, yy)); secondHeat.FakeUp(Up(xx, yy));
        Check(loadPage != null && secondHeat.Data.Rows == 129 && secondSlice.Column != null
            && secondHeat.Floor == -105.5 && secondSlice.Viewport.YMin == -105.5 && secondSlice.Viewport.YMax == -15.25,
            "manual range persists when selecting a column of a new computed STFT page");
        var preset = FindButton(controls, "Heat range: -105.5..-15.25 dB");
        if (preset != null) preset.FakeClick();
        Check(secondHeat.Floor == -110 && secondHeat.Ceiling == 0 && floor.Text == "-110" && ceiling.Text == "0"
            && secondSlice.Viewport.YMin == -110 && secondSlice.Viewport.YMax == 0, "preset synchronizes both input boxes and selected slice");
        Check(!secondHeat.TrySetRange(double.NaN, 0) && !secondHeat.TrySetRange(-1, -1)
            && secondHeat.Floor == -110 && secondHeat.Ceiling == 0, "invalid direct range setter preserves previous range");
        var map = new NativeHeatmap(new[] { 0.0, 1.0, 2.0 }, new[] { 0.0, 100.0, 200.0 },
            new double[,] { { -200, 0 }, { -55, double.NaN } });
        var paletteSurface = new NativeHeatmapSurface(); paletteSurface.SetData(map); paletteSurface.FakeResize(900, 320);
        string[] paletteNames = { "COOL", "WARM", "ENF LAB", "MAGMA LAB", "VIRIDIS LAB", "GRAY" };
        var paletteColors = new HashSet<string>(); bool paletteGaps = true;
        foreach (string name in paletteNames)
        {
            var pc = new DrawingContext(); paletteSurface.FakeRender(pc);
            var colors = pc.RectangleRecords; var low = colors[2].Color; var high = colors[3].Color; var unknown = colors[5].Color;
            paletteColors.Add(low.R + ":" + low.G + ":" + low.B + "/" + high.R + ":" + high.G + ":" + high.B);
            paletteGaps &= paletteSurface.PaletteName == name && unknown.R == 0x43 && unknown.G == 0x25 && unknown.B == 0x31
                && ReferenceEquals(paletteSurface.Data, map) && double.IsNaN(map.LevelAt(1, 1));
            if (name == "ENF LAB") paletteGaps &= low.R == 19 && low.G == 19 && low.B == 38 && high.R == 255 && high.G == 122 && high.B == 0;
            if (name == "MAGMA LAB") paletteGaps &= low.R == 0 && low.G == 0 && low.B == 4 && high.R == 252 && high.G == 253 && high.B == 191;
            if (name == "VIRIDIS LAB") paletteGaps &= low.R == 68 && low.G == 1 && low.B == 84 && high.R == 253 && high.G == 231 && high.B == 37;
            if (name == "GRAY") paletteGaps &= low.R == 11 && low.G == 11 && low.B == 11 && high.R == 242 && high.G == 242 && high.B == 242;
            paletteSurface.CyclePalette();
        }
        Check(paletteGaps && paletteColors.Count == paletteNames.Length && paletteSurface.PaletteName == "COOL",
            "six bounded color palettes preserve unknown cells and cycle without changing source data");

    }
    private static void HeatmapSelectionNavigationUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(e => e is NativeHeatmapSurface) as NativeHeatmapSurface;
        var slice = all.Find(e => e is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var previous = FindButton(all, "Cell T prev"); var next = FindButton(all, "Cell T next");
        var down = FindButton(all, "Cell F down"); var up = FindButton(all, "Cell F up");
        Check(heat != null && slice != null && previous != null && next != null && down != null && up != null
            && !previous.IsEnabled && !next.IsEnabled && !down.IsEnabled && !up.IsEnabled,
            "adjacent-cell buttons are disabled before an explicit selection");
        if (heat == null || slice == null || previous == null || next == null || down == null || up == null) return;
        heat.FakeResize(900, 320); var ctx = new DrawingContext(); heat.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * (20.5 / 48), y = plot.Bottom - plot.Height * (7.5 / 32);
        var data = heat.Data; var view = heat.Viewport;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y)); ctx = new DrawingContext(); heat.FakeRender(ctx);
        Check(heat.SelectedRow == 7 && heat.SelectedColumn == 20 && slice.Column != null && slice.Column.Column == 20
            && ctx.Lines.FindAll(l => l.Color.R == 0xFF && l.Color.G == 0xE4).Count == 4
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("page-local")),
            "selected supplied cell is outlined at its four actual edges with page-local identity");
        next.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx);
        Check(heat.SelectedColumn == 21 && double.IsNaN(data.LevelAt(7, 21)) && slice.Column.Column == 21
            && ctx.Lines.FindAll(l => l.Color.R == 0xFF && l.Color.G == 0xE4).Count == 4
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("UNKNOWN GAP"))
            && SameView(view, heat.Viewport) && ReferenceEquals(data, heat.Data),
            "next enters the adjacent unknown cell without skipping, changing data, viewport or slice provenance");
        next.FakeClick(); Check(heat.SelectedColumn == 22 && double.IsNaN(data.LevelAt(7, 22)), "second unknown cell is not skipped");
        next.FakeClick(); Check(heat.SelectedColumn == 23 && !double.IsNaN(data.LevelAt(7, 23)), "next reaches the following original finite cell");
        up.FakeClick(); Check(heat.SelectedRow == 8 && heat.SelectedColumn == 23 && slice.Column.Column == 23,
            "frequency-up moves one supplied row while preserving time column");
        down.FakeClick(); previous.FakeClick(); Check(heat.SelectedRow == 7 && heat.SelectedColumn == 22,
            "opposite directions return to the same original unknown cell");
        Check(!heat.MoveSelection(1, 1) && !heat.MoveSelection(0, 0) && !heat.MoveSelection(int.MinValue, 0)
            && heat.SelectedRow == 7 && heat.SelectedColumn == 22, "non-cardinal or extreme navigation is refused atomically");
        var one = new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, new double[,] { { double.NaN } });
        heat.SetData(one); Check(heat.SelectedRow == -1 && heat.SelectedColumn == -1 && !next.IsEnabled && slice.Column == null,
            "new page resets selected cell and disables navigation");
        ctx = new DrawingContext(); heat.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width / 2; y = plot.Top + plot.Height / 2;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        heat.FakeRightDown(RightDown(x, y)); heat.FakeMove(RightMove(x + 120, y)); heat.FakeRightUp(RightUp(x + 120, y));
        ctx = new DrawingContext(); heat.FakeRender(ctx);
        var lines = ctx.Lines.FindAll(l => l.Color.R == 0xFF && l.Color.G == 0xE4);
        Check(lines.Count == 2 && lines.TrueForAll(l => Near(l.Start.Y, l.End.Y))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("clipped; true edges only") && ((TextBlock)e).Text.Contains("UNKNOWN GAP")),
            "X-clipped selection draws only true frequency edges, never fabricated viewport caps");
        Check(!previous.IsEnabled && !next.IsEnabled && !up.IsEnabled && !down.IsEnabled,
            "navigation never wraps past page boundaries");
    }
    private static void HeatmapCellFitUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(e => e is NativeHeatmapSurface) as NativeHeatmapSurface;
        var slice = all.Find(e => e is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var fit = FindButton(all, "Cell fit"); var next = FindButton(all, "Cell T next");
        var full = FindButton(all, "Heat fit"); var reload = FindButton(all, "STFT cells TEST");
        Check(heat != null && slice != null && fit != null && next != null && full != null && reload != null && !fit.IsEnabled,
            "STFT cell fit is disabled before selecting a page-local cell");
        if (heat == null || slice == null || fit == null || next == null || full == null || reload == null) return;
        heat.FakeResize(900, 320); var ctx = new DrawingContext(); heat.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * (20.5 / 48), y = plot.Bottom - plot.Height * (7.5 / 32);
        var data = heat.Data; heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y)); next.FakeClick();
        Check(fit.IsEnabled && heat.SelectedColumn == 21 && double.IsNaN(data.LevelAt(7, 21)) && slice.Column.Column == 21,
            "adjacent UNKNOWN cell can be explicitly selected for fitting");
        heat.FakeDown(Down(x, y)); fit.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx);
        NativeViewport view = heat.Viewport; NativeHeatmapCellProjection p;
        Check(!heat.IsMouseCaptured && ReferenceEquals(heat.Data, data) && heat.SelectedRow == 7 && heat.SelectedColumn == 21
            && view.XMin <= data.TimeEdge(21) && view.XMax >= data.TimeEdge(22)
            && view.YMin <= data.FrequencyEdge(7) && view.YMax >= data.FrequencyEdge(8)
            && NativeHeatmapCellProjection.TryCreate(data, 7, 21, view, out p)
            && p.HasTimeStart && p.HasTimeEnd && p.HasFrequencyStart && p.HasFrequencyEnd
            && ctx.Lines.FindAll(l => l.Color.R == 0xFF && l.Color.G == 0xE4).Count == 4
            && slice.Column.Column == 21 && slice.Column.GapCount == 32
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("UNKNOWN GAP") && ((TextBlock)e).Text.Contains("fully visible")),
            "cell fit cancels drag and displays four supplied UNKNOWN edges while preserving its column slice");
        next.FakeClick(); fit.FakeClick();
        Check(heat.SelectedColumn == 22 && slice.Column.Column == 22 && double.IsNaN(data.LevelAt(7, 22))
            && heat.Viewport.XMin <= data.TimeEdge(22) && heat.Viewport.XMax >= data.TimeEdge(23),
            "fitting the next cell moves to the second UNKNOWN without skipping or changing pages");
        next.FakeClick(); fit.FakeClick();
        Check(heat.SelectedColumn == 23 && !double.IsNaN(data.LevelAt(7, 23)) && slice.Column.Column == 23,
            "fitting the next finite cell preserves its original index and value");
        full.FakeClick(); Check(SameView(data.Fit, heat.Viewport) && heat.SelectedColumn == 23,
            "Heat fit restores the page view without clearing cell selection");
        reload.FakeClick(); Check(heat.SelectedRow == -1 && heat.SelectedColumn == -1 && !fit.IsEnabled && slice.Column == null,
            "new heatmap page clears stale selection and disables cell fit");
    }

}
