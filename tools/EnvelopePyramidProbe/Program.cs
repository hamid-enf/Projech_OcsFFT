// Standalone numerical oracle/benchmark: this is not WPF or a renderer.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Enf.OcsFFT.Core.Streams;

internal static class EnvelopePyramidProbe
{
    private static bool EqualOrNaN(double a, double b)
    {
        return a == b || (double.IsNaN(a) && double.IsNaN(b));
    }

    private static void CheckOracle()
    {
        var random = new Random(222);
        long checkedBuckets = 0;
        foreach (int n in new[] { 0, 1, 2, 63, 64, 65, 127, 128, 129, 1000, 10001 })
        {
            var source = new double[n];
            for (int i = 0; i < n; i++)
            {
                source[i] = i % 47 == 0 ? double.NaN
                    : i % 71 == 0 ? double.PositiveInfinity
                    : i % 89 == 0 ? double.NegativeInfinity
                    : random.NextDouble() * 200 - 100;
            }
            EnvelopePyramid pyramid = EnvelopePyramid.BuildSnapshot(source);
            for (int k = 0; k < 1000; k++)
            {
                int from = random.Next(n + 1), to = random.Next(n + 1);
                if (from > to) { int swap = from; from = to; to = swap; }
                int budget = random.Next(1, 131);
                var output = new EnvelopeBucket[budget];
                int written = pyramid.FillBuckets(from, to, budget, output);
                int next = from;
                if (written > budget || (from == to && written != 0)
                    || (from != to && written < 1))
                    throw new InvalidOperationException("Invalid bucket count.");
                for (int j = 0; j < written; j++)
                {
                    EnvelopeBucket item = output[j];
                    if (item.StartIndex != next || item.EndExclusive <= next || item.EndExclusive > to)
                        throw new InvalidOperationException("The range is not partitioned exactly.");
                    next = item.EndExclusive;
                    double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                    bool any = false, hole = false;
                    for (int i = item.StartIndex; i < item.EndExclusive; i++)
                    {
                        double value = source[i];
                        if (double.IsNaN(value) || double.IsInfinity(value)) { hole = true; continue; }
                        if (!any || value < lo) lo = value;
                        if (!any || value > hi) hi = value;
                        any = true;
                    }
                    if (!any) { lo = double.NaN; hi = double.NaN; }
                    if (!EqualOrNaN(lo, item.Minimum) || !EqualOrNaN(hi, item.Maximum) || hole != item.HasGap)
                        throw new InvalidOperationException("Oracle mismatch: n=" + n
                            + " bucket=" + item.StartIndex + ".." + item.EndExclusive);
                    checkedBuckets++;
                }
                if (next != to) throw new InvalidOperationException("Range coverage is incomplete.");
            }
            if (n > 1)
            {
                double previous = source[1];
                source[1] = double.NaN;
                var output = new EnvelopeBucket[1];
                pyramid.FillBuckets(1, 2, 1, output);
                if (!EqualOrNaN(previous, output[0].Minimum))
                    throw new InvalidOperationException("Snapshot did not own its data.");
            }
        }
        Console.WriteLine("ORACLE ranges=11000 buckets=" + checkedBuckets + " PASSED");
    }

    private static void CheckExhaustive()
    {
        long ranges = 0, buckets = 0;
        var output = new EnvelopeBucket[16];
        for (int n = 0; n <= 65; n++)
        {
            var source = new double[n];
            for (int i = 0; i < n; i++)
                source[i] = i % 13 == 0 ? double.NaN
                    : i % 17 == 0 ? double.PositiveInfinity
                    : i % 19 == 0 ? double.NegativeInfinity : (i % 7) - 4;
            EnvelopePyramid pyramid = EnvelopePyramid.BuildBorrowed(source);
            for (int from = 0; from <= n; from++)
            for (int to = from; to <= n; to++)
            for (int budget = 1; budget <= 16; budget++)
            {
                int written = pyramid.FillBuckets(from, to, budget, output);
                int next = from;
                if (written > budget || (from == to && written != 0)
                    || (from != to && written == 0))
                    throw new InvalidOperationException("Invalid exhaustive bucket count.");
                for (int j = 0; j < written; j++)
                {
                    EnvelopeBucket item = output[j];
                    if (item.StartIndex != next || item.EndExclusive <= next || item.EndExclusive > to)
                        throw new InvalidOperationException("Exhaustive range is not partitioned exactly.");
                    next = item.EndExclusive;
                    double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                    bool any = false, hole = false;
                    for (int i = item.StartIndex; i < item.EndExclusive; i++)
                    {
                        double value = source[i];
                        if (double.IsNaN(value) || double.IsInfinity(value)) { hole = true; continue; }
                        if (!any || value < lo) lo = value;
                        if (!any || value > hi) hi = value;
                        any = true;
                    }
                    if (!any) { lo = double.NaN; hi = double.NaN; }
                    if (!EqualOrNaN(lo, item.Minimum) || !EqualOrNaN(hi, item.Maximum) || hole != item.HasGap)
                        throw new InvalidOperationException("Exhaustive extrema/gap mismatch.");
                    buckets++;
                }
                if (next != to) throw new InvalidOperationException("Exhaustive range coverage is incomplete.");
                ranges++;
            }
        }
        Console.WriteLine("EXHAUSTIVE ranges=" + ranges + " buckets=" + buckets + " PASSED");
    }

