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
    // Exercise the actual product cursor handler after a real zoom. Two real
    // edges sit just OUTSIDE the new viewport, inside the 12-DIP search
    // radius. They are not eligible; the cursor must remain in the view.
    private static bool CursorClipCase(double leftEdge, double rightEdge, bool dragLeft, bool expectSnap)
    {
        var trace = new NativeTrace(new[] { 0.0, leftEdge, rightEdge, 1.0 },
            new[] { 0.0, 1.0, 0.0, 0.0 }, null, NativeTraceMode.DigitalStep);
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes,
            new[] { new NativeChartSeries("D0", trace) }, -0.2, 1.2);
        var chart = new NativeChartSurface(); chart.FakeResize(900, 480); chart.SetDocument(doc);
        if (!chart.ZoomIn()) return false; // viewport is [0.25, 0.75]
        chart.ToggleTimeCursors(); chart.ToggleEdgeSnap();
        var view = chart.Viewport; var plot = PlotRecord(Render(chart)).Rect;
        double y = plot.Top + plot.Height * .5;
        double current = plot.Left + plot.Width * (chart.CursorA - view.XMin) / view.XSpan;
        double target = dragLeft ? plot.Left + 1 : plot.Right - 1;
        chart.FakeDown(Down(current, y));
        chart.FakeMove(Move(target, y, MouseButtonState.Pressed));
        chart.FakeUp(Up(target, y));
        double expected = dragLeft ? leftEdge : rightEdge;
        return chart.CursorA >= view.XMin && chart.CursorA <= view.XMax
            && (expectSnap ? Near(chart.CursorA, expected) && chart.CursorSnapInfo.Contains("actual sample edge")
                : chart.CursorSnapInfo.Contains("no nearby edge; free"));
    }

    private static void CursorViewportClipUiTests()
    {
        Check(CursorClipCase(.249, .751, true, false), "digital edge snap excludes a near edge left of viewport");
        Check(CursorClipCase(.249, .751, false, false), "digital edge snap excludes a near edge right of viewport");
        Check(CursorClipCase(.25, .75, true, true) && CursorClipCase(.25, .75, false, true),
            "digital edge snap accepts genuine edges exactly on both viewport boundaries");
    }

    private static bool CursorCoverageCase(bool gap, bool covered)
    {
        var trace = new NativeTrace(new[] { 0.0, .499, .500, .501, 1.0 },
            new[] { 0.0, 1.0, gap ? double.NaN : 1.0, 1.0, 1.0 },
            new[] { false, false, !gap, false, false }, NativeTraceMode.DigitalStep);
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes,
            new[] { new NativeChartSeries("D0", trace) }, -.2, 1.2);
        var chart = new NativeChartSurface(); chart.FakeResize(900, 480); chart.SetDocument(doc);
        chart.ToggleTimeCursors(); chart.ToggleEdgeSnap();
        var plot = PlotRecord(Render(chart)).Rect; double y = plot.Top + plot.Height * .5;
        double target = covered ? .4985 : .5005;
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y));
        chart.FakeMove(Move(plot.Left + plot.Width * target, y, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * target, y));
        return covered ? Near(chart.CursorA, .499) && chart.CursorSnapInfo.Contains("actual sample edge")
            : Near(chart.CursorA, target) && chart.CursorSnapInfo.Contains("no nearby edge; free");
    }

    private static void CursorCoverageUiTests()
    {
        Check(CursorCoverageCase(false, false), "digital cursor refuses edge across an explicit seam");
        Check(CursorCoverageCase(true, false), "digital cursor remains free inside a missing interval");
        Check(CursorCoverageCase(false, true) && CursorCoverageCase(true, true),
            "digital cursor still snaps to a covered real edge next to a gap");
    }

    private static void ProtocolBitSnapUiTests()
    {
        var lab = new Enf.OcsFFT.App.Views.NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)lab.Content, all);
        var chart = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var bit = FindButton(all, "Bit snap: OFF"); var edge = FindButton(all, "Edge snap: OFF");
        var time = FindButton(all, "A/B time: OFF"); var load = FindButton(all, "Protocol TEST");
        Check(chart != null && bit != null && edge != null && time != null && load != null && !bit.IsEnabled,
            "explicit bit-boundary snap has a separate initially disabled control");
        if (chart == null || bit == null || edge == null || time == null || load == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); time.FakeClick();
        var plot = PlotRecord(Render(chart)).Rect; double y0 = plot.Top + plot.Height * .25;
        double y1 = plot.Top + plot.Height * .75, toleranceOffset = 2.0 / plot.Width;
        Check(bit.IsEnabled && !chart.EdgeSnapEnabled, "bit snap is available only on a protocol guide snapshot");
        bit.FakeClick(); edge.FakeClick();
        Check(edge.Content.ToString() == "Edge snap: ON" && bit.Content.ToString() == "Bit snap: OFF",
            "actual-edge snap takes exclusive priority when selected");
        bit.FakeClick();
        Check(bit.Content.ToString() == "Bit snap: ON" && edge.Content.ToString() == "Edge snap: OFF",
            "explicit bit snap and sample-edge snap cannot silently compete");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.25 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.25 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .25) && chart.CursorSnapInfo.Contains("ENC explicit bit end")
            && chart.CursorSnapInfo.Contains("G1 b1=0"), "drag snaps to a supplied bit boundary with encoder provenance");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeUp(Up(plot.Left + plot.Width * .25 + 13, y0));
        bool releaseFree = Near(chart.CursorA, .25 + 13 / plot.Width)
            && chart.CursorSnapInfo.Contains("no nearby visible bit boundary; free");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeUp(Up(plot.Left + plot.Width * .25 + 2, y0));
        Check(releaseFree && Near(chart.CursorA, .25) && chart.CursorSnapInfo.Contains("ENC explicit bit end"),
            "release-only cursor uses the supplied bit boundary and existing snap tolerance");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * .25 + 13, y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * .25 + 13, y0));
        Check(Near(chart.CursorA, .25 + 13 / plot.Width) && chart.CursorSnapInfo.Contains("no nearby visible bit boundary; free"),
            "bit endpoints beyond 12 DIPs do not attract the cursor");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.38 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.38 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .38 + toleranceOffset) && chart.CursorSnapInfo.Contains("no nearby visible bit boundary; free"),
            "a nearby known bit boundary across a gap is not snapped");
        var filter = FindButton(all, "Protocol: ALL"); filter.FakeClick(); filter.FakeClick();
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.17 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.17 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .17 + toleranceOffset) && chart.CursorSnapInfo.Contains("no nearby visible bit boundary; free"),
            "decoder-only filter does not snap to a hidden encoder bit");
        filter.FakeClick(); filter.FakeClick();
        var grid = FindButton(all, "Bit grid: ON"); grid.FakeClick();
        Check(!bit.IsEnabled && bit.Content.ToString() == "Bit snap: OFF",
            "hiding the bit boundary grid disables and disarms bit snap");
        grid.FakeClick(); bit.FakeClick();
        var bits = FindButton(all, "Protocol bits: ON"); bits.FakeClick();
        Check(!bit.IsEnabled && bit.Content.ToString() == "Bit snap: OFF", "hiding all bits also disarms bit snap");
        bits.FakeClick(); bit.FakeClick(); chart.SetVisibleMask(0);
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.25 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.25 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .25 + toleranceOffset) && chart.CursorSnapInfo.Contains("no visible lane; free"),
            "hidden lanes cannot provide snap boundaries");
        load.FakeClick(); bit.FakeClick();
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y1));
        chart.FakeMove(Move(plot.Left + plot.Width * (.76 - toleranceOffset), y1, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.76 - toleranceOffset), y1));
        Check(Near(chart.CursorA, .76) && chart.CursorSnapInfo.Contains("DEC explicit bit end")
            && chart.CursorSnapInfo.Contains("G2 b1=1"),
            "selected decoder bit boundary retains provenance even without a waveform edge");
        FindButton(all, "Analog clean").FakeClick();
        Check(!bit.IsEnabled && bit.Content.ToString() == "Bit snap: OFF", "new record clears bit-snap mode");
        var markerSnap = FindButton(all, "Marker snap: OFF");
        Check(markerSnap != null && !markerSnap.IsEnabled, "explicit marker snap has its own initially disabled control");
        if (markerSnap == null) return;
        load.FakeClick(); plot = PlotRecord(Render(chart)).Rect; y0 = plot.Top + plot.Height * .25; y1 = plot.Top + plot.Height * .75;
        toleranceOffset = 2.0 / plot.Width;
        markerSnap.FakeClick(); edge.FakeClick();
        Check(edge.Content.ToString() == "Edge snap: ON" && markerSnap.Content.ToString() == "Marker snap: OFF",
            "edge mode disarms marker mode");
        bit.FakeClick(); markerSnap.FakeClick();
        Check(markerSnap.Content.ToString() == "Marker snap: ON" && bit.Content.ToString() == "Bit snap: OFF"
            && edge.Content.ToString() == "Edge snap: OFF", "marker mode is exclusive with both bit and edge snaps");
        bit.FakeClick();
        Check(bit.Content.ToString() == "Bit snap: ON" && markerSnap.Content.ToString() == "Marker snap: OFF",
            "bit mode also disarms an already active marker mode");
        markerSnap.FakeClick();
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.17 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.17 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .17) && chart.CursorSnapInfo.Contains("ENC explicit marker [G1 mark]")
            && chart.CursorSnapInfo.Contains("lane provenance unspecified"),
            "cursor A snaps to the supplied encoder marker with source and label");
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * .17 + 13, y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * .17 + 13, y0));
        Check(Near(chart.CursorA, .17 + 13 / plot.Width) && chart.CursorSnapInfo.Contains("no nearby visible marker; free"),
            "marker more than 12 DIPs away does not attract a cursor");
        filter.FakeClick(); filter.FakeClick();
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.17 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.17 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .17 + toleranceOffset) && chart.CursorSnapInfo.Contains("no nearby visible marker; free"),
            "decoder source filter cannot snap to an encoder marker");
        filter.FakeClick();
        Check(!markerSnap.IsEnabled && markerSnap.Content.ToString() == "Marker snap: OFF", "source OFF disarms marker snap");
        filter.FakeClick(); markerSnap.FakeClick();
        var markDisplay = FindButton(all, "Protocol markers: ON"); markDisplay.FakeClick();
        Check(!markerSnap.IsEnabled && markerSnap.Content.ToString() == "Marker snap: OFF", "hiding markers disarms their snap mode");
        markDisplay.FakeClick(); markerSnap.FakeClick(); grid.FakeClick();
        Check(markerSnap.IsEnabled && markerSnap.Content.ToString() == "Marker snap: ON", "bit grid visibility does not affect marker snap");
        grid.FakeClick(); chart.SetVisibleMask(0);
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y0));
        chart.FakeMove(Move(plot.Left + plot.Width * (.25 + toleranceOffset), y0, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.25 + toleranceOffset), y0));
        Check(Near(chart.CursorA, .25 + toleranceOffset) && chart.CursorSnapInfo.Contains("no visible lane; free"),
            "marker snap cannot borrow a hidden lane");
        load.FakeClick(); markerSnap.FakeClick();
        chart.FakeDown(Down(plot.Left + plot.Width * chart.CursorA, y1));
        chart.FakeMove(Move(plot.Left + plot.Width * (.76 - toleranceOffset), y1, MouseButtonState.Pressed));
        chart.FakeUp(Up(plot.Left + plot.Width * (.76 - toleranceOffset), y1));
        Check(Near(chart.CursorA, .76) && chart.CursorSnapInfo.Contains("DEC explicit marker [G2 mark]"),
            "decoder marker preserves its explicit lane and provenance");
        var i2c = FindButton(all, "I2C DEC TEST"); i2c.FakeClick();
        Check(markerSnap.Content.ToString() == "Marker snap: OFF" && markerSnap.IsEnabled,
            "replacing protocol snapshot resets marker mode");
        markerSnap.FakeClick(); plot = PlotRecord(Render(chart)).Rect;
        double start = Enf.OcsFFT.App.Views.ChartLabProtocol.I2cComparison(false).Result.Rows[0].StartSeconds;
        double startX = plot.Left + plot.Width * ((start - chart.Viewport.XMin) / chart.Viewport.XSpan);
        double cursorX = plot.Left + plot.Width * ((chart.CursorA - chart.Viewport.XMin) / chart.Viewport.XSpan);
        double sdaY = plot.Top + plot.Height * .875;
        chart.FakeDown(Down(cursorX, sdaY));
        chart.FakeMove(Move(startX + 2, sdaY, MouseButtonState.Pressed));
        chart.FakeUp(Up(startX + 2, sdaY));
        Check(Near(chart.CursorA, start) && chart.CursorSnapInfo.Contains("SIM SDA: DEC explicit marker [START]")
            && chart.CursorSnapInfo.Contains("lane is a display convention"),
            "I2C simulated SDA cursor snaps to the actual derived decoder START marker");
        FindButton(all, "Analog clean").FakeClick();
        Check(!markerSnap.IsEnabled && markerSnap.Content.ToString() == "Marker snap: OFF", "leaving protocol data clears marker mode");
    }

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
        surface.FakeDown(Down(left + width * .2, y)); surface.FakeUp(Up(left + width * .25, y));
        Check(Near(surface.CursorA, .25) && surface.IsFullView,
            "cursor consumes release-only endpoint without moving viewport");
        surface.FakeDown(Down(left + width * surface.CursorA, y));
        surface.FakeMove(Move(left + width * .2, y, MouseButtonState.Pressed));
        surface.FakeUp(Up(left + width * .2, y));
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
