// Bounded camera math only: no WPF, GPU, hardware or performance measurement.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void MeshViewTests()
    {
        NativeMeshAxes axes;
        Check(!NativeMeshAxes.TryCreate(double.NaN, 42, out axes) && !NativeMeshAxes.TryCreate(181, 42, out axes)
            && !NativeMeshAxes.TryCreate(0, -1, out axes) && !NativeMeshAxes.TryCreate(0, 91, out axes)
            && NativeMeshAxes.TryCreate(0, 0, out axes) && Near(axes.Xx, 1) && Near(axes.Xy, 0)
            && Near(axes.Yx, 0) && Near(axes.Yy, 0) && Near(axes.Zx, 0) && Near(axes.Zy, -1),
            "orientation basis rejects invalid angles and retains edge-on zero vectors");
        var flat = new NativeHeightMesh(new double[,] { { 0, 0 }, { 0, 0 } });
        var high = new NativeHeightMesh(new double[,] { { 1, 1 }, { 1, 1 } });
        var axisRng = new Random(377); bool axisOracle = true;
        for (int i = 0; i < 2000; i++)
        {
            double azimuth = axisRng.NextDouble() * 360 - 180, elevation = axisRng.NextDouble() * 90;
            if (!NativeMeshAxes.TryCreate(azimuth, elevation, out axes)) { axisOracle = false; continue; }
            var p0 = NativeMeshProjection.Build(flat, azimuth, elevation);
            var p1 = NativeMeshProjection.Build(high, azimuth, elevation);
            NativeMeshLine alongX = p0.LineAt(0), alongY = p0.LineAt(1), raised = p1.LineAt(0);
            axisOracle &= Near(axes.Xx, (alongX.X1 - alongX.X0) * .5)
                && Near(axes.Xy, (alongX.Y1 - alongX.Y0) * .5)
                && Near(axes.Yx, (alongY.X1 - alongY.X0) * .5)
                && Near(axes.Yy, (alongY.Y1 - alongY.Y0) * .5)
                && Near(axes.Zx, raised.X0 - alongX.X0) && Near(axes.Zy, raised.Y0 - alongX.Y0);
        }
        Check(axisOracle, "2000 orientation bases match independent mesh edge and height displacement projections");
        Check(typeof(NativeMeshView).GetMethod("TryPreset") != null,
            "bounded 3D view exposes explicit orthographic presets");
        NativeMeshView start = NativeMeshView.Initial, next;
        NativeMeshView custom;
        bool customOk = NativeMeshView.TryCreate(25, 30, 2, .3, -.4, out custom);
        Check(customOk && NativeMeshView.TryPreset(custom, NativeMeshPreset.Top, out next)
            && next.Yaw == 0 && next.Pitch == 90 && next.Zoom == 2 && next.PanX == .3 && next.PanY == -.4
            && NativeMeshView.TryPreset(custom, NativeMeshPreset.Front, out next)
            && next.Yaw == 0 && next.Pitch == 0 && next.Zoom == 2 && next.PanX == .3 && next.PanY == -.4
            && NativeMeshView.TryPreset(custom, NativeMeshPreset.Side, out next)
            && next.Yaw == 90 && next.Pitch == 0 && next.Zoom == 2 && next.PanX == .3 && next.PanY == -.4
            && NativeMeshView.TryPreset(custom, NativeMeshPreset.Oblique, out next)
            && next.Yaw == start.Yaw && next.Pitch == start.Pitch && next.Zoom == 2 && next.PanX == .3 && next.PanY == -.4,
            "four direction presets change angles only and preserve bounded pan and zoom");
        Check(!NativeMeshView.TryPreset(custom, (NativeMeshPreset)99, out next)
            && next.Yaw == custom.Yaw && next.Pitch == custom.Pitch && next.Zoom == custom.Zoom
            && !NativeMeshView.TryPreset(default(NativeMeshView), NativeMeshPreset.Top, out next) && !next.IsValid,
            "unknown preset or invalid starting camera is rejected without publishing partial state");
        NativeMeshAxes topAxes, frontAxes, sideAxes;
        Check(NativeMeshAxes.TryCreate(0, 90, out topAxes) && Near(topAxes.Xx, 1) && Near(topAxes.Yy, 1) && Near(topAxes.Zy, 0)
            && NativeMeshAxes.TryCreate(0, 0, out frontAxes) && Near(frontAxes.Xx, 1) && Near(frontAxes.Yx, 0)
            && Near(frontAxes.Yy, 0) && Near(frontAxes.Zy, -1)
            && NativeMeshAxes.TryCreate(90, 0, out sideAxes) && Near(sideAxes.Xx, 0) && Near(sideAxes.Xy, 0)
            && Near(sideAxes.Yx, -1) && Near(sideAxes.Zy, -1),
            "top X/Y, front X/Z and side minus-Y/Z presets have truthful edge-on directions");
        bool presetOracle = true; var presetRng = new Random(383);
        for (int i = 0; i < 1000; i++)
        {
            NativeMeshView input; double zoom = .25 + presetRng.NextDouble() * 7.75;
            double px = presetRng.NextDouble() * 64 - 32, py = presetRng.NextDouble() * 64 - 32;
            if (!NativeMeshView.TryCreate(presetRng.NextDouble() * 360 - 180, presetRng.NextDouble() * 90, zoom, px, py, out input))
            { presetOracle = false; continue; }
            foreach (NativeMeshPreset preset in new[] { NativeMeshPreset.Oblique, NativeMeshPreset.Top, NativeMeshPreset.Front, NativeMeshPreset.Side })
            {
                double yaw = preset == NativeMeshPreset.Oblique ? -35 : preset == NativeMeshPreset.Side ? 90 : 0;
                double pitch = preset == NativeMeshPreset.Oblique ? 42 : preset == NativeMeshPreset.Top ? 90 : 0;
                presetOracle &= NativeMeshView.TryPreset(input, preset, out next) && next.Yaw == yaw && next.Pitch == pitch
                    && next.Zoom == zoom && next.PanX == px && next.PanY == py;
            }
        }
        Check(presetOracle, "4000 preset transitions retain exact bounded pan and zoom over varied cameras");
        Check(start.IsValid && Near(start.Yaw, -35) && Near(start.Pitch, 42) && Near(start.Zoom, 1)
            && Near(start.PanX, 0) && Near(start.PanY, 0) && Near(NativeMeshView.MinZoom, .25)
            && Near(NativeMeshView.MaxZoom, 8) && Near(NativeMeshView.MaxPan, 32), "mesh camera has bounded initial view");
        Check(!default(NativeMeshView).IsValid
            && !NativeMeshView.TryCreate(0, 0, 0, 0, 0, out next)
            && !NativeMeshView.TryCreate(181, 0, 1, 0, 0, out next)
            && !NativeMeshView.TryCreate(0, 91, 1, 0, 0, out next)
            && !NativeMeshView.TryCreate(0, 1, 1, double.NaN, 0, out next)
            && !NativeMeshView.TryCreate(0, 1, 1, 33, 0, out next), "camera refuses invalid angles, zoom, pan and nonfinite values");
        Check(NativeMeshView.TryPan(start, .1, -.2, out next) && Near(next.PanX, .1) && Near(next.PanY, -.2)
            && Near(start.PanX, 0) && Near(next.Yaw, start.Yaw) && Near(next.Zoom, start.Zoom), "pan changes only display translation");
        Check(!NativeMeshView.TryPan(start, double.PositiveInfinity, 0, out next) && Near(next.PanX, start.PanX)
            && !NativeMeshView.TryPan(start, 33, 0, out next) && Near(next.PanX, start.PanX), "unsafe pan is refused without publishing a partial state");
        Check(NativeMeshView.TryRotate(start, 70, -40, out next) && Near(next.Yaw, -10.5) && Near(next.Pitch, 52)
            && Near(next.PanX, 0) && Near(next.Zoom, 1), "drag rotates yaw and pitch without changing pan or zoom");
        Check(NativeMeshView.TryRotate(start, 1000, -1000, out next) && Near(next.Yaw, -45) && Near(next.Pitch, 90)
            && NativeMeshView.TryRotate(start, 0, 1000, out next) && Near(next.Pitch, 0)
            && !NativeMeshView.TryRotate(start, double.NaN, 0, out next), "rotation wraps yaw, clamps pitch and rejects nonfinite drag");
        Check(NativeMeshView.TryZoom(start, .5, .52, 120, -120, out next) && Near(next.Zoom, Math.Exp(.5))
            && Near(next.PanX, 0) && Near(next.PanY, 0), "right/up drag zooms uniformly around press position");
        Check(NativeMeshView.TryZoom(start, .5, .52, 0, -5000, out next) && Near(next.Zoom, NativeMeshView.MaxZoom)
            && NativeMeshView.TryZoom(start, .5, .52, 0, 5000, out next) && Near(next.Zoom, NativeMeshView.MinZoom)
            && !NativeMeshView.TryZoom(start, -.1, .5, 0, 1, out next)
            && !NativeMeshView.TryZoom(start, .5, .5, 0, double.NaN, out next), "zoom stays bounded and rejects bad anchors or nonfinite drags");
        bool correct = true; var rng = new Random(357);
        for (int i = 0; i < 5000; i++)
        {
            double zoom = .5 + rng.NextDouble() * 3, px = rng.NextDouble() * 2 - 1, py = rng.NextDouble() * 2 - 1;
            NativeMeshView view;
            if (!NativeMeshView.TryCreate(rng.NextDouble() * 360 - 180, rng.NextDouble() * 90, zoom, px, py, out view)) { correct = false; continue; }
            double ax = rng.NextDouble(), ay = rng.NextDouble(), dx = rng.NextDouble() * 500 - 250, dy = rng.NextDouble() * 500 - 250;
            double ux = rng.NextDouble() - .5, uy = rng.NextDouble() - .5;
            if (!NativeMeshView.TryZoom(view, ax, ay, dx, dy, out next)) { correct = false; continue; }
            double beforeX = .5 + view.PanX + ux * view.Zoom, beforeY = .52 + view.PanY + uy * view.Zoom;
            double afterX = .5 + next.PanX + ux * next.Zoom, afterY = .52 + next.PanY + uy * next.Zoom;
            double ratio = next.Zoom / view.Zoom;
            if (!Near(afterX, ax + (beforeX - ax) * ratio) || !Near(afterY, ay + (beforeY - ay) * ratio)) correct = false;
        }
        Check(correct, "5000 camera zooms preserve independent press-anchor geometry");
    }
}
