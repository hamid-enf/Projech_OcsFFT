// Actual Lab handlers and drawing commands, with fake WPF, no real WPF layout.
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
    private static void FrequencyUiTests()
    {
        var lab = new NativeChartLabWindow();
        var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var surface = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var spectrum = FindButton(all, "Spectrum TEST"); var analog = FindButton(all, "Analog clean");
        Check(surface != null && spectrum != null && analog != null, "spectrum synthetic fixture is reachable");
        if (surface == null || spectrum == null || analog == null) return;
        surface.FakeResize(900, 480);
        spectrum.FakeClick();
        DrawingContext ctx = Render(surface);
        Check(surface.IsSpectrum && Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 24000)
            && Near(surface.Viewport.YMin, -120) && Near(surface.Viewport.YMax, 0), "spectrum fixture opens Hz/dB view");
        Check(ctx.Texts.Contains("0 kHz") && ctx.Texts.Contains("24 kHz") && ctx.Texts.Contains("Level (dB)")
            && !ctx.Texts.Contains("Y (a.u.)") && ctx.CyanLines > 0 && !ctx.NonFinitePoint,
            "frequency and dB labels accompany actual synthetic trace");
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("not FFT output"))
            && all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("not an FFT")),
            "synthetic spectrum is not represented as FFT or measurement");
        var frequencyCursor = FindButton(all, "A/B frequency: OFF");
        Check(frequencyCursor != null, "frequency cursor button is correctly named");
        if (frequencyCursor != null)
        {
            frequencyCursor.FakeClick();
            Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("|Δf|")
                && ((TextBlock)x).Text.Contains(" Hz") && !((TextBlock)x).Text.Contains("|Δt|")),
                "frequency cursors show delta f in Hz, not time");
            frequencyCursor.FakeClick();
        }
        var plot = PlotRecord(ctx).Rect;
        surface.FakeMove(Move(plot.Left + plot.Width * .25, plot.Top + plot.Height * .5, MouseButtonState.Released));
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text) && ((TextBlock)x).Text.Contains("frequency 6000 Hz")
            && ((TextBlock)x).Text.Contains("dB") && ((TextBlock)x).Text.Contains("not a measurement")),
            "spectrum pointer reports Hz and dB position only");
        NativeViewport before = surface.Viewport; int count = surface.DisplaySegmentCount;
        bool refused = false;
        try { surface.SetSpectrum(new NativeTrace(new[] { -1.0, 1.0 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog), -120, 0); }
        catch (ArgumentException) { refused = true; }
        Check(refused && surface.IsSpectrum && SameView(before, surface.Viewport) && count == surface.DisplaySegmentCount,
            "invalid spectrum preserves prior domain, viewport and geometry");
        Button zoom = FindButton(all, "Zoom in +"); zoom.FakeClick();
        Check(surface.IsSpectrum && Near(surface.Viewport.XSpan, 12000), "spectrum shares existing X navigation");
        FindButton(all, "Dense 64k TEST").FakeClick(); ctx = Render(surface);
        Check(!surface.IsSpectrum && surface.IsDense && ctx.Texts.Contains("Y (a.u.)") && ctx.Texts.Contains("1 s"),
            "switching to independent dense input clears spectrum domain");
        spectrum.FakeClick(); analog.FakeClick(); ctx = Render(surface);
        Check(!surface.IsSpectrum && ctx.Texts.Contains("Y (a.u.)") && ctx.Texts.Contains("1 s")
            && FindButton(all, "A/B time: OFF") != null, "switching to analog restores time and arbitrary Y labels");
    }
    private static void SpectrumBinInspectionUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "FFT Hann TEST"); var max = FindButton(all, "Spectrum max known");
        var prev = FindButton(all, "Bin prev"); var next = FindButton(all, "Bin next");
        Check(chart != null && load != null && max != null && prev != null && next != null && !max.IsEnabled,
            "spectrum bin controls are disabled outside spectrum snapshots");
        if (chart == null || load == null || max == null || prev == null || next == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); max.FakeClick();
        int index; double hz, db; var trace = ChartLabAnalysis.CalculatedSpectrumFixture(Enf.OcsFFT.Core.Fft.WindowKind.Hann);
        var ctx = Render(chart); var plot = PlotRecord(ctx).Rect; var view = chart.Viewport;
        double x = plot.Left + (trace.XAt(32) - view.XMin) / view.XSpan * plot.Width;
        double y = plot.Bottom - (trace.YAt(32) - view.YMin) / view.YSpan * plot.Height;
        Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 32 && hz == 1500 && db == trace.YAt(32)
            && ctx.EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE && Near(v.Center.X, x) && Near(v.Center.Y, y))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Spectrum bin #32 / 513") && ((TextBlock)e).Text.Contains("unknown bins may be higher")),
            "maximum-known action marks the exact original computed bin and discloses unknowns");
        next.FakeClick(); Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 33 && hz == trace.XAt(33)
            && chart.Viewport.XMin == view.XMin && chart.Viewport.XMax == view.XMax,
            "next moves one original bin without changing view or interpolating");
        prev.FakeClick(); var bars = FindButton(all, "Spectrum bars: OFF"); if (bars != null) bars.FakeClick();
        Check(chart.SpectrumBarsEnabled && chart.TryGetSpectrumBin(out index, out hz, out db) && index == 32
            && Render(chart).EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE),
            "the selected source-bin marker is independent of the display-only bars");
        var sparse = new NativeTrace(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { -10.0, double.NaN, -15.0, 5.0 }, null, NativeTraceMode.Analog);
        chart.SetSpectrum(sparse, -120, 0); max.FakeClick(); ctx = Render(chart);
        Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 3 && db == 5.0
            && !ctx.EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE)
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("no marker in view")),
            "maximum uses the full X range regardless of Y clipping and does not draw an offscreen marker");
        prev.FakeClick(); prev.FakeClick(); ctx = Render(chart);
        Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 1 && hz == 1 && double.IsNaN(db)
            && !ctx.EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE)
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("UNKNOWN GAP")),
            "moving onto an unknown source bin reports UNKNOWN and never paints zero or an interpolated marker");
        next.FakeClick(); Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 2 && db == -15,
            "next crosses an unknown bin only by explicit user navigation");
        chart.SetVisibleMask(0); Check(!max.IsEnabled && !prev.IsEnabled && !next.IsEnabled
            && !chart.TryGetSpectrumBin(out index, out hz, out db), "hidden spectrum cannot expose a selected marker");
        chart.SetVisibleMask(1); chart.SetSpectrum(sparse, -120, 0);
        Check(!chart.TryGetSpectrumBin(out index, out hz, out db) && !prev.IsEnabled && !next.IsEnabled,
            "a new spectrum snapshot clears stale bin identity");
        var missing = new NativeTrace(new[] { 0.0, 1.0 }, new[] { double.NaN, double.NaN }, null, NativeTraceMode.Analog);
        chart.SetSpectrum(missing, -120, 0); max.FakeClick();
        Check(!chart.TryGetSpectrumBin(out index, out hz, out db)
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("No finite source bins") && ((TextBlock)e).Text.Contains("unknown")),
            "all-unknown bins do not fabricate a maximum");
        var partial = new NativeTrace(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { double.NaN, double.NaN, double.NaN, -5.0 }, null, NativeTraceMode.Analog);
        chart.SetSpectrum(partial, -120, 0); chart.ZoomIn(); chart.PanLeft(); chart.PanLeft(); max.FakeClick();
        Check(!chart.TryGetSpectrumBin(out index, out hz, out db) && chart.SpectrumBinMessage.Contains("last searched X view"),
            "a missing-only search describes the view it actually examined");
        for (int n = 0; n < 4; n++) chart.PanRight();
        Check(chart.Viewport.XMax >= 3 && chart.SpectrumBinMessage.Contains("last searched X view")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("Re-run after navigation")),
            "panning cannot present an old missing-only search as the current view");
        max.FakeClick(); Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 3 && db == -5.0,
            "re-running the search finds the newly visible finite source bin");
    }
    private static void SpectrumBinCenterUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var center = FindButton(all, "Bin center"); var max = FindButton(all, "Spectrum max known");
        Check(chart != null && center != null && max != null && !center.IsEnabled,
            "spectrum bin center is disabled until a source bin is selected");
        if (chart == null || center == null || max == null) return;
        chart.FakeResize(900, 480);
        var sparse = new NativeTrace(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { -10.0, double.NaN, -15.0, 5.0 }, null, NativeTraceMode.Analog);
        chart.SetSpectrum(sparse, -120, 0); max.FakeClick(); chart.ZoomIn(); chart.PanLeft();
        var before = chart.Viewport; var plot = PlotRecord(Render(chart)).Rect;
        chart.FakeDown(Down(plot.Left + plot.Width * .4, plot.Top + plot.Height * .4)); center.FakeClick();
        int index; double hz, db; var view = chart.Viewport;
        Check(!chart.IsMouseCaptured && chart.TryGetSpectrumBin(out index, out hz, out db) && index == 3
            && Near(view.XMin + view.XSpan * .5, hz) && Near(view.XSpan, before.XSpan)
            && view.YMin == before.YMin && view.YMax == before.YMax
            && !Render(chart).EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE),
            "bin center cancels drag, retains X scale and Y, and does not draw the Y-clipped value");
        chart.MoveSpectrumBin(-1); chart.MoveSpectrumBin(-1); before = chart.Viewport; center.FakeClick(); view = chart.Viewport;
        Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 1 && hz == 1 && double.IsNaN(db)
            && Near(view.XMin + view.XSpan * .5, hz) && Near(view.XSpan, before.XSpan)
            && !Render(chart).EllipseRecords.Exists(v => v.Color.R == 0xFF && v.Color.G == 0xCE)
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("UNKNOWN GAP")),
            "centering an unknown bin preserves unknown status and never fabricates a marker");
        chart.SetSpectrum(sparse, -120, 0); max.FakeClick();
        chart.MoveSpectrumBin(-1); chart.MoveSpectrumBin(-1); chart.MoveSpectrumBin(-1);
        for (int i = 0; i < 8; i++) chart.ZoomOut();
        before = chart.Viewport; center.FakeClick(); view = chart.Viewport;
        Check(chart.TryGetSpectrumBin(out index, out hz, out db) && index == 0 && hz == 0
            && !Near(view.XMin + view.XSpan * .5, hz) && SameView(before, view)
            && chart.NavigationMessage.Contains("bounds may limit centering")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("bounds may limit centering")),
            "bounded spectrum center honestly reports that the original bin may remain off-center");
        chart.SetVisibleMask(0);
        Check(!center.IsEnabled && !chart.CenterSpectrumBin(), "hidden spectrum disables bin center");
        chart.SetVisibleMask(1); chart.SetSpectrum(sparse, -120, 0);
        Check(!center.IsEnabled && !chart.CenterSpectrumBin(), "new spectrum snapshot clears bin selection and disables center");
    }

}