    private static void Measure(EnvelopePyramid pyramid, int n, int[] starts, int[] ends,
        EnvelopeBucket[] output, string label)
    {
        for (int i = 0; i < 200; i++) pyramid.FillBuckets(starts[i], ends[i], 1024, output);
        var times = new double[starts.Length];
        long allocationBefore = GC.GetAllocatedBytesForCurrentThread();
        int maxCount = 0;
        for (int i = 0; i < times.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            int count = pyramid.FillBuckets(starts[i], ends[i], 1024, output);
            times[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (count > maxCount) maxCount = count;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocationBefore;
        Array.Sort(times);
        Console.WriteLine("QUERY n=" + n + " kind=" + label + " iterations=" + times.Length
            + " buckets_max=" + maxCount + " p50_ms=" + times[times.Length / 2].ToString("F4")
            + " p95_ms=" + times[times.Length * 95 / 100].ToString("F4")
            + " p99_ms=" + times[times.Length * 99 / 100].ToString("F4")
            + " max_ms=" + times[times.Length - 1].ToString("F4") + " alloc_bytes=" + allocated);
    }

    private static void Benchmark(int n)
    {
        var source = new double[n];
        for (int i = 0; i < n; i++) source[i] = (i % 1001) * 0.001;
        source[n / 2] = 1234;
        source[n / 3] = -4321;
        Stopwatch timer = Stopwatch.StartNew();
        EnvelopePyramid pyramid = EnvelopePyramid.BuildBorrowed(source);
        timer.Stop();
        var output = new EnvelopeBucket[1024];
        if (pyramid.FillBuckets(0, n, 1, output) != 1
            || output[0].Minimum != -4321 || output[0].Maximum != 1234)
            throw new InvalidOperationException("Full-record impulses were lost.");
        if (pyramid.FillBuckets(n / 2, n / 2 + 1, 1024, output) != 1 || output[0].Maximum != 1234)
            throw new InvalidOperationException("Single-sample zoom was lost.");
        Console.WriteLine("BUILD n=" + n + " build_ms=" + timer.Elapsed.TotalMilliseconds.ToString("F3")
            + " summary_bytes=" + pyramid.SummaryPayloadBytes + " source_bytes=" + (n * 8L)
            + " impulses=preserved");

        var starts = new int[2000];
        var ends = new int[2000];
        for (int i = 0; i < starts.Length; i++) { starts[i] = i % 997; ends[i] = n - i % 499; }
        Measure(pyramid, n, starts, ends, output, "almost-full");
        var random = new Random(918273);
        int zoom = Math.Max(1000, n / 1000);
        for (int i = 0; i < starts.Length; i++) { starts[i] = random.Next(n - zoom); ends[i] = starts[i] + zoom; }
        Measure(pyramid, n, starts, ends, output, "zoom-0.1pct");
        if (n == 5000000)
        {
            foreach (int span in new[] { 100, 1000, 4000, 8000, 16000, 32000, 64000, 128000, 256000 })
            {
                for (int i = 0; i < starts.Length; i++) { starts[i] = random.Next(n - span); ends[i] = starts[i] + span; }
                Measure(pyramid, n, starts, ends, output, "span-" + span);
            }
        }
    }

    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length > 1 || (args.Length == 1 && args[0] != "--benchmark" && args[0] != "--exhaustive"))
        {
            Console.Error.WriteLine("Usage: EnvelopePyramidProbe [--benchmark|--exhaustive]");
            return 2;
        }
        Console.WriteLine("Runtime: " + RuntimeInformation.FrameworkDescription
            + "; process: " + RuntimeInformation.ProcessArchitecture);
        CheckOracle();
        if (args.Length == 1 && args[0] == "--benchmark")
        {
            foreach (int n in new[] { 5000000, 50000000 }) Benchmark(n);
        }
        else if (args.Length == 1 && args[0] == "--exhaustive")
        {
            CheckExhaustive();
        }
        else
        {
            Console.WriteLine("Pass --exhaustive for all small ranges, or --benchmark for 5M/50M samples (at least 506 MB).");
        }
        return 0;
    }
}
