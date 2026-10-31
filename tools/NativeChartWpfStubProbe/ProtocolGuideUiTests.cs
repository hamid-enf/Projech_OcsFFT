// Actual explicit-guide drawing and filters against fake WPF; not real rendering.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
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
        double[] eb = { .08, .17, .25, .38 }, db = { .54, .64, .76, .88 };
        bool exact = true;
        foreach (double v in eb) if (!encLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * v) && Near(l.End.X, l.Start.X))) exact = false;
        foreach (double v in db) if (!decLines.Exists(l => Near(l.Start.X, plot.Left + plot.Width * v) && Near(l.End.X, l.Start.X))) exact = false;
        Check(exact && marks.Exists(l => Near(l.Start.X, plot.Left + plot.Width * .17))
            && marks.Exists(l => Near(l.Start.X, plot.Left + plot.Width * .76)), "drawn bit and marker positions are supplied nonuniform timestamps");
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
    }
}
