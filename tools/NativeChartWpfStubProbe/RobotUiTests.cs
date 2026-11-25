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
        Check(dc.Lines.Count == 25 && dc.EllipseRecords.Count == 4 && dc.ClipDepth == 0 && !dc.NonFinitePoint
            && dc.Texts.Contains("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION"),
            "synthetic floor reference, three world directions, four links and four joints draw as finite schematic geometry");
        Check(AnyText(all, "ROBOT TEST · OFFLINE SIMULATED SCHEMATIC")
            && AnyText(all, "No device, telemetry, commands or safety validation")
            && AnyText(all, "arbitrary scene units") && AnyText(all, "Not real state or measurement"),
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
    // Independent orthographic projection oracle for the synthetic floor.
    private static Point RobotOracle(double x, double y, double z, NativeMeshView view, Rect plot)
    {
        double yaw = view.Yaw * Math.PI / 180.0, pitch = view.Pitch * Math.PI / 180.0;
        double scale = Math.Min(plot.Width, plot.Height) * .48 * view.Zoom;
        return new Point(plot.Left + plot.Width * (.5 + view.PanX)
            + scale * (x * Math.Cos(yaw) - y * Math.Sin(yaw)),
            plot.Top + plot.Height * (.52 + view.PanY)
            + scale * ((x * Math.Sin(yaw) + y * Math.Cos(yaw)) * Math.Sin(pitch)
                - (z - .55) * Math.Cos(pitch)));
    }
    private static bool RobotPointNear(Point a, Point b) { return Near(a.X, b.X) && Near(a.Y, b.Y); }
    private static bool TagAt(DrawingContext dc, string name, Point anchor)
    {
        var tag = dc.TextRecords.Find(r => r.Text == name);
        return tag != null && Near(tag.Point.X, anchor.X + 4) && Near(tag.Point.Y, anchor.Y + 2);
    }
    private static TextBox RobotDraft(List<UIElement> all, string joint)
    {
        return all.Find(e => e is TextBox && ((TextBox)e).ToolTip != null
            && ((TextBox)e).ToolTip.ToString().StartsWith("SIM " + joint + " draft degrees", StringComparison.Ordinal)) as TextBox;
    }
    private static void RobotPoseInputUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var robot = all.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var yaw = RobotDraft(all, "yaw"); var shoulder = RobotDraft(all, "shoulder");
        var elbow = RobotDraft(all, "elbow"); var wrist = RobotDraft(all, "wrist");
        var load = FindButton(all, "Load SIM angles"); var apply = FindButton(all, "Apply SIM pose");
        Check(robot != null && mesh != null && chart != null && yaw != null && shoulder != null && elbow != null
            && wrist != null && load != null && apply != null && AnyText(all, "Draft changes nothing until Apply")
            && AnyText(all, "not a physical limit") && AnyText(all, "no robot connection or motion"),
            "offline robot exposes four explicitly local draft angles and apply/load controls");
        if (robot == null || mesh == null || chart == null || yaw == null || shoulder == null || elbow == null
            || wrist == null || load == null || apply == null) return;
        robot.RotateView(); var view = robot.View; var meshView = mesh.View; var chartView = chart.Viewport;
        var initial = robot.Scene; int history = robot.HistoryCount;
        yaw.Text = "0"; shoulder.Text = "90"; elbow.Text = "-90"; wrist.Text = "0";
        Check(ReferenceEquals(initial, robot.Scene) && robot.HistoryCount == history && SameMeshView(view, robot.View),
            "editing degree fields alone does not change pose, history or independent camera");
        apply.FakeClick();
        Check(Near(robot.Scene.Pose.Yaw, 0) && Near(robot.Scene.Pose.Shoulder, Math.PI / 2)
            && Near(robot.Scene.Pose.Elbow, -Math.PI / 2) && Near(robot.Scene.Pose.Wrist, 0)
            && Near(robot.Scene.Tcp.X, .64) && Near(robot.Scene.Tcp.Y, 0) && Near(robot.Scene.Tcp.Z, .84)
            && robot.HistoryCount == history + 1 && SameMeshView(view, robot.View)
            && SameMeshView(meshView, mesh.View) && SameView(chartView, chart.Viewport)
            && AnyText(all, "SIM pose applied locally only"),
            "apply atomically updates four simulated angles and TCP while preserving all views");
        var accepted = robot.Scene; history = robot.HistoryCount;
        apply.FakeClick();
        Check(robot.HistoryCount == history && SameMeshView(view, robot.View),
            "applying an identical synthetic pose does not create a new history dot");
        accepted = robot.Scene;
        yaw.Text = "NaN"; shoulder.Text = "181"; apply.FakeClick();
        Check(ReferenceEquals(accepted.Pose, robot.Scene.Pose) && robot.HistoryCount == history
            && SameMeshView(view, robot.View) && SameMeshView(meshView, mesh.View) && SameView(chartView, chart.Viewport)
            && yaw.Text == "NaN" && shoulder.Text == "181" && AnyText(all, "SIM pose refused")
            && AnyText(all, "previous pose remains"),
            "invalid draft keeps all four inputs, scene, history and cameras unchanged");
        FindButton(all, "Robot grid: ON").FakeClick();
        Check(AnyText(all, "SIM pose refused"), "validation refusal stays visible after an unrelated robot display toggle");
        load.FakeClick();
        NativeRobotPose loaded;
        Check(NativeRobotPose.TryParseDegrees(yaw.Text, shoulder.Text, elbow.Text, wrist.Text, out loaded)
            && Near(loaded.Yaw, robot.Scene.Pose.Yaw) && Near(loaded.Shoulder, robot.Scene.Pose.Shoulder)
            && Near(loaded.Elbow, robot.Scene.Pose.Elbow) && Near(loaded.Wrist, robot.Scene.Pose.Wrist)
            && ReferenceEquals(accepted.Pose, robot.Scene.Pose) && robot.HistoryCount == history
            && SameMeshView(view, robot.View) && AnyText(all, "nothing applied or sent"),
            "load copies current local angles into the draft without applying or sending them");
        yaw.Text = "-180"; shoulder.Text = "180"; elbow.Text = "0"; wrist.Text = "0"; apply.FakeClick();
        Check(robot.Scene.Pose.Yaw == -Math.PI && robot.Scene.Pose.Shoulder == Math.PI
            && robot.HistoryCount == history + 1 && AnyText(all, "not a physical limit"),
            "inclusive demo endpoints apply without wrap or physical-limit claim");
    }

    private static void RobotVisualUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var robot = all.Find(e => e is NativeRobotSurface) as NativeRobotSurface;
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var grid = FindButton(all, "Robot grid: ON"); var labels = FindButton(all, "Robot labels: ON");
        Check(robot != null && mesh != null && chart != null && grid != null && labels != null
            && robot.GridVisible && robot.LabelsVisible
            && AnyText(all, "Floor grid is a synthetic visual reference, not a work envelope"),
            "robot floor grid and projected labels default on with explicit non-work-envelope provenance");
        if (robot == null || mesh == null || chart == null || grid == null || labels == null) return;
        robot.FakeResize(900, 340); var dc = new DrawingContext(); robot.FakeRender(dc);
        Rect plot = PlotRecord(dc).Rect; bool floor = dc.Lines.Count == 25;
        if (floor)
            for (int i = -4; i <= 4; i++)
            {
                double t = i * .3; var horizontal = dc.Lines[(i + 4) * 2]; var vertical = dc.Lines[(i + 4) * 2 + 1];
                floor &= RobotPointNear(horizontal.Start, RobotOracle(-1.2, t, 0, robot.View, plot))
                    && RobotPointNear(horizontal.End, RobotOracle(1.2, t, 0, robot.View, plot))
                    && RobotPointNear(vertical.Start, RobotOracle(t, -1.2, 0, robot.View, plot))
                    && RobotPointNear(vertical.End, RobotOracle(t, 1.2, 0, robot.View, plot))
                    && horizontal.Color.R == 0x2A && horizontal.Color.G == 0x3A && horizontal.Color.B == 0x49;
            }
        Check(floor && !dc.NonFinitePoint && dc.ClipDepth == 0,
            "all 18 floor lines follow an independent z-zero orthographic oracle");
        bool tags = dc.Lines.Count == 25 && dc.EllipseRecords.Count == 4;
        if (tags) tags = TagAt(dc, "BASE X", dc.Lines[18].End) && TagAt(dc, "BASE Y", dc.Lines[19].End)
            && TagAt(dc, "BASE Z", dc.Lines[20].End) && TagAt(dc, "TCP (sim)", dc.EllipseRecords[3].Center);
        Check(tags, "each projected base label and simulated TCP label anchors to its own original scene point");
        var oldGrid = dc.Lines.GetRange(0, 18); var view = robot.View; var meshView = mesh.View;
        var chartView = chart.Viewport; robot.SetPose(NativeRobotPose.DemoB);
        dc = new DrawingContext(); robot.FakeRender(dc); bool fixedFloor = dc.Lines.Count == 25;
        if (fixedFloor) for (int i = 0; i < 18; i++) fixedFloor &= RobotPointNear(oldGrid[i].Start, dc.Lines[i].Start)
            && RobotPointNear(oldGrid[i].End, dc.Lines[i].End);
        Check(fixedFloor && TagAt(dc, "TCP (sim)", dc.EllipseRecords[3].Center) && SameMeshView(view, robot.View),
            "floor stays in the base frame and TCP label follows the changed synthetic pose");
        var scene = robot.Scene; var history = robot.HistoryCount;
        robot.FakeDown(Down(plot.Left + 30, plot.Top + 30)); grid.FakeClick();
        var before = robot.View; robot.FakeMove(Move(plot.Left + 100, plot.Top + 60, System.Windows.Input.MouseButtonState.Pressed));
        dc = new DrawingContext(); robot.FakeRender(dc);
        Check(!robot.GridVisible && grid.Content.ToString() == "Robot grid: OFF" && dc.Lines.Count == 7
            && !robot.IsMouseCaptured && SameMeshView(before, robot.View) && ReferenceEquals(scene, robot.Scene)
            && robot.HistoryCount == history && SameMeshView(meshView, mesh.View)
            && chart.Viewport.XMin == chartView.XMin && chart.Viewport.YMax == chartView.YMax,
            "grid toggle cancels a gesture but preserves pose, history, both cameras and 2D chart");
        labels.FakeClick(); dc = new DrawingContext(); robot.FakeRender(dc);
        Check(!robot.LabelsVisible && labels.Content.ToString() == "Robot labels: OFF" && dc.Lines.Count == 7
            && !dc.Texts.Contains("BASE X") && !dc.Texts.Contains("BASE Y") && !dc.Texts.Contains("BASE Z")
            && !dc.Texts.Contains("TCP (sim)") && dc.Texts.Contains("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION")
            && ReferenceEquals(scene, robot.Scene), "labels toggle removes only projected tags, never the offline warning or pose");
        grid.FakeClick(); labels.FakeClick(); dc = new DrawingContext(); robot.FakeRender(dc);
        Check(robot.GridVisible && robot.LabelsVisible && dc.Lines.Count == 25 && TagAt(dc, "TCP (sim)", dc.EllipseRecords[3].Center),
            "grid and labels independently restore without mutating the scene");
        robot.FakeDown(Down(plot.Left + 30, plot.Top + 30));
        robot.FakeMove(Move(plot.Left + 4030, plot.Top + 30, System.Windows.Input.MouseButtonState.Pressed));
        robot.FakeUp(Up(plot.Left + 4030, plot.Top + 30));
        dc = new DrawingContext(); robot.FakeRender(dc);
        Check(!dc.Texts.Contains("BASE X") && !dc.Texts.Contains("BASE Y") && !dc.Texts.Contains("BASE Z")
            && !dc.Texts.Contains("TCP (sim)") && dc.Texts.Contains("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION")
            && !dc.NonFinitePoint && dc.ClipDepth == 0, "offscreen anchors suppress labels while preserving the warning and valid drawing");
    }

}
