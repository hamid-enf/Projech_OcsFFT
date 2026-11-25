// Actual parallel time-preview window with fake WPF; no real layout or hardware.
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
    private static bool RejectTimePreview(NativeTimeSnapshot snapshot, string text)
    {
        try { new NativeTimePreviewWindow(snapshot, text); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void TimePreviewUiTests()
    {
        var a = new[] { 0.0, 1.0, double.NaN, -1.0, 1.0 };
        var b = new[] { 1.0, 2.0, 3.0, 4.0, 5.0 };
        var m = new[] { 0.0, double.PositiveInfinity, 1.0, 1.0, 0.0 };
        var snap = new NativeTimeSnapshot(4, new[] { "A", "B", "MATH" }, new[] { a, b, m },
            new[] { new[] { false, false, false, false, true }, null, null });
        var preview = new NativeTimePreviewWindow(snap, "three source traces");
        var all = new List<UIElement>(); Collect((UIElement)preview.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var btnA = FindButton(all, "A: ON"); var btnB = FindButton(all, "B: ON"); var btnM = FindButton(all, "MATH: ON");
        var fit = FindButton(all, "Fit signal"); var zoom = FindButton(all, "Zoom +");
        var axis = FindButton(all, "Y axis: RIGHT"); var palette = FindButton(all, "Palette: COOL");
        var mode = FindButton(all, "Signal: LINE"); var grid = FindButton(all, "Grid: ON");
        Check(chart != null && btnA != null && btnB != null && btnM != null && fit != null && zoom != null
            && axis != null && palette != null && mode != null && grid != null,
            "parallel time preview exposes its original-series and display controls");
        if (chart == null || btnA == null || btnB == null || btnM == null || fit == null || zoom == null
            || axis == null || palette == null || mode == null || grid == null) return;
        Check(AnyText(all, "SOURCE: SIGNAL LAB SYNTHETIC RECIPE") && AnyText(all, "no acquisition or measurement")
            && AnyText(all, "no live updates, playback or device commands") && AnyText(all, "5 original samples per series")
            && AnyText(all, "4 samples/s") && AnyText(all, "A nonfinite 1, breaks 1")
            && AnyText(all, "B nonfinite 0, breaks 0") && AnyText(all, "MATH nonfinite 1, breaks 0"),
            "time preview discloses synthetic provenance, exact sample rate, gaps and explicit seams per series");
        var documentField = typeof(NativeChartSurface).GetField("_document", BindingFlags.NonPublic | BindingFlags.Instance);
        Check(ReferenceEquals(documentField.GetValue(chart), snap.Document) && chart.SeriesCount == 3
            && chart.VisibleMask == 7 && Render(chart).Texts.Contains("Value (source units)"),
            "time preview plots the supplied immutable document with an explicitly non-calibrated title");
        var view = chart.Viewport; int allSegments = chart.DisplaySegmentCount;
        btnB.FakeClick();
        Check(chart.VisibleMask == 5 && btnB.Content.ToString() == "B: OFF" && SameView(view, chart.Viewport)
            && chart.DisplaySegmentCount < allSegments && snap.Document.SeriesAt(1).Trace.YAt(4) == 5,
            "series visibility suppresses only B geometry, keeping view and original samples");
        Check(ReferenceEquals(btnA.Foreground, chart.SeriesBrush(0)) && ReferenceEquals(btnB.Foreground, chart.SeriesBrush(1))
            && ReferenceEquals(btnM.Foreground, chart.SeriesBrush(2)),
            "series legend colours follow exact renderer series identities even while hidden");
        palette.FakeClick();
        Check(palette.Content.ToString() == "Palette: WARM" && ReferenceEquals(btnB.Foreground, chart.SeriesBrush(1))
            && btnB.Content.ToString() == "B: OFF" && SameView(view, chart.Viewport),
            "changing palette updates legend colours without changing the mask or view");
        btnB.FakeClick(); axis.FakeClick(); grid.FakeClick(); mode.FakeClick();
        Check(chart.VisibleMask == 7 && !chart.ValueAxisOnRight && !chart.ShowGrid
            && chart.AnalogRenderMode == NativeAnalogRenderMode.Points && SameView(view, chart.Viewport)
            && btnB.Content.ToString() == "B: ON" && !Render(chart).NonFinitePoint,
            "time preview display controls preserve all originals and never draw nonfinite coordinates");
        zoom.FakeClick(); Check(!chart.IsFullView && AnyText(all, "CUSTOM VIEW"), "time preview zoom changes only its own view");
        fit.FakeClick(); Check(chart.IsFullView && SameView(view, chart.Viewport) && AnyText(all, "FULL VIEW"),
            "time preview fit restores its own original domain");
        a[0] = 99; b[4] = 99; m[1] = 99;
        Check(snap.Document.SeriesAt(0).Trace.YAt(0) == 0 && snap.Document.SeriesAt(1).Trace.YAt(4) == 5
            && double.IsPositiveInfinity(snap.Document.SeriesAt(2).Trace.YAt(1)),
            "source array edits cannot mutate the already-open preview snapshot");
        Check(RejectTimePreview(null, "source") && RejectTimePreview(snap, "bad\nsource")
            && RejectTimePreview(snap, new string('x', 201)),
            "preview refuses missing, multiline or overlong provenance before publication");
        var gaps = new NativeTimeSnapshot(4, new[] { "G" }, new[] { new[] { double.NaN, double.NegativeInfinity } }, null);
        var empty = new NativeTimePreviewWindow(gaps, "all gaps"); var emptyItems = new List<UIElement>();
        Collect((UIElement)empty.Content, emptyItems); var emptyChart = emptyItems.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(emptyChart != null && AnyText(emptyItems, "No finite values: empty display view only")
            && emptyChart.DisplaySegmentCount == 0 && !Render(emptyChart).NonFinitePoint,
            "all-gap preview discloses its empty view without a fabricated waveform");
    }
}
