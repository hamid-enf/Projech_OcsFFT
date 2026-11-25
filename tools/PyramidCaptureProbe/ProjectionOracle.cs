// Direct source/ledger oracle for owned pyramid views. This is not WPF.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class ProjectionOracle
{
    private static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
    private static bool Same(double a, double b) { return a == b || (double.IsNaN(a) && double.IsNaN(b)); }

    internal static int Run()
    {
        int views = 0; long buckets = 0, cleanBuckets = 0, hiddenBuckets = 0;
        var rng = new Random(292611);
        foreach (int size in new[] { 0, 1, 2, 15, 16, 17, 31, 32, 33, 255, 256, 257, 1023, 1025, 70001 })
        {
            var clean = new double[size];
            for (int i = 0; i < size; i++) clean[i] = rng.Next(-30, 31);
            if (size > 1) clean[1] = -0.0;
            if (size > 31) { clean[15] = -1000; clean[16] = 1000; clean[30] = -1000; }
            if (size > 1024) { clean[511] = -2500; clean[1023] = 2500; }
            if (size > 20000) { clean[15001] = double.MaxValue; clean[20001] = -double.MaxValue; }
            var dirty = (double[])clean.Clone();
            if (size > 10) dirty[7] = double.NaN;
            if (size > 32) { dirty[size / 3] = double.PositiveInfinity; dirty[size / 2] = double.NegativeInfinity; }
            var seams = new SortedSet<int>();
            foreach (int cut in new[] { 1, 16, size / 3, size / 2, size - 1 })
                if (cut > 0 && cut < size) seams.Add(cut);
            var entries = new List<CaptureGap>();
            foreach (int seam in seams)
            {
                entries.Add(new CaptureGap(seam, 1));
                if ((seam & 1) == 0) entries.Add(new CaptureGap(seam, 2));
            }
            long missing = 0;
            foreach (CaptureGap gap in entries) missing += gap.Missing;
            var cleanIndex = CapturePyramidView.BuildOwned(new CaptureData { Samples = clean }, long.MaxValue);
            var dirtyIndex = CapturePyramidView.BuildOwned(new CaptureData { Samples = dirty,
                Gaps = entries.ToArray(), GapsTotalMissing = missing }, long.MaxValue);
            for (int trial = 0; trial < 800; trial++)
            {
                bool useDirty = (trial & 1) != 0;
                double[] source = useDirty ? dirty : clean;
                CapturePyramidView index = useDirty ? dirtyIndex : cleanIndex;
                int from, to;
                if (trial % 19 == 0) { from = 0; to = size; }
                else
                {
                    from = rng.Next(size + 1); to = rng.Next(size + 1);
                    if (from > to) { int swap = from; from = to; to = swap; }
                }
                int budget = trial % 197 == 0 ? 4096 : rng.Next(1, 65);
                double scale = trial % 4 == 0 ? .5 : 2, offset = trial % 7 == 0 ? -100 : 1;
                var output = new EnvelopeBucket[budget];
                var x = new double[budget * 4]; var y = new double[budget * 4];
                int hidden, edge;
                int points = index.FillTrace(from, to, budget, 4, -3, offset, scale, output, x, y,
                    out hidden, out edge);
                if (points % 4 != 0 || points > budget * 4 || (points == 0) != (from == to))
                    throw new InvalidOperationException("Invalid projection shape at view " + views);
                int next = from, hiddenWant = 0, edgeWant = 0;
                for (int b = 0; b < points / 4; b++)
                {
                    int first = output[b].StartIndex, end = output[b].EndExclusive;
                    if (first != next || end <= first || end > to)
                        throw new InvalidOperationException("Viewport coverage mismatch at view " + views);
                    next = end;
                    bool inside = false, onEdge = false, bad = false;
                    if (useDirty)
                        foreach (int seam in seams)
                        {
                            if (seam <= from || seam >= to) continue;
                            if (seam == first) onEdge = true;
                            if (seam > first && seam < end) inside = true;
                        }
                    int minAt = first, maxAt = first;
                    bool any = false;
                    for (int i = first; i < end; i++)
                    {
                        double value = source[i];
                        if (!Finite(value) || !Finite((value - offset) / scale)) { bad = true; continue; }
                        if (!any || value < source[minAt]) minAt = i;
                        if (!any || value > source[maxAt]) maxAt = i;
                        any = true;
                    }
                    int w = 4 * b;
                    if (bad || inside || !any)
                    {
                        hiddenWant++; hiddenBuckets++;
                        double x0 = -3 + (first - from) / 4.0, x3 = -3 + (end - 1 - from) / 4.0;
                        if (!Same(x[w], x0) || !Same(x[w + 1], x0) || !Same(x[w + 2], x3) || !Same(x[w + 3], x3))
                            throw new InvalidOperationException("Hidden bucket X mismatch at view " + views);
                        for (int j = 0; j < 4; j++) if (!double.IsNaN(y[w + j]))
                            throw new InvalidOperationException("A hidden bucket drew a point at view " + views);
                    }
                    else
                    {
                        cleanBuckets++;
                        int a = Math.Min(minAt, maxAt), z = Math.Max(minAt, maxAt);
                        int[] indices = { first, a, z, end - 1 };
                        for (int j = 0; j < 4; j++)
                        {
                            double expectedX = -3 + (indices[j] - from) / 4.0;
                            double expectedY = onEdge && j == 0 ? double.NaN : (source[indices[j]] - offset) / scale;
                            if (!Same(x[w + j], expectedX) || !Same(y[w + j], expectedY))
                                throw new InvalidOperationException("Extremum/endpoint mismatch at view " + views + ", bucket " + b + ", point " + j);
                        }
                        if (onEdge) edgeWant++;
                    }
                    buckets++;
                }
                if (next != to || hidden != hiddenWant || edge != edgeWant)
                    throw new InvalidOperationException("Projection count mismatch at view " + views);
                // Test the downstream NaN-separated polyline independently.
                if (useDirty)
                    foreach (int seam in seams)
                    {
                        if (seam <= from || seam >= to) continue;
                        double cut = -3 + (seam - from) / 4.0;
                        bool have = false; double previous = 0;
                        for (int i = 0; i < points; i++)
                        {
                            if (double.IsNaN(y[i])) { have = false; continue; }
                            if (!Finite(y[i]) || (have && previous < cut && x[i] >= cut))
                                throw new InvalidOperationException("A declared seam was bridged at view " + views);
                            previous = x[i]; have = true;
                        }
                    }
                views++;
            }
        }
        if (views != 12000 || cleanBuckets < 10000 || hiddenBuckets < 500)
            throw new InvalidOperationException("The independent oracle did not exercise its minimum case counts.");
        Console.WriteLine("PYR-C8 direct oracle: " + views + " viewports, " + buckets
            + " buckets (clean=" + cleanBuckets + ", hidden=" + hiddenBuckets + ") PASS");
        return views;
    }
}
