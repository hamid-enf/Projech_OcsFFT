using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

// Comparison with the frozen pre-change snapshot and real per-channel hub.
// Synthetic feeds/timing only: this is not WPF, Windows, a real board, peak
// RAM, physical synchronization, or a guarantee of live-view availability.
internal static class Program
{
    private delegate bool Snapshot(int depth, out double[][] rows, out double rate, out string reason);
    private static readonly Snapshot[] Methods = { SnapshotBenchMethods.Baseline, CurrentSnapshot };
    private static readonly string[] Labels = { "baseline", "current" };

    // The current production method also accepts an optional freshness stamp.
    // A method-group conversion cannot omit optional parameters, so adapt the
    // historical four-argument benchmark delegate without changing the source.
    private static bool CurrentSnapshot(int depth, out double[][] rows, out double rate, out string reason)
    {
        return SnapshotBenchMethods.Current(depth, out rows, out rate, out reason, null);
    }
    private static volatile bool stopProducer;
    private static long produced;
    private static Exception producerError;

    private static double[] MakeRow(int seed, int count)
    {
        var row = new double[count];
        for (int i = 0; i < count; i++) row[i] = seed * 0.25 + i;
        if (count > 4 && (seed & 15) == 0) row[3] = double.NaN;
        return row;
    }

    private static bool Equal(bool oldOk, double[][] oldRows, double oldRate, string oldReason,
        bool newOk, double[][] newRows, double newRate, string newReason)
    {
        if (oldOk != newOk || oldReason != newReason
            || BitConverter.DoubleToInt64Bits(oldRate) != BitConverter.DoubleToInt64Bits(newRate)) return false;
        if (oldRows == null || newRows == null) return oldRows == null && newRows == null;
        if (oldRows.Length != newRows.Length) return false;
        for (int c = 0; c < oldRows.Length; c++)
        {
            if (oldRows[c] == null || newRows[c] == null)
            {
                if (oldRows[c] != null || newRows[c] != null) return false;
                continue;
            }
            if (object.ReferenceEquals(oldRows[c], newRows[c]) || oldRows[c].Length != newRows[c].Length) return false;
            for (int i = 0; i < oldRows[c].Length; i++)
                if (BitConverter.DoubleToInt64Bits(oldRows[c][i]) != BitConverter.DoubleToInt64Bits(newRows[c][i])) return false;
        }
        return true;
    }

    private static bool CompareOne(int depth, int caseId)
    {
        double[][] oldRows, newRows; double oldRate, newRate; string oldReason, newReason;
        bool oldOk = SnapshotBenchMethods.Baseline(depth, out oldRows, out oldRate, out oldReason);
        bool newOk = SnapshotBenchMethods.Current(depth, out newRows, out newRate, out newReason);
        if (Equal(oldOk, oldRows, oldRate, oldReason, newOk, newRows, newRate, newReason)) return true;
        Console.Error.WriteLine("Parity mismatch case={0}, depth={1}, old={2}/{3}, new={4}/{5}",
            caseId, depth, oldOk, oldReason, newOk, newReason);
        return false;
    }

    private static bool Feed(ScopeTapProducer owner, bool triggered, object key, int channel, double[] values)
    {
        if (values.Length == 0) return true;
        return triggered
            ? ScopeTapHub.TryFeedTriggeredWindow(true, owner, key, channel, values, null)
            : ScopeTapHub.TryFeedChunk(owner, channel, values, null);
    }

    private static bool CheckSeamOracle(Snapshot method, int depth, bool gap,
        double[][] before, double[][] after)
    {
        double[][] rows; double rate; string reason;
        if (!method(depth, out rows, out rate, out reason) || rows == null || rows.Length != 2
            || reason != null || rate != 1000) return false;
        int available = gap ? after[0].Length : ScopeTapChannel.RingCapacity;
        int wanted = Math.Min(depth, available);
        int total = before[0].Length + after[0].Length;
        for (int c = 0; c < rows.Length; c++)
        {
            if (rows[c] == null || rows[c].Length != wanted) return false;
            for (int i = 0; i < wanted; i++)
            {
                int position = total - wanted + i;
                double expected = position < before[c].Length
                    ? before[c][position] : after[c][position - before[c].Length];
                if (BitConverter.DoubleToInt64Bits(rows[c][i]) != BitConverter.DoubleToInt64Bits(expected)) return false;
            }
        }
        return true;
    }

