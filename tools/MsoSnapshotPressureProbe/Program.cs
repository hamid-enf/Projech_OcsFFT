// Optional pressure experiment. The gate here is a test-only candidate and
// never changes the product. Real hub and snapshot; synthetic feeds/readers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport { public sealed class EnfDevice { } }

internal static class Program
{
    private sealed class ReaderResult
    {
        public long Accepted, Refused, Busy, Attempts;
    }

    private static int gate, stop;
    private static long pairs;
    private static Exception failure;

    private static void RecordFailure(Exception ex)
    {
        Interlocked.CompareExchange(ref failure, ex, null);
    }

    private static void Run(int readers, bool gated, bool staggered, int run)
    {
        gate = stop = 0; pairs = 0; failure = null;
        ScopeTapProducer owner;
        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
        long epoch = ScopeTapHub.MsoSubscriptionEpoch;
        var front = ChannelFrontEndState.Raw();
        var block = new double[64];
        var initial = new double[49152];
        if (!ScopeTapHub.TryFeedObservedChunk(owner, 0, initial, front, epoch)
            || !ScopeTapHub.TryFeedObservedChunk(owner, 1, initial, front, epoch))
            throw new InvalidOperationException("Could not prefill the synthetic hub.");

        using (var start = new ManualResetEventSlim(false))
        {
            var elapsed = Stopwatch.StartNew();
            long startTicks = 0;
            var durations = new List<double>();
            var producer = new Thread(delegate()
            {
                try
                {
                    start.Wait();
                    while (Volatile.Read(ref stop) == 0)
                    {
                        long t = Stopwatch.GetTimestamp();
                        if (!ScopeTapHub.TryFeedObservedChunk(owner, 0, block, front, epoch)
                            || !ScopeTapHub.TryFeedObservedChunk(owner, 1, block, front, epoch))
                            throw new InvalidOperationException("Synthetic feed was refused.");
                        durations.Add((Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency);
                        Interlocked.Increment(ref pairs);
                        Thread.Sleep(1);
                    }
                }
                catch (Exception ex) { RecordFailure(ex); }
            });
            producer.IsBackground = true;
            var threads = new Thread[readers];
            var stats = new ReaderResult[readers];
            for (int j = 0; j < readers; j++)
            {
                int id = j;
                stats[j] = new ReaderResult();
                threads[j] = new Thread(delegate()
                {
                    try
                    {
                        start.Wait();
                        long period = Stopwatch.Frequency * 160 / 1000;
                        long next = startTicks + (staggered ? period * id / readers : 0);
                        while (Volatile.Read(ref stop) == 0)
                        {
                            while (Volatile.Read(ref stop) == 0 && Stopwatch.GetTimestamp() < next) Thread.Sleep(1);
                            if (Volatile.Read(ref stop) != 0) break;
                            next += period;
                            stats[id].Attempts++;
                            if (gated && Interlocked.CompareExchange(ref gate, 1, 0) != 0)
                            {
                                stats[id].Busy++;
                                continue;
                            }
                            try
                            {
                                double[][] rows; double rate; string reason;
                                if (LiveRetryBenchMethods.Live(49152, out rows, out rate, out reason)) stats[id].Accepted++;
                                else stats[id].Refused++;
                                GC.KeepAlive(rows);
                            }
                            finally { if (gated) Volatile.Write(ref gate, 0); }
                        }
                    }
                    catch (Exception ex) { RecordFailure(ex); }
                });
                threads[j].IsBackground = true;
            }
            producer.Start();
            foreach (Thread thread in threads) thread.Start();
            elapsed.Restart();
            startTicks = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 25;
            start.Set();
            Thread.Sleep(2600);
            Volatile.Write(ref stop, 1);
            if (!producer.Join(10000)) throw new TimeoutException("Synthetic producer did not stop.");
            foreach (Thread thread in threads)
                if (!thread.Join(10000)) throw new TimeoutException("Synthetic reader did not stop.");
            elapsed.Stop();
            if (failure != null) throw new InvalidOperationException("Synthetic worker failed.", failure);
            if (durations.Count == 0) throw new InvalidOperationException("Synthetic producer ran no feed pairs.");

            durations.Sort();
            string perReader = "";
            foreach (ReaderResult result in stats)
                perReader += (perReader.Length == 0 ? "" : "|") + result.Accepted + "/" + result.Refused + "/"
                    + result.Busy + "/" + result.Attempts;
            Console.WriteLine("readers={0} gate={1} timing={2} run={3} pairs/s={4:F0} producer-p50/p95/p99/max-ms={5:F3}/{6:F3}/{7:F3}/{8:F3} reader-ok/refused/busy/attempts={9}",
                readers, gated, staggered ? "staggered" : "synchronized", run, pairs / elapsed.Elapsed.TotalSeconds,
                durations[durations.Count / 2], durations[durations.Count * 95 / 100],
                durations[durations.Count * 99 / 100], durations[durations.Count - 1], perReader);
        }
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1 || args[0] != "--benchmark")
        {
            Console.WriteLine("Usage: MsoSnapshotPressureProbe --benchmark (about 1 minute; synthetic only)");
            return 2;
        }
        try
        {
            using (ScopeTapHub.Subscribe())
            {
                for (int run = 0; run < 3; run++)
                    foreach (int readers in new[] { 2, 4 })
                        foreach (bool staggered in new[] { false, true })
                        {
                            // Alternate A/B order across runs to reduce order bias.
                            if ((run & 1) == 0) { Run(readers, false, staggered, run); Run(readers, true, staggered, run); }
                            else { Run(readers, true, staggered, run); Run(readers, false, staggered, run); }
                        }
            }
            Console.WriteLine("MSO PRESSURE BENCHMARK COMPLETE (synthetic; no board or WPF claim).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MSO PRESSURE BENCHMARK ERROR: " + ex);
            return 1;
        }
    }
}
