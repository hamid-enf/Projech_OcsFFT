// Orthographic geometry and gap checks only; no actual WPF or GPU.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void MeshTests()
    {
        var grid = new double[3, 4]; grid[1, 1] = double.NaN;
        var mesh = new NativeHeightMesh(grid);
        grid[1, 1] = 0.0;
        Check(double.IsNaN(mesh.HeightAt(1, 1)), "mesh owns immutable height copy");
        Check(Throws(delegate { new NativeHeightMesh(null); })
            && Throws(delegate { new NativeHeightMesh(new double[1, 2]); })
            && Throws(delegate { new NativeHeightMesh(new double[65, 2]); }), "mesh rejects invalid dimensions");
        var invalid = new double[2, 2]; invalid[0, 0] = double.PositiveInfinity;
        Check(Throws(delegate { new NativeHeightMesh(invalid); }), "mesh refuses infinity rather than inventing a value");
        invalid[0, 0] = 1.01;
        Check(Throws(delegate { new NativeHeightMesh(invalid); }), "mesh refuses out-of-range finite height");
        var view = NativeMeshProjection.Build(mesh, 0, 90);
        Check(view.Count == 13, "interior gap suppresses its four incident edges");
        NativeMeshLine first = view.LineAt(0), second = view.LineAt(1);
        Check(first.AlongRows && Near(first.X0, -1) && Near(first.Y0, -1)
            && Near(first.X1, -1.0 / 3.0) && Near(first.Y1, -1), "top-view first row projects from actual grid endpoints");
        Check(!second.AlongRows && Near(second.X0, -1) && Near(second.Y1, 0), "top-view column retains orientation and endpoints");
        var turned = NativeMeshProjection.Build(mesh, 90, 90).LineAt(0);
        Check(Near(turned.X0, 1) && Near(turned.Y0, -1) && Near(turned.X1, 1), "yaw rotates the orthographic grid");
        Check(Throws(delegate { NativeMeshProjection.Build(mesh, double.NaN, 42); })
            && Throws(delegate { NativeMeshProjection.Build(mesh, 181, 42); })
            && Throws(delegate { NativeMeshProjection.Build(mesh, 0, -1); })
            && Throws(delegate { NativeMeshProjection.Build(mesh, 0, 91); }), "nonfinite and unsafe angles refused");
        var maximum = new NativeHeightMesh(new double[64, 64]);
        Check(NativeMeshProjection.Build(maximum, -35, 42).Count == 8064, "64x64 cap bounds output to 8064 edges");
        var demo = ChartLabSamples.MeshDemo();
        Check(demo.Rows == 29 && demo.Columns == 37 && double.IsNaN(demo.HeightAt(11, 19))
            && !double.IsNaN(demo.HeightAt(14, 19)), "fixture gap and dimensions are explicit");

        // Independent direct-edge oracle, including holes, varied sizes and angles.
        var rng = new Random(353); bool valid = true, directionCounts = true; int trials = 0;
        for (int test = 0; test < 1200; test++)
        {
            int rows = rng.Next(2, 17), cols = rng.Next(2, 17);
            var z = new double[rows, cols];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                z[r, c] = rng.Next(6) == 0 ? double.NaN : 2 * rng.NextDouble() - 1;
            double yaw = rng.NextDouble() * 360 - 180, pitch = rng.NextDouble() * 90;
            var projected = NativeMeshProjection.Build(new NativeHeightMesh(z), yaw, pitch);
            int index = 0, rowEdges = 0, columnEdges = 0;
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
            {
                if (double.IsNaN(z[r, c])) continue;
                if (c + 1 < cols && !double.IsNaN(z[r, c + 1]))
                {
                    rowEdges++;
                    valid &= MeshEdgeMatches(projected, ref index, z, r, c, r, c + 1, true, yaw, pitch);
                }
                if (r + 1 < rows && !double.IsNaN(z[r + 1, c]))
                {
                    columnEdges++;
                    valid &= MeshEdgeMatches(projected, ref index, z, r, c, r + 1, c, false, yaw, pitch);
                }
            }
            if (index != projected.Count) valid = false;
            directionCounts &= projected.RowCount == rowEdges && projected.ColumnCount == columnEdges
                && projected.Count == rowEdges + columnEdges;
            trials++;
        }
        Check(valid && trials == 1200, "1200 random mesh projections match direct adjacent-edge oracle");
        Check(directionCounts && trials == 1200, "1200 independent hole-aware grids count X rows and Y columns exactly");
        var empty = NativeMeshProjection.Build(new NativeHeightMesh(new double[,] {
            { double.NaN, double.NaN }, { double.NaN, double.NaN } }), -35, 42);
        Check(empty.Count == 0 && empty.RowCount == 0 && empty.ColumnCount == 0,
            "fully unknown mesh has no edges in either direction");
    }

    private static bool MeshEdgeMatches(NativeMeshProjection projection, ref int index, double[,] z,
        int r0, int c0, int r1, int c1, bool alongRows, double yaw, double pitch)
    {
        if (index >= projection.Count) { index++; return false; }
        NativeMeshLine actual = projection.LineAt(index++);
        double a = yaw * Math.PI / 180.0, b = pitch * Math.PI / 180.0;
        double x0 = 2.0 * c0 / (z.GetLength(1) - 1) - 1, y0 = 2.0 * r0 / (z.GetLength(0) - 1) - 1;
        double x1 = 2.0 * c1 / (z.GetLength(1) - 1) - 1, y1 = 2.0 * r1 / (z.GetLength(0) - 1) - 1;
        return actual.AlongRows == alongRows
            && Near(actual.MeanHeight, (z[r0, c0] + z[r1, c1]) * 0.5)
            && Near(actual.X0, x0 * Math.Cos(a) - y0 * Math.Sin(a))
            && Near(actual.Y0, (x0 * Math.Sin(a) + y0 * Math.Cos(a)) * Math.Sin(b) - z[r0, c0] * Math.Cos(b))
            && Near(actual.X1, x1 * Math.Cos(a) - y1 * Math.Sin(a))
            && Near(actual.Y1, (x1 * Math.Sin(a) + y1 * Math.Cos(a)) * Math.Sin(b) - z[r1, c1] * Math.Cos(b));
    }
    private static void MeshVertexTests()
    {
        var isolatedGrid = new double[,] { { double.NaN, double.NaN, double.NaN },
            { double.NaN, .5, double.NaN }, { double.NaN, double.NaN, double.NaN } };
        var isolated = NativeMeshProjection.Build(new NativeHeightMesh(isolatedGrid), 0, 0);
        Check(isolated.Count == 0 && isolated.VertexCount == 1 && isolated.VertexAt(0).Row == 1
            && isolated.VertexAt(0).Column == 1 && isolated.VertexAt(0).Height == .5
            && Near(isolated.VertexAt(0).X, 0) && Near(isolated.VertexAt(0).Y, -.5),
            "isolated finite vertex is retained without inventing adjacent edges");
        var empty = NativeMeshProjection.Build(new NativeHeightMesh(new double[,] {
            { double.NaN, double.NaN }, { double.NaN, double.NaN } }), 0, 0);
        var full = NativeMeshProjection.Build(new NativeHeightMesh(new double[64, 64]), 0, 90);
        Check(empty.VertexCount == 0 && full.VertexCount == 4096,
            "all missing vertices remain absent and 64x64 point output is bounded");
        var random = new Random(395); bool valid = true;
        for (int trial = 0; trial < 1200; trial++)
        {
            int rows = random.Next(2, 17), cols = random.Next(2, 17);
            var z = new double[rows, cols];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                z[r, c] = random.Next(5) == 0 ? double.NaN : 2 * random.NextDouble() - 1;
            double yaw = random.NextDouble() * 360 - 180, pitch = random.NextDouble() * 90;
            var actual = NativeMeshProjection.Build(new NativeHeightMesh(z), yaw, pitch);
            double a = yaw * Math.PI / 180.0, b = pitch * Math.PI / 180.0; int index = 0;
            for (int row = 0; row < rows; row++) for (int col = 0; col < cols; col++)
            {
                if (double.IsNaN(z[row, col])) continue;
                if (index >= actual.VertexCount) { valid = false; continue; }
                NativeMeshVertex vertex = actual.VertexAt(index++);
                double x = 2.0 * col / (cols - 1) - 1, y = 2.0 * row / (rows - 1) - 1;
                valid &= vertex.Row == row && vertex.Column == col && vertex.Height == z[row, col]
                    && Near(vertex.X, x * Math.Cos(a) - y * Math.Sin(a))
                    && Near(vertex.Y, (x * Math.Sin(a) + y * Math.Cos(a)) * Math.Sin(b) - z[row, col] * Math.Cos(b));
            }
            valid &= index == actual.VertexCount;
        }
        Check(valid, "1200 random projections preserve each finite original vertex, index, height and camera coordinate");
    }
    private static void MeshVertexHitTests()
    {
        var mesh = new NativeHeightMesh(new double[,] { { 0, double.NaN }, { 0, 0 } });
        var top = NativeMeshProjection.Build(mesh, 0, 90); int index;
        Check(top.HitVertex(60, 60, 100, 100, 40, 0, 0, 200, 200, 12, out index) == NativeMeshHit.One
            && index == 0 && top.VertexAt(index).Row == 0 && top.VertexAt(index).Column == 0,
            "3D hit selects the original finite projected vertex, not its unknown neighbour");
        var front = NativeMeshProjection.Build(mesh, 0, 0);
        Check(front.HitVertex(60, 100, 100, 100, 40, 0, 0, 200, 200, 12, out index) == NativeMeshHit.Ambiguous && index == -1,
            "coincident screen projections are ambiguous rather than choosing a depth");
        Check(top.HitVertex(134, 140, 100, 100, 40, 0, 0, 135, 200, 12, out index) == NativeMeshHit.None
            && top.HitVertex(-1, 60, 100, 100, 40, 0, 0, 200, 200, 12, out index) == NativeMeshHit.None
            && top.HitVertex(60, 60, 100, 100, 40, 0, 0, 200, 200, 0, out index) == NativeMeshHit.None
            && top.HitVertex(60, 60, 100, 100, 40, 0, 0, 200, 200, 33, out index) == NativeMeshHit.None
            && top.HitVertex(70, 70, 100, 100, 40, 0, 0, 200, 200, 12, out index) == NativeMeshHit.None,
            "offscreen, outside plot, outside radial distance and invalid-radius hits are refused");
        Check(top.HitVertex(100, 105.2, 100, 100, 5.2, 0, 0, 200, 200, 12, out index) == NativeMeshHit.Ambiguous
            && top.HitVertex(100.3, 105.2, 100, 100, 5.2, 0, 0, 200, 200, 12, out index) == NativeMeshHit.Ambiguous,
            "equidistant and less-than-1-DIP-separated projected neighbours are not selected arbitrarily");
        var z = new double[,] { { -.2, .1, double.NaN, .9, .5 }, { .3, -.4, .7, -.6, -.1 },
            { double.NaN, .4, -.2, .1, .8 }, { .6, .5, -.9, double.NaN, -.4 } };
        var projected = NativeMeshProjection.Build(new NativeHeightMesh(z), 23, 52); var rng = new Random(400); bool oracle = true;
        for (int n = 0; n < 1500; n++)
        {
            double x = rng.NextDouble() * 220 - 10, y = rng.NextDouble() * 220 - 10, radius = 5 + rng.NextDouble() * 20;
            var candidates = new List<KeyValuePair<double, int>>();
            if (x >= 0 && x <= 200 && y >= 0 && y <= 200)
                for (int i = 0; i < projected.VertexCount; i++)
                {
                    var v = projected.VertexAt(i); double px = 100 + 65 * v.X, py = 100 + 65 * v.Y;
                    if (px < 0 || px > 200 || py < 0 || py > 200) continue;
                    double d = Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                    if (d <= radius) candidates.Add(new KeyValuePair<double, int>(d, i));
                }
            candidates.Sort((a, b) => a.Key.CompareTo(b.Key));
            NativeMeshHit expected = candidates.Count == 0 ? NativeMeshHit.None
                : candidates.Count > 1 && candidates[1].Key <= candidates[0].Key + 1.0 ? NativeMeshHit.Ambiguous : NativeMeshHit.One;
            NativeMeshHit actual = projected.HitVertex(x, y, 100, 100, 65, 0, 0, 200, 200, radius, out index);
            oracle &= actual == expected && index == (expected == NativeMeshHit.One ? candidates[0].Value : -1);
        }
        Check(oracle, "1500 screen-space 3D hit queries match sorted-distance and clipping oracle");
    }
    private static NativeMeshNeighbor SafeNeighbor(NativeHeightMesh mesh, int row, int column, int dr, int dc, out int nextRow, out int nextColumn)
    {
        try { return mesh.Neighbor(row, column, dr, dc, out nextRow, out nextColumn); }
        catch (Exception) { nextRow = nextColumn = -999; return (NativeMeshNeighbor)(-1); }
    }
    private static void MeshNeighborTests()
    {
        var values = new double[,] { { 0, double.NaN, .2 }, { .3, .4, .5 }, { -.1, -.2, -.3 } };
        var mesh = new NativeHeightMesh(values); int row, column;
        Check(mesh.Neighbor(1, 1, -1, 0, out row, out column) == NativeMeshNeighbor.Unknown && row == 0 && column == 1
            && double.IsNaN(mesh.HeightAt(row, column)), "3D adjacent unknown is reported at its own index, not promoted or skipped");
        Check(mesh.Neighbor(1, 1, 0, 1, out row, out column) == NativeMeshNeighbor.Finite && row == 1 && column == 2
            && mesh.HeightAt(row, column) == .5, "3D finite neighbor is exactly one original row/column step");
        Check(SafeNeighbor(mesh, 0, 0, -1, 0, out row, out column) == NativeMeshNeighbor.Invalid && row == -1 && column == -1
            && SafeNeighbor(mesh, 1, 1, 1, 1, out row, out column) == NativeMeshNeighbor.Invalid && row == -1 && column == -1
            && SafeNeighbor(mesh, 1, 1, int.MinValue, 0, out row, out column) == NativeMeshNeighbor.Invalid && row == -1 && column == -1
            && SafeNeighbor(mesh, 0, 1, 1, 0, out row, out column) == NativeMeshNeighbor.Invalid && row == -1 && column == -1,
            "3D neighbor refuses wrap, diagonal, extreme delta and unknown starting vertex without throwing");
        var rng = new Random(405); bool correct = true; int queries = 0;
        for (int trial = 0; trial < 180; trial++)
        {
            int rows = rng.Next(2, 16), cols = rng.Next(2, 16); var z = new double[rows, cols];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) z[r, c] = rng.Next(5) == 0 ? double.NaN : rng.Next(-10, 11) / 10.0;
            var snapshot = new NativeHeightMesh(z);
            for (int q = 0; q < 100; q++)
            {
                int r = rng.Next(-1, rows + 1), c = rng.Next(-1, cols + 1), dr = rng.Next(-1, 2), dc = rng.Next(-1, 2);
                bool cardinal = Math.Abs(dr) + Math.Abs(dc) == 1;
                bool start = r >= 0 && r < rows && c >= 0 && c < cols && !double.IsNaN(z[r, c]);
                int nr = r + dr, nc = c + dc;
                bool inside = nr >= 0 && nr < rows && nc >= 0 && nc < cols;
                NativeMeshNeighbor expected = !cardinal || !start || !inside ? NativeMeshNeighbor.Invalid
                    : double.IsNaN(z[nr, nc]) ? NativeMeshNeighbor.Unknown : NativeMeshNeighbor.Finite;
                var actual = SafeNeighbor(snapshot, r, c, dr, dc, out row, out column);
                correct &= actual == expected && (expected == NativeMeshNeighbor.Invalid ? row == -1 && column == -1 : row == nr && column == nc);
                queries++;
            }
        }
        Check(correct && queries == 18000, "18000 3D neighbor queries match an independent index/gap oracle");
    }

}
