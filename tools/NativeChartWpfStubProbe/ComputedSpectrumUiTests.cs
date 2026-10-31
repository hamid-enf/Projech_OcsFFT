// Product analyzer fixture wired to the actual Lab handlers using fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void ComputedSpectrumUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var surface = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var hann = FindButton(all, "FFT Hann TEST"); var rect = FindButton(all, "FFT Rect TEST");
        Check(surface != null && hann != null && rect != null, "calculated FFT synthetic choices are reachable");
        if (surface == null || hann == null || rect == null) return;
        var hamming = FindButton(all, "FFT Hamming TEST"); var blackman = FindButton(all, "FFT Blackman TEST");
        var flatTop = FindButton(all, "FFT FlatTop TEST");
        Check(hamming != null && blackman != null && flatTop != null,
            "additional product FFT windows are separately selectable for the synthetic fixture");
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
        var choices = new[] { hamming, blackman, flatTop };
        var windows = new[] { WindowKind.Hamming, WindowKind.Blackman, WindowKind.FlatTop };
        for (int i = 0; i < choices.Length; i++)
        {
            var choice = choices[i]; if (choice == null) continue;
            choice.FakeClick(); dc = Render(surface); string name = windows[i].ToString();
            var trace = ChartLabAnalysis.CalculatedSpectrumFixture(windows[i]); var plot = PlotRecord(dc).Rect;
            double px = plot.Left + (trace.XAt(31) - surface.Viewport.XMin) / surface.Viewport.XSpan * plot.Width;
            double py = plot.Bottom - (trace.YAt(31) - surface.Viewport.YMin) / surface.Viewport.YSpan * plot.Height;
            Check(surface.IsSpectrum && !surface.SpectrumBarsEnabled && !dc.NonFinitePoint
                && dc.Lines.Exists(line => line.Color.R == 0x57 && line.Color.G == 0xD5
                    && ((Near(line.Start.X, px) && Near(line.Start.Y, py)) || (Near(line.End.X, px) && Near(line.End.Y, py))))
                && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
                    && ((TextBlock)element).Text.Contains("FFT CALC TEST") && ((TextBlock)element).Text.Contains(name)
                    && ((TextBlock)element).Text.Contains("not board data")),
                name + " FFT control renders its own computed lobe with synthetic provenance");
        }
        FindButton(all, "Spectrum TEST").FakeClick();
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("synthetic frequency bins, not FFT output")),
            "switching back restores the explicitly noncomputed spectrum fixture");
    }
}
