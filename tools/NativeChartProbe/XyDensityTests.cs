// Density counts from actual visible pairs; independent histogram oracle.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyDensityTests()
    {
        var trace = new NativeXyTrace(new[] { 0.0, 1.0, .5, .5, -.1, double.NaN, .5 },
            new[] { 0.0, 1.0, .5, .5, .5, .5, double.PositiveInfinity }, null);
        var density = NativeXyDensity.Build(NativeXyProjection.Build(trace, View(0, 1, 0, 1)));
        Check(density.VisiblePairs == 4 && density.OccupiedCells == 3 && density.MaxCellCount == 2
            && density.CountAt(0, 0) == 1 && density.CountAt(47, 31) == 1 && density.CountAt(24, 16) == 2,
            "XY density counts only actual finite visible pairs, including upper boundaries and duplicates");
        Check(Throws(delegate { NativeXyDensity.Build(null); }) && Throws(delegate { density.CountAt(-1, 0); })
            && Throws(delegate { density.CountAt(48, 0); }) && Throws(delegate { density.CountAt(0, 32); }),
            "XY density rejects null and out-of-range cell requests");
        var noPairs = new NativeXyTrace(new[] { double.NaN }, new[] { 0.0 }, null);
        density = NativeXyDensity.Build(NativeXyProjection.Build(noPairs, View(0, 1, 0, 1)));
        Check(density.VisiblePairs == 0 && density.OccupiedCells == 0 && density.MaxCellCount == 0,
            "empty XY density produces no artificial occupancy");
        var rng = new Random(33901); int mismatch = 0, totalVisible = 0;
        for (int t = 0; t < 500; t++)
        {
            double[] xs = new double[200], ys = new double[200]; int[,] expected = new int[48, 32];
            int visible = 0, occupied = 0, max = 0;
            for (int i = 0; i < xs.Length; i++)
            {
                xs[i] = rng.NextDouble() * 1.4 - .2; ys[i] = rng.NextDouble() * 1.4 - .2;
                if (i % 47 == 0) xs[i] = double.NaN;
                if (double.IsNaN(xs[i]) || xs[i] < 0 || xs[i] > 1 || ys[i] < 0 || ys[i] > 1) continue;
                int col = (int)Math.Floor(xs[i] * 48), row = (int)Math.Floor(ys[i] * 32);
                if (col == 48) col = 47; if (row == 32) row = 31;
                int n = ++expected[col, row]; visible++; if (n == 1) occupied++; if (n > max) max = n;
            }
            density = NativeXyDensity.Build(NativeXyProjection.Build(new NativeXyTrace(xs, ys, null), View(0, 1, 0, 1)));
            totalVisible += visible;
            if (density.VisiblePairs != visible || density.OccupiedCells != occupied || density.MaxCellCount != max) mismatch++;
            for (int col = 0; col < 48; col++) for (int row = 0; row < 32; row++)
                if (density.CountAt(col, row) != expected[col, row]) mismatch++;
        }
        Check(mismatch == 0 && totalVisible > 10000, "500 independently counted XY density grids");
        Console.WriteLine("XY density oracle: 500 grids, " + totalVisible + " visible pairs, " + mismatch + " mismatches.");
    }
}