    private static int CheckSeams()
    {
        int failed = 0;
        int[] depths = { 1, 4096, 65536, 65537, ScopeTapChannel.RingCapacity };
        for (int withGap = 0; withGap < 2; withGap++)
        {
            ScopeTapProducer owner;
            ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
            var first = new[] { MakeRow(16, ScopeTapChannel.RingCapacity - 31), MakeRow(17, ScopeTapChannel.RingCapacity - 31) };
            var last = new[] { MakeRow(32, 64), MakeRow(33, 64) };
            for (int c = 0; c < 2; c++)
            {
                if (!Feed(owner, false, null, c, first[c])) failed++;
                if (withGap != 0 && !ScopeTapHub.TryNoteGap(owner, c, 3)) failed++;
                if (!Feed(owner, false, null, c, last[c])) failed++;
            }
            foreach (int depth in depths)
            {
                if (!CompareOne(depth, 3000 + withGap * 10 + depth)) failed++;
                foreach (Snapshot method in Methods)
                    if (!CheckSeamOracle(method, depth, withGap != 0, first, last)) failed++;
            }
        }
        return failed;
    }

    private static int Parity()
    {
        const int cases = 2400;
        var random = new Random(24681357);
        int failed = 0;
        using (ScopeTapHub.Subscribe())
        {
            for (int i = 0; i < cases; i++)
            {
                int pattern = i % 12;
                bool triggered = pattern == 8 || pattern == 9 || pattern == 10;
                double sampleRate = 1000.0 + (i % 5);
                ScopeTapProducer owner;
                ScopeTapHub.RunStarted(2, sampleRate, triggered ? "triggered" : "rolling", 16,
                    AcquisitionProvenance.Default, out owner);
                int n = 1 + random.Next(90);
                int n0 = pattern == 0 || pattern == 3 ? 0 : n;
                int n1 = pattern == 0 || pattern == 2 || pattern == 10 ? 0 : n;
                if (pattern == 4) n1 = n + 1;
                object key0 = new object(); object key1 = pattern == 9 ? new object() : key0;
                if (!Feed(owner, triggered, key0, 0, MakeRow(i, n0))
                    || !Feed(owner, triggered, key1, 1, MakeRow(i + 1, n1))) failed++;
                if (pattern == 5)
                {
                    if (!ScopeTapHub.TryNoteGap(owner, 0, 3) || !ScopeTapHub.TryNoteGap(owner, 1, 3)
                        || !Feed(owner, false, null, 0, MakeRow(i + 2, 3))
                        || !Feed(owner, false, null, 1, MakeRow(i + 3, 3))) failed++;
                }
                if (pattern == 6 && !ScopeTapHub.TryMarkFrontEndUnverified(owner, 0, ScopeTapHub.MsoSubscriptionEpoch)) failed++;
                if (pattern == 7) ScopeTapHub.SetStreamRate(sampleRate + 1);
                int depth = i % 31 == 0 ? 0 : 1 + random.Next(256);
                if (!CompareOne(depth, i)) failed++;
            }
            int[] depths = { 65536, 65537, ScopeTapChannel.RingCapacity };
            for (int i = 0; i < depths.Length; i++)
            {
                for (int mode = 0; mode < 2; mode++)
                {
                    ScopeTapProducer owner;
                    ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
                    if (mode == 1 && (!Feed(owner, false, null, 0, MakeRow(1, 16))
                        || !Feed(owner, false, null, 1, MakeRow(2, 16)))) failed++;
                    if (!CompareOne(depths[i], cases + i * 2 + mode)) failed++;
                }
            }
            failed += CheckSeams();
        }
        if (failed != 0) Console.Error.WriteLine("MSO-S parity FAIL: {0} failures.", failed);
        else Console.WriteLine("MSO-S parity PASS: {0} deterministic cases, 6 retention/ring boundaries, and 10 seam/gap cases against an independent tail oracle (synthetic).", cases);
        return failed;
    }

