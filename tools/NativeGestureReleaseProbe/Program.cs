// Actual Native handlers with synthetic data and fake-WPF dispatch only.
using System;
using System.Windows;
using System.Windows.Input;
using Enf.OcsFFT.Charting.Native;

internal static class NativeGestureReleaseProbe
{
    private static int pass, fail;
    private static void Check(string name, Func<bool> test)
    {
        bool ok = false;
        try { ok = test(); } catch (Exception ex) { Console.WriteLine("  " + ex.GetType().Name + ": " + ex.Message); }
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-8 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b))); }
    private static bool Same(NativeViewport a, NativeViewport b)
    { return Near(a.XMin, b.XMin) && Near(a.XMax, b.XMax) && Near(a.YMin, b.YMin) && Near(a.YMax, b.YMax); }
    private static bool SameMesh(NativeMeshView a, NativeMeshView b)
    { return Near(a.Yaw, b.Yaw) && Near(a.Pitch, b.Pitch) && Near(a.Zoom, b.Zoom) && Near(a.PanX, b.PanX) && Near(a.PanY, b.PanY); }
    private static MouseButtonEventArgs Down(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), LeftButton = MouseButtonState.Pressed }; }
    private static MouseButtonEventArgs Up(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), LeftButton = MouseButtonState.Released }; }
    private static MouseButtonEventArgs RDown(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Pressed }; }
    private static MouseButtonEventArgs RUp(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Released }; }
    private static MouseEventArgs Move(double x, double y)
    { return new MouseEventArgs { Position = new Point(x, y), LeftButton = MouseButtonState.Pressed }; }
    private static MouseEventArgs RMove(double x, double y)
    { return new MouseEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Pressed }; }
    private const double X = 412, Y = 149, PW = 796, PH = 278, MX = 411, MY = 170, MW = 798, MH = 316;
    private static NativeHeatmap Map()
    { return new NativeHeatmap(new[] { 0.0, 1, 2, 3 }, new[] { 0.0, 100, 200 }, new double[,] { { -10, -20, -30 }, { -40, double.NaN, -60 } }); }
    private static NativeHeatmapSurface Heat(NativeHeatmap map)
    { var h = new NativeHeatmapSurface(); h.FakeResize(900, 320); h.SetData(map); return h; }
    private static NativeHeatmapSliceSurface Slice(NativeHeatmap map)
    { var s = new NativeHeatmapSliceSurface(); s.FakeResize(900, 320); s.SetColumn(new NativeHeatmapColumn(map, 1)); return s; }
    private static NativeHeightMesh Grid()
    { return new NativeHeightMesh(new double[,] { { 0, .2, .3 }, { -.5, double.NaN, .8 }, { .2, .4, .6 } }); }
    private static NativeMeshSurface Mesh(NativeHeightMesh grid)
    { var m = new NativeMeshSurface(); m.FakeResize(900, 340); m.SetMesh(grid); return m; }

    private static void HeatTests()
    {
        Check("heat release-only left pan uses both final coordinates", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); var up = Up(X + 60, Y + 40); h.FakeUp(up);
            return up.Handled && !h.IsMouseCaptured && Near(h.Viewport.XMin, v.XMin - 60 / PW * v.XSpan)
                && Near(h.Viewport.YMin, v.YMin + 40 / PH * v.YSpan) && h.SelectedRow == -1; });
        Check("heat release-only right/up zoom uses final coordinates", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeRightDown(RDown(X, Y)); h.FakeRightUp(RUp(X + 120, Y - 120));
            return !h.IsMouseCaptured && Near(h.Viewport.XSpan, v.XSpan * Math.Exp(-.5)) && Near(h.Viewport.YSpan, v.YSpan * Math.Exp(-.5)); });
        Check("heat final release supersedes an earlier move", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeMove(Move(X + 15, Y + 10)); h.FakeUp(Up(X + 70, Y + 50));
            return Near(h.Viewport.XMin, v.XMin - 70 / PW * v.XSpan) && Near(h.Viewport.YMin, v.YMin + 50 / PH * v.YSpan); });
        Check("heat drag returning to press restores view without a click", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeMove(Move(X + 30, Y + 20)); h.FakeUp(Up(X, Y));
            return Same(v, h.Viewport) && h.SelectedRow == -1 && h.SelectedColumn == -1; });
        Check("heat final single-axis movement is applied", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeMove(Move(X + 20, Y + 20)); h.FakeUp(Up(X + 50, Y + 20));
            return Near(h.Viewport.XMin, v.XMin - 50 / PW * v.XSpan) && Near(h.Viewport.YMin, v.YMin + 20 / PH * v.YSpan); });
        Check("heat final single vertical movement is applied", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeMove(Move(X + 20, Y + 20)); h.FakeUp(Up(X + 20, Y + 50));
            return Near(h.Viewport.XMin, v.XMin - 20 / PW * v.XSpan) && Near(h.Viewport.YMin, v.YMin + 50 / PH * v.YSpan); });
        Check("heat equal move and release publish navigation only once", () => {
            var h = Heat(Map()); int count = 0; h.ViewChanged += delegate { count++; }; h.FakeDown(Down(X, Y));
            h.FakeMove(Move(X + 30, Y + 20)); h.FakeUp(Up(X + 30, Y + 20)); return count == 1; });
        Check("heat four-pixel release is a drag, not a click", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeUp(Up(X + 4, Y));
            return h.SelectedRow == -1 && Near(h.Viewport.XMin, v.XMin - 4 / PW * v.XSpan); });
        Check("heat click still selects the original unknown cell", () => {
            var map = Map(); var h = Heat(map); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeUp(Up(X, Y));
            return Same(v, h.Viewport) && h.SelectedRow == 1 && h.SelectedColumn == 1 && double.IsNaN(map.LevelAt(1, 1)); });
        Check("heat lost capture refuses stale final release", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); h.FakeLostCapture(); h.FakeUp(Up(X + 60, Y + 40));
            return !h.IsMouseCaptured && Same(v, h.Viewport) && h.SelectedRow == -1; });
        Check("heat wrong button release leaves the original gesture alive", () => {
            var h = Heat(Map()); var v = h.Viewport; h.FakeDown(Down(X, Y)); var wrong = RUp(X + 60, Y + 40); h.FakeRightUp(wrong);
            bool kept = h.IsMouseCaptured && !wrong.Handled; h.FakeUp(Up(X + 60, Y + 40));
            return kept && !h.IsMouseCaptured && !Same(v, h.Viewport); });
        Check("heat final callback replacement does not cancel new gesture", () => {
            var h = Heat(Map()); var replacement = Map(); bool changed = false;
            h.ViewChanged += delegate { if (!changed) { changed = true; h.SetData(replacement); h.FakeDown(Down(X, Y)); } };
            h.FakeDown(Down(X, Y)); h.FakeUp(Up(X + 60, Y + 40)); bool kept = changed && h.IsMouseCaptured && ReferenceEquals(h.Data, replacement);
            var v = h.Viewport; h.FakeUp(Up(X - 40, Y - 20)); return kept && !h.IsMouseCaptured && !Same(v, h.Viewport); });
        Check("heat move callback does not overwrite the new gesture position", () => {
            var h = Heat(Map()); var replacement = Map(); bool changed = false;
            h.ViewChanged += delegate { if (!changed) { changed = true; h.SetData(replacement); h.FakeDown(Down(X, Y)); } };
            h.FakeDown(Down(X, Y)); h.FakeMove(Move(X + 60, Y + 40)); bool kept = changed && h.IsMouseCaptured;
            var v = h.Viewport; h.FakeUp(Up(X + 60, Y + 40)); return kept && !Same(v, h.Viewport) && !h.IsMouseCaptured; });
        Check("heat lost-capture callback fit prevents stale click", () => {
            var h = Heat(Map()); bool called = false; h.FakeDown(Down(X, Y));
            h.FakeLostCaptureCallback = delegate { if (!called) { called = true; h.FitView(); } }; h.FakeUp(Up(X, Y));
            return called && h.SelectedRow == -1 && h.SelectedColumn == -1; });
        Check("heat selection callback may start a new gesture", () => {
            var h = Heat(Map()); bool started = false;
            h.ViewChanged += delegate { if (!started && h.SelectedRow >= 0) { started = true; h.FakeDown(Down(X, Y)); } };
            h.FakeDown(Down(X, Y)); h.FakeUp(Up(X, Y)); bool kept = started && h.IsMouseCaptured;
            var v = h.Viewport; h.FakeUp(Up(X + 30, Y + 15)); return kept && !h.IsMouseCaptured && !Same(v, h.Viewport); });
        Check("heat release does not change supplied levels or gap", () => {
            var map = Map(); var h = Heat(map); h.FakeRightDown(RDown(X, Y)); h.FakeRightUp(RUp(X + 100, Y - 80));
            return ReferenceEquals(h.Data, map) && map.LevelAt(0, 0) == -10 && double.IsNaN(map.LevelAt(1, 1)); });
    }
    private static void SliceTests()
    {
        Check("slice release-only left pan uses both final coordinates", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeUp(Up(X + 60, Y + 40));
            return !s.IsMouseCaptured && Near(s.Viewport.XMin, v.XMin - 60 / PW * v.XSpan) && Near(s.Viewport.YMin, v.YMin + 40 / PH * v.YSpan); });
        Check("slice release-only right/up zoom uses final coordinates", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeRightDown(RDown(X, Y)); s.FakeRightUp(RUp(X + 120, Y - 120));
            return !s.IsMouseCaptured && Near(s.Viewport.XSpan, v.XSpan * Math.Exp(-.5)) && Near(s.Viewport.YSpan, v.YSpan * Math.Exp(-.5)); });
        Check("slice final release supersedes an earlier move", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeMove(Move(X + 15, Y + 10)); s.FakeUp(Up(X + 70, Y + 50));
            return Near(s.Viewport.XMin, v.XMin - 70 / PW * v.XSpan) && Near(s.Viewport.YMin, v.YMin + 50 / PH * v.YSpan); });
        Check("slice drag returning to press restores view", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeMove(Move(X + 30, Y + 20)); s.FakeUp(Up(X, Y)); return Same(v, s.Viewport); });
        Check("slice final single-axis movement is applied", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeMove(Move(X + 20, Y + 20)); s.FakeUp(Up(X + 50, Y + 20));
            return Near(s.Viewport.XMin, v.XMin - 50 / PW * v.XSpan) && Near(s.Viewport.YMin, v.YMin + 20 / PH * v.YSpan); });
        Check("slice final single vertical movement is applied", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeMove(Move(X + 20, Y + 20)); s.FakeUp(Up(X + 20, Y + 50));
            return Near(s.Viewport.XMin, v.XMin - 20 / PW * v.XSpan) && Near(s.Viewport.YMin, v.YMin + 50 / PH * v.YSpan); });
        Check("slice equal move and release publish navigation only once", () => {
            var s = Slice(Map()); int count = 0; s.ViewChanged += delegate { count++; }; s.FakeDown(Down(X, Y));
            s.FakeMove(Move(X + 30, Y + 20)); s.FakeUp(Up(X + 30, Y + 20)); return count == 1; });
        Check("slice four-pixel release is a drag", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeUp(Up(X + 4, Y));
            return Near(s.Viewport.XMin, v.XMin - 4 / PW * v.XSpan); });
        Check("slice lost capture refuses stale final release", () => {
            var s = Slice(Map()); var v = s.Viewport; s.FakeDown(Down(X, Y)); s.FakeLostCapture(); s.FakeUp(Up(X + 60, Y + 40));
            return !s.IsMouseCaptured && Same(v, s.Viewport); });
        Check("slice final callback replacement does not cancel new gesture", () => {
            var s = Slice(Map()); var replacement = Map(); bool changed = false;
            s.ViewChanged += delegate { if (!changed) { changed = true; s.SetColumn(new NativeHeatmapColumn(replacement, 1)); s.FakeDown(Down(X, Y)); } };
            s.FakeDown(Down(X, Y)); s.FakeUp(Up(X + 60, Y + 40)); bool kept = changed && s.IsMouseCaptured && ReferenceEquals(s.Column.Map, replacement);
            var v = s.Viewport; s.FakeUp(Up(X - 40, Y - 20)); return kept && !s.IsMouseCaptured && !Same(v, s.Viewport); });
        Check("slice move callback does not overwrite the new gesture position", () => {
            var s = Slice(Map()); var replacement = Map(); bool changed = false;
            s.ViewChanged += delegate { if (!changed) { changed = true; s.SetColumn(new NativeHeatmapColumn(replacement, 1)); s.FakeDown(Down(X, Y)); } };
            s.FakeDown(Down(X, Y)); s.FakeMove(Move(X + 60, Y + 40)); bool kept = changed && s.IsMouseCaptured;
            var v = s.Viewport; s.FakeUp(Up(X + 60, Y + 40)); return kept && !Same(v, s.Viewport) && !s.IsMouseCaptured; });
        Check("slice released zoom preserves the selected column and gap", () => {
            var map = Map(); var s = Slice(map); var c = s.Column; s.FakeRightDown(RDown(X, Y)); s.FakeRightUp(RUp(X + 100, Y - 80));
            return ReferenceEquals(c, s.Column) && ReferenceEquals(c.Map, map) && c.Column == 1 && c.GapCount == 1 && double.IsNaN(c.LevelAt(1)); });
    }
    private static void MeshTests()
    {
        Check("mesh release-only left pan uses both final coordinates", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeUp(Up(MX + 60, MY + 40));
            return !m.IsMouseCaptured && Near(m.View.PanX, v.PanX + 60 / MW) && Near(m.View.PanY, v.PanY + 40 / MH); });
        Check("mesh release-only right/up zoom uses final coordinates", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeRightDown(RDown(MX, MY)); m.FakeRightUp(RUp(MX + 120, MY - 120));
            return !m.IsMouseCaptured && Near(m.View.Zoom, v.Zoom * Math.Exp(.5)); });
        Check("mesh final release supersedes an earlier move", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeMove(Move(MX + 15, MY + 10)); m.FakeUp(Up(MX + 70, MY + 50));
            return Near(m.View.PanX, v.PanX + 70 / MW) && Near(m.View.PanY, v.PanY + 50 / MH); });
        Check("mesh drag returning to press restores view", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeMove(Move(MX + 30, MY + 20)); m.FakeUp(Up(MX, MY)); return SameMesh(v, m.View); });
        Check("mesh final single-axis movement is applied", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeMove(Move(MX + 20, MY + 20)); m.FakeUp(Up(MX + 50, MY + 20));
            return Near(m.View.PanX, v.PanX + 50 / MW) && Near(m.View.PanY, v.PanY + 20 / MH); });
        Check("mesh final single vertical movement is applied", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeMove(Move(MX + 20, MY + 20)); m.FakeUp(Up(MX + 20, MY + 50));
            return Near(m.View.PanX, v.PanX + 20 / MW) && Near(m.View.PanY, v.PanY + 50 / MH); });
        Check("mesh equal move and release publish navigation only once", () => {
            var m = Mesh(Grid()); int count = 0; m.ViewChanged += delegate { count++; }; m.FakeDown(Down(MX, MY));
            m.FakeMove(Move(MX + 30, MY + 20)); m.FakeUp(Up(MX + 30, MY + 20)); return count == 1; });
        Check("mesh four-pixel release is a drag", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeUp(Up(MX + 4, MY));
            return Near(m.View.PanX, v.PanX + 4 / MW); });
        Check("mesh release-only rotation rebuilds the final view", () => {
            var m = Mesh(Grid()); m.ToggleDragMode(); var v = m.View; int segments = m.SegmentCount;
            m.FakeDown(Down(MX, MY)); m.FakeUp(Up(MX + 60, MY + 40));
            return Near(m.View.Yaw, v.Yaw + 21) && Near(m.View.Pitch, v.Pitch - 10) && m.SegmentCount == segments; });
        Check("mesh lost capture refuses stale final release", () => {
            var m = Mesh(Grid()); var v = m.View; m.FakeDown(Down(MX, MY)); m.FakeLostCapture(); m.FakeUp(Up(MX + 60, MY + 40));
            return !m.IsMouseCaptured && SameMesh(v, m.View); });
        Check("mesh final callback replacement does not cancel new gesture", () => {
            var m = Mesh(Grid()); bool changed = false;
            m.ViewChanged += delegate { if (!changed) { changed = true; m.SetMesh(Grid()); m.FakeDown(Down(MX, MY)); } };
            m.FakeDown(Down(MX, MY)); m.FakeUp(Up(MX + 60, MY + 40)); bool kept = changed && m.IsMouseCaptured;
            var v = m.View; m.FakeUp(Up(MX - 40, MY - 20)); return kept && !m.IsMouseCaptured && !SameMesh(v, m.View); });
        Check("mesh move callback does not overwrite the new gesture position", () => {
            var m = Mesh(Grid()); bool changed = false;
            m.ViewChanged += delegate { if (!changed) { changed = true; m.SetMesh(Grid()); m.FakeDown(Down(MX, MY)); } };
            m.FakeDown(Down(MX, MY)); m.FakeMove(Move(MX + 60, MY + 40)); bool kept = changed && m.IsMouseCaptured;
            var v = m.View; m.FakeUp(Up(MX + 60, MY + 40)); return kept && !SameMesh(v, m.View) && !m.IsMouseCaptured; });
        Check("mesh lost-capture reset prevents stale pick", () => {
            var m = Mesh(Grid()); m.ToggleVertices(); bool called = false; m.FakeDown(Down(MX, MY));
            m.FakeLostCaptureCallback = delegate { if (!called) { called = true; m.ResetView(); } }; m.FakeUp(Up(MX, MY));
            NativeMeshVertex vertex; return called && m.PickMessage == "" && !m.TryGetSelectedVertex(out vertex); });
        Check("mesh lost-capture drag-mode change prevents stale pick", () => {
            var m = Mesh(Grid()); m.ToggleVertices(); bool called = false; m.FakeDown(Down(MX, MY));
            m.FakeLostCaptureCallback = delegate { if (!called) { called = true; m.ToggleDragMode(); } }; m.FakeUp(Up(MX, MY));
            NativeMeshVertex vertex; return called && m.RotateOnLeftDrag && m.PickMessage == "" && !m.TryGetSelectedVertex(out vertex); });
        Check("mesh hiding vertices during release prevents stale pick", () => {
            var m = Mesh(Grid()); m.ToggleVertices(); bool called = false; m.FakeDown(Down(MX, MY));
            m.FakeLostCaptureCallback = delegate { if (!called) { called = true; m.ToggleVertices(); } }; m.FakeUp(Up(MX, MY));
            NativeMeshVertex vertex; return called && !m.VerticesVisible && m.PickMessage == "" && !m.TryGetSelectedVertex(out vertex); });
        Check("mesh changing axes during release prevents stale pick", () => {
            var m = Mesh(Grid()); m.ToggleVertices(); bool called = false; m.FakeDown(Down(MX, MY));
            m.FakeLostCaptureCallback = delegate { if (!called) { called = true; m.ToggleAxes(); } }; m.FakeUp(Up(MX, MY));
            NativeMeshVertex vertex; return called && !m.AxesVisible && m.PickMessage == "" && !m.TryGetSelectedVertex(out vertex); });
        Check("mesh release preserves source heights and missing vertex", () => {
            var grid = Grid(); var m = Mesh(grid); int segments = m.SegmentCount, vertices = m.FiniteVertexCount;
            m.FakeRightDown(RDown(MX, MY)); m.FakeRightUp(RUp(MX + 100, MY - 80));
            return grid.HeightAt(0, 1) == .2 && double.IsNaN(grid.HeightAt(1, 1)) && m.SegmentCount == segments && m.FiniteVertexCount == vertices; });
    }
    private static int Main()
    {
        HeatTests(); SliceTests(); MeshTests();
        Console.WriteLine("NATIVE RELEASE: " + pass + " passed / " + fail + " failed; fake WPF, synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
