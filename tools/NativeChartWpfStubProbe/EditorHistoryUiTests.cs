// Undo/redo integration through actual lab buttons, with fake WPF objects.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EditorHistoryUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Editor TEST"), analog = FindButton(all, "Analog clean");
        Button draw = FindButton(all, "Editor: NAV"), undo = FindButton(all, "Undo 0/16"), redo = FindButton(all, "Redo 0");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(demo != null && analog != null && draw != null && undo != null && redo != null && surface != null,
            "editor history controls exist");
        if (demo == null || analog == null || draw == null || undo == null || redo == null || surface == null) return;
        demo.FakeClick(); draw.FakeClick();
        var original = surface.EditorSnapshot;
        Check(!undo.IsEnabled && !redo.IsEnabled && surface.EditorUndoDepth == 0 && surface.EditorRedoDepth == 0,
            "new table starts with empty undo and redo controls");
        NativeViewport view = surface.Viewport; var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double x0 = EditorPx(plot, view, 140.0 / 256), x1 = EditorPx(plot, view, 150.0 / 256);
        double x2 = EditorPx(plot, view, 160.0 / 256), x3 = EditorPx(plot, view, 170.0 / 256);
        double y0 = EditorPy(plot, view, -.4), y1 = EditorPy(plot, view, 0);
        double y2 = EditorPy(plot, view, .2), y3 = EditorPy(plot, view, .7);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeMove(Move(x2, y2, MouseButtonState.Pressed)); surface.FakeMove(Move(x3, y3, MouseButtonState.Pressed));
        Check(surface.EditorUndoDepth == 0 && !undo.IsEnabled && ReferenceEquals(original, surface.EditorSnapshot),
            "multiple pointer events in preview do not add history entries");
        surface.FakeUp(Up(x3, y3)); var first = surface.EditorSnapshot;
        Check(surface.EditorUndoDepth == 1 && surface.EditorRedoDepth == 0 && undo.IsEnabled && !redo.IsEnabled
            && undo.Content.ToString() == "Undo 1/16" && !ReferenceEquals(first, original),
            "a complete multi-move stroke creates exactly one undo entry");
        surface.ZoomIn(); view = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        double selectedX = EditorPx(plot, view, 155.0 / 256), selectedY = EditorPy(plot, view, 0);
        surface.FakeDown(Down(selectedX, selectedY)); surface.FakeUp(Up(selectedX, selectedY));
        int index; double time, value;
        var text = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Editor sample #155")) as TextBlock;
        Check(text != null && surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 155
            && Near(value, first.Trace.YAt(155)), "selection reports a committed edited table value");
        if (text == null) { window.FakeClose(); return; }
        bool callbackSeen = false, callbackConsistent = true;
        EventHandler observe = delegate
        {
            callbackSeen = true;
            if (!ReferenceEquals(surface.EditorSnapshot, original) || surface.EditorUndoDepth != 0 || surface.EditorRedoDepth != 1)
                callbackConsistent = false;
        };
        surface.ViewportChanged += observe; undo.FakeClick(); surface.ViewportChanged -= observe;
        Check(callbackSeen && callbackConsistent && SameView(view, surface.Viewport)
            && !undo.IsEnabled && redo.IsEnabled && redo.Content.ToString() == "Redo 1"
            && surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 155
            && Near(value, original.Trace.YAt(155)) && text.Text.Contains(value.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)),
            "undo atomically restores original value, updates selection and preserves custom viewport");
        redo.FakeClick();
        Check(SameView(view, surface.Viewport) && ReferenceEquals(first, surface.EditorSnapshot)
            && surface.EditorUndoDepth == 1 && surface.EditorRedoDepth == 0 && undo.IsEnabled && !redo.IsEnabled
            && surface.TryGetSelectedEditorSample(out index, out time, out value) && Near(value, first.Trace.YAt(155)),
            "redo restores the edited value rather than repeating undo, without changing viewport");
        x0 = EditorPx(plot, view, 175.0 / 256); x1 = EditorPx(plot, view, 180.0 / 256);
        y0 = EditorPy(plot, view, -.8); y1 = EditorPy(plot, view, .8);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        var second = surface.EditorSnapshot;
        Check(surface.EditorUndoDepth == 2 && !ReferenceEquals(second, first), "second stroke is a separate undo entry");
        undo.FakeClick();
        Check(ReferenceEquals(first, surface.EditorSnapshot) && surface.EditorRedoDepth == 1 && redo.IsEnabled,
            "undo of second stroke exposes its redo");
        surface.FakeDown(Down(selectedX, selectedY)); surface.FakeUp(Up(selectedX, selectedY));
        Check(ReferenceEquals(first, surface.EditorSnapshot) && surface.EditorRedoDepth == 1,
            "selection-only click does not discard redo");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeLostCapture();
        Check(ReferenceEquals(first, surface.EditorSnapshot) && surface.EditorRedoDepth == 1 && redo.IsEnabled,
            "canceled preview neither creates history nor discards redo");
        x0 = EditorPx(plot, view, 125.0 / 256); x1 = EditorPx(plot, view, 135.0 / 256);
        y0 = EditorPy(plot, view, -.6); y1 = EditorPy(plot, view, .3);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        var branch = surface.EditorSnapshot;
        Check(surface.EditorUndoDepth == 2 && surface.EditorRedoDepth == 0 && !redo.IsEnabled
            && !ReferenceEquals(branch, second), "new stroke after undo clears redo while retaining earlier history");
        x0 = EditorPx(plot, view, 145.0 / 256); x1 = EditorPx(plot, view, 150.0 / 256);
        y0 = EditorPy(plot, view, .8); y1 = EditorPy(plot, view, -.8);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        Check(surface.EditorPreviewVisible && ReferenceEquals(branch, surface.EditorSnapshot), "third preview is still uncommitted");
        undo.FakeClick();
        Check(!surface.IsMouseCaptured && !surface.EditorPreviewVisible && ReferenceEquals(first, surface.EditorSnapshot)
            && surface.EditorRedoDepth == 1 && SameView(view, surface.Viewport),
            "undo cancels pending preview before restoring the previous committed stroke");
        redo.FakeClick();
        Check(ReferenceEquals(branch, surface.EditorSnapshot) && surface.EditorRedoDepth == 0,
            "redo after preview cancellation restores the committed branch, not the draft");
        Button xy = FindButton(all, "XY gaps TEST");
        Check(xy != null, "XY fixture available for history isolation test");
        if (xy != null)
        {
            xy.FakeClick();
            Check(!surface.IsEditor && surface.EditorUndoDepth == 0 && surface.EditorRedoDepth == 0
                && !undo.IsEnabled && !redo.IsEnabled, "switching to non-document XY clears synthetic editor history");
            demo.FakeClick(); draw.FakeClick();
            view = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
            x0 = EditorPx(plot, view, 140.0 / 256); x1 = EditorPx(plot, view, 150.0 / 256);
            y0 = EditorPy(plot, view, -.8); y1 = EditorPy(plot, view, .8);
            surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        }
        analog.FakeClick();
        Check(!surface.IsEditor && !undo.IsEnabled && !redo.IsEnabled && surface.EditorUndoDepth == 0 && surface.EditorRedoDepth == 0,
            "leaving editor clears and disables its history");
        demo.FakeClick();
        Check(surface.IsEditor && surface.EditorUndoDepth == 0 && surface.EditorRedoDepth == 0
            && !undo.IsEnabled && !redo.IsEnabled, "reopening editor starts a fresh history");
        window.FakeClose();
    }
}
