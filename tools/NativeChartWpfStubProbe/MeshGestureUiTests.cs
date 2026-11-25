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
        var topPreset = FindButton(all, "3D top"); var frontPreset = FindButton(all, "3D front");
        var sidePreset = FindButton(all, "3D side"); var obliquePreset = FindButton(all, "3D oblique");
        Check(topPreset != null && frontPreset != null && sidePreset != null && obliquePreset != null,
            "independent 3D view exposes explicit camera preset controls");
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
        if (topPreset == null || frontPreset == null || sidePreset == null || obliquePreset == null) return;
        var empty = new NativeMeshSurface();
        Check(!empty.ApplyPreset(NativeMeshPreset.Top), "3D preset is unavailable without a mesh");
        var gap3D = FindButton(all, "3D STFT gap"); gap3D.FakeClick();
        var chart2D = all.Find(e => e is NativeChartSurface) as NativeChartSurface; var view2D = chart2D.Viewport;
        ctx = new DrawingContext(); mesh.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        x = plot.Left + plot.Width * .4; y = plot.Top + plot.Height * .45;
        mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 40, y + 25, MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 40, y + 25));
        mesh.FakeRightDown(RightDown(x, y)); mesh.FakeMove(RightMove(x + 80, y - 80)); mesh.FakeRightUp(RightUp(x + 80, y - 80));
        NativeMeshView panZoom = mesh.View; int gapSegments = mesh.SegmentCount;
        mesh.FakeDown(Down(x, y)); topPreset.FakeClick(); before = mesh.View;
        mesh.FakeMove(Move(x + 100, y + 50, MouseButtonState.Pressed));
        ctx = new DrawingContext(); mesh.FakeRender(ctx);
        var projected = NativeMeshProjection.Build(ChartLabAnalysis.CalculatedStftMeshFixture(true).Mesh, 0, 90).LineAt(0);
        double scale = Math.Min(plot.Width, plot.Height) * .28 * panZoom.Zoom;
        double cx = plot.Left + plot.Width * (.5 + panZoom.PanX), cy = plot.Top + plot.Height * (.52 + panZoom.PanY);
        Check(!mesh.IsMouseCaptured && SameMeshView(before, mesh.View) && mesh.View.Yaw == 0 && mesh.View.Pitch == 90
            && Near(ctx.Lines[0].Start.X, cx + scale * projected.X0) && Near(ctx.Lines[0].Start.Y, cy + scale * projected.Y0)
            && Near(ctx.Lines[0].End.X, cx + scale * projected.X1) && Near(ctx.Lines[0].End.Y, cy + scale * projected.Y1)
            && mesh.View.Zoom == panZoom.Zoom && mesh.View.PanX == panZoom.PanX && mesh.View.PanY == panZoom.PanY
            && gapSegments == 2924 && mesh.SegmentCount == gapSegments && ctx.Texts.Contains("Z · edge-on")
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "top preset cancels pending input and keeps pan, zoom and gap topology");
        frontPreset.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.View.Yaw == 0 && mesh.View.Pitch == 0 && mesh.View.Zoom == panZoom.Zoom
            && ctx.Texts.Contains("Y · edge-on") && mesh.SegmentCount == gapSegments,
            "front preset shows X/Z and the edge-on Y direction");
        sidePreset.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.View.Yaw == 90 && mesh.View.Pitch == 0 && mesh.View.Zoom == panZoom.Zoom
            && ctx.Texts.Contains("X · edge-on") && mesh.SegmentCount == gapSegments,
            "side preset shows minus Y/Z and the edge-on X direction");
        obliquePreset.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.View.Yaw == -35 && mesh.View.Pitch == 42 && mesh.View.Zoom == panZoom.Zoom
            && mesh.View.PanX == panZoom.PanX && mesh.View.PanY == panZoom.PanY && mesh.SegmentCount == gapSegments
            && ctx.Texts.Contains("0 dB") && !ctx.NonFinitePoint && ctx.ClipDepth == 0
            && chart2D.Viewport.XMin == view2D.XMin && chart2D.Viewport.XMax == view2D.XMax
            && chart2D.Viewport.YMin == view2D.YMin && chart2D.Viewport.YMax == view2D.YMax,
            "oblique preserves STFT colors, gaps, pan/zoom and independent 2D viewport");
        before = mesh.View;
        Check(!mesh.ApplyPreset((NativeMeshPreset)99) && SameMeshView(before, mesh.View)
            && mesh.SegmentCount == gapSegments, "invalid surface preset refuses atomically");
    }
}
