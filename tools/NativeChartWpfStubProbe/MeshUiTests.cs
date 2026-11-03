// Exercises scroll/button wiring and drawing commands, not actual WPF layout.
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
    private static void MeshAxesUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(element => element is NativeMeshSurface) as NativeMeshSurface;
        var axes = FindButton(all, "3D axes: ON"); var reset = FindButton(all, "3D reset");
        var rotate = FindButton(all, "3D rotate +"); var drag = FindButton(all, "3D left: PAN");
        Check(mesh != null && axes != null && reset != null && rotate != null && drag != null,
            "independent 3D view has an optional visible orientation triad");
        if (mesh == null || axes == null || reset == null || rotate == null || drag == null) return;
        mesh.FakeResize(900, 340); var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        int count = mesh.SegmentCount;
        Check(ctx.Lines.Count == count + 3 && ctx.Texts.Contains("X") && ctx.Texts.Contains("Y") && ctx.Texts.Contains("Z")
            && ctx.Texts.Contains("DIRECTION ONLY") && ctx.ClipDepth == 0,
            "three colored positive-axis directions are drawn as a separate non-measurement overlay");
        if (ctx.Lines.Count < count + 3) return;
        var xAxis = ctx.Lines[count]; var yAxis = ctx.Lines[count + 1]; var zAxis = ctx.Lines[count + 2];
        double yaw = mesh.View.Yaw * Math.PI / 180.0, pitch = mesh.View.Pitch * Math.PI / 180.0;
        Check(Near(xAxis.End.X - xAxis.Start.X, 26 * Math.Cos(yaw))
            && Near(xAxis.End.Y - xAxis.Start.Y, 26 * Math.Sin(yaw) * Math.Sin(pitch))
            && Near(yAxis.End.X - yAxis.Start.X, -26 * Math.Sin(yaw))
            && Near(yAxis.End.Y - yAxis.Start.Y, 26 * Math.Cos(yaw) * Math.Sin(pitch))
            && Near(zAxis.End.X - zAxis.Start.X, 0) && Near(zAxis.End.Y - zAxis.Start.Y, -26 * Math.Cos(pitch)),
            "triad directions match the mesh orthographic basis");
        var plot = PlotRecord(ctx).Rect; double x = plot.Left + plot.Width * .5, y = plot.Top + plot.Height * .5;
        mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 50, y + 30, System.Windows.Input.MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 50, y + 30));
        var panned = new DrawingContext(); mesh.FakeRender(panned);
        Check(Near(panned.Lines[count].Start.X, xAxis.Start.X) && Near(panned.Lines[count].Start.Y, xAxis.Start.Y)
            && Near(panned.Lines[count].End.X, xAxis.End.X) && Near(panned.Lines[count].End.Y, xAxis.End.Y),
            "orientation indicator stays fixed while the mesh pans");
        mesh.FakeRightDown(RightDown(x, y)); mesh.FakeMove(RightMove(x + 80, y - 80)); mesh.FakeRightUp(RightUp(x + 80, y - 80));
        var zoomed = new DrawingContext(); mesh.FakeRender(zoomed);
        Check(Near(zoomed.Lines[count].Start.X, xAxis.Start.X) && Near(zoomed.Lines[count].Start.Y, xAxis.Start.Y)
            && Near(zoomed.Lines[count].End.X, xAxis.End.X) && Near(zoomed.Lines[count].End.Y, xAxis.End.Y),
            "orientation indicator size and position do not change with mesh zoom");
        rotate.FakeClick(); var rotated = new DrawingContext(); mesh.FakeRender(rotated);
        Check(!Near(rotated.Lines[count].End.X, xAxis.End.X) && Near(rotated.Lines[count].Start.X, xAxis.Start.X)
            && mesh.SegmentCount == count, "orientation indicator rotates with camera without altering mesh topology");
        reset.FakeClick(); drag.FakeClick();
        mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 100, y - 192, System.Windows.Input.MouseButtonState.Pressed));
        mesh.FakeUp(Up(x + 100, y - 192)); var top = new DrawingContext(); mesh.FakeRender(top);
        Check(Near(mesh.View.Pitch, 90) && top.Lines.Count == count + 2 && top.Texts.Contains("Z · edge-on")
            && top.EllipseRecords.Count > 0 && !top.NonFinitePoint && top.ClipDepth == 0,
            "edge-on axis is marked as a dot rather than inventing a screen direction");
        axes.FakeClick(); var hidden = new DrawingContext(); mesh.FakeRender(hidden);
        Check(axes.Content.ToString() == "3D axes: OFF" && hidden.Lines.Count == count
            && !hidden.Texts.Contains("DIRECTION ONLY"), "orientation overlay can be hidden without changing mesh");
        reset.FakeClick(); FindButton(all, "3D STFT gap").FakeClick();
        Check(axes.Content.ToString() == "3D axes: OFF", "axis-overlay preference survives reset and a new mesh snapshot");
        FindButton(all, "3D heights TEST").FakeClick(); axes.FakeClick(); mesh.FakeResize(120, 100);
        var small = new DrawingContext(); mesh.FakeRender(small);
        Check(small.Lines.Count == count && !small.Texts.Contains("DIRECTION ONLY") && !small.NonFinitePoint,
            "orientation panel is safely omitted when there is not enough plot space");
    }

    private static void MeshUiTests()
    {
        var lab = new NativeChartLabWindow();
        var scroll = lab.Content as ScrollViewer;
        Check(scroll != null && scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto,
            "lab uses an auto-vertical scroll host");
        if (scroll == null) return;
        var page = scroll.Content as StackPanel;
        Check(page != null && page.Children.Count == 4 && page.Children[0] is Grid,
            "main lab precedes a separate 3D section");
        if (page == null || page.Children.Count != 4 || !(page.Children[0] is Grid)) return;
        var root = (Grid)page.Children[0]; var all = new List<UIElement>(); Collect(scroll, all);
        var surface = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var mesh = all.Find(x => x is NativeMeshSurface) as NativeMeshSurface;
        Check(root.MinHeight >= 720 && surface != null && surface.MinHeight >= 220 && mesh != null,
            "main star row and 3D have explicit minimum heights");
        if (surface == null || mesh == null) return;
        scroll.FakeResize(1000, 1020);
        Check(Near(root.MinHeight, 988), "root minimum follows a taller viewport");
        scroll.FakeResize(800, 500);
        Check(Near(root.MinHeight, 720), "root minimum is bounded for a short viewport");
        var jump = FindButton(all, "3D TEST ↓"); var rotate = FindButton(all, "3D rotate +");
        var reset = FindButton(all, "3D reset");
        Check(jump != null && rotate != null && reset != null, "3D jump, rotate and reset controls are reachable");
        if (jump == null || rotate == null || reset == null) return;
        jump.FakeClick();
        Check(((StackPanel)page.Children[2]).BroughtIntoView && !scroll.ScrolledToEnd, "3D jump targets the heightfield rather than the robot below");
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
            && ((TextBlock)x).Text.Contains("not STFT, board data, or a measurement")), "3D demo states its synthetic scope");
        mesh.FakeResize(900, 340); var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        var colorSet = new HashSet<string>();
        for (int i = 0; i < mesh.SegmentCount && i < ctx.Lines.Count; i++)
        {
            var line = ctx.Lines[i]; colorSet.Add(line.Color.R + ":" + line.Color.G + ":" + line.Color.B);
        }
        var colors = FindButton(all, "3D colors: SPECTRUM");
        Check(mesh.SegmentCount > 1900 && ctx.Lines.Count == mesh.SegmentCount + 3
            && colorSet.Count > 4 && colors != null && ctx.Texts.Contains("-1 norm") && ctx.Texts.Contains("1 norm")
            && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "3D normalized heights use a visible spectrum with a labelled color scale");
        if (colors != null)
        {
            colors.FakeClick(); var mono = new DrawingContext(); mesh.FakeRender(mono);
            Check(colors.Content.ToString() == "3D colors: MONO" && mono.Lines.Count == mesh.SegmentCount + 3
                && mono.Lines.Exists(x => x.Color.R == 0x57 && x.Color.G == 0xD5)
                && mono.Lines.Exists(x => x.Color.R == 0x49 && x.Color.G == 0x8B)
                && !mono.Texts.Contains("-1 norm"), "3D color mode can return to the original wireframe without a misleading scale");
            colors.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        }
        var first = ctx.Lines[0]; double yaw = mesh.YawDegrees; int count = mesh.SegmentCount;
        rotate.FakeClick(); var rotated = new DrawingContext(); mesh.FakeRender(rotated);
        Check(Near(mesh.YawDegrees, yaw + 25) && mesh.SegmentCount == count
            && (!Near(first.Start.X, rotated.Lines[0].Start.X) || !Near(first.Start.Y, rotated.Lines[0].Start.Y)),
            "3D rotate changes projection without changing data or edge count");
        reset.FakeClick(); var restored = new DrawingContext(); mesh.FakeRender(restored);
        Check(Near(mesh.YawDegrees, yaw) && Near(first.Start.X, restored.Lines[0].Start.X)
            && Near(first.Start.Y, restored.Lines[0].Start.Y), "3D reset restores initial projection");
        bool refused = false;
        try { mesh.SetMesh(null); } catch (ArgumentException) { refused = true; }
        Check(refused && mesh.SegmentCount == count && Near(mesh.YawDegrees, yaw), "invalid mesh leaves prior view intact");
        var scaleMesh = new NativeHeightMesh(new double[,] { { -1, -1 }, { 1, 1 } });
        var scaleSurface = new NativeMeshSurface(); scaleSurface.FakeResize(900, 340);
        scaleSurface.SetMesh(scaleMesh, -100, 0, "dB"); var scaleContext = new DrawingContext(); scaleSurface.FakeRender(scaleContext);
        Check(scaleContext.Lines.Count == 4 + 3 && scaleContext.Lines[0].Color.B == 160
            && scaleContext.Lines[0].Color.R == 20 && scaleContext.Lines[3].Color.R == 245
            && scaleContext.Lines[3].Color.G == 70 && scaleContext.Lines[3].Color.B == 45
            && scaleContext.Texts.Contains("-100 dB") && scaleContext.Texts.Contains("0 dB"),
            "3D color endpoints follow normalized source heights and explicit dB scale");
        var swatches = scaleContext.RectangleRecords.FindAll(r => Near(r.Rect.Width, 12) && !r.HasPen);
        Check(swatches.Count == 32 && swatches[0].Rect.Y < swatches[31].Rect.Y
            && swatches[0].Color.R == scaleContext.Lines[3].Color.R
            && swatches[0].Color.G == scaleContext.Lines[3].Color.G
            && swatches[31].Color.R == scaleContext.Lines[0].Color.R
            && swatches[31].Color.B == scaleContext.Lines[0].Color.B,
            "3D legend top and bottom swatches match the high and low wire colors");
        scaleSurface.Rotate(); var rotatedScale = new DrawingContext(); scaleSurface.FakeRender(rotatedScale);
        bool stableColors = rotatedScale.Lines.Count == scaleContext.Lines.Count;
        for (int i = 0; stableColors && i < rotatedScale.Lines.Count; i++)
            stableColors = rotatedScale.Lines[i].Color.R == scaleContext.Lines[i].Color.R
                && rotatedScale.Lines[i].Color.G == scaleContext.Lines[i].Color.G
                && rotatedScale.Lines[i].Color.B == scaleContext.Lines[i].Color.B;
        Check(stableColors && !Near(rotatedScale.Lines[0].Start.X, scaleContext.Lines[0].Start.X),
            "3D rotation moves geometry without changing source-height colors");
        // A rejected scale must preserve what the user actually sees, not only
        // private/test-only getters. Use a differently shaped replacement mesh.
        var replacementMesh = new NativeHeightMesh(new double[,] { { -1, -1 }, { 0, 0 }, { 1, 1 } });
        bool badScale = false;
        try { scaleSurface.SetMesh(replacementMesh, double.NaN, 0, "dB"); } catch (ArgumentException) { badScale = true; }
        var afterBadScale = new DrawingContext(); scaleSurface.FakeRender(afterBadScale);
        bool geometryRetained = afterBadScale.Lines.Count == rotatedScale.Lines.Count;
        for (int i = 0; geometryRetained && i < afterBadScale.Lines.Count; i++)
            geometryRetained = Near(afterBadScale.Lines[i].Start.X, rotatedScale.Lines[i].Start.X)
                && Near(afterBadScale.Lines[i].Start.Y, rotatedScale.Lines[i].Start.Y)
                && Near(afterBadScale.Lines[i].End.X, rotatedScale.Lines[i].End.X)
                && Near(afterBadScale.Lines[i].End.Y, rotatedScale.Lines[i].End.Y)
                && afterBadScale.Lines[i].Color.R == rotatedScale.Lines[i].Color.R
                && afterBadScale.Lines[i].Color.G == rotatedScale.Lines[i].Color.G
                && afterBadScale.Lines[i].Color.B == rotatedScale.Lines[i].Color.B;
        Check(badScale && geometryRetained && scaleSurface.SegmentCount == 4
            && afterBadScale.Texts.Contains("-100 dB") && afterBadScale.Texts.Contains("0 dB"),
            "invalid 3D scale preserves visible geometry, colors and scale labels");
        scaleSurface.SetMesh(scaleMesh, 1e-9, 2e-9, "x"); scaleContext = new DrawingContext(); scaleSurface.FakeRender(scaleContext);
        var precisionLabels = scaleContext.Texts.FindAll(t => t.EndsWith(" x", StringComparison.Ordinal));
        Check(precisionLabels.Count == 0 || (precisionLabels.Count == 2 && precisionLabels[0] != precisionLabels[1]),
            "3D close scale endpoints never receive identical rounded labels");
        var gapMesh = new NativeHeightMesh(new double[,] { { -1, double.NaN }, { 1, 1 } });
        scaleSurface.SetMesh(gapMesh); scaleContext = new DrawingContext(); scaleSurface.FakeRender(scaleContext);
        Check(scaleSurface.SegmentCount == 2 && scaleContext.Lines.Count == 2 + 3 && !scaleContext.NonFinitePoint
            && scaleContext.Texts.Contains("-1 norm") && scaleContext.Texts.Contains("1 norm"),
            "unknown 3D vertex suppresses incident edges and restoring a demo resets scale units");
        mesh.FakeResize(30, 20); var tiny = new DrawingContext(); mesh.FakeRender(tiny);
        Check(tiny.Lines.Count == 0 && !tiny.NonFinitePoint, "3D safely skips an unusable tiny surface");
    }

    private static void MeshDirectionUiTests()
    {
        var blank = new NativeMeshSurface(); blank.CycleDirections();
        Check(blank.Directions == NativeMeshDirections.Both && blank.FilteredSegmentCount == 0,
            "direction cycling is inert before a 3D snapshot exists");
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(element => element is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var wires = FindButton(all, "3D wires: X+Y");
        var calc = FindButton(all, "3D STFT CALC"); var gap = FindButton(all, "3D STFT gap");
        var axes = FindButton(all, "3D axes: ON"); var colors = FindButton(all, "3D colors: SPECTRUM");
        Check(mesh != null && chart != null && wires != null && calc != null && gap != null && axes != null && colors != null,
            "independent 3D wire-direction control and STFT snapshots are reachable");
        if (mesh == null || chart == null || wires == null || calc == null || gap == null || axes == null || colors == null) return;
        mesh.FakeResize(900, 340); chart.FakeResize(900, 400);
        var before2D = chart.Viewport; var before2DDrawing = Render(chart);
        calc.FakeClick(); axes.FakeClick(); colors.FakeClick();
        var full = new DrawingContext(); mesh.FakeRender(full);
        Check(mesh.Directions == NativeMeshDirections.Both && mesh.SegmentCount == 3087
            && mesh.FilteredSegmentCount == 3087 && full.Lines.Count == 3087
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("3087 of 3087 adjacent segments enabled before clipping")),
            "both directions show the complete finite 3D STFT grid and honest enabled/total count before viewport clipping");
        var previousView = mesh.View; wires.FakeClick(); var x = new DrawingContext(); mesh.FakeRender(x);
        Check(mesh.Directions == NativeMeshDirections.XRows && wires.Content.ToString() == "3D wires: X only"
            && mesh.FilteredSegmentCount == 1551 && mesh.SegmentCount == 3087 && x.Lines.Count == 1551
            && x.Lines.TrueForAll(l => l.Color.R == 0x57 && l.Color.G == 0xD5 && l.Color.B == 0xEC)
            && mesh.View.Yaw == previousView.Yaw && mesh.View.Pitch == previousView.Pitch
            && mesh.View.Zoom == previousView.Zoom && mesh.View.PanX == previousView.PanX && mesh.View.PanY == previousView.PanY,
            "X-only retains original row edges, camera and data while hiding columns");
        gap.FakeClick(); var xGap = new DrawingContext(); mesh.FakeRender(xGap);
        Check(mesh.Directions == NativeMeshDirections.XRows && mesh.FilteredSegmentCount == 1452
            && mesh.SegmentCount == 2924 && xGap.Lines.Count == 1452 && !xGap.NonFinitePoint
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("1452 of 2924 adjacent segments enabled before clipping")),
            "X preference survives a gapped snapshot and never bridges the two missing STFT frames");
        var gapView = mesh.View; wires.FakeClick(); var yGap = new DrawingContext(); mesh.FakeRender(yGap);
        Check(mesh.Directions == NativeMeshDirections.YColumns && wires.Content.ToString() == "3D wires: Y only"
            && mesh.FilteredSegmentCount == 1472 && mesh.SegmentCount == 2924 && yGap.Lines.Count == 1472
            && yGap.Lines.TrueForAll(l => l.Color.R == 0x49 && l.Color.G == 0x8B && l.Color.B == 0xC0)
            && mesh.View.Yaw == gapView.Yaw && mesh.View.Pitch == gapView.Pitch && !yGap.NonFinitePoint,
            "Y-only uses existing column edges, maintains camera and keeps gaps unknown");
        FindButton(all, "3D top").FakeClick();
        Check(mesh.Directions == NativeMeshDirections.YColumns && mesh.FilteredSegmentCount == 1472
            && mesh.PitchDegrees == 90, "camera presets preserve selected wire direction and topology");
        wires.FakeClick(); var bothGap = new DrawingContext(); mesh.FakeRender(bothGap);
        Check(mesh.Directions == NativeMeshDirections.Both && wires.Content.ToString() == "3D wires: X+Y"
            && mesh.FilteredSegmentCount == 2924 && bothGap.Lines.Count == 2924 && bothGap.ClipDepth == 0,
            "returning to both directions restores exactly the same gap-aware edges");
        var after2D = chart.Viewport; var after2DDrawing = Render(chart);
        bool same2D = before2DDrawing.Lines.Count == after2DDrawing.Lines.Count;
        for (int i = 0; same2D && i < before2DDrawing.Lines.Count; i++)
            same2D = Near(before2DDrawing.Lines[i].Start.X, after2DDrawing.Lines[i].Start.X)
                && Near(before2DDrawing.Lines[i].Start.Y, after2DDrawing.Lines[i].Start.Y)
                && Near(before2DDrawing.Lines[i].End.X, after2DDrawing.Lines[i].End.X)
                && Near(before2DDrawing.Lines[i].End.Y, after2DDrawing.Lines[i].End.Y);
        Check(same2D && before2D.XMin == after2D.XMin && before2D.XMax == after2D.XMax
            && before2D.YMin == after2D.YMin && before2D.YMax == after2D.YMax,
            "3D data and wire-direction changes do not alter the independent 2D chart");
    }
    private static void MeshVertexUiTests()
    {
        var blank = new NativeMeshSurface(); blank.ToggleVertices();
        Check(!blank.VerticesVisible && blank.FiniteVertexCount == 0, "empty 3D surface refuses the point toggle");
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var points = FindButton(all, "3D points: OFF"); var gap = FindButton(all, "3D STFT gap");
        var calc = FindButton(all, "3D STFT CALC"); var axes = FindButton(all, "3D axes: ON");
        var wires = FindButton(all, "3D wires: X+Y"); var rotate = FindButton(all, "3D rotate +");
        Check(mesh != null && chart != null && points != null && gap != null && calc != null && axes != null && wires != null && rotate != null,
            "optional 3D point and independent edge controls are reachable");
        if (mesh == null || chart == null || points == null || gap == null || calc == null || axes == null || wires == null || rotate == null) return;
        var view2D = chart.Viewport; mesh.FakeResize(900, 340); axes.FakeClick(); gap.FakeClick();
        var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(!mesh.VerticesVisible && mesh.FiniteVertexCount == 1518 && mesh.SegmentCount == 2924
            && ctx.EllipseRecords.Count == 0 && ctx.Lines.Count == 2924
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("1518 finite source vertices before clipping") && ((TextBlock)e).Text.Contains("points may overlap")),
            "gap mesh reports finite source vertices before clipping while point overlay defaults off");
        points.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.VerticesVisible && points.Content.ToString() == "3D points: ON" && ctx.EllipseRecords.Count == 1518
            && ctx.Lines.Count == 2924 && ctx.EllipseRecords.TrueForAll(e => e.HasFill && !e.HasPen)
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "point overlay paints exactly the original finite gap vertices without changing lines");
        if (ctx.EllipseRecords.Count == 0) return;
        var first = ctx.EllipseRecords[0]; wires.FakeClick(); var xOnly = new DrawingContext(); mesh.FakeRender(xOnly);
        Check(xOnly.Lines.Count == 1452 && xOnly.EllipseRecords.Count == 1518 && mesh.FiniteVertexCount == 1518,
            "wire direction filtering does not filter or invent source vertices");
        rotate.FakeClick(); var rotated = new DrawingContext(); mesh.FakeRender(rotated);
        Check(rotated.EllipseRecords.Count == 1518 && (!Near(rotated.EllipseRecords[0].Center.X, first.Center.X)
            || !Near(rotated.EllipseRecords[0].Center.Y, first.Center.Y)) && !rotated.NonFinitePoint,
            "vertices follow the camera without changing their source count");
        calc.FakeClick(); var clean = new DrawingContext(); mesh.FakeRender(clean);
        Check(mesh.VerticesVisible && mesh.FiniteVertexCount == 1584 && clean.EllipseRecords.Count == 1584
            && chart.Viewport.XMin == view2D.XMin && chart.Viewport.XMax == view2D.XMax
            && chart.Viewport.YMin == view2D.YMin && chart.Viewport.YMax == view2D.YMax,
            "new clean snapshot retains point preference and remains independent of the 2D chart");
        points.FakeClick(); var off = new DrawingContext(); mesh.FakeRender(off);
        Check(!mesh.VerticesVisible && off.EllipseRecords.Count == 0 && mesh.FiniteVertexCount == 1584,
            "point toggle off hides the overlay without changing finite source count");
        blank.FakeResize(900, 340); blank.SetMesh(new NativeHeightMesh(new double[,] {
            { double.NaN, double.NaN, double.NaN }, { double.NaN, .5, double.NaN }, { double.NaN, double.NaN, double.NaN } }));
        blank.ToggleAxes(); blank.ToggleVertices(); var isolated = new DrawingContext(); blank.FakeRender(isolated);
        Check(blank.SegmentCount == 0 && blank.FiniteVertexCount == 1 && isolated.Lines.Count == 0
            && isolated.EllipseRecords.Count == 1 && !isolated.NonFinitePoint,
            "one isolated finite vertex can be shown without bridging unknown neighbours");
        blank.SetMesh(new NativeHeightMesh(new double[,] { { double.NaN, double.NaN }, { double.NaN, double.NaN } }));
        var unknown = new DrawingContext(); blank.FakeRender(unknown);
        Check(blank.VerticesVisible && blank.FiniteVertexCount == 0 && unknown.Lines.Count == 0 && unknown.EllipseRecords.Count == 0,
            "all-unknown input produces neither vertices nor edges");
    }
    private static void MeshVertexHitUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var points = FindButton(all, "3D points: OFF");
        Check(mesh != null && points != null && !mesh.VerticesVisible, "3D point inspection starts opt-in");
        if (mesh == null || points == null) return;
        mesh.FakeResize(900, 340);
        var data = new NativeHeightMesh(new double[,] { { -.8, double.NaN }, { .3, .9 } });
        mesh.SetMesh(data); var ctx = new DrawingContext(); mesh.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        var projected = NativeMeshProjection.Build(data, mesh.View.Yaw, mesh.View.Pitch); var vertex = projected.VertexAt(1);
        double scale = Math.Min(plot.Width, plot.Height) * .28 * mesh.View.Zoom;
        double x = plot.Left + plot.Width * (.5 + mesh.View.PanX) + scale * vertex.X;
        double y = plot.Top + plot.Height * (.52 + mesh.View.PanY) + scale * vertex.Y;
        mesh.FakeDown(Down(x, y)); mesh.FakeUp(Up(x, y)); NativeMeshVertex selected;
        Check(!mesh.TryGetSelectedVertex(out selected), "hidden points cannot be selected by a click");
        points.FakeClick(); mesh.FakeDown(Down(x, y)); mesh.FakeUp(Up(x, y)); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 0 && selected.Height == .3
            && mesh.SelectedVertexVisible && ctx.EllipseRecords.Exists(e => e.HasPen && !e.HasFill && e.Color.R == 0xFF && e.Color.G == 0xD8
                && Near(e.Center.X, x) && Near(e.Center.Y, y))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("Selected r1 c0") && ((TextBlock)e).Text.Contains("not depth or measurement")),
            "click selects and rings the exact finite original vertex with honest screen-space status");
        var view = mesh.View; mesh.FakeDown(Down(x, y)); mesh.FakeMove(Move(x + 30, y + 20, MouseButtonState.Pressed)); mesh.FakeUp(Up(x + 30, y + 20));
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 0 && mesh.View.PanX != view.PanX,
            "left drag still pans without changing selected vertex");
        mesh.Rotate(); Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 0
            && selected.Height == .3 && mesh.SelectedVertexVisible, "rotation reprojects the same original vertex identity");
        points.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(!mesh.VerticesVisible && mesh.TryGetSelectedVertex(out selected) && !mesh.SelectedVertexVisible
            && !ctx.EllipseRecords.Exists(e => e.HasPen && e.Color.R == 0xFF && e.Color.G == 0xD8),
            "point toggle hides the selection without changing original identity");
        points.FakeClick(); Check(mesh.SelectedVertexVisible, "restoring points restores the same selection if in view");
        var overlap = new NativeHeightMesh(new double[2, 2]); mesh.SetMesh(overlap);
        Check(!mesh.TryGetSelectedVertex(out selected), "new mesh snapshot clears stale selected identity");
        mesh.ApplyPreset(NativeMeshPreset.Front); ctx = new DrawingContext(); mesh.FakeRender(ctx); plot = PlotRecord(ctx).Rect;
        scale = Math.Min(plot.Width, plot.Height) * .28 * mesh.View.Zoom;
        x = plot.Left + plot.Width * (.5 + mesh.View.PanX) - scale; y = plot.Top + plot.Height * (.52 + mesh.View.PanY);
        mesh.FakeDown(Down(x, y)); mesh.FakeUp(Up(x, y));
        Check(!mesh.TryGetSelectedVertex(out selected) && mesh.PickMessage.Contains("ambiguous")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text) && ((TextBlock)e).Text.Contains("ambiguous")),
            "front-view overlap reports ambiguity instead of inferring which point is nearer in depth");
        x = plot.Left + 20; y = plot.Bottom - 40; mesh.FakeDown(Down(x, y)); mesh.FakeUp(Up(x, y));
        Check(mesh.PickMessage.Contains("axes overlay") && !mesh.TryGetSelectedVertex(out selected),
            "opaque axes inset cannot select an underlying hidden point");
    }
    private static void MeshNeighborUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var points = FindButton(all, "3D points: OFF"); var rowPrev = FindButton(all, "3D row -"); var rowNext = FindButton(all, "3D row +");
        var colPrev = FindButton(all, "3D col -"); var colNext = FindButton(all, "3D col +");
        Check(mesh != null && chart != null && points != null && rowPrev != null && rowNext != null && colPrev != null && colNext != null
            && !rowPrev.IsEnabled && !rowNext.IsEnabled && !colPrev.IsEnabled && !colNext.IsEnabled,
            "3D adjacent-index controls are disabled without an explicitly selected vertex");
        if (mesh == null || chart == null || points == null || rowPrev == null || rowNext == null || colPrev == null || colNext == null) return;
        mesh.FakeResize(900, 340); chart.FakeResize(900, 480); var view2D = chart.Viewport;
        var data = new NativeHeightMesh(new double[,] { { -.8, double.NaN, .2 }, { .3, .9, .1 }, { -.4, 0, .5 } });
        mesh.SetMesh(data); points.FakeClick(); mesh.ApplyPreset(NativeMeshPreset.Top);
        var ctx = new DrawingContext(); mesh.FakeRender(ctx); var plot = PlotRecord(ctx).Rect;
        var projected = NativeMeshProjection.Build(data, mesh.View.Yaw, mesh.View.Pitch); NativeMeshVertex source = default(NativeMeshVertex);
        for (int i = 0; i < projected.VertexCount; i++) if (projected.VertexAt(i).Row == 1 && projected.VertexAt(i).Column == 1) source = projected.VertexAt(i);
        double scale = Math.Min(plot.Width, plot.Height) * .28 * mesh.View.Zoom;
        double x = plot.Left + plot.Width * (.5 + mesh.View.PanX) + scale * source.X;
        double y = plot.Top + plot.Height * (.52 + mesh.View.PanY) + scale * source.Y;
        mesh.FakeDown(Down(x, y)); mesh.FakeUp(Up(x, y)); NativeMeshVertex selected;
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 1
            && rowPrev.IsEnabled && rowNext.IsEnabled && colPrev.IsEnabled && colNext.IsEnabled,
            "a finite original 3D vertex enables its four in-bounds neighbors");
        var before = mesh.View; mesh.FakeDown(Down(x, y)); rowPrev.FakeClick();
        Check(!mesh.IsMouseCaptured && mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 1
            && mesh.PickMessage.Contains("r0 c1") && mesh.PickMessage.Contains("UNKNOWN")
            && mesh.PickMessage.Contains("selection unchanged") && mesh.View.Yaw == before.Yaw && mesh.View.Pitch == before.Pitch
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("r0 c1") && ((TextBlock)e).Text.Contains("Selected r1 c1")),
            "unknown neighbor cancels drag, reports the target and retains the selected original vertex");
        colNext.FakeClick();
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 2 && selected.Height == .1
            && mesh.PickMessage.Length == 0 && !colNext.IsEnabled && mesh.View.Yaw == before.Yaw && mesh.View.Pitch == before.Pitch
            && SameView(view2D, chart.Viewport),
            "finite column step clears warning, respects boundary and preserves camera plus independent 2D view");
        rowNext.FakeClick();
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 2 && selected.Column == 2 && selected.Height == .5
            && !rowNext.IsEnabled && !colNext.IsEnabled && !mesh.MoveSelectedVertex(1, 0) && !mesh.MoveSelectedVertex(1, 1)
            && !mesh.MoveSelectedVertex(int.MinValue, 0), "3D vertex navigation never wraps or accepts non-cardinal/extreme movement");
        points.FakeClick();
        Check(!rowPrev.IsEnabled && !colPrev.IsEnabled && !mesh.MoveSelectedVertex(-1, 0)
            && mesh.TryGetSelectedVertex(out selected) && selected.Row == 2 && selected.Column == 2,
            "hiding points disables index navigation without destroying the original selection");
        points.FakeClick(); rowPrev.FakeClick();
        Check(mesh.TryGetSelectedVertex(out selected) && selected.Row == 1 && selected.Column == 2,
            "restoring points resumes movement from the same selected grid identity");
        mesh.SetMesh(data);
        Check(!mesh.TryGetSelectedVertex(out selected) && !rowPrev.IsEnabled && !rowNext.IsEnabled
            && !colPrev.IsEnabled && !colNext.IsEnabled && SameView(view2D, chart.Viewport),
            "replacing the 3D snapshot clears navigation identity without affecting 2D");
    }

}
