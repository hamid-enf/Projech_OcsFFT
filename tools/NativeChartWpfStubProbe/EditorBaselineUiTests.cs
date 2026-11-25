// Baseline overlay and committed comparison through actual lab code, on fake WPF.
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
    private static bool EditorBaselineMatches(NativeChartSurface surface, NativeEditorSnapshot baseline,
        DrawingContext ctx, Rect plot)
    {
        List<NativeSegment> expected = NativeProjection.Build(surface.EditorTransform.DisplayTrace(baseline), surface.Viewport);
        var actual = ctx.Lines.FindAll(l => l.Color.R == 0xA5 && l.Color.G == 0xA7 && l.Color.B == 0xB1);
        if (actual.Count != expected.Count) return false;
        for (int i = 0; i < expected.Count; i++)
            if (!actual[i].Dashed || !Near(actual[i].Start.X, plot.Left + expected[i].X0 * plot.Width)
                || !Near(actual[i].Start.Y, plot.Bottom - expected[i].Y0 * plot.Height)
                || !Near(actual[i].End.X, plot.Left + expected[i].X1 * plot.Width)
                || !Near(actual[i].End.Y, plot.Bottom - expected[i].Y1 * plot.Height)) return false;
        return !ctx.NonFinitePoint && ctx.ClipDepth == 0;
    }

    private static void EditorBaselineUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Editor TEST"), analog = FindButton(all, "Analog clean");
        Button draw = FindButton(all, "Editor: NAV"), undo = FindButton(all, "Undo 0/16"), redo = FindButton(all, "Redo 0");
        Button baselineButton = FindButton(all, "Baseline: OFF"), scale = FindButton(all, "Editor scale: 1x");
        Button offset = FindButton(all, "Editor offset: 0"), invert = FindButton(all, "Editor invert: OFF");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(demo != null && analog != null && draw != null && undo != null && redo != null && baselineButton != null
            && scale != null && offset != null && invert != null && surface != null, "baseline controls and test fixture exist");
        if (demo == null || analog == null || draw == null || undo == null || redo == null || baselineButton == null
            || scale == null || offset == null || invert == null || surface == null) return;
        Check(!baselineButton.IsEnabled && !surface.EditorBaselineEnabled, "baseline control defaults off outside editor");
        demo.FakeClick(); var baseline = surface.EditorSnapshot; NativeViewport view = surface.Viewport;
        var compare = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Changed: 0 finite samples")) as TextBlock;
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        Check(compare != null && compare.Visibility == Visibility.Visible && compare.Text.Contains("draft excluded")
            && compare.Text.Contains("Baseline: hidden") && baselineButton.IsEnabled
            && surface.EditorBaselineChangedSamples == 0 && !surface.EditorBaselineEnabled
            && !ctx.Lines.Exists(l => l.Color.R == 0xA5 && l.Color.G == 0xA7),
            "fresh editor displays zero committed changes and no baseline line");
        if (compare == null) { window.FakeClose(); return; }
        bool observed = false, coherent = true;
        EventHandler callback = delegate
        {
            observed = true;
            if (!surface.EditorBaselineEnabled || !compare.Text.Contains("dashed gray")
                || baselineButton.Content.ToString() != "Baseline: ON" || !SameView(view, surface.Viewport)
                || !ReferenceEquals(baseline, surface.EditorSnapshot)) coherent = false;
        };
        surface.ViewportChanged += callback; baselineButton.FakeClick(); surface.ViewportChanged -= callback;
        ctx = Render(surface);
        int firstBase = ctx.Lines.FindIndex(l => l.Color.R == 0xA5 && l.Color.G == 0xA7);
        int firstCurrent = ctx.Lines.FindIndex(l => l.Color.R == 0x57 && l.Color.G == 0xD5);
        Check(observed && coherent && surface.EditorBaselineEnabled && ctx.Lines.FindAll(l => l.Color.R == 0xA5 && l.Color.G == 0xA7).Count == 243
            && firstBase >= 0 && firstBase < firstCurrent && EditorBaselineMatches(surface, baseline, ctx, plot),
            "original baseline draws as dashed gray behind current trace with gap and seam retained");
        draw.FakeClick();
        double x0 = EditorPx(plot, view, 30.0 / 256), x1 = EditorPx(plot, view, 60.0 / 256);
        double y0 = EditorPy(plot, view, -.8), y1 = EditorPy(plot, view, .8);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        ctx = Render(surface);
        Check(surface.EditorPreviewVisible && ReferenceEquals(baseline, surface.EditorSnapshot)
            && surface.EditorBaselineChangedSamples == 0 && compare.Text.Contains("Changed: 0")
            && EditorBaselineMatches(surface, baseline, ctx, plot),
            "preview changes neither baseline geometry nor committed comparison count");
        surface.FakeUp(Up(x1, y1)); var edited = surface.EditorSnapshot;
        Check(!ReferenceEquals(baseline, edited) && surface.EditorBaselineChangedSamples == 31
            && compare.Text.Contains("Changed: 31 finite samples") && SameView(view, surface.Viewport)
            && EditorBaselineMatches(surface, baseline, Render(surface), plot),
            "committed stroke updates count while original overlay and view remain fixed");
        undo.FakeClick();
        Check(ReferenceEquals(baseline, surface.EditorSnapshot) && surface.EditorBaselineChangedSamples == 0
            && compare.Text.Contains("Changed: 0") && surface.EditorBaselineEnabled,
            "undo returns changed count to zero without hiding baseline");
        redo.FakeClick();
        Check(ReferenceEquals(edited, surface.EditorSnapshot) && surface.EditorBaselineChangedSamples == 31
            && compare.Text.Contains("Changed: 31") && surface.EditorBaselineEnabled,
            "redo restores comparison count without replacing the original baseline");
        scale.FakeClick(); offset.FakeClick(); invert.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(surface.EditorBaselineChangedSamples == 31 && ReferenceEquals(edited, surface.EditorSnapshot)
            && EditorBaselineMatches(surface, baseline, ctx, plot),
            "baseline and current trace both follow active scale, offset and inversion without raw edits");
        draw.FakeClick();
        double cx = plot.Left + plot.Width * .5, cy = plot.Top + plot.Height * .5;
        surface.FakeDown(Down(cx, cy)); surface.FakeMove(Move(cx + 45, cy + 35, MouseButtonState.Pressed));
        surface.FakeUp(Up(cx + 45, cy + 35));
        NativeViewport panned = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(!SameView(view, panned) && surface.EditorBaselineChangedSamples == 31
            && EditorBaselineMatches(surface, baseline, ctx, plot), "left pan reprojects baseline in both axes");
        cx = plot.Left + plot.Width * .5; cy = plot.Top + plot.Height * .5;
        surface.FakeRightDown(RightDown(cx, cy)); surface.FakeMove(RightMove(cx + 70, cy - 70)); surface.FakeRightUp(RightUp(cx + 70, cy - 70));
        ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(surface.Viewport.XSpan < panned.XSpan && surface.Viewport.YSpan < panned.YSpan
            && EditorBaselineMatches(surface, baseline, ctx, plot), "right drag reprojects baseline during two-axis zoom");
        surface.SetVisibleMask(0); ctx = Render(surface);
        Check(surface.EditorBaselineEnabled && surface.EditorBaselineChangedSamples == 31
            && compare.Text.Contains("series hidden") && !ctx.Lines.Exists(l => l.Color.R == 0xA5 && l.Color.G == 0xA7),
            "hiding the series also hides baseline without losing the toggle or comparison");
        surface.SetVisibleMask(1); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(compare.Text.Contains("dashed gray") && EditorBaselineMatches(surface, baseline, ctx, plot),
            "showing series again rebuilds the original baseline at the current view");
        surface.CycleAnalogRenderMode(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        Check(surface.AnalogRenderMode == NativeAnalogRenderMode.Points && ctx.CyanLines == 0
            && ctx.EllipseRecords.Count > 0 && EditorBaselineMatches(surface, baseline, ctx, plot),
            "baseline remains dashed while the current table uses points mode");
        view = surface.Viewport; baselineButton.FakeClick(); ctx = Render(surface);
        Check(!surface.EditorBaselineEnabled && compare.Text.Contains("Baseline: hidden")
            && !ctx.Lines.Exists(l => l.Color.R == 0xA5 && l.Color.G == 0xA7)
            && surface.EditorBaselineChangedSamples == 31 && SameView(view, surface.Viewport),
            "baseline can be hidden without clearing changes, history or viewport");
        surface.Fit(); draw.FakeClick(); ctx = Render(surface); plot = PlotRecord(ctx).Rect; view = surface.Viewport;
        x0 = EditorPx(plot, view, 70.0 / 256); x1 = EditorPx(plot, view, 90.0 / 256);
        y0 = EditorPy(plot, view, 0); y1 = EditorPy(plot, view, .2);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        Check(surface.EditorPreviewVisible, "valid draft exists before toggling the baseline");
        baselineButton.FakeClick();
        Check(surface.EditorBaselineEnabled && !surface.EditorPreviewVisible && !surface.IsMouseCaptured
            && ReferenceEquals(edited, surface.EditorSnapshot) && surface.EditorBaselineChangedSamples == 31,
            "changing baseline visibility cancels draft without committing it");
        analog.FakeClick();
        Check(!surface.EditorBaselineEnabled && surface.EditorBaselineChangedSamples == 0 && !baselineButton.IsEnabled
            && compare.Visibility == Visibility.Collapsed, "fixture switch clears and hides baseline and comparison");
        demo.FakeClick();
        Check(!surface.EditorBaselineEnabled && surface.EditorBaselineChangedSamples == 0
            && baselineButton.Content.ToString() == "Baseline: OFF" && compare.Text.Contains("Changed: 0"),
            "reopening creates a new baseline with zero changes");
        window.FakeClose();
    }
}
