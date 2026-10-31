// Synthetic spectrum bar controls and draw commands with fake WPF only.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void SpectrumBarUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var toggle = FindButton(all, "Spectrum bars: OFF");
        var spec = FindButton(all, "Spectrum TEST"); var analog = FindButton(all, "Analog clean");
        Check(chart != null && toggle != null && spec != null && analog != null && !toggle.IsEnabled,
            "spectrum bars are available only for spectrum fixture");
        if (chart == null || toggle == null || spec == null || analog == null) return;
        chart.FakeResize(900, 480); spec.FakeClick();
        NativeViewport fit = chart.Viewport; int segments = chart.DisplaySegmentCount;
        toggle.FakeClick(); var ctx = Render(chart); var plot = PlotRecord(ctx).Rect;
        var rectangles = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5 && r.Color.B == 0xEC);
        Check(chart.SpectrumBarsEnabled && chart.SpectrumBarCount == 48 && chart.SpectrumGapBars == 0
            && rectangles.Count == 48 && ctx.CyanLines == 0 && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "48 finite synthetic bucket maxima draw as bars, not trace");
        Check(rectangles.TrueForAll(r => r.Rect.Left >= plot.Left && r.Rect.Right <= plot.Right
            && r.Rect.Top >= plot.Top && r.Rect.Bottom <= plot.Bottom), "bar draw commands stay within plot");
        Check(SameView(fit, chart.Viewport) && chart.DisplaySegmentCount == segments
            && all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
                && ((TextBlock)x).Text.Contains("display only; no peak hold")), "bar toggle preserves source geometry and discloses display-only summary");
        var mode = FindButton(all, "Analog: LINE");
        Check(mode != null && !mode.IsEnabled, "analog render selector is disabled while bars are drawn");
        var field = typeof(NativeChartSurface).GetField("_spectrumBars", BindingFlags.Instance | BindingFlags.NonPublic);
        object cached = field.GetValue(chart); Render(chart);
        Check(ReferenceEquals(cached, field.GetValue(chart)), "unchanged spectrum view reuses bar summary");
        chart.ZoomIn(); Render(chart);
        Check(!ReferenceEquals(cached, field.GetValue(chart)) && chart.SpectrumBarsEnabled,
            "frequency zoom recomputes bars for the new visible range");
        chart.SetVisibleMask(0); ctx = Render(chart);
        Check(chart.SpectrumBarCount == 0 && !ctx.RectangleRecords.Exists(r => r.Color.R == 0x57 && r.Color.G == 0xD5),
            "hidden spectrum has no bar geometry");
        chart.SetVisibleMask(1); toggle.FakeClick(); ctx = Render(chart);
        Check(!chart.SpectrumBarsEnabled && ctx.CyanLines > 0 && mode.IsEnabled, "turning bars off restores trace mode");
        var gapTrace = new NativeTrace(new[] { 0.0, 1, 2, 3, 4, 5, 6, 7, 8 },
            new[] { -90.0, -80, -40, -70, double.NaN, -20, -50, -30, -10 }, null, NativeTraceMode.Analog);
        chart.SetSpectrum(gapTrace, -120, 0); toggle.FakeClick(); ctx = Render(chart);
        Check(chart.SpectrumGapBars > 0 && ctx.RectangleRecords.Exists(r => r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31),
            "missing spectrum bins draw conservative gap bands instead of valid bars");
        chart.SetSpectrum(gapTrace, -90, -50); toggle.FakeClick(); ctx = Render(chart); plot = PlotRecord(ctx).Rect;
        rectangles = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x57 && r.Color.G == 0xD5 && r.Color.B == 0xEC);
        Check(rectangles.Count > 0 && rectangles.TrueForAll(r => r.Rect.Top >= plot.Top && r.Rect.Bottom <= plot.Bottom),
            "bars clip peaks to the displayed dB range");
        analog.FakeClick();
        Check(!chart.IsSpectrum && !chart.SpectrumBarsEnabled && !toggle.IsEnabled, "changing fixture resets and disables spectrum bars");
        spec.FakeClick();
        Check(chart.IsSpectrum && !chart.SpectrumBarsEnabled && toggle.Content.ToString().EndsWith("OFF"),
            "reopening spectrum starts without stale bar state");
    }
}
