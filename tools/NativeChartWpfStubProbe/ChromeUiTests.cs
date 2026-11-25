// R675: the chart frame, rendered against fake WPF.
//
// NativeChartChrome's arithmetic is checked exhaustively by
// mirror_r675_chart_chrome.py, which executes the C# itself. What a
// mirror CANNOT check is whether the surface actually uses the frame it
// computes -- whether the header is drawn, whether the rail appears,
// whether the plot really moved, and whether turning the frame off puts
// everything back. Those need a render, so they live here.
//
// The assertions below deliberately compare the two states rather than
// inspecting the frame alone: "the frame is on" is also satisfied by a
// frame that computes beautifully and draws nothing.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void ChromeUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button digital = FindButton(all, "Digital clean");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(digital != null && surface != null, "a scene to frame exists");
        if (digital == null || surface == null) return;
        digital.FakeClick();

        // ---- the frame is off until it is asked for ----------------------
        surface.ChromeEnabled = false;
        DrawingContext bare = Render(surface);
        RectangleRecord bareRec = PlotRecord(bare);
        Check(bareRec != null, "the bare render drew a plot background to compare against");
        if (bareRec == null) return;
        Rect barePlot = bareRec.Rect;
        Check(!surface.ChromeEnabled, "the frame ships off");
        Check(surface.ChromeLayout.IsEmpty || surface.ChromeLayout.Header.IsEmpty,
            "nothing published a header while the frame was off");

        // ---- turn it on --------------------------------------------------
        surface.HeaderTitle = "Digital lanes";
        surface.HeaderSubtitle = "synthetic data";
        surface.ChromeEnabled = true;
        DrawingContext framed = Render(surface);
        NativeChromeLayout layout = surface.ChromeLayout;

        Check(layout.HasHeader, "the header band is published once the frame is on");
        Check(layout.HasSubHeader, "and the sub-header beneath it");
        Check(layout.HasRail, "the lane rail gets its own column");
        Check(!layout.IsEmpty, "the plot survived the frame");

        // The rail is a COLUMN, not an overlay. This is the single most
        // visible difference from the reference chart: DigitalLaneChart
        // puts its rail in its own grid column precisely so it can never
        // sit on top of a trace.
        Check(layout.Rail.Right <= layout.Plot.Left,
            "the rail ends before the plot begins -- a rail that overlays the "
            + "plot is the defect the reference chart avoids by construction");
        Check(layout.Header.Bottom <= layout.Plot.Top
              && layout.SubHeader.Bottom <= layout.Plot.Top,
            "both title bands sit entirely above the plot");

        // ---- the frame actually moved the picture ------------------------
        RectangleRecord framedRec = PlotRecord(framed);
        Check(framedRec != null, "the framed render still drew its plot background");
        if (framedRec == null) return;
        Rect framedPlot = framedRec.Rect;
        Check(framedPlot.Top > barePlot.Top,
            "the plot really moved down to make room for the titles -- a frame "
            + "that computes bands but does not reflow is decoration over a lie");
        Check(framedPlot.Left > barePlot.Left,
            "and right, to make room for the rail");
        Check(framedPlot == layout.Plot,
            "the rectangle the surface DREW is the rectangle the frame "
            + "published -- one layout, one answer");

        // ---- the frame was drawn, not merely measured --------------------
        Check(framed.Texts.Contains("Digital lanes"), "the title was drawn");
        Check(framed.Texts.Contains("synthetic data"), "the sub-header was drawn");
        Check(framed.Rectangles > bare.Rectangles,
            "the bands are filled, not just reserved");
        bool dashed = false;
        foreach (LineRecord line in framed.Lines) if (line.Dashed) dashed = true;
        Check(dashed, "the row separators are dashed -- the reference chart's "
            + "guides are unmistakable and this engine had no separator at all");

        // ---- a lane name reached the rail --------------------------------
        bool named = false;
        foreach (TextRecord text in framed.TextRecords)
            if (text.Point.X < layout.Plot.Left && text.Point.Y > layout.Plot.Top)
                named = true;
        Check(named, "at least one lane name is drawn inside the rail column");

        // ---- a blank title costs nothing ---------------------------------
        surface.HeaderSubtitle = "";
        Render(surface);
        Check(!surface.ChromeLayout.HasSubHeader,
            "clearing the subtitle releases its band instead of reserving "
            + "space for a line that will not be drawn");
        Check(surface.ChromeLayout.Plot.Height > layout.Plot.Height,
            "and the plot gets that space back");

        // ---- reversible --------------------------------------------------
        surface.ChromeEnabled = false;
        DrawingContext back = Render(surface);
        RectangleRecord backRec = PlotRecord(back);
        Check(backRec != null && backRec.Rect == barePlot,
            "turning the frame off restores the original geometry exactly -- "
            + "the swap is meant to be gradual, so it has to go both ways");
    }
}
