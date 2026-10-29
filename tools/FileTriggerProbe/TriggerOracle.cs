using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace FileTriggerProbe
{
    // Emit independently checkable data, not precomputed expected answers.
    internal static class TriggerOracle
    {
        private static string Join(IEnumerable<int> items)
        {
            var text = new List<string>();
            foreach (int item in items) text.Add(item.ToString(CultureInfo.InvariantCulture));
            return string.Join(",", text.ToArray());
        }
        internal static int Emit()
        {
            var random = new Random(731931);
            Console.WriteLine("D31-TRIGGER-ORACLE-V1");
            for (int test = 0; test < 5000; test++)
            {
                int size = random.Next(1, 129);
                var data = new double[size];
                var bits = new char[size];
                for (int i = 0; i < size; i++)
                {
                    bool high = random.Next(2) == 1;
                    data[i] = high ? 1 : -1;
                    bits[i] = high ? '1' : '0';
                }
                int gapCount = random.Next(0, 9);
                var gapIndices = new List<int>();
                for (int i = 0; i < gapCount; i++) gapIndices.Add(random.Next(size + 1));
                gapIndices.Sort();
                var gaps = new CaptureGap[gapIndices.Count];
                long missing = 0;
                for (int i = 0; i < gaps.Length; i++)
                {
                    int one = random.Next(1, 6);
                    gaps[i] = new CaptureGap(gapIndices[i], one);
                    missing += one;
                }
                var capture = new CaptureData { Samples = data, SampleRateHz = 10, Gaps = gaps, GapsTotalMissing = missing };
                int start = random.Next(size + 1);
                int length = random.Next(size - start + 1);
                int[] seams = CaptureGapBoundaries.ForWindow(capture, size, start, length);
                var trigger = new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), length, seams);
                var marks = new List<int>();
                for (int i = 0; i < length; i++)
                {
                    long hit = trigger.Feed(i, data[start + i]);
                    if (hit >= 0) marks.Add((int)hit);
                }
                long first = LazyTriggerScan.Run(delegate(long pos, int take)
                {
                    var part = new double[take];
                    Array.Copy(data, start + (int)pos, part, 0, take);
                    return part;
                }, new SegmentedTrigger(new EdgeStreamTrigger(0, TriggerEdge.Rising), length, seams),
                    length, CancellationToken.None, null);
                int point = -1, lo = -1, hi = -1, startHalf = 0, endHalf = 0, allowed = -1;
                if (length > 0)
                {
                    point = random.Next(length);
                    startHalf = random.Next(-12, 12);
                    endHalf = startHalf + random.Next(1, 13);
                    trigger.BoundsAt(point, out lo, out hi);
                    allowed = trigger.ZoneWithinSegment(point, startHalf / 20.0, endHalf / 20.0, 10) ? 1 : 0;
                }
                Console.WriteLine(string.Join("|", new[] {
                    test.ToString(CultureInfo.InvariantCulture), new string(bits),
                    start.ToString(CultureInfo.InvariantCulture), length.ToString(CultureInfo.InvariantCulture),
                    Join(gapIndices), Join(seams), Join(marks), first.ToString(CultureInfo.InvariantCulture),
                    point.ToString(CultureInfo.InvariantCulture), startHalf.ToString(CultureInfo.InvariantCulture),
                    endHalf.ToString(CultureInfo.InvariantCulture), allowed.ToString(CultureInfo.InvariantCulture),
                    lo.ToString(CultureInfo.InvariantCulture), hi.ToString(CultureInfo.InvariantCulture) }));
            }
            return 0;
        }
    }
}
