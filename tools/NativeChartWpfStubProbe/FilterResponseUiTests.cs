// Fake-WPF interaction/geometry checks; not Windows rendering or DPI tests.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void FilterResponseUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var filter = FindButton(all, "Filter response TEST");
        Check(chart != null && filter != null, "synthetic filter response choice is reachable");
        if (chart == null || filter == null) return;
        chart.FakeResize(900, 480); filter.FakeClick(); var dc = Render(chart); var plot = PlotRecord(dc).Rect;
        double expectedMin, expectedMax;
        var autoFixture = ChartLabAnalysis.FilterResponseFixture();
        Check(autoFixture.TryGetPaddedFiniteDbRange(out expectedMin, out expectedMax)
            && Near(chart.Viewport.YMin, expectedMin) && Near(chart.Viewport.YMax, expectedMax)
            && chart.Viewport.YMin > -120, "synthetic response uses finite-value automatic range instead of a fake floor");
        Check(chart.IsFilterResponse && chart.IsSpectrum && dc.Texts.Contains("Magnitude (dB)")
            && dc.Texts.Contains("24 kHz") && !dc.NonFinitePoint,
            "response renders labelled Hz and dB axes without nonfinite WPF coordinates");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("FILTER RESPONSE TEST") && ((TextBlock)element).Text.Contains("not board data"))
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
                && ((TextBlock)element).Text.Contains("−∞ 1") && ((TextBlock)element).Text.Contains("unknown 0")
                && ((TextBlock)element).Text.Contains("not finite floor")),
            "response identifies synthetic source, infinity, gap and absence of a fabricated floor");
        Check(dc.Lines.Exists(line => line.Color.R == 0xFF && line.Color.G == 0xCE && line.Color.B == 0x69
            && Near(line.End.X, plot.Left) && Near(line.End.Y, plot.Bottom - 1)),
            "DC negative infinity has a downward boundary arrow at its true frequency");
        Check(!FindButton(all, "Spectrum bars: OFF").IsEnabled && !FindButton(all, "Spectrum max known").IsEnabled,
            "FFT-only bin and bar controls are not mislabeled as filter-response controls");
        var mixed = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0, 4.0 },
            new[] { double.NegativeInfinity, double.NaN, 2.0, double.PositiveInfinity, -3.0 });
        chart.SetFilterResponse(mixed, -10, 10); dc = Render(chart); plot = PlotRecord(dc).Rect;
        int arrows = 0; foreach (var line in dc.Lines)
            if (line.Color.R == 0xFF && line.Color.G == 0xCE && line.Color.B == 0x69) arrows++;
        double positiveX = plot.Left + plot.Width * .75;
        Check(arrows == 4 && dc.Lines.Exists(line => line.Color.R == 0xFF && line.Color.G == 0xCE
            && Near(line.End.X, positiveX) && Near(line.End.Y, plot.Top + 1)),
            "signed infinity arrows are distinct and NaN receives no false arrow");
        chart.ToggleSpectrumBars();
        Check(!chart.SpectrumBarsEnabled && !chart.SelectSpectrumMaximum(), "programmatic FFT operations refuse response mode too");
        bool rejected = false; try { chart.SetFilterResponse(null, -1, 1); } catch (ArgumentException) { rejected = true; }
        Check(rejected && chart.IsFilterResponse && Near(chart.Viewport.XMax, 4), "invalid response leaves previous snapshot intact");
        chart.SetVisibleMask(0); dc = Render(chart); arrows = 0;
        foreach (var line in dc.Lines) if (line.Color.R == 0xFF && line.Color.G == 0xCE && line.Color.B == 0x69) arrows++;
        Check(arrows == 0, "hiding response hides infinity glyphs without changing raw values");
        FindButton(all, "Spectrum TEST").FakeClick();
        Check(!chart.IsFilterResponse && chart.IsSpectrum && FindButton(all, "Spectrum bars: OFF").IsEnabled,
            "returning to spectrum clears response state and restores FFT controls");
    }
    private static void FilterStickyUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var first = FindButton(all, "Filter response TEST"); var update = FindButton(all, "Filter update TEST");
        Check(chart != null && first != null && update != null, "response update fixture and source surface are reachable");
        if (chart == null || first == null || update == null) return;
        first.FakeClick(); chart.ZoomIn(); var old = chart.Viewport; var oldTrace = chart.SpectrumTrace;
        int callbacks = 0; bool atomic = true;
        chart.ViewportChanged += delegate
        {
            callbacks++;
            atomic &= chart.IsFilterResponse && chart.SpectrumTrace != null
                && chart.SpectrumTrace.YAt(0) == 0 && Near(chart.Viewport.XMin, old.XMin)
                && Near(chart.Viewport.XMax, old.XMax) && Near(chart.Viewport.YMin, old.YMin)
                && Near(chart.Viewport.YMax, old.YMax);
        };
        update.FakeClick();
        Check(callbacks == 1 && atomic && chart.NavigationMessage.Contains("custom view retained")
            && chart.NavigationMessage.Contains("clipped") && chart.SpectrumTrace != oldTrace
            && double.IsNegativeInfinity(oldTrace.YAt(0)) && chart.SpectrumTrace.YAt(0) == 0,
            "same-domain replacement atomically publishes the original alternate values with exact custom view");
        Check(AnyText(all, "FILTER UPDATE TEST") && AnyText(all, "Fit restores the new finite range"),
            "the alternate synthetic source and possible clipping are disclosed");

        var direct = new NativeChartSurface();
        var a = new NativeFilterResponse(new[] { 0.0, 10.0 }, new[] { -2.0, 0.0 });
        var b = new NativeFilterResponse(new[] { 0.0, 10.0 }, new[] { -3.0, 1.0 });
        Check(!direct.UpdateFilterResponse(a, -4, 2, true) && direct.IsFullView,
            "first response always fits because no prior response view exists");
        Check(!direct.UpdateFilterResponse(b, -5, 3, true) && direct.IsFullView
            && Near(direct.Viewport.YMin, -5), "an untouched full view refits to new finite bounds");
        direct.ZoomIn(); old = direct.Viewport;
        Check(direct.UpdateFilterResponse(a, -4, 2, true) && Near(direct.Viewport.XMin, old.XMin)
            && Near(direct.Viewport.YMin, old.YMin), "custom view is retained when both axes remain navigable");
        direct.PanRight(); Check(direct.NavigationMessage.Contains("View moved"),
            "a retained view remains navigable under the new fit");
        direct.ZoomIn(); Check(!direct.UpdateFilterResponse(b, -5, 3, false) && direct.IsFullView,
            "caller can explicitly opt out of view retention");
        direct.ZoomIn();
        var changedDomain = new NativeFilterResponse(new[] { 0.0, 20.0 }, new[] { -2.0, 0.0 });
        Check(!direct.UpdateFilterResponse(changedDomain, -4, 2, true) && direct.IsFullView
            && Near(direct.Viewport.XMax, 20), "changed frequency domain refits instead of preserving stale coordinates");
        direct.ZoomIn();
        Check(!direct.UpdateFilterResponse(changedDomain, 100, 102, true) && direct.IsFullView
            && Near(direct.Viewport.YMin, 100), "out-of-bounds old Y view refits rather than trapping navigation");
        direct.ZoomIn(); old = direct.Viewport; var preservedTrace = direct.SpectrumTrace;
        bool invalid = false; try { direct.UpdateFilterResponse(changedDomain, 2, 2, true); }
        catch (ArgumentException) { invalid = true; }
        Check(invalid && ReferenceEquals(direct.SpectrumTrace, preservedTrace) && Near(direct.Viewport.XMin, old.XMin)
            && Near(direct.Viewport.YMin, old.YMin), "invalid new response bounds leave source and viewport unchanged");
        direct.Fit(); Check(direct.IsFullView && Near(direct.Viewport.YMin, 100), "Fit returns to the new response range");
    }

}
