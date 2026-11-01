// The actual ScopeTapHub and Core ring run here; only the transport type is a stub.
// Feed data are synthetic and cannot establish physical capture continuity.
using System;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Transport { public sealed class EnfDevice { } }
internal static class HubFixture
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static ScopeTapProducer Start(string mode)
    {
        ScopeTapProducer p; ScopeTapHub.RunStarted(1, 1000, mode, 16, AcquisitionProvenance.Default, out p); return p;
    }
    private static double[] Range(int begin, int count)
    { var a = new double[count]; for (int i = 0; i < count; i++) a[i] = begin + i; return a; }
    public static int Main()
    {
        using (ScopeTapHub.Subscribe())
        {
            var p = Start("rolling"); var h = ScopeTapHub.Current; var ch = ScopeTapHub.Channels[0];
            ScopeTapHub.TryFeedChunk(p, 0, Range(0, 16), null); long end;
            var data = new double[64]; int n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("rolling snapshot returns full available window and atomic feed position", n == 16 && end == 16 && data[0] == 0 && data[15] == 15);
            long sameEnd; n = ch.SnapshotLatestForMeasurement(data, h, out sameEnd);
            Check("unchanged snapshot retains the same position", n == 16 && sameEnd == end);
            ScopeTapHub.TryNoteGap(p, 0, 4); ScopeTapHub.TryFeedChunk(p, 0, Range(16, 20), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("rolling measurement does not cross a known hub gap", n == 20 && end == 36 && data[0] == 16 && data[19] == 35);
            p = Start("rolling"); h = ScopeTapHub.Current;
            ScopeTapHub.TryFeedChunk(p, 0, Range(10, 20), null);
            var changedFrontEnd = new ScopeChannel(); changedFrontEnd.Configure(10, ChannelCoupling.DC, false, false);
            ScopeTapHub.TryFeedChunk(p, 0, Range(50, 20), changedFrontEnd);
            n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("changed front-end settings do not sew old and new measurement epochs", n == 20 && data[0] == 50 && end == 40,
                "n=" + n + " first=" + data[0]);
            ScopeTapHub.TrySetStreamRate(p, 2000); h = ScopeTapHub.Current;
            n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("new rate header cannot relabel an older feed", n == 0, "n=" + n);
            ScopeTapHub.TryFeedObservedChunk(p, 0, Range(70, 20), null, ScopeTapHub.MsoSubscriptionEpoch);
            n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("unverified front-end feed is refused as a measurement", n == 0, "n=" + n);
            ScopeTapRunHeader staleHeader = h; p = Start("triggered"); h = ScopeTapHub.Current;
            bool f1 = ScopeTapHub.TryFeedTriggeredWindow(true, p, new object(), 0, Range(100, 24), null);
            bool f2 = ScopeTapHub.TryFeedTriggeredWindow(true, p, new object(), 0, Range(200, 20), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end);
            Check("triggered snapshot contains only newest trigger window", f1 && f2 && n == 20 && end == 44 && data[0] == 200 && data[19] == 219);
            n = ch.SnapshotLatestForMeasurement(data, staleHeader, out end);
            Check("stale run id refuses the snapshot", n == 0);
            n = ch.SnapshotLatestForMeasurement(null, h, out end);
            Check("null destination is empty", n == 0 && end == 0);

            p = Start("rolling"); h = ScopeTapHub.Current;
            ScopeTapHub.TryFeedChunk(p, 0, Range(0, 32), null);
            object window; long version, epoch1, epoch2, epoch3, epoch4;
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch1);
            ScopeTapHub.TryFeedChunk(p, 0, Range(32, 16), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch2);
            Check("ordinary primary feeds keep the channel-local population epoch", n == 48 && epoch1 == epoch2);
            ScopeTapHub.TryFeedChunk(p, 1, Range(0, 32), null); ScopeTapHub.TryNoteGap(p, 1, 4);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch3);
            Check("another channel's feed and gap cannot change the primary epoch", n == 48 && epoch3 == epoch2);
            var changed = new ScopeChannel(); changed.Configure(10, ChannelCoupling.DC, false, false);
            ScopeTapHub.TryFeedChunk(p, 0, Range(48, 20), changed);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch3);
            Check("front-end change advances the primary epoch under the sample-copy lock", n == 20 && epoch3 != epoch2 && data[0] == 48);
            ScopeTapHub.TryNoteGap(p, 0, 5); ScopeTapHub.TryFeedChunk(p, 0, Range(68, 20), changed);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch4);
            Check("noted primary gap advances the population epoch and retains only post-gap data", n == 20 && epoch4 != epoch3 && data[0] == 68);
            bool marked = ScopeTapHub.TryMarkFrontEndUnverified(p, 0, ScopeTapHub.MsoSubscriptionEpoch);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch1);
            Check("unverified front-end marker advances epoch and refuses stale samples", marked && n == 0 && epoch1 != epoch4);
            ScopeTapHub.TryFeedChunk(p, 0, Range(88, 20), changed);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch2);
            Check("verified front-end recovery publishes only the new population", n == 20 && data[0] == 88 && epoch2 != epoch1);
            p = Start("triggered"); h = ScopeTapHub.Current;
            ScopeTapHub.TryFeedTriggeredWindow(true, p, new object(), 0, Range(1, 20), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch1);
            ScopeTapHub.TryFeedTriggeredWindow(true, p, new object(), 0, Range(2, 20), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch2);
            Check("distinct triggered windows with the same observed configuration share one population epoch", n == 20 && epoch1 == epoch2);

            p = Start("rolling"); h = ScopeTapHub.Current; int done = 0, errors = 0, reads = 0, checkpoints = 0;
            ScopeTapProducer owner = p; ScopeTapRunHeader runHeader = h;
            using (var checkpoint = new AutoResetEvent(false))
            using (var observed = new AutoResetEvent(false))
            {
                var writer = new Thread(delegate()
                {
                    for (int group = 0; group < 20; group++)
                    {
                        for (int j = 0; j < 150; j++)
                        {
                            int i = group * 150 + j;
                            if (!ScopeTapHub.TryFeedChunk(owner, 0, Range(i * 8, 8), null)) Interlocked.Increment(ref errors);
                            if ((j & 7) == 0) Thread.Yield();
                        }
                        checkpoint.Set();
                        if (!observed.WaitOne(5000)) { Interlocked.Increment(ref errors); break; }
                    }
                    Volatile.Write(ref done, 1);
                });
                writer.Start();
                do
                {
                    var samples = new double[32]; long at; int count = ch.SnapshotLatestForMeasurement(samples, runHeader, out at);
                    if (count > 0 && (samples[count - 1] != at - 1 || samples[0] != at - count)) Interlocked.Increment(ref errors);
                    reads++;
                    if (checkpoint.WaitOne(0))
                    {
                        checkpoints++;
                        count = ch.SnapshotLatestForMeasurement(samples, runHeader, out at);
                        if (at != checkpoints * 150L * 8L || count == 0
                            || samples[count - 1] != at - 1 || samples[0] != at - count) Interlocked.Increment(ref errors);
                        observed.Set();
                    }
                } while (Volatile.Read(ref done) == 0);
                writer.Join();
            }
            Check("concurrent copied samples and feed position are one snapshot", errors == 0 && checkpoints == 20,
                "reads=" + reads + " checkpoints=" + checkpoints + " errors=" + errors);

            // Repeatedly cross gap boundaries while a reader snapshots. For
            // each returned chunk, its sample generation and epoch must agree.
            p = Start("rolling"); h = ScopeTapHub.Current; ScopeTapHub.TryFeedChunk(p, 0, Range(0, 20), null);
            n = ch.SnapshotLatestForMeasurement(data, h, out end, out window, out version, out epoch1);
            long initialEpoch = epoch1; int epochDone = 0, epochErrors = n == 20 ? 0 : 1, epochReads = 0, epochChecks = 0;
            ScopeTapProducer epochOwner = p; ScopeTapRunHeader epochHeader = h;
            using (var ready = new AutoResetEvent(false))
            using (var observed = new AutoResetEvent(false))
            {
                var writer = new Thread(delegate()
                {
                    for (int group = 1; group <= 30; group++)
                    {
                        if (!ScopeTapHub.TryNoteGap(epochOwner, 0, 1)
                            || !ScopeTapHub.TryFeedChunk(epochOwner, 0, Range(group * 1000, 20), null))
                            Interlocked.Increment(ref epochErrors);
                        ready.Set();
                        if (!observed.WaitOne(5000)) { Interlocked.Increment(ref epochErrors); break; }
                    }
                    Volatile.Write(ref epochDone, 1);
                });
                writer.Start();
                do
                {
                    var samples = new double[32]; long at, v, e; object w;
                    int count = ch.SnapshotLatestForMeasurement(samples, epochHeader, out at, out w, out v, out e);
                    if (count > 0)
                    {
                        int group = (int)(samples[0] / 1000);
                        if (count != 20 || e != initialEpoch + group || samples[19] != group * 1000 + 19)
                            Interlocked.Increment(ref epochErrors);
                    }
                    epochReads++;
                    if (ready.WaitOne(0)) { epochChecks++; observed.Set(); }
                } while (Volatile.Read(ref epochDone) == 0);
                writer.Join();
            }
            Check("concurrent samples and observed population epochs remain atomic across gaps",
                epochErrors == 0 && epochChecks == 30, "reads=" + epochReads + " checkpoints=" + epochChecks + " errors=" + epochErrors);
        }
        Console.WriteLine("MEASUREMENT REAL HUB: " + pass + " passed / " + fail + " failed (synthetic; no device/WPF)");
        return fail == 0 ? 0 : 1;
    }
}
