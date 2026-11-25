using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

// Synthetic fixed-wall-time load only. Producer pair times include the two
// feed calls, scheduling and instrumentation; they are not raw lock waits or
// a real board latency. The report also gives the hub's own wait meters.
internal static class Program
{
    private delegate bool Snapshot(int depth, out double[][] rows, out double rate, out string reason);
    private static readonly string[] Names = { "no-reader", "single", "one-retry" };
    private static readonly Snapshot[] Methods = { null, LiveRetryBenchMethods.Once, LiveRetryBenchMethods.Live };
    private const int Limit = 2000000;
    private static volatile bool stop;
    private static long pairs;
    private static Exception writerError;
    private sealed class Times
    {
        private readonly long[] values = new long[Limit];
        private int recorded;
        private long total, max;
        public void Add(long value)
        {
            total++; if (value > max) max = value;
            // Fixed first-N samples: if saturated past the cap, explicitly
            // report truncation rather than calling it a full distribution.
            if (recorded < values.Length) values[recorded++] = value;
        }
        public long Count { get { return total; } }
        public int Recorded { get { return recorded; } }
        public double MsMax { get { return max * 1000.0 / Stopwatch.Frequency; } }
        public double P(double q)
        {
            if (recorded == 0) return 0;
            return values[Math.Max(0, (int)Math.Ceiling(recorded * q) - 1)] * 1000.0 / Stopwatch.Frequency;
        }
        public void Sort() { Array.Sort(values, 0, recorded); }
    }
    private sealed class Scenario
    {
        public readonly string Name; public readonly int Chunk, Spin, Depth, PeriodMs, DurationMs;
        public Scenario(string name, int chunk, int spin, int depth, int period, int duration)
        { Name = name; Chunk = chunk; Spin = spin; Depth = depth; PeriodMs = period; DurationMs = duration; }
    }
    private static int CheckStable()
    {
        int failed = 0;
        using (ScopeTapHub.Subscribe())
        {
            foreach (int depth in new[] { 1, 4096, 65536 })
            {
                ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default);
                double[] input = new double[depth];
                for (int i = 0; i < depth; i++) input[i] = i;
                ScopeTapHub.FeedChunk(0, input, null); ScopeTapHub.FeedChunk(1, input, null);
                double[][] a, b; double ar, br; string ae, be;
                bool aok = Methods[1](depth, out a, out ar, out ae), bok = Methods[2](depth, out b, out br, out be);
                if (!aok || !bok || ae != be || ar != br || a.Length != b.Length) { failed++; continue; }
                for (int c = 0; c < a.Length; c++)
                {
                    if (a[c].Length != depth || b[c].Length != depth || object.ReferenceEquals(a[c], b[c])) { failed++; continue; }
                    for (int i = 0; i < depth; i++) if (a[c][i] != b[c][i]) { failed++; break; }
                }
            }
        }
        return failed;
    }
    private static void Run(Scenario scenario, int variant, int round)
    {
        var producerTimes = new Times(); var readerTimes = new Times();
        ScopeTapProducer owner;
        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
        double[] block = new double[scenario.Chunk];
        double[] initial = new double[scenario.Depth];
        var front = ChannelFrontEndState.Raw();
        long epoch = ScopeTapHub.MsoSubscriptionEpoch;
        if (!ScopeTapHub.TryFeedObservedChunk(owner, 0, initial, front, epoch)
            || !ScopeTapHub.TryFeedObservedChunk(owner, 1, initial, front, epoch))
            throw new InvalidOperationException("prefill failed");
        stop = false; pairs = 0; writerError = null;
        var ready = new ManualResetEventSlim(false);
        var producer = new Thread(delegate()
        {
            try
            {
                ready.Set();
                while (!stop)
                {
                    long t = Stopwatch.GetTimestamp();
                    if (!ScopeTapHub.TryFeedObservedChunk(owner, 0, block, front, epoch)
                        || !ScopeTapHub.TryFeedObservedChunk(owner, 1, block, front, epoch))
                        throw new InvalidOperationException("feed rejected");
                    producerTimes.Add(Stopwatch.GetTimestamp() - t);
                    Interlocked.Increment(ref pairs);
                    if (scenario.Spin > 0) Thread.SpinWait(scenario.Spin);
                }
            }
            catch (Exception ex) { writerError = ex; }
        });
        producer.IsBackground = true; producer.Start();
        if (!ready.Wait(10000)) throw new TimeoutException("producer did not start");
        int accepted = 0, refused = 0; long nextMs = 0;
        var wall = Stopwatch.StartNew();
        try
        {
            if (variant == 0)
            {
                Thread.Sleep(scenario.DurationMs);
            }
            else
            {
                while (wall.ElapsedMilliseconds < scenario.DurationMs)
                {
                    if (scenario.PeriodMs > 0 && wall.ElapsedMilliseconds < nextMs)
                    {
                        int wait = (int)Math.Min(20, nextMs - wall.ElapsedMilliseconds);
                        if (wait > 0) Thread.Sleep(wait);
                        continue;
                    }
                    long start = Stopwatch.GetTimestamp();
                    double[][] rows; double rate; string reason;
                    bool ok = Methods[variant](scenario.Depth, out rows, out rate, out reason);
                    readerTimes.Add(Stopwatch.GetTimestamp() - start);
                    if (ok) accepted++; else refused++;
                    GC.KeepAlive(rows);
                    if (scenario.PeriodMs > 0)
                    {
                        nextMs += scenario.PeriodMs;
                        // No timer backlog: this is a cadence simulation, not WPF.
                        if (nextMs < wall.ElapsedMilliseconds) nextMs = wall.ElapsedMilliseconds + scenario.PeriodMs;
                    }
                }
            }
        }
        finally { stop = true; }
        if (!producer.Join(10000)) throw new TimeoutException("producer did not stop");
        wall.Stop(); ready.Dispose();
        if (writerError != null) throw new InvalidOperationException("producer failed", writerError);
        long totalPairs = Interlocked.Read(ref pairs);
        LockMeterReport w0 = ScopeTapHub.Channels[0].LockReport().CopyInWait;
        LockMeterReport w1 = ScopeTapHub.Channels[1].LockReport().CopyInWait;
        producerTimes.Sort(); readerTimes.Sort();
        Console.WriteLine("scenario={0} round={1} variant={2} chunk={3} spin={4} depth={5} period-ms={6} wall-s={7:F3} " +
            "accepted={8}/{9} producer-pairs-s={10:F0} pair-ms-p95/p99/max={11:F4}/{12:F4}/{13:F4} " +
            "reader-ms-p95/p99/max={14:F4}/{15:F4}/{16:F4} producer-samples={17}/{18} reader-samples={19}/{20} " +
            "gate-wait-max-us={21:F1}/{22:F1} gate-wait-p99-last256-us={23:F1}/{24:F1}",
            scenario.Name, round, Names[variant], scenario.Chunk, scenario.Spin, scenario.Depth, scenario.PeriodMs, wall.Elapsed.TotalSeconds,
            accepted, accepted + refused, totalPairs / wall.Elapsed.TotalSeconds,
            producerTimes.P(.95), producerTimes.P(.99), producerTimes.MsMax,
            readerTimes.P(.95), readerTimes.P(.99), readerTimes.MsMax,
            producerTimes.Recorded, producerTimes.Count, readerTimes.Recorded, readerTimes.Count,
            w0.MaxNs / 1000.0, w1.MaxNs / 1000.0, w0.P99Ns / 1000.0, w1.P99Ns / 1000.0);
    }
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            int failed = CheckStable();
            Console.WriteLine(failed == 0 ? "MSO-A perf parity PASS (stable, synthetic; no timing assertion)." : "MSO-A perf parity FAIL: {0}", failed);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length != 1 || args[0] != "--benchmark")
        {
            Console.Error.WriteLine("Usage: MsoLiveRetryPerfProbe [--benchmark]"); return 2;
        }
        if (CheckStable() != 0) { Console.Error.WriteLine("Stable preflight failed."); return 1; }
        Console.WriteLine("Synthetic fixed-wall workload; no Windows/WPF/board, losslessness, fairness, or peak-memory claim.");
        Console.WriteLine("Pair latency is measured externally per producer pair; gate p99 is only the latest 256 waits. Maxima include scheduling/GC.");
        var scenarios = new[] {
            new Scenario("paced-fast", 64, 1000, 49152, 160, 3200),
            new Scenario("paced-small", 16, 4000, 4096, 160, 3200),
            new Scenario("saturated", 256, 0, 4096, 0, 1200)
        };
        var random = new Random(30261030);
        using (ScopeTapHub.Subscribe())
        {
            for (int round = 0; round < 2; round++)
            {
                var runs = new List<Tuple<Scenario, int>>();
                foreach (var scenario in scenarios)
                    for (int variant = 0; variant < 3; variant++) runs.Add(Tuple.Create(scenario, variant));
                for (int i = runs.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1); var temp = runs[i]; runs[i] = runs[j]; runs[j] = temp;
                }
                foreach (var run in runs) Run(run.Item1, run.Item2, round);
            }
        }
        return 0;
    }
}
