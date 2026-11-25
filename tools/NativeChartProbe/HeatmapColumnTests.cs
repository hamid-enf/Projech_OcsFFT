// Explicit heatmap column view; no STFT, interpolation or live acquisition.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void HeatmapColumnTests()
    {
        double[] times = { 0, .3, 1 }, freq = { 0, 10, 100, 800 };
        var levels = new double[,] { { -80, -70 }, { double.NaN, -60 }, { -50, double.NaN } };
        var map = new NativeHeatmap(times, freq, levels); var column = new NativeHeatmapColumn(map, 0);
        times[1] = .9; freq[1] = 20; levels[0, 0] = -1;
        Check(ReferenceEquals(map, column.Map) && column.Column == 0 && column.Count == 3 && column.GapCount == 1
            && column.FiniteCount == 2 && column.TimeStart == 0 && column.TimeEnd == .3,
            "column references one immutable map and exact supplied time edges");
        Check(column.FrequencyEdge(0) == 0 && column.FrequencyEdge(1) == 10 && column.FrequencyEdge(2) == 100
            && column.FrequencyEdge(3) == 800 && column.LevelAt(0) == -80 && double.IsNaN(column.LevelAt(1))
            && column.LevelAt(2) == -50, "nonuniform frequency cell intervals and NaN survive without interpolation");
        Check(Throws(delegate { new NativeHeatmapColumn(null, 0); })
            && Throws(delegate { new NativeHeatmapColumn(map, -1); })
            && Throws(delegate { new NativeHeatmapColumn(map, 2); }), "invalid map and column indices refused");
        var demo = ChartLabSamples.HeatmapDemo(); var known = new NativeHeatmapColumn(demo, 9); var gap = new NativeHeatmapColumn(demo, 21);
        Check(known.FiniteCount == 32 && known.GapCount == 0 && gap.FiniteCount == 0 && gap.GapCount == 32
            && double.IsNaN(gap.LevelAt(0)) && gap.TimeStart == demo.TimeEdge(21), "synthetic known and all-unknown columns remain distinguishable");
        bool correct = true; var rng = new Random(358);
        for (int trial = 0; trial < 1200; trial++)
        {
            int rows = rng.Next(1, 33), cols = rng.Next(1, 25); var tx = new double[cols + 1]; var fy = new double[rows + 1];
            for (int i = 1; i <= cols; i++) tx[i] = tx[i - 1] + .01 + rng.NextDouble();
            for (int i = 1; i <= rows; i++) fy[i] = fy[i - 1] + .1 + rng.NextDouble() * 100;
            var z = new double[rows, cols];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) z[r, c] = rng.Next(5) == 0 ? double.NaN : -120 * rng.NextDouble();
            int selected = rng.Next(cols), missing = 0; var m = new NativeHeatmap(tx, fy, z); var a = new NativeHeatmapColumn(m, selected);
            for (int r = 0; r < rows; r++)
            {
                if (double.IsNaN(z[r, selected])) { missing++; if (!double.IsNaN(a.LevelAt(r))) correct = false; }
                else if (a.LevelAt(r) != z[r, selected]) correct = false;
                if (a.FrequencyEdge(r) != fy[r] || a.FrequencyEdge(r + 1) != fy[r + 1]) correct = false;
            }
            if (a.GapCount != missing || a.FiniteCount != rows - missing || a.TimeStart != tx[selected] || a.TimeEnd != tx[selected + 1]) correct = false;
        }
        Check(correct, "1200 irregular randomized columns match direct original-cell oracle");
    }
}
