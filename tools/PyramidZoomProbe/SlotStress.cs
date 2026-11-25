// Bounded concurrency stress around the real Slot, with artificial builders.
// It is not a measurement of the UI, total RAM, or OS scheduling guarantees.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class SlotStress
{
    internal static int Run()
    {
        const int workers = 6, perWorker = 50;
        int activeBuilds = 0, overlappingBuilds = 0, completed = 0, rejectedWhileLeased = 0;
        var failures = new List<string>(); var failureGate = new object();
        var go = new ManualResetEvent(false); var threads = new Thread[workers];
        var ctor = typeof(CapturePyramidSlot).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(Func<CaptureData, long, CancellationToken, CapturePyramidView>) }, null);
        if (ctor == null) throw new InvalidOperationException("Missing test builder constructor.");
        for (int worker = 0; worker < workers; worker++)
        {
            int id = worker;
            threads[worker] = new Thread(delegate() {
                var changed = new AutoResetEvent(false);
                var source = new double[256]; for (int i = 0; i < source.Length; i++) source[i] = id * 1000 + i;
                var owner = new CaptureData { Samples = source, SampleRateHz = 8 };
                Func<CaptureData, long, CancellationToken, CapturePyramidView> builder = delegate(CaptureData data, long budget, CancellationToken token) {
                    if (Interlocked.Increment(ref activeBuilds) != 1) Interlocked.Increment(ref overlappingBuilds);
                    try { Thread.Sleep(1); return CapturePyramidView.BuildOwned(data, budget, token); }
                    finally { Interlocked.Decrement(ref activeBuilds); }
                };
                var slot = (CapturePyramidSlot)ctor.Invoke(new object[] { builder });
                try
                {
                    if (!go.WaitOne(10000)) throw new TimeoutException("stress start");
                    for (int n = 0; n < perWorker; n++)
                    {
                        CapturePyramidSlot.Lease lease = null; var timer = Stopwatch.StartNew();
                        while (lease == null)
                        {
                            string detail; var state = slot.Request(owner, delegate { changed.Set(); }, out detail);
                            if (state == CapturePyramidSlotState.Unavailable) throw new InvalidOperationException("stress build refused: " + detail);
                            if (state == CapturePyramidSlotState.Ready) slot.TryAcquire(owner, out lease);
                            if (lease == null)
                            {
                                if (timer.ElapsedMilliseconds > 15000) throw new TimeoutException("stress admission");
                                changed.WaitOne(5);
                            }
                        }
                        try
                        {
                            var scratch = new EnvelopeBucket[4]; var x = new double[16]; var y = new double[16]; int hidden, edge;
                            int points = lease.FillTrace(0, source.Length, 4, 8, 0, 0, 1, scratch, x, y, out hidden, out edge);
                            if (points < 4 || y[0] != source[0] || hidden != 0 || edge != 0)
                                throw new InvalidOperationException("stress wrong owner or projection");
                            if (n % 3 == 0)
                            {
                                slot.Retire();
                                using (var contender = new CapturePyramidSlot())
                                {
                                    string detail;
                                    if (contender.Request(owner, null, out detail) != CapturePyramidSlotState.Waiting)
                                        throw new InvalidOperationException("retired lease released its claim early");
                                    Interlocked.Increment(ref rejectedWhileLeased);
                                }
                                bool cancelled = false;
                                try { lease.FillTrace(0, 2, 4, 8, 0, 0, 1, scratch, x, y, out hidden, out edge); }
                                catch (OperationCanceledException) { cancelled = true; }
                                if (!cancelled) throw new InvalidOperationException("retired query remained publishable");
                            }
                        }
                        finally { lease.Dispose(); slot.Retire(); }
                        Interlocked.Increment(ref completed);
                    }
                }
                catch (Exception ex) { lock (failureGate) failures.Add("worker " + id + ": " + ex); }
                finally { slot.Dispose(); changed.Dispose(); }
            });
            threads[worker].IsBackground = true; threads[worker].Start();
        }
        go.Set();
        bool joined = true; foreach (Thread thread in threads) joined &= thread.Join(30000);
        go.Dispose();
        if (!joined || failures.Count != 0 || completed != workers * perWorker
            || rejectedWhileLeased != workers * 17 || overlappingBuilds != 0)
            throw new InvalidOperationException("Concurrent slot stress failed: joined=" + joined + ", completed=" + completed
                + ", held-lease rejections=" + rejectedWhileLeased + ", overlaps=" + overlappingBuilds
                + ", errors=" + string.Join(" | ", failures.ToArray()));
        Console.WriteLine("PYR-L8 slot stress: " + completed + " jobs across " + workers + " threads; "
            + rejectedWhileLeased + " retired-lease admissions rejected; overlapping builders=" + overlappingBuilds + " PASS");
        return completed;
    }
}
