// Actual XY chart wiring and drawing commands exercised with fake WPF only.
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
    private static void XyUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state, TextBlock pointer)
    {
        Button xy = FindButton(all, "XY gaps TEST"), analog = FindButton(all, "Analog clean");
        Button mode = FindButton(all, "Analog: LINE"), fit = FindButton(all, "Fit view");
        Button time = FindButton(all, "A/B time: OFF"), value = FindButton(all, "C/D value: OFF");
        Button marks = FindButton(all, "TEST marks: OFF");
        Check(xy != null && analog != null && mode != null && fit != null && time != null && value != null && marks != null,
            "XY fixture and existing display controls are reachable");
        if (xy == null || analog == null || mode == null || fit == null || time == null || value == null || marks == null) return;
        surface.FakeResize(900, 480);
        var old = Render(surface); Rect oldPlot = PlotRecord(old).Rect;
        surface.FakeMove(Move(oldPlot.Left + oldPlot.Width * .25, 200, MouseButtonState.Released));
        surface.FakeDown(Down(oldPlot.Left + oldPlot.Width * .25, 200));
        xy.FakeClick(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        var expected = NativeXyProjection.Build(ChartLabSamples.XyWithGaps(), surface.Viewport);
        double x, y;
        Check(surface.IsXy && surface.SeriesCount == 1 && surface.IsFullView && !surface.IsMouseCaptured
            && !surface.TryGetPointer(out x, out y) && state.Text.Contains("XY TEST") && state.Text.Contains("(a.u.)"),
            "XY switch atomically clears stale gesture and pointer, publishes synthetic arbitrary-unit data");
        Check(ctx.CyanLines == expected.SegmentCount && expected.SegmentCount == 971 && ctx.EllipseRecords.Count == 0
            && ctx.Texts.Contains("X (a.u.)") && ctx.Texts.Contains("Y (a.u.)") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "XY renders only actual adjacent pairs around explicit gap and seam with non-time axes");
        Check(!time.IsEnabled && !value.IsEnabled && !marks.IsEnabled && !surface.TimeCursorsVisible,
            "time cursor and time annotation controls are disabled for XY");
        bool rejected = false;
        try { surface.SetAnnotations(new NativeAnnotationSet(new[] { NativeAnnotation.Marker(0, "time") })); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && surface.AnnotationCount == 0, "a time annotation cannot silently become an XY coordinate");
        surface.FakeMove(Move(plot.Left + .25 * plot.Width, plot.Top + .25 * plot.Height, MouseButtonState.Released));
        Check(surface.TryGetPointer(out x, out y) && Near(x, -.55) && Near(y, .55)
            && !surface.TryGetPointerTime(out x) && pointer.Text.Contains("Pointer XY:")
            && pointer.Text.Contains("a.u.") && pointer.Text.Contains("not a measurement"),
            "XY pointer reports coordinates, never seconds or a sampled measurement");
        var before = surface.Viewport;
        surface.FakeDown(Down(plot.Left + .5 * plot.Width, plot.Top + .5 * plot.Height));
        NativeViewport unsafeFit;
        bool validUnsafeFit = NativeViewport.TryCreate(0, 1e-9, 0, 1e-9, out unsafeFit), refused = false;
        var unsafeTrace = new NativeXyTrace(new[] { -1e9, 1e9 }, new[] { -1e9, 1e9 }, null);
        try { surface.SetXyTrace(unsafeTrace, unsafeFit); } catch (ArgumentException) { refused = true; }
        Check(validUnsafeFit && refused && surface.IsXy && surface.IsMouseCaptured
            && surface.Viewport.XMin == before.XMin && surface.Viewport.XMax == before.XMax
            && surface.DisplaySegmentCount == 971 && surface.TryGetPointer(out x, out y),
            "unsafe replacement preserves previous XY data, geometry, pointer, view and capture atomically");
        surface.FakeMove(Move(plot.Left + .6 * plot.Width, plot.Top + .6 * plot.Height, MouseButtonState.Pressed));
        surface.FakeUp(Up(plot.Left + .6 * plot.Width, plot.Top + .6 * plot.Height));
        Check(Near(surface.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(surface.Viewport.YMin, before.YMin + .1 * before.YSpan), "XY left drag retains X/Y pan behavior");
        fit.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect; before = surface.Viewport;
        double cx = plot.Left + .5 * plot.Width, cy = plot.Top + .5 * plot.Height;
        surface.FakeRightDown(RightDown(cx, cy)); surface.FakeMove(RightMove(cx + 120, cy - 120));
        surface.FakeRightUp(RightUp(cx + 120, cy - 120));
        Check(Near(surface.Viewport.XSpan, before.XSpan * Math.Exp(-.5))
            && Near(surface.Viewport.YSpan, before.YSpan * Math.Exp(-.5)), "XY right drag zooms both axes independently");
        fit.FakeClick(); mode.FakeClick(); ctx = Render(surface);
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.Points && ctx.CyanLines == 0
            && ctx.EllipseRecords.Count == 974 && surface.DisplayPointCount == 974,
            "XY POINTS renders only finite actual index-paired samples");
        mode.FakeClick(); ctx = Render(surface);
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.LineAndPoints && ctx.CyanLines == 971
            && ctx.EllipseRecords.Count == 974, "XY LINE + POINTS retains original pairs and disconnected segments");
        mode.FakeClick(); analog.FakeClick(); ctx = Render(surface);
        Check(!surface.IsXy && surface.IsFullView && time.IsEnabled && value.IsEnabled && marks.IsEnabled
            && ctx.CyanLines == 1024 && ctx.Texts.Contains("0 s") && !ctx.Texts.Contains("X (a.u.)"),
            "return to time-domain trace restores seconds, controls and previous rendering");
    }
}
