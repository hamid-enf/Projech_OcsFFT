// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / EnvelopePyramidTests.cs
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class EnvelopePyramidTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Envelope pyramid (Core numerical index)");
            var wave = new double[1001];
            wave[63] = -12; wave[64] = 27; wave[999] = 50;
            var index = EnvelopePyramid.BuildSnapshot(wave);
            var buckets = new EnvelopeBucket[4];
            int count = index.FillBuckets(64, 999, 1, buckets);
            SelfTestHost.Check(count == 1 && buckets[0].StartIndex == 64 && buckets[0].EndExclusive == 999
                && buckets[0].Minimum == 0 && buckets[0].Maximum == 27,
                "pyramid: exact clipped extrema exclude the spikes on both outside edges");
            wave[64] = -100;
            index.FillBuckets(64, 65, 1, buckets);
            SelfTestHost.Check(index.OwnsSampleSnapshot && buckets[0].Minimum == 27,
                "pyramid: snapshot is independent of subsequent source edits");

            var holes = EnvelopePyramid.BuildSnapshot(new[] { 1.0, double.NaN, -2.0, double.NaN, double.NaN });
            count = holes.FillBuckets(0, 5, 1, buckets);
            SelfTestHost.Check(count == 1 && buckets[0].Minimum == -2.0 && buckets[0].Maximum == 1.0 && buckets[0].HasGap,
                "pyramid: a mixed hole is named, not hidden by its extrema");
            holes.FillBuckets(3, 5, 1, buckets);
            SelfTestHost.Check(double.IsNaN(buckets[0].Minimum) && double.IsNaN(buckets[0].Maximum) && buckets[0].HasGap,
                "pyramid: an all-NaN bucket stays a gap");
            var nonFinite = EnvelopePyramid.BuildSnapshot(new[] { double.PositiveInfinity, 3.0, double.NegativeInfinity });
            nonFinite.FillBuckets(0, 3, 1, buckets);
            SelfTestHost.Check(buckets[0].Minimum == 3 && buckets[0].Maximum == 3 && buckets[0].HasGap,
                "pyramid: infinities are treated as holes, never finite extrema");
            count = holes.FillBuckets(0, 4, 4, buckets);
            SelfTestHost.Check(count == 4 && buckets[1].StartIndex == 1 && buckets[1].EndExclusive == 2
                && double.IsNaN(buckets[1].Minimum),
                "pyramid: zoomed spans fitting the budget retain one bucket per sample");
            var empty = EnvelopePyramid.BuildBorrowed(new double[0]);
            SelfTestHost.Check(empty.FillBuckets(0, 0, 4, buckets) == 0 && empty.SummaryPayloadBytes == 0,
                "pyramid: empty source and range return no buckets");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { holes.FillBuckets(-1, 2, 1, buckets); },
                "pyramid: negative viewport is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { holes.FillBuckets(4, 6, 1, buckets); },
                "pyramid: viewport past source is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { holes.FillBuckets(0, 3, 0, buckets); },
                "pyramid: a zero bucket budget is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { holes.FillBuckets(0, 3, 5, buckets); },
                "pyramid: an undersized caller buffer is refused");
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { EnvelopePyramid.BuildSnapshot(wave, cancelled.Token); },
                    "pyramid: a cancelled build never returns a partial index");
            }

            int parallelFailures = 0;
            var readers = new Thread[4];
            for (int t = 0; t < readers.Length; t++)
            {
                readers[t] = new Thread(delegate()
                {
                    var local = new EnvelopeBucket[4];
                    for (int k = 0; k < 250; k++)
                    {
                        int written = index.FillBuckets(0, 1001, 4, local);
                        if (written < 1 || local[0].StartIndex != 0
                            || local[written - 1].EndExclusive != 1001)
                            Interlocked.Increment(ref parallelFailures);
                    }
                });
                readers[t].Start();
            }
            foreach (Thread reader in readers) reader.Join();
            SelfTestHost.Check(parallelFailures == 0,
                "pyramid: four concurrent readers use independent output buffers");

            // Deterministic independent brute-force oracle over clipped,
            // unaligned ranges, odd lengths and non-finite samples.
            var random = new Random(222);
            bool valid = true;
            int verified = 0;
            foreach (int n in new[] { 1, 63, 64, 65, 127, 129, 1001, 10001 })
            {
                var values = new double[n];
                for (int i = 0; i < n; i++)
                {
                    values[i] = i % 47 == 0 ? double.NaN
                        : i % 71 == 0 ? double.PositiveInfinity
                        : i % 89 == 0 ? double.NegativeInfinity
                        : random.NextDouble() * 200 - 100;
                }
                EnvelopePyramid pyramid = EnvelopePyramid.BuildBorrowed(values);
                for (int k = 0; k < 250 && valid; k++)
                {
                    int from = random.Next(n + 1), to = random.Next(n + 1);
                    if (from > to) { int swap = from; from = to; to = swap; }
                    int budget = random.Next(1, 131);
                    var output = new EnvelopeBucket[budget];
                    int written = pyramid.FillBuckets(from, to, budget, output);
                    int next = from;
                    if (written > budget || (from == to && written != 0) || (from != to && written == 0)) valid = false;
                    for (int j = 0; j < written && valid; j++)
                    {
                        EnvelopeBucket item = output[j];
                        if (item.StartIndex != next || item.EndExclusive <= next || item.EndExclusive > to) { valid = false; break; }
                        next = item.EndExclusive;
                        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                        bool any = false, hasHole = false;
                        for (int i = item.StartIndex; i < item.EndExclusive; i++)
                        {
                            double value = values[i];
                            if (double.IsNaN(value) || double.IsInfinity(value)) { hasHole = true; continue; }
                            if (!any || value < lo) lo = value;
                            if (!any || value > hi) hi = value;
                            any = true;
                        }
                        if (!any) { lo = double.NaN; hi = double.NaN; }
                        if (!EqualOrNaN(lo, item.Minimum) || !EqualOrNaN(hi, item.Maximum) || hasHole != item.HasGap) valid = false;
                        verified++;
                    }
                    if (next != to) valid = false;
                }
            }
            SelfTestHost.Check(valid && verified > 10000,
                "pyramid: 2000 randomized viewports match a direct source oracle and cover each sample exactly once");
        }

        private static bool EqualOrNaN(double a, double b)
        {
            return a == b || (double.IsNaN(a) && double.IsNaN(b));
        }
    }
}
