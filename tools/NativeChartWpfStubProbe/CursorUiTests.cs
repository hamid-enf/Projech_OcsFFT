// Cursor interaction and genuine synthetic-edge snapping with fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void CursorUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state)
    {
        Button analog = FindButton(all, "Analog clean"), fit = FindButton(all, "Fit view"), lanesGap = FindButton(all, "16 lanes + gap");
        Button time = FindButton(all, "A/B time: OFF"), values = FindButton(all, "C/D value: OFF"), snap = FindButton(all, "Edge snap: OFF");
        TextBlock readout = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.Contains("Cursors OFF")) as TextBlock;
        Check(time != null && values != null && snap != null && readout != null && !snap.IsEnabled,
            "cursor controls are visible and analog edge snapping is disabled");
        if (time == null || values == null || snap == null || readout == null) return;
        surface.FakeResize(900, 480); analog.FakeClick();
        const double left = 50, width = 838, top = 10, height = 438, y = 229;
        time.FakeClick();
        var ctx = new DrawingContext(); surface.FakeRender(ctx);
        int cursorLines = ctx.Lines.FindAll(l => l.Dashed && ((l.Color.R == 0xF3 && l.Color.G == 0xBD)
            || (l.Color.R == 0x6E && l.Color.G == 0xE1))).Count;
        Check(surface.TimeCursorsVisible && Near(surface.CursorA, .4) && Near(surface.CursorB, .6)
            && ctx.Texts.Contains("A") && ctx.Texts.Contains("B") && cursorLines == 2
            && readout.Text.Contains("|Δt|") && readout.Text.Contains("not signal measurements"),
            "time markers draw labelled dashed lines and position-only delta");
        Check(readout.Text.Contains("1/|Δt| 5 Hz") && readout.Text.Contains("not signal measurements"),
            "A/B readout shows reciprocal cursor spacing without claiming measured frequency");
        surface.FakeDown(Down(left + width * .4, y));
        surface.FakeMove(Move(left + width * .6, y, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .6, y));
        Check(Near(surface.CursorA, surface.CursorB) && readout.Text.Contains("1/|Δt| —")
            && !readout.Text.Contains("Infinity"), "coincident cursor positions do not show an infinite frequency");
        surface.FakeDown(Down(left + width * .6, y));
        surface.FakeMove(Move(left + width * .4, y, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .4, y));
        var before = surface.Viewport;
        surface.FakeDown(Down(left + width * .4, y));
        surface.FakeMove(Move(left + width * .2, y, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .2, y));
        Check(Near(surface.CursorA, .2) && Near(surface.CursorB, .6) && surface.IsFullView
            && Near(before.XMin, surface.Viewport.XMin) && readout.Text.Contains("0.4 s"),
            "dragging A moves marker, not viewport or samples");
        var twice = Down(left + width * .2, y); twice.ClickCount = 2; surface.FakeDown(twice);
        Check(twice.Handled && surface.IsMouseCaptured, "editable marker hit has priority over double-click fit");
        surface.FakeUp(Up(left + width * .2, y));
        surface.FakeDown(Down(left + width * .5, top + height * .1));
        surface.FakeMove(Move(left + width * .55, top + height * .2, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .55, top + height * .2));
        Check(!surface.IsFullView && Near(surface.CursorA, .2) && Near(surface.CursorB, .6),
            "chart pan away from marker preserves its data coordinates");
        fit.FakeClick(); values.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(surface.ValueCursorsVisible && ctx.Texts.Contains("C") && ctx.Texts.Contains("D")
            && ctx.Lines.FindAll(l => l.Dashed && ((l.Color.R == 0xCB && l.Color.G == 0xA5)
                || (l.Color.R == 0xA8 && l.Color.G == 0xDF))).Count == 2 && readout.Text.Contains("|ΔY|"),
            "analog value cursors draw dashed lines and coordinate delta");
        double c = surface.CursorC, d = surface.CursorD;
        double cy = top + height * .6; // C is 40% from bottom
        before = surface.Viewport;
        surface.FakeDown(Down(left + width * .5, cy));
        surface.FakeMove(Move(left + width * .5, cy - height * .1, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .5, cy - height * .1));
        Check(Near(surface.CursorC, c + before.YSpan * .1) && Near(surface.CursorD, d)
            && surface.IsFullView, "dragging C moves only the Y-position marker");
        surface.FakeRightDown(RightDown(left + width * .5, y));
        surface.FakeMove(RightMove(left + width * .5 + 100, y - 100));
        surface.FakeRightUp(RightUp(left + width * .5 + 100, y - 100));
        Check(!surface.IsFullView && Near(surface.CursorA, .2) && Near(surface.CursorB, .6)
            && Near(surface.CursorC, c + before.YSpan * .1), "right zoom preserves cursor data coordinates");
        fit.FakeClick();

        lanesGap.FakeClick();
        Check(surface.TimeCursorsVisible && !surface.ValueCursorsVisible && !values.IsEnabled && snap.IsEnabled
            && Near(surface.CursorA, .4) && Near(surface.CursorB, .6),
            "new digital fixture resets marker positions, disables analog value cursors");
        snap.FakeClick();
        double lane8 = top + height * 7.5 / 16;
        double edge = 34.0 / 128;
        surface.FakeDown(Down(left + width * surface.CursorA, lane8));
        surface.FakeMove(Move(left + width * edge + 5, lane8, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * edge + 5, lane8));
        Check(surface.EdgeSnapEnabled && Near(surface.CursorA, edge) && surface.CursorSnapInfo.Contains("L08: actual sample edge")
            && readout.Text.Contains("actual sample edge"), "A snaps to an actual transition of the lane where drag started");
        // L08 samples 48..56 are gaps; at x=48/128 the nearest valid edge is
        // more than 12px away. The marker remains free; it is NOT a bit edge.
        surface.FakeDown(Down(left + width * surface.CursorA, lane8));
        surface.FakeMove(Move(left + width * (48.0 / 128), lane8, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * (48.0 / 128), lane8));
        Check(Near(surface.CursorA, 48.0 / 128) && surface.CursorSnapInfo.Contains("no nearby edge; free"),
            "gap location is not mislabelled as an edge");
        surface.FakeDown(Down(left + width * surface.CursorA, lane8));
        surface.FakeMove(Move(left + width * (96.0 / 128), lane8, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * (96.0 / 128), lane8));
        Check(Near(surface.CursorA, 96.0 / 128) && surface.CursorSnapInfo.Contains("no nearby edge; free"),
            "explicit break is not mislabelled as an edge");
        surface.FakeDown(Down(left + width * surface.CursorA, lane8));
        Check(surface.SetVisibleMask(0xFF00) && !surface.IsMouseCaptured,
            "changing digital bank cancels a marker drag");
        surface.SetVisibleMask(0);
        double hiddenTarget = 80.0 / 128 + 5.0 / width; // near an L01 edge, but no row is visible
        surface.FakeDown(Down(left + width * surface.CursorA, lane8));
        surface.FakeMove(Move(left + width * hiddenTarget, lane8, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * hiddenTarget, lane8));
        Check(Near(surface.CursorA, hiddenTarget) && surface.CursorSnapInfo.Contains("no visible lane; free"),
            "snap with no visible digital lane remains free and never borrows a hidden edge");
        time.FakeClick();
        Check(!surface.TimeCursorsVisible && readout.Text.Contains("Cursors OFF"), "time cursors can be hidden");
        analog.FakeClick();
        Check(!snap.IsEnabled && !surface.EdgeSnapEnabled && values.IsEnabled,
            "leaving digital disables edge snap without touching analog data");
        time.FakeClick(); FindButton(all, "FFT Hann TEST").FakeClick();
        Check(readout.Text.Contains("|Δf|") && !readout.Text.Contains("1/|Δt|"),
            "frequency-axis cursors do not report a time reciprocal");
        time.FakeClick(); analog.FakeClick();
    }
}
