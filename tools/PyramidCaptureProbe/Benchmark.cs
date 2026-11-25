// Optional synthetic benchmark. It can allocate well over 90 MB. Not WPF.
using System;
using System.Diagnostics;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class Benchmark
{
    internal static int Run()
    {
        const int count = 5000000, budget = 4096, loops = 500;
        var source = new double[count];
        for (int i = 0; i < count; i++) source[i] = (i % 1001) * .001;
        source[321234] = -100; source[4001234] = 250; source[1234567] = double.NaN;
        var capture = new CaptureData { Samples = source,
            Gaps = new[] { new CaptureGap(2500000, 3) }, GapsTotalMissing = 3 };
        long beforeManaged = GC.GetTotalMemory(true);
        var process = Process.GetCurrentProcess();
        process.Refresh(); long beforeWorking = process.WorkingSet64;
        var timer = Stopwatch.StartNew();
        var index = CapturePyramidView.BuildOwned(capture, 48000000);
        timer.Stop();
        long afterManaged = GC.GetTotalMemory(false);
        process.Refresh(); long afterWorking = process.WorkingSet64;
        Console.WriteLine("BUILD samples=" + count + " elapsed_ms=" + timer.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
            + " declared_extra_payload_bytes=" + index.AdditionalPayloadBytes
            + " observed_managed_delta=" + (afterManaged - beforeManaged)
            + " observed_working_set_delta=" + (afterWorking - beforeWorking)
            + " source_payload_bytes=" + (8L * count));
        var scratch = new EnvelopeBucket[budget]; var x = new double[budget * 4]; var y = new double[budget * 4];
        int hidden, edge, points = 0;
        for (int i = 0; i < 30; i++)
            points = index.FillTrace(i, count - i, budget, 10, -5, 0, 1, scratch, x, y, out hidden, out edge);
        var durations = new double[loops]; int maxHidden = 0;
        for (int i = 0; i < loops; i++)
        {
            long start = Stopwatch.GetTimestamp();
            points = index.FillTrace(i % 301, count - i % 151, budget, 10, -5, 0, 1,
                scratch, x, y, out hidden, out edge);
            durations[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            maxHidden = Math.Max(maxHidden, hidden);
        }
        Array.Sort(durations);
        Console.WriteLine("QUERY runs=" + loops + " last_points=" + points
            + " p50_ms=" + durations[loops / 2].ToString("F4", CultureInfo.InvariantCulture)
            + " p95_ms=" + durations[loops * 95 / 100].ToString("F4", CultureInfo.InvariantCulture)
            + " p99_ms=" + durations[loops * 99 / 100].ToString("F4", CultureInfo.InvariantCulture)
            + " max_ms=" + durations[loops - 1].ToString("F4", CultureInfo.InvariantCulture)
            + " hidden_max=" + maxHidden);
        var direct = new double[10]; CaptureTracePoints result = null;
        for (int i = 0; i < direct.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            result = CaptureTraceProjection.Create(source, new[] { 2500000 }, 10, 0, budget);
            direct[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }
        Array.Sort(direct);
        Console.WriteLine("DIRECT runs=" + direct.Length + " points=" + result.X.Length
            + " median_ms=" + direct[direct.Length / 2].ToString("F3", CultureInfo.InvariantCulture)
            + " max_ms=" + direct[direct.Length - 1].ToString("F3", CultureInfo.InvariantCulture)
            + " output_element_payload_bytes=" + (16L * result.X.Length)
            + " bucket_partition_differs=true");
        Console.WriteLine("Synthetic snapshot and direct query only; memory deltas are not peak RAM or total budgets.");
        return 0;
    }
}
