// Fake-WPF checks on synthetic FFT page controls, not a Windows/DPI benchmark.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static bool AnyText(List<UIElement> all, string text)
    {
        return all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains(text));
    }

    private static void PagedSpectrumUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var first = FindButton(all, "FFT 16k paged TEST"); var prev = FindButton(all, "FFT page prev"); var next = FindButton(all, "FFT page next");
        Check(chart != null && first != null && prev != null && next != null && !prev.IsEnabled && !next.IsEnabled,
            "large FFT page controls start inactive and synthetic size is reachable");
        if (chart == null || first == null || prev == null || next == null) return;
        chart.FakeResize(900, 480); first.FakeClick();
        Check(chart.IsSpectrum && !prev.IsEnabled && next.IsEnabled && AnyText(all, "FFT page 1/2")
            && AnyText(all, "original bins 0–4096/8193") && AnyText(all, "not board data")
            && AnyText(all, "disjoint pages omit the seam segment"),
            "16k FFT starts on exact first page with honest seam and source labels");
        FindButton(all, "Spectrum max known").FakeClick();
        Check(AnyText(all, "Spectrum bin #37 / 8193") && AnyText(all, "page-local search"),
            "page-local maximum reports the original zero-based bin and total count");
        next.FakeClick();
        Check(prev.IsEnabled && !next.IsEnabled && AnyText(all, "FFT page 2/2")
            && AnyText(all, "original bins 4097–8192/8193") && !AnyText(all, "Spectrum bin #37 / 8193"),
            "page transition clears selection and displays the nonoverlapping original index range");
        FindButton(all, "Spectrum max known").FakeClick();
        Check(AnyText(all, "Spectrum bin #4107 / 8193") && AnyText(all, "page-local search"),
            "second-page selection maps its local index to original bin 4107");
        var before = chart.Viewport; next.FakeClick();
        Check(AnyText(all, "FFT page 2/2") && chart.Viewport.XMin == before.XMin,
            "last page does not wrap or change the viewport");
        FindButton(all, "FFT 256k paged TEST").FakeClick();
        int steps = 0; while (next.IsEnabled && steps < 20) { next.FakeClick(); steps++; }
        var dc = Render(chart);
        Check(steps == 16 && !next.IsEnabled && prev.IsEnabled && AnyText(all, "FFT page 17/17")
            && AnyText(all, "/131073") && chart.SpectrumTrace.XAt(chart.SpectrumTrace.Count - 1) == 24000
            && !dc.NonFinitePoint, "256k FFT reaches its final Nyquist bin on page 17 without overflow");
        FindButton(all, "Filter response TEST").FakeClick();
        Check(!prev.IsEnabled && !next.IsEnabled && AnyText(all, "FFT pages: not active") && chart.IsFilterResponse,
            "switching datasets releases the paged context rather than navigating stale bins");
    }
}
