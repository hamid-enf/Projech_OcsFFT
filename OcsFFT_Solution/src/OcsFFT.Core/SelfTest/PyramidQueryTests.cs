// PYR-Q1..Q8: cancellation, seam traversal and reservation failure safety.
// Deterministic synthetic barriers; not WPF, a board or a peak-RAM test.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class PyramidQueryTests
    {
        private static CaptureData Data(int size, params CaptureGap[] gaps)
        {
            var samples = new double[size]; for (int i = 0; i < size; i++) samples[i] = i % 29 - 14;
            long total = 0; foreach (CaptureGap gap in gaps) total += gap.Missing;
            return new CaptureData { Samples = samples, Gaps = gaps, GapsTotalMissing = total, SampleRateHz = 8 };
        }
        private static void Wait(WaitHandle handle, string what)
        { if (!handle.WaitOne(10000)) throw new TimeoutException("PYR-Q test timed out: " + what); }
        private static void Mark(EnvelopeBucket[] buffer)
        { for (int i = 0; i < buffer.Length; i++) buffer[i].EndExclusive = -1; }
        private static void Mark(double[] buffer)
        { for (int i = 0; i < buffer.Length; i++) buffer[i] = 123456.0; }
        public static void Run()
        {
            SelfTestHost.Section("Capture pyramid query cancellation and lifetime (synthetic)");
            PreCancelledAndCompatible();
            MidBucket();
            BucketToProjection();
            MidProjection();
            SeamBoundaries();
            IndependentBuckets();
            RetiredLease();
            FailedLeaseCreation();
        }

        private static void PreCancelledAndCompatible()
        {
            double[] samples = Data(65).Samples;
            var tree = EnvelopePyramid.BuildSnapshot(samples);
            var b = new EnvelopeBucket[8]; Mark(b);
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { tree.FillBuckets(0, samples.Length, 8, b, cts.Token); },
                    "PYR-Q1: a pre-cancelled bucket query is refused");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { tree.FillBuckets(0, 0, 8, b, cts.Token); },
                    "PYR-Q1: even an empty cancelled query cannot report success");
                SelfTestHost.Check(b[0].EndExclusive == -1, "PYR-Q1: pre-cancellation leaves the bucket buffer untouched");
            }
            var old = new EnvelopeBucket[8]; var fresh = new EnvelopeBucket[8];
            int n = tree.FillBuckets(2, 63, 8, old), m = tree.FillBuckets(2, 63, 8, fresh, CancellationToken.None);
            bool same = n == m;
            for (int i = 0; i < n && same; i++) same = old[i].StartIndex == fresh[i].StartIndex
                && old[i].EndExclusive == fresh[i].EndExclusive && old[i].Minimum == fresh[i].Minimum
                && old[i].Maximum == fresh[i].Maximum && old[i].HasGap == fresh[i].HasGap;
            SelfTestHost.Check(same && tree.FillBuckets(0, 0, 8, fresh, CancellationToken.None) == 0,
                "PYR-Q1: non-cancelled overload preserves the existing bucket contract");
        }

        private static void MidBucket()
        {
            var tree = EnvelopePyramid.BuildSnapshot(Data(2048).Samples); var buffer = new EnvelopeBucket[128]; Mark(buffer);
            using (var cts = new CancellationTokenSource())
            {
                int seen = 0;
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    tree.FillBucketsControlled(0, 2048, 128, buffer, cts.Token, delegate(int n) { seen = n; if (n == 1) cts.Cancel(); });
                }, "PYR-Q2: cancellation after the first stored bucket aborts the query");
                SelfTestHost.Check(seen == 1 && buffer[0].EndExclusive > 0 && buffer[1].EndExclusive == -1,
                    "PYR-Q2: a second bucket is not stored after the checkpoint");
            }
            using (var cts = new CancellationTokenSource())
            {
                int seen = 0; var one = new EnvelopeBucket[1];
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    tree.FillBucketsControlled(0, 2048, 1, one, cts.Token, delegate(int n) { seen = n; cts.Cancel(); });
                }, "PYR-Q2: cancellation after the sole bucket cannot return a successful count");
                SelfTestHost.Check(seen == 1, "PYR-Q2: the single-bucket cancellation occurred after actual aggregation");
            }
        }

        private static void BucketToProjection()
        {
            var view = CapturePyramidView.BuildOwned(Data(2048, new CaptureGap(1, 1)), long.MaxValue);
            var bucket = new EnvelopeBucket[128]; var x = new double[512]; var y = new double[512]; Mark(bucket); Mark(x); Mark(y);
            int hidden = -1, edge = -1, seen = 0;
            using (var cts = new CancellationTokenSource())
            {
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    view.FillTraceControlled(0, 2048, 128, 8, 0, 0, 1, bucket, x, y, out hidden, out edge,
                        cts.Token, delegate(int n) { seen = n; if (n == 1) cts.Cancel(); }, null);
                }, "PYR-Q3: cancellation in pyramid bucket gathering reaches the real projection engine");
            }
            SelfTestHost.Check(seen == 1 && bucket[0].EndExclusive > 0 && bucket[1].EndExclusive == -1
                && x[0] == 123456 && y[0] == 123456 && hidden == 0 && edge == 0,
                "PYR-Q3: cancelled gathering neither writes projected points nor commits counts");
        }

        private static void MidProjection()
        {
            var view = CapturePyramidView.BuildOwned(Data(2048, new CaptureGap(1, 1)), long.MaxValue);
            var bucket = new EnvelopeBucket[128]; var x = new double[512]; var y = new double[512]; Mark(x); Mark(y);
            int hidden = -1, edge = -1, seen = 0;
            using (var cts = new CancellationTokenSource())
            {
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    view.FillTraceControlled(0, 2048, 128, 8, 0, 0, 1, bucket, x, y, out hidden, out edge,
                        cts.Token, null, delegate(int n) { seen = n; if (n == 1) cts.Cancel(); });
                }, "PYR-Q4: cancellation after a projected bucket aborts instead of returning partial points");
            }
            SelfTestHost.Check(seen == 1 && double.IsNaN(y[0]) && x[4] == 123456 && y[4] == 123456,
                "PYR-Q4: projection checks cancellation before writing the next bucket");
            SelfTestHost.Check(hidden == 0 && edge == 0,
                "PYR-Q4: cancelled output cannot leak partially accumulated hidden/edge counts");
            hidden = edge = -1; seen = 0;
            using (var cts = new CancellationTokenSource())
            {
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    view.FillTraceControlled(0, 2048, 1, 8, 0, 0, 1, bucket, x, y, out hidden, out edge,
                        cts.Token, null, delegate(int n) { seen = n; cts.Cancel(); });
                }, "PYR-Q4: cancellation immediately after the last projection still refuses publication");
            }
            SelfTestHost.Check(seen == 1 && hidden == 0 && edge == 0,
                "PYR-Q4: final-boundary cancellation does not publish result counts");
        }

        private static void SeamBoundaries()
        {
            var gaps = new CaptureGap[67]; gaps[0] = new CaptureGap(0, 1);
            for (int i = 1; i <= 63; i++) gaps[i] = new CaptureGap(i, 1);
            gaps[64] = new CaptureGap(64, 1); gaps[65] = new CaptureGap(64, 2); gaps[66] = new CaptureGap(128, 1);
            var view = CapturePyramidView.BuildOwned(Data(128, gaps), long.MaxValue);
            var buckets = new EnvelopeBucket[3]; var x = new double[12]; var y = new double[12]; int hidden, edge;
            int points = view.FillTrace(0, 128, 3, 8, 0, 0, 1, buckets, x, y, out hidden, out edge);
            bool firstHidden = true; for (int i = 0; i < 4; i++) firstHidden &= double.IsNaN(y[i]);
            SelfTestHost.Check(points == 8 && buckets[0].EndExclusive == 64 && buckets[1].StartIndex == 64
                && hidden == 1 && edge == 1 && firstHidden && double.IsNaN(y[4]) && !double.IsNaN(y[5]) && x[4] == 8,
                "PYR-Q5: dense internal seams hide one bucket while a duplicate next-edge seam remains a break");
            points = view.FillTrace(64, 128, 1, 8, 0, 0, 1, buckets, x, y, out hidden, out edge);
            SelfTestHost.Check(points == 4 && hidden == 0 && edge == 0 && !double.IsNaN(y[0]),
                "PYR-Q5: a seam at the viewport start does not invent an interior break");
        }

        private static void IndependentBuckets()
        {
            var rng = new Random(94720); var samples = new double[257];
            for (int i = 0; i < samples.Length; i++) samples[i] = rng.Next(-25, 26);
            samples[7] = double.NaN; samples[95] = double.PositiveInfinity; samples[200] = double.NegativeInfinity;
            var tree = EnvelopePyramid.BuildSnapshot(samples); bool correct = true; int checkedCount = 0;
            for (int k = 0; k < 1200 && correct; k++)
            {
                int start = rng.Next(samples.Length + 1), end = rng.Next(samples.Length + 1);
                if (start > end) { int tmp = start; start = end; end = tmp; }
                int budget = rng.Next(1, 33); var buffer = new EnvelopeBucket[budget];
                int count = tree.FillBuckets(start, end, budget, buffer, CancellationToken.None), next = start;
                for (int b = 0; b < count && correct; b++)
                {
                    var item = buffer[b]; double lo = double.PositiveInfinity, hi = double.NegativeInfinity; bool any = false, hole = false;
                    if (item.StartIndex != next || item.EndExclusive <= next || item.EndExclusive > end) { correct = false; break; }
                    for (int i = item.StartIndex; i < item.EndExclusive; i++)
                    {
                        double v = samples[i]; if (double.IsNaN(v) || double.IsInfinity(v)) { hole = true; continue; }
                        if (!any || v < lo) lo = v; if (!any || v > hi) hi = v; any = true;
                    }
                    correct &= item.HasGap == hole && (any ? item.Minimum == lo && item.Maximum == hi
                        : double.IsNaN(item.Minimum) && double.IsNaN(item.Maximum));
                    next = item.EndExclusive; checkedCount++;
                }
                correct &= next == end && ((start == end) == (count == 0));
            }
            SelfTestHost.Check(correct && checkedCount > 10000,
                "PYR-Q6: 1200 randomized cancellable-overload windows match direct bucket extrema and holes");
        }

        private static void RetiredLease()
        {
            var pool = new CapturePyramidSlot.ReservationPool(); var doneA = new ManualResetEvent(false); var doneB = new ManualResetEvent(false);
            var a = new CapturePyramidSlot(CapturePyramidView.BuildOwned, pool); var b = new CapturePyramidSlot(CapturePyramidView.BuildOwned, pool);
            var data = Data(128, new CaptureGap(1, 1)); CapturePyramidSlot.Lease lease = null; string detail;
            try
            {
                if (a.Request(data, delegate { doneA.Set(); }, out detail) != CapturePyramidSlotState.Building) throw new InvalidOperationException("first slot admission");
                Wait(doneA, "first ready"); if (!a.TryAcquire(data, out lease)) throw new InvalidOperationException("first lease");
                var bucket = new EnvelopeBucket[8]; var x = new double[32]; var y = new double[32]; Mark(x); Mark(y);
                int hidden = -1, edge = -1, seen = 0; CapturePyramidSlotState contender = CapturePyramidSlotState.Unavailable;
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    lease.FillTraceControlled(0, 128, 8, 8, 0, 0, 1, bucket, x, y, out hidden, out edge,
                        null, delegate(int n) { seen = n; if (n == 1) { a.Retire(); contender = b.Request(data, null, out detail); } });
                }, "PYR-Q7: retiring the owner during a real lease query cancels its result");
                SelfTestHost.Check(seen == 1 && lease.IsRetired && contender == CapturePyramidSlotState.Waiting
                    && hidden == 0 && edge == 0 && x[4] == 123456,
                    "PYR-Q7: the retired lease holds its claim and no later bucket/count is published");
                lease.Dispose(); lease = null;
                var next = b.Request(data, delegate { doneB.Set(); }, out detail);
                if (next == CapturePyramidSlotState.Building) Wait(doneB, "second ready");
                CapturePyramidSlot.Lease second = null; bool ready = b.TryAcquire(data, out second);
                if (second != null) second.Dispose();
                SelfTestHost.Check(next == CapturePyramidSlotState.Building && ready,
                    "PYR-Q7: disposing the cancelled lease releases admission for the next owner");
            }
            finally { if (lease != null) lease.Dispose(); a.Dispose(); b.Dispose(); doneA.Dispose(); doneB.Dispose(); }
        }

        private static void FailedLeaseCreation()
        {
            // A disposed token source forces the exact expression used while
            // constructing a Lease to throw, without inducing a real OOM.
            // Restore the synthetic holder before retirement; this pool is
            // private to the test and cannot disturb a real preview.
            var pool = new CapturePyramidSlot.ReservationPool(); var claim = pool.TryTake();
            var source = new CancellationTokenSource(); var view = CapturePyramidView.BuildOwned(Data(8), long.MaxValue);
            var holder = new CapturePyramidSlot.Holder(view, source, claim); source.Dispose(); bool threw = false, leaked = false;
            var replacement = new CancellationTokenSource();
            try
            {
                try { holder.Acquire(); } catch (ObjectDisposedException) { threw = true; }
                FieldInfo field = typeof(CapturePyramidSlot.Holder).GetField("_source", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field == null) throw new InvalidOperationException("missing synthetic holder source");
                field.SetValue(holder, replacement); holder.Retire();
                var probe = pool.TryTake(); leaked = probe == null;
                if (probe != null) probe.Release();
                SelfTestHost.Check(threw, "PYR-Q8: a forced token/lease-construction failure is observed");
                SelfTestHost.Check(!leaked, "PYR-Q8: a failed lease construction leaves no phantom reservation");
            }
            finally { if (leaked) { replacement.Dispose(); claim.Release(); } }
        }
    }
}
