// Actual synthetic UART decoder comparison controls against fake WPF.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void DecoderComparisonUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var clean = FindButton(all, "UART DEC TEST"); var error = FindButton(all, "UART DEC parity ERR");
        var gap = FindButton(all, "UART DEC gap TEST");
        Check(chart != null && clean != null && error != null && gap != null, "decoder comparison controls are reachable");
        if (chart == null || clean == null || error == null || gap == null) return;
        chart.FakeResize(1200, 800); clean.FakeClick(); var ctx = Render(chart);
        Check(chart.SeriesCount == 2 && chart.ProtocolGuideCount == 49 && chart.ProtocolSuppressed == 0
            && ctx.Texts.Contains("B0 0x45 'E'") && ctx.Texts.Contains("0x45 'E'")
            && ctx.Texts.Contains("0xA5") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "product encoder and decoder byte guides both render on separate synthetic lanes");
        Check(all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("8× simulated preview") && ((TextBlock)e).Text.Contains("no device capture or output"))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("0x45 'E'") && ((TextBlock)e).Text.Contains("0xA5")),
            "simulation provenance and actual decoder row texts are visible");
        var filter = FindButton(all, "Protocol: ALL");
        Check(filter != null && filter.IsEnabled, "decoder comparison source filter is enabled");
        if (filter == null) return;
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && ctx.Texts.Contains("B0 0x45 'E'") && !ctx.Texts.Contains("0x45 'E'"),
            "ENC filter hides the decoder word guide");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 2 && !ctx.Texts.Contains("B0 0x45 'E'") && ctx.Texts.Contains("0x45 'E'"),
            "DEC filter hides encoder guides without hiding the decoder word");
        error.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 50 && ctx.Texts.Contains("PARITY ERR")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("parity error") && ((TextBlock)e).Text.Contains("row start")),
            "intentional parity mismatch is surfaced as row text and a clearly-derived marker");
        gap.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 25 && !ctx.Texts.Contains("0x45 'E'")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("No decoded rows.") && ((TextBlock)e).Text.Contains("discontinuities"))
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "intentional seam shows product warning and no invented decoder labels");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0, "switching data clears decoder results and markers");
        var markerFirst = FindButton(all, "Marker first"); var markerPrev = FindButton(all, "Marker prev");
        var markerNext = FindButton(all, "Marker next");
        Check(markerFirst != null && markerPrev != null && markerNext != null,
            "known marker event navigation is visible and independent of cycle navigation");
        var i2c = FindButton(all, "I2C DEC TEST"); var i2cGap = FindButton(all, "I2C DEC gap TEST");
        Check(i2c != null && i2cGap != null, "clean and seam I2C decoder comparison controls are reachable");
        if (i2c == null || i2cGap == null) return;
        i2c.FakeClick(); ctx = Render(chart);
        Check(chart.SeriesCount == 4 && chart.ProtocolGuideCount == 49 && chart.ProtocolSuppressed == 0
            && ctx.Texts.Contains("ENC SCL") && ctx.Texts.Contains("ENC SDA")
            && ctx.Texts.Contains("SIM SCL") && ctx.Texts.Contains("SIM SDA")
            && ctx.Texts.Contains("0x50 W") && ctx.Texts.Contains("0x45 'E'")
            && ctx.Texts.Contains("START") && ctx.Texts.Contains("STOP")
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "four I2C lanes render decoder byte and condition markers without invalid geometry");
        Check(all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("8× simulated preview") && ((TextBlock)e).Text.Contains("no device capture or output"))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("ACK is generated, not observed") && ((TextBlock)e).Text.Contains("row starts")
            && ((TextBlock)e).Text.Contains("command/cycle lane is a display convention")
            && ((TextBlock)e).Text.Contains("row markers are assigned to SIM SDA by convention")),
            "I2C comparison discloses generated ACK, simulated source and derived condition markers");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && ctx.Texts.Contains("Addr 0x50 W +ACK") && !ctx.Texts.Contains("0x50 W"),
            "I2C ENC filter hides the decoder address rather than the preview cycle");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 2 && !ctx.Texts.Contains("Addr 0x50 W +ACK") && ctx.Texts.Contains("0x50 W"),
            "I2C DEC filter retains only decoder-supplied address annotation");
        i2cGap.FakeClick(); filter.FakeClick(); filter.FakeClick(); ctx = Render(chart);
        Check(chart.SeriesCount == 4 && chart.ProtocolGuideCount == 29 && chart.ProtocolMask == 2
            && !ctx.Texts.Contains("0x50 W") && !ctx.Texts.Contains("0x45 'E'")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("discontinuities")) && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "I2C seam keeps the decoder warning but does not draw absent partial bytes");
        if (markerFirst == null || markerPrev == null || markerNext == null) return;
        i2c.FakeClick(); chart.ZoomIn(); chart.ZoomIn();
        var markerState = all.Find(el => el is TextBlock && ((TextBlock)el).Text != null
            && ((TextBlock)el).Text.StartsWith("Marker: ")) as TextBlock;
        var beforeMarkerView = chart.Viewport; var beforeLanes = chart.LaneWindow;
        var markerPlot = PlotRecord(Render(chart)).Rect;
        chart.FakeDown(Down(markerPlot.Left + markerPlot.Width * .3, markerPlot.Top + markerPlot.Height * .5));
        markerFirst.FakeClick(); var startFocus = chart.ProtocolMarkerFocus;
        Check(markerState != null && !chart.IsMouseCaptured && chart.ProtocolMarkerCount == 2 && chart.ProtocolMarkerPosition == 0
            && startFocus != null && startFocus.Source == NativeProtocolSource.Decoder && startFocus.Lane == 3 && startFocus.Label == "START"
            && Near(chart.Viewport.XSpan, beforeMarkerView.XSpan) && chart.Viewport.XMin <= startFocus.Start && chart.Viewport.XMax >= startFocus.Start
            && chart.Viewport.YMin == beforeMarkerView.YMin && chart.Viewport.YMax == beforeMarkerView.YMax
            && chart.LaneWindow.Start == beforeLanes.Start && chart.LaneWindow.Span == beforeLanes.Span
            && markerState.Text.Contains("1/2") && markerState.Text.Contains("DEC · lane 4 · START")
            && markerState.Text.Contains("lane: display convention")
            && !markerPrev.IsEnabled && markerNext.IsEnabled,
            "first I2C marker cancels drag, retains scale and lanes, and labels source and event");
        markerNext.FakeClick(); var stopFocus = chart.ProtocolMarkerFocus; var lastMarkerView = chart.Viewport;
        Check(stopFocus != null && stopFocus.Label == "STOP" && chart.ProtocolMarkerPosition == 1 && markerState.Text.Contains("2/2")
            && markerPrev.IsEnabled && !markerNext.IsEnabled && Near(chart.Viewport.XSpan, beforeMarkerView.XSpan)
            && !chart.FocusProtocolMarker(1) && chart.Viewport.XMin == lastMarkerView.XMin && chart.Viewport.XMax == lastMarkerView.XMax,
            "next focuses STOP and never wraps past the last marker");
        markerFirst.FakeClick();
        Check(chart.ProtocolMarkerPosition == 0 && markerState.Text.Contains("START"),
            "first explicitly jumps back from the last known event");
        markerNext.FakeClick(); markerPrev.FakeClick();
        Check(chart.ProtocolMarkerPosition == 0 && markerState.Text.Contains("START") && !chart.FocusProtocolMarker(-1),
            "previous returns to START and never wraps before the first marker");
        chart.SetVisibleMask(7);
        Check(chart.ProtocolMarkerCount == 0 && !markerFirst.IsEnabled && markerState.Text.Contains("no visible known"),
            "hiding the SIM SDA lane hides its markers from navigation");
        chart.SetVisibleMask(15); chart.Fit(); markerPlot = PlotRecord(Render(chart)).Rect;
        double focusX = markerPlot.Left + markerPlot.Width * .5, focusY = markerPlot.Top + markerPlot.Height * .1;
        chart.FakeRightDown(RightDown(focusX, focusY)); chart.FakeMove(RightMove(focusX, focusY - 500));
        chart.FakeRightUp(RightUp(focusX, focusY - 500));
        Check(chart.LaneWindow.Start + chart.LaneWindow.Span <= 2 && chart.ProtocolMarkerCount == 0 && !markerFirst.IsEnabled,
            "vertical lane-window zoom excludes markers in offscreen rows even when their series is enabled");
        chart.Fit(); var showMarkers = FindButton(all, "Protocol markers: ON"); showMarkers.FakeClick();
        Check(chart.ProtocolMarkerCount == 0 && !markerFirst.IsEnabled, "marker visibility filter disables event focus");
        showMarkers.FakeClick(); filter.FakeClick();
        Check(chart.ProtocolMask == 1 && chart.ProtocolMarkerCount == 0 && !markerFirst.IsEnabled,
            "encoder-only filter excludes decoder event markers");
        filter.FakeClick();
        Check(chart.ProtocolMask == 2 && chart.ProtocolMarkerPosition == 0 && markerFirst.IsEnabled,
            "restoring decoder filter retains the last focus identity");
        i2cGap.FakeClick();
        Check(chart.ProtocolMarkerPosition == -1 && chart.ProtocolMarkerFocus == null && markerState.Text.Contains("supplied events"),
            "a new digital snapshot clears marker focus instead of reusing its old guide index");
        chart.ZoomIn(); var gapView = chart.Viewport;
        markerFirst.FakeClick(); markerNext.FakeClick();
        Check(chart.ProtocolMarkerCount == 2 && chart.ProtocolMarkerPosition == 1 && chart.ProtocolMarkerFocus.Label == "STOP"
            && Near(chart.Viewport.XSpan, gapView.XSpan) && markerState.Text.Contains("last focus only"),
            "navigation can jump across a seam to locally known STOP without claiming continuity");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0 && chart.ProtocolMarkerPosition == -1
            && chart.ProtocolMarkerFocus == null && !markerFirst.IsEnabled && markerState.Text.Contains("no visible known"),
            "leaving I2C comparison clears marker navigation identity and metadata");
        FindButton(all, "Protocol TEST").FakeClick(); markerFirst.FakeClick();
        Check(chart.ProtocolMarkerCount == 2 && chart.ProtocolMarkerFocus.Source == NativeProtocolSource.Encoder
            && chart.ProtocolMarkerFocus.Lane == 0 && markerState.Text.Contains("ENC · lane 1 · G1 mark")
            && markerState.Text.Contains("lane: unspecified"),
            "marker focus retains encoder source and lane provenance");
        markerNext.FakeClick();
        Check(chart.ProtocolMarkerFocus.Source == NativeProtocolSource.Decoder && chart.ProtocolMarkerFocus.Lane == 1
            && markerState.Text.Contains("DEC · lane 2 · G2 mark") && !markerNext.IsEnabled,
            "marker navigation can traverse distinct explicit sources and lanes in chronological order");
        var replacementDocument = ChartLabSamples.ProtocolDemo(); chart.SetDocument(replacementDocument);
        chart.SetProtocolGuides(ChartLabSamples.ProtocolDemoGuides(replacementDocument)); markerFirst.FakeClick();
        chart.SetProtocolGuides(ChartLabSamples.ProtocolDemoGuides(replacementDocument));
        Check(chart.ProtocolMarkerCount == 2 && chart.ProtocolMarkerPosition == -1 && chart.ProtocolMarkerFocus == null
            && markerState.Text.Contains("supplied events"),
            "replacing guide metadata on the same digital document clears stale marker identity");
    }
    private static void DecoderWordFrameUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var clean = FindButton(all, "UART DEC TEST"); var error = FindButton(all, "UART DEC parity ERR");
        var gap = FindButton(all, "UART DEC gap TEST"); var filter = FindButton(all, "Protocol: unavailable");
        var first = FindButton(all, "Frame first"); var next = FindButton(all, "Frame next");
        var marker = FindButton(all, "Marker first");
        Check(chart != null && clean != null && error != null && gap != null && filter != null
            && first != null && next != null && marker != null, "decoder word-frame controls are reachable");
        if (chart == null || clean == null || error == null || gap == null || filter == null || first == null || next == null || marker == null) return;
        chart.FakeResize(1200, 800); clean.FakeClick(); filter.FakeClick(); filter.FakeClick();
        Check(chart.ProtocolMask == 2 && chart.ProtocolFrameCount == 2 && first.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Decoder word bands copy explicit annotation spans")
                && ((TextBlock)e).Text.Contains("row errors remain separate")),
            "decoder-only view exposes exactly two word spans and discloses separate row verdicts");
        first.FakeClick(); var frame = chart.ProtocolFrameFocus; var ctx = Render(chart);
        Check(frame != null && frame.Source == NativeProtocolSource.Decoder && frame.Lane == 1
            && frame.Label == "0x45 'E'" && frame.GroupId == 0 && frame.LaneProvenance == NativeProtocolLaneProvenance.SourceRole
            && chart.ProtocolFramePosition == 0 && ProtocolLines(ctx, 0x9A, 0xE5).Count == 4
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Frame: 1/2") && ((TextBlock)e).Text.Contains("group unspecified")),
            "first UART word frame highlights exact decoder-provided span with explicit unassigned group");
        next.FakeClick(); frame = chart.ProtocolFrameFocus;
        Check(frame != null && frame.Label == "0xA5" && chart.ProtocolFramePosition == 1 && !next.IsEnabled,
            "next UART decoder frame reaches the second word without wrapping");
        error.FakeClick(); filter.FakeClick(); filter.FakeClick(); first.FakeClick(); marker.FakeClick();
        Check(chart.ProtocolFrameCount == 2 && chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.Label == "0x45 'E'"
            && chart.ProtocolMarkerFocus != null && chart.ProtocolMarkerFocus.Label == "PARITY ERR"
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("parity error")),
            "parity error row, derived marker and selected word span remain independently visible");
        gap.FakeClick(); filter.FakeClick(); filter.FakeClick();
        Check(chart.ProtocolMask == 2 && chart.ProtocolFrameCount == 0 && chart.ProtocolFrameFocus == null && !first.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("discontinuities")),
            "seam snapshot has no fabricated decoder frame and retains the decoder warning");
    }

    private static void I2cWordFrameUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var clean = FindButton(all, "I2C DEC TEST"); var gap = FindButton(all, "I2C DEC gap TEST");
        var filter = FindButton(all, "Protocol: unavailable"); var first = FindButton(all, "Frame first");
        var next = FindButton(all, "Frame next"); var marker = FindButton(all, "Marker first");
        Check(chart != null && clean != null && gap != null && filter != null && first != null && next != null && marker != null,
            "I2C decoder word-frame controls are reachable");
        if (chart == null || clean == null || gap == null || filter == null || first == null || next == null || marker == null) return;
        chart.FakeResize(1200, 800); clean.FakeClick(); filter.FakeClick(); filter.FakeClick();
        Check(chart.ProtocolMask == 2 && chart.ProtocolFrameCount == 2 && chart.ProtocolMarkerCount == 2
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("not a transaction or a complete ACK cell")
                && ((TextBlock)e).Text.Contains("START/RESTART/STOP remain conditions")),
            "I2C decoder-only view distinguishes two supplied byte spans from two condition events");
        first.FakeClick(); var frame = chart.ProtocolFrameFocus;
        Check(frame != null && frame.Source == NativeProtocolSource.Decoder && frame.Lane == 3
            && frame.Label == "0x50 W" && frame.GroupId == 0 && frame.LaneProvenance == NativeProtocolLaneProvenance.SourceRole
            && chart.ProtocolFramePosition == 0 && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 4,
            "first I2C decoder byte frame keeps exact SDA role, group and supplied annotation");
        next.FakeClick(); frame = chart.ProtocolFrameFocus; marker.FakeClick();
        Check(frame != null && frame.Label == "0x45 'E'" && chart.ProtocolFramePosition == 1 && !next.IsEnabled
            && chart.ProtocolMarkerFocus != null && chart.ProtocolMarkerFocus.Label == "START"
            && chart.ProtocolFrameFocus == frame,
            "I2C data frame and START marker can be inspected independently without wrapping");
        gap.FakeClick(); filter.FakeClick(); filter.FakeClick();
        Check(chart.ProtocolMask == 2 && chart.ProtocolFrameCount == 0 && chart.ProtocolFrameFocus == null && !first.IsEnabled
            && chart.ProtocolMarkerCount == 2 && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("discontinuities")),
            "I2C seam leaves condition events but offers no invented byte frames");
    }

}
