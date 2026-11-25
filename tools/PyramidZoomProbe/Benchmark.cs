// Optional synthetic CPU timing; allocates large arrays, not a UI/RAM acceptance test.
using System;
using System.Diagnostics;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;
using LazyCaptureProbe;

internal static class Benchmark
{
    internal static int Run()
    {
        const int count = 2000000, loops = 50, budget = 2048;
        var source = new double[count];
        for (int i = 0; i < count; i++) source[i] = (i % 1000) * .001;
        var data = new CaptureData { Samples = source, SampleRateHz = 10,
            Gaps = new[] { new CaptureGap(count / 2, 1) }, GapsTotalMissing = 1 };
        var copy = new double[count]; var transformed = new double[count]; int directPoints = 0;
        var direct = new double[loops];
        for (int k = -3; k < loops; k++)
        {
            long start = Stopwatch.GetTimestamp();
            Array.Copy(source, copy, count);
            for (int i = 0; i < count; i++) transformed[i] = (copy[i] - .1) / .5;
            directPoints = CaptureTraceProjection.Create(transformed, new[] { count / 2 }, 10, 0, budget).X.Length;
            if (k >= 0) direct[k] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }
        var scope = new FakeScope(); scope._loadedCapture = data; scope._deepWindow[0] = source;
        scope._deepWindowFileSamples = source; scope._deepWindowFileRate = data.SampleRateHz;
        scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0; scope._activeSampleRate = 10;
        scope._zoomOn = true; scope._enable[0].IsChecked = true; scope.FakePosition = .1; scope.FakeVdiv = .5;
        scope.CursorsVerticalCheck.IsChecked = true; scope._cursorTimeA = 0; scope._cursorTimeB = (count - 1) / 10.0;
        var cached = new double[loops]; int cachedPoints;
        try
        {
            var ready = Stopwatch.StartNew();
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            ready.Stop();
            if (scope.ScopeZoomChart.SparseDraws != 1) throw new InvalidOperationException("The optional index did not become ready.");
            for (int k = -3; k < loops; k++)
            {
                long start = Stopwatch.GetTimestamp(); scope.Zoom();
                if (k >= 0) cached[k] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            }
            cachedPoints = scope.ScopeZoomChart.LastX.Length;
            Array.Sort(direct); Array.Sort(cached);
            Console.WriteLine("READY wall_ms=" + ready.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture)
                + " (includes direct fallback and worker scheduling)");
            Console.WriteLine("DIRECT copy+transform+projection: " + Percentiles(direct) + " points=" + directPoints);
            Console.WriteLine("CACHED extracted Scope+fake chart: " + Percentiles(cached) + " points=" + cachedPoints);
            Console.WriteLine("source_payload=" + (8L * count) + " bytes; direct_two_scratch_payload=" + (16L * count)
                + " bytes; owned_index_estimated_payload=" + (EnvelopePyramid.EstimateSnapshotPayloadBytes(count) + 4) + " bytes");
            Console.WriteLine("Different bucket partitions, timing stages and allocations; results are not a speedup guarantee, WPF, SciChart, peak RAM, board or acceptance.");
            return 0;
        }
        finally { scope.ClosePyramidPreview(); }
    }
    private static string Percentiles(double[] sorted)
    {
        return "p50=" + sorted[sorted.Length / 2].ToString("F3", CultureInfo.InvariantCulture)
            + " ms p95=" + sorted[sorted.Length * 95 / 100].ToString("F3", CultureInfo.InvariantCulture)
            + " ms max=" + sorted[sorted.Length - 1].ToString("F3", CultureInfo.InvariantCulture) + " ms";
    }
}
