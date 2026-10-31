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
}
