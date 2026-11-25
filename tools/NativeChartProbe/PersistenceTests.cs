// Time-weighted display history: boundaries and independent interval oracle.
using System;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.App.Views;

internal static partial class Program
{
    private static void PersistenceTests()
    {
        var fit = View(0, 1, 0, 1);
        var trace = new NativeTrace(new[] { 0.0, .25, .5, .75, 1.0 },
            new[] { 0.0, .5, double.NaN, .5, 1.0 }, null, NativeTraceMode.Analog);
        var clean = new NativeTrace(new[] { 0.0, .25, .5, .75, 1.0 },
            new[] { 0.0, .5, .5, .5, 1.0 }, null, NativeTraceMode.Analog);
        var empty = new NativePersistenceHistory();
        Check(Throws(delegate { empty.Append(null, 0); })
            && Throws(delegate { empty.Append(ChartLabSamples.DigitalClean(), 0); })
            && Throws(delegate { empty.Append(clean, double.NaN); })
            && Throws(delegate { empty.Append(clean, -1); })
            && Throws(delegate { empty.Append(clean, double.PositiveInfinity); }),
            "persistence rejects null, digital and invalid presentation timestamps");
        var history = empty.Append(clean, 0).Append(trace, 1);
        Check(empty.Count == 0 && history.Count == 2 && history.FrameAt(0).Time == 0
            && ReferenceEquals(history.FrameAt(1).Trace, trace)
            && Throws(delegate { history.Append(clean, .5); }),
            "persistence history is immutable and refuses time reversal");
        var map = NativePersistenceMap.Build(history, fit, 2, 1);
        Check(map.GapAt(16) && map.GapAt(32) && map.GapAt(48) && !map.GapAt(15)
            && map.GapColumns == 33 && map.MaskedSamples == 5,
            "any retained NaN interval masks whole columns, including valid samples in other frames");
        Check(Near(map.WeightAt(0, 0), .75) && Near(map.WeightAt(63, 47), .75)
            && map.WeightAt(32, 24) == 0 && map.EligibleSamples == 4,
            "persistence uses actual finite unmasked sample hits and half-life age, including upper boundary");
        Check(Throws(delegate { NativePersistenceMap.Build(null, fit, 2, 1); })
            && Throws(delegate { NativePersistenceMap.Build(history, default(NativeViewport), 2, 1); })
            && Throws(delegate { NativePersistenceMap.Build(history, fit, .5, 1); })
            && Throws(delegate { NativePersistenceMap.Build(history, fit, 2, 0); })
            && Throws(delegate { NativePersistenceMap.Build(history, fit, 2, double.NaN); })
            && Throws(delegate { map.WeightAt(64, 0); }) && Throws(delegate { map.GapAt(-1); }),
            "persistence validates view, timeline, decay and cell bounds");
        var seam = new NativeTrace(new[] { 0.0, .4, .6, 1.0 }, new[] { .2, .2, .2, .2 },
            new[] { false, false, true, false }, NativeTraceMode.Analog);
        map = NativePersistenceMap.Build(empty.Append(seam, 1), fit, 1, double.PositiveInfinity);
        Check(map.GapAt(25) && map.GapAt(38) && !map.GapAt(24)
            && map.MaskedSamples == 2 && map.EligibleSamples == 2,
            "explicit break masks its interval instead of connecting samples");
        map = NativePersistenceMap.Build(empty.Append(clean, 0), fit, 0, 1);
        var later = NativePersistenceMap.Build(empty.Append(clean, 0), fit, 5, 1);
        var held = NativePersistenceMap.Build(empty.Append(clean, 0), fit, 5, double.PositiveInfinity);
        Check(map.VisibleCells > 0 && later.VisibleCells == 0 && held.VisibleCells == map.VisibleCells
            && Near(held.WeightAt(0, 0), 1) && Near(later.WeightAt(0, 0), 1.0 / 32),
            "absolute display thresholds fade without renormalizing; infinite retains bounded frames");
        Check(NativePersistenceMap.Level(.062499) == 0 && NativePersistenceMap.Level(.0625) == 1
            && NativePersistenceMap.Level(.25) == 2 && NativePersistenceMap.Level(1) == 3
            && NativePersistenceMap.Level(4) == 4 && Throws(delegate { NativePersistenceMap.Level(double.NaN); }),
            "fixed colour thresholds handle exact edges and reject nonfinite weights");
        var capped = empty;
        for (int i = 0; i < 20; i++) capped = capped.Append(clean, i);
        Check(capped.Count == 16 && capped.Evicted == 4 && capped.FrameAt(0).Time == 4
            && capped.FrameAt(15).Time == 19 && empty.Count == 0 && clean.YAt(2) == .5,
            "history evicts oldest only at 16-frame limit without modifying inputs");
        var fixture = ChartLabSamples.PersistenceSweep(0);
        Check(fixture.Count == 1025 && double.IsNaN(fixture.YAt(460)) && double.IsNaN(fixture.YAt(500))
            && fixture.BreakBefore(750) && Throws(delegate { ChartLabSamples.PersistenceSweep(-1); }),
            "persistence fixture states exact synthetic gap and seam");

        var overlayHistory = empty.Append(trace, 0).Append(clean, 1);
        var overlayMap = NativePersistenceMap.Build(overlayHistory, fit, 100, 1);
        var overlay = overlayMap.BuildLatestOverlay();
        Check(overlay.Count == 2 && overlay.Masked == 3 && overlay.PointAt(0).SampleIndex == 0
            && overlay.PointAt(1).SampleIndex == 4 && Near(overlay.PointAt(1).X, 1) && Near(overlay.PointAt(1).Y, 1),
            "latest overlay uses only actual samples and respects gaps from any retained sweep");
        Check(overlayMap.VisibleCells == 0 && overlay.Count == 2
            && NativePersistenceMap.Build(empty, fit, 100, 1).BuildLatestOverlay().Count == 0,
            "latest points are independent of fading and empty history yields no points");
        var changedPoint = overlay.PointAt(0); changedPoint.X = .9;
        Check(Near(overlay.PointAt(0).X, 0) && Throws(delegate { overlay.PointAt(-1); }),
            "overlay returns value copies and validates point index");

        var narrowX = View(999999999.999999, 1000000000, 0, 1);
        var narrowY = View(0, 1, 999999999.999999, 1000000000);
        Check(Throws(delegate { NativePersistenceMap.Build(empty, narrowX, 0, 1); })
            && Throws(delegate { NativePersistenceMap.Build(empty, narrowY, 0, 1); }),
            "persistence refuses viewports whose fixed cell boundaries collapse at large offsets");
        int cellColumn, cellRow;
        Check(NativePersistenceMap.TryCell(0, 0, out cellColumn, out cellRow) && cellColumn == 0 && cellRow == 0
            && NativePersistenceMap.TryCell(1, 1, out cellColumn, out cellRow) && cellColumn == 63 && cellRow == 47
            && NativePersistenceMap.TryCell(.5, .5, out cellColumn, out cellRow) && cellColumn == 32 && cellRow == 24,
            "persistence cell hit-test assigns exact boundaries including top/right to the last cell");
        Check(!NativePersistenceMap.TryCell(-.0001, .5, out cellColumn, out cellRow) && cellColumn == -1 && cellRow == -1
            && !NativePersistenceMap.TryCell(1.0001, .5, out cellColumn, out cellRow)
            && !NativePersistenceMap.TryCell(.5, double.NaN, out cellColumn, out cellRow)
            && !NativePersistenceMap.TryCell(double.PositiveInfinity, .5, out cellColumn, out cellRow),
            "persistence cell hit-test refuses outside and nonfinite coordinates without a selection");
        var cellRandom = new Random(34520); int cellMismatches = 0;
        for (int i = 0; i < 10000; i++)
        {
            double x = cellRandom.NextDouble(), y = cellRandom.NextDouble();
            if (!NativePersistenceMap.TryCell(x, y, out cellColumn, out cellRow)
                || cellColumn != (int)Math.Floor(x * 64) || cellRow != (int)Math.Floor(y * 48)) cellMismatches++;
        }
        Check(cellMismatches == 0, "10000 independently mapped persistence cells");
        Console.WriteLine("Persistence cell oracle: 10000 positions, " + cellMismatches + " mismatches.");

        // Independent oracle: intersect every invalid segment with each
        // half-open X bin instead of using the production first/last bin loop.
        var rng = new Random(34210); int mismatches = 0, eligibleTotal = 0, maskedTotal = 0;
        for (int trial = 0; trial < 300; trial++)
        {
            const int n = 81, frames = 4;
            double[,] xs = new double[frames, n], ys = new double[frames, n];
            bool[,] breaks = new bool[frames, n];
            var h = new NativePersistenceHistory();
            for (int f = 0; f < frames; f++)
            {
                var x = new double[n]; var y = new double[n]; var b = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    x[i] = i / 80.0; y[i] = rng.NextDouble() * 1.4 - .2;
                    if (i > 0 && i < n - 1 && rng.Next(27) == 0) y[i] = double.NaN;
                    if (i > 0 && rng.Next(45) == 0) b[i] = true;
                    xs[f, i] = x[i]; ys[f, i] = y[i]; breaks[f, i] = b[i];
                }
                h = h.Append(new NativeTrace(x, y, b, NativeTraceMode.Analog), f * .3);
            }
            bool[] gap = new bool[64]; double[,] weights = new double[64, 48];
            for (int col = 0; col < 64; col++)
            {
                double lo = col / 64.0, hi = (col + 1) / 64.0;
                for (int f = 0; f < frames; f++) for (int i = 1; i < n; i++)
                    if ((breaks[f, i] || !NativeTrace.IsFinite(ys[f, i - 1]) || !NativeTrace.IsFinite(ys[f, i]))
                        && xs[f, i] >= lo && xs[f, i - 1] < hi) gap[col] = true;
            }
            int eligible = 0, masked = 0;
            for (int f = 0; f < frames; f++) for (int i = 0; i < n; i++)
            {
                double x = xs[f, i], y = ys[f, i];
                if (!NativeTrace.IsFinite(y) || y < 0 || y > 1) continue;
                int col = Math.Min(63, (int)(x * 64)), row = Math.Min(47, (int)(y * 48));
                if (gap[col]) { masked++; continue; }
                weights[col, row] += Math.Pow(.5, (1.5 - f * .3) / 1.2); eligible++;
            }
            var actual = NativePersistenceMap.Build(h, fit, 1.5, 1.2);
            if (actual.EligibleSamples != eligible || actual.MaskedSamples != masked) mismatches++;
            var latest = actual.BuildLatestOverlay(); int pointIndex = 0, latestMasked = 0;
            for (int i = 0; i < n; i++)
            {
                double x = xs[frames - 1, i], y = ys[frames - 1, i];
                if (!NativeTrace.IsFinite(y) || y < 0 || y > 1) continue;
                int col = Math.Min(63, (int)(x * 64));
                if (gap[col]) { latestMasked++; continue; }
                if (pointIndex >= latest.Count || latest.PointAt(pointIndex).SampleIndex != i
                    || Math.Abs(latest.PointAt(pointIndex).X - x) > 1e-12
                    || Math.Abs(latest.PointAt(pointIndex).Y - y) > 1e-12) mismatches++;
                pointIndex++;
            }
            if (latest.Count != pointIndex || latest.Masked != latestMasked) mismatches++;
            eligibleTotal += eligible; maskedTotal += masked;
            for (int col = 0; col < 64; col++)
            {
                if (actual.GapAt(col) != gap[col]) mismatches++;
                for (int row = 0; row < 48; row++)
                    if (Math.Abs(actual.WeightAt(col, row) - weights[col, row]) > 1e-12) mismatches++;
            }
        }
        Check(mismatches == 0 && eligibleTotal > 10000 && maskedTotal > 1000,
            "300 independent persistence interval/weighted-hit grids");
        Console.WriteLine("Persistence oracle: 300 grids and latest overlays, " + eligibleTotal + " eligible, " + maskedTotal
            + " conservatively masked samples, " + mismatches + " mismatches.");
    }
}
