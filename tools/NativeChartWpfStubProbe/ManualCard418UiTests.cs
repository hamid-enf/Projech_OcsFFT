// Optional card executed in the described order using fake WPF only.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static void ManualCard418UiTests()
    {
        var designer = new FilterDesignerWindow(); var before = Window.LastShown;
        designer.FakePreview();
        Check(ReferenceEquals(before, Window.LastShown) && designer.HintText.Text.Contains("Compute a successful response"),
            "card 418/1 preview before Compute is refused");
        designer.FakeCompute(); designer.FakePreview();
        var preview = Window.LastShown as NativeFilterPreviewWindow;
        Check(preview != null && preview.Title.Contains(BuildInfo.Id) && designer.ResponseChart.SetCount == 1,
            "card 418/1 original chart remains and separate preview opens with current build");
        if (preview == null) return;
        List<UIElement> all; var chart = PreviewChart(preview, out all);
        Check(chart != null && chart.SpectrumTrace.Count == 257 && AnyText(all, "SOURCE: FILTER DESIGNER · EXPLICIT SNAPSHOT")
            && AnyText(all, "fc 6000 Hz") && AnyText(all, "not acquired data or measurement"),
            "card 418/1 preview labels source, 257 points and computed 6000-Hz cutoff");
        if (chart == null) return;
        FindButton(all, "Zoom +").FakeClick(); var old = chart.Viewport;
        designer.CutoffBox.Text = "9000"; designer.FakeCompute();
        Check(AnyText(all, "fc 6000 Hz") && !AnyText(all, "fc 9000 Hz"),
            "card 418/2 new computation does not silently update the preview");
        FindButton(all, "Refresh snapshot").FakeClick();
        Check(AnyText(all, "fc 9000 Hz") && AnyText(all, "custom view retained") && AnyText(all, "may be clipped")
            && Near(old.XMin, chart.Viewport.XMin) && Near(old.YMin, chart.Viewport.YMin),
            "card 418/2 manual refresh updates source and retains compatible custom view with clipping notice");
        FindButton(all, "Fit response").FakeClick();
        Check(chart.IsFullView, "card 418/2 fit returns to the latest response range");
        var trace = chart.SpectrumTrace; var productX = designer.ResponseChart.X;
        designer.FsBox.Text = "1e308"; designer.FakeCompute();
        Check(designer.HintText.Text.Contains("Response failed") && ReferenceEquals(productX, designer.ResponseChart.X),
            "card 418/3 failed extreme sweep leaves product response unchanged");
        FindButton(all, "Refresh snapshot").FakeClick();
        Check(AnyText(all, "fc 9000 Hz") && SameBits(trace.YAt(32), chart.SpectrumTrace.YAt(32))
            && AnyText(all, "Latest successful design copied by request"),
            "card 418/3 refresh still copies the previous complete design");
        designer.FsBox.Text = "48000";
        var lab = new NativeChartLabWindow(); var labItems = new List<UIElement>(); Collect((UIElement)lab.Content, labItems);
        FindButton(labItems, "Filter preview TEST").FakeClick();
        var synthetic = Window.LastShown as NativeFilterPreviewWindow;
        Check(synthetic != null, "card 418/4 synthetic preview opens independently");
        if (synthetic == null) return;
        List<UIElement> syntheticItems; var syntheticChart = PreviewChart(synthetic, out syntheticItems);
        Check(syntheticChart != null && syntheticChart.SpectrumTrace.Count == 257
            && AnyText(syntheticItems, "SOURCE: SYNTHETIC LAB TEST") && AnyText(syntheticItems, "−∞ 1")
            && AnyText(syntheticItems, "unknown 0") && !FindButton(syntheticItems, "Refresh snapshot").IsEnabled,
            "card 418/4 separate synthetic lab preview retains infinity and cannot refresh from a product source");
        synthetic.FakeClose(); FindButton(labItems, "Robot TEST ↓").FakeClick();
        var robot = labItems.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        Check(robot != null && robot.GridVisible && robot.LabelsVisible && AnyText(labItems, "OFFLINE SIMULATED SCHEMATIC")
            && AnyText(labItems, "not a work envelope"), "card 418/5 robot shows offline grid and labels");
        if (robot == null) return;
        var pose = robot.Scene.Pose; var robotView = robot.View;
        FindButton(labItems, "Robot grid: ON").FakeClick(); FindButton(labItems, "Robot labels: ON").FakeClick();
        Check(!robot.GridVisible && !robot.LabelsVisible && ReferenceEquals(pose, robot.Scene.Pose) && SameMeshView(robotView, robot.View),
            "card 418/5 grid and labels toggle without changing local pose or camera");
        FindButton(labItems, "Robot grid: OFF").FakeClick(); FindButton(labItems, "Robot labels: OFF").FakeClick();
        Check(robot.GridVisible && robot.LabelsVisible, "card 418/5 grid and labels restore independently");
    }
}
