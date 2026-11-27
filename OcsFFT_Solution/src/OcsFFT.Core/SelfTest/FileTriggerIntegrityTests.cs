// =====================================================================
// CAP-D31..D35: file-trigger seams, zone bounds and chunk integrity.
// Synthetic retained samples only; this does not test WPF or hardware.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FileTriggerIntegrityTests
    {
        private sealed class OutOfSegmentHitProbe : IStreamTrigger
        {
            private readonly long _hit;
            public OutOfSegmentHitProbe(long hit) { _hit = hit; }
            public void Reset() { }
            public long Feed(long index, double sample) { return _hit; }
        }

        private static double[] Slice(double[] values, long start, int length)
        {
            var result = new double[length];
            Array.Copy(values, (int)start, result, 0, length);
            return result;
        }

        private static List<long> Marks(IStreamTrigger trigger, double[] values)
        {
            var result = new List<long>();
            for (int i = 0; i < values.Length; i++)
            {
                long hit = trigger.Feed(i, values[i]);
                if (hit >= 0) result.Add(hit);
            }
            return result;
        }

        private static long Scan(double[] values, int[] seams, IStreamTrigger trigger)
        {
            return LazyTriggerScan.Run(delegate(long start, int take) { return Slice(values, start, take); },
                new SegmentedTrigger(trigger, values.Length, seams), values.Length, CancellationToken.None, null);
        }

        public static void Run()
        {
            double[] values = { -1, -1, 1, 1, -1, 1 };
            long first = Scan(values, new[] { 2 }, new EdgeStreamTrigger(0, TriggerEdge.Rising));
            SelfTestHost.Check(first == 5, "CAP-D31: a declared seam does not become a false edge; a later real edge survives");
            SelfTestHost.Check(Scan(values, new int[0], new EdgeStreamTrigger(0, TriggerEdge.Rising)) == 2,
                "CAP-D31: the no-declared-seam path preserves the existing edge result");
            List<long> marks = Marks(new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), values.Length, new[] { 2 }), values);
            SelfTestHost.Check(marks.Count == 1 && marks[0] == 5,
                "CAP-D34: search returns the later real mark, not the seam transition");
            double[] multiple = { -1, 1, 1, -1, 1, 1, -1, 1 };
            marks = Marks(new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), multiple.Length, new[] { 2, 4 }), multiple);
            SelfTestHost.Check(marks.Count == 2 && marks[0] == 1 && marks[1] == 7,
                "CAP-D31: consecutive declared seams each reset the rule once");
            double[] earlier = { -1, 1, 1, 1, -1, 1 };
            marks = Marks(new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), earlier.Length, new[] { 3 }), earlier);
            SelfTestHost.Check(marks.Count == 2 && marks[0] == 1 && marks[1] == 5,
                "CAP-D34: valid marks on both sides of a declared seam survive");

            double[] delayed = { -1, -1, 1, 1 };
            SelfTestHost.Check(Scan(delayed, new[] { 3 }, new EdgeStreamTrigger(0, TriggerEdge.Rising,
                TriggerCoupling.HfReject, 0.05, 2, 10)) == -1,
                "CAP-D31: HF-reject confirmation cannot complete a crossing across a seam");
            SelfTestHost.Check(Scan(delayed, new int[0], new EdgeStreamTrigger(0, TriggerEdge.Rising,
                TriggerCoupling.HfReject, 0.05, 2, 10)) == 2,
                "CAP-D31: a delayed HF-reject hit still reports its crossing index without a seam");
            double[] nthValues = { -1, 1, -1, 1 };
            var nthRule = new WaveformRule { Kind = WaveformRuleKind.NthEdge, Level = 0, Rising = true, NthEdge = 2 };
            SelfTestHost.Check(Scan(nthValues, new[] { 2 }, new WaveformRuleStream(nthRule, 10, 0)) == -1,
                "CAP-D31: Nth-edge state cannot accumulate crossings from separate segments");
            SelfTestHost.Check(Scan(nthValues, new int[0], new WaveformRuleStream(nthRule, 10, 0)) == 3,
                "CAP-D31: Nth-edge retains its unbroken-stream behavior");
            double[] pulse = { -1, 1, 1, -1 };
            var widthRule = new WaveformRule { Kind = WaveformRuleKind.Width, Level = 0,
                MinSeconds = 0, MaxSeconds = 1, Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Inside };
            SelfTestHost.Check(Scan(pulse, new[] { 2 }, new WaveformRuleStream(widthRule, 10, 0)) == -1,
                "CAP-D31: an incomplete pulse is not completed across a seam");
            SelfTestHost.Check(Scan(pulse, new int[0], new WaveformRuleStream(widthRule, 10, 0)) == 3,
                "CAP-D31: a complete pulse preserves the rule's reported completion index");
            double[] ac = { 100, 100, -100, -100, -99, -99 };
            SelfTestHost.Check(Scan(ac, new[] { 2 }, new EdgeStreamTrigger(0.001, TriggerEdge.Rising,
                TriggerCoupling.AC, 0.05, 2, 1000)) == 4,
                "CAP-D31: AC coupling re-seeds at a seam and still observes a later local edge");

            var segment = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 8, new[] { 2, 5 });
            int lo, hi;
            segment.BoundsAt(0, out lo, out hi);
            SelfTestHost.Check(lo == 0 && hi == 1, "CAP-D34: bounds include the first segment");
            segment.BoundsAt(2, out lo, out hi);
            SelfTestHost.Check(lo == 2 && hi == 4, "CAP-D34: the boundary sample starts the following segment");
            segment.BoundsAt(7, out lo, out hi);
            SelfTestHost.Check(lo == 5 && hi == 7, "CAP-D34: the final segment includes the final sample");
            SelfTestHost.Check(segment.ZoneWithinSegment(3, -0.1, 0.1, 10),
                "CAP-D34: a zone touching samples within its segment is available");
            SelfTestHost.Check(!segment.ZoneWithinSegment(3, -0.2, 0.1, 10),
                "CAP-D34: a zone extending to the previous segment is incomplete");
            SelfTestHost.Check(!segment.ZoneWithinSegment(3, 0, 0.2, 10),
                "CAP-D34: a zone extending to the next segment is incomplete");
            SelfTestHost.Check(segment.ZoneWithinSegment(0, -1, 0.1, 10),
                "CAP-D34: clipping at the outer window preserves the existing visible-part rule");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { segment.ZoneWithinSegment(3, 1, 1, 10); },
                "CAP-D34: a zero-width zone is rejected");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { segment.ZoneWithinSegment(3, 0, 1, double.NaN); },
                "CAP-D34: a non-finite zone rate is rejected");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { segment.ZoneWithinSegment(3, -1e308, 1e308, 10); },
                "CAP-D34: overflowed zone sample offsets are rejected");

            SelfTestHost.CheckThrows<ArgumentNullException>(delegate { new SegmentedTrigger(null, 1, new int[0]); },
                "CAP-D31: a null inner trigger is refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(delegate { new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 1, null); },
                "CAP-D31: a missing seam array is not implicitly trusted");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), -1, new int[0]); },
                "CAP-D31: a negative count is refused");
            int[][] invalid = { new[] { 0 }, new[] { -1 }, new[] { 6 }, new[] { 4, 3 }, new[] { 2, 2 } };
            for (int i = 0; i < invalid.Length; i++)
            {
                int[] one = invalid[i];
                SelfTestHost.CheckThrows<ArgumentException>(delegate { new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 6, one); },
                    "CAP-D31: invalid seam sequence " + i + " is refused");
            }
            int[] mutable = { 2 };
            var snapshot = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), values.Length, mutable);
            mutable[0] = 1;
            marks = Marks(snapshot, values);
            SelfTestHost.Check(marks.Count == 1 && marks[0] == 5,
                "CAP-D31: mutating the caller's boundary array cannot rewrite an in-flight scan");
            snapshot.Reset();
            marks = Marks(snapshot, values);
            SelfTestHost.Check(marks.Count == 1 && marks[0] == 5, "CAP-D31: Reset restarts both the rule and boundary cursor");
            var arming = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 2, new int[0]);
            arming.Feed(0, -1); arming.Feed(1, -1); arming.Reset();
            SelfTestHost.Check(arming.Feed(0, 1) == -1 && arming.Feed(1, -1) == -1,
                "CAP-D31: explicit Reset discards the inner rule's prior armed state");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate { snapshot.Feed(1, 0); },
                "CAP-D31: out-of-order or repeated samples are refused");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var t = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 1, new int[0]); t.Feed(0, double.NaN);
            }, "CAP-D31: NaN samples cannot silently poison trigger state");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var t = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), 1, new int[0]); t.Feed(0, double.PositiveInfinity);
            }, "CAP-D31: infinite samples cannot silently poison trigger state");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var t = new SegmentedTrigger(new OutOfSegmentHitProbe(2), 3, new int[0]); t.Feed(0, 1);
            }, "CAP-D31: a trigger cannot report an unobserved future sample");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var t = new SegmentedTrigger(new OutOfSegmentHitProbe(0), 3, new[] { 2 });
                t.Feed(0, 0); t.Feed(1, 0); t.Feed(2, 0);
            }, "CAP-D31: a delayed report cannot point to the previous segment");
            SelfTestHost.CheckThrows<InvalidOperationException>(delegate
            {
                var t = new SegmentedTrigger(new OutOfSegmentHitProbe(-1), 2, new int[0]);
                t.Feed(0, 0); t.Feed(1, 0); t.Feed(2, 0);
            }, "CAP-D31: a trigger cannot read beyond the claimed sample count");

            int calls = 0;
            long shortRead = LazyTriggerScan.Run(delegate(long start, int take)
            { calls++; return new[] { -1.0, 1.0 }; }, new EdgeStreamTrigger(0, TriggerEdge.Rising), 4, CancellationToken.None, null);
            SelfTestHost.Check(shortRead == -3 && calls == 1,
                "CAP-D35: a short chunk is refused before it can report an apparent trigger");
            long overRead = LazyTriggerScan.Run(delegate(long start, int take) { return new[] { -1.0, -1.0, 1.0 }; },
                new EdgeStreamTrigger(0, TriggerEdge.Rising), 2, CancellationToken.None, null);
            SelfTestHost.Check(overRead == -3, "CAP-D35: an oversized chunk cannot trigger past the declared count");
            long noData = LazyTriggerScan.Run(delegate(long start, int take) { return null; },
                new EdgeStreamTrigger(0, TriggerEdge.Rising), 2, CancellationToken.None, null);
            SelfTestHost.Check(noData == -3, "CAP-D35: a null chunk is incomplete, not no-trigger");

            int n = (int)LazyTriggerScan.ChunkSamples + 4;
            int boundary = (int)LazyTriggerScan.ChunkSamples;
            var boundaryValues = new double[n];
            for (int i = 0; i < n; i++) boundaryValues[i] = i < boundary ? -1 : 1;
            boundaryValues[boundary + 1] = -1; boundaryValues[boundary + 2] = 1;
            SelfTestHost.Check(Scan(boundaryValues, new[] { boundary }, new EdgeStreamTrigger(0, TriggerEdge.Rising)) == boundary + 2,
                "CAP-D32: a seam at a disk-chunk boundary resets exactly once and preserves the later edge");
            SelfTestHost.Check(Scan(boundaryValues, new int[0], new EdgeStreamTrigger(0, TriggerEdge.Rising)) == boundary,
                "CAP-D32: an ordinary chunk boundary remains transparent");
            var cts = new CancellationTokenSource(); cts.Cancel();
            calls = 0;
            long cancelled = LazyTriggerScan.Run(delegate(long start, int take) { calls++; return new double[take]; },
                new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), n, new[] { boundary }),
                n, cts.Token, null);
            SelfTestHost.Check(cancelled == -2 && calls == 0, "CAP-D32: cancellation is honored before the next chunk read");
            cts.Dispose();
        }
    }
}
