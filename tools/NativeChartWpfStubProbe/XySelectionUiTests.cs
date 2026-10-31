// Fake WPF tests for original sample picking and gesture coexistence, not Windows rendering.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XySelectionUiTests(List<UIElement> all, NativeChartSurface surface)
    {
        Button xy = FindButton(all, "XY gaps TEST"), analog = FindButton(all, "Analog clean"), fit = FindButton(all, "Fit view");
        xy.FakeClick(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        var trace = ChartLabSamples.XyWithGaps(); var view = surface.Viewport;
        double sx = plot.Left + (trace.XAt(0) - view.XMin) / view.XSpan * plot.Width;
        double sy = plot.Bottom - (trace.YAt(0) - view.YMin) / view.YSpan * plot.Height;
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy)); ctx = Render(surface);
        int index; double x, y;
        var selectedText = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null && ((TextBlock)e).Text.StartsWith("XY sample #")) as TextBlock;
        Check(surface.TryGetSelectedXySample(out index, out x, out y) && index == 0 && x == trace.XAt(0) && y == trace.YAt(0)
            && selectedText != null && selectedText.Text.Contains("original synthetic pair") && selectedText.Text.Contains("not a measurement"),
            "XY click selects and labels the original synthetic pair, not the crosshair");
        var ring = ctx.EllipseRecords.Find(e => e.HasPen && !e.HasFill && e.RadiusX == 5 && e.Color.R == 0xFF);
        Check(ring != null && Near(ring.Center.X, sx) && Near(ring.Center.Y, sy), "XY selected pair is visibly ringed at its original position");
        double otherX = plot.Left + (trace.XAt(200) - view.XMin) / view.XSpan * plot.Width;
        double otherY = plot.Bottom - (trace.YAt(200) - view.YMin) / view.YSpan * plot.Height;
        surface.FakeDown(Down(otherX, otherY));
        surface.FakeMove(Move(otherX + 80, otherY + 40, MouseButtonState.Pressed));
        surface.FakeUp(Up(otherX + 80, otherY + 40));
        Check(!surface.IsFullView && surface.TryGetSelectedXySample(out index, out x, out y) && index == 0,
            "XY left drag still pans and does not replace the selected pair");
        fit.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        surface.FakeRightDown(RightDown(sx, sy)); surface.FakeRightUp(RightUp(sx, sy));
        Check(surface.IsFullView && surface.TryGetSelectedXySample(out index, out x, out y) && index == 0,
            "XY right click does not select or change the view");
        surface.FakeDown(Down(plot.Left + 2, plot.Top + 2)); surface.FakeUp(Up(plot.Left + 2, plot.Top + 2));
        ctx = Render(surface);
        Check(!surface.TryGetSelectedXySample(out index, out x, out y)
            && ctx.EllipseRecords.Find(e => e.HasPen && !e.HasFill) == null,
            "XY blank click clears selection and marker rather than inventing a sample");
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        xy.FakeClick();
        Check(!surface.TryGetSelectedXySample(out index, out x, out y), "new XY snapshot clears selection");
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        analog.FakeClick();
        Check(!surface.TryGetSelectedXySample(out index, out x, out y), "return to Y–T clears the XY selection");
    }
}
