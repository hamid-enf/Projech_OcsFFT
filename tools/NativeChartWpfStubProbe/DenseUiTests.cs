// Actual surface/window code driven through fake WPF; no real WPF rendering.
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
    private static void DenseUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state, TextBlock pointer)
    {
        Button dense = FindButton(all, "Dense 64k TEST");
        Button zoom = FindButton(all, "Zoom in +");
        Button fit = FindButton(all, "Fit view");
        Button pair = FindButton(all, "Analog A+B");
        Button analog = FindButton(all, "Analog clean");
        Check(dense != null && zoom != null && fit != null && pair != null, "dense fixture has an explicit reachable button");
        if (dense == null || zoom == null || fit == null || pair == null || analog == null) return;
        surface.FakeResize(900, 480);
        analog.FakeClick();
        surface.FakeMove(Move(469, 229, MouseButtonState.Released));
        surface.FakeDown(Down(469, 229));
        bool observed = false, consistent = false;
        EventHandler callback = delegate
        {
            double x;
            observed = true;
            consistent = surface.IsDense && !surface.IsDenseDetail && surface.SeriesCount == 1 && surface.VisibleMask == 1
                && !surface.TryGetPointerTime(out x) && state.Text.Contains("RANGE BINS");
        };
        surface.PointerChanged += callback;
        dense.FakeClick();
        surface.PointerChanged -= callback;
        Check(observed && consistent && !surface.IsMouseCaptured && surface.IsFullView,
            "dense switch cancels capture and pointer callback sees complete new state");
        Check(state.Text.Contains("Dense TEST: intentional peaks") && state.Text.Contains("65536 samples")
            && state.Text.Contains("RANGE BINS") && state.Text.Contains("total bins")
            && state.Text.Contains("gap bins") && state.Text.Contains("finite samples masked"),
            "dense status distinguishes aggregate display and withheld finite samples");
        TextBlock legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.Contains("sample min/max per time bucket")) as TextBlock;
        Check(legend != null && legend.Text.Contains("not a waveform or measurement")
            && legend.Text.Contains("may hide samples"), "dense legend explains conservative, non-measurement display");
        bool legendInVerticalPanel = all.Exists(element =>
        {
            var panel = element as StackPanel;
            if (panel == null || !panel.Children.Contains(legend)) return false;
            return panel.Children.Exists(child =>
            {
                var keys = child as WrapPanel;
                return keys != null && keys.Children.Exists(key => key is TextBlock && ((TextBlock)key).Text == "● A");
            });
        });
        Check(legend != null && legend.TextWrapping == TextWrapping.Wrap && legendInVerticalPanel,
            "legend description is separate from horizontal keys and requests wrapping");
        var ctx = new DrawingContext(); surface.FakeRender(ctx);
        var bands = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x43 && r.Color.G == 0x25);
        var ranges = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5);
        bool separated = bands.Count >= 2 && ranges.Count == surface.DisplaySegmentCount;
        foreach (RectangleRecord range in ranges)
            foreach (RectangleRecord band in bands)
                if (range.Rect.Left < band.Rect.Right && range.Rect.Right > band.Rect.Left) separated = false;
        Check(separated && ctx.CyanLines == 0 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "range glyphs never cross a conservative gap band or form an invented line");
        double peakBin = Math.Floor((20000 / 65535.0) * surface.DenseBinCount);
        double peakGlyph = 50 + (peakBin + .5) * (838.0 / surface.DenseBinCount);
        Check(ranges.Exists(r => r.Rect.Left <= peakGlyph && r.Rect.Right >= peakGlyph && r.Rect.Height > 100),
            "actual single-sample peak creates a visible range glyph in its bucket");
        NativeViewport before = surface.Viewport; int count = surface.DisplaySegmentCount;
        bool refused = false;
        try { surface.SetDenseAnalog(ChartLabSamples.DenseAnalogWithArtifacts(), 0, 0); }
        catch (ArgumentException) { refused = true; }
        Check(refused && surface.IsDense && !surface.IsDenseDetail && surface.DisplaySegmentCount == count
            && Near(surface.Viewport.XMin, before.XMin) && Near(surface.Viewport.XMax, before.XMax),
            "invalid dense fit preserves current data and view atomically");
        surface.FakeMove(Move(469, 229, MouseButtonState.Released));
        double px, py;
        Check(surface.TryGetPointer(out px, out py) && Near(px, .5) && pointer.Text.Contains("not a measurement"),
            "dense pointer remains a viewport position only");
        for (int i = 0; i < 6; i++) zoom.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(surface.IsDenseDetail && state.Text.Contains("DETAIL:") && state.Text.Contains("original sample segments")
            && legend.Text.Contains("DETAIL: adjacent original samples") && legend.Text.Contains("not a measurement")
            && legend.Text.Contains("Isolated samples are not drawn as points")
            && ctx.CyanLines == surface.DisplaySegmentCount && ctx.CyanLines > 900 && ctx.ClipDepth == 0,
            "zoom switches from buckets to actual adjacent segments with matching legend");
        fit.FakeClick();
        Check(surface.IsFullView && !surface.IsDenseDetail && state.Text.Contains("RANGE BINS")
            && legend.Text.Contains("sample min/max per time bucket"),
            "fit returns from detail to full-range buckets and legend");
        int originalBins = surface.DenseBinCount;
        surface.FakeResize(600, 480);
        Check(surface.DenseBinCount < originalBins && surface.DenseBinCount == 269 && surface.IsFullView
            && !surface.TryGetPointerTime(out px), "resize rebuilds bounded bins and clears pointer");
        surface.FakeResize(900, 480);
        Check(surface.DenseBinCount == originalBins && surface.IsFullView, "restoring size restores bin count without changing view");
        var wheel = new MouseWheelEventArgs { Delta = 120, Position = new Point(469, 229) };
        surface.FakeWheel(wheel);
        Check(wheel.Handled && Near(surface.Viewport.XMin, .1) && Near(surface.Viewport.XMax, .9),
            "dense wheel zoom uses its pointer anchor");
        before = surface.Viewport;
        surface.FakeDown(Down(469, 229));
        surface.FakeMove(Move(389, 229, MouseButtonState.Pressed));
        surface.FakeUp(Up(389, 229));
        Check(!surface.IsMouseCaptured && surface.Viewport.XMin > before.XMin && Near(surface.Viewport.XSpan, before.XSpan),
            "dense drag pans without an extra click zoom");
        fit.FakeClick();
        bool repeat = true;
        for (int cycle = 0; cycle < 12; cycle++)
        {
            for (int i = 0; i < 6; i++) zoom.FakeClick();
            repeat &= surface.IsDenseDetail && state.Text.Contains("DETAIL:");
            fit.FakeClick();
            repeat &= surface.IsFullView && !surface.IsDenseDetail && surface.DenseBinCount == originalBins;
        }
        Check(repeat, "12 synthetic dense detail-fit cycles preserve mode and view");
        var unsafeRecord = new NativeDenseAnalog(new[] { -1e9, 1e9 }, new[] { -1e9, 1e9 }, null);
        surface.SetDenseAnalog(unsafeRecord, -1e-9, 1e-9);
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(surface.DenseDetailUnavailable && !surface.IsDenseDetail && state.Text.Contains("detail unavailable: numeric safety")
            && legend.Text.Contains("detail was refused for numeric safety") && ctx.CyanLines == 0,
            "unsafe sparse projection warns and never publishes a false line");
        pair.FakeClick();
        Check(!surface.IsDense && surface.SeriesCount == 2 && surface.VisibleMask == 3 && state.Text.Contains("Analog PAIR"),
            "switching from dense preserves existing multi-series mode");

        // Axis labels are tested with deterministic fake font metrics only.
        surface.FakeResize(300, 480);
        var longTime = new NativeTrace(new[] { 1e9 - 1e-6, 1e9 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog);
        surface.SetTrace(longTime, -1, 1);
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        var narrowLabels = ctx.TextRecords.FindAll(t => Near(t.Point.Y, 453));
        bool narrowSafe = state.Text.Contains("X ");
        for (int i = 0; i < narrowLabels.Count; i++)
        {
            narrowSafe &= narrowLabels[i].Point.X >= 50 && narrowLabels[i].Point.X + narrowLabels[i].Width <= 288.001;
            if (i > 0) narrowSafe &= narrowLabels[i].Point.X >= narrowLabels[i - 1].Point.X + narrowLabels[i - 1].Width + 3.999;
        }
        Check(narrowSafe, "very narrow long-unit labels never overlap; status retains the time range");
        surface.FakeResize(360, 480);
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        var timeLabels = ctx.TextRecords.FindAll(t => Near(t.Point.Y, 453));
        bool noOverlap = timeLabels.Count >= 2 && timeLabels.Count <= 3;
        for (int i = 0; i < timeLabels.Count; i++)
        {
            noOverlap &= timeLabels[i].Point.X >= 50 && timeLabels[i].Point.X + timeLabels[i].Width <= 348.001;
            if (i > 0) noOverlap &= timeLabels[i].Point.X >= timeLabels[i - 1].Point.X + timeLabels[i - 1].Width + 3.999;
        }
        Check(noOverlap && timeLabels[0].Text != timeLabels[timeLabels.Count - 1].Text,
            "long time labels keep distinct endpoints without overlap in narrow fake layout");
        int axisTicks = ctx.Lines.FindAll(l => l.Color.R == 0x54 && l.Color.G == 0x67
            && Near(l.Start.Y, 448) && Near(l.End.Y, 451) && Near(l.Start.X, l.End.X)).Count;
        Check(axisTicks == timeLabels.Count, "each visible time label has an aligned tick mark");
        surface.FakeResize(900, 480);
        var longY = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 1e9 - 1e-6, 1e9 }, null, NativeTraceMode.Analog);
        surface.SetTrace(longY, 1e9 - 1e-6, 1e9);
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Rect labelPlot = PlotRecord(ctx).Rect;
        int leftLabels = 0; bool labelsFit = true;
        foreach (TextRecord label in ctx.TextRecords)
            if (label.Point.X < labelPlot.Left && label.Point.Y < labelPlot.Bottom)
            { leftLabels++; labelsFit &= label.Point.X >= 3 && label.Point.X + label.Width <= labelPlot.Left - 6 + 1e-9; }
        surface.FakeMove(Move(labelPlot.Left + labelPlot.Width * .25, 229, MouseButtonState.Released));
        Check(labelPlot.Left > 50 && leftLabels >= 2 && labelsFit && surface.TryGetPointerTime(out px) && Near(px, .25),
            "long Y labels enlarge the gutter and hit testing uses that same gutter");
        analog.FakeClick();
        surface.FakeResize(900, 480);
    }
}
