// Exercises scroll/button wiring and drawing commands, not actual WPF layout.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void MeshUiTests()
    {
        var lab = new NativeChartLabWindow();
        var scroll = lab.Content as ScrollViewer;
        Check(scroll != null && scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto,
            "lab uses an auto-vertical scroll host");
        if (scroll == null) return;
        var page = scroll.Content as StackPanel;
        Check(page != null && page.Children.Count == 3 && page.Children[0] is Grid,
            "main lab precedes a separate 3D section");
        if (page == null || page.Children.Count != 3 || !(page.Children[0] is Grid)) return;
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
        Check(scroll.ScrolledToEnd, "3D jump requests scroll to lower section");
        Check(all.Exists(x => x is TextBlock && !string.IsNullOrEmpty(((TextBlock)x).Text)
            && ((TextBlock)x).Text.Contains("not STFT, board data, or a measurement")), "3D demo states its synthetic scope");
        mesh.FakeResize(900, 340); var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.SegmentCount > 1900 && ctx.Lines.Count == mesh.SegmentCount
            && ctx.Lines.Exists(x => x.Color.R == 0x57 && x.Color.G == 0xD5)
            && ctx.Lines.Exists(x => x.Color.R == 0x49 && x.Color.G == 0x8B)
            && ctx.ClipDepth == 0 && !ctx.NonFinitePoint, "3D draws bounded, colored and clipped finite adjacent edges");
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
        mesh.FakeResize(30, 20); var tiny = new DrawingContext(); mesh.FakeRender(tiny);
        Check(tiny.Lines.Count == 0 && !tiny.NonFinitePoint, "3D safely skips an unusable tiny surface");
    }
}
