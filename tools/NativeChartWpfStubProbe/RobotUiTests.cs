// Fake-WPF scene and camera independence; not real rendering or robot control.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void RobotUiTests()
    {
        var lab = new NativeChartLabWindow(); var scroll = lab.Content as ScrollViewer;
        var page = scroll.Content as StackPanel; var all = new List<UIElement>(); Collect(scroll, all);
        var robot = all.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var jump = FindButton(all, "Robot TEST ↓"); var poseA = FindButton(all, "Robot pose A TEST");
        var poseB = FindButton(all, "Robot pose B TEST"); var rotate = FindButton(all, "Robot view rotate +");
        var reset = FindButton(all, "Robot view reset");
        Check(page != null && page.Children.Count == 4 && robot != null && mesh != null && chart != null
            && jump != null && poseA != null && poseB != null && rotate != null && reset != null,
            "separate offline robot and controls appear below the heightfield");
        if (robot == null || mesh == null || chart == null || jump == null || poseA == null || poseB == null || rotate == null || reset == null) return;
        jump.FakeClick();
        Check(((StackPanel)page.Children[3]).BroughtIntoView && !scroll.ScrolledToEnd,
            "robot jump targets only its separate scroll section");
        robot.FakeResize(900, 340); var dc = new DrawingContext(); robot.FakeRender(dc);
        Check(dc.Lines.Count == 7 && dc.EllipseRecords.Count == 4 && dc.ClipDepth == 0 && !dc.NonFinitePoint
            && dc.Texts.Contains("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION"),
            "three world directions, four links and four joints draw as finite schematic geometry");
        Check(AnyText(all, "ROBOT TEST · OFFLINE SIMULATED SCHEMATIC")
            && AnyText(all, "No device, telemetry, commands or safety validation")
            && AnyText(all, "arbitrary scene units") && AnyText(all, "not real state or measurement"),
            "robot geometry is explicitly simulated, offline and uncalibrated");
        var meshView = mesh.View; var chartView = chart.Viewport; var tcpA = robot.Scene.Tcp;
        rotate.FakeClick(); var robotView = robot.View;
        Check(robotView.Yaw != NativeMeshView.Initial.Yaw && SameMeshView(meshView, mesh.View)
            && chart.Viewport.XMin == chartView.XMin && chart.Viewport.XMax == chartView.XMax
            && chart.Viewport.YMin == chartView.YMin && chart.Viewport.YMax == chartView.YMax,
            "robot camera rotates without changing heightfield camera or 2D viewport");
        poseB.FakeClick(); var tcpB = robot.Scene.Tcp;
        Check(!Near(tcpA.X, tcpB.X) && SameMeshView(robotView, robot.View) && SameMeshView(meshView, mesh.View)
            && AnyText(all, "SIMULATED ONLY"), "pose B changes local synthetic geometry without resetting either camera");
        poseA.FakeClick(); reset.FakeClick();
        Check(Near(robot.Scene.Tcp.X, tcpA.X) && SameMeshView(robot.View, NativeMeshView.Initial)
            && SameMeshView(meshView, mesh.View), "pose A and camera reset affect only the robot section");
        bool rejected = false; try { robot.SetPose(null); } catch (ArgumentException) { rejected = true; }
        Check(rejected && Near(robot.Scene.Tcp.X, tcpA.X), "invalid robot pose leaves previous scene intact");
        robot.FakeResize(40, 40); dc = new DrawingContext(); robot.FakeRender(dc);
        Check(dc.Lines.Count == 0 && !dc.NonFinitePoint && dc.ClipDepth == 0, "small surface refuses drawing safely");
    }
}
