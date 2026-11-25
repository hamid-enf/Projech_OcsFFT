// =====================================================================
// ENF OcsFFT — Core / Signals / PersistenceMap.cs + XyFrame.cs
// ---------------------------------------------------------------------------
// Stage 4.5: display-mode math. The charting façade renders; the MATH
// lives here so it is self-tested like every other Core behaviour.
//
// PersistenceMap — phosphor-style hit histogram over one scope window:
//   * X = position in the window (index i of the window's samples; the
//     X axis is time since window start), Y = the displayed value
//     (scope graticule divisions). Cell hits accumulate.
//   * x bin = i · xBins / count (integer division), so a single-sample
//     window lands in bin 0 and an empty window is a no-op.
//   * y bin is INCLUSIVE at the top edge (v == yMax -> last bin), the
//     WindowTrigger band rule; out-of-range samples hit NOTHING and are
//     counted in DroppedSamples (honesty: no clamping into the range).
//   * Decay(factor) multiplies every cell (0..1; 1 = infinite
//     persistence). One decay per completed acquisition gives a hit
//     from k acquisitions ago the weight factor^k.
//
// XyFrame — lockstep decimation of a parametric (X-Y) pair: the stride
// subset of BOTH arrays taken at the SAME indices, so the (x, y) pairs
// are preserved exactly (never resampled independently).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Phosphor-style persistence histogram of scope windows
    /// (grid[y, x]: y = value bins, x = in-window position bins).
    /// </summary>
    public sealed class PersistenceMap
    {
        /// <summary>Hit grid, [yBin, xBin].</summary>
        public double[,] Grid { get; private set; }

        /// <summary>Number of X (in-window position) bins.</summary>
        public int XBins { get; private set; }

        /// <summary>Number of Y (value) bins.</summary>
        public int YBins { get; private set; }

        /// <summary>Inclusive lower edge of the value range.</summary>
        public double YMin { get; private set; }

        /// <summary>Inclusive upper edge of the value range.</summary>
        public double YMax { get; private set; }

        /// <summary>Total samples accumulated into the grid.</summary>
        public long TotalHits { get; private set; }

        /// <summary>Samples outside [YMin, YMax] (hit nothing).</summary>
        public long DroppedSamples { get; private set; }

        public PersistenceMap(int xBins, int yBins, double yMin, double yMax)
        {
            if (xBins < 2) throw new ArgumentException("xBins must be >= 2 (got " + xBins + ").");
            if (yBins < 2) throw new ArgumentException("yBins must be >= 2 (got " + yBins + ").");
            if (!(yMax > yMin)) throw new ArgumentException("yMax must be greater than yMin.");
            XBins = xBins;
            YBins = yBins;
            YMin = yMin;
            YMax = yMax;
            Grid = new double[yBins, xBins];
        }

        /// <summary>
        /// Histogram one window: sample i lands at x bin i·XBins/length,
        /// value bin by the inclusive [YMin, YMax] range. Non-finite and
        /// out-of-range samples are dropped (counted); an empty window is a no-op.
        /// </summary>
        public void AddWindow(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            AddWindow(samples, samples.Length);
        }

        /// <summary>Accumulate the beginning of a window against a shared
        /// full-window length. A short channel does not fill the missing tail.</summary>
        public void AddWindow(double[] samples, int fullWindowLength)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            int n = samples.Length;
            if (fullWindowLength < n || fullWindowLength < 0)
                throw new ArgumentOutOfRangeException("fullWindowLength");
            if (n == 0) return;

            double span = YMax - YMin;
            for (int i = 0; i < n; i++)
            {
                int xBin = (int)((long)i * XBins / fullWindowLength);
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v) || v < YMin || v > YMax)
                {
                    DroppedSamples++;
                    continue;
                }
                int yBin = (int)((v - YMin) / span * YBins);
                if (yBin >= YBins) yBin = YBins - 1;   // inclusive top edge
                Grid[yBin, xBin] += 1.0;
                TotalHits++;
            }
        }

        /// <summary>Multiply every cell by factor (0..1; 1 = infinite).</summary>
        public void Decay(double factor)
        {
            if (factor < 0.0 || factor > 1.0)
            {
                throw new ArgumentException("Decay factor must be within 0..1 (got " + factor + ").");
            }
            for (int y = 0; y < YBins; y++)
            {
                for (int x = 0; x < XBins; x++)
                {
                    Grid[y, x] *= factor;
                }
            }
        }

        /// <summary>The hottest cell (>= 0; 0 on an empty map).</summary>
        public double Max()
        {
            double max = 0.0;
            for (int y = 0; y < YBins; y++)
            {
                for (int x = 0; x < XBins; x++)
                {
                    if (Grid[y, x] > max) max = Grid[y, x];
                }
            }
            return max;
        }

        /// <summary>Clear the grid and both counters.</summary>
        public void Clear()
        {
            Array.Clear(Grid, 0, Grid.Length);
            TotalHits = 0;
            DroppedSamples = 0;
        }
    }

    /// <summary>
    /// Lockstep decimation of a parametric X-Y pair: the same stride
    /// indices are taken from BOTH arrays, so (x, y) pairs are preserved
    /// exactly.
    /// </summary>
    public static class XyFrame
    {
        /// <summary>
        /// Stride subset of (xs, ys): indices 0, stride, 2·stride, … with
        /// stride = ceil(length / maxPoints). Identity when the pair
        /// already fits. Empty input yields empty output.
        /// </summary>
        public static void Build(double[] xs, double[] ys, int maxPoints,
            out double[] outXs, out double[] outYs)
        {
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length)
            {
                throw new ArgumentException("X-Y arrays must have equal length (got "
                    + xs.Length + " and " + ys.Length + ").");
            }
            if (maxPoints < 1) throw new ArgumentOutOfRangeException("maxPoints");

            int n = xs.Length;
            if (n == 0)
            {
                outXs = new double[0];
                outYs = new double[0];
                return;
            }

            int stride = (int)Math.Ceiling((double)n / maxPoints);
            if (stride < 1) stride = 1;
            int drawn = (n + stride - 1) / stride;
            outXs = new double[drawn];
            outYs = new double[drawn];
            // A decimated line must not sew across a hole that happens
            // between selected endpoints. Suppress the next endpoint after
            // any non-finite pair; NaN is the chart's path-break marker.
            int checkedThrough = -1;
            for (int i = 0; i < drawn; i++)
            {
                int index = i * stride;
                bool gap = false;
                for (int j = checkedThrough + 1; j <= index; j++)
                    if (double.IsNaN(xs[j]) || double.IsInfinity(xs[j])
                        || double.IsNaN(ys[j]) || double.IsInfinity(ys[j])) gap = true;
                checkedThrough = index;
                outXs[i] = gap ? double.NaN : xs[index];
                outYs[i] = gap ? double.NaN : ys[index];
            }
        }

        /// <summary>R234 (the industrial-perf law): the X-Y frame built
        /// DIRECTLY from the pair of rings — the stride walk reads the
        /// rings' logical order through the indexer, so the sliding window
        /// is NEVER materialized (the old path copied the whole window
        /// into two fresh arrays per tick per channel). Rings with
        /// different counts are TAIL-ALIGNED (the last min(count)
        /// samples), matching the array law exactly.</summary>
        public static void BuildFromRing(ScopeAcquisition.DeepRing xs,
            ScopeAcquisition.DeepRing ys, int maxPoints,
            out double[] outXs, out double[] outYs)
        {
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (maxPoints < 1) throw new ArgumentOutOfRangeException("maxPoints");

            int n = Math.Min(xs.Count, ys.Count);
            if (n == 0)
            {
                outXs = new double[0];
                outYs = new double[0];
                return;
            }

            int stride = (int)Math.Ceiling((double)n / maxPoints);
            if (stride < 1) stride = 1;
            int drawn = (n + stride - 1) / stride;
            outXs = new double[drawn];
            outYs = new double[drawn];
            int offX = xs.Count - n;   // tail alignment: ring x may hold more
            int offY = ys.Count - n;   // history than ring y (or vice versa)
            int checkedThrough = -1;
            for (int i = 0; i < drawn; i++)
            {
                int index = i * stride;
                bool gap = false;
                for (int j = checkedThrough + 1; j <= index; j++)
                {
                    double x = xs[offX + j], y = ys[offY + j];
                    if (double.IsNaN(x) || double.IsInfinity(x)
                        || double.IsNaN(y) || double.IsInfinity(y)) gap = true;
                }
                checkedThrough = index;
                outXs[i] = gap ? double.NaN : xs[offX + index];
                outYs[i] = gap ? double.NaN : ys[offY + index];
            }
        }
    }
}
