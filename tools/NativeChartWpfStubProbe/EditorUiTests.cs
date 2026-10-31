// Synthetic editor events and drawing commands on fake WPF, not real WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EditorUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Editor TEST"), analog = FindButton(all, "Analog clean");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(demo != null && analog != null && surface != null, "editor synthetic fixture is reachable");
        if (demo == null || analog == null || surface == null) return;
        bool callbackSeen = false, callbackConsistent = true;
        EventHandler observe = delegate
        {
            if (!surface.IsEditor) { callbackConsistent = false; return; }
            callbackSeen = surface.SeriesCount == 1 && surface.VisibleMask == 1 && surface.IsFullView;
        };
        surface.ViewportChanged += observe;
        demo.FakeClick();
        surface.ViewportChanged -= observe;
        Check(callbackSeen && callbackConsistent, "editor view callbacks see the complete matching table and geometry");
        var text = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.StartsWith("Editor: click")) as TextBlock;
        Check(surface.IsEditor && surface.IsFullView && text != null && text.Visibility == Visibility.Visible
            && text.Text.Contains("gaps are not selectable") && text.Text.Contains("not a measurement"),
            "editor opens normalized synthetic table with explicit gap and provenance warning");
        if (text == null) return;
        NativeTrace fixture = ChartLabSamples.EditorTable(); var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * fixture.XAt(20), y = plot.Top + plot.Height * .5;
        surface.FakeDown(Down(x, y)); surface.FakeUp(Up(x, y));
        int index; double time, value;
        ctx = Render(surface);
        Check(surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 20
            && Near(time, fixture.XAt(20)) && Near(value, fixture.YAt(20)) && text.Text.Contains("sample #20")
            && text.Text.Contains("stored") && text.Text.Contains("not a measurement"),
            "editor click reads the original table sample rather than pointer Y");
        Check(ctx.EllipseRecords.Exists(p => p.HasPen && Near(p.Center.X, x)
            && Near(p.Center.Y, plot.Bottom - (fixture.YAt(20) + 1.1) / 2.2 * plot.Height)),
            "selected sample marker is drawn at its actual table coordinates");
        x = plot.Left + plot.Width * fixture.XAt(118);
        surface.FakeDown(Down(x, y)); surface.FakeUp(Up(x, y));
        Check(!surface.TryGetSelectedEditorSample(out index, out time, out value) && text.Text.Contains("gaps are not selectable"),
            "editor does not select or fabricate missing samples");
        x = plot.Left + plot.Width * fixture.XAt(188);
        surface.FakeDown(Down(x, y)); surface.FakeUp(Up(x, y));
        Check(surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 188,
            "finite sample after a seam is selectable without joining the seam");
        surface.ToggleTimeCursors();
        double cursorX = plot.Left + (surface.CursorA - surface.Viewport.XMin) / surface.Viewport.XSpan * plot.Width;
        surface.FakeDown(Down(cursorX, plot.Top + 20)); surface.FakeUp(Up(cursorX, plot.Top + 20));
        Check(surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 188,
            "existing cursor has priority over editor sample selection");
        surface.ToggleTimeCursors();
        NativeViewport before = surface.Viewport;
        x = plot.Left + plot.Width * .25;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x + 45, y + 35, MouseButtonState.Pressed));
        surface.FakeUp(Up(x + 45, y + 35));
        Check(surface.Viewport.XMin < before.XMin && surface.Viewport.YMin > before.YMin
            && surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 188,
            "editor navigation keeps left X/Y pan and the same sample identity");
        surface.Fit(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * .25; y = plot.Top + plot.Height * .5; before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x + 80, y - 80)); surface.FakeRightUp(RightUp(x + 80, y - 80));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YSpan < before.YSpan,
            "editor retains right/up X/Y drag zoom");
        before = surface.Viewport; bool refused = false;
        try { surface.SetEditor(ChartLabSamples.DigitalClean(), -1, 1); } catch (ArgumentException) { refused = true; }
        Check(refused && surface.IsEditor && SameView(before, surface.Viewport)
            && surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 188,
            "invalid editor replacement does not disturb previous table, selection or viewport");
        surface.SetVisibleMask(0); surface.Fit(); ctx = Render(surface); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * fixture.XAt(20); y = plot.Top + plot.Height * .5;
        surface.FakeDown(Down(x, y)); surface.FakeUp(Up(x, y));
        Check(!surface.TryGetSelectedEditorSample(out index, out time, out value),
            "hidden editor series cannot retain or create a selection");
        surface.SetVisibleMask(1);
        surface.FakeDown(Down(x, y)); surface.FakeUp(Up(x, y));
        Check(surface.TryGetSelectedEditorSample(out index, out time, out value) && index == 20,
            "editor sample can be selected again before switching records");
        analog.FakeClick();
        Check(!surface.IsEditor && text.Visibility == Visibility.Collapsed
            && !surface.TryGetSelectedEditorSample(out index, out time, out value),
            "fixture switch clears and hides editor selection");
        demo.FakeClick();
        Check(!surface.TryGetSelectedEditorSample(out index, out time, out value) && text.Text.Contains("click a sample"),
            "reopening editor starts with no stale selection");
        window.FakeClose();
    }
}
