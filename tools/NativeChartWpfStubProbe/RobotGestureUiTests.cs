// Fake-WPF robot-only gestures and bounded synthetic pose snapshots.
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
    private static void RobotGestureUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var robot = all.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var drag = FindButton(all, "Robot left: PAN"); var reset = FindButton(all, "Robot view reset");
        var yawPlus = FindButton(all, "SIM yaw +15°"); var yawMinus = FindButton(all, "SIM yaw −15°");
        var elbowMinus = FindButton(all, "SIM elbow −15°"); var history = FindButton(all, "Robot dots: OFF");
        var clear = FindButton(all, "Robot dots clear");
        Check(robot != null && mesh != null && chart != null && drag != null && reset != null
            && yawPlus != null && yawMinus != null && elbowMinus != null && history != null && clear != null,
            "offline joint, history and camera controls are reachable");
        if (robot == null || mesh == null || chart == null || drag == null || reset == null
            || yawPlus == null || yawMinus == null || elbowMinus == null || history == null || clear == null) return;
        robot.FakeResize(900, 340); var dc = new DrawingContext(); robot.FakeRender(dc); var plot = PlotRecord(dc).Rect;
        double x = plot.Left + plot.Width * .4, y = plot.Top + plot.Height * .45;
        var scene = robot.Scene; var meshView = mesh.View; var chartView = chart.Viewport;
        var down = Down(x, y); robot.FakeDown(down); robot.FakeMove(Move(x + 70, y + 40, MouseButtonState.Pressed)); robot.FakeUp(Up(x + 70, y + 40));
        Check(down.Handled && !robot.IsMouseCaptured && Near(robot.View.PanX, 70 / plot.Width)
            && Near(robot.View.PanY, 40 / plot.Height) && ReferenceEquals(robot.Scene, scene),
            "robot left-drag pans its camera in X/Y without changing the synthetic pose");
        reset.FakeClick(); dc = new DrawingContext(); robot.FakeRender(dc); var original = dc.Lines.Find(line => line.Thickness == 16);
        robot.FakeRightDown(RightDown(x, y)); robot.FakeMove(RightMove(x + 120, y - 120)); robot.FakeRightUp(RightUp(x + 120, y - 120));
        dc = new DrawingContext(); robot.FakeRender(dc); double factor = Math.Exp(.5);
        var zoomedPedestal = dc.Lines.Find(line => line.Thickness == 16);
        Check(Near(robot.View.Zoom, factor) && Near(zoomedPedestal.Start.X, x + (original.Start.X - x) * factor)
            && Near(zoomedPedestal.Start.Y, y + (original.Start.Y - y) * factor) && !dc.NonFinitePoint && dc.ClipDepth == 0,
            "robot right/up zoom is uniformly anchored at the press point");
        reset.FakeClick(); drag.FakeClick(); var before = robot.View;
        robot.FakeDown(Down(x, y)); robot.FakeMove(Move(x + 100, y - 40, MouseButtonState.Pressed)); robot.FakeUp(Up(x + 100, y - 40));
        Check(robot.RotateOnLeftDrag && drag.Content.ToString() == "Robot left: ROTATE"
            && Near(robot.View.Yaw, before.Yaw + 35) && Near(robot.View.Pitch, before.Pitch + 10)
            && ReferenceEquals(robot.Scene, scene), "optional ROTATE mode changes only the independent camera");
        var top = FindButton(all, "Robot top"); var side = FindButton(all, "Robot side"); var oblique = FindButton(all, "Robot oblique");
        top.FakeClick(); Check(robot.View.Yaw == 0 && robot.View.Pitch == 90, "robot top preset changes camera only");
        side.FakeClick(); Check(robot.View.Yaw == 90 && robot.View.Pitch == 0, "robot side preset changes camera only");
        oblique.FakeClick(); before = robot.View;
        Check(!robot.ApplyPreset((NativeMeshPreset)99) && SameMeshView(before, robot.View), "invalid camera preset leaves view unchanged");
        robot.FakeDown(Down(x, y)); robot.FakeLostCapture(); before = robot.View;
        robot.FakeMove(Move(x + 100, y + 30, MouseButtonState.Pressed));
        Check(!robot.IsMouseCaptured && SameMeshView(before, robot.View), "lost capture cannot resume a stale robot drag");
        robot.CanCaptureMouse = false; down = Down(x, y); robot.FakeDown(down);
        Check(!down.Handled && !robot.IsMouseCaptured, "failed mouse capture does not begin a robot gesture");
        robot.CanCaptureMouse = true;
        var pose = robot.Scene.Pose; yawPlus.FakeClick();
        Check(Math.Abs(robot.Scene.Pose.Yaw - pose.Yaw - Math.PI / 12) < 1e-12
            && robot.HistoryCount == 2 && AnyText(all, "Dots are discrete synthetic TCP snapshots"),
            "yaw step changes only the local pose and records a disclosed snapshot");
        pose = robot.Scene.Pose; elbowMinus.FakeClick();
        Check(Math.Abs(robot.Scene.Pose.Elbow - pose.Elbow + Math.PI / 12) < 1e-12
            && Near(robot.Scene.Pose.Yaw, pose.Yaw) && robot.HistoryCount == 3,
            "elbow step is relative and does not change another joint");
        for (int i = 0; i < 20; i++) { yawMinus.FakeClick(); yawPlus.FakeClick(); }
        var last = robot.HistoryAt(robot.HistoryCount - 1); var first = robot.HistoryAt(0); var tcp = robot.Scene.Tcp;
        var demo = NativeRobotPose.DemoA;
        var expectedFirst = new NativeRobotScene(new NativeRobotPose(demo.Yaw, demo.Shoulder, demo.Elbow - Math.PI / 12, demo.Wrist)).Tcp;
        Check(robot.HistoryCount == 16 && robot.HistoryDropped == 27 && Near(last.X, tcp.X)
            && Near(last.Y, tcp.Y) && Near(last.Z, tcp.Z) && Near(first.X, expectedFirst.X)
            && Near(first.Y, expectedFirst.Y) && Near(first.Z, expectedFirst.Z),
            "history keeps the 16 exact latest snapshots in order and counts evictions");
        history.FakeClick(); dc = new DrawingContext(); robot.FakeRender(dc);
        Check(robot.HistoryVisible && dc.EllipseRecords.Count == 20 && dc.Lines.Count == 25 && AnyText(all, "no path, speed or timing"),
            "history draws separate points only, never a claimed timed or continuous path");
        robot.FakeDown(Down(x, y)); yawMinus.FakeClick(); before = robot.View;
        robot.FakeMove(Move(x + 80, y + 20, MouseButtonState.Pressed));
        Check(!robot.IsMouseCaptured && SameMeshView(before, robot.View), "joint changes cancel a pending camera gesture");
        clear.FakeClick();
        Check(robot.HistoryCount == 0 && robot.HistoryDropped == 0 && robot.HistoryVisible,
            "clear starts a fresh local history without changing its visibility");
        robot.SetPose(new NativeRobotPose(Math.PI, 0, 0, 0)); pose = robot.Scene.Pose; yawPlus.FakeClick();
        Check(ReferenceEquals(robot.Scene.Pose, pose) && AnyText(all, "Numeric bound, not a real joint limit")
            && SameMeshView(meshView, mesh.View) && chart.Viewport.XMin == chartView.XMin && chart.Viewport.YMax == chartView.YMax,
            "out-of-demo-range step is refused without affecting pose or the other views");
        var doubleClick = Down(x, y); doubleClick.ClickCount = 2; robot.FakeDown(doubleClick);
        Check(doubleClick.Handled && SameMeshView(robot.View, NativeMeshView.Initial) && ReferenceEquals(robot.Scene.Pose, pose),
            "double-click resets only the robot camera");
    }
}
