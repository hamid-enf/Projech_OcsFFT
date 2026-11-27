// PYR-I1..I6: deterministic snapshot/owner tests. Synthetic, not WPF or a board.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class PyramidIntegrityTests
    {
        private static CaptureData Data(double first = 1)
        {
            return new CaptureData { Samples = new[] { first, 2.0, 3, 4, 5, 6, 7, 8 }, SampleRateHz = 10,
                Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1 };
        }
        private static double[] NewSamples(double first)
        { return new[] { first, 2.0, 3, 4, 5, 6, 7, 8 }; }
        private static void Wait(WaitHandle wait, string label)
        { if (!wait.WaitOne(10000)) throw new TimeoutException("PYR-I barrier: " + label); }
        private static CapturePyramidSlot Slot(CapturePyramidSlot.ReservationPool pool,
            Func<CaptureData, long, CancellationToken, CapturePyramidView> build = null)
        { return new CapturePyramidSlot(build ?? CapturePyramidView.BuildOwned, pool); }
        private static double First(CapturePyramidSlot.Lease lease)
        {
            int hidden, edge; var buckets = new EnvelopeBucket[1]; var x = new double[4]; var y = new double[4];
            lease.FillTrace(0, 2, 1, 10, 0, 0, 1, buckets, x, y, out hidden, out edge);
            return y[0];
        }
        public static void Run()
        {
            WindowSeams();
            ReadyIdentity();
            ReplacedBeforePublication();
            ReplacedWhileBuilding();
            FailureIdentity();
            RetiredLeaseBudget();
        }
        private static void WindowSeams()
        {
            var data = new CaptureData { Samples = new double[16], SampleRateHz = 10,
                Gaps = new[] { new CaptureGap(0, 1), new CaptureGap(2, 1), new CaptureGap(4, 1),
                    new CaptureGap(4, 1), new CaptureGap(8, 1), new CaptureGap(12, 1), new CaptureGap(16, 1) },
                GapsTotalMissing = 7 };
            var view = CapturePyramidView.BuildOwned(data, long.MaxValue);
            int[] current = CaptureGapBoundaries.ForWindow(data, 16, 2, 10);
            SelfTestHost.Check(current.Length == 2 && current[0] == 2 && current[1] == 6
                && view.MatchesWindowSeams(2, 10, current),
                "PYR-I1: duplicate and edge seams map to exact interior snapshot seams");
            data.Gaps = new[] { new CaptureGap(0, 1), new CaptureGap(2, 1), new CaptureGap(4, 1),
                new CaptureGap(4, 1), new CaptureGap(8, 1), new CaptureGap(14, 1), new CaptureGap(16, 1) };
            SelfTestHost.Check(view.MatchesWindowSeams(2, 10, CaptureGapBoundaries.ForWindow(data, 16, 2, 10)),
                "PYR-I1: valid changes outside the selected window do not invent a mismatch");
            SelfTestHost.Check(!view.MatchesWindowSeams(2, 10, new[] { 2, 5, 6 })
                && !view.MatchesWindowSeams(2, 10, new[] { 2 })
                && !view.MatchesWindowSeams(2, 10, new[] { 3, 6 }),
                "PYR-I1: added, removed and moved interior seams cannot match");
            SelfTestHost.Check(view.MatchesWindowSeams(2, 2, new int[0])
                && view.MatchesWindowSeams(16, 0, new int[0])
                && !view.MatchesWindowSeams(0, 16, new int[0]),
                "PYR-I1: empty and boundary-only windows work without hiding interior seams");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { view.MatchesWindowSeams(2, 10, new[] { 2, 2 }); },
                "PYR-I1: duplicate comparison input is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { view.MatchesWindowSeams(2, 10, new[] { 0, 2 }); },
                "PYR-I1: window-edge comparison input is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { view.MatchesWindowSeams(2, 10, new[] { 3, 2 }); },
                "PYR-I1: unordered comparison input is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { view.MatchesWindowSeams(15, 2, new int[0]); },
                "PYR-I1: an out-of-owner comparison window is refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(delegate { view.MatchesWindowSeams(0, 1, null); },
                "PYR-I1: a missing comparison list is not treated as an empty ledger");
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { view.MatchesWindowSeams(0, 16, current, cancel.Token); },
                    "PYR-I1: a cancelled seam comparison cannot report a match");
            }
            data.GapsTotalMissing = 99;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(data, 16, 2, 10); },
                "PYR-I1: a changed total outside the comparison is still validated first");
        }
        private static void ReadyIdentity()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var slot = Slot(pool);
            var done = new ManualResetEvent(false); var data = Data(); CapturePyramidSlot.Lease old = null;
            try
            {
                string detail; SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I2: a stable owner builds normally");
                Wait(done, "ready identity"); bool got = slot.TryAcquire(data, out old);
                SelfTestHost.Check(got && First(old) == 1, "PYR-I2: the first lease contains its owner's samples");
                data.Samples = NewSamples(101);
                CapturePyramidSlot.Lease stale;
                SelfTestHost.Check(!slot.TryAcquire(data, out stale) && old.IsRetired,
                    "PYR-I2: acquiring after a sample-array replacement retires the old lease");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { old.MatchesWindowSeams(0, 8, new[] { 4 }); },
                    "PYR-I2: retired leases cannot approve old seam comparisons");
                old.Dispose(); old = null; done.Reset();
                SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I2: after release a replacement reference can build");
                Wait(done, "new identity"); CapturePyramidSlot.Lease fresh;
                bool acquired = slot.TryAcquire(data, out fresh);
                SelfTestHost.Check(acquired && First(fresh) == 101, "PYR-I2: the new snapshot contains the replacement samples");
                if (acquired) fresh.Dispose();
                SelfTestHost.Check(!slot.TryAcquire(null, out stale), "PYR-I2: a null owner never leases a snapshot");
            }
            finally { if (old != null) old.Dispose(); slot.Dispose(); done.Dispose(); }
        }
        private static void ReplacedBeforePublication()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var built = new ManualResetEvent(false);
            var release = new ManualResetEvent(false); var done = new ManualResetEvent(false); int builds = 0;
            var data = Data();
            var slot = Slot(pool, delegate(CaptureData d, long budget, CancellationToken token) {
                int n = Interlocked.Increment(ref builds); var view = CapturePyramidView.BuildOwned(d, budget, token);
                if (n == 1) { built.Set(); Wait(release, "publication release"); }
                return view;
            });
            try
            {
                string detail; slot.Request(data, delegate { done.Set(); }, out detail); Wait(built, "snapshot built");
                data.Samples = NewSamples(101); release.Set(); Wait(done, "discarded publication notification");
                var field = typeof(CapturePyramidSlot).GetField("_ownerSamples", BindingFlags.NonPublic | BindingFlags.Instance);
                var ready = typeof(CapturePyramidSlot).GetField("_ready", BindingFlags.NonPublic | BindingFlags.Instance);
                // Examine worker state before TryAcquire can itself retire a
                // mistakenly published view and mask that publication bug.
                SelfTestHost.Check(field != null && ready != null && field.GetValue(slot) == null && ready.GetValue(slot) == null,
                    "PYR-I3: the worker discards the old snapshot and source without a later request");
                CapturePyramidSlot.Lease stale;
                SelfTestHost.Check(!slot.TryAcquire(data, out stale),
                    "PYR-I3: the discarded build cannot subsequently be leased");
                done.Reset(); SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I3: discarding the old worker releases admission for a fresh build");
                Wait(done, "replacement publication"); CapturePyramidSlot.Lease fresh;
                bool got = slot.TryAcquire(data, out fresh);
                SelfTestHost.Check(got && builds == 2 && First(fresh) == 101,
                    "PYR-I3: the replacement build publishes its own samples once");
                if (got) fresh.Dispose();
            }
            finally { release.Set(); slot.Dispose(); built.Dispose(); release.Dispose(); done.Dispose(); }
        }
        private static void ReplacedWhileBuilding()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var built = new ManualResetEvent(false);
            var release = new ManualResetEvent(false); var latest = new ManualResetEvent(false);
            var oldNotice = new ManualResetEvent(false); var data = Data(); int builds = 0; CancellationToken oldToken = default(CancellationToken);
            var slot = Slot(pool, delegate(CaptureData d, long budget, CancellationToken token) {
                int n = Interlocked.Increment(ref builds); var view = CapturePyramidView.BuildOwned(d, budget, token);
                if (n == 1) { oldToken = token; built.Set(); Wait(release, "build cancellation release"); }
                return view;
            });
            var other = Slot(pool);
            try
            {
                string detail; slot.Request(data, delegate { oldNotice.Set(); }, out detail); Wait(built, "old build");
                data.Samples = NewSamples(101);
                var waiting = slot.Request(data, delegate { latest.Set(); }, out detail);
                SelfTestHost.Check(waiting == CapturePyramidSlotState.Waiting && oldToken.IsCancellationRequested && detail.Contains("retiring"),
                    "PYR-I4: requesting a new source cancels the old in-flight worker and waits");
                SelfTestHost.Check(other.Request(Data(55), null, out detail) == CapturePyramidSlotState.Waiting,
                    "PYR-I4: the shared reservation stays held while the worker is retiring");
                release.Set(); Wait(latest, "latest callback");
                CapturePyramidSlot.Lease stale;
                SelfTestHost.Check(!oldNotice.WaitOne(0) && !slot.TryAcquire(data, out stale),
                    "PYR-I4: the old callback and old snapshot are not delivered");
                latest.Reset(); SelfTestHost.Check(slot.Request(data, delegate { latest.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I4: the latest source starts after worker release");
                Wait(latest, "new build"); CapturePyramidSlot.Lease fresh;
                bool got = slot.TryAcquire(data, out fresh);
                SelfTestHost.Check(got && builds == 2 && First(fresh) == 101, "PYR-I4: only replacement data become ready");
                if (got) fresh.Dispose();
            }
            finally { release.Set(); slot.Dispose(); other.Dispose(); built.Dispose(); release.Dispose(); latest.Dispose(); oldNotice.Dispose(); }
        }
        private static void FailureIdentity()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var done = new ManualResetEvent(false);
            var slot = Slot(pool); var data = new CaptureData { SampleRateHz = 10 };
            try
            {
                string detail;
                SelfTestHost.Check(slot.Request(data, null, out detail) == CapturePyramidSlotState.Unavailable,
                    "PYR-I5: missing retained samples are refused");
                data.Samples = NewSamples(101);
                SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I5: a replacement array clears the old admission failure");
                Wait(done, "admission retry"); CapturePyramidSlot.Lease lease; bool got = slot.TryAcquire(data, out lease);
                SelfTestHost.Check(got && First(lease) == 101, "PYR-I5: the accepted replacement actually builds");
                if (got) lease.Dispose(); slot.Retire(); done.Reset();
                data.GapsTruncated = true;
                slot.Request(data, delegate { done.Set(); }, out detail); Wait(done, "truncated failure");
                SelfTestHost.Check(slot.Request(data, null, out detail) == CapturePyramidSlotState.Unavailable && detail.Contains("truncated"),
                    "PYR-I5: a failed build is cached for the unchanged identity");
                data.GapsTruncated = false; data.Samples = NewSamples(201); done.Reset();
                SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I5: a different sample reference cannot inherit a stale build failure");
                Wait(done, "failure replacement"); got = slot.TryAcquire(data, out lease);
                SelfTestHost.Check(got && First(lease) == 201, "PYR-I5: the valid replacement recovers after the failed build");
                if (got) lease.Dispose();
            }
            finally { slot.Dispose(); done.Dispose(); }
        }
        private static void RetiredLeaseBudget()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var done = new ManualResetEvent(false);
            var slot = Slot(pool); var other = Slot(pool); var data = Data(); CapturePyramidSlot.Lease first = null, second = null;
            try
            {
                string detail; slot.Request(data, delegate { done.Set(); }, out detail); Wait(done, "leased ready");
                bool a = slot.TryAcquire(data, out first), b = slot.TryAcquire(data, out second);
                SelfTestHost.Check(a && b, "PYR-I6: independent old leases can coexist");
                data.Samples = NewSamples(101);
                var waiting = slot.Request(data, null, out detail);
                SelfTestHost.Check(waiting == CapturePyramidSlotState.Waiting && first.IsRetired && second.IsRetired,
                    "PYR-I6: replacement retires both leases but does not steal their reservation");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { First(first); },
                    "PYR-I6: a retired lease cannot project stale values");
                first.Dispose(); first.Dispose(); first = null;
                SelfTestHost.Check(other.Request(Data(55), null, out detail) == CapturePyramidSlotState.Waiting,
                    "PYR-I6: double-disposing one lease cannot free the other lease's claim");
                second.Dispose(); second = null; done.Reset();
                SelfTestHost.Check(slot.Request(data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-I6: final lease release permits the replacement worker");
                Wait(done, "leased replacement"); CapturePyramidSlot.Lease fresh;
                bool got = slot.TryAcquire(data, out fresh);
                SelfTestHost.Check(got && First(fresh) == 101, "PYR-I6: the later lease observes the new source");
                if (got) fresh.Dispose();
            }
            finally { if (first != null) first.Dispose(); if (second != null) second.Dispose(); slot.Dispose(); other.Dispose(); done.Dispose(); }
        }
    }
}
