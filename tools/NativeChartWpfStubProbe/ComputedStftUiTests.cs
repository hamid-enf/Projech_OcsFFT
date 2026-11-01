// Actual Lab STFT fixture controls and handlers under fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void ComputedStftUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(element => element is NativeHeatmapSurface) as NativeHeatmapSurface;
        var slice = all.Find(element => element is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var cells = FindButton(all, "STFT cells TEST"); var calc = FindButton(all, "STFT Hann CALC");
        var gap = FindButton(all, "STFT gap CALC");
        Check(heat != null && slice != null && cells != null && calc != null && gap != null, "computed STFT and original cells controls are reachable");
        if (heat == null || slice == null || cells == null || calc == null || gap == null) return;
        var rect = FindButton(all, "STFT Rect CALC"); var hamming = FindButton(all, "STFT Hamming CALC");
        var hammingGap = FindButton(all, "STFT Hamming gap");
        Check(rect != null && hamming != null && hammingGap != null, "STFT Rect and Hamming controls are reachable");
        heat.FakeResize(900, 320); slice.FakeResize(900, 220); calc.FakeClick();
        Check(heat.Data.Columns == 48 && heat.Data.Rows == 33 && heat.Data.FrequencyEdge(33) == 24000
            && heat.SelectedColumn == -1 && slice.Column == null, "calculated heatmap shows all bounded product bins and clears old selection");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("Product STFT on a synthetic chirp")
            && ((TextBlock)element).Text.Contains("Not board input or measurement")
            && ((TextBlock)element).Text.Contains("differ from product floor-cell ownership")),
            "computed provenance, analysis settings and ownership difference are explicit");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("Computed synthetic STFT bin bands")
            && !((TextBlock)element).Text.Contains("no FFT/STFT")), "slice explanation follows calculated source");
        gap.FakeClick(); var ctx = new DrawingContext(); heat.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * (20.5 / 48), y = plot.Top + plot.Height * .5;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(heat.SelectedColumn == 20 && slice.Column != null && slice.Column.Column == 20
            && slice.Column.FiniteCount == 0 && slice.Column.GapCount == 33,
            "selecting computed gap exposes the matching all-unknown source column");
        ctx = new DrawingContext(); slice.FakeRender(ctx);
        var rose = ctx.RectangleRecords.FindAll(r => r.Color.R == 0x43 && r.Color.G == 0x25 && r.Color.B == 0x31);
        Check(rose.Count == 33 && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("UNKNOWN GAP")), "computed gap draws as unknown in heatmap and slice");
        calc.FakeClick();
        Check(slice.Column == null && heat.SelectedColumn == -1 && !double.IsNaN(heat.Data.LevelAt(0, 20)),
            "switching to clean calculation clears stale gap selection and returns finite data");
        cells.FakeClick();
        Check(heat.Data.Rows == 32 && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("not an STFT, live input, or measurement"))
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("no FFT/STFT or interpolation")), "original made-up cell fixture and its disclaimers are restored");
        var n256 = FindButton(all, "STFT 256 PAGE"); var n1024 = FindButton(all, "STFT 1024 PAGE");
        var n4096 = FindButton(all, "STFT 4096 PAGE"); var pageGap = FindButton(all, "STFT page GAP");
        var fp = FindButton(all, "STFT F prev"); var fn = FindButton(all, "STFT F next");
        var tp = FindButton(all, "STFT T prev"); var tn = FindButton(all, "STFT T next");
        Check(n256 != null && n1024 != null && n4096 != null && pageGap != null
            && fp != null && fn != null && tp != null && tn != null,
            "explicit 256/1024/4096 paged STFT and time/frequency navigation controls are reachable");
        if (n256 == null || n1024 == null || n4096 == null || pageGap == null || fp == null || fn == null || tp == null || tn == null) return;
        Check(!fp.IsEnabled && !fn.IsEnabled && !tp.IsEnabled && !tn.IsEnabled,
            "page navigation is disabled for non-paged legacy fixtures");
        n256.FakeClick();
        Check(heat.Data.Rows == 129 && heat.Data.Columns == 128 && heat.Data.FrequencyEdge(129) == 24000
            && !fp.IsEnabled && !fn.IsEnabled && !tp.IsEnabled && tn.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("frames 0–127 of 132") && ((TextBlock)e).Text.Contains("bins 0–128 of 129")
                && ((TextBlock)e).Text.Contains("other frames and bins are not shown")),
            "256-point fixture exposes all bins and honestly labels the first 128 of 132 frames");
        double boundary = heat.Data.TimeEdge(128); tn.FakeClick();
        Check(heat.Data.Columns == 4 && heat.Data.TimeEdge(0) == boundary && tp.IsEnabled && !tn.IsEnabled
            && heat.SelectedColumn == -1 && slice.Column == null
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("frames 128–131 of 132")),
            "time next retains the exact source seam, exposes the tail, and clears old selection");
        tp.FakeClick();
        Check(heat.Data.Columns == 128 && !tp.IsEnabled && tn.IsEnabled, "time previous returns to the original first page");
        n1024.FakeClick();
        Check(heat.Data.Rows == 129 && heat.Data.Columns == 16 && fn.IsEnabled && !fp.IsEnabled && !tn.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("bins 0–128 of 513")), "1024-point source begins on its first frequency page");
        StftResult source1024 = ChartLabAnalysis.CalculatedPagedStftFixture(1024, false);
        double nextBand = heat.Data.FrequencyEdge(129); fn.FakeClick();
        Check(heat.Data.Rows == 129 && heat.Data.FrequencyEdge(0) == nextBand && fp.IsEnabled
            && heat.Data.LevelAt(5, 3) == source1024.Db[3][134]
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("bins 129–257 of 513")), "frequency page boundary is shared and source indices advance");
        fp.FakeClick(); Check(heat.Data.FrequencyEdge(0) == 0 && !fp.IsEnabled, "frequency previous returns to DC without wrapping");
        n4096.FakeClick();
        for (int i = 0; i < 15; i++) fn.FakeClick();
        Check(heat.Data.Rows == 114 && heat.Data.FrequencyEdge(114) == 24000 && !fn.IsEnabled && fp.IsEnabled
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("bins 1935–2048 of 2049")),
            "4096-point fixture reaches its exact final Nyquist page without pooling or wraparound");
        pageGap.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * (127.5 / 128); y = plot.Bottom - plot.Height * (heat.Data.FrequencyEdge(1) * .5 / 24000);
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(heat.SelectedColumn == 127 && slice.Column != null && slice.Column.GapCount == 129,
            "intentional seam gap remains unknown in the final frame of the first page");
        tn.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * (0.5 / 4); y = plot.Bottom - plot.Height * (heat.Data.FrequencyEdge(1) * .5 / 24000);
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(heat.SelectedColumn == 0 && slice.Column != null && slice.Column.GapCount == 129
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("UNKNOWN GAP")),
            "intentional gap remains unknown at the start of the next time page");
        calc.FakeClick(); Check(!fp.IsEnabled && !fn.IsEnabled && !tp.IsEnabled && !tn.IsEnabled
            && heat.Data.Rows == 33 && slice.Column == null, "switching to a legacy STFT disables paging and clears stale slice");
        if (rect == null || hamming == null || hammingGap == null) return;
        n1024.FakeClick(); fn.FakeClick(); rect.FakeClick();
        var rectResult = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Rect, 64, 32);
        Check(heat.Data.Rows == 33 && heat.Data.Columns == 48 && heat.Data.LevelAt(4, 5) == rectResult.Db[5][4]
            && !fp.IsEnabled && !fn.IsEnabled && !tp.IsEnabled && !tn.IsEnabled && slice.Column == null
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Rect N=64") && ((TextBlock)e).Text.Contains("Not board input or measurement")),
            "Rect button recomputes its own exact synthetic analyzer and leaves paged mode");
        hamming.FakeClick();
        var hammingResult = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Hamming, 64, 32);
        Check(heat.Data.LevelAt(4, 5) == hammingResult.Db[5][4] && heat.Data.LevelAt(4, 5) != rectResult.Db[5][4]
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Hamming N=64") && ((TextBlock)e).Text.Contains("Not board input or measurement")),
            "Hamming button uses a distinct window and an accurate source label");
        hammingGap.FakeClick(); ctx = new DrawingContext(); heat.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * (20.5 / 48); y = plot.Top + plot.Height * .5;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(heat.SelectedColumn == 20 && slice.Column != null && slice.Column.GapCount == 33
            && double.IsNaN(heat.Data.LevelAt(4, 21))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Hamming N=64") && ((TextBlock)e).Text.Contains("invalid sample")),
            "Hamming gap retains unknown columns in both heatmap and selected slice");
        calc.FakeClick();
        Check(heat.SelectedColumn == -1 && slice.Column == null && !double.IsNaN(heat.Data.LevelAt(4, 20))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Hann N=64")), "Hann return clears the gap and identifies its own window");

    }
    private static void StftHopUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new System.Collections.Generic.List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(e => e is NativeHeatmapSurface) as NativeHeatmapSurface;
        var slice = all.Find(e => e is NativeHeatmapSliceSurface) as NativeHeatmapSliceSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var h16 = FindButton(all, "STFT H16 TEST"); var g16 = FindButton(all, "STFT H16 gap");
        var h64 = FindButton(all, "STFT H64 TEST"); var g64 = FindButton(all, "STFT H64 gap");
        var page = FindButton(all, "STFT 1024 PAGE"); var next = FindButton(all, "STFT F next");
        Check(heat != null && slice != null && chart != null && h16 != null && g16 != null && h64 != null && g64 != null
            && page != null && next != null, "explicit synthetic overlap and gap controls are reachable");
        if (heat == null || slice == null || chart == null || h16 == null || g16 == null || h64 == null || g64 == null || page == null || next == null) return;
        heat.FakeResize(900, 320); var original2D = chart.Viewport;
        page.FakeClick(); next.FakeClick(); g16.FakeClick();
        Check(heat.Data.Columns == 95 && heat.Data.Rows == 33 && !next.IsEnabled && slice.Column == null
            && double.IsNaN(heat.Data.LevelAt(2, 40)) && double.IsNaN(heat.Data.LevelAt(2, 43))
            && !double.IsNaN(heat.Data.LevelAt(2, 39)) && !double.IsNaN(heat.Data.LevelAt(2, 44))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("hop=16") && ((TextBlock)e).Text.Contains("75% overlap")
                && ((TextBlock)e).Text.Contains("95 frames") && ((TextBlock)e).Text.Contains("UNKNOWN")),
            "75 percent overlap gap shows exactly four unknown frames, exits paging and labels its source");
        var ctx = new DrawingContext(); heat.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        double x = plot.Left + plot.Width * (40.5 / 95), y = plot.Top + plot.Height * .5;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(slice.Column != null && slice.Column.GapCount == 33, "selected unknown overlap frame remains unknown in its slice");
        h16.FakeClick();
        Check(heat.Data.Columns == 95 && slice.Column == null && !double.IsNaN(heat.Data.LevelAt(2, 40)),
            "clean hop16 snapshot clears stale gap selection without replacing unrelated 2D data");
        g64.FakeClick();
        Check(heat.Data.Columns == 24 && double.IsNaN(heat.Data.LevelAt(2, 10)) && !double.IsNaN(heat.Data.LevelAt(2, 9))
            && !double.IsNaN(heat.Data.LevelAt(2, 11))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("hop=64") && ((TextBlock)e).Text.Contains("0% overlap")
                && ((TextBlock)e).Text.Contains("last 32 input samples") && ((TextBlock)e).Text.Contains("Not board input or measurement")),
            "non-overlapping gap has one unknown frame and discloses the unused 32-sample tail");
        h64.FakeClick();
        Check(heat.Data.Columns == 24 && !double.IsNaN(heat.Data.LevelAt(2, 10)) && slice.Column == null
            && chart.Viewport.XMin == original2D.XMin && chart.Viewport.XMax == original2D.XMax
            && chart.Viewport.YMin == original2D.YMin && chart.Viewport.YMax == original2D.YMax,
            "clean hop64 restores finite bins while the independent 2D chart remains unchanged");
    }
}
