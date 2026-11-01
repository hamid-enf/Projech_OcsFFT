// Fake-WPF interaction test of the explicitly located comparison probe.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void StftOwnershipUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var heat = all.Find(element => element is NativeHeatmapSurface) as NativeHeatmapSurface;
        var page = FindButton(all, "STFT 256 PAGE"); var nextTime = FindButton(all, "STFT T next");
        Check(heat != null && page != null && nextTime != null, "STFT ownership comparison is reachable through synthetic pages");
        if (heat == null || page == null || nextTime == null) return;
        heat.FakeResize(900, 320); page.FakeClick();
        var dc = new DrawingContext(); heat.FakeRender(dc); var plot = PlotRecord(dc).Rect;
        double x = plot.Left + plot.Width * (10.5 / heat.Data.Columns);
        double f = heat.Data.FrequencyEdge(1) + .25 * (heat.Data.FrequencyEdge(2) - heat.Data.FrequencyEdge(1));
        double y = plot.Bottom - plot.Height * (f - heat.Viewport.YMin) / heat.Viewport.YSpan;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(heat.SelectedRow == 1 && heat.SelectedColumn == 10 && AnyText(all, "Ownership probe: time midpoint")
            && AnyText(all, "25% of frequency interval (not mouse coordinate)") && AnyText(all, "Lab frame 10, bin 1")
            && AnyText(all, "product CellDb frame 10, bin 0") && AnyText(all, "DIFFERENT cells")
            && AnyText(all, "not a marker or measurement"),
            "selected cell shows the actual product and Lab identities at a disclosed representative point");
        FindButton(all, "Cell F up").FakeClick();
        Check(AnyText(all, "Lab frame 10, bin 2") && AnyText(all, "product CellDb frame 10, bin 1"),
            "adjacent cell navigation updates both source indices rather than retaining old comparison");
        nextTime.FakeClick();
        Check(heat.SelectedColumn == -1 && !AnyText(all, "Ownership probe: time midpoint"),
            "page change clears the old comparison with the cell selection");
        FindButton(all, "STFT page GAP").FakeClick(); nextTime.FakeClick();
        dc = new DrawingContext(); heat.FakeRender(dc); plot = PlotRecord(dc).Rect;
        x = plot.Left + plot.Width * .125; f = heat.Data.FrequencyEdge(1) * .5;
        y = plot.Bottom - plot.Height * f / heat.Viewport.YSpan;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(AnyText(all, "Lab frame 128, bin 0 → UNKNOWN")
            && AnyText(all, "product CellDb frame 128, bin 0 → UNKNOWN"),
            "gap page reports both readings as UNKNOWN, not floor or zero");
        FindButton(all, "STFT cells TEST").FakeClick();
        Check(!AnyText(all, "Ownership probe: time midpoint"), "non-STFT fixture never inherits a stale product comparison");
    }
}
