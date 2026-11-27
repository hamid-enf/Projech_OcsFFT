// PYR-C1..C8: bounded, owned, gap-aware capture pyramid; synthetic inputs.
// These checks do not execute WPF/SciChart, a board or a complete self-test.
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class PyramidCaptureTests
    {
        private static CaptureData Data(double[] samples, params CaptureGap[] gaps)
        {
            long total = 0;
            foreach (CaptureGap gap in gaps) total += gap.Missing;
            return new CaptureData { Samples = samples, SampleRateHz = 10,
                Gaps = gaps, GapsTotalMissing = total, SourceType = "synthetic/pyramid" };
        }

        private static bool AllNaN(double[] values, int start, int count)
        {
            for (int i = start; i < start + count; i++) if (!double.IsNaN(values[i])) return false;
            return true;
        }

        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        private static bool Same(double a, double b) { return a == b || (double.IsNaN(a) && double.IsNaN(b)); }

        public static void Run()
        {
            SelfTestHost.Section("Capture pyramid safety (synthetic)");
            var scratch = new EnvelopeBucket[8]; var x = new double[32]; var y = new double[32];
            int hidden, edge, count;
            var forward = CapturePyramidView.BuildOwned(Data(new[] { 5.0, -10, 20, 4 }), long.MaxValue);
            count = forward.FillTrace(0, 4, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(count == 4 && x[1] == .1 && x[2] == .2 && y[1] == -10 && y[2] == 20,
                "PYR-C1: distinct extrema retain their true source indices and chronological order");
            var reverse = CapturePyramidView.BuildOwned(Data(new[] { 5.0, 20, -10, 4 }), long.MaxValue);
            reverse.FillTrace(0, 4, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(x[1] == .1 && x[2] == .2 && y[1] == 20 && y[2] == -10,
                "PYR-C1: identical min/max summaries can still recover the opposite actual order");
            var ties = CapturePyramidView.BuildOwned(Data(new[] { -5.0, 9, 9, -5 }), long.MaxValue);
            ties.FillTrace(0, 4, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(x[1] == 0 && y[1] == -5 && x[2] == .1 && y[2] == 9,
                "PYR-C1: equal extrema choose the first occurrence in the clipped bucket");
            var signedZero = CapturePyramidView.BuildOwned(Data(new[] { -0.0, 0.0 }), long.MaxValue);
            signedZero.FillTrace(0, 2, 1, 1, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(BitConverter.DoubleToInt64Bits(y[1]) == BitConverter.DoubleToInt64Bits(-0.0)
                && BitConverter.DoubleToInt64Bits(y[2]) == BitConverter.DoubleToInt64Bits(-0.0),
                "PYR-C1: equal signed-zero extrema retain the first source sample's sign");
            var deepValues = new double[2049]; deepValues[31] = -12; deepValues[2016] = 30;
            var deep = CapturePyramidView.BuildOwned(Data(deepValues), long.MaxValue);
            deep.FillTrace(17, 2031, 1, 1, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(x[1] == 14 && y[1] == -12 && x[2] == 1999 && y[2] == 30,
                "PYR-C1: clipped tree search finds extrema across aligned summary nodes and raw edges");

            var values = new[] { 1.0, 2, 3, 4, 5, 6, 7, 8 };
            var inside = CapturePyramidView.BuildOwned(Data(values, new CaptureGap(3, 2)), long.MaxValue);
            inside.FillTrace(0, 8, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && edge == 0 && AllNaN(y, 0, 4),
                "PYR-C2: an internal declared seam hides the whole mixed bucket");
            var boundary = CapturePyramidView.BuildOwned(Data(values, new CaptureGap(4, 2)), long.MaxValue);
            count = boundary.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(count == 8 && hidden == 0 && edge == 1 && double.IsNaN(y[4])
                && y[5] == 5 && x[4] == .4 && x[5] == .4,
                "PYR-C2: a bucket-edge seam inserts a break before the actual post-seam extrema");
            boundary.FillTrace(4, 8, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 0 && edge == 0 && y[0] == 5 && x[0] == 0,
                "PYR-C2: a seam at the viewport's own start does not invent an internal break");
            var multiple = CapturePyramidView.BuildOwned(Data(values, new CaptureGap(4, 1),
                new CaptureGap(4, 2), new CaptureGap(5, 1)), long.MaxValue);
            multiple.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && edge == 0 && AllNaN(y, 4, 4),
                "PYR-C2: duplicates collapse and an additional internal seam wins over an edge marker");

            var nonfinite = CapturePyramidView.BuildOwned(Data(new[] { 1.0, double.NaN, 3, 4, 5, 6, 7, 8 }), long.MaxValue);
            nonfinite.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && AllNaN(y, 0, 4) && Finite(y[4]),
                "PYR-C3: a hidden NaN inside a summary suppresses only its own bucket");
            var infinities = CapturePyramidView.BuildOwned(Data(new[] { double.PositiveInfinity, 2.0,
                double.NegativeInfinity, 4, 5, 6, 7, 8 }), long.MaxValue);
            infinities.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && AllNaN(y, 0, 4) && y[4] == 5,
                "PYR-C3: both infinities become a gap rather than extrema");
            var overflow = CapturePyramidView.BuildOwned(Data(new[] { 1.0, double.MaxValue, 3, 4, 5, 6, 7, 8 }), long.MaxValue);
            overflow.FillTrace(0, 8, 3, 10, 0, 0, .5, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && AllNaN(y, 0, 4) && y[4] == 10,
                "PYR-C3: overflowing affine scaling hides the bucket, not only the overflowing point");
            overflow.FillTrace(0, 8, 3, 10, 0, -double.MaxValue, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 1 && AllNaN(y, 0, 4) && Finite(y[4]),
                "PYR-C3: subtraction overflow is detected before any finite line can bridge it");

            count = boundary.FillTrace(2, 6, 1, 2, -3, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(count == 4 && x[0] == -3 && x[3] == -1.5 && hidden == 1,
                "PYR-C4: clipped viewports use their own origin and retain an internal source seam");
            count = boundary.FillTrace(2, 2, 1, 2, 4, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(count == 0 && hidden == 0 && edge == 0,
                "PYR-C4: an empty viewport returns no points");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { boundary.FillTrace(-1, 2, 1, 1, 0, 0, 1,
                scratch, x, y, out hidden, out edge); }, "PYR-C4: out-of-range viewports are refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { boundary.FillTrace(0, 8, 4097, 1, 0, 0, 1,
                scratch, x, y, out hidden, out edge); }, "PYR-C4: the bucket ceiling is enforced");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { boundary.FillTrace(0, 8, 1, double.Epsilon, 0, 0, 1,
                scratch, x, y, out hidden, out edge); }, "PYR-C4: a nonfinite retained time axis is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { boundary.FillTrace(0, 8, 1, 1, 0, 0, 0,
                scratch, x, y, out hidden, out edge); }, "PYR-C4: a zero or nonfinite display scale is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { boundary.FillTrace(0, 8, 1, 1, 0, 0, 1,
                scratch, x, x, out hidden, out edge); }, "PYR-C4: X and Y buffers may not alias");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { boundary.FillTrace(0, 8, 2, 1, 0, 0, 1,
                scratch, new double[7], y, out hidden, out edge); }, "PYR-C4: insufficient point buffers are refused before writing");
            SelfTestHost.Check(CapturePyramidView.LimitBucketsForPoints(4096, 8192) == 2048
                && CapturePyramidView.LimitBucketsForPoints(5, 6) == 1,
                "PYR-C4: four points are reserved per bucket before the chart cap");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CapturePyramidView.LimitBucketsForPoints(1, 3); },
                "PYR-C4: a chart cap unable to hold one bucket is refused");

            var ownedData = Data(new[] { 1.0, 2, 3, 4, 5, 6, 7, 8 }, new CaptureGap(4, 2));
            ownedData.Interrupted = true;
            var owned = CapturePyramidView.BuildOwned(ownedData, long.MaxValue);
            ownedData.Samples[1] = -900; ownedData.Gaps[0] = new CaptureGap(3, 2);
            ownedData.Interrupted = false;
            owned.FillTrace(0, 8, 3, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 0 && edge == 1 && y[1] == 1 && y[2] == 4 && double.IsNaN(y[4])
                    && owned.Interrupted && !boundary.Interrupted,
                "PYR-C5: later mutation of caller samples, ledger and interruption cannot change the owned view");
            var truncated = Data(values); truncated.GapsTruncated = true;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CapturePyramidView.BuildOwned(truncated, long.MaxValue); },
                "PYR-C5: a truncated ledger is refused");
            var recovered = Data(values); recovered.Recovered = true;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CapturePyramidView.BuildOwned(recovered, long.MaxValue); },
                "PYR-C5: recovered unverified samples are refused");
            var inconsistent = Data(values, new CaptureGap(4, 1)); inconsistent.GapsTotalMissing = 2;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CapturePyramidView.BuildOwned(inconsistent, long.MaxValue); },
                "PYR-C5: ledger totals must match their complete entries");
            var unordered = Data(values, new CaptureGap(5, 1), new CaptureGap(4, 1));
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CapturePyramidView.BuildOwned(unordered, long.MaxValue); },
                "PYR-C5: unordered or out-of-range seam metadata is refused");
            var overflowLedger = Data(values); overflowLedger.Gaps = new[] { new CaptureGap(1, long.MaxValue), new CaptureGap(2, 1) };
            overflowLedger.GapsTotalMissing = long.MaxValue;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CapturePyramidView.BuildOwned(overflowLedger, long.MaxValue); },
                "PYR-C5: overflowing missing-sample totals are refused");
            var edges = CapturePyramidView.BuildOwned(Data(values, new CaptureGap(0, 1), new CaptureGap(8, 1)), long.MaxValue);
            edges.FillTrace(0, 8, 1, 10, 0, 0, 1, scratch, x, y, out hidden, out edge);
            SelfTestHost.Check(hidden == 0 && edge == 0 && edges.AdditionalPayloadBytes == 81,
                "PYR-C5: file-edge loss entries neither fabricate an internal seam nor consume seam payload");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { CapturePyramidView.BuildOwned(new CaptureData(), long.MaxValue); },
                "PYR-C5: a header-only capture cannot masquerade as an owned array");

            var seventeen = new double[17];
            SelfTestHost.Check(EnvelopePyramid.EstimateSummaryPayloadBytes(17) == 51
                && EnvelopePyramid.EstimateSnapshotPayloadBytes(17) == 187,
                "PYR-C6: admission counts leaf and upper-level summary payload plus the snapshot copy");
            var data17 = Data(seventeen, new CaptureGap(8, 3));
            var exact = CapturePyramidView.BuildOwned(data17, 191);
            SelfTestHost.Check(exact.AdditionalPayloadBytes == 191,
                "PYR-C6: the exact budget includes the distinct copied seam index");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate { CapturePyramidView.BuildOwned(data17, 190); },
                "PYR-C6: one byte below the owned payload budget is refused before copying");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CapturePyramidView.BuildOwned(data17, -1); },
                "PYR-C6: negative budgets are refused");
            var borrowed = EnvelopePyramid.BuildBorrowedBounded(seventeen, 51);
            SelfTestHost.Check(!borrowed.OwnsSampleSnapshot && borrowed.SummaryPayloadBytes == 51,
                "PYR-C6: bounded borrowing accounts only for summary elements and still requires immutable input");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate { EnvelopePyramid.BuildBorrowedBounded(seventeen, 50); },
                "PYR-C6: a borrowed build below its summary payload is refused");
            SelfTestHost.Check(EnvelopePyramid.EstimateSnapshotPayloadBytes(int.MaxValue) > 8L * int.MaxValue,
                "PYR-C6: preflight arithmetic remains 64-bit at the maximum array length");
            var empty = CapturePyramidView.BuildOwned(Data(new double[0]), 0);
            SelfTestHost.Check(empty.AdditionalPayloadBytes == 0 && empty.SampleCount == 0,
                "PYR-C6: an empty snapshot has zero element payload, excluding headers");

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { CapturePyramidView.BuildOwned(data17, 1000, cts.Token); },
                    "PYR-C7: pre-cancelled snapshot construction cannot publish an index");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { owned.FillTrace(0, 8, 1, 10, 0, 0, 1,
                    scratch, x, y, out hidden, out edge, cts.Token); },
                    "PYR-C7: pre-cancelled projection cannot be published");
            }
            using (var cts = new CancellationTokenSource())
            {
                int copied = 0;
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                    EnvelopePyramid.CopySnapshot(new double[131073], cts.Token, delegate(int n) { copied = n; cts.Cancel(); });
                }, "PYR-C7: cancellation between real copy chunks refuses the partial snapshot");
                SelfTestHost.Check(copied == 65536, "PYR-C7: cancellation was injected after the first bounded copy chunk");
            }
            int failures = 0; var threads = new Thread[4];
            for (int t = 0; t < threads.Length; t++)
            {
                threads[t] = new Thread(delegate() {
                    var localBuckets = new EnvelopeBucket[3]; var localX = new double[12]; var localY = new double[12];
                    for (int i = 0; i < 200; i++)
                    {
                        int h, e;
                        int n = boundary.FillTrace(0, 8, 3, 10, 0, 0, 1, localBuckets, localX, localY, out h, out e);
                        if (n != 8 || h != 0 || e != 1 || !double.IsNaN(localY[4])) Interlocked.Increment(ref failures);
                    }
                });
                threads[t].Start();
            }
            foreach (Thread thread in threads) thread.Join();
            SelfTestHost.Check(failures == 0, "PYR-C7: concurrent readers use independent buffers without crossing seams");

            int checkedViews, checkedBuckets;
            bool oracle = Oracle(out checkedViews, out checkedBuckets);
            SelfTestHost.Check(oracle && checkedViews == 2400 && checkedBuckets > 3000,
                "PYR-C8: randomized clipped viewports match a direct independent source/ledger oracle");
        }

        private static bool Oracle(out int checkedViews, out int checkedBuckets)
        {
            checkedViews = checkedBuckets = 0;
            var random = new Random(8186);
            foreach (int size in new[] { 0, 1, 2, 15, 16, 17, 31, 33, 65, 127, 257, 1025 })
            {
                var source = new double[size];
                for (int i = 0; i < size; i++)
                    source[i] = i % 41 == 7 ? double.NaN : i % 83 == 9 ? double.PositiveInfinity : random.Next(-9, 10);
                var gaps = new System.Collections.Generic.List<CaptureGap>();
                for (int i = 1; i < size; i++) if (i % 59 == 11) gaps.Add(new CaptureGap(i, 1));
                var view = CapturePyramidView.BuildOwned(Data(source, gaps.ToArray()), long.MaxValue);
                for (int k = 0; k < 200; k++)
                {
                    int first = random.Next(size + 1), last = random.Next(size + 1);
                    if (first > last) { int swap = first; first = last; last = swap; }
                    int budget = random.Next(1, 9);
                    var buckets = new EnvelopeBucket[budget]; var x = new double[4 * budget]; var y = new double[4 * budget];
                    int hidden, edges;
                    int points = view.FillTrace(first, last, budget, 4, -2, 1, 2,
                        buckets, x, y, out hidden, out edges);
                    if (points % 4 != 0 || points > budget * 4 || (first == last) != (points == 0)) return false;
                    int next = first, expectedHidden = 0, expectedEdges = 0;
                    for (int b = 0; b < points / 4; b++)
                    {
                        int lo = buckets[b].StartIndex, end = buckets[b].EndExclusive;
                        if (lo != next || end <= lo || end > last) return false;
                        next = end; bool hole = false, seamInside = false, seamEdge = false;
                        foreach (CaptureGap gap in gaps)
                        {
                            if (gap.Index <= first || gap.Index >= last) continue;
                            if (gap.Index == lo) seamEdge = true;
                            if (gap.Index > lo && gap.Index < end) seamInside = true;
                        }
                        int min = lo, max = lo;
                        for (int i = lo; i < end; i++)
                        {
                            if (!Finite(source[i])) { hole = true; continue; }
                            if (source[i] < source[min]) min = i;
                            if (source[i] > source[max]) max = i;
                        }
                        int w = 4 * b;
                        if (hole || seamInside)
                        {
                            expectedHidden++;
                            if (!AllNaN(y, w, 4)) return false;
                        }
                        else
                        {
                            int a = Math.Min(min, max), z = Math.Max(min, max);
                            double[] wantX = { -2 + (lo - first) / 4.0, -2 + (a - first) / 4.0,
                                -2 + (z - first) / 4.0, -2 + (end - 1 - first) / 4.0 };
                            double[] wantY = { seamEdge ? double.NaN : (source[lo] - 1) / 2,
                                (source[a] - 1) / 2, (source[z] - 1) / 2, (source[end - 1] - 1) / 2 };
                            for (int j = 0; j < 4; j++)
                                if (!Same(x[w + j], wantX[j]) || !Same(y[w + j], wantY[j])) return false;
                            if (seamEdge) expectedEdges++;
                        }
                        checkedBuckets++;
                    }
                    if (next != last || hidden != expectedHidden || edges != expectedEdges) return false;
                    checkedViews++;
                }
            }
            return true;
        }
    }
}
