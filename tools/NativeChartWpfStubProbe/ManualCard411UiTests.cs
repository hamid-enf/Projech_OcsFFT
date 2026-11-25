// Executes the optional R282.411 card in order against fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static void ManualCard411UiTests()
    {
        var lab = new NativeChartLabWindow(); var scroll = lab.Content as ScrollViewer;
        var page = scroll.Content as StackPanel; var all = new List<UIElement>(); Collect(scroll, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var heat = all.Find(e => e is NativeHeatmapSurface) as NativeHeatmapSurface;
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var robot = all.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        Check(lab.Title.Contains(BuildInfo.Id) && page != null && chart != null && heat != null && mesh != null && robot != null,
            "optional card opens the current synthetic lab and its independent surfaces");
        if (page == null || chart == null || heat == null || mesh == null || robot == null) return;
        chart.FakeResize(900, 480); heat.FakeResize(900, 320); robot.FakeResize(900, 340);
        FindButton(all, "Filter response TEST").FakeClick();
        Check(chart.IsFilterResponse && AnyText(all, "−∞ 1") && AnyText(all, "unknown 0")
            && AnyText(all, "not board data") && !FindButton(all, "Spectrum max known").IsEnabled,
            "optional card filter stage shows honest special values and disables FFT selection");
        FindButton(all, "FFT 16k paged TEST").FakeClick();
        Check(AnyText(all, "FFT page 1/2") && AnyText(all, "original bins 0–4096/8193"),
            "optional card FFT begins at the correct first page");
        FindButton(all, "FFT page next").FakeClick();
        Check(AnyText(all, "FFT page 2/2") && AnyText(all, "original bins 4097–8192/8193"),
            "optional card FFT continues without bin overlap");
        FindButton(all, "STFT TEST ↓").FakeClick(); FindButton(all, "STFT 256 PAGE").FakeClick();
        var dc = new DrawingContext(); heat.FakeRender(dc); var plot = PlotRecord(dc).Rect;
        double x = plot.Left + plot.Width * (10.5 / heat.Data.Columns);
        double f = heat.Data.FrequencyEdge(1) + .25 * (heat.Data.FrequencyEdge(2) - heat.Data.FrequencyEdge(1));
        double y = plot.Bottom - plot.Height * (f - heat.Viewport.YMin) / heat.Viewport.YSpan;
        heat.FakeDown(Down(x, y)); heat.FakeUp(Up(x, y));
        Check(AnyText(all, "Ownership probe: time midpoint") && AnyText(all, "product CellDb")
            && AnyText(all, "not a marker or measurement"), "optional card STFT reports its explicit comparison location");
        FindButton(all, "3D TEST ↓").FakeClick();
        Check(((StackPanel)page.Children[2]).BroughtIntoView, "optional card reaches the original heightfield");
        FindButton(all, "Robot TEST ↓").FakeClick();
        Check(((StackPanel)page.Children[3]).BroughtIntoView && AnyText(all, "ROBOT TEST · OFFLINE SIMULATED SCHEMATIC"),
            "optional card reaches the separate offline robot");
        FindButton(all, "Robot pose A TEST").FakeClick(); FindButton(all, "Robot dots clear").FakeClick();
        FindButton(all, "Robot dots: OFF").FakeClick(); FindButton(all, "SIM yaw +15°").FakeClick();
        Check(robot.HistoryVisible && robot.HistoryCount == 1 && AnyText(all, "yaw/shoulder/elbow/wrist 0.762")
            && AnyText(all, "1/16 pose snapshots") && AnyText(all, "no path, speed or timing"),
            "optional card records one disclosed synthetic pose snapshot after clearing");
        var originalPose = robot.Scene.Pose; var meshView = mesh.View; dc = new DrawingContext(); robot.FakeRender(dc);
        plot = PlotRecord(dc).Rect; x = plot.Left + plot.Width * .4; y = plot.Top + plot.Height * .45;
        robot.FakeDown(Down(x, y)); robot.FakeMove(Move(x + 70, y + 40, MouseButtonState.Pressed)); robot.FakeUp(Up(x + 70, y + 40));
        bool moved = robot.View.PanX != 0 && robot.View.PanY != 0;
        robot.FakeRightDown(RightDown(x, y)); robot.FakeMove(RightMove(x + 90, y - 90)); robot.FakeRightUp(RightUp(x + 90, y - 90));
        bool zoomed = robot.View.Zoom > 1; FindButton(all, "Robot view reset").FakeClick();
        Check(moved && zoomed && SameMeshView(robot.View, NativeMeshView.Initial) && ReferenceEquals(robot.Scene.Pose, originalPose)
            && SameMeshView(mesh.View, meshView), "optional card resets only the robot camera after pan and zoom");
    }
}
