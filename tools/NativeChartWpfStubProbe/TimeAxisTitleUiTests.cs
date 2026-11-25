// Actual native 2D control against fake WPF drawing records, not Windows rendering.
using System;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.App.Views;

internal static partial class Program
{
    private static bool RejectTimeTitle(NativeChartSurface chart, string text)
    {
        try { chart.SetTimeValueAxisTitle(text); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void TimeAxisTitleUiTests()
    {
        var chart = new NativeChartSurface(); chart.FakeResize(600, 400);
        var trace = new NativeTrace(new[] { 0.0, 1.0 }, new[] { -1.0, 1.0 }, null, NativeTraceMode.Analog);
        chart.SetTrace(trace, -2, 2);
        var before = Render(chart); var oldPlot = PlotRecord(before).Rect; var view = chart.Viewport;
        Check(before.Texts.Contains("Y (a.u.)"), "time value title defaults to honest arbitrary units");
        chart.FakeMove(Move(oldPlot.Left + oldPlot.Width * .5, oldPlot.Top + oldPlot.Height * .5, System.Windows.Input.MouseButtonState.Released));
        double oldPointer;
        Check(chart.TryGetPointerTime(out oldPointer), "axis-title fixture establishes a pointer in the old layout");
        chart.SetTimeValueAxisTitle("Signal value (source units)");
        var after = Render(chart); var newPlot = PlotRecord(after).Rect;
        var title = after.TextRecords.Find(r => r.Text == "Signal value (source units)");
        Check(title != null && title.Point.X > newPlot.Right && title.Point.X + title.Width <= 600
            && newPlot.Right < oldPlot.Right && SameView(view, chart.Viewport) && !chart.TryGetPointerTime(out oldPointer),
            "explicit time value title recomputes gutter and cancels stale pointer without changing data view");
        chart.ToggleValueAxisSide(); after = Render(chart); newPlot = PlotRecord(after).Rect;
        title = after.TextRecords.Find(r => r.Text == "Signal value (source units)");
        Check(title != null && title.Point.X >= 0 && title.Point.X + title.Width < newPlot.Left && SameView(view, chart.Viewport),
            "long source title stays in the left axis gutter without moving the viewport");
        Check(RejectTimeTitle(chart, null) && RejectTimeTitle(chart, "") && RejectTimeTitle(chart, " value ")
            && RejectTimeTitle(chart, "bad\nunit") && RejectTimeTitle(chart, new string('a', 49))
            && Render(chart).Texts.Contains("Signal value (source units)"),
            "invalid or multiline titles are rejected atomically and the previous title remains");
        chart.SetSpectrum(trace, -2, 2); after = Render(chart);
        Check(after.Texts.Contains("Level (dB)") && !after.Texts.Contains("Signal value (source units)"),
            "spectrum keeps its dB label instead of inheriting a time-domain unit");
        chart.SetFilterResponse(new NativeFilterResponse(new[] { 0.0, 1.0 }, new[] { -1.0, 0.0 }), -2, 2);
        Check(Render(chart).Texts.Contains("Magnitude (dB)"), "filter response retains its fixed dB title");
        NativeViewport xyView; NativeViewport.TryCreate(-2, 2, -2, 2, out xyView);
        chart.SetXyTrace(new NativeXyTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null), xyView);
        after = Render(chart);
        Check(after.Texts.Contains("Y (a.u.)") && !after.Texts.Contains("Signal value (source units)"),
            "XY mode does not inherit a time-domain title");
        chart.SetTrace(trace, -2, 2); after = Render(chart);
        Check(after.Texts.Contains("Signal value (source units)"),
            "explicit time title belongs to this display surface and returns for a later time trace");
        chart.SetTimeValueAxisTitle("Synthetic waveform amplitude in arbitrary units");
        chart.SetSpectrum(trace, -2, 2);
        chart.SetDenseAnalog(ChartLabSamples.DenseAnalogWithArtifacts(), -2, 2);
        after=Render(chart); newPlot=PlotRecord(after).Rect;
        int expectedBins=Math.Max(1,(int)Math.Min(NativeEnvelopeProjection.MaxBins,Math.Floor(newPlot.Width/2.0)));
        Check(chart.IsDense && chart.DenseBinCount==expectedBins,
            "switching spectrum to dense uses the incoming time-title gutter for bucket planning");
        chart.SetXyTrace(new NativeXyTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null), xyView);
        chart.ToggleValueAxisSide();
        chart.SetDenseAnalog(ChartLabSamples.DenseAnalogWithArtifacts(), -2, 2);
        after=Render(chart); newPlot=PlotRecord(after).Rect;
        expectedBins=Math.Max(1,(int)Math.Min(NativeEnvelopeProjection.MaxBins,Math.Floor(newPlot.Width/2.0)));
        Check(chart.IsDense && chart.DenseBinCount==expectedBins,
            "switching XY to dense with the other Y-axis side uses the new time layout");
    }
}
