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
}
