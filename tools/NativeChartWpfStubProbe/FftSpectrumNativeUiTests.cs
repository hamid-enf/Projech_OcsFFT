// Actual product snapshot window and FFT event handler with fake WPF controls.
using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;
internal static partial class Program
{
    private static void FftSpectrumNativeUiTests()
    {
        var analyzer = new FftAnalyzerWindow();
        Window before = Window.LastShown; analyzer.FakeNativeSpectrum();
        Check(ReferenceEquals(before, Window.LastShown) && MessageBox.LastMessage.Contains("Analyze a signal first"),
            "FFT native preview refuses a missing analyzed result");
        var frequency = new double[12000]; var levels = new double[12000];
        for (int i = 0; i < frequency.Length; i++) { frequency[i] = i * .25; levels[i] = -120 + i * .001; }
        var result = new SpectrumResult { Frequencies = frequency, Db = levels, Length = 32768, SampleRateHz = 8192,
            Window = WindowKind.Hann, NonFiniteSamples = 2 };
        analyzer.FakeSetSpectrum(result, "live", frequency[100], frequency[109]); analyzer.FakeNativeSpectrum();
        var preview = Window.LastShown as NativeSpectrumPreviewWindow;
        var all = new List<UIElement>(); if (preview != null) Collect((UIElement)preview.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(preview != null && preview.IsShown && ReferenceEquals(preview.Owner, analyzer) && chart != null
            && AnyText(all, "SOURCE: FFT ANALYSIS") && AnyText(all, "live source")
            && AnyText(all, "INVALID; floors do not mean silence") && AnyText(all, "editor/mask may apply")
            && AnyText(all, "Original bins 100–109 of 12000") && AnyText(all, "no live updates"),
            "FFT preview is an independent, source-labelled copy with honest invalid-input and editor labels");
        bool exact = chart != null && chart.SpectrumTrace.Count == 10;
        if (chart != null) for (int i = 0; i < 10; i++) exact &= chart.SpectrumTrace.XAt(i) == frequency[100+i]
            && chart.SpectrumTrace.YAt(i) == levels[100+i];
        Check(exact, "FFT UI copies the original visible Hz/dB bins without changing or pooling them");
        levels[100] = 123; Check(chart != null && chart.SpectrumTrace.YAt(0) != 123, "open FFT snapshot is immutable");
        if (chart == null) return;
        FindButton(all, "Select max in view").FakeClick();
        Check(AnyText(all, "selected original bin 109") && chart.IsSpectrum, "selected maximum is labelled with original bin index");
        FindButton(all, "Grid: ON").FakeClick(); FindButton(all, "Y axis: RIGHT").FakeClick();
        Check(!chart.ShowGrid && !chart.ValueAxisOnRight, "preview style controls affect only the independent native chart");
        before = Window.LastShown; analyzer.FakeSetSpectrum(result, "file", frequency[0], frequency[8192]); analyzer.FakeNativeSpectrum();
        Check(ReferenceEquals(before, Window.LastShown) && MessageBox.LastMessage.Contains("at most 8192")
            && MessageBox.LastMessage.Contains("unchanged"), "oversized FFT view refuses rather than truncating bins");
        analyzer.FakeSetSpectrum(result, "file", frequency[0], frequency[2]); analyzer.FakeNativeSpectrum();
        preview = Window.LastShown as NativeSpectrumPreviewWindow; all = new List<UIElement>();
        if (preview != null) Collect((UIElement)preview.Content, all);
        Check(preview != null && AnyText(all, "file or other source") && !AnyText(all, "live source"),
            "file source is not labelled live or presented as a synthetic demo");
    }
}
