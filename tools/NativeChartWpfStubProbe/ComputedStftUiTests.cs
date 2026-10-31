// Actual Lab STFT fixture controls and handlers under fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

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
    }
}
