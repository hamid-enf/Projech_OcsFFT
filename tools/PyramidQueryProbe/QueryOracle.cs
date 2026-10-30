// Independent raw-sample/declared-ledger check for clipped, dense-seam queries.
// No WPF, chart runtime, board or physical-continuity claim.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class QueryOracle
{
    private static bool Finite(double n) { return !double.IsNaN(n) && !double.IsInfinity(n); }
    private static bool Same(double a, double b) { return a == b || (double.IsNaN(a) && double.IsNaN(b)); }
    internal static int Run()
    {
        const int size = 257, regimes = 4, trials = 500;
        var rng = new Random(181190); int views = 0; long allBuckets = 0, hiddenTotal = 0, edgeTotal = 0, cleanTotal = 0;
        for (int regime = 0; regime < regimes; regime++)
        {
            var samples = new double[size]; for (int i = 0; i < size; i++) samples[i] = rng.Next(-100, 101);
            samples[15] = -1000; samples[16] = 1000; samples[95] = double.NaN;
            samples[200] = double.PositiveInfinity; samples[230] = double.MaxValue;
            var gaps = new List<CaptureGap>(); var seam = new bool[size + 1]; long total = 0;
            gaps.Add(new CaptureGap(0, 2)); total += 2;
            for (int i = 1; i < size; i++)
            {
                bool add = regime == 0 || (regime == 1 && i % 7 == 0)
                    || (regime == 2 && (i < 85 || i == 128 || i == 192))
                    || (regime == 3 && (i == 1 || i == 16 || i == 128 || i == 256));
                if (!add) continue;
                seam[i] = true; gaps.Add(new CaptureGap(i, 1)); total++;
                if (i % 5 == 0) { gaps.Add(new CaptureGap(i, 3)); total += 3; }
            }
            gaps.Add(new CaptureGap(size, 2)); total += 2;
            var source = new CaptureData { Samples = samples, Gaps = gaps.ToArray(), GapsTotalMissing = total };
            var view = CapturePyramidView.BuildOwned(source, long.MaxValue);
            var prefix = new int[size + 1]; for (int i = 1; i <= size; i++) prefix[i] = prefix[i - 1] + (seam[i] ? 1 : 0);
            for (int t = 0; t < trials; t++)
            {
                int start = rng.Next(size - 1), end = rng.Next(start + 2, size + 1);
                int budget = t % 4 == 0 ? 256 : rng.Next(1, 66);
                double offset = t % 3 == 0 ? -100 : 1, scale = t % 2 == 0 ? .5 : 2;
                var buffer = new EnvelopeBucket[budget]; var x = new double[4 * budget]; var y = new double[4 * budget]; int hidden, edges;
                int count = view.FillTrace(start, end, budget, 8, .25, offset, scale, buffer, x, y, out hidden, out edges);
                if (count < 4 || count % 4 != 0 || count > 4 * budget) throw new InvalidOperationException("query point count");
                int next = start, localHidden = 0, localEdge = 0; bool have = false; int previousIndex = -1;
                for (int b = 0; b < count / 4; b++)
                {
                    EnvelopeBucket item = buffer[b]; int lo = item.StartIndex, hi = item.EndExclusive;
                    if (lo != next || hi <= lo || hi > end) throw new InvalidOperationException("query coverage");
                    next = hi; bool inside = false, bad = false; int imin = lo, imax = lo;
                    for (int i = lo; i < hi; i++)
                    {
                        double v = samples[i]; if (i > lo && seam[i]) inside = true;
                        if (!Finite(v) || !Finite((v - offset) / scale)) bad = true;
                        if (Finite(v) && (!Finite(samples[imin]) || v < samples[imin])) imin = i;
                        if (Finite(v) && (!Finite(samples[imax]) || v > samples[imax])) imax = i;
                    }
                    bool edge = lo > start && seam[lo]; int w = b * 4;
                    if (inside || bad)
                    {
                        localHidden++; hiddenTotal++;
                        if (x[w] != .25 + (lo - start) / 8.0 || x[w + 1] != x[w]
                            || x[w + 2] != .25 + (hi - start - 1) / 8.0 || x[w + 3] != x[w + 2])
                            throw new InvalidOperationException("hidden-bucket time");
                        for (int j = 0; j < 4; j++) if (!double.IsNaN(y[w + j])) throw new InvalidOperationException("hidden bucket leaked");
                    }
                    else
                    {
                        int a = Math.Min(imin, imax), z = Math.Max(imin, imax); int[] indices = { lo, a, z, hi - 1 };
                        for (int j = 0; j < 4; j++)
                        {
                            double ey = edge && j == 0 ? double.NaN : (samples[indices[j]] - offset) / scale;
                            if (!Same(x[w + j], .25 + (indices[j] - start) / 8.0) || !Same(y[w + j], ey))
                                throw new InvalidOperationException("query extrema, order or transform");
                        }
                        if (edge) { localEdge++; edgeTotal++; } else cleanTotal++;
                    }
                    for (int j = 0; j < 4; j++)
                    {
                        if (double.IsNaN(y[w + j])) { have = false; continue; }
                        int current = start + (int)Math.Round((x[w + j] - .25) * 8);
                        if (!Finite(y[w + j]) || (have && prefix[current] > prefix[previousIndex]))
                            throw new InvalidOperationException("query bridged a declared seam");
                        have = true; previousIndex = current;
                    }
                    allBuckets++;
                }
                if (next != end || hidden != localHidden || edges != localEdge) throw new InvalidOperationException("query counts");
                views++;
            }
        }
        if (views != 2000 || allBuckets < 20000 || hiddenTotal < 3000 || edgeTotal < 500 || cleanTotal < 1000)
            throw new InvalidOperationException("query oracle did not exercise enough coverage");
        Console.WriteLine("PYR-Q dense raw oracle: " + views + " viewports, " + allBuckets + " buckets (hidden="
            + hiddenTotal + ", edge=" + edgeTotal + ", clean=" + cleanTotal + ") PASS");
        return views;
    }
}
