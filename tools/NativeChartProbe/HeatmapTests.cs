// Explicit cell ownership and input validation; not an STFT correctness test.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void HeatmapTests()
    {
        Check(NativeHeatmap.IsValidLevelRange(-110, 0) && NativeHeatmap.IsValidLevelRange(-1000, 1000)
            && NativeHeatmap.IsValidLevelRange(-90.5, -20.25) && NativeHeatmap.IsValidLevelRange(0, .000001)
            && !NativeHeatmap.IsValidLevelRange(double.NaN, 0) && !NativeHeatmap.IsValidLevelRange(-1, double.PositiveInfinity)
            && !NativeHeatmap.IsValidLevelRange(0, 0) && !NativeHeatmap.IsValidLevelRange(1, 0)
            && !NativeHeatmap.IsValidLevelRange(-1001, 0) && !NativeHeatmap.IsValidLevelRange(0, 1001)
            && !NativeHeatmap.IsValidLevelRange(0, .0000001), "heat level range validation is finite, ordered and bounded");
        double[] t = { 0, .1, .6, 1 }, f = { 0, 100, 800 };
        var z = new double[,] { { -100, double.NaN, -50 }, { -80, -60, -40 } };
        var map = new NativeHeatmap(t, f, z);
        t[1] = .2; f[1] = 200; z[0, 1] = -99;
        Check(map.TimeEdge(1) == .1 && map.FrequencyEdge(1) == 100 && double.IsNaN(map.LevelAt(0, 1)),
            "heatmap clones time edges, frequency edges and cell levels");
        int row, col;
        Check(map.TryFindCell(.1, 100, out row, out col) && row == 1 && col == 1,
            "interior edges belong to the cell on their upper side");
        Check(map.TryFindCell(1, 800, out row, out col) && row == 1 && col == 2,
            "final outer edges belong to the final cell");
        Check(map.TryFindCell(.2, 50, out row, out col) && row == 0 && col == 1 && double.IsNaN(map.LevelAt(row, col)),
            "gap cell remains explicitly unknown when selected");
        Check(!map.TryFindCell(-1, 20, out row, out col) && row == -1 && col == -1
            && !map.TryFindCell(.5, double.NaN, out row, out col), "outside and nonfinite cell hits refused");
        Check(Throws(delegate { new NativeHeatmap(null, f, z); })
            && Throws(delegate { new NativeHeatmap(new double[130], f, z); })
            && Throws(delegate { new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0, 2.0 }, new double[1, 1]); }),
            "heatmap null, size and shape errors refused");
        Check(Throws(delegate { new NativeHeatmap(new[] { 0.0, 0.0 }, new[] { 0.0, 1.0 }, new double[1, 1]); })
            && Throws(delegate { new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { -1.0, 1.0 }, new double[1, 1]); })
            && Throws(delegate { new NativeHeatmap(new[] { 0.0, 1e-10 }, new[] { 0.0, 1.0 }, new double[1, 1]); }),
            "invalid edge ordering, negative frequency and tiny domains refused");
        Check(Throws(delegate { new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, new double[,] { { double.PositiveInfinity } }); })
            && Throws(delegate { new NativeHeatmap(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, new double[,] { { 1e10 } }); }),
            "infinite and extreme levels refused");
        var demo = ChartLabSamples.HeatmapDemo(); int missing = 0;
        for (int r = 0; r < demo.Rows; r++) for (int c = 0; c < demo.Columns; c++)
            if (double.IsNaN(demo.LevelAt(r, c))) missing++;
        Check(demo.Rows == 32 && demo.Columns == 48 && demo.Fit.XMax == 1 && demo.Fit.YMax == 24000 && missing == 64,
            "fixture declares 48x32 cells and two full unknown columns");
        var rng = new Random(355); bool correct = true;
        for (int k = 0; k < 2000; k++)
        {
            int nc = rng.Next(1, 32), nr = rng.Next(1, 32);
            var tx = new double[nc + 1]; var fy = new double[nr + 1];
            for (int i = 1; i <= nc; i++) tx[i] = tx[i - 1] + .01 + rng.NextDouble();
            for (int i = 1; i <= nr; i++) fy[i] = fy[i - 1] + .1 + rng.NextDouble() * 100;
            var actual = new NativeHeatmap(tx, fy, new double[nr, nc]);
            double x = rng.NextDouble() * tx[nc], y = rng.NextDouble() * fy[nr];
            int expectedCol = 0, expectedRow = 0;
            while (expectedCol + 1 < nc && tx[expectedCol + 1] <= x) expectedCol++;
            while (expectedRow + 1 < nr && fy[expectedRow + 1] <= y) expectedRow++;
            if (!actual.TryFindCell(x, y, out row, out col) || row != expectedRow || col != expectedCol) correct = false;
            int edgeCol = rng.Next(nc + 1), edgeRow = rng.Next(nr + 1);
            if (!actual.TryFindCell(tx[edgeCol], fy[edgeRow], out row, out col)
                || row != Math.Min(edgeRow, nr - 1) || col != Math.Min(edgeCol, nc - 1)) correct = false;
        }
        Check(correct, "2000 nonuniform heatmap lookups match a linear-search oracle including exact edges");
    }
    private static void HeatmapSelectionProjectionTests()
    {
        var map = new NativeHeatmap(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 2.0 },
            new double[,] { { -10, double.NaN, -20 }, { -30, -40, -50 } });
        NativeHeatmapCellProjection p; NativeViewport view;
        NativeViewport.TryCreate(.25, .75, .25, .75, out view);
        Check(NativeHeatmapCellProjection.TryCreate(map, 0, 0, view, out p)
            && p.X0 == 0 && p.X1 == 1 && p.Y0 == 0 && p.Y1 == 1
            && !p.HasTimeStart && !p.HasTimeEnd && !p.HasFrequencyStart && !p.HasFrequencyEnd,
            "all-clipped cell selection has no invented viewport-edge caps");
        NativeViewport.TryCreate(.5, 2.5, 0, 1, out view);
        Check(NativeHeatmapCellProjection.TryCreate(map, 0, 1, view, out p)
            && p.HasTimeStart && p.HasTimeEnd && p.HasFrequencyStart && p.HasFrequencyEnd
            && double.IsNaN(map.LevelAt(0, 1)), "a missing cell has only its supplied geometric edges and remains unknown");
        Check(!NativeHeatmapCellProjection.TryCreate(null, 0, 0, view, out p)
            && !NativeHeatmapCellProjection.TryCreate(map, -1, 0, view, out p)
            && !NativeHeatmapCellProjection.TryCreate(map, 0, 3, view, out p)
            && !NativeHeatmapCellProjection.TryCreate(map, 1, 0, view, out p),
            "invalid, disjoint and merely touching cells do not project");
        var rng = new Random(399); bool oracle = true;
        for (int n = 0; n < 3000; n++)
        {
            double xmin = rng.NextDouble() * 5 - 1, xmax = xmin + .01 + rng.NextDouble() * 3;
            double ymin = rng.NextDouble() * 4 - 1, ymax = ymin + .01 + rng.NextDouble() * 3;
            NativeViewport.TryCreate(xmin, xmax, ymin, ymax, out view); int row = rng.Next(2), col = rng.Next(3);
            bool expected = Math.Min(col + 1, xmax) > Math.Max(col, xmin) && Math.Min(row + 1, ymax) > Math.Max(row, ymin);
            bool actual = NativeHeatmapCellProjection.TryCreate(map, row, col, view, out p);
            oracle &= actual == expected;
            if (actual) oracle &= Near(p.X0, (Math.Max(col, xmin) - xmin) / (xmax - xmin))
                && Near(p.X1, (Math.Min(col + 1, xmax) - xmin) / (xmax - xmin))
                && Near(p.Y0, (Math.Max(row, ymin) - ymin) / (ymax - ymin))
                && Near(p.Y1, (Math.Min(row + 1, ymax) - ymin) / (ymax - ymin))
                && p.HasTimeStart == (col >= xmin) && p.HasTimeEnd == (col + 1 <= xmax)
                && p.HasFrequencyStart == (row >= ymin) && p.HasFrequencyEnd == (row + 1 <= ymax);
        }
        Check(oracle, "3000 independent STFT-cell intersections retain exact edge flags and normalized coordinates");
    }
    private static bool RefusesCellFit(NativeHeatmap map, int row, int column)
    {
        try { NativeViewport result; return !map.TryCellFit(row, column, out result) && !result.IsValid; }
        catch (Exception) { return false; }
    }
    private static void HeatmapCellFitTests()
    {
        var map = new NativeHeatmap(new[] { 0.0, .1, .6, 1.0 }, new[] { 0.0, 100.0, 800.0 },
            new double[,] { { -100, double.NaN, -50 }, { -80, -60, -40 } });
        NativeViewport view;
        Check(map.TryCellFit(0, 1, out view) && Near(view.XMin, .04) && Near(view.XMax, .66)
            && view.YMin == 0 && Near(view.YMax, 124) && double.IsNaN(map.LevelAt(0, 1)),
            "unknown nonuniform cell fits its exact edges and display context without changing the value");
        Check(map.TryCellFit(1, 2, out view) && view.XMax == 1 && view.XMin <= .6
            && view.YMin == 0 && view.YMax == 800 && view.YMin <= 100,
            "last-cell padding is clamped to page bounds without losing an edge");
        Check(RefusesCellFit(map, -1, 0) && RefusesCellFit(map, 0, -1)
            && RefusesCellFit(map, map.Rows, 0) && RefusesCellFit(map, 0, map.Columns),
            "invalid cell coordinates refuse an output viewport without throwing");
        var tiny = new NativeHeatmap(new[] { 0.0, 1e-14, 1.0 }, new[] { 0.0, 1e-14, 1.0 }, new double[2, 2]);
        Check(tiny.TryCellFit(0, 0, out view) && view.XSpan >= 1e-4 && view.YSpan >= 1e-4
            && view.XMin <= 0 && view.XMax >= 1e-14 && view.YMin <= 0 && view.YMax >= 1e-14,
            "tiny supplied cells use the fit-relative minimum navigation span without invented edges");
        var boundary = new NativeHeatmap(new[] { 0.0, 4.58578166009196 },
            new[] { 0.0, 160.67670528752575, 252.52206776105893 }, new double[2, 1]);
        Check(boundary.TryCellFit(1, 0, out view) && view.YMax == boundary.FrequencyEdge(2),
            "roundoff at the final frequency edge cannot clip or reject the supplied endpoint");
        var rng = new Random(404); bool correct = true;
        for (int trial = 0; trial < 2500; trial++)
        {
            int cols = rng.Next(1, 20), rows = rng.Next(1, 20); var t = new double[cols + 1]; var f = new double[rows + 1];
            for (int c = 1; c <= cols; c++) t[c] = t[c - 1] + .01 + rng.NextDouble();
            for (int r = 1; r <= rows; r++) f[r] = f[r - 1] + .1 + rng.NextDouble() * 100;
            var data = new NativeHeatmap(t, f, new double[rows, cols]); int row = rng.Next(rows), col = rng.Next(cols);
            double xWidth = Math.Min(t[cols], Math.Max((t[col + 1] - t[col]) * 1.24, t[cols] / 10000));
            double yWidth = Math.Min(f[rows], Math.Max((f[row + 1] - f[row]) * 1.24, f[rows] / 10000));
            double xMin = Math.Max(0, Math.Min(t[cols] - xWidth, (t[col] + t[col + 1] - xWidth) * .5));
            double yMin = Math.Max(0, Math.Min(f[rows] - yWidth, (f[row] + f[row + 1] - yWidth) * .5));
            bool ok = data.TryCellFit(row, col, out view);
            correct &= ok && Near(view.XMin, xMin) && Near(view.XMax, xMin + xWidth)
                && Near(view.YMin, yMin) && Near(view.YMax, yMin + yWidth)
                && view.XMin <= t[col] && view.XMax >= t[col + 1]
                && view.YMin <= f[row] && view.YMax >= f[row + 1];
        }
        Check(correct, "2500 nonuniform cell fits match independent bounded-context calculations");
    }

}
