// Current optional card, exercised in order with fake WPF only; not a Windows test.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static TextBox PreviewFrequency(List<UIElement> all)
    {
        return all.Find(e => e is TextBox && ((TextBox)e).ToolTip != null
            && ((TextBox)e).ToolTip.ToString().StartsWith("Query within the snapshot frequency domain", StringComparison.Ordinal)) as TextBox;
    }

    private static void ManualCard424UiTests()
    {
        var lab = new NativeChartLabWindow(); var labItems = new List<UIElement>(); Collect((UIElement)lab.Content, labItems);
        FindButton(labItems, "Filter preview TEST").FakeClick();
        var synthetic = Window.LastShown as NativeFilterPreviewWindow;
        Check(synthetic != null && synthetic.Title.Contains(BuildInfo.Id), "card 424/1 synthetic preview opens for the current build");
        if (synthetic == null) return;
        List<UIElement> all; var chart = PreviewChart(synthetic, out all); var input = PreviewFrequency(all);
        var find = FindButton(all, "Find nearest"); var next = FindButton(all, "Next sample");
        Check(chart != null && input != null && find != null && next != null && AnyText(all, "SOURCE: SYNTHETIC LAB TEST")
            && AnyText(all, "257 original points"), "card 424/1 independent preview states synthetic provenance and count");
        if (chart == null || input == null || find == null || next == null) return;
        input.Text = "0"; find.FakeClick();
        Check(chart.SelectedFilterSample == 0 && AnyText(all, "index 0 of 257 (zero-based): 0 Hz · −∞ dB")
            && AnyText(all, "nonfinite value has no fabricated Y point"), "card 424/1 DC remains negative infinity with no synthetic point");
        next.FakeClick();
        Check(chart.SelectedFilterSample == 1 && AnyText(all, "index 1 of 257 (zero-based): 93.75 Hz")
            && AnyText(all, "Frequency guide and finite point within current view"), "card 424/1 next selects the next original finite sample");
        input.Text = "-1"; find.FakeClick();
        Check(chart.SelectedFilterSample == 1 && AnyText(all, "Query refused") && AnyText(all, "previous selection remains"),
            "card 424/1 out-of-domain query retains the selection");
        var response = chart.SpectrumTrace; var view = chart.Viewport;
        FindButton(all, "Appearance: SHOW").FakeClick();
        FindButton(all, "Y axis: RIGHT").FakeClick(); FindButton(all, "Gutter +").FakeClick();
        FindButton(all, "Grid: ON").FakeClick(); FindButton(all, "Border: ON").FakeClick();
        FindButton(all, "Palette: COOL").FakeClick(); FindButton(all, "Palette: WARM").FakeClick();
        FindButton(all, "Response: LINE").FakeClick();
        Check(!chart.ValueAxisOnRight && chart.AxisGutterExtra == 10 && !chart.ShowGrid && !chart.ShowBorder
            && chart.PaletteName == "PHOSPHOR" && chart.AnalogRenderMode == NativeAnalogRenderMode.Points
            && chart.SelectedFilterSample == 1 && ReferenceEquals(response, chart.SpectrumTrace) && SameView(view, chart.Viewport)
            && AnyText(all, "Gutter +10 DIP"), "card 424/2 appearance controls preserve original sample, data and view");
        synthetic.FakeClose();

        var designer = new FilterDesignerWindow(); designer.FakeCompute(); designer.FakePreview();
        var product = Window.LastShown as NativeFilterPreviewWindow;
        Check(product != null && designer.ResponseChart.SetCount == 1, "card 424/3 product chart remains when a separate preview opens");
        if (product == null) return;
        List<UIElement> productItems; var productChart = PreviewChart(product, out productItems); var query = PreviewFrequency(productItems);
        Check(productChart != null && query != null && AnyText(productItems, "SOURCE: FILTER DESIGNER") && AnyText(productItems, "fc 6000 Hz"),
            "card 424/3 product snapshot describes the computed source");
        if (productChart == null || query == null) return;
        query.Text = "6000"; FindButton(productItems, "Find nearest").FakeClick();
        Check(productChart.SelectedFilterSample == 64 && AnyText(productItems, "index 64 of 257 (zero-based): 6000 Hz"),
            "card 424/3 product query selects the original 6000-Hz sample");
        designer.CutoffBox.Text = "9000"; designer.FakeCompute();
        Check(AnyText(productItems, "fc 6000 Hz") && !AnyText(productItems, "fc 9000 Hz") && productChart.SelectedFilterSample == 64,
            "card 424/3 new design does not update the old preview automatically");
        FindButton(productItems, "Refresh snapshot").FakeClick();
        Check(AnyText(productItems, "fc 9000 Hz") && AnyText(productItems, "sample selection cleared")
            && productChart.SelectedFilterSample == -1 && designer.ResponseChart.SetCount == 2,
            "card 424/3 requested refresh shows new source and clears old sample selection");
        product.FakeClose();

        FindButton(labItems, "Robot TEST ↓").FakeClick();
        var robot = labItems.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        var yaw = RobotDraft(labItems, "yaw"); var shoulder = RobotDraft(labItems, "shoulder");
        var elbow = RobotDraft(labItems, "elbow"); var wrist = RobotDraft(labItems, "wrist");
        Check(robot != null && yaw != null && shoulder != null && elbow != null && wrist != null
            && AnyText(labItems, "OFFLINE SIMULATED SCHEMATIC") && AnyText(labItems, "not a physical limit"),
            "card 424/4 separate robot is explicitly synthetic and offline");
        if (robot == null || yaw == null || shoulder == null || elbow == null || wrist == null) return;
        yaw.Text = "0"; shoulder.Text = "90"; elbow.Text = "-90"; wrist.Text = "0";
        FindButton(labItems, "Apply SIM pose").FakeClick();
        Check(Near(robot.Scene.Pose.Yaw, 0) && Near(robot.Scene.Pose.Shoulder, Math.PI / 2)
            && Near(robot.Scene.Pose.Elbow, -Math.PI / 2) && Near(robot.Scene.Pose.Wrist, 0)
            && Near(robot.Scene.Tcp.X, .64) && Near(robot.Scene.Tcp.Y, 0) && Near(robot.Scene.Tcp.Z, .84)
            && AnyText(labItems, "SIM pose applied locally only") && AnyText(labItems, "simulated TCP (0.64, 0, 0.84) scene units"),
            "card 424/4 valid four-angle pose updates only the simulated TCP");
        var pose = robot.Scene.Pose; int count = robot.HistoryCount;
        yaw.Text = "181"; FindButton(labItems, "Apply SIM pose").FakeClick();
        Check(ReferenceEquals(pose, robot.Scene.Pose) && count == robot.HistoryCount && AnyText(labItems, "SIM pose refused")
            && AnyText(labItems, "previous pose remains"), "card 424/5 invalid angle leaves the synthetic pose and history intact");
        FindButton(labItems, "Load SIM angles").FakeClick();
        Check(yaw.Text == "0" && shoulder.Text == "90" && elbow.Text == "-90" && wrist.Text == "0"
            && ReferenceEquals(pose, robot.Scene.Pose) && AnyText(labItems, "nothing applied or sent"),
            "card 424/5 load restores draft fields without applying or sending");
    }
}
