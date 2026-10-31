// Persistence cell selection with actual handlers and fake drawing commands.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void PersistenceSelectionUiTests()
    {
        double now = 0;
        var window = new NativeChartLabWindow(() => now); var timer = DispatcherTimer.LastCreated;
        var all = new List<UIElement>(); Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Persistence TEST"), analog = FindButton(all, "Analog clean");
        Button input = FindButton(all, "Sweeps: STOPPED"), clear = FindButton(all, "Clear persistence");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        if (demo == null || analog == null || input == null || clear == null || surface == null) { Check(false, "selection controls available"); return; }
        demo.FakeClick(); input.FakeClick();
        var text = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Persistence cell:")) as TextBlock;
        Check(text != null && text.Visibility == Visibility.Visible && text.Text.Contains("click a bin")
            && text.Text.Contains("not a measurement"), "cell inspector explains selection and measurement limitation");
        if (text == null) return;
        var h = new NativePersistenceHistory().Append(ChartLabSamples.PersistenceSweep(0), 0);
        var map = NativePersistenceMap.Build(h, surface.Viewport, 0, 1);
        int targetCol = -1, targetRow = -1, gapCol = -1, emptyCol = -1, emptyRow = -1;
        for (int c = 0; c < 64; c++)
        {
            if (map.GapAt(c)) { if (gapCol < 0) gapCol = c; continue; }
            for (int r = 0; r < 48; r++)
            {
                if (targetCol < 0 && map.WeightAt(c, r) > 0) { targetCol = c; targetRow = r; }
                if (emptyCol < 0 && map.WeightAt(c, r) == 0) { emptyCol = c; emptyRow = r; }
            }
        }
        Check(targetCol >= 0 && gapCol >= 0 && emptyCol >= 0, "fixture offers occupied, masked and empty cells");
        if (targetCol < 0 || gapCol < 0 || emptyCol < 0) return;
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double px = plot.Left + (targetCol + .5) * plot.Width / 64, py = plot.Bottom - (targetRow + .5) * plot.Height / 48;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py));
        int col, row; double weight; bool gap;
        ctx = Render(surface);
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap)
            && col == targetCol && row == targetRow && !gap && Near(weight, map.WeightAt(col, row))
            && text.Text.Contains("weighted hits") && text.Text.Contains("display bin, not a measurement")
            && text.Text.Contains(" s · Y ") && text.Text.Contains(" a.u."),
            "cell click selects actual weighted hits and exposes bounded time/Y coordinates");
        var outline = ctx.Lines.FindAll(l => l.Color.R == 0xFF && l.Color.G == 0xDE && l.Color.B == 0x72);
        Check(outline.Count == 4 && outline.Exists(l => Near(l.Start.X, plot.Left + targetCol * plot.Width / 64)
            && Near(l.Start.Y, plot.Bottom - (targetRow + 1) * plot.Height / 48)),
            "selected bin has a four-edge visible outline in its proper cell");
        now = 2; timer.FakeTick(); map = NativePersistenceMap.Build(h, surface.Viewport, now, 1);
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap)
            && col == targetCol && row == targetRow && Near(weight, map.WeightAt(col, row))
            && text.Text.Contains(weight.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)),
            "same-view timer refresh preserves selection and updates the weighted readout");
        px = plot.Left + (gapCol + .5) * plot.Width / 64; py = plot.Top + .5 * plot.Height;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && col == gapCol && gap
            && double.IsNaN(weight) && text.Text.Contains("MASKED GAP (weight unknown)") && !text.Text.Contains("weighted hits"),
            "masked column reports unknown instead of inventing a zero count");
        px = plot.Left + (emptyCol + .5) * plot.Width / 64; py = plot.Bottom - (emptyRow + .5) * plot.Height / 48;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap)
            && col == emptyCol && row == emptyRow && !gap && weight == 0 && text.Text.Contains("weighted hits 0"),
            "empty unmasked cell is inspectable without fabricating a sample");
        surface.FakeRightDown(RightDown(px, py)); surface.FakeRightUp(RightUp(px, py));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && col == emptyCol && row == emptyRow,
            "right click without drag neither selects nor zooms");
        surface.FakeDown(Down(plot.Left - 5, plot.Top - 5)); surface.FakeUp(Up(plot.Left - 5, plot.Top - 5));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && col == emptyCol,
            "outside clicks do not steal the selected cell");
        surface.ToggleTimeCursors();
        double cursorX = plot.Left + .4 * plot.Width;
        surface.FakeDown(Down(cursorX, plot.Top + 20)); surface.FakeUp(Up(cursorX, plot.Top + 20));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && col == emptyCol
            && text.Text.Contains("weighted hits"), "cursor click does not steal bin selection or hide its readout");
        surface.ToggleTimeCursors();
        NativeViewport before = surface.Viewport;
        surface.FakeDown(Down(px, py)); surface.FakeMove(Move(px + 40, py + 30, System.Windows.Input.MouseButtonState.Pressed));
        surface.FakeUp(Up(px + 40, py + 30));
        Check(surface.Viewport.XMin < before.XMin && surface.Viewport.YMin > before.YMin
            && !surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && text.Text.Contains("click a bin"),
            "left pan clears selection because cell bounds changed");
        surface.Fit(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        px = plot.Left + (gapCol + .5) * plot.Width / 64; py = plot.Top + .5 * plot.Height;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py)); clear.FakeClick();
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && !gap && weight == 0
            && text.Text.Contains("weighted hits 0") && surface.PersistenceFrameCount == 0,
            "clearing history updates selected gap to an empty unmasked display bin");
        surface.FakeRightDown(RightDown(px, py)); surface.FakeMove(RightMove(px + 80, py - 80)); surface.FakeRightUp(RightUp(px + 80, py - 80));
        Check(!surface.TryGetPersistenceSelection(out col, out row, out weight, out gap), "right zoom clears stale bin selection");
        ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        px = plot.Left + .2 * plot.Width; py = plot.Top + .2 * plot.Height;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py));
        Check(surface.TryGetPersistenceSelection(out col, out row, out weight, out gap), "cell can be selected after zoom");
        analog.FakeClick();
        Check(!surface.TryGetPersistenceSelection(out col, out row, out weight, out gap)
            && text.Visibility == Visibility.Collapsed, "switching record clears and hides cell inspector");
        demo.FakeClick();
        Check(!surface.TryGetPersistenceSelection(out col, out row, out weight, out gap) && text.Text.Contains("click a bin"),
            "an old cell never reappears when persistence is reopened at the same viewport");
        window.FakeClose();
    }
}
