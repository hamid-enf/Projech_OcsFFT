// Fake-WPF snapshot and preview interactions; not real Windows rendering.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static void FilterSelectionSyncUiTests()
    {
        var source = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, -1.0, double.NaN, -3.0 });
        var preview = new NativeFilterPreviewWindow(source, NativeFilterPreviewSource.SyntheticLab, "selection synchronization");
        var all = new List<UIElement>(); Collect((UIElement)preview.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var find = FindButton(all, "Find nearest"); var previous = FindButton(all, "Previous sample"); var next = FindButton(all, "Next sample");
        var input = all.Find(e => e is TextBox && ((TextBox)e).ToolTip != null
            && ((TextBox)e).ToolTip.ToString().Contains("snapshot frequency domain")) as TextBox;
        Check(chart != null && find != null && previous != null && next != null && input != null,
            "sample sync fixture exposes the chart and its inspection controls");
        if (chart == null || find == null || previous == null || next == null || input == null) return;
        chart.SelectFilterSample(2);
        Check(chart.SelectedFilterSample == 2 && AnyText(all, "index 2 of 4 (zero-based): 2 Hz · NaN (unknown)")
            && previous.IsEnabled && next.IsEnabled, "readout and buttons follow the chart's selected original unknown sample");
        next.FakeClick();
        Check(chart.SelectedFilterSample == 3 && AnyText(all, "index 3 of 4 (zero-based): 3 Hz · -3 dB")
            && previous.IsEnabled && !next.IsEnabled, "next continues from the chart's selection, without a separate stale index");
        input.Text = "-1"; find.FakeClick();
        Check(chart.SelectedFilterSample == 3 && AnyText(all, "Query refused") && AnyText(all, "index 3 of 4"),
            "refused query preserves both the chart selection and the corresponding readout");
        chart.SetSpectrum(new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog), -2, 2);
        Check(chart.SelectedFilterSample == -1 && AnyText(all, "No sample selected") && !previous.IsEnabled && !next.IsEnabled,
            "a chart no longer showing a filter has no stale sample readout or navigation");
        input.Text = "1"; find.FakeClick();
        Check(chart.SelectedFilterSample == -1 && AnyText(all, "Selection refused: the displayed response is unavailable")
            && AnyText(all, "No sample selected"), "selection refusal is explicit when the display no longer accepts it");
        preview.ReplaceSnapshot(source, NativeFilterPreviewSource.SyntheticLab, "selection synchronization", false);
        Check(chart.SelectedFilterSample == -1 && AnyText(all, "New snapshot: sample selection cleared")
            && !previous.IsEnabled && !next.IsEnabled, "replacing a snapshot resets the one selection source");
    }

    private static void FilterAppearanceUiTests()
    {
        var source = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, -1.0, double.NaN, -2.0 });
        var preview = new NativeFilterPreviewWindow(source, NativeFilterPreviewSource.SyntheticLab, "appearance fixture");
        var all = new List<UIElement>(); Collect((UIElement)preview.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var show = FindButton(all, "Appearance: SHOW"); var axis = FindButton(all, "Y axis: RIGHT");
        var grid = FindButton(all, "Grid: ON"); var border = FindButton(all, "Border: ON");
        var palette = FindButton(all, "Palette: COOL"); var mode = FindButton(all, "Response: LINE");
        var less = FindButton(all, "Gutter −"); var more = FindButton(all, "Gutter +");
        var options = all.Find(e => e is WrapPanel && ((WrapPanel)e).Children.Contains(axis)) as WrapPanel;
        Check(chart != null && show != null && axis != null && grid != null && border != null && palette != null
            && mode != null && less != null && more != null && options != null && options.Visibility == Visibility.Collapsed,
            "preview appearance controls are available but collapsed initially");
        if (chart == null || show == null || axis == null || grid == null || border == null || palette == null
            || mode == null || less == null || more == null || options == null) return;
        var view = chart.Viewport; var trace = chart.SpectrumTrace; chart.SelectFilterSample(1);
        show.FakeClick();
        Check(options.Visibility == Visibility.Visible && show.Content.ToString() == "Appearance: HIDE",
            "appearance controls expand explicitly");
        var before = Render(chart); var right = PlotRecord(before).Rect;
        axis.FakeClick(); var after = Render(chart); var left = PlotRecord(after).Rect;
        var title = after.TextRecords.Find(x => x.Text == "Magnitude (dB)");
        Check(!chart.ValueAxisOnRight && axis.Content.ToString() == "Y axis: LEFT" && left.Left > right.Left
            && title != null && title.Point.X < left.Left && SameView(view, chart.Viewport)
            && chart.SelectedFilterSample == 1, "axis side changes layout only and preserves original selection and viewport");
        more.FakeClick(); more.FakeClick();
        Check(chart.AxisGutterExtra == 20 && AnyText(all, "Gutter +20 DIP") && SameView(view, chart.Viewport),
            "gutter increments in display-independent units without changing response view");
        for (int i = 0; i < 20; i++) more.FakeClick();
        Check(chart.AxisGutterExtra == 120, "preview gutter uses the existing bounded maximum");
        for (int i = 0; i < 20; i++) less.FakeClick();
        Check(chart.AxisGutterExtra == 0 && AnyText(all, "Gutter +0 DIP"), "preview gutter returns to zero without underflow");
        grid.FakeClick(); border.FakeClick(); after = Render(chart);
        Check(!chart.ShowGrid && !chart.ShowBorder && grid.Content.ToString() == "Grid: OFF"
            && border.Content.ToString() == "Border: OFF" && !PlotRecord(after).HasPen
            && !after.Lines.Exists(l => l.Color.R == 0x2D && l.Color.G == 0x3B),
            "grid and border buttons change only their visual layers");
        palette.FakeClick(); after = Render(chart);
        Check(chart.PaletteName == "WARM" && palette.Content.ToString() == "Palette: WARM"
            && after.Lines.Exists(l => l.Color.R == 0xF4 && l.Color.G == 0xA2),
            "warm palette changes the displayed finite response stroke");
        palette.FakeClick(); after = Render(chart);
        Check(chart.PaletteName == "PHOSPHOR" && after.Lines.Exists(l => l.Color.R == 0x6E && l.Color.G == 0xF4),
            "phosphor-inspired palette is a display stroke, not persistence");
        mode.FakeClick(); after = Render(chart);
        Check(chart.AnalogRenderMode == NativeAnalogRenderMode.Points && mode.Content.ToString() == "Response: POINTS"
            && chart.DisplayPointCount == 3 && !after.NonFinitePoint,
            "point mode shows only original finite values and does not invent a NaN point");
        mode.FakeClick();
        Check(chart.AnalogRenderMode == NativeAnalogRenderMode.LineAndPoints && mode.Content.ToString() == "Response: LINE + POINTS",
            "line and original points can be displayed together");
        show.FakeClick();
        Check(options.Visibility == Visibility.Collapsed && show.Content.ToString() == "Appearance: SHOW"
            && ReferenceEquals(trace, chart.SpectrumTrace) && SameView(view, chart.Viewport)
            && chart.SelectedFilterSample == 1 && source.KindAt(2) == NativeResponseValueKind.Unknown,
            "closing appearance controls preserves original data, gap, selection and viewport");
    }

    private static void FilterPreviewUiTests()
    {
        double[] hz = { 0, 1, 2, 3, 4 };
        double[] db = { double.NegativeInfinity, -5, double.NaN, 0, double.PositiveInfinity };
        var source = new NativeFilterResponse(hz, db);
        var preview = new NativeFilterPreviewWindow(source, NativeFilterPreviewSource.SyntheticLab, "demo FIR");
        hz[1] = 123; db[1] = 999;
        var all = new List<UIElement>(); Collect((UIElement)preview.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var fit = FindButton(all, "Fit response"); var zoom = FindButton(all, "Zoom +");
        var left = FindButton(all, "Pan ←"); var refresh = FindButton(all, "Refresh snapshot");
        Check(refresh != null && !refresh.IsEnabled, "synthetic lab preview cannot request an unbound product refresh");
        Check(preview.Title.Contains(BuildInfo.Id) && chart != null && fit != null && zoom != null && left != null,
            "experimental preview title and basic controls are present");
        if (chart == null || fit == null || zoom == null || left == null) return;
        Check(AnyText(all, "SOURCE: SYNTHETIC LAB TEST") && AnyText(all, "snapshot only, not acquired data or measurement")
            && AnyText(all, "finite 2 · −∞ 1 · +∞ 1 · unknown 1"),
            "source, snapshot-only scope and the four original value classes are explicit");
        Check(ReferenceEquals(chart.SpectrumTrace, source.Trace) && chart.SpectrumTrace.XAt(1) == 1
            && chart.SpectrumTrace.YAt(1) == -5 && double.IsNaN(chart.SpectrumTrace.YAt(2)),
            "preview draws the immutable copied source without changing or inventing values");
        var dc = new DrawingContext(); chart.FakeRender(dc);
        Check(!dc.NonFinitePoint && dc.ClipDepth == 0 && dc.Texts.Contains("Magnitude (dB)"),
            "special response values do not enter WPF coordinates and retain a dB axis");
        var sampleInput = all.Find(e => e is TextBox && ((TextBox)e).ToolTip != null
            && ((TextBox)e).ToolTip.ToString().Contains("snapshot frequency domain")) as TextBox;
        var find = FindButton(all, "Find nearest"); var previousSample = FindButton(all, "Previous sample");
        var nextSample = FindButton(all, "Next sample");
        Check(sampleInput != null && find != null && previousSample != null && nextSample != null
            && !previousSample.IsEnabled && !nextSample.IsEnabled && AnyText(all, "No sample selected"),
            "sample lookup is explicit and navigation is disabled before selection");
        if (sampleInput == null || find == null || previousSample == null || nextSample == null) return;
        sampleInput.Text = "1.5"; find.FakeClick();
        Check(AnyText(all, "index 1 of 5 (zero-based): 1 Hz · -5 dB")
            && AnyText(all, "ties lower; no interpolation or measurement") && previousSample.IsEnabled && nextSample.IsEnabled,
            "sample lookup shows the nearest original frequency and full round-trip finite value");
        dc = new DrawingContext(); chart.FakeRender(dc); var plot = PlotRecord(dc).Rect;
        double expectedX = plot.Left + plot.Width * .25;
        double expectedY = plot.Bottom - (-5 - chart.Viewport.YMin) / chart.Viewport.YSpan * plot.Height;
        Check(chart.SelectedFilterSample == 1 && dc.Lines.Exists(line => line.Dashed && line.Color.R == 0xA9
                && Near(line.Start.X, expectedX) && Near(line.End.X, expectedX)
                && Near(line.Start.Y, plot.Top) && Near(line.End.Y, plot.Bottom))
            && dc.EllipseRecords.Exists(e => e.Color.R == 0xA9 && Near(e.Center.X, expectedX) && Near(e.Center.Y, expectedY))
            && AnyText(all, "Frequency guide and finite point within current view"),
            "selected finite sample draws a frequency guide and ellipse at its original coordinates");
        nextSample.FakeClick();
        dc = new DrawingContext(); chart.FakeRender(dc);
        Check(chart.SelectedFilterSample == 2 && dc.Lines.Exists(line => line.Dashed && line.Color.R == 0xA9
                && Near(line.Start.X, plot.Left + plot.Width * .5))
            && !dc.EllipseRecords.Exists(e => e.Color.R == 0xA9) && !dc.NonFinitePoint
            && AnyText(all, "nonfinite value has no fabricated Y point"),
            "unknown sample draws only an X guide and never fabricates a Y point");
        Check(AnyText(all, "index 2 of 5 (zero-based): 2 Hz · NaN (unknown) dB"),
            "sample navigation does not skip or invent a value for an unknown gap");
        sampleInput.Text = "4"; find.FakeClick();
        Check(AnyText(all, "index 4 of 5 (zero-based): 4 Hz · +∞ dB") && !nextSample.IsEnabled,
            "sample lookup preserves positive infinity and disables movement past the last sample");
        sampleInput.Text = "-1"; find.FakeClick();
        Check(AnyText(all, "Query refused") && AnyText(all, "index 4 of 5") && !nextSample.IsEnabled,
            "outside-domain query refuses without changing the previous selection");
        sampleInput.Text = "NaN"; find.FakeClick();
        Check(AnyText(all, "Query refused") && AnyText(all, "index 4 of 5"),
            "NaN frequency query is refused and does not change the selection");
        previousSample.FakeClick();
        Check(AnyText(all, "index 3 of 5 (zero-based): 3 Hz · 0 dB") && !AnyText(all, "Query refused"),
            "previous sample changes exactly one index and clears the refusal notice");
        double cx = plot.Left + plot.Width * .5, cy = plot.Top + plot.Height * .5;
        chart.FakeRightDown(RightDown(cx, cy)); chart.FakeMove(RightMove(cx, cy - 240)); chart.FakeRightUp(RightUp(cx, cy - 240));
        dc = new DrawingContext(); chart.FakeRender(dc);
        Check(AnyText(all, "finite value outside current Y view") && dc.Lines.Exists(line => line.Color.R == 0xA9)
            && !dc.EllipseRecords.Exists(e => e.Color.R == 0xA9),
            "Y-clipped finite sample keeps its frequency guide but draws no fabricated visible point");
        fit.FakeClick();
        sampleInput.Text = "0"; find.FakeClick();
        Check(AnyText(all, "index 0 of 5 (zero-based): 0 Hz · −∞ dB") && !previousSample.IsEnabled,
            "negative infinity remains distinct and the first sample has no predecessor");
        zoom.FakeClick(); var old = chart.Viewport;
        dc = new DrawingContext(); chart.FakeRender(dc);
        Check(chart.SelectedFilterSample == 0 && AnyText(all, "Frequency outside current X view")
            && !dc.Lines.Exists(line => line.Color.R == 0xA9),
            "offscreen sample keeps its selection without a misleading guide");
        var other = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0, 4.0 }, new[] { 0.0, -1, -3, -2, 0 });
        bool kept = preview.ReplaceSnapshot(other, NativeFilterPreviewSource.SyntheticLab, "second fixture", true);
        Check(kept && Near(chart.Viewport.XMin, old.XMin) && Near(chart.Viewport.XMax, old.XMax)
            && ReferenceEquals(chart.SpectrumTrace, other.Trace) && AnyText(all, "custom view retained")
            && AnyText(all, "New values may be clipped"), "compatible refresh retains the exact view and discloses clipping");
        Check(AnyText(all, "New snapshot: sample selection cleared") && chart.SelectedFilterSample == -1
            && !previousSample.IsEnabled && !nextSample.IsEnabled,
            "successful replacement clears the old sample selection instead of relabelling it as a new sample");
        left.FakeClick(); Check(chart.NavigationMessage.Contains("View moved"), "preview navigation operates on its own chart");
        fit.FakeClick(); Check(chart.IsFullView, "preview Fit restores this snapshot's fit");
        zoom.FakeClick();
        var special = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0, 4.0 },
            new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, double.NaN, double.NaN });
        kept = preview.ReplaceSnapshot(special, NativeFilterPreviewSource.FilterDesignerSnapshot, "last design", true);
        Check(!kept && chart.IsFullView && Near(chart.Viewport.YMin, -120) && Near(chart.Viewport.YMax, 8)
            && AnyText(all, "No finite dB: default empty view, not a data floor")
            && AnyText(all, "SOURCE: FILTER DESIGNER · EXPLICIT SNAPSHOT"),
            "all-special snapshot refits to a disclosed empty view with no invented finite values");
        sampleInput.Text = "1"; find.FakeClick();
        var previous = chart.SpectrumTrace; old = chart.Viewport;
        bool badText = false, badSource = false, missing = false;
        try { preview.ReplaceSnapshot(other, NativeFilterPreviewSource.SyntheticLab, "bad\nlabel", true); }
        catch (ArgumentException) { badText = true; }
        try { preview.ReplaceSnapshot(other, (NativeFilterPreviewSource)99, "unknown", true); }
        catch (ArgumentException) { badSource = true; }
        try { preview.ReplaceSnapshot(null, NativeFilterPreviewSource.SyntheticLab, "missing", true); }
        catch (ArgumentException) { missing = true; }
        Check(badText && badSource && missing && ReferenceEquals(previous, chart.SpectrumTrace)
            && Near(chart.Viewport.XMin, old.XMin) && AnyText(all, "SOURCE: FILTER DESIGNER · EXPLICIT SNAPSHOT")
            && AnyText(all, "index 1 of 5 (zero-based): 1 Hz · −∞ dB"),
            "invalid source, description or snapshot cannot replace the prior displayed source, selection or view");

        chart.SetVisibleMask(0); dc = new DrawingContext(); chart.FakeRender(dc);
        Check(chart.SelectedFilterSample == 1 && !dc.Lines.Exists(line => line.Color.R == 0xA9)
            && !dc.EllipseRecords.Exists(e => e.Color.R == 0xA9),
            "a hidden response suppresses its selected guide without changing selection");
        chart.SetVisibleMask(1);
        Check(!chart.SelectFilterSample(-1) && !chart.SelectFilterSample(5) && chart.SelectedFilterSample == 1,
            "invalid sample indices leave the previous selected original sample unchanged");
        chart.SetSpectrum(new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog), -2, 2);
        Check(chart.SelectedFilterSample == -1 && !chart.SelectFilterSample(0),
            "response sample selection cannot leak to a different document mode");

        var lab = new NativeChartLabWindow(); var labItems = new List<UIElement>(); Collect((UIElement)lab.Content, labItems);
        var entry = FindButton(labItems, "Filter preview TEST");
        var mainChart = labItems.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var mainView = mainChart.Viewport; var last = Window.LastShown;
        if (entry != null) entry.FakeClick();
        var opened = Window.LastShown as NativeFilterPreviewWindow;
        Check(entry != null && opened != null && !ReferenceEquals(opened, last) && opened.IsShown
            && ReferenceEquals(opened.Owner, lab) && Near(mainChart.Viewport.XMin, mainView.XMin)
            && !mainChart.IsFilterResponse, "lab opens an owned independent synthetic preview without replacing its main view");
    }
}
