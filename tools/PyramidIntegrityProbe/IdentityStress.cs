// Repeated real worker/lease transitions with deterministic barriers. Not a proof of all schedules.
using System;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

internal static class IdentityStress
{
    private static CapturePyramidSlot Controlled(Func<CaptureData, long, CancellationToken, CapturePyramidView> build)
    {
        var ctor = typeof(CapturePyramidSlot).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null,
            new[] { typeof(Func<CaptureData, long, CancellationToken, CapturePyramidView>) }, null);
        if (ctor == null) throw new InvalidOperationException("No synthetic builder constructor.");
        return (CapturePyramidSlot)ctor.Invoke(new object[] { build });
    }
    private static void Wait(WaitHandle wait, string name)
    { if (!wait.WaitOne(10000)) throw new TimeoutException("identity stress: " + name); }
    internal static int Run()
    {
        const int rounds = 120; int overlap = 0, requested = 0, unrequested = 0;
        for (int round = 0; round < rounds; round++)
        {
            var built = new ManualResetEvent(false); var release = new ManualResetEvent(false);
            var done = new AutoResetEvent(false); int jobs = 0, active = 0;
            var data = new CaptureData { Samples = new[] { 1.0, 2, 3, 4 }, SampleRateHz = 10 };
            var slot = Controlled(delegate(CaptureData d, long budget, CancellationToken token) {
                int n = Interlocked.Increment(ref jobs);
                if (Interlocked.Increment(ref active) != 1) Interlocked.Increment(ref overlap);
                try
                {
                    var view = CapturePyramidView.BuildOwned(d, budget, token);
                    if (n == 1) { built.Set(); Wait(release, "release old worker"); }
                    return view;
                }
                finally { Interlocked.Decrement(ref active); }
            });
            try
            {
                string detail; var state = slot.Request(data, delegate { done.Set(); }, out detail);
                if (state != CapturePyramidSlotState.Building) throw new InvalidOperationException("first admission");
                Wait(built, "old snapshot"); data.Samples = new[] { 101.0, 102, 103, 104 };
                if ((round & 1) == 0)
                {
                    requested++;
                    if (slot.Request(data, delegate { done.Set(); }, out detail) != CapturePyramidSlotState.Waiting)
                        throw new InvalidOperationException("replacement did not wait");
                }
                else unrequested++;
                release.Set(); Wait(done, "discard notification"); CapturePyramidSlot.Lease old;
                if (slot.TryAcquire(data, out old)) { old.Dispose(); throw new InvalidOperationException("stale snapshot leased"); }
                if (slot.Request(data, delegate { done.Set(); }, out detail) != CapturePyramidSlotState.Building)
                    throw new InvalidOperationException("replacement not admitted");
                Wait(done, "new snapshot"); CapturePyramidSlot.Lease fresh;
                if (!slot.TryAcquire(data, out fresh)) throw new InvalidOperationException("missing new lease");
                using (fresh)
                {
                    var buckets = new EnvelopeBucket[1]; var x = new double[4]; var y = new double[4]; int hidden, edge;
                    fresh.FillTrace(0, 2, 1, 10, 0, 0, 1, buckets, x, y, out hidden, out edge);
                    if (y[0] != 101 || jobs != 2) throw new InvalidOperationException("wrong identity published");
                }
            }
            finally { release.Set(); slot.Dispose(); built.Dispose(); release.Dispose(); done.Dispose(); }
        }
        if (overlap != 0 || requested != rounds / 2 || unrequested != rounds / 2)
            throw new InvalidOperationException("identity stress coverage/overlap");
        Console.WriteLine("Identity stress: {0} replacements ({1} requested / {2} unrequested), {3} overlapping builders.",
            rounds, requested, unrequested, overlap);
        return rounds;
    }
}
