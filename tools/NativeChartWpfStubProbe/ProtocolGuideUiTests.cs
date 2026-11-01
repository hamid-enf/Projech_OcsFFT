// Actual explicit-guide drawing and filters against fake WPF; not real rendering.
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
    private static List<LineRecord> ProtocolLines(DrawingContext ctx, byte red, byte green)
    { return ctx.Lines.FindAll(l => l.Color.R == red && l.Color.G == green); }
    private static int ProtocolFills(DrawingContext ctx, byte red, byte green)
    { return ctx.RectangleRecords.FindAll(r => r.Color.R == red && r.Color.G == green).Count; }
    private static void ProtocolGuideUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var analog = FindButton(all, "Analog clean");
        var unavailable = FindButton(all, "Protocol: unavailable");
        Check(chart != null && load != null && analog != null && unavailable != null && !unavailable.IsEnabled,
            "protocol fixture is separately reachable and guide filter is initially unavailable");
        if (chart == null || load == null || analog == null || unavailable == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); var ctx = Render(chart); var plot = PlotRecord(ctx).Rect;
        var filter = FindButton(all, "Protocol: ALL");
        var encLines = ProtocolLines(ctx, 0x62, 0xDD); var decLines = ProtocolLines(ctx, 0xDF, 0xA6);
        var marks = ProtocolLines(ctx, 0xF8, 0xD2);
        Check(chart.Layout == NativeChartLayout.DigitalLanes && chart.SeriesCount == 2 && chart.ProtocolGuideCount == 12 && chart.ProtocolSuppressed == 2
            && filter != null && filter.IsEnabled && all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
                && ((TextBlock)x).Text.Contains("12 explicit protocol guides") && ((TextBlock)x).Text.Contains("2 suppressed")),
            "fixture reports explicit metadata and conservative suppression");
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
            && ((TextBlock)x).Text.Contains("no product encoder/decoder connection")), "fixture explicitly disclaims product protocol connection");
        Check(encLines.Count == 8 && decLines.Count == 8 && marks.Count == 2 && ProtocolFills(ctx, 0x1B, 0x43) == 4
            && ProtocolFills(ctx, 0x42, 0x2D) == 4 && ctx.Texts.Contains("ENC G1 0x5") && ctx.Texts.Contains("DEC G2 0x3")
            && ctx.Texts.Contains("G1 b0=1") && ctx.Texts.Contains("G1 b1=0") && ctx.Texts.Contains("G1 b2=1")
            && !ctx.Texts.Contains("ENC unknown") && !ctx.Texts.Contains("DEC unknown") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "frame/bit bands and markers render only continuously covered explicit guides");
        Check(encLines.Count == 8 && decLines.Count == 8 && encLines.TrueForAll(l => l.Dashed)
            && decLines.TrueForAll(l => l.Dashed) && ctx.AmberLines > 0
            && ctx.Lines.FindAll(l => l.Color.R == 0xEC && l.Color.G == 0xB0).TrueForAll(l => !l.Dashed),
            "explicit vertical encoder and decoder boundaries are dashed without changing the digital waveform");
        double[] eb = { .08, .17, .25, .38 }, db = { .54, .64, .76, .88 };
        bool exact = true;
        foreach (double v in eb) if (!encLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * v) && Near(l.End.X, l.Start.X))) exact = false;
        foreach (double v in db) if (!decLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * v) && Near(l.End.X, l.Start.X))) exact = false;
        Check(exact && marks.Exists(l => Near(l.Start.X, plot.Left + plot.Width * .17))
            && marks.Exists(l => Near(l.Start.X, plot.Left + plot.Width * .76)), "drawn bit and marker positions are supplied nonuniform timestamps");
        // Frame and bit labels are centered within their own visible bands;
        // the dashed upper/lower borders distinguish the text strip from the trace.
        var frame = ctx.RectangleRecords.Find(r => r.Color.R == 0x1B && r.Color.G == 0x43
            && Near(r.Rect.Left, plot.Left + plot.Width * .08) && Near(r.Rect.Right, plot.Left + plot.Width * .38));
        var bit = ctx.RectangleRecords.Find(r => r.Color.R == 0x1B && r.Color.G == 0x43
            && Near(r.Rect.Left, plot.Left + plot.Width * .08) && Near(r.Rect.Right, plot.Left + plot.Width * .17));
        var frameLabel = ctx.TextRecords.Find(r => r.Text == "ENC G1 0x5");
        var bitLabel = ctx.TextRecords.Find(r => r.Text == "G1 b0=1");
        Check(frame != null && bit != null && frameLabel != null && bitLabel != null
            && Near(frameLabel.Point.X + frameLabel.Width / 2, (frame.Rect.Left + frame.Rect.Right) / 2)
            && Near(frameLabel.Point.Y + frameLabel.Height / 2, (frame.Rect.Top + frame.Rect.Bottom) / 2)
            && Near(bitLabel.Point.X + bitLabel.Width / 2, (bit.Rect.Left + bit.Rect.Right) / 2)
            && Near(bitLabel.Point.Y + bitLabel.Height / 2, (bit.Rect.Top + bit.Rect.Bottom) / 2),
            "protocol frame and bit texts are centered in their visible bands");
        var encBorders = ProtocolLines(ctx, 0x3E, 0xB8);
        var decBorders = ProtocolLines(ctx, 0xB9, 0x76);
        Check(encBorders.Count == 8 && decBorders.Count == 8
            && encBorders.TrueForAll(l => l.Dashed && Near(l.Start.Y, l.End.Y))
            && decBorders.TrueForAll(l => l.Dashed && Near(l.Start.Y, l.End.Y))
            && frame != null && encBorders.Exists(l => Near(l.Start.Y, frame.Rect.Top)
                && Near(l.Start.X, frame.Rect.Left) && Near(l.End.X, frame.Rect.Right))
            && encBorders.Exists(l => Near(l.Start.Y, frame.Rect.Bottom)
                && Near(l.Start.X, frame.Rect.Left) && Near(l.End.X, frame.Rect.Right)),
            "both edges of each known source band are dashed and bounded to its visible span");
        bool refused = false; var other = ChartLabSamples.ProtocolDemo();
        try { chart.SetProtocolGuides(ChartLabSamples.ProtocolDemoGuides(other)); } catch (ArgumentException) { refused = true; }
        Check(refused && chart.ProtocolGuideCount == 12 && chart.ProtocolMask == 3, "guides from a different snapshot are refused atomically");
        if (filter == null) return;
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && filter.Content.ToString() == "Protocol: ENC" && ProtocolFills(ctx, 0x1B, 0x43) == 4
            && ProtocolFills(ctx, 0x42, 0x2D) == 0 && ProtocolLines(ctx, 0xF8, 0xD2).Count == 1, "ENC filter hides DEC metadata only");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 2 && filter.Content.ToString() == "Protocol: DEC" && ProtocolFills(ctx, 0x1B, 0x43) == 0
            && ProtocolFills(ctx, 0x42, 0x2D) == 4 && ProtocolLines(ctx, 0xF8, 0xD2).Count == 1, "DEC filter hides ENC metadata only");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 0 && filter.Content.ToString() == "Protocol: OFF" && ProtocolFills(ctx, 0x1B, 0x43) == 0
            && ProtocolFills(ctx, 0x42, 0x2D) == 0 && ProtocolLines(ctx, 0xF8, 0xD2).Count == 0 && ctx.AmberLines > 0,
            "OFF hides guides without hiding the original digital trace");
        filter.FakeClick(); chart.SetVisibleMask(2); ctx = Render(chart);
        Check(chart.ProtocolMask == 3 && ProtocolFills(ctx, 0x1B, 0x43) == 0 && ProtocolFills(ctx, 0x42, 0x2D) == 4
            && ProtocolLines(ctx, 0xF8, 0xD2).Count == 1, "hidden lanes never retain their guides");
        chart.SetVisibleMask(3); chart.ZoomIn(); ctx = Render(chart); plot = PlotRecord(ctx).Rect;
        encLines = ProtocolLines(ctx, 0x62, 0xDD); decLines = ProtocolLines(ctx, 0xDF, 0xA6);
        Check(encLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * (.38 - .25) / .5))
            && decLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * (.54 - .25) / .5))
            && !encLines.Exists(l => Near(l.Start.X, plot.Left) && Math.Abs(l.End.Y - l.Start.Y) < 30)
            && !decLines.Exists(l => Near(l.Start.X, plot.Right) && Math.Abs(l.End.Y - l.Start.Y) < 30),
            "zoom clips bands without inventing frame edges at viewport borders");
        analog.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0 && !filter.IsEnabled
            && ProtocolFills(ctx, 0x1B, 0x43) == 0 && ProtocolFills(ctx, 0x42, 0x2D) == 0,
            "switching document clears guides, filter and stale protocol drawing");
        load.FakeClick(); ctx = Render(chart);
        var bands = FindButton(all, "Protocol bands: ON"); var bits = FindButton(all, "Protocol bits: ON");
        var markers = FindButton(all, "Protocol markers: ON");
        Check(bands != null && bits != null && markers != null && bands.IsEnabled && bits.IsEnabled && markers.IsEnabled,
            "frame/cycle bands, explicit bit cells and markers have independent display controls");
        if (bands == null || bits == null || markers == null) return;
        int traceLines = ctx.AmberLines, suppressed = chart.ProtocolSuppressed;
        bits.FakeClick(); ctx = Render(chart);
        Check(bits.Content.ToString() == "Protocol bits: OFF" && ProtocolFills(ctx, 0x1B, 0x43) == 1
            && ProtocolFills(ctx, 0x42, 0x2D) == 1 && ProtocolLines(ctx, 0xF8, 0xD2).Count == 2
            && ctx.Texts.Contains("ENC G1 0x5") && !ctx.Texts.Contains("G1 b0=1")
            && chart.ProtocolSuppressed == suppressed && chart.VisibleMask == 3 && ctx.AmberLines == traceLines,
            "bits off hides only explicit bit cells and their edges, retaining bands, markers, trace and suppression count");
        bands.FakeClick(); ctx = Render(chart);
        Check(ProtocolFills(ctx, 0x1B, 0x43) == 0 && ProtocolFills(ctx, 0x42, 0x2D) == 0
            && ProtocolLines(ctx, 0xF8, 0xD2).Count == 2 && ctx.AmberLines == traceLines,
            "bands off leaves markers and the digital trace visible");
        markers.FakeClick(); ctx = Render(chart);
        Check(markers.Content.ToString() == "Protocol markers: OFF" && ProtocolLines(ctx, 0xF8, 0xD2).Count == 0
            && ProtocolFills(ctx, 0x1B, 0x43) == 0 && ProtocolFills(ctx, 0x42, 0x2D) == 0 && ctx.AmberLines == traceLines,
            "all three details off hide metadata without hiding or changing the trace");
        bits.FakeClick(); ctx = Render(chart);
        Check(bits.Content.ToString() == "Protocol bits: ON" && ProtocolFills(ctx, 0x1B, 0x43) == 3
            && ProtocolFills(ctx, 0x42, 0x2D) == 3 && ctx.Texts.Contains("G1 b0=1")
            && !ctx.Texts.Contains("ENC G1 0x5") && !ctx.Texts.Contains("ENC unknown")
            && chart.ProtocolSuppressed == suppressed, "bits alone still use known source timestamps and suppress gaps");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && ProtocolFills(ctx, 0x1B, 0x43) == 3 && ProtocolFills(ctx, 0x42, 0x2D) == 0,
            "detail and encoder/decoder source filters are independent");
        load.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 3 && bands.Content.ToString() == "Protocol bands: ON"
            && bits.Content.ToString() == "Protocol bits: ON" && markers.Content.ToString() == "Protocol markers: ON"
            && ProtocolFills(ctx, 0x1B, 0x43) == 4 && ProtocolLines(ctx, 0xF8, 0xD2).Count == 2,
            "new explicit guide snapshot resets independent controls to visible");
        var uart = FindButton(all, "UART ENC TEST"); if (uart != null) uart.FakeClick(); ctx = Render(chart);
        bands.FakeClick(); ctx = Render(chart);
        Check(uart != null && chart.ProtocolGuideCount == 23 && !ctx.Texts.Contains("CMD G1")
            && !ctx.Texts.Contains("B0 0x45 'E'") && ProtocolFills(ctx, 0x1B, 0x43) == 20,
            "band filter hides UART command and byte cycles while retaining 20 explicit bit cells");
        var parity = FindButton(all, "UART DEC parity ERR"); if (parity != null) parity.FakeClick();
        ctx = Render(chart); bool hadMarker = ctx.Texts.Contains("PARITY ERR"); markers.FakeClick(); ctx = Render(chart);
        Check(parity != null && hadMarker && !ctx.Texts.Contains("PARITY ERR") && chart.ProtocolGuideCount == 50
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("parity error")),
            "hiding a parity marker does not hide the original decoder error summary");
        bool combinations = true;
        for (int mask = 0; mask < 8; mask++)
        {
            load.FakeClick();
            if ((mask & 1) == 0) chart.ToggleProtocolDetail(NativeProtocolDetails.Bands);
            if ((mask & 2) == 0) chart.ToggleProtocolDetail(NativeProtocolDetails.Bits);
            if ((mask & 4) == 0) chart.ToggleProtocolDetail(NativeProtocolDetails.Markers);
            int[] sources = { 3, 1, 2, 0 };
            foreach (int source in sources)
            {
                ctx = Render(chart);
                int perSource = ((mask & 1) != 0 ? 1 : 0) + ((mask & 2) != 0 ? 3 : 0);
                int expectedMarks = ((mask & 4) != 0 ? ((source & 1) != 0 ? 1 : 0) + ((source & 2) != 0 ? 1 : 0) : 0);
                combinations &= chart.ProtocolMask == source && (int)chart.ProtocolDetails == mask
                    && ProtocolFills(ctx, 0x1B, 0x43) == ((source & 1) != 0 ? perSource : 0)
                    && ProtocolFills(ctx, 0x42, 0x2D) == ((source & 2) != 0 ? perSource : 0)
                    && ProtocolLines(ctx, 0xF8, 0xD2).Count == expectedMarks && chart.ProtocolSuppressed == 2
                    && ctx.AmberLines == traceLines && !ctx.Texts.Contains("ENC unknown") && !ctx.Texts.Contains("DEC unknown")
                    && ctx.ClipDepth == 0 && !ctx.NonFinitePoint;
                chart.CycleProtocolGuides();
            }
        }
        Check(combinations, "all 32 detail/source filter combinations preserve explicit suppression and the original digital trace");
        NativeProtocolDetails beforeInvalid = chart.ProtocolDetails; bool invalidDetail = false;
        try { chart.ToggleProtocolDetail((NativeProtocolDetails)3); } catch (ArgumentOutOfRangeException) { invalidDetail = true; }
        Check(invalidDetail && chart.ProtocolDetails == beforeInvalid, "invalid combined detail toggle is refused atomically");
        analog.FakeClick();
        Check(!bands.IsEnabled && !bits.IsEnabled && !markers.IsEnabled && chart.ProtocolGuideCount == 0
            && chart.ProtocolDetails == NativeProtocolDetails.None,
            "switching away disables all protocol-detail controls");

        load.FakeClick(); ctx = Render(chart);
        var grid = FindButton(all, "Bit grid: ON"); var badges = FindButton(all, "Bit badges: ON");
        Check(grid != null && badges != null && grid.IsEnabled && badges.IsEnabled,
            "bit boundary grid and bit badges have independent controls");
        if (grid == null || badges == null) return;
        int originalTrace = ctx.AmberLines;
        grid.FakeClick(); ctx = Render(chart);
        Check(grid.Content.ToString() == "Bit grid: OFF" && ProtocolLines(ctx, 0x62, 0xDD).Count == 2
            && ProtocolLines(ctx, 0xDF, 0xA6).Count == 2 && ProtocolFills(ctx, 0x1B, 0x43) == 4
            && ProtocolFills(ctx, 0x42, 0x2D) == 4 && ctx.Texts.Contains("G1 b0=1")
            && ProtocolLines(ctx, 0xF8, 0xD2).Count == 2 && ctx.AmberLines == originalTrace,
            "bit grid off leaves badges, frame edges, markers and the waveform unchanged");
        badges.FakeClick(); ctx = Render(chart);
        Check(badges.Content.ToString() == "Bit badges: OFF" && ProtocolLines(ctx, 0x62, 0xDD).Count == 2
            && ProtocolLines(ctx, 0xDF, 0xA6).Count == 2 && ProtocolFills(ctx, 0x1B, 0x43) == 1
            && ProtocolFills(ctx, 0x42, 0x2D) == 1 && !ctx.Texts.Contains("G1 b0=1")
            && ctx.Texts.Contains("ENC G1 0x5") && ctx.AmberLines == originalTrace,
            "bit grid and badges both off hide only bit overlays");
        grid.FakeClick(); ctx = Render(chart);
        Check(ProtocolLines(ctx, 0x62, 0xDD).Count == 8 && ProtocolLines(ctx, 0xDF, 0xA6).Count == 8
            && ProtocolFills(ctx, 0x1B, 0x43) == 1 && ProtocolFills(ctx, 0x42, 0x2D) == 1
            && !ctx.Texts.Contains("G1 b0=1") && chart.ProtocolSuppressed == 2 && ctx.AmberLines == originalTrace,
            "bit grid alone retains only explicit known boundaries without inventing badges or crossing gaps");
        bits.FakeClick(); ctx = Render(chart);
        Check(!grid.IsEnabled && !badges.IsEnabled && ProtocolLines(ctx, 0x62, 0xDD).Count == 2
            && ProtocolFills(ctx, 0x1B, 0x43) == 1 && ctx.AmberLines == originalTrace,
            "master bit filter hides both details and disables subordinate controls");
        bits.FakeClick(); ctx = Render(chart);
        Check(grid.IsEnabled && badges.IsEnabled && grid.Content.ToString() == "Bit grid: ON"
            && badges.Content.ToString() == "Bit badges: OFF" && ProtocolLines(ctx, 0x62, 0xDD).Count == 8,
            "master bit filter restores prior independent grid and badge choices");
        var directDocument = ChartLabSamples.ProtocolDemo();
        var directGuides = ChartLabSamples.ProtocolDemoGuides(directDocument);
        var directSurface = new NativeChartSurface(); directSurface.SetDocument(directDocument);
        directSurface.SetProtocolGuides(directGuides); directSurface.ToggleProtocolBitGrid(); directSurface.ToggleProtocolBitBadges();
        directSurface.SetProtocolGuides(directGuides);
        Check(directSurface.ProtocolBitGridVisible && directSurface.ProtocolBitBadgesVisible,
            "rebinding guides on the same document restores grid and badge defaults");
        load.FakeClick();
        Check(grid.Content.ToString() == "Bit grid: ON" && badges.Content.ToString() == "Bit badges: ON",
            "new guide snapshot restores both bit display defaults");
        analog.FakeClick();
        Check(!grid.IsEnabled && !badges.IsEnabled && grid.Content.ToString() == "Bit grid: unavailable"
            && badges.Content.ToString() == "Bit badges: unavailable",
            "switching away disables and clears bit control status");

    }

    private static void BitInspectionUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST");
        Check(chart != null && load != null, "protocol bit inspection fixture is reachable");
        if (chart == null || load == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); var plot = PlotRecord(Render(chart)).Rect;
        double y0 = plot.Top + plot.Height * .25, y1 = plot.Top + plot.Height * .75;
        double x = plot.Left + plot.Width * .1; NativeViewport view = chart.Viewport;
        chart.FakeDown(Down(x, y0)); chart.FakeUp(Up(x, y0));
        var focus = chart.ProtocolBitFocus;
        Check(focus != null && focus.Source == NativeProtocolSource.Encoder && focus.Label == "G1 b0=1"
            && focus.Start == .08 && focus.End == .17 && chart.Viewport.XMin == view.XMin && chart.Viewport.XMax == view.XMax
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text)
                && ((TextBlock)v).Text.Contains("Bit: ENC") && ((TextBlock)v).Text.Contains("G1 b0=1")
                && ((TextBlock)v).Text.Contains("unspecified") && ((TextBlock)v).Text.Contains("not acquisition or measurement")),
            "click selects an explicit bit and shows exact source/lane provenance without moving the view");
        x = plot.Left + plot.Width * .2;
        chart.FakeDown(Down(x, y0)); chart.FakeUp(Up(x, y0));
        Check(chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "G1 b1=0",
            "another bit click selects its supplied label rather than dividing a frame");
        x = plot.Left + plot.Width * .46;
        chart.FakeDown(Down(x, y0)); chart.FakeUp(Up(x, y0));
        Check(chart.ProtocolBitFocus == null, "clicking the synthetic gap clears selection without inventing a bit");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides(); // DEC only
        x = plot.Left + plot.Width * .7;
        chart.FakeDown(Down(x, y1)); chart.FakeUp(Up(x, y1));
        focus = chart.ProtocolBitFocus;
        Check(focus != null && focus.Source == NativeProtocolSource.Decoder && focus.Label == "G2 b1=1"
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("Bit: DEC")),
            "decoder bit selection honours source and visible lane");
        chart.ToggleProtocolDetail(NativeProtocolDetails.Bits);
        Check(chart.ProtocolBitFocus == null && !chart.CanInspectProtocolBits, "hiding the master bit layer hides inspection");
        chart.ToggleProtocolDetail(NativeProtocolDetails.Bits);
        Check(chart.ProtocolBitFocus == focus, "restoring the layer restores only the prior snapshot's focus");
        chart.ToggleProtocolBitGrid(); chart.ToggleProtocolBitBadges();
        Check(chart.ProtocolBitFocus == null && !chart.CanInspectProtocolBits, "invisible grid and badges cannot be inspected");
        chart.ToggleProtocolBitGrid();
        Check(chart.ProtocolBitFocus == focus && chart.CanInspectProtocolBits, "restoring a visible bit representation restores inspection");
        var cleanDoc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("D", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        chart.SetDocument(cleanDoc);
        chart.SetProtocolGuides(new NativeProtocolGuides(cleanDoc, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, .1, .9, "one"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 0, .2, .8, "two") }));
        Check(chart.ProtocolBitFocus == null, "new guide snapshot never inherits the previous bit selection");
        plot = PlotRecord(Render(chart)).Rect; x = plot.Left + plot.Width * .5; double y = plot.Top + plot.Height * .5;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(chart.ProtocolBitFocus == null && chart.ProtocolBitMessage.Contains("Overlapping")
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("no bit chosen")),
            "overlapping visible bits never silently choose a source");
        chart.CycleProtocolGuides(); // encoder only
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "one", "source filter resolves an otherwise ambiguous click");
        focus = chart.ProtocolBitFocus; view = chart.Viewport;
        chart.SetProtocolGuides(new NativeProtocolGuides(cleanDoc, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, .1, .9, "new") }));
        Check(chart.ProtocolBitFocus == null, "rebinding guides on the same document clears previous bit identity");
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y)); focus = chart.ProtocolBitFocus;
        chart.FakeDown(Down(x, y)); chart.FakeMove(Move(x + 50, y, MouseButtonState.Pressed)); chart.FakeUp(Up(x + 50, y));
        Check(chart.ProtocolBitFocus == focus && chart.Viewport.XMin != view.XMin, "left drag remains pan, not a bit click");
        load.FakeClick(); Check(chart.ProtocolBitFocus == null, "reloading a fixture clears previous snapshot selection");
    }

    private static void BitNavigationUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var first = FindButton(all, "Bit first");
        var prev = FindButton(all, "Bit prev"); var next = FindButton(all, "Bit next");
        Check(chart != null && load != null && first != null && prev != null && next != null && !first.IsEnabled,
            "bit navigation is available and disabled outside protocol data");
        if (chart == null || load == null || first == null || prev == null || next == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); chart.ZoomIn(); NativeViewport before = chart.Viewport;
        Check(chart.ProtocolBitCount == 6 && chart.ProtocolBitPosition == -1 && first.IsEnabled && !prev.IsEnabled && next.IsEnabled,
            "six visible supplied known bits are listed before selection");
        chart.SetVisibleMask(1);
        Check(chart.ProtocolBitCount == 3, "hidden decoder lane is excluded from bit navigation");
        chart.SetVisibleMask(3);
        var plot = PlotRecord(Render(chart)).Rect;
        chart.FakeDown(Down(plot.Left + plot.Width * .4, plot.Top + plot.Height * .2));
        first.FakeClick();
        Check(!chart.IsMouseCaptured && chart.ProtocolBitPosition == 0 && chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "G1 b0=1"
            && Near(chart.Viewport.XSpan, before.XSpan) && chart.Viewport.YMin == before.YMin && chart.Viewport.YMax == before.YMax
            && Near((chart.Viewport.XMin + chart.Viewport.XMax) * .5, (.08 + .17) * .5)
            && !prev.IsEnabled && next.IsEnabled,
            "first bit recenters supplied midpoint without changing scale or Y");
        next.FakeClick(); next.FakeClick(); next.FakeClick();
        Check(chart.ProtocolBitPosition == 3 && chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "G2 b0=0"
            && chart.ProtocolBitFocus.Source == NativeProtocolSource.Decoder && Near(chart.Viewport.XSpan, before.XSpan)
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text)
                && ((TextBlock)v).Text.Contains("Bit: DEC") && ((TextBlock)v).Text.Contains("4/6")
                && ((TextBlock)v).Text.Contains("not acquisition or measurement")),
            "next jumps from encoder to decoder across a gap without implying continuity");
        prev.FakeClick(); Check(chart.ProtocolBitPosition == 2 && chart.ProtocolBitFocus.Label == "G1 b2=1",
            "previous bit reverses explicit chronological order without wrapping");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides(); // decoder only
        Check(chart.ProtocolBitCount == 3 && chart.ProtocolBitPosition == -1 && chart.ProtocolBitFocus == null && !prev.IsEnabled && next.IsEnabled,
            "source filter removes the old focus from the current bit list");
        next.FakeClick(); next.FakeClick(); next.FakeClick();
        NativeViewport last = chart.Viewport; var focused = chart.ProtocolBitFocus;
        Check(chart.ProtocolBitPosition == 2 && !next.IsEnabled && !chart.FocusProtocolBit(1)
            && chart.ProtocolBitFocus == focused && chart.Viewport.XMin == last.XMin,
            "last bit refuses next atomically and does not wrap");
        chart.ToggleProtocolBitGrid(); chart.ToggleProtocolBitBadges();
        Check(chart.ProtocolBitCount == 0 && chart.ProtocolBitPosition == -1 && !first.IsEnabled && !next.IsEnabled,
            "invisible bit layers disable bit navigation");
        chart.ToggleProtocolBitGrid();
        Check(chart.ProtocolBitCount == 3 && chart.ProtocolBitPosition == 2 && first.IsEnabled,
            "restoring a bit representation restores the filtered prior focus");
        first.FakeClick(); Check(chart.ProtocolBitPosition == 0 && chart.ProtocolBitFocus.Label == "G2 b0=0",
            "first always returns to the first enabled source and lane");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolBitCount == 0 && chart.ProtocolBitFocus == null && !first.IsEnabled,
            "leaving the protocol snapshot clears and disables bit navigation");
    }

    private static void BitHighlightUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var toggle = FindButton(all, "Bit highlight: ON");
        Check(chart != null && load != null && toggle != null && !toggle.IsEnabled,
            "bit highlight is an independent display control, disabled outside protocol data");
        if (chart == null || load == null || toggle == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); var dc = Render(chart); var plot = PlotRecord(dc).Rect;
        double x = plot.Left + plot.Width * .1, y = plot.Top + plot.Height * .25;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y)); dc = Render(chart);
        var lines = ProtocolLines(dc, 0xFD, 0xF0); NativeViewport before = chart.Viewport; var focus = chart.ProtocolBitFocus;
        Check(focus != null && lines.Count == 4 && lines.TrueForAll(line => line.Thickness == 2 && !line.Dashed)
            && lines.Exists(line => Near(line.Start.X, plot.Left + plot.Width * .08) && Near(line.Start.X, line.End.X))
            && lines.Exists(line => Near(line.Start.X, plot.Left + plot.Width * .17) && Near(line.Start.X, line.End.X))
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("X: full span")),
            "unclipped selection paints two horizontal accents and only two real endpoint caps");
        toggle.FakeClick(); dc = Render(chart);
        Check(ProtocolLines(dc, 0xFD, 0xF0).Count == 0 && chart.ProtocolBitFocus == focus
            && chart.Viewport.XMin == before.XMin && chart.Viewport.XMax == before.XMax
            && toggle.Content.ToString() == "Bit highlight: OFF", "highlight off preserves selection, metadata and viewport");
        toggle.FakeClick(); dc = Render(chart);
        Check(ProtocolLines(dc, 0xFD, 0xF0).Count == 4 && chart.ProtocolBitFocus == focus,
            "highlight on restores the same selected supplied bit");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides(); dc = Render(chart);
        Check(chart.ProtocolBitFocus == null && ProtocolLines(dc, 0xFD, 0xF0).Count == 0,
            "source filter hides the selected bit and its highlight");
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("D", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        chart.SetDocument(doc); chart.SetProtocolGuides(new NativeProtocolGuides(doc, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, .1, .9, "wide") }));
        chart.ZoomIn(); chart.FocusProtocolBit(0); dc = Render(chart); plot = PlotRecord(dc).Rect;
        lines = ProtocolLines(dc, 0xFD, 0xF0);
        Check(lines.Count == 2 && lines.TrueForAll(line => Near(line.Start.Y, line.End.Y))
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("X: clipped left and right")),
            "both-clipped selection paints no fabricated vertical endpoint at the plot edges");
        chart.PanLeft(); chart.PanLeft(); dc = Render(chart); plot = PlotRecord(dc).Rect; lines = ProtocolLines(dc, 0xFD, 0xF0);
        Check(lines.Count == 3 && lines.Exists(line => Near(line.Start.X, line.End.X) && Near(line.Start.X, plot.Left + plot.Width * .2))
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("X: clipped right")),
            "right clipping keeps the actual start cap only");
        chart.PanRight(); chart.PanRight(); chart.PanRight(); chart.PanRight(); dc = Render(chart); plot = PlotRecord(dc).Rect; lines = ProtocolLines(dc, 0xFD, 0xF0);
        Check(lines.Count == 3 && lines.Exists(line => Near(line.Start.X, line.End.X) && Near(line.Start.X, plot.Left + plot.Width * .8))
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("X: clipped left")),
            "left clipping keeps the actual end cap only");
        for (int i = 0; i < 6; i++) chart.PanRight(); dc = Render(chart);
        Check(chart.ProtocolBitFocus != null && ProtocolLines(dc, 0xFD, 0xF0).Count == 0
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text) && ((TextBlock)v).Text.Contains("outside X view")),
            "offscreen selection remains metadata but draws no visible outline");
        load.FakeClick(); dc = Render(chart);
        Check(chart.ProtocolBitFocus == null && ProtocolLines(dc, 0xFD, 0xF0).Count == 0,
            "a new snapshot never highlights stale bit metadata");
    }
    private static void BitFitUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var fit = FindButton(all, "Bit fit");
        Check(chart != null && load != null && fit != null && !fit.IsEnabled,
            "bit fit is present but disabled outside a selected protocol bit");
        if (chart == null || load == null || fit == null) return;
        chart.FakeResize(900, 480); load.FakeClick();
        Check(!fit.IsEnabled, "bit fit stays disabled until a known bit is selected");
        var plot = PlotRecord(Render(chart)).Rect; double x = plot.Left + plot.Width * .1, y = plot.Top + plot.Height * .25;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        var bit = chart.ProtocolBitFocus; NativeViewport prior = chart.Viewport;
        Check(fit.IsEnabled && bit != null && bit.Label == "G1 b0=1", "a selected explicit bit enables fit");
        fit.FakeClick(); var after = chart.Viewport;
        Check(ReferenceEquals(bit, chart.ProtocolBitFocus) && Near(after.XMin, .0692) && Near(after.XMax, .1808)
            && after.YMin == prior.YMin && after.YMax == prior.YMax
            && chart.ProtocolBitHighlightEnabled && ProtocolLines(Render(chart), 0xFD, 0xF0).Count == 4,
            "bit fit zooms the selected supplied cell, retaining Y, focus and real endpoint outline");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides();
        NativeViewport hidden = chart.Viewport;
        Check(!fit.IsEnabled && !chart.FitProtocolBit() && chart.Viewport.XMin == hidden.XMin && chart.Viewport.XMax == hidden.XMax,
            "a filtered source hides the bit and cannot alter the viewport through fit");
        load.FakeClick();
        Check(chart.ProtocolBitFocus == null && !fit.IsEnabled, "rebound snapshot clears selection and disables fit");
    }
    private static void FrameNavigationUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var first = FindButton(all, "Frame first");
        var prev = FindButton(all, "Frame prev"); var next = FindButton(all, "Frame next");
        Check(chart != null && load != null && first != null && prev != null && next != null && !first.IsEnabled,
            "frame navigation exists and is disabled outside protocol fixtures");
        if (chart == null || load == null || first == null || prev == null || next == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); var before = chart.Viewport;
        Check(chart.ProtocolFrameCount == 2 && chart.ProtocolFramePosition == -1 && first.IsEnabled && next.IsEnabled && !prev.IsEnabled,
            "only two explicit locally known frames are available, not suppressed gap-crossing spans");
        first.FakeClick();
        Check(chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.Label == "ENC G1 0x5"
            && chart.ProtocolFramePosition == 0 && !prev.IsEnabled && next.IsEnabled
            && chart.Viewport.XMin <= .08 && chart.Viewport.XMax >= .38
            && chart.Viewport.YMin == before.YMin && chart.Viewport.YMax == before.YMax
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text)
                && ((TextBlock)v).Text.Contains("Frame: 1/2") && ((TextBlock)v).Text.Contains("group 1")
                && ((TextBlock)v).Text.Contains("not measurement")),
            "first frame fits explicit encoder boundaries and reports supplied group only");
        next.FakeClick();
        Check(chart.ProtocolFramePosition == 1 && chart.ProtocolFrameFocus.Label == "DEC G2 0x3"
            && !next.IsEnabled && prev.IsEnabled && !chart.FocusProtocolFrame(1)
            && all.Exists(v => v is TextBlock && !string.IsNullOrEmpty(((TextBlock)v).Text)
                && ((TextBlock)v).Text.Contains("Frame: 2/2") && ((TextBlock)v).Text.Contains("group 2")),
            "frame next goes to decoder without wrapping or asserting continuity");
        prev.FakeClick(); chart.CycleProtocolGuides(); chart.CycleProtocolGuides();
        Check(chart.ProtocolFrameCount == 1 && chart.ProtocolFrameFocus == null && !prev.IsEnabled && next.IsEnabled,
            "source filter hides previous frame focus and only enables known visible decoder frame");
        next.FakeClick(); chart.ToggleProtocolDetail(NativeProtocolDetails.Bands);
        Check(chart.ProtocolFrameCount == 0 && chart.ProtocolFrameFocus == null && !first.IsEnabled,
            "hiding frame bands disables frame navigation");
        chart.ToggleProtocolDetail(NativeProtocolDetails.Bands); load.FakeClick();
        Check(chart.ProtocolFrameFocus == null && chart.ProtocolFramePosition == -1,
            "rebinding protocol snapshots clears prior frame identity");
    }
    private static void MarkerHighlightUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var first = FindButton(all, "Marker first");
        var toggle = FindButton(all, "Marker highlight: ON");
        Check(chart != null && load != null && first != null && toggle != null && !toggle.IsEnabled,
            "marker highlight is present and disabled outside marker fixtures");
        if (chart == null || load == null || first == null || toggle == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); var dc = Render(chart);
        Check(toggle.IsEnabled && ProtocolLines(dc, 0xFE, 0x9A).Count == 0,
            "without a selected marker the focus accent is not invented");
        first.FakeClick(); dc = Render(chart); var plot = PlotRecord(dc).Rect;
        var lines = ProtocolLines(dc, 0xFE, 0x9A); var focus = chart.ProtocolMarkerFocus; var view = chart.Viewport;
        if (focus == null) { Check(false, "marker navigation supplies a focus before rendering"); return; }
        double x = plot.Left + (focus.Start - view.XMin) / view.XSpan * plot.Width;
        Check(focus != null && focus.Label == "G1 mark" && lines.Count == 1 && !lines[0].Dashed
            && Near(lines[0].Start.X, x) && Near(lines[0].End.X, x)
            && dc.EllipseRecords.Exists(p => p.Color.R == 0xFE && p.Color.G == 0x9A && Near(p.Center.X, x) && p.HasPen && !p.HasFill),
            "selected marker receives a ring and solid accent at its exact supplied time");
        toggle.FakeClick(); dc = Render(chart);
        Check(ProtocolLines(dc, 0xFE, 0x9A).Count == 0 && chart.ProtocolMarkerFocus == focus
            && chart.Viewport.XMin == view.XMin && chart.Viewport.XMax == view.XMax
            && toggle.Content.ToString() == "Marker highlight: OFF", "marker highlight off preserves focus and viewport");
        toggle.FakeClick(); Check(ProtocolLines(Render(chart), 0xFE, 0x9A).Count == 1,
            "marker highlight on restores exactly the selected marker accent");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides(); dc = Render(chart);
        Check(chart.ProtocolMarkerFocus == null && ProtocolLines(dc, 0xFE, 0x9A).Count == 0,
            "source filtering hides the selected marker and its accent");
        chart.ToggleProtocolDetail(NativeProtocolDetails.Markers);
        Check(!toggle.IsEnabled, "hidden marker layer disables its display control");
        chart.ToggleProtocolDetail(NativeProtocolDetails.Markers); load.FakeClick();
        Check(chart.ProtocolMarkerFocus == null && ProtocolLines(Render(chart), 0xFE, 0x9A).Count == 0,
            "rebind never highlights the prior marker identity");
    }
    private static void FrameHighlightUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var first = FindButton(all, "Frame first");
        var toggle = FindButton(all, "Frame highlight: ON");
        Check(chart != null && load != null && first != null && toggle != null && !toggle.IsEnabled,
            "frame highlight control is disabled outside a known frame source");
        if (chart == null || load == null || first == null || toggle == null) return;
        chart.FakeResize(900, 480); load.FakeClick();
        Check(toggle.IsEnabled && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 0,
            "no frame focus accent is invented before selection");
        first.FakeClick(); var selected = chart.ProtocolFrameFocus; var view = chart.Viewport;
        var lines = ProtocolLines(Render(chart), 0x9A, 0xE5);
        Check(selected != null && selected.Label == "ENC G1 0x5" && lines.Count == 4
            && lines.TrueForAll(l => !l.Dashed)
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Frame: 1/2") && ((TextBlock)e).Text.Contains("fully visible")),
            "selected frame draws four true boundaries and reports fully visible");
        toggle.FakeClick();
        Check(ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 0 && chart.ProtocolFrameFocus == selected
            && chart.Viewport.XMin == view.XMin && chart.Viewport.XMax == view.XMax
            && toggle.Content.ToString() == "Frame highlight: OFF",
            "frame highlight off changes only the accent, not selection or viewport");
        toggle.FakeClick(); chart.ZoomIn(); lines = ProtocolLines(Render(chart), 0x9A, 0xE5);
        Check(lines.Count == 2 && lines.TrueForAll(l => Near(l.Start.Y, l.End.Y))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Frame: 1/2") && ((TextBlock)e).Text.Contains("clipped")),
            "clipped frame displays only horizontal accents, not viewport-edge caps");
        for (int n = 0; n < 6; n++) chart.PanRight();
        Check(chart.ProtocolFrameFocus != null && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 0
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("offscreen or too narrow to project")),
            "unprojectable frame reports both offscreen and numeric-collapse possibilities");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides();
        Check(chart.ProtocolFrameFocus == null && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 0,
            "source filtering hides the focused frame and its highlight");
        load.FakeClick();
        Check(chart.ProtocolFrameFocus == null && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 0,
            "rebind clears frame focus rather than retaining stale identity");
    }
    private static void FrameInspectUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var load = FindButton(all, "Protocol TEST"); var toggle = FindButton(all, "Click: BIT");
        Check(chart != null && load != null && toggle != null && !toggle.IsEnabled,
            "frame click mode is unavailable until known frame guides exist");
        if (chart == null || load == null || toggle == null) return;
        chart.FakeResize(900, 480); load.FakeClick(); chart.FocusProtocolBit(0);
        var bit = chart.ProtocolBitFocus; var original = chart.Viewport;
        toggle.FakeClick(); var ctx = Render(chart); var plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * (.2 - original.XMin) / original.XSpan, y = plot.Top + plot.Height * .25;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(toggle.Content.ToString() == "Click: FRAME" && chart.ProtocolFrameInspectEnabled
            && chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.Label == "ENC G1 0x5"
            && chart.ProtocolBitFocus == bit && chart.Viewport.XMin == original.XMin && chart.Viewport.XMax == original.XMax
            && ProtocolLines(Render(chart), 0x9A, 0xE5).Count == 4,
            "opt-in frame click selects explicit frame, preserves bit focus and viewport, and highlights it");
        var selected = chart.ProtocolFrameFocus;
        chart.FakeDown(Down(x, y)); chart.FakeMove(Move(x + 30, y + 15, MouseButtonState.Pressed)); chart.FakeUp(Up(x + 30, y + 15));
        Check(chart.ProtocolFrameFocus == selected && (chart.Viewport.XMin != original.XMin || chart.Viewport.XMax != original.XMax),
            "frame mode still lets left drag pan without selecting a different frame");
        var panned = chart.Viewport; x = plot.Left + plot.Width * (.45 - panned.XMin) / panned.XSpan;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(chart.ProtocolFrameMessage.Contains("No known frame"), "clicking the unknown gap does not select a frame");
        chart.CycleProtocolGuides(); chart.CycleProtocolGuides(); chart.CycleProtocolGuides();
        Check(!chart.ProtocolFrameInspectEnabled && !toggle.IsEnabled && toggle.Content.ToString() == "Click: BIT"
            && chart.ProtocolFrameMessage.Length == 0,
            "hiding all known frames disarms frame click mode and clears its stale message");
        load.FakeClick(); toggle.FakeClick(); load.FakeClick();
        Check(!chart.ProtocolFrameInspectEnabled && toggle.Content.ToString() == "Click: BIT",
            "rebinding a snapshot returns clicks to bit mode without stale frame identity");
        var doc = ChartLabSamples.ProtocolDemo(); chart.SetDocument(doc);
        var rebound = ChartLabSamples.ProtocolDemoGuides(doc); chart.SetProtocolGuides(rebound);
        toggle.FakeClick(); chart.SetProtocolGuides(rebound);
        Check(!chart.ProtocolFrameInspectEnabled && toggle.Content.ToString() == "Click: BIT",
            "rebinding guides on the same document disarms frame mode independently of document replacement");
        chart.SetProtocolGuides(new NativeProtocolGuides(doc, new[] {
            new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, 0, .08, .38, "frame A"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Frame, 0, .09, .25, "frame B") }));
        toggle.FakeClick(); ctx = Render(chart); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * .15; y = plot.Top + plot.Height * .25;
        chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(chart.ProtocolFrameFocus == null && chart.ProtocolFrameMessage.Contains("Overlapping")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Overlapping explicit frames")),
            "an ambiguous frame click reports overlap rather than choosing a source");
        chart.CycleProtocolGuides(); chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.Label == "frame A" && chart.ProtocolFrameMessage.Length == 0,
            "source filter disambiguates the same explicit frame hit");
        toggle.FakeClick(); chart.FakeDown(Down(x, y)); chart.FakeUp(Up(x, y));
        Check(!chart.ProtocolFrameInspectEnabled && chart.ProtocolFrameFocus != null,
            "turning frame mode off restores the existing bit-click path without erasing the frame focus");
    }
    private static void FrameGroupMemberUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var demo = FindButton(all, "Protocol TEST"); var uart = FindButton(all, "UART DEC TEST");
        var frameFirst = FindButton(all, "Frame first"); var frameNext = FindButton(all, "Frame next");
        var groupBit = FindButton(all, "Group first bit"); var groupMarker = FindButton(all, "Group first marker");
        var bits = FindButton(all, "Protocol bits: unavailable"); var bands = FindButton(all, "Protocol bands: unavailable");
        Check(chart != null && demo != null && uart != null && frameFirst != null && frameNext != null
            && groupBit != null && groupMarker != null && bits != null && bands != null,
            "explicit group-link controls are reachable and separate from global next/previous");
        if (chart == null || demo == null || uart == null || frameFirst == null || frameNext == null || groupBit == null || groupMarker == null || bits == null || bands == null) return;
        chart.FakeResize(1000, 600); demo.FakeClick();
        Check(!groupBit.IsEnabled && !groupMarker.IsEnabled, "group links need a selected frame");
        frameFirst.FakeClick(); var frame = chart.ProtocolFrameFocus; var before = chart.Viewport; var lanes = chart.LaneWindow;
        Check(frame != null && frame.GroupId == 1 && groupBit.IsEnabled && groupMarker.IsEnabled,
            "synthetic frame with explicit G1 enables both supplied group links");
        groupBit.FakeClick();
        Check(chart.ProtocolFrameFocus == frame && chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "G1 b0=1"
            && chart.ProtocolBitFocus.GroupId == 1 && Near(chart.Viewport.XSpan, before.XSpan)
            && chart.Viewport.YMin == before.YMin && chart.Viewport.YMax == before.YMax
            && chart.LaneWindow.Start == lanes.Start && chart.LaneWindow.Span == lanes.Span,
            "group bit jumps to the same-source/lane supplied G1 member without changing scale or frame focus");
        groupMarker.FakeClick();
        Check(chart.ProtocolFrameFocus == frame && chart.ProtocolMarkerFocus != null && chart.ProtocolMarkerFocus.Label == "G1 mark"
            && chart.ProtocolMarkerFocus.GroupId == 1 && Near(chart.Viewport.XSpan, before.XSpan),
            "group marker selects the supplied G1 event independently of the selected bit");
        FindButton(all, "Bit next").FakeClick(); FindButton(all, "Bit next").FakeClick(); FindButton(all, "Bit next").FakeClick();
        Check(chart.ProtocolBitFocus != null && chart.ProtocolBitFocus.Label == "G2 b0=0",
            "ordinary bit next remains global rather than silently locking to the frame group");
        frameNext.FakeClick(); groupBit.FakeClick(); groupMarker.FakeClick();
        Check(chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.GroupId == 2
            && chart.ProtocolBitFocus.Label == "G2 b0=0" && chart.ProtocolMarkerFocus.Label == "G2 mark",
            "switching frame uses only its own explicit G2 source, lane and group");
        bits.FakeClick();
        Check(!groupBit.IsEnabled && groupMarker.IsEnabled, "hiding bit detail disables only the bit group link");
        bits.FakeClick(); bands.FakeClick();
        Check(!groupBit.IsEnabled && !groupMarker.IsEnabled && chart.ProtocolFrameFocus == null,
            "hiding frame bands disables group links even when their members remain visible");
        uart.FakeClick(); FindButton(all, "Protocol: ALL").FakeClick(); FindButton(all, "Protocol: ENC").FakeClick(); frameFirst.FakeClick();
        Check(chart.ProtocolFrameFocus != null && chart.ProtocolFrameFocus.Source == NativeProtocolSource.Decoder
            && chart.ProtocolFrameFocus.GroupId == 0 && !groupBit.IsEnabled && !groupMarker.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("group unspecified; group links unavailable")),
            "real decoder fixture explicitly disables links when no grouping metadata was supplied");
        demo.FakeClick();
        Check(chart.ProtocolFrameFocus == null && !groupBit.IsEnabled && !groupMarker.IsEnabled,
            "loading a new snapshot cannot retain an old group or frame selection");
    }

}
