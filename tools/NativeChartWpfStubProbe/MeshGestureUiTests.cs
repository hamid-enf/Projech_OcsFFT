// Synthetic 3D gestures and drawing commands using fake WPF only.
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
    private static bool SameMeshView(NativeMeshView a, NativeMeshView b)
    { return Near(a.Yaw, b.Yaw) && Near(a.Pitch, b.Pitch) && Near(a.Zoom, b.Zoom) && Near(a.PanX, b.PanX) && Near(a.PanY, b.PanY); }
    private static void MeshGestureUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(element => element is NativeMeshSurface) as NativeMeshSurface;
        var drag = FindButton(all, "3D left: PAN"); var reset = FindButton(all, "3D reset"); var rotate = FindButton(all, "3D rotate +");
        Check(mesh != null && drag != null && reset != null && rotate != null, "3D drag mode and reset controls are reachable");
        if (mesh == null || drag == null || reset == null || rotate == null) return;
        mesh.FakeResize(900, 340); var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        var plot = PlotRecord(ctx).Rect; var first = ctx.Lines[0]; int segments = mesh.SegmentCount;
        double x = plot.Left + plot.Width * .4, y = plot.Top + plot.Height * .45;
        var down = Down(x, y); mesh.FakeDown(down); mesh.FakeMove(Move(x + 70, y + 40, MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 70, y + 40));
        var moved = new DrawingContext(); mesh.FakeRender(moved);
        Check(down.Handled && !mesh.IsMouseCaptured && Near(moved.Lines[0].Start.X, first.Start.X + 70)
            && Near(moved.Lines[0].Start.Y, first.Start.Y + 40) && Near(mesh.View.PanX, 70 / plot.Width)
            && Near(mesh.View.PanY, 40 / plot.Height) && mesh.SegmentCount == segments,
            "left PAN moves the existing 3D projection in both screen directions");
        reset.FakeClick(); mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 20, y + 10, MouseButtonState.Pressed));
        mesh.FakeMove(Move(x + 70, y + 40, MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 70, y + 40));
        Check(Near(mesh.View.PanX, 70 / plot.Width) && Near(mesh.View.PanY, 40 / plot.Height),
            "pan uses the press view rather than accumulating every mouse event");
        reset.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx); first = ctx.Lines[0];
        var right = RightDown(x, y); mesh.FakeRightDown(right); mesh.FakeMove(RightMove(x + 120, y - 120));
        mesh.FakeRightUp(RightUp(x + 120, y - 120)); var zoomed = new DrawingContext(); mesh.FakeRender(zoomed);
        double factor = Math.Exp(.5);
        Check(right.Handled && !mesh.IsMouseCaptured && Near(mesh.View.Zoom, factor)
            && Near(zoomed.Lines[0].Start.X, x + (first.Start.X - x) * factor)
            && Near(zoomed.Lines[0].Start.Y, y + (first.Start.Y - y) * factor)
            && mesh.SegmentCount == segments && zoomed.ClipDepth == 0 && !zoomed.NonFinitePoint,
            "right/up drag zooms uniformly around the press point with balanced clip");
        reset.FakeClick(); mesh.FakeRightDown(RightDown(x, y)); mesh.FakeMove(RightMove(x + 50, y - 50));
        mesh.FakeMove(RightMove(x + 120, y - 120)); mesh.FakeRightUp(RightUp(x + 120, y - 120));
        Check(Near(mesh.View.Zoom, factor), "zoom uses the press view rather than accumulating every mouse event");
        reset.FakeClick(); drag.FakeClick(); NativeMeshView before = mesh.View;
        mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 100, y - 40, MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 100, y - 40));
        var rotated = new DrawingContext(); mesh.FakeRender(rotated);
        Check(drag.Content.ToString() == "3D left: ROTATE" && mesh.RotateOnLeftDrag && Near(mesh.YawDegrees, before.Yaw + 35)
            && Near(mesh.PitchDegrees, before.Pitch + 10) && Near(mesh.View.Zoom, 1) && mesh.SegmentCount == segments
            && (!Near(first.Start.X, rotated.Lines[0].Start.X) || !Near(first.Start.Y, rotated.Lines[0].Start.Y)),
            "ROTATE mode changes yaw and pitch while preserving bounded mesh topology");
        before = mesh.View; mesh.FakeRightDown(RightDown(x, y)); mesh.FakeMove(RightMove(x + 120, y - 120)); mesh.FakeRightUp(RightUp(x + 120, y - 120));
        Check(Near(mesh.View.Yaw, before.Yaw) && Near(mesh.View.Pitch, before.Pitch) && Near(mesh.View.Zoom, factor),
            "right drag zooms, not rotates, even in ROTATE mode");
        mesh.FakeDown(Down(x, y)); drag.FakeClick(); before = mesh.View;
        mesh.FakeMove(Move(x + 100, y, MouseButtonState.Pressed));
        Check(!mesh.IsMouseCaptured && SameMeshView(before, mesh.View) && drag.Content.ToString() == "3D left: PAN",
            "switching drag mode cancels a pending gesture");
        mesh.FakeDown(Down(x, y)); mesh.FakeLostCapture(); before = mesh.View;
        mesh.FakeMove(Move(x + 100, y + 50, MouseButtonState.Pressed));
        Check(!mesh.IsMouseCaptured && SameMeshView(before, mesh.View), "lost capture cannot resume a stale 3D gesture");
        mesh.FakeDown(Down(x, y)); mesh.FakeResize(800, 320); before = mesh.View;
        mesh.FakeMove(Move(x + 100, y + 50, MouseButtonState.Pressed));
        Check(!mesh.IsMouseCaptured && SameMeshView(before, mesh.View), "resize cancels a stale 3D gesture");
        mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 100, y, MouseButtonState.Released)); before = mesh.View;
        mesh.FakeMove(Move(x + 200, y, MouseButtonState.Pressed));
        Check(!mesh.IsMouseCaptured && SameMeshView(before, mesh.View), "release without button-up cancels the gesture");
        mesh.CanCaptureMouse = false; down = Down(x, y); mesh.FakeDown(down);
        Check(!down.Handled && !mesh.IsMouseCaptured, "failed capture does not start a drag");
        mesh.CanCaptureMouse = true; down = Down(1, 1); mesh.FakeDown(down);
        Check(!down.Handled && !mesh.IsMouseCaptured, "outside plot press is ignored");
        var dbl = Down(x, y); dbl.ClickCount = 2; mesh.FakeDown(dbl);
        Check(dbl.Handled && SameMeshView(mesh.View, NativeMeshView.Initial) && !mesh.IsMouseCaptured,
            "double-click resets camera without capturing the mouse");
        drag.FakeClick(); rotate.FakeClick(); mesh.SetMesh(ChartLabSamples.MeshDemo());
        Check(!mesh.RotateOnLeftDrag && SameMeshView(mesh.View, NativeMeshView.Initial) && mesh.SegmentCount == segments,
            "a new mesh resets camera and interaction mode without modifying topology");
    }
}
