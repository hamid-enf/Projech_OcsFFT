// Display arithmetic, inverse pencil and readout through the actual lab on fake WPF.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EditorTransformUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Editor TEST"), analog = FindButton(all, "Analog clean");
        Button draw = FindButton(all, "Editor: NAV"), undo = FindButton(all, "Undo 0/16"), redo = FindButton(all, "Redo 0");
        Button scale = FindButton(all, "Editor scale: 1x"), offset = FindButton(all, "Editor offset: 0"), invert = FindButton(all, "Editor invert: OFF");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(demo != null && analog != null && draw != null && undo != null && redo != null
            && scale != null && offset != null && invert != null && surface != null, "editor transform controls exist");
        if (demo == null || analog == null || draw == null || undo == null || redo == null
            || scale == null || offset == null || invert == null || surface == null) return;
        Check(!scale.IsEnabled && !offset.IsEnabled && !invert.IsEnabled, "transform controls are unavailable outside editor");
        demo.FakeClick(); surface.PanLeft();
        var original = surface.EditorSnapshot; NativeViewport view = surface.Viewport;
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double sx = EditorPx(plot, view, 20.0 / 256), sy = EditorPy(plot, view, 0);
        surface.FakeDown(Down(sx, sy)); surface.FakeUp(Up(sx, sy));
        var text = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Editor sample #20")) as TextBlock;
        int selected; double time, raw;
        Check(text != null && surface.TryGetSelectedEditorSample(out selected, out time, out raw) && selected == 20,
            "sample selected before changing display law");
        if (text == null) { window.FakeClose(); return; }
        bool callbackSeen = false, callbackConsistent = true;
        EventHandler observe = delegate
        {
            callbackSeen = true;
            int i; double x, y;
            if (!surface.IsEditor || !ReferenceEquals(original, surface.EditorSnapshot)
                || !SameView(view, surface.Viewport) || !surface.TryGetSelectedEditorSample(out i, out x, out y) || i != 20
                || !text.Text.Contains("shown " + surface.EditorTransform.ToDisplay(y).ToString("G6", CultureInfo.InvariantCulture)))
                callbackConsistent = false;
        };
        surface.ViewportChanged += observe;
        scale.FakeClick(); offset.FakeClick(); invert.FakeClick();
        surface.ViewportChanged -= observe;
        Check(callbackSeen && callbackConsistent && scale.IsEnabled && scale.Content.ToString() == "Editor scale: 0.5x"
            && offset.Content.ToString() == "Editor offset: +0.1" && invert.Content.ToString() == "Editor invert: ON"
            && Near(surface.EditorTransform.Scale, .5) && Near(surface.EditorTransform.Offset, .1) && surface.EditorTransform.Inverted
            && surface.EditorUndoDepth == 0 && surface.EditorRedoDepth == 0 && ReferenceEquals(original, surface.EditorSnapshot),
            "display transform updates atomically with selection, table, viewport and history unchanged");
        ctx = Render(surface); plot = PlotRecord(ctx).Rect; surface.TryGetSelectedEditorSample(out selected, out time, out raw);
        double displayed = -.5 * raw + .1;
        Check(text.Text.Contains("stored " + raw.ToString("G6", CultureInfo.InvariantCulture))
            && text.Text.Contains("shown " + displayed.ToString("G6", CultureInfo.InvariantCulture))
            && ctx.EllipseRecords.Exists(e => e.HasPen && Near(e.Center.X, sx) && Near(e.Center.Y, EditorPy(plot, view, displayed))),
            "selected marker and readout distinguish transformed display from stored sample");
        var expected = NativeProjection.Build(surface.EditorTransform.DisplayTrace(original), view);
        var lines = ctx.Lines.FindAll(l => l.Color.R == 0x57 && l.Color.G == 0xD5);
        int mismatch = expected.Count == lines.Count ? 0 : 1;
        for (int i = 0; i < Math.Min(expected.Count, lines.Count); i++)
            if (!Near(lines[i].Start.X, plot.Left + expected[i].X0 * plot.Width)
                || !Near(lines[i].Start.Y, plot.Bottom - expected[i].Y0 * plot.Height)
                || !Near(lines[i].End.X, plot.Left + expected[i].X1 * plot.Width)
                || !Near(lines[i].End.Y, plot.Bottom - expected[i].Y1 * plot.Height)) mismatch++;
        Check(expected.Count > 100 && mismatch == 0 && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "every visible editor line is projected from transformed samples with balanced clipping");
        draw.FakeClick();
        double x0 = EditorPx(plot, view, 30.0 / 256), x1 = EditorPx(plot, view, 60.0 / 256);
        double y0 = EditorPy(plot, view, .35), y1 = EditorPy(plot, view, -.15);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        ctx = Render(surface);
        Check(surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot)
            && ctx.Lines.Exists(l => l.Color.R == 0xFF && l.Color.G == 0xD7 && l.Color.B == 0x6A
                && Near(l.Start.X, x0) && Near(l.Start.Y, y0)),
            "transformed pencil preview follows the displayed pointer before committing");
        surface.FakeUp(Up(x1, y1)); var edited = surface.EditorSnapshot;
        Check(!ReferenceEquals(original, edited) && Near(edited.Trace.YAt(30), -.5)
            && Near(edited.Trace.YAt(45), 0) && Near(edited.Trace.YAt(60), .5)
            && Near(surface.EditorTransform.ToDisplay(edited.Trace.YAt(30)), .35)
            && Near(surface.EditorTransform.ToDisplay(edited.Trace.YAt(60)), -.15)
            && surface.EditorUndoDepth == 1 && SameView(view, surface.Viewport),
            "inverse pencil writes raw endpoints and interpolation, and commits one history entry");
        ctx = Render(surface);
        Check(ctx.Lines.Exists(l => l.Color.R == 0x57 && l.Color.G == 0xD5
            && Near(l.Start.X, x0) && Near(l.Start.Y, y0)),
            "committed editor geometry still uses the active display transform");
        double invalid = EditorPy(plot, view, .7); // transformed authoring envelope is [-.4, .6]
        surface.FakeDown(Down(x0, invalid)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        Check(ReferenceEquals(edited, surface.EditorSnapshot) && surface.EditorUndoDepth == 1 && !surface.EditorPreviewVisible,
            "display input outside the inverse envelope is refused, not clamped into a raw sample");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, invalid, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, invalid));
        Check(ReferenceEquals(edited, surface.EditorSnapshot) && surface.EditorUndoDepth == 1,
            "an out-of-envelope stroke endpoint cannot modify the table or history");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        Check(surface.EditorPreviewVisible, "a new valid draft exists before transform change");
        invert.FakeClick();
        Check(!surface.EditorPreviewVisible && !surface.IsMouseCaptured && ReferenceEquals(edited, surface.EditorSnapshot)
            && surface.EditorUndoDepth == 1 && !surface.EditorTransform.Inverted && SameView(view, surface.Viewport),
            "changing transform cancels a draft without committing or changing view/history");
        undo.FakeClick();
        Check(ReferenceEquals(original, surface.EditorSnapshot) && surface.EditorRedoDepth == 1
            && Near(surface.EditorTransform.Scale, .5) && Near(surface.EditorTransform.Offset, .1),
            "undo changes the raw table but preserves the active display law");
        offset.FakeClick();
        Check(surface.EditorRedoDepth == 1 && Near(surface.EditorTransform.Offset, -.1),
            "display-only change after undo preserves redo");
        redo.FakeClick();
        Check(ReferenceEquals(edited, surface.EditorSnapshot) && surface.EditorUndoDepth == 1
            && Near(surface.EditorTransform.ToDisplay(edited.Trace.YAt(30)), -.35),
            "redo restores the raw table under the newly chosen transform");
        analog.FakeClick();
        Check(!surface.IsEditor && !scale.IsEnabled && !offset.IsEnabled && !invert.IsEnabled
            && surface.EditorTransform.SameAs(NativeEditorTransform.Identity), "switching fixtures resets and disables transform");
        demo.FakeClick();
        Check(surface.EditorTransform.SameAs(NativeEditorTransform.Identity) && scale.Content.ToString() == "Editor scale: 1x"
            && offset.Content.ToString() == "Editor offset: 0" && invert.Content.ToString() == "Editor invert: OFF"
            && surface.EditorUndoDepth == 0, "reopening editor starts with identity transform and empty history");
        window.FakeClose();
    }
}
