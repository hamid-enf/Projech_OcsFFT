using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Enf.OcsFFT.App.Services;

// Exercises the real app hub's bounded scratch-buffer ownership. This is a
// synthetic concurrency test, not a WPF, Windows, hardware or peak-RAM test.
internal static class MsoScratchBufferChecks
{
    private static int passed, failed;

    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] MSO scratch: " + name); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ReturnOversized(int length)
    {
        double[] buffer = ScopeTapHub.RentMsoScratch(0, length);
        var weak = new WeakReference(buffer);
        ScopeTapHub.ReturnMsoScratch(0, buffer);
        return weak;
    }

    private static void ExerciseConcurrentLeases()
    {
        const int workers = 8, iterations = 1200, length = 97;
        var buffers = new double[workers][];
        var threads = new Thread[workers];
        var allLeased = new CountdownEvent(workers);
        var release = new ManualResetEventSlim(false);
        int corrupt = 0, completed = 0, exceptions = 0;
        for (int i = 0; i < workers; i++)
        {
            int id = i;
            threads[i] = new Thread(delegate()
            {
                try
                {
                    double[] row = ScopeTapHub.RentMsoScratch(0, length);
                    buffers[id] = row;
                    row[0] = id + 1;
                    allLeased.Signal();
                    if (!release.Wait(10000)) throw new TimeoutException("lease barrier timed out");
                    if (row[0] != id + 1) Interlocked.Increment(ref corrupt);
                    ScopeTapHub.ReturnMsoScratch(0, row);
                    for (int n = 0; n < iterations; n++)
                    {
                        row = ScopeTapHub.RentMsoScratch(0, length);
                        double value = id * (iterations + 1) + n + 1;
                        row[0] = value;
                        row[length - 1] = -value;
                        if ((n & 7) == 0) Thread.Yield();
                        if (row[0] != value || row[length - 1] != -value)
                            Interlocked.Increment(ref corrupt);
                        ScopeTapHub.ReturnMsoScratch(0, row);
                        Interlocked.Increment(ref completed);
                    }
                }
                catch (Exception) { Interlocked.Increment(ref exceptions); }
            });
            threads[i].IsBackground = true;
            threads[i].Start();
        }
        bool reached = allLeased.Wait(10000);
        var unique = new HashSet<double[]>();
        bool correctLength = true;
        foreach (double[] buffer in buffers)
        {
            if (buffer == null || buffer.Length != length) correctLength = false;
            else unique.Add(buffer);
        }
        release.Set();
        bool joined = true;
        foreach (Thread thread in threads) if (!thread.Join(10000)) joined = false;
        Check(reached && correctLength && unique.Count == workers,
            "eight simultaneous leases of one physical slot are distinct and exact-sized");
        Check(joined && exceptions == 0 && corrupt == 0 && completed == workers * iterations,
            "9600 concurrent rent/write/return cycles never share a live buffer");
        if (joined) { allLeased.Dispose(); release.Dispose(); }
    }

    internal static int Run(out int failures)
    {
        passed = failed = 0;
        Check(ScopeTapHub.Channels.Length == 2, "current hub has two physical analog slots");
        Check(ScopeTapHub.MaxRetainedMsoScratchSamples == 65536,
            "each retained slot is capped at 65536 doubles (512 KiB payload)");

        // A rent removes the slot before another caller can get it. The
        // caller must never return a row whose ownership was published.
        double[] first = ScopeTapHub.RentMsoScratch(0, 32);
        Check(first.Length == 32, "a fresh lease has exactly the requested depth");
        first[0] = 123;
        ScopeTapHub.ReturnMsoScratch(0, first);
        double[] reused = ScopeTapHub.RentMsoScratch(0, 32);
        Check(object.ReferenceEquals(first, reused) && reused[0] == 123,
            "a returned matching lease is reused without assuming it was cleared");
        double[] concurrent = ScopeTapHub.RentMsoScratch(0, 32);
        Check(!object.ReferenceEquals(reused, concurrent),
            "a second outstanding lease cannot alias the first");
        ScopeTapHub.ReturnMsoScratch(0, reused);
        ScopeTapHub.ReturnMsoScratch(0, concurrent);
        double[] kept = ScopeTapHub.RentMsoScratch(0, 32);
        double[] discarded = ScopeTapHub.RentMsoScratch(0, 32);
        Check(object.ReferenceEquals(kept, reused) && !object.ReferenceEquals(discarded, concurrent),
            "only one returned lease is retained per physical slot");

        ScopeTapHub.ReturnMsoScratch(0, kept);
        double[] otherDepth = ScopeTapHub.RentMsoScratch(0, 33);
        double[] oldDepth = ScopeTapHub.RentMsoScratch(0, 32);
        Check(otherDepth.Length == 33 && oldDepth.Length == 32
            && !object.ReferenceEquals(kept, oldDepth),
            "a different requested depth never receives a larger or stale-size buffer");
        ScopeTapHub.ReturnMsoScratch(0, oldDepth);
        double[] slotZero = ScopeTapHub.RentMsoScratch(0, 32);
        double[] slotOne = ScopeTapHub.RentMsoScratch(1, 32);
        Check(!object.ReferenceEquals(slotZero, slotOne), "physical slots have independent leases");
        ScopeTapHub.ReturnMsoScratch(0, slotZero);
        ScopeTapHub.ReturnMsoScratch(1, slotOne);
        ScopeTapHub.ReturnMsoScratch(0, null);
        Check(true, "returning no buffer is harmless for partial or throwing attempts");

        int limit = ScopeTapHub.MaxRetainedMsoScratchSamples;
        double[] atLimit = ScopeTapHub.RentMsoScratch(0, limit);
        ScopeTapHub.ReturnMsoScratch(0, atLimit);
        double[] atLimitAgain = ScopeTapHub.RentMsoScratch(0, limit);
        Check(object.ReferenceEquals(atLimit, atLimitAgain), "the inclusive retention limit is reusable");
        ScopeTapHub.ReturnMsoScratch(0, atLimitAgain);
        double[] prepared = ScopeTapHub.TryTakeMsoScratch(0, limit);
        Check(object.ReferenceEquals(prepared, atLimitAgain), "preparation takes an existing exact-size lease without allocation");
        Check(ScopeTapHub.TryTakeMsoScratch(0, limit) == null, "preparation returns null when no scratch is available");
        ScopeTapHub.ReturnMsoScratch(0, prepared);
        Check(ScopeTapHub.TryTakeMsoScratch(0, limit + 1) == null
            && object.ReferenceEquals(ScopeTapHub.TryTakeMsoScratch(0, limit), prepared),
            "an oversized preparation neither retains nor evicts smaller cached scratch");
        double[] aboveLimit = ScopeTapHub.RentMsoScratch(0, limit + 1);
        ScopeTapHub.ReturnMsoScratch(0, aboveLimit);
        double[] aboveAgain = ScopeTapHub.RentMsoScratch(0, limit + 1);
        Check(aboveAgain.Length == limit + 1 && !object.ReferenceEquals(aboveLimit, aboveAgain),
            "oversized buffers are never reused");
        // Empty the slot first, including a wrong-sized retained mutant.
        // Otherwise a prior mutant array could occupy the slot and conceal
        // retention of this new weak target. NoInlining keeps the target
        // out of this method's live locals.
        ScopeTapHub.TryTakeMsoScratch(0, limit);
        WeakReference oversized = ReturnOversized(limit + 1);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Check(!oversized.IsAlive, "a returned oversized buffer is not retained by the idle pool");
        ScopeTapHub.ReturnMsoScratch(0, atLimitAgain);
        ExerciseConcurrentLeases();
        failures = failed;
        return passed;
    }
}
