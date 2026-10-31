// Density view controls and rectangle drawing tested against fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyDensityUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button xy = FindButton(all, "XY gaps TEST"), analog = FindButton(all, "Analog clean");
        Button densityButton = FindButton(all, "XY view: TRACE"), mode = FindButton(all, "Analog: LINE");
        Button zoom = FindButton(all, "Zoom in +"), fit = FindButton(all, "Fit view");
        Check(densityButton != null && !densityButton.IsEnabled, "density control is disabled outside XY");
        if (densityButton == null || mode == null) return;
        xy.FakeClick(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        var fixture = ChartLabSamples.XyWithGaps(); var geometry = NativeXyProjection.Build(fixture, surface.Viewport);
        var expected = NativeXyDensity.Build(geometry);
        double sx = plot.Left + (fixture.XAt(0) - surface.Viewport.XMin) / surface.Viewport.XSpan * plot.Width;
        double sy = plot.Bottom - (fixture.YAt(0) - surface.Viewport.YMin) / surface.Viewport.YSpan * plot.Height;
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        densityButton.FakeClick(); ctx = Render(surface);
        int index; double x, y;
        Check(surface.IsXyDensity && densityButton.Content.ToString() == "XY view: DENSITY" && !mode.IsEnabled
            && surface.XyDensityVisiblePairs == 974 && surface.XyDensityOccupiedCells == expected.OccupiedCells
            && surface.XyDensityMaxCellCount == expected.MaxCellCount && surface.DisplaySegmentCount == 0
            && surface.DisplayPointCount == 0 && state.Text.Contains("DENSITY:")
            && state.Text.Contains("pairs/cell") && surface.TryGetSelectedXySample(out index, out x, out y) && index == 0,
            "XY density publishes accurate counts and preserves the real-sample selection");
        Check(ctx.CyanLines == 0 && ctx.RectangleRecords.Count == 2 + expected.OccupiedCells
            && ctx.EllipseRecords.Exists(r => r.HasPen && !r.HasFill) && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "XY density renders one colored rectangle per occupied cell, no line segments, and the selection ring");
        int wrongCells = 0; bool brightestAtMaximum = false;
        double cellWidth = plot.Width / NativeXyDensity.Columns, cellHeight = plot.Height / NativeXyDensity.Rows;
        for (int row = 0; row < NativeXyDensity.Rows; row++)
            for (int col = 0; col < NativeXyDensity.Columns; col++)
            {
                int count = expected.CountAt(col, row); if (count == 0) continue;
                double left = plot.Left + col * cellWidth, top = plot.Bottom - (row + 1) * cellHeight;
                var cell = ctx.RectangleRecords.Find(r => Near(r.Rect.Left, left) && Near(r.Rect.Top, top)
                    && Near(r.Rect.Width, cellWidth) && Near(r.Rect.Height, cellHeight));
                if (cell == null) wrongCells++;
                else if (count == expected.MaxCellCount && cell.Color.R == 0xB0 && cell.Color.G == 0xF3) brightestAtMaximum = true;
            }
        Check(wrongCells == 0 && brightestAtMaximum, "XY density rectangles match occupied cell positions and maximum uses brightest COOL color");
        Button palette = FindButton(all, "Palette: COOL");
        var originalColor = ctx.RectangleRecords[2].Color;
        palette.FakeClick(); var warm = Render(surface);
        Check(warm.RectangleRecords[2].Color.R != originalColor.R && surface.XyDensityVisiblePairs == expected.VisiblePairs,
            "density palette changes colors without changing counts");
        palette.FakeClick(); palette.FakeClick();
        var legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null && ((TextBlock)e).Text.StartsWith("XY DENSITY:")) as TextBlock;
        Check(legend != null && legend.Text.Contains("relative to the maximum") && legend.Text.Contains("Not a measurement"),
            "XY density legend states the relative count scale and measurement limitation");
        zoom.FakeClick(); ctx = Render(surface); expected = NativeXyDensity.Build(NativeXyProjection.Build(fixture, surface.Viewport));
        Check(!surface.IsFullView && surface.IsXyDensity && surface.XyDensityVisiblePairs == expected.VisiblePairs
            && surface.XyDensityOccupiedCells == expected.OccupiedCells && surface.XyDensityMaxCellCount == expected.MaxCellCount
            && ctx.RectangleRecords.Count == 2 + expected.OccupiedCells,
            "XY density is rebuilt for the new viewport without altering source pairs");
        fit.FakeClick(); densityButton.FakeClick(); ctx = Render(surface);
        Check(!surface.IsXyDensity && mode.IsEnabled && ctx.CyanLines == 971 && surface.XyDensityVisiblePairs == 0,
            "XY density toggles back to the original line view");
        densityButton.FakeClick(); xy.FakeClick();
        Check(!surface.IsXyDensity && densityButton.Content.ToString() == "XY view: TRACE", "new XY record resets density mode");
        densityButton.FakeClick(); analog.FakeClick();
        Check(!surface.IsXyDensity && !densityButton.IsEnabled && mode.IsEnabled, "return to Y–T clears and disables XY density");
    }
}
