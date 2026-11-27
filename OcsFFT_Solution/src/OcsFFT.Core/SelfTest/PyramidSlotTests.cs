// PYR-L1..L6: deterministic scheduler and lease tests; not WPF or a board.
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class PyramidSlotTests
    {
        private static CaptureData Data(double first)
        {
            return new CaptureData { Samples = new[] { first, 2.0, -10, 4, 5, 20, 7, 8 },
                SampleRateHz = 10, Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1 };
        }
        private static void Wait(WaitHandle handle, string context)
        { if (!handle.WaitOne(10000)) throw new TimeoutException("Synthetic pyramid test timed out: " + context); }
        private static CapturePyramidSlot Slot(CapturePyramidSlot.ReservationPool pool,
            Func<CaptureData, long, CancellationToken, CapturePyramidView> build = null)
        { return new CapturePyramidSlot(build ?? CapturePyramidView.BuildOwned, pool); }
        private static CapturePyramidSlotState Request(CapturePyramidSlot slot, CaptureData data,
            Action changed, out string detail)
        { return slot.Request(data, changed, out detail); }
        public static void Run()
        {
            SelfTestHost.Section("Capture pyramid lifecycle (synthetic)");
            GlobalAdmission();
            SupersededOwners();
            FailureAndRetry();
            LeasedLifetime();
            InputAdmission();
            ParallelReaders();
        }

        private static void GlobalAdmission()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var entered = new ManualResetEvent(false); var release = new ManualResetEvent(false);
            var doneA = new ManualResetEvent(false); var doneB = new ManualResetEvent(false);
            int builds = 0; long observedBudget = 0; var a = Data(1); var b = Data(9);
            var slotA = Slot(pool, delegate(CaptureData d, long budget, CancellationToken token) {
                Interlocked.Increment(ref builds); observedBudget = budget; entered.Set(); Wait(release, "global release");
                return CapturePyramidView.BuildOwned(d, budget, token);
            });
            var slotB = Slot(pool);
            try
            {
                string detail;
                var first = Request(slotA, a, delegate { doneA.Set(); }, out detail); Wait(entered, "first build");
                var again = Request(slotA, a, delegate { doneA.Set(); }, out detail);
                var blocked = Request(slotB, b, delegate { doneB.Set(); }, out detail);
                SelfTestHost.Check(first == CapturePyramidSlotState.Building && again == CapturePyramidSlotState.Building
                    && builds == 1 && observedBudget == CapturePyramidSlot.MaxAdditionalPayloadBytes,
                    "PYR-L1: repeated requests share one bounded in-flight build");
                SelfTestHost.Check(blocked == CapturePyramidSlotState.Waiting && detail.Contains("budget"),
                    "PYR-L1: a second scope cannot start an overlapping reserved index");
                release.Set(); Wait(doneA, "first completion");
                SelfTestHost.Check(Request(slotA, a, null, out detail) == CapturePyramidSlotState.Ready
                    && Request(slotB, b, null, out detail) == CapturePyramidSlotState.Waiting,
                    "PYR-L1: a completed cached index still owns the shared reservation");
                slotA.Retire();
                SelfTestHost.Check(Request(slotB, b, delegate { doneB.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L1: a retired unleased index makes the reservation reusable");
                Wait(doneB, "second completion");
                SelfTestHost.Check(Request(slotB, b, null, out detail) == CapturePyramidSlotState.Ready,
                    "PYR-L1: the waiting owner can build after admission becomes available");
            }
            finally { release.Set(); slotA.Dispose(); slotB.Dispose(); entered.Dispose(); release.Dispose(); doneA.Dispose(); doneB.Dispose(); }
        }

        private static void SupersededOwners()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var entered = new ManualResetEvent(false); var release = new ManualResetEvent(false);
            var oldNotice = new ManualResetEvent(false); var newNotice = new ManualResetEvent(false);
            int builds = 0; var a = Data(1); var b = Data(99);
            var slot = Slot(pool, delegate(CaptureData d, long budget, CancellationToken token) {
                int n = Interlocked.Increment(ref builds);
                if (n == 1) { entered.Set(); Wait(release, "retired build release"); }
                return CapturePyramidView.BuildOwned(d, budget, token);
            });
            try
            {
                string detail; CapturePyramidSlot.Lease lease;
                Request(slot, a, delegate { oldNotice.Set(); }, out detail); Wait(entered, "old owner");
                var replacing = Request(slot, b, delegate { newNotice.Set(); }, out detail);
                SelfTestHost.Check(replacing == CapturePyramidSlotState.Waiting && detail.Contains("retiring")
                    && !slot.TryAcquire(a, out lease),
                    "PYR-L2: a new owner cancels the old build and cannot acquire its view");
                release.Set(); Wait(newNotice, "latest owner's completion notification");
                SelfTestHost.Check(!oldNotice.WaitOne(0) && builds == 1 && !slot.TryAcquire(a, out lease),
                    "PYR-L2: the retiring job signals the latest requester and never publishes the old index");
                newNotice.Reset();
                SelfTestHost.Check(Request(slot, b, delegate { newNotice.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L2: the latest owner starts only after the old worker releases its claim");
                Wait(newNotice, "new owner completion");
                bool acquired = slot.TryAcquire(b, out lease);
                SelfTestHost.Check(acquired && builds == 2 && !slot.TryAcquire(a, out var unused),
                    "PYR-L2: only the newest owner may lease the completed snapshot");
                if (acquired)
                {
                    using (lease)
                    {
                        var buckets = new EnvelopeBucket[1]; var x = new double[4]; var y = new double[4]; int hidden, edge;
                        lease.FillTrace(0, 4, 1, 10, 0, 0, 1, buckets, x, y, out hidden, out edge);
                        SelfTestHost.Check(y[0] == 99 && y[1] == 99 && y[2] == -10 && y[3] == 4,
                            "PYR-L2: the accepted view contains the new owner's real samples");
                    }
                }
                else SelfTestHost.Check(false, "PYR-L2: the accepted view contains the new owner's real samples");
            }
            finally { release.Set(); slot.Dispose(); entered.Dispose(); release.Dispose(); oldNotice.Dispose(); newNotice.Dispose(); }
        }

        private static void FailureAndRetry()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var done = new ManualResetEvent(false); int attempts = 0; var data = Data(1);
            var slot = Slot(pool, delegate(CaptureData d, long budget, CancellationToken token) {
                Interlocked.Increment(ref attempts); throw new InvalidDataException("synthetic corrupt ledger");
            });
            var otherDone = new ManualResetEvent(false); var other = Slot(pool);
            try
            {
                string detail; Request(slot, data, delegate { done.Set(); }, out detail); Wait(done, "first failure");
                SelfTestHost.Check(Request(slot, data, null, out detail) == CapturePyramidSlotState.Unavailable
                    && detail.Contains("corrupt ledger") && attempts == 1,
                    "PYR-L3: the actual build failure is cached without a retry storm");
                SelfTestHost.Check(Request(other, Data(9), delegate { otherDone.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L3: a failed build returns the shared reservation");
                Wait(otherDone, "other owner after failure"); other.Retire();
                slot.Retire(); done.Reset();
                SelfTestHost.Check(Request(slot, data, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L3: explicit retirement permits one new attempt");
                Wait(done, "second failure");
                SelfTestHost.Check(attempts == 2 && Request(slot, data, null, out detail) == CapturePyramidSlotState.Unavailable,
                    "PYR-L3: the retry's failure remains honest and bounded");
            }
            finally { slot.Dispose(); other.Dispose(); done.Dispose(); otherDone.Dispose(); }
        }

        private static void LeasedLifetime()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var done = new ManualResetEvent(false); var otherDone = new ManualResetEvent(false);
            var slot = Slot(pool); var other = Slot(pool); var data = Data(1);
            CapturePyramidSlot.Lease lease1 = null, lease2 = null;
            try
            {
                string detail; Request(slot, data, delegate { done.Set(); }, out detail); Wait(done, "lease ready");
                bool first = slot.TryAcquire(data, out lease1), second = slot.TryAcquire(data, out lease2);
                SelfTestHost.Check(first && second && !lease1.IsRetired && !lease2.IsRetired,
                    "PYR-L4: concurrent consumers get separate leases for one snapshot");
                slot.Retire();
                SelfTestHost.Check(first && second && lease1.IsRetired && lease2.IsRetired
                    && !slot.TryAcquire(data, out var denied),
                    "PYR-L4: retiring the owner invalidates outstanding and future leases");
                var buckets = new EnvelopeBucket[1]; var x = new double[4]; var y = new double[4]; int hidden, edge;
                if (first) SelfTestHost.CheckThrows<OperationCanceledException>(delegate { lease1.FillTrace(0, 4, 1, 10, 0, 0, 1,
                    buckets, x, y, out hidden, out edge); }, "PYR-L4: a retired lease refuses a stale projection");
                else SelfTestHost.Check(false, "PYR-L4: a retired lease refuses a stale projection");
                var waiting = Request(other, Data(9), delegate { otherDone.Set(); }, out detail);
                if (first) { lease1.Dispose(); lease1.Dispose(); }
                var stillWaiting = Request(other, Data(9), delegate { otherDone.Set(); }, out detail);
                SelfTestHost.Check(waiting == CapturePyramidSlotState.Waiting && stillWaiting == CapturePyramidSlotState.Waiting,
                    "PYR-L4: the reservation survives retirement until every lease is disposed");
                if (second) lease2.Dispose();
                var fresh = Data(9);
                SelfTestHost.Check(Request(other, fresh, delegate { otherDone.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L4: the final lease release admits a later owner");
                Wait(otherDone, "owner after lease");
            }
            finally { if (lease1 != null) lease1.Dispose(); if (lease2 != null) lease2.Dispose(); slot.Dispose(); other.Dispose(); done.Dispose(); otherDone.Dispose(); }
        }

        private static void InputAdmission()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var slot = Slot(pool); var done = new ManualResetEvent(false);
            try
            {
                string detail;
                SelfTestHost.Check(Request(slot, new CaptureData(), null, out detail) == CapturePyramidSlotState.Unavailable
                    && detail.Contains("retained full capture"),
                    "PYR-L5: header-only captures cannot start a full snapshot job");
                SelfTestHost.Check(Request(slot, new CaptureData { Samples = new double[1] }, null, out detail) == CapturePyramidSlotState.Unavailable,
                    "PYR-L5: fewer than two retained samples are refused");
                SelfTestHost.Check(Request(slot, new CaptureData { Samples = new double[CapturePyramidSlot.MaxSamples + 1] }, null, out detail)
                    == CapturePyramidSlotState.Unavailable,
                    "PYR-L5: more than four million retained samples are refused before a job starts");
                SelfTestHost.Check(CapturePyramidSlot.MaxAdditionalPayloadBytes == 50331648
                    && EnvelopePyramid.EstimateSnapshotPayloadBytes(CapturePyramidSlot.MaxSamples) < CapturePyramidSlot.MaxAdditionalPayloadBytes,
                    "PYR-L5: the fixed reservation includes a four-million-sample snapshot's element payload");
                var truncated = Data(1); truncated.GapsTruncated = true;
                SelfTestHost.Check(Request(slot, truncated, delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building,
                    "PYR-L5: full-input ledger validation occurs inside the bounded worker");
                Wait(done, "invalid ledger");
                SelfTestHost.Check(Request(slot, truncated, null, out detail) == CapturePyramidSlotState.Unavailable && detail.Contains("truncated"),
                    "PYR-L5: an incomplete ledger is not published and its reason survives");
                slot.Dispose();
                SelfTestHost.CheckThrows<ObjectDisposedException>(delegate { Request(slot, Data(1), null, out detail); },
                    "PYR-L5: a closed slot cannot launch another worker");
            }
            finally { slot.Dispose(); done.Dispose(); }
        }

        private static void ParallelReaders()
        {
            var pool = new CapturePyramidSlot.ReservationPool();
            var done = new ManualResetEvent(false); var slot = Slot(pool); var data = Data(1);
            var leases = new CapturePyramidSlot.Lease[4];
            try
            {
                string detail; Request(slot, data, delegate { done.Set(); }, out detail); Wait(done, "parallel ready");
                bool all = true;
                for (int i = 0; i < leases.Length; i++) all &= slot.TryAcquire(data, out leases[i]);
                SelfTestHost.Check(all, "PYR-L6: four readers can independently lease the immutable index");
                if (!all) { SelfTestHost.Check(false, "PYR-L6: parallel readers preserve seam and values"); return; }
                int failures = 0; var threads = new Thread[leases.Length];
                for (int i = 0; i < threads.Length; i++)
                {
                    CapturePyramidSlot.Lease lease = leases[i];
                    threads[i] = new Thread(delegate() {
                        try
                        {
                            var scratch = new EnvelopeBucket[3]; var x = new double[12]; var y = new double[12];
                            for (int k = 0; k < 200; k++)
                            {
                                int h, e; int n = lease.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out h, out e);
                                if (n != 8 || h != 0 || e != 1 || !double.IsNaN(y[4]) || y[5] != 5)
                                    Interlocked.Increment(ref failures);
                            }
                        }
                        catch (Exception) { Interlocked.Increment(ref failures); }
                    });
                    threads[i].Start();
                }
                bool joined = true; foreach (Thread thread in threads) joined &= thread.Join(10000);
                SelfTestHost.Check(joined && failures == 0, "PYR-L6: parallel readers preserve seam and values");
                slot.Retire();
                bool retired = true; foreach (var lease in leases) retired &= lease.IsRetired;
                SelfTestHost.Check(retired, "PYR-L6: retirement cancels every outstanding lease");
            }
            finally { foreach (var lease in leases) if (lease != null) lease.Dispose(); slot.Dispose(); done.Dispose(); }
        }
    }
}
