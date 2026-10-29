// All small clipped viewports, two independent sample/ledger patterns.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class ExhaustiveOracle
{
    private static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
    private static bool Same(double a, double b) { return a == b || (double.IsNaN(a) && double.IsNaN(b)); }

    internal static long Run()
    {
        long views = 0, buckets = 0;
        var output = new EnvelopeBucket[16]; var x = new double[64]; var y = new double[64];
        for (int size = 0; size <= 65; size++)
        for (int variant = 0; variant < 2; variant++)
        {
            var values = new double[size];
            for (int i = 0; i < size; i++)
                values[i] = variant == 1 && i % 13 == 6 ? double.NaN
                    : variant == 1 && i % 19 == 8 ? double.PositiveInfinity : (i % 7) - 3;
            var cuts = new SortedSet<int>();
            if (variant == 1)
                foreach (int cut in new[] { 1, 3, 16, 32, size - 1 })
                    if (cut > 0 && cut < size) cuts.Add(cut);
            var gaps = new List<CaptureGap>();
            foreach (int cut in cuts) gaps.Add(new CaptureGap(cut, 1));
            var index = CapturePyramidView.BuildOwned(new CaptureData { Samples = values,
                Gaps = gaps.ToArray(), GapsTotalMissing = gaps.Count }, long.MaxValue);
            for (int from = 0; from <= size; from++)
            for (int to = from; to <= size; to++)
            for (int budget = 1; budget <= 16; budget++)
            {
                int hidden, edge;
                int points = index.FillTrace(from, to, budget, 4, -2, 1, 2, output, x, y, out hidden, out edge);
                if (points % 4 != 0 || points > budget * 4 || (points == 0) != (from == to))
                    throw new InvalidOperationException("Exhaustive point shape failure.");
                int next = from, h = 0, e = 0;
                for (int b = 0; b < points / 4; b++)
                {
                    int first = output[b].StartIndex, end = output[b].EndExclusive;
                    if (first != next || end <= first || end > to)
                        throw new InvalidOperationException("Exhaustive viewport coverage failure.");
                    next = end;
                    bool hole = false, seamInside = false, seamEdge = false;
                    foreach (int cut in cuts)
                    {
                        if (cut <= from || cut >= to) continue;
                        if (cut == first) seamEdge = true;
                        if (cut > first && cut < end) seamInside = true;
                    }
                    int min = first, max = first; bool any = false;
                    for (int i = first; i < end; i++)
                    {
                        if (!Finite(values[i])) { hole = true; continue; }
                        if (!any || values[i] < values[min]) min = i;
                        if (!any || values[i] > values[max]) max = i;
                        any = true;
                    }
                    int w = 4 * b;
                    if (hole || seamInside || !any)
                    {
                        h++;
                        for (int j = 0; j < 4; j++) if (!double.IsNaN(y[w + j]))
                            throw new InvalidOperationException("Exhaustive hidden-bucket failure.");
                    }
                    else
                    {
                        int a = Math.Min(min, max), z = Math.Max(min, max);
                        double x0 = -2 + (first - from) / 4.0;
                        double xa = -2 + (a - from) / 4.0;
                        double xz = -2 + (z - from) / 4.0;
                        double x3 = -2 + (end - 1 - from) / 4.0;
                        if (!Same(x[w], x0) || !Same(x[w + 1], xa) || !Same(x[w + 2], xz) || !Same(x[w + 3], x3)
                            || !Same(y[w], seamEdge ? double.NaN : (values[first] - 1) / 2)
                            || !Same(y[w + 1], (values[a] - 1) / 2)
                            || !Same(y[w + 2], (values[z] - 1) / 2)
                            || !Same(y[w + 3], (values[end - 1] - 1) / 2))
                            throw new InvalidOperationException("Exhaustive extrema/endpoint failure.");
                        if (seamEdge) e++;
                    }
                    buckets++;
                }
                if (next != to || h != hidden || e != edge)
                    throw new InvalidOperationException("Exhaustive counts failure.");
                views++;
            }
        }
        if (views != 1603712) throw new InvalidOperationException("Incomplete exhaustive view count.");
        Console.WriteLine("PYR exhaustive: " + views + " viewports, " + buckets + " buckets PASS");
        return views;
    }
}
