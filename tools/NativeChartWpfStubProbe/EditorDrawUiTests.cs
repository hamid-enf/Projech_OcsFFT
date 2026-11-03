// Actual chart gesture handlers and preview drawing, using fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static double EditorPx(Rect plot, NativeViewport view, double time)
    { return plot.Left + (time - view.XMin) / view.XSpan * plot.Width; }
    private static double EditorPy(Rect plot, NativeViewport view, double value)
    { return plot.Bottom - (value - view.YMin) / view.YSpan * plot.Height; }

    private static void EditorDrawUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Editor TEST"), analog = FindButton(all, "Analog clean");
        Button draw = FindButton(all, "Editor: NAV"), fit = FindButton(all, "Fit view");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(demo != null && analog != null && draw != null && fit != null && surface != null,
            "editor NAV/DRAW control exists");
        if (demo == null || analog == null || draw == null || fit == null || surface == null) return;
        demo.FakeClick(); surface.ToggleTimeCursors(); surface.ToggleValueCursors();
        Check(!surface.EditorDrawEnabled && surface.TimeCursorsVisible && surface.ValueCursorsVisible,
            "editor opens in navigation mode and permits cursors");
        // Entering DRAW cancels a captured cursor before any outside release.
        var cursorView = surface.Viewport; Rect cursorPlot = PlotRecord(Render(surface)).Rect;
        double cursorValue = surface.CursorA; var cursorOriginal = surface.EditorSnapshot;
        surface.FakeDown(Down(EditorPx(cursorPlot, cursorView, cursorValue), cursorPlot.Top + 12));
        bool cursorWasCaptured = surface.IsMouseCaptured;
        draw.FakeClick(); surface.FakeUp(Up(cursorPlot.Right + 5, cursorPlot.Top + 12));
        Check(cursorWasCaptured && !surface.IsMouseCaptured && !surface.EditorPreviewVisible
            && ReferenceEquals(cursorOriginal, surface.EditorSnapshot) && Near(surface.CursorA, cursorValue),
            "entering DRAW cancels a cursor drag before an outside release");
        Check(surface.EditorDrawEnabled && draw.Content.ToString() == "Editor: DRAW"
            && !surface.TimeCursorsVisible && !surface.ValueCursorsVisible
            && !surface.CanShowTimeCursors && !surface.CanShowValueCursors,
            "explicit DRAW hides and disables cursors so the pencil has priority");
        var original = surface.EditorSnapshot; NativeViewport before = surface.Viewport;
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double x0 = EditorPx(plot, before, 30.0 / 256), x1 = EditorPx(plot, before, 60.0 / 256);
        double y0 = EditorPy(plot, before, -.5), y1 = EditorPy(plot, before, .5);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        ctx = Render(surface);
        Check(surface.IsMouseCaptured && surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot)
            && SameView(before, surface.Viewport) && surface.NavigationMessage.Contains("preview")
            && ctx.Lines.Exists(l => l.Color.R == 0xFF && l.Color.G == 0xD7 && l.Color.B == 0x6A)
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "in-progress stroke is a visible preview while committed table and view remain unchanged");
        surface.FakeUp(Up(x1, y1));
        var committed = surface.EditorSnapshot;
        Check(!surface.IsMouseCaptured && !surface.EditorPreviewVisible && !ReferenceEquals(original, committed)
            && SameView(before, surface.Viewport) && Near(committed.Trace.YAt(30), -.5)
            && Near(committed.Trace.YAt(45), 0) && Near(committed.Trace.YAt(60), .5)
            && Near(committed.Trace.YAt(29), original.Trace.YAt(29))
            && Near(committed.Trace.YAt(61), original.Trace.YAt(61)),
            "release commits one synthetic stroke on the existing time grid without resetting viewport");
        surface.FakeDown(Down(x1, y1)); surface.FakeUp(Up(x1, y1));
        int selected; double time, value;
        Check(ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.TryGetSelectedEditorSample(out selected, out time, out value) && selected == 60 && Near(value, .5),
            "a click in DRAW selects the edited sample without changing it");
        x0 = EditorPx(plot, before, 70.0 / 256); x1 = EditorPx(plot, before, 90.0 / 256);
        y0 = EditorPy(plot, before, -.7); y1 = EditorPy(plot, before, .7);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCapture(); surface.FakeUp(Up(x1, y1));
        Check(!surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("capture lost"), "lost capture discards the entire draft without a commit");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeMove(Move(plot.Right + 5, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(plot.Right + 5, y1));
        Check(!surface.IsMouseCaptured && !surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("left the plot"), "leaving the plot cancels instead of interpolating outside it");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeUp(Up(plot.Right + 5, y1));
        Check(!surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("release outside"), "release outside cancels even without a final move event");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeMove(Move(x1 + 2, y1, MouseButtonState.Released));
        Check(!surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("without a matching event"), "missing button-up cancels rather than commits");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLeave();
        Check(!surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("left the chart"), "leaving the element cancels captured drawing");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeResize(910, 480);
        Check(!surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.NavigationMessage.Contains("resized"), "resize cancels a draft based on the old plot rectangle");
        surface.FakeResize(900, 480); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        x0 = EditorPx(plot, before, 70.0 / 256); x1 = EditorPx(plot, before, 90.0 / 256);
        y0 = EditorPy(plot, before, -.7); y1 = EditorPy(plot, before, .7);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        draw.FakeClick();
        Check(!surface.EditorDrawEnabled && !surface.EditorPreviewVisible && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.CanShowTimeCursors, "returning to NAV cancels preview and restores cursor availability");
        draw.FakeClick();
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.ZoomIn();
        Check(!surface.EditorPreviewVisible && !surface.IsMouseCaptured && ReferenceEquals(committed, surface.EditorSnapshot)
            && surface.Viewport.XSpan < before.XSpan, "button zoom cancels a captured draft before changing viewport");
        fit.FakeClick(); before = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        x0 = EditorPx(plot, before, .25); y0 = EditorPy(plot, before, 0);
        surface.FakeRightDown(RightDown(x0, y0)); surface.FakeMove(RightMove(x0 + 80, y0 - 80)); surface.FakeRightUp(RightUp(x0 + 80, y0 - 80));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YSpan < before.YSpan
            && ReferenceEquals(committed, surface.EditorSnapshot) && !surface.EditorPreviewVisible,
            "right-drag zoom still works in DRAW without modifying the table");
        fit.FakeClick(); before = surface.Viewport; ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        x0 = EditorPx(plot, before, 100.0 / 256); x1 = EditorPx(plot, before, 110.0 / 256);
        double acrossGap = EditorPx(plot, before, 130.0 / 256);
        y0 = EditorPy(plot, before, 0); y1 = EditorPy(plot, before, .2);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeMove(Move(acrossGap, y1, MouseButtonState.Pressed));
        Check(surface.EditorPreviewVisible && surface.NavigationMessage.Contains("gap, seam or range"),
            "crossing a gap refuses that segment and preserves the earlier legal preview");
        surface.FakeUp(Up(acrossGap, y1));
        var afterGap = surface.EditorSnapshot;
        Check(!ReferenceEquals(committed, afterGap) && Near(afterGap.Trace.YAt(100), 0)
            && Near(afterGap.Trace.YAt(110), .2) && double.IsNaN(afterGap.Trace.YAt(118))
            && Near(afterGap.Trace.YAt(125), committed.Trace.YAt(125)) && Near(afterGap.Trace.YAt(130), committed.Trace.YAt(130)),
            "committing a blocked gap-crossing applies only the prior legal segment and leaves gap and far side intact");
        x0 = EditorPx(plot, before, 185.0 / 256); x1 = EditorPx(plot, before, 190.0 / 256);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        Check(ReferenceEquals(afterGap, surface.EditorSnapshot) && afterGap.Trace.BreakBefore(188),
            "seam-crossing-only stroke commits nothing and retains seam marker");
        x0 = EditorPx(plot, before, 188.0 / 256); x1 = EditorPx(plot, before, 195.0 / 256);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        var afterSeam = surface.EditorSnapshot;
        Check(!ReferenceEquals(afterGap, afterSeam) && afterSeam.Trace.BreakBefore(188)
            && Near(afterSeam.Trace.YAt(188), 0) && Near(afterSeam.Trace.YAt(195), .2),
            "drawing on one side of a seam is allowed without joining across it");
        x0 = EditorPx(plot, before, 10.0 / 256); x1 = EditorPx(plot, before, 20.0 / 256);
        surface.FakeDown(Down(x0, EditorPy(plot, before, 1.05)));
        surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        Check(ReferenceEquals(afterSeam, surface.EditorSnapshot), "out-of-range start is refused rather than clamped");
        x0 = EditorPx(plot, before, 70.0 / 256); x1 = EditorPx(plot, before, 90.0 / 256);
        surface.CanCaptureMouse = false;
        var failedDown = Down(x0, y0); surface.FakeDown(failedDown);
        surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed)); surface.FakeUp(Up(x1, y1));
        Check(!failedDown.Handled && !surface.EditorPreviewVisible && ReferenceEquals(afterSeam, surface.EditorSnapshot),
            "failed mouse capture cannot create or commit a stroke");
        surface.CanCaptureMouse = true;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        analog.FakeClick();
        Check(!surface.IsEditor && !surface.EditorPreviewVisible && !surface.IsMouseCaptured,
            "switching fixtures cancels and discards any captured draft");
        demo.FakeClick();
        Check(!surface.EditorDrawEnabled && Near(surface.EditorSnapshot.Trace.YAt(45), ChartLabSamples.EditorTable().YAt(45)),
            "reopening the fixture resets synthetic edits and defaults to NAV");
        draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5);
        original = surface.EditorSnapshot;
        surface.FakeDown(Down(x0, y0)); surface.FakeUp(Up(x1, y1));
        Check(!ReferenceEquals(original, surface.EditorSnapshot)
            && Near(surface.EditorSnapshot.Trace.YAt(30), -.5)
            && Near(surface.EditorSnapshot.Trace.YAt(45), 0)
            && Near(surface.EditorSnapshot.Trace.YAt(60), .5),
            "editor commits release-only stroke through its actual endpoint");
        x0 = EditorPx(plot, before, 70.0 / 256); x1 = EditorPx(plot, before, 90.0 / 256);
        double mid = EditorPx(plot, before, 80.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5);
        surface.FakeDown(Down(x0, y0));
        surface.FakeMove(Move(mid, EditorPy(plot, before, 0), MouseButtonState.Pressed));
        surface.FakeUp(Up(x1, y1));
        Check(Near(surface.EditorSnapshot.Trace.YAt(70), -.5) && Near(surface.EditorSnapshot.Trace.YAt(80), 0)
            && Near(surface.EditorSnapshot.Trace.YAt(90), .5),
            "editor appends the coalesced final segment before committing");
        original = surface.EditorSnapshot;
        surface.FakeDown(Down(x0, y0)); surface.FakeUp(Up(plot.Right + 5, y1));
        Check(ReferenceEquals(original, surface.EditorSnapshot) && surface.NavigationMessage.Contains("release outside"),
            "release-only draw outside the plot cancels without modifying samples");
        x0 = EditorPx(plot, before, 100.0 / 256); mid = EditorPx(plot, before, 110.0 / 256);
        acrossGap = EditorPx(plot, before, 130.0 / 256);
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(mid, y1, MouseButtonState.Pressed));
        surface.FakeUp(Up(acrossGap, y1));
        Check(Near(surface.EditorSnapshot.Trace.YAt(100), -.5) && Near(surface.EditorSnapshot.Trace.YAt(110), .5)
            && double.IsNaN(surface.EditorSnapshot.Trace.YAt(118))
            && Near(surface.EditorSnapshot.Trace.YAt(130), original.Trace.YAt(130)),
            "coalesced release across a gap preserves the prior legal segment only");
        // A final preview notification may synchronously cancel DRAW and
        // start an unrelated NAV gesture. The old release must not own it.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5);
        original = surface.EditorSnapshot; bool replaced = false;
        EventHandler switchDuringDraw = delegate
        {
            if (replaced) return;
            replaced = true; surface.ToggleEditorDraw(); surface.FakeDown(Down(x0, y0));
        };
        surface.ViewportChanged += switchDuringDraw;
        surface.FakeDown(Down(x0, y0)); surface.FakeUp(Up(x1, y1));
        surface.ViewportChanged -= switchDuringDraw;
        Check(replaced && !surface.EditorDrawEnabled && surface.IsMouseCaptured && !surface.EditorPreviewVisible
            && ReferenceEquals(original, surface.EditorSnapshot),
            "reentrant final DRAW notification preserves a new NAV gesture and cancels the old draft");
        surface.FakeUp(Up(x0, y0));

        // Simulated routed LostMouseCapture handler starts a fresh stroke.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5);
        original = surface.EditorSnapshot; bool onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate
        {
            if (onLost) return;
            onLost = true; surface.FakeDown(Down(x0, y0));
        };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.IsMouseCaptured && !surface.EditorPreviewVisible
            && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture callback starting a fresh stroke cannot commit the old draft");
        surface.FakeLostCapture();

        // A lost-capture handler may replace the document without a new press.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; demo.FakeClick(); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.IsEditor && !surface.EditorDrawEnabled && surface.EditorUndoDepth == 0
            && Near(surface.EditorSnapshot.Trace.YAt(45), ChartLabSamples.EditorTable().YAt(45)),
            "lost-capture document replacement cannot receive an old table draft");
        // Lost-capture handlers can cancel the old context without starting
        // another gesture or replacing the editor/document object. The old
        // release must not commit its draft against the changed context.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; surface.ToggleEditorDraw(); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && !surface.EditorDrawEnabled && surface.EditorUndoDepth == 0
            && !surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture DRAW-to-NAV cancellation cannot commit an old draft");

        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        double gutterBefore = surface.AxisGutterExtra;
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; surface.AdjustAxisGutter(1); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.AxisGutterExtra == gutterBefore + 10 && surface.EditorUndoDepth == 0
            && !surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture gutter relayout cancels the old editor draft");
        surface.AdjustAxisGutter(-1);

        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; surface.Fit(); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.IsFullView && surface.EditorUndoDepth == 0
            && !surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture fit cancels the old editor draft even when the view was already full");

        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate
        { if (!onLost) { onLost = true; surface.FakeWheel(new MouseWheelEventArgs { Delta = 120, Position = new Point(x0, y0) }); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.Viewport.XSpan < before.XSpan && surface.EditorUndoDepth == 0
            && !surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture wheel navigation cannot commit a draft mapped to the prior view");

        demo.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 60.0 / 256); y0 = EditorPy(plot, before, .2); onLost = false;
        surface.FakeDown(Down(x0, y0));
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; surface.AdjustAxisGutter(1); } };
        surface.FakeUp(Up(x0, y0)); surface.FakeLostCaptureCallback = null;
        int staleIndex; double staleTime, staleValue;
        Check(onLost && !surface.TryGetSelectedEditorSample(out staleIndex, out staleTime, out staleValue),
            "lost-capture relayout cannot turn an old click into a new editor selection");
        surface.AdjustAxisGutter(-1);

        // Simulate an internal editor view republication without a new press
        // or an explicit cancellation, to exercise the identity guard apart
        // from the generation token. No public entry point does this today.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate
        {
            if (onLost) return;
            onLost = true;
            var publish = typeof(NativeChartSurface).GetMethod("PublishEditorSnapshot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            publish.Invoke(surface, new object[] { new NativeEditorHistory(original), "synthetic document publication" });
        };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.EditorUndoDepth == 0 && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture synthetic document republication cannot receive an old draft");

        // Exercise a Y-only view publication via the actual private method:
        // current wheel navigation changes X only, but future callbacks may
        // publish either axis. This is a synthetic reentrancy model.
        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        NativeViewport shiftedY;
        Check(NativeViewport.TryCreate(before.XMin, before.XMax, before.YMin + .1, before.YMax + .1, out shiftedY),
            "synthetic Y-only callback fixture has a valid view");
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate
        {
            if (onLost) return;
            onLost = true;
            var apply = typeof(NativeChartSurface).GetMethod("TryApplyView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            apply.Invoke(surface, new object[] { shiftedY, "synthetic Y publication", null });
        };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && Near(surface.Viewport.YMin, before.YMin + .1) && surface.EditorUndoDepth == 0
            && !surface.EditorPreviewVisible && ReferenceEquals(original, surface.EditorSnapshot),
            "lost-capture Y-only view publication cannot commit a draft from the old view");

        demo.FakeClick(); draw.FakeClick(); before = surface.Viewport; plot = PlotRecord(Render(surface)).Rect;
        x0 = EditorPx(plot, before, 30.0 / 256); x1 = EditorPx(plot, before, 60.0 / 256);
        y0 = EditorPy(plot, before, -.5); y1 = EditorPy(plot, before, .5); original = surface.EditorSnapshot; onLost = false;
        bool oldBorder = surface.ShowBorder;
        surface.FakeDown(Down(x0, y0)); surface.FakeMove(Move(x1, y1, MouseButtonState.Pressed));
        surface.FakeLostCaptureCallback = delegate { if (!onLost) { onLost = true; surface.ToggleBorder(); } };
        surface.FakeUp(Up(x1, y1)); surface.FakeLostCaptureCallback = null;
        Check(onLost && surface.ShowBorder != oldBorder && surface.EditorUndoDepth == 1
            && !ReferenceEquals(original, surface.EditorSnapshot),
            "style-only callback without a context change retains the completed editor stroke");
        surface.ToggleBorder();
        window.FakeClose();
    }
}