    private static double Percentile(long[] values, double quantile)
    {
        var sorted = (long[])values.Clone(); Array.Sort(sorted);
        return sorted[(int)Math.Ceiling(values.Length * quantile) - 1] * 1000.0 / Stopwatch.Frequency;
    }

    private static void StartRun(int dataCount, int populatedChannels)
    {
        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default);
        if (dataCount <= 0) return;
        double[] data = MakeRow(1, dataCount);
        for (int c = 0; c < populatedChannels; c++) ScopeTapHub.FeedChunk(c, data, null);
    }

    private static void Stable(int run, int variant, int dataCount, int populated, int depth, int attempts)
    {
        StartRun(dataCount, populated);
        Snapshot method = Methods[variant];
        double[][] rows; double rate; string reason;
        for (int i = 0; i < 20; i++) method(depth, out rows, out rate, out reason);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int gen2Before = GC.CollectionCount(2), accepted = 0;
        var times = new long[attempts];
        for (int i = 0; i < attempts; i++)
        {
            long start = Stopwatch.GetTimestamp();
            if (method(depth, out rows, out rate, out reason)) accepted++;
            times[i] = Stopwatch.GetTimestamp() - start;
            GC.KeepAlive(rows);
        }
        Console.WriteLine("stable run={0} {1} inputs={2}x{3} depth={4} accepted={5}/{6} p50/p95/p99={7:F3}/{8:F3}/{9:F3}ms gen2={10}",
            run, Labels[variant], populated, dataCount, depth, accepted, attempts,
            Percentile(times, .50), Percentile(times, .95), Percentile(times, .99),
            GC.CollectionCount(2) - gen2Before);
    }

    private static void Contended(int run, int variant, int depth, int attempts, int spin)
    {
        StartRun(depth, 2);
        stopProducer = false; produced = 0; producerError = null;
        double[] data = MakeRow(1, 64);
        var ready = new ManualResetEventSlim(false);
        var producer = new Thread(delegate()
        {
            try
            {
                ready.Set();
                while (!stopProducer)
                {
                    ScopeTapHub.FeedChunk(0, data, null);
                    ScopeTapHub.FeedChunk(1, data, null);
                    Interlocked.Increment(ref produced);
                    if (spin > 0) Thread.SpinWait(spin);
                }
            }
            catch (Exception ex) { producerError = ex; }
        });
        producer.IsBackground = true; producer.Start();
        if (!ready.Wait(10000)) throw new TimeoutException("synthetic producer did not start");
        Snapshot method = Methods[variant];
        double[][] rows; double rate; string reason;
        for (int i = 0; i < 100; i++) method(depth, out rows, out rate, out reason);
        var times = new long[attempts];
        int accepted = 0, changed = 0, position = 0, other = 0;
        long before = Interlocked.Read(ref produced);
        int gen2Before = GC.CollectionCount(2);
        var wall = Stopwatch.StartNew();
        try
        {
            for (int i = 0; i < attempts; i++)
            {
                long started = Stopwatch.GetTimestamp();
                bool ok = method(depth, out rows, out rate, out reason);
                times[i] = Stopwatch.GetTimestamp() - started;
                if (ok) accepted++;
                else if (reason != null && reason.IndexOf("channel state changed", StringComparison.Ordinal) >= 0) changed++;
                else if (reason != null && reason.IndexOf("feed positions differ", StringComparison.Ordinal) >= 0) position++;
                else other++;
            }
        }
        finally { wall.Stop(); stopProducer = true; }
        if (!producer.Join(10000)) throw new TimeoutException("synthetic producer did not stop");
        ready.Dispose();
        if (producerError != null) throw new InvalidOperationException("synthetic producer failed", producerError);
        long pairs = Interlocked.Read(ref produced) - before;
        LockMeterReport wait0 = ScopeTapHub.Channels[0].LockReport().CopyInWait;
        LockMeterReport wait1 = ScopeTapHub.Channels[1].LockReport().CopyInWait;
        LockMeterReport copy0 = ScopeTapHub.Channels[0].LockReport().SnapshotHold;
        LockMeterReport copy1 = ScopeTapHub.Channels[1].LockReport().SnapshotHold;
        Console.WriteLine("contended run={0} {1} depth={2} spin={3} accepted={4}/{5} changed={6} position={7} other={8} p50/p95/p99={9:F3}/{10:F3}/{11:F3}ms gen2={12} feed-pairs/s={13:F0}",
            run, Labels[variant], depth, spin, accepted, attempts, changed, position, other,
            Percentile(times, .50), Percentile(times, .95), Percentile(times, .99),
            GC.CollectionCount(2) - gen2Before, pairs / wall.Elapsed.TotalSeconds);
        Console.WriteLine("  producer gate waits (last 256): CH1 {0}; CH2 {1}", wait0.DescribeUs(), wait1.DescribeUs());
        Console.WriteLine("  snapshot gate holds (last 256): CH1 {0}; CH2 {1}", copy0.DescribeUs(), copy1.DescribeUs());
    }

    private static void PairedStable(int run, int attempts)
    {
        const int depth = 65536;
        StartRun(depth, 2);
        var times = new[] { new long[attempts], new long[attempts] };
        var collections = new int[2];
        double[][] rows; double rate; string reason;
        for (int i = 0; i < 20; i++)
        {
            Methods[0](depth, out rows, out rate, out reason);
            Methods[1](depth, out rows, out rate, out reason);
        }
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        for (int i = 0; i < attempts; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                int variant = (i + j) & 1;
                int gen2 = GC.CollectionCount(2);
                long start = Stopwatch.GetTimestamp();
                bool ok = Methods[variant](depth, out rows, out rate, out reason);
                times[variant][i] = Stopwatch.GetTimestamp() - start;
                collections[variant] += GC.CollectionCount(2) - gen2;
                if (!ok || rows == null || rows.Length != 2
                    || rows[0].Length != depth || rows[1].Length != depth)
                    throw new InvalidOperationException("stable paired snapshot failed: " + reason);
                GC.KeepAlive(rows);
            }
        }
        for (int variant = 0; variant < 2; variant++)
            Console.WriteLine("paired-full run={0} {1} depth={2} p50/p95/p99/max={3:F3}/{4:F3}/{5:F3}/{6:F3}ms gen2-in-call={7}/{8}",
                run, Labels[variant], depth, Percentile(times[variant], .50), Percentile(times[variant], .95),
                Percentile(times[variant], .99), Percentile(times[variant], 1.0), collections[variant], attempts);
    }

    private static void Benchmark()
    {
        Console.WriteLine("Synthetic benchmark runtime={0} OS={1} frequency={2}; no WPF/board or peak-RAM claim.",
            Environment.Version, Environment.OSVersion, Stopwatch.Frequency);
        Console.WriteLine("Gen2 counts are process-wide; gate percentiles use the last 256 samples. Paired runs share a process but not a schedule.");
        using (ScopeTapHub.Subscribe())
        {
            for (int run = 0; run < 3; run++)
            {
                int a = run % 2, b = 1 - a;
                foreach (int variant in new[] { a, b })
                {
                    Stable(run, variant, 0, 0, 65536, 100);
                    Stable(run, variant, 4096, 2, 65536, 100);
                    Stable(run, variant, 65536, 2, 65536, 100);
                    Stable(run, variant, 4096, 2, 4096, 1000);
                }
                foreach (int variant in new[] { b, a })
                {
                    Contended(run, variant, 4096, 3000, 0);
                    Contended(run, variant, 4096, 3000, 1000);
                    Contended(run, variant, 65536, 600, 1000);
                }
                PairedStable(run, 600);
            }
        }
        Console.WriteLine("The buffer cap bounds retained idle scratch only: two current physical slots x 65536 doubles = 1 MiB payload, not total or peak RAM.");
    }

    private static void Paced(int run, int variant, int depth, int periodMs, int durationMs, int spin)
    {
        StartRun(depth, 2);
        stopProducer = false; produced = 0; producerError = null;
        var ready = new ManualResetEventSlim(false);
        double[] data = MakeRow(1, 64);
        var producer = new Thread(delegate()
        {
            try
            {
                ready.Set();
                while (!stopProducer)
                {
                    ScopeTapHub.FeedChunk(0, data, null); ScopeTapHub.FeedChunk(1, data, null);
                    Interlocked.Increment(ref produced);
                    if (spin > 0) Thread.SpinWait(spin);
                }
            }
            catch (Exception ex) { producerError = ex; }
        });
        producer.IsBackground = true; producer.Start();
        if (!ready.Wait(10000)) throw new TimeoutException("synthetic producer did not start");
        double[][] rows; double rate; string reason;
        for (int i = 0; i < 50; i++) Methods[variant](depth, out rows, out rate, out reason);
        long before = Interlocked.Read(ref produced), maxTicks = 0, nextMs = 0;
        int accepted = 0, attempts = 0;
        var clock = Stopwatch.StartNew();
        try
        {
            while (clock.ElapsedMilliseconds < durationMs)
            {
                if (periodMs > 0)
                {
                    long remaining = nextMs - clock.ElapsedMilliseconds;
                    if (remaining > 0) { Thread.Sleep((int)Math.Min(remaining, 5)); continue; }
                }
                long started = Stopwatch.GetTimestamp();
                if (Methods[variant](depth, out rows, out rate, out reason)) accepted++;
                long elapsed = Stopwatch.GetTimestamp() - started;
                if (elapsed > maxTicks) maxTicks = elapsed;
                attempts++; nextMs += periodMs;
            }
        }
        finally { clock.Stop(); stopProducer = true; }
        if (!producer.Join(10000)) throw new TimeoutException("synthetic producer did not stop");
        ready.Dispose();
        if (producerError != null) throw new InvalidOperationException("synthetic producer failed", producerError);
        LockMeterReport wait0 = ScopeTapHub.Channels[0].LockReport().CopyInWait;
        LockMeterReport wait1 = ScopeTapHub.Channels[1].LockReport().CopyInWait;
        Console.WriteLine("paced run={0} {1} depth={2} period={3}ms duration={4}ms spin={5} accepted={6}/{7} feed-pairs/s={8:F0} wait-mean-us={9:F2}/{10:F2} wait-max-us={11:F1}/{12:F1} snapshot-max-ms={13:F3}",
            run, Labels[variant], depth, periodMs, clock.ElapsedMilliseconds, spin, accepted, attempts,
            (Interlocked.Read(ref produced) - before) / clock.Elapsed.TotalSeconds, wait0.AvgNs / 1000, wait1.AvgNs / 1000,
            wait0.MaxNs / 1000, wait1.MaxNs / 1000, maxTicks * 1000.0 / Stopwatch.Frequency);
    }

    private static void PacedBenchmark()
    {
        Console.WriteLine("Fixed-duration synthetic comparisons: 160ms is only a simulated reader cadence, not WPF or hardware.");
        Console.WriteLine("Wait means/maxima include warmup; the unpaced reader deliberately floods the producer.");
        using (ScopeTapHub.Subscribe())
        {
            for (int run = 0; run < 2; run++)
            {
                int a = run % 2, b = 1 - a;
                foreach (int variant in new[] { a, b }) Paced(run, variant, 49152, 160, 1920, 1000);
                foreach (int variant in new[] { b, a }) Paced(run, variant, 4096, 0, 600, 0);
            }
        }
    }

    private static int Main(string[] args)
    {
        if (args.Length > 1 || (args.Length == 1 && args[0] != "--benchmark" && args[0] != "--paced"))
        {
            Console.Error.WriteLine("Usage: MsoSnapshotPerfProbe [--benchmark|--paced]");
            return 2;
        }
        try
        {
            if (Parity() != 0) return 1;
            if (args.Length == 1 && args[0] == "--benchmark") Benchmark();
            if (args.Length == 1 && args[0] == "--paced") PacedBenchmark();
            return 0;
        }
        catch (Exception ex)
        {
            stopProducer = true;
            Console.Error.WriteLine("MSO-S probe error: " + ex);
            return 1;
        }
        finally { ScopeTapHub.RunStopped(); }
    }
}
