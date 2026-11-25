// Direct, deterministic raw-sample oracle for the *connected* extracted Scope path.
// Its chart/control objects are fakes, not WPF or SciChart.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using LazyCaptureProbe;

internal static class ViewportOracle
{
    private static bool Finite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
    private static bool Same(double a, double b) { return a == b || (double.IsNaN(a) && double.IsNaN(b)); }
    internal static int Run()
    {
        const int size = 257, total = 3000;
        var rng = new Random(471028); var samples = new double[size];
        for (int i = 0; i < size; i++) samples[i] = rng.Next(-50, 51);
        samples[7] = double.NaN; samples[95] = double.PositiveInfinity; samples[200] = double.NegativeInfinity;
        samples[34] = double.MaxValue; samples[15] = -1000; samples[16] = 1000;
        var gaps = new[] { new CaptureGap(1, 1), new CaptureGap(16, 2), new CaptureGap(17, 3),
            new CaptureGap(128, 4), new CaptureGap(200, 5) };
        var data = new CaptureData { Samples = samples, SampleRateHz = 8, Gaps = gaps, GapsTotalMissing = 15 };
        var seams = new HashSet<int>(); foreach (var gap in gaps) seams.Add((int)gap.Index);
        var scope = new FakeScope(); scope._loadedCapture = data; scope._deepWindow[0] = samples;
        scope._deepWindowFileSamples = samples; scope._deepWindowFileRate = data.SampleRateHz;
        scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0; scope._zoomOn = true;
        scope._enable[0].IsChecked = true; scope.CursorsVerticalCheck.IsChecked = true;
        scope._cursorTimeA = 0; scope._cursorTimeB = 1;
        long buckets = 0, hiddenTotal = 0, edgeTotal = 0;
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            for (int trial = 0; trial < total; trial++)
            {
                int first = rng.Next(size - 1), end = rng.Next(first + 2, size + 1);
                int requested = trial % 11 == 0 ? 4096 : rng.Next(1, 65);
                scope.ScopeZoomChart.SparseBudgetCap = requested * 4;
                scope.FakePosition = trial % 3 == 0 ? -100 : 1;
                scope.FakeVdiv = trial % 2 == 0 ? .5 : 2;
                scope._cursorTimeA = first / 8.0; scope._cursorTimeB = (end - 1) / 8.0;
                if ((trial & 1) != 0) { double t = scope._cursorTimeA; scope._cursorTimeA = scope._cursorTimeB; scope._cursorTimeB = t; }
                int drawsBefore = scope.ScopeZoomChart.SparseDraws;
                scope.Zoom();
                double[] x = scope.ScopeZoomChart.LastX, y = scope.ScopeZoomChart.LastY;
                if (scope.ScopeZoomChart.SparseDraws != drawsBefore + 1 || x == null || y == null
                    || x.Length != y.Length || x.Length < 4 || x.Length % 4 != 0 || x.Length > requested * 4)
                    throw new InvalidOperationException("Connected preview shape/cap at view " + trial);
                int next = first, hidden = 0, edge = 0;
                for (int w = 0; w < x.Length; w += 4)
                {
                    int a = first + (int)Math.Round(x[w] * 8), z = first + (int)Math.Round(x[w + 3] * 8);
                    if (!Finite(x[w]) || !Finite(x[w + 3]) || a != next || z < a || z >= end
                        || x[w] != (a - first) / 8.0 || x[w + 3] != (z - first) / 8.0)
                        throw new InvalidOperationException("Connected preview coverage at view " + trial);
                    next = z + 1;
                    bool inside = false, bad = false; int min = a, max = a;
                    for (int i = a; i <= z; i++)
                    {
                        if (i > a && seams.Contains(i)) inside = true;
                        double value = samples[i];
                        if (!Finite(value) || !Finite((value - scope.FakePosition) / scope.FakeVdiv)) bad = true;
                        if (Finite(value) && (!Finite(samples[min]) || value < samples[min])) min = i;
                        if (Finite(value) && (!Finite(samples[max]) || value > samples[max])) max = i;
                    }
                    bool isEdge = a > first && seams.Contains(a);
                    if (inside || bad)
                    {
                        hidden++;
                        if (!Same(x[w + 1], x[w]) || !Same(x[w + 2], x[w + 3]))
                            throw new InvalidOperationException("Connected hidden-bucket times at view " + trial);
                        for (int j = 0; j < 4; j++) if (!double.IsNaN(y[w + j]))
                            throw new InvalidOperationException("Connected hidden bucket draws data at view " + trial);
                    }
                    else
                    {
                        int p = Math.Min(min, max), q = Math.Max(min, max);
                        int[] indices = { a, p, q, z };
                        for (int j = 0; j < 4; j++)
                        {
                            double expectedY = isEdge && j == 0 ? double.NaN
                                : (samples[indices[j]] - scope.FakePosition) / scope.FakeVdiv;
                            if (!Same(x[w + j], (indices[j] - first) / 8.0) || !Same(y[w + j], expectedY))
                                throw new InvalidOperationException("Connected transform/extremum at view " + trial + ", point " + j);
                        }
                        if (isEdge) edge++;
                    }
                    buckets++;
                }
                if (next != end || !scope._zoomTraceNote.Contains(hidden + " coarse bucket(s) hidden; " + edge + " edge break(s)"))
                    throw new InvalidOperationException("Connected preview extent/count at view " + trial);
                foreach (int seam in seams)
                {
                    if (seam <= first || seam >= end) continue;
                    double cut = (seam - first) / 8.0; bool have = false; double prior = 0;
                    for (int i = 0; i < x.Length; i++)
                    {
                        if (double.IsNaN(y[i])) { have = false; continue; }
                        if (!Finite(y[i]) || (have && prior < cut && x[i] >= cut))
                            throw new InvalidOperationException("Connected preview bridged a seam at view " + trial);
                        prior = x[i]; have = true;
                    }
                }
                hiddenTotal += hidden; edgeTotal += edge;
            }
        }
        finally { scope.ClosePyramidPreview(); }
        if (buckets < 5000 || hiddenTotal < 500 || edgeTotal < 10)
            throw new InvalidOperationException("Connected oracle did not exercise enough clean/hidden/edge buckets.");
        Console.WriteLine("PYR-L7 connected raw oracle: " + total + " viewports, " + buckets
            + " buckets (hidden=" + hiddenTotal + ", edge=" + edgeTotal + ") PASS");
        return total;
    }
}
