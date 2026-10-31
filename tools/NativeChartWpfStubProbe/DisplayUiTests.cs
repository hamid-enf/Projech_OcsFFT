// Exercises real LAB display controls against fake WPF drawing commands only.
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
    private static RectangleRecord PlotRecord(DrawingContext ctx)
    {
        return ctx.RectangleRecords.Find(r => r.Color.R == 0x0D && r.Color.G == 0x12 && r.Color.B == 0x1A);
    }
    private static DrawingContext Render(NativeChartSurface surface)
    { var context = new DrawingContext(); surface.FakeRender(context); return context; }
    private static bool SameView(NativeViewport a, NativeViewport b)
    { return a.XMin == b.XMin && a.XMax == b.XMax && a.YMin == b.YMin && a.YMax == b.YMax; }

    private static void DisplayUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button show = FindButton(all, "Display options: SHOW"), axis = FindButton(all, "Y axis: LEFT");
        Button less = FindButton(all, "Gutter −"), more = FindButton(all, "Gutter +");
        Button mode = FindButton(all, "Analog: LINE"), palette = FindButton(all, "Palette: COOL");
        Button grid = FindButton(all, "Grid: ON"), border = FindButton(all, "Border: ON");
        Button marks = FindButton(all, "TEST marks: OFF"), time = FindButton(all, "A/B time: OFF");
        Button analog = FindButton(all, "Analog clean"), gap = FindButton(all, "Analog gap + peak");
        Button pair = FindButton(all, "Analog A+B"), digital = FindButton(all, "Digital clean");
        Button dense = FindButton(all, "Dense 64k TEST"), fit = FindButton(all, "Fit view"), zoom = FindButton(all, "Zoom in +");
        Check(show != null && axis != null && less != null && more != null && mode != null && palette != null
            && grid != null && border != null && marks != null && time != null, "display settings and TEST annotation buttons are reachable");
        if (show == null || axis == null || less == null || more == null || mode == null || palette == null
            || grid == null || border == null || marks == null || time == null || analog == null || gap == null
            || pair == null || digital == null || dense == null || fit == null || zoom == null) return;
        WrapPanel options = all.Find(e => e is WrapPanel && ((WrapPanel)e).Children.Contains(axis)) as WrapPanel;
        Check(options != null && options.Visibility == Visibility.Collapsed, "display settings are collapsed by default");
        show.FakeClick();
        Check(options.Visibility == Visibility.Visible && show.Content.ToString().Contains("HIDE"), "display settings expand on request");
        show.FakeClick();
        Check(options.Visibility == Visibility.Collapsed && show.Content.ToString().Contains("SHOW"), "display settings collapse again");
        show.FakeClick();
        surface.FakeResize(900, 480); analog.FakeClick();
        var before = surface.Viewport; var ctx = Render(surface); var leftPlot = PlotRecord(ctx).Rect;
        surface.FakeMove(Move(leftPlot.Left + leftPlot.Width * .25, 200, MouseButtonState.Released));
        surface.FakeDown(Down(leftPlot.Left + leftPlot.Width * .25, 200));
        axis.FakeClick(); ctx = Render(surface); var rightPlot = PlotRecord(ctx).Rect;
        double x;
        var yTitle = ctx.TextRecords.Find(r => r.Text == "Y (a.u.)");
        Check(surface.ValueAxisOnRight && axis.Content.ToString().Contains("RIGHT") && SameView(before, surface.Viewport)
            && !surface.IsMouseCaptured && !surface.TryGetPointerTime(out x), "axis switch preserves view but cancels stale capture and pointer");
        Check(rightPlot.Left < leftPlot.Left && rightPlot.Right < leftPlot.Right && yTitle != null
            && yTitle.Point.X > rightPlot.Right && yTitle.Point.X + yTitle.Width <= 900,
            "analog arbitrary-unit title and ticks are on the right of plot");
        Check(ctx.TextRecords.Exists(r => r.Text == "0 s") && ctx.TextRecords.Exists(r => r.Text == "1 s"),
            "time axis shows explicit standard second units");
        var timeCacheField = typeof(NativeChartSurface).GetField("_cachedTimeTicks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var yCacheField = typeof(NativeChartSurface).GetField("_cachedYTicks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        object cachedTime = timeCacheField.GetValue(surface), cachedY = yCacheField.GetValue(surface);
        surface.FakeMove(Move(rightPlot.Left + rightPlot.Width * .25, 200, MouseButtonState.Released));
        ctx = Render(surface);
        Check(ReferenceEquals(cachedTime, timeCacheField.GetValue(surface)) && ReferenceEquals(cachedY, yCacheField.GetValue(surface)),
            "unchanged view reuses time and Y tick models during pointer redraw");
        zoom.FakeClick(); ctx = Render(surface);
        Check(!ReferenceEquals(cachedTime, timeCacheField.GetValue(surface)) && ReferenceEquals(cachedY, yCacheField.GetValue(surface)),
            "X zoom invalidates only time ticks, not unchanged Y tick model");
        fit.FakeClick();
        surface.FakeMove(Move(rightPlot.Left + rightPlot.Width * .25, 200, MouseButtonState.Released));
        Check(surface.TryGetPointerTime(out x) && Near(x, .25), "right-axis layout shares pointer hit-test rectangle");
        double width = rightPlot.Width;
        more.FakeClick(); more.FakeClick(); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect;
        Check(surface.AxisGutterExtra == 20 && Near(rightPlot.Width, width - 20) && SameView(before, surface.Viewport)
            && !surface.TryGetPointerTime(out x), "gutter control changes only layout and clears stale pointer");
        for (int i = 0; i < 20; i++) more.FakeClick();
        Check(surface.AxisGutterExtra == 120, "gutter extra is capped at 120 WPF DIPs");
        surface.FakeResize(100, 480); ctx = Render(surface);
        Check(PlotRecord(ctx) == null && !ctx.NonFinitePoint, "oversized gutter suppresses an unusable narrow plot safely");
        surface.FakeResize(900, 480);
        for (int i = 0; i < 20; i++) less.FakeClick();
        Check(surface.AxisGutterExtra == 0, "gutter extra is clamped at zero");

        ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect; before = surface.Viewport;
        surface.FakeDown(Down(rightPlot.Left + rightPlot.Width * .5, 229));
        surface.FakeMove(Move(rightPlot.Left + rightPlot.Width * .6, 229 + 43.8, MouseButtonState.Pressed));
        surface.FakeUp(Up(rightPlot.Left + rightPlot.Width * .6, 229 + 43.8));
        Check(Near(surface.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(surface.Viewport.YMin, before.YMin + .1 * before.YSpan), "left X/Y pan works with the Y axis on the right");
        fit.FakeClick(); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect; before = surface.Viewport;
        double center = rightPlot.Left + rightPlot.Width * .5;
        surface.FakeRightDown(RightDown(center, 229)); surface.FakeMove(RightMove(center + 120, 109));
        surface.FakeRightUp(RightUp(center + 120, 109));
        Check(Near(surface.Viewport.XSpan, before.XSpan * Math.Exp(-.5))
            && Near(surface.Viewport.YSpan, before.YSpan * Math.Exp(-.5)), "right/up X/Y zoom still works after right-axis relayout");
        fit.FakeClick();

        mode.FakeClick(); ctx = Render(surface);
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.Points && ctx.CyanLines == 0
            && ctx.EllipseRecords.Count == 1025 && surface.DisplayPointCount == 1025
            && state.Text.Contains("1025 original sample points"), "POINTS mode renders original samples without lines");
        gap.FakeClick(); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect;
        bool noNanPoints = true;
        double gap0 = rightPlot.Left + rightPlot.Width * 460.0 / 1024, gap1 = rightPlot.Left + rightPlot.Width * 500.0 / 1024;
        foreach (EllipseRecord dot in ctx.EllipseRecords) if (dot.Center.X >= gap0 - 1e-8 && dot.Center.X <= gap1 + 1e-8) noNanPoints = false;
        double peakX = rightPlot.Left + rightPlot.Width * 274.0 / 1024;
        double seamX = rightPlot.Left + rightPlot.Width * 750.0 / 1024;
        Check(ctx.EllipseRecords.Count == 984 && noNanPoints
            && ctx.EllipseRecords.Exists(d => Near(d.Center.X, peakX)) && ctx.EllipseRecords.Exists(d => Near(d.Center.X, seamX)),
            "point display preserves the real peak and seam sample, omits every NaN gap sample");
        mode.FakeClick(); ctx = Render(surface);
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.LineAndPoints && ctx.CyanLines > 900
            && ctx.EllipseRecords.Count == 984 && state.Text.Contains("segments + 984 original sample points"),
            "LINE + POINTS draws both original data representations");
        pair.FakeClick(); before = surface.Viewport;
        Check(surface.DisplayPointCount == 2050 && surface.SetVisibleMask(2) && surface.DisplayPointCount == 1025
            && SameView(before, surface.Viewport), "point layers retain series identity and obey visibility without moving the view");
        ctx = Render(surface);
        Check(ctx.EllipseRecords.Count == 1025 && ctx.EllipseRecords.TrueForAll(d => d.Color.R == 0xB7 && d.Color.G == 0xE8),
            "hidden A points do not leak into visible B layer");
        digital.FakeClick(); ctx = Render(surface);
        Check(!axis.IsEnabled && !mode.IsEnabled && ctx.EllipseRecords.Count == 0 && ctx.AmberLines > 0
            && surface.DisplayPointCount == 0, "digital remains timestamped steps, not analog sample points");
        dense.FakeClick(); ctx = Render(surface);
        Check(!surface.IsDenseDetail && ctx.EllipseRecords.Count == 0 && state.Text.Contains("RANGE BINS"),
            "dense range bins never pretend to be exact sample points");
        int binsBefore = surface.DenseBinCount; before = surface.Viewport;
        more.FakeClick();
        Check(surface.DenseBinCount == binsBefore - 5 && SameView(before, surface.Viewport),
            "dense bins rebuild when gutter changes the plot width without changing the view");
        less.FakeClick();
        Check(surface.DenseBinCount == binsBefore, "restoring dense gutter restores bucket count");
        for (int i = 0; i < 6; i++) zoom.FakeClick(); ctx = Render(surface);
        Check(surface.IsDenseDetail && ctx.CyanLines > 900 && ctx.EllipseRecords.Count == surface.DisplayPointCount
            && ctx.EllipseRecords.Count > 900 && state.Text.Contains("original sample points"),
            "dense DETAIL draws both original segments and original finite points");
        mode.FakeClick(); mode.FakeClick(); // LINE + POINTS -> LINE -> POINTS
        surface.SetDenseAnalog(new NativeDenseAnalog(new[] { 0.0, 1.0, 2.0 },
            new[] { double.NaN, 1.0, double.NaN }, null), 0, 2);
        ctx = Render(surface);
        Check(surface.IsDenseDetail && ctx.EllipseRecords.Count == 1 && ctx.CyanLines == 0,
            "isolated dense sample is a genuine point, with no invented joining segment");
        mode.FakeClick(); mode.FakeClick(); // POINTS -> LINE + POINTS -> LINE
        analog.FakeClick(); ctx = Render(surface);
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.Line && ctx.EllipseRecords.Count == 0 && ctx.CyanLines == 1024,
            "returning to LINE discards point geometry without changing original trace");

        before = surface.Viewport; palette.FakeClick(); ctx = Render(surface);
        var warm = ctx.Lines.Find(l => l.Color.R == 0xF4 && l.Color.G == 0xA2);
        var legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text == "● A") as TextBlock;
        var legendBrush = legend == null ? null : legend.Foreground as SolidColorBrush;
        Check(surface.PaletteName == "WARM" && warm != null && legendBrush != null
            && legendBrush.Color.R == 0xF4 && legendBrush.Color.G == 0xA2 && SameView(before, surface.Viewport),
            "warm palette updates trace and legend together without changing view");
        palette.FakeClick(); ctx = Render(surface);
        var phosphor = ctx.Lines.Find(l => l.Color.R == 0x6E && l.Color.G == 0xF4);
        Check(surface.PaletteName == "PHOSPHOR" && phosphor != null && Near(phosphor.Thickness, 2.0)
            && ctx.Lines.FindAll(l => l.Color.R == 0x6E && l.Color.G == 0xF4).Count == 1024,
            "phosphor style is one thicker coloured stroke per segment, not persistence");
        palette.FakeClick();
        Check(surface.PaletteName == "COOL", "palette cycles back to original series colours");
        ctx = Render(surface); int originalGrid = ctx.Lines.FindAll(l => l.Color.R == 0x2D && l.Color.G == 0x3B).Count;
        grid.FakeClick(); ctx = Render(surface);
        Check(originalGrid > 0 && !surface.ShowGrid && ctx.Lines.FindAll(l => l.Color.R == 0x2D && l.Color.G == 0x3B).Count == 0
            && ctx.CyanLines == 1024 && SameView(before, surface.Viewport), "grid toggle changes no data or viewport");
        border.FakeClick(); ctx = Render(surface);
        Check(!surface.ShowBorder && !PlotRecord(ctx).HasPen && ctx.CyanLines == 1024, "border can be hidden independently of trace");
        border.FakeClick(); grid.FakeClick();
        Check(surface.ShowBorder && surface.ShowGrid, "grid and border can both be restored");

        time.FakeClick(); double a = surface.CursorA, b = surface.CursorB;
        marks.FakeClick(); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect;
        Check(surface.AnnotationCount == 3 && ctx.Texts.Contains("TEST marker") && ctx.Texts.Contains("TEST region")
            && ctx.Texts.Contains("TEST guide") && surface.TimeCursorsVisible && Near(a, surface.CursorA) && Near(b, surface.CursorB),
            "test marker, region and guide render without replacing editable cursors");
        var annotationLines = ctx.Lines.FindAll(l => l.Dashed && l.Color.R == 0xF1 && l.Color.G == 0xD3);
        Check(annotationLines.Count == 4 && Near(annotationLines[0].Start.X, rightPlot.Left + rightPlot.Width * .25),
            "test annotation geometry uses caller-supplied data coordinates");
        zoom.FakeClick(); ctx = Render(surface);
        Check(surface.AnnotationCount == 3 && surface.TimeCursorsVisible && Near(a, surface.CursorA)
            && ctx.Texts.Contains("TEST marker"), "zoom clips annotations while retaining cursor and annotation coordinates");
        marks.FakeClick(); ctx = Render(surface);
        Check(surface.AnnotationCount == 0 && surface.TimeCursorsVisible && Near(a, surface.CursorA)
            && ctx.Texts.Contains("A") && !ctx.Texts.Contains("TEST marker"), "clearing annotations leaves cursor family untouched");
        fit.FakeClick(); time.FakeClick();
        var crowded = new NativeAnnotation[10];
        for (int i = 0; i < crowded.Length; i++) crowded[i] = NativeAnnotation.Marker(.5, "cluster" + i);
        surface.SetAnnotations(new NativeAnnotationSet(crowded)); ctx = Render(surface);
        var clusterLabels = ctx.TextRecords.FindAll(r => r.Text.StartsWith("cluster", StringComparison.Ordinal));
        bool separate = clusterLabels.Count == 4;
        for (int i = 0; i < clusterLabels.Count; i++) for (int j = i + 1; j < clusterLabels.Count; j++)
            separate &= clusterLabels[i].Point.Y + clusterLabels[i].Height <= clusterLabels[j].Point.Y
                || clusterLabels[j].Point.Y + clusterLabels[j].Height <= clusterLabels[i].Point.Y;
        Check(separate && ctx.Lines.FindAll(l => l.Dashed && l.Color.R == 0xF1 && l.Color.G == 0xD3).Count == 10
            && state.Text.Contains("crowded labels may be omitted"),
            "crowded annotation labels do not overlap, all lines remain, and omission is disclosed");
        digital.FakeClick(); ctx = Render(surface);
        Check(surface.AnnotationCount == 0 && !ctx.Texts.Contains("TEST marker") && marks.Content.ToString().Contains("OFF"),
            "switching records clears stale test annotations and button state");
        marks.FakeClick(); ctx = Render(surface);
        Check(surface.AnnotationCount == 2 && !ctx.Texts.Contains("TEST guide") && ctx.Texts.Contains("TEST region"),
            "digital annotation demo has time coordinates only, never a fictitious voltage guide");
        dense.FakeClick(); marks.FakeClick(); ctx = Render(surface);
        int regionIndex = ctx.RectangleRecords.FindIndex(r => r.Color.R == 0x29 && r.Color.G == 0x2B);
        int gapIndex = ctx.RectangleRecords.FindIndex(r => r.Color.R == 0x43 && r.Color.G == 0x25);
        Check(regionIndex >= 0 && gapIndex > regionIndex, "dense gap warning bands draw above test region shading");
        analog.FakeClick();

        var microTrace = new NativeTrace(new[] { 0.0, .0001 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog);
        surface.SetTrace(microTrace, -1, 1); ctx = Render(surface);
        Check(ctx.Texts.Exists(text => text.EndsWith(" µs", StringComparison.Ordinal)), "microsecond span uses µs time labels");
        var nanoTrace = new NativeTrace(new[] { 0.0, .0000001 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog);
        surface.SetTrace(nanoTrace, -1, 1); ctx = Render(surface);
        Check(ctx.Texts.Exists(text => text.EndsWith(" ns", StringComparison.Ordinal)), "nanosecond span uses ns time labels");
        surface.SetTrace(nanoTrace, -1, 2); ctx = Render(surface);
        Check(ctx.Texts.Contains("2"), "changing only Y maximum invalidates cached value ticks");
        var largeOffset = new NativeTrace(new[] { 1e9 - 1e-6, 1e9 }, new[] { 1e9 - 1e-6, 1e9 }, null, NativeTraceMode.Analog);
        surface.SetTrace(largeOffset, 1e9 - 1e-6, 1e9); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect;
        var rightLabels = ctx.TextRecords.FindAll(r => r.Point.X > rightPlot.Right && r.Point.Y < rightPlot.Bottom);
        bool labelsFit = rightLabels.Count >= 2;
        foreach (TextRecord label in rightLabels) labelsFit &= label.Point.X + label.Width <= 900;
        Check(labelsFit && rightLabels[0].Text != rightLabels[rightLabels.Count - 1].Text,
            "right gutter expands to keep distinct large-offset Y tick labels inside the surface");
        double last = 1e9, first = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(last) - 7);
        var ulpTrace = new NativeTrace(new[] { first, last }, new[] { first, last }, null, NativeTraceMode.Analog);
        surface.SetTrace(ulpTrace, first, last); ctx = Render(surface); rightPlot = PlotRecord(ctx).Rect;
        NativeAxisTicks ulpTicks = NativeAxisTicks.Create(first, last);
        var yTickLines = ctx.Lines.FindAll(l => l.Color.R == 0x54 && l.Color.G == 0x67
            && Near(l.Start.X, rightPlot.Right) && Near(l.End.X, rightPlot.Right + 3) && Near(l.Start.Y, l.End.Y));
        bool trueYPositions = yTickLines.Count >= 2;
        foreach (LineRecord line in yTickLines)
        {
            bool atValue = false;
            for (int i = 0; i < ulpTicks.Count; i++)
                atValue |= Near(line.Start.Y, rightPlot.Bottom - (ulpTicks.ValueAt(i) - first) / (last - first) * rightPlot.Height);
            trueYPositions &= atValue;
        }
        var xTickLines = ctx.Lines.FindAll(l => l.Color.R == 0x54 && l.Color.G == 0x67
            && Near(l.Start.Y, rightPlot.Bottom) && Near(l.End.Y, rightPlot.Bottom + 3) && Near(l.Start.X, l.End.X));
        bool trueXPositions = xTickLines.Count >= 2;
        foreach (LineRecord line in xTickLines)
        {
            bool atValue = false;
            for (int i = 0; i < ulpTicks.Count; i++)
                atValue |= Near(line.Start.X, rightPlot.Left + (ulpTicks.ValueAt(i) - first) / (last - first) * rightPlot.Width);
            trueXPositions &= atValue;
        }
        Check(trueXPositions && trueYPositions, "tick marks on both axes align with actual seven-ULP representable values");
        analog.FakeClick(); axis.FakeClick(); show.FakeClick();
    }
}
