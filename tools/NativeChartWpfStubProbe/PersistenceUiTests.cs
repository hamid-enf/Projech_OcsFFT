// Actual surface/lab event and draw commands with fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void PersistenceUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button demo = FindButton(all, "Persistence TEST"), analog = FindButton(all, "Analog clean");
        Button mode = all.Find(e => e is Button && ((Button)e).Content.ToString().StartsWith("Analog:")) as Button;
        Check(demo != null && mode != null, "persistence demo and analog style controls exist");
        if (demo == null || mode == null) return;
        demo.FakeClick();
        if (surface.TimeCursorsVisible) surface.ToggleTimeCursors();
        if (surface.ValueCursorsVisible) surface.ToggleValueCursors();
        var h = new NativePersistenceHistory().Append(ChartLabSamples.PersistenceSweep(0), 0);
        var expected = NativePersistenceMap.Build(h, surface.Viewport, 0, 1);
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        Check(surface.IsPersistence && surface.IsFullView && surface.PersistenceFrameCount == 1
            && surface.PersistenceVisibleCells == expected.VisibleCells && surface.PersistenceGapColumns == expected.GapColumns
            && surface.PersistenceMaskedSamples == expected.MaskedSamples && state.Text.Contains("PERSISTENCE:")
            && state.Text.Contains("gap columns") && !mode.IsEnabled,
            "persistence fixture publishes bounded counts and disables incompatible analog style");
        Check(ctx.RectangleRecords.Count == 2 + expected.VisibleCells + expected.GapColumns
            && ctx.CyanLines == 0 && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "persistence draws only cells and conservative gap bands with balanced clip");
        int wrong = 0; double width = plot.Width / 64, height = plot.Height / 48;
        for (int col = 0; col < 64; col++)
        {
            if (expected.GapAt(col))
            {
                if (!ctx.RectangleRecords.Exists(r => Near(r.Rect.Left, plot.Left + col * width)
                    && Near(r.Rect.Top, plot.Top) && Near(r.Rect.Width, width) && Near(r.Rect.Height, plot.Height))) wrong++;
                continue;
            }
            for (int row = 0; row < 48; row++) if (NativePersistenceMap.Level(expected.WeightAt(col, row)) != 0)
                if (!ctx.RectangleRecords.Exists(r => Near(r.Rect.Left, plot.Left + col * width)
                    && Near(r.Rect.Top, plot.Bottom - (row + 1) * height)
                    && Near(r.Rect.Width, width) && Near(r.Rect.Height, height))) wrong++;
        }
        Check(wrong == 0, "persistence cells and masks occupy their correct screen rectangles");
        var legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Timed synthetic sample hits")) as TextBlock;
        Check(legend != null && legend.Text.Contains("may hide valid samples") && legend.Text.Contains("not a measurement"),
            "persistence legend discloses conservative mask and display-only meaning");
        double x = plot.Left + plot.Width * .5, y = plot.Top + plot.Height * .5;
        NativeViewport before = surface.Viewport;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x + 40, y + 30, System.Windows.Input.MouseButtonState.Pressed));
        surface.FakeUp(Up(x + 40, y + 30));
        expected = NativePersistenceMap.Build(h, surface.Viewport, 0, 1);
        Check(surface.Viewport.XMin < before.XMin && surface.Viewport.YMin > before.YMin
            && surface.PersistenceFrameCount == 1 && surface.PersistenceVisibleCells == expected.VisibleCells
            && surface.PersistenceGapColumns == expected.GapColumns,
            "left drag reprojects retained persistence in X/Y without clearing history");
        FindButton(all, "Fit view").FakeClick(); before = surface.Viewport;
        ctx = Render(surface); plot = PlotRecord(ctx).Rect; x = plot.Left + plot.Width * .5; y = plot.Top + plot.Height * .5;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x + 90, y - 90)); surface.FakeRightUp(RightUp(x + 90, y - 90));
        expected = NativePersistenceMap.Build(h, surface.Viewport, 0, 1);
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YSpan < before.YSpan
            && surface.PersistenceVisibleCells == expected.VisibleCells && surface.PersistenceFrameCount == 1,
            "right/up drag zooms both persistence axes and reprojects the same snapshots");
        bool refused = false; before = surface.Viewport;
        try { surface.SetPersistence(h, before, -1, 1); } catch (ArgumentException) { refused = true; }
        Check(refused && surface.IsPersistence && surface.PersistenceFrameCount == 1
            && Near(before.XMin, surface.Viewport.XMin) && Near(before.YMax, surface.Viewport.YMax),
            "invalid persistence replacement leaves current state and viewport intact");
        analog.FakeClick(); ctx = Render(surface);
        Check(!surface.IsPersistence && mode.IsEnabled && surface.DisplaySegmentCount == 1024
            && ctx.CyanLines == 1024 && surface.PersistenceFrameCount == 0,
            "leaving persistence restores analog line and clears the display history");
    }
}
