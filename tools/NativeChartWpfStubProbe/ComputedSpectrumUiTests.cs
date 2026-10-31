// Product analyzer fixture wired to the actual Lab handlers using fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void ComputedSpectrumUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var surface = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var hann = FindButton(all, "FFT Hann TEST"); var rect = FindButton(all, "FFT Rect TEST");
        Check(surface != null && hann != null && rect != null, "calculated FFT synthetic choices are reachable");
        if (surface == null || hann == null || rect == null) return;
        surface.FakeResize(900, 480); hann.FakeClick(); var dc = Render(surface);
        Check(surface.IsSpectrum && Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 24000)
            && dc.Texts.Contains("Level (dB)") && dc.Texts.Contains("24 kHz") && !dc.NonFinitePoint,
            "Hann computed fixture uses existing spectrum presentation and physical coordinates");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("FFT CALC TEST") && ((TextBlock)element).Text.Contains("Hann")
            && ((TextBlock)element).Text.Contains("not board data")), "FFT Hann source and settings are explicitly labelled");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("product analyzer from a synthetic waveform")
            && ((TextBlock)element).Text.Contains("Not acquisition or calibrated measurement")), "synthetic computation is not mistaken for acquisition or calibration");
        rect.FakeClick(); dc = Render(surface);
        Check(surface.IsSpectrum && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("FFT CALC TEST") && ((TextBlock)element).Text.Contains("Rect")),
            "Rect control switches the real analyzer window and provenance label");
        var bars = FindButton(all, "Spectrum bars: OFF");
        Check(bars != null && bars.IsEnabled, "existing spectrum bars are available on calculated bins");
        if (bars != null) { bars.FakeClick(); Check(surface.SpectrumBarsEnabled, "calculated spectrum shares bars control"); }
        FindButton(all, "Spectrum TEST").FakeClick();
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("synthetic frequency bins, not FFT output")),
            "switching back restores the explicitly noncomputed spectrum fixture");
    }
}
