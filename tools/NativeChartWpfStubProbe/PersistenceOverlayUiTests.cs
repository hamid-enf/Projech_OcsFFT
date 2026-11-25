// Latest-sweep overlay wiring and draw ordering using fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void PersistenceOverlayUiTests()
    {
        double now = 0;
        var window = new NativeChartLabWindow(() => now); var timer = DispatcherTimer.LastCreated;
        var all = new List<UIElement>(); Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Persistence TEST"), analog = FindButton(all, "Analog clean");
        Button overlayButton = FindButton(all, "Latest points: OFF"), input = FindButton(all, "Sweeps: STOPPED");
        Button clear = FindButton(all, "Clear persistence");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var state = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.Contains("Analog CLEAN")) as TextBlock;
        Check(overlayButton != null && !overlayButton.IsEnabled, "latest overlay control is disabled outside persistence");
        if (demo == null || analog == null || overlayButton == null || input == null || clear == null || surface == null || state == null) return;
        demo.FakeClick();
        var h = new NativePersistenceHistory().Append(ChartLabSamples.PersistenceSweep(0), 0);
        var map = NativePersistenceMap.Build(h, surface.Viewport, 0, 1); var expected = map.BuildLatestOverlay();
        Check(overlayButton.IsEnabled && !surface.PersistenceOverlayEnabled && surface.PersistenceOverlayPoints == 0
            && Render(surface).EllipseRecords.Count == 0, "latest overlay defaults to OFF without drawing points");
        overlayButton.FakeClick(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        Check(surface.PersistenceOverlayEnabled && overlayButton.Content.ToString() == "Latest points: ON"
            && surface.PersistenceOverlayPoints == expected.Count && surface.PersistenceOverlayMasked == expected.Masked
            && expected.Count > 0 && expected.Masked > 0 && ctx.EllipseRecords.Count == expected.Count
            && state.Text.Contains("latest ") && state.Text.Contains("points (") && ctx.CyanLines == 0,
            "overlay draws only latest unmasked original points and reports masked count");
        int mismatch = 0, lastEllipseSequence = 0;
        for (int i = 0; i < expected.Count; i++)
        {
            var point = expected.PointAt(i); var actual = ctx.EllipseRecords[i];
            int col = Math.Min(63, (int)(point.X * 64));
            if (map.GapAt(col) || !Near(actual.Center.X, plot.Left + point.X * plot.Width)
                || !Near(actual.Center.Y, plot.Bottom - point.Y * plot.Height)
                || actual.Color.R != 0xFF || actual.Color.G != 0xED || actual.Color.B != 0xCB
                || !actual.HasFill || actual.HasPen || !Near(actual.RadiusX, 1.5)) mismatch++;
            lastEllipseSequence = Math.Max(lastEllipseSequence, actual.Sequence);
        }
        Check(mismatch == 0 && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "every overlay glyph maps to an unmasked finite original sample with balanced clipping");
        int gapsCoveredAfterPoints = 0; double width = plot.Width / 64;
        for (int col = 0; col < 64; col++) if (map.GapAt(col))
            if (ctx.RectangleRecords.Exists(r => r.Sequence > lastEllipseSequence
                && r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31
                && Near(r.Rect.Left, plot.Left + col * width) && Near(r.Rect.Height, plot.Height))) gapsCoveredAfterPoints++;
        Check(gapsCoveredAfterPoints == map.GapColumns,
            "opaque gap bands are painted after points so glyph radius cannot bleed into masked columns");
        var legend = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Timed synthetic sample hits")) as TextBlock;
        Check(legend != null && legend.Text.Contains("latest retained synthetic sweep only")
            && legend.Text.Contains("they do not fade") && legend.Text.Contains("masked columns stay hidden"),
            "overlay legend distinguishes static latest points from decaying persistence");
        now = .2; timer.FakeTick(); h = h.Append(ChartLabSamples.PersistenceSweep(1), .2);
        map = NativePersistenceMap.Build(h, surface.Viewport, now, 1); expected = map.BuildLatestOverlay();
        ctx = Render(surface); plot = PlotRecord(ctx).Rect; mismatch = 0;
        for (int i = 0; i < expected.Count && i < ctx.EllipseRecords.Count; i++)
        {
            NativeSamplePoint point = expected.PointAt(i); var actual = ctx.EllipseRecords[i];
            if (!Near(actual.Center.X, plot.Left + point.X * plot.Width)
                || !Near(actual.Center.Y, plot.Bottom - point.Y * plot.Height)) mismatch++;
        }
        Check(surface.PersistenceFrameCount == 2 && surface.PersistenceOverlayPoints == expected.Count
            && surface.PersistenceOverlayMasked == expected.Masked && ctx.EllipseRecords.Count == expected.Count && mismatch == 0,
            "new synthetic sweep updates every overlay glyph atomically with its corresponding map");
        input.FakeClick(); now = 20.2; timer.FakeTick();
        Check(surface.PersistenceVisibleCells == 0 && surface.PersistenceOverlayPoints == expected.Count
            && surface.PersistenceFrameCount == 2 && Render(surface).EllipseRecords.Count == expected.Count,
            "held latest samples remain visible even after weighted history fades");
        var before = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        double px = plot.Left + .25 * plot.Width, py = plot.Top + .25 * plot.Height;
        surface.FakeRightDown(RightDown(px, py)); surface.FakeMove(RightMove(px + 80, py - 60)); surface.FakeRightUp(RightUp(px + 80, py - 60));
        map = NativePersistenceMap.Build(h, surface.Viewport, now, 1); expected = map.BuildLatestOverlay();
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YSpan < before.YSpan
            && surface.PersistenceOverlayPoints == expected.Count && surface.PersistenceOverlayMasked == expected.Masked
            && Render(surface).EllipseRecords.Count == expected.Count, "zoom reprojects latest points and masks in the new view");
        ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        px = plot.Left + .2 * plot.Width; py = plot.Top + .3 * plot.Height;
        surface.FakeDown(Down(px, py)); surface.FakeUp(Up(px, py));
        int selectedColumn, selectedRow; double weight; bool gap;
        bool hadSelection = surface.TryGetPersistenceSelection(out selectedColumn, out selectedRow, out weight, out gap);
        overlayButton.FakeClick();
        Check(hadSelection && !surface.PersistenceOverlayEnabled && surface.PersistenceOverlayPoints == 0
            && surface.TryGetPersistenceSelection(out selectedColumn, out selectedRow, out weight, out gap)
            && Render(surface).EllipseRecords.Count == 0, "overlay toggle preserves view and cell selection");
        overlayButton.FakeClick(); clear.FakeClick();
        Check(surface.PersistenceOverlayEnabled && surface.PersistenceFrameCount == 0
            && surface.PersistenceOverlayPoints == 0 && surface.PersistenceOverlayMasked == 0
            && Render(surface).EllipseRecords.Count == 0, "clearing retained history leaves overlay enabled but empty");
        analog.FakeClick(); demo.FakeClick();
        Check(!surface.PersistenceOverlayEnabled && overlayButton.Content.ToString() == "Latest points: OFF"
            && surface.PersistenceFrameCount == 1, "new persistence record resets latest overlay to OFF");
        window.FakeClose();
    }
}
