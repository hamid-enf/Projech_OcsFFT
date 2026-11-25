// Additional pure-source tests: dense analog, conservative gaps and axis ticks.
using System;
using System.Globalization;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static NativeDenseAnalog Sequence(int n)
    {
        var x = new double[n]; var y = new double[n];
        for (int i = 0; i < n; i++) { x[i] = i / (double)(n - 1); y[i] = Math.Sin(x[i]); }
        return new NativeDenseAnalog(x, y, null);
    }

    private static void DenseTests()
    {
        double[] x = { 0, 1, 2 }; double[] y = { 0, 1, 2 }; bool[] seam = { false, false, true };
        var snapshot = new NativeDenseAnalog(x, y, seam);
        x[1] = 9; y[1] = 9; seam[2] = false;
        Check(snapshot.XAt(1) == 1 && snapshot.YAt(1) == 1 && snapshot.BreakBefore(2), "dense snapshot owns copies");
        Check(Throws(delegate { new NativeDenseAnalog(null, y, null); }), "dense null input refused");
        Check(Throws(delegate { new NativeDenseAnalog(new double[1], new double[1], null); }), "dense single point refused");
        Check(Throws(delegate { new NativeDenseAnalog(new double[2], new double[1], null); }), "dense length mismatch refused");
        var tooManyX = new double[NativeDenseAnalog.MaxSamples + 1];
        var tooManyY = new double[tooManyX.Length];
        for (int i = 0; i < tooManyX.Length; i++) tooManyX[i] = i / (double)(tooManyX.Length - 1);
        Check(Throws(delegate { new NativeDenseAnalog(tooManyX, tooManyY, null); }),
            "dense capacity rejects otherwise-valid samples");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, new bool[1]); }), "dense break size refused");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 0.0, 0.0 }, new[] { 0.0, 1.0 }, null); }), "dense duplicate time refused");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 1.0, 0.0 }, new[] { 0.0, 1.0 }, null); }), "dense descending time refused");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 0.0, double.NaN }, new[] { 0.0, 1.0 }, null); }), "dense nonfinite time refused");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 0.0, 1.0 }, new[] { 0.0, 1e10 }, null); }), "dense unbounded value refused");
        Check(Throws(delegate { new NativeDenseAnalog(new[] { 0.0, 1e-10 }, new[] { 0.0, 1.0 }, null); }), "dense unusable domain refused");
        Check(Throws(delegate { NativeEnvelopeProjection.Build(null, View(0, 1, -1, 1), 1); }), "envelope null record refused");
        Check(Throws(delegate { NativeEnvelopeProjection.Build(snapshot, default(NativeViewport), 1); }), "envelope invalid viewport refused");
        Check(Throws(delegate { NativeEnvelopeProjection.Build(snapshot, View(0, 1, -1, 1), 0); })
            && Throws(delegate { NativeEnvelopeProjection.Build(snapshot, View(0, 1, -1, 1), 2049); }), "envelope bin bounds enforced");

        NativeDenseAnalog fixture = ChartLabSamples.DenseAnalogWithArtifacts();
        NativeViewport full = View(0, 1, -1.3, 1.3);
        NativeEnvelope e = NativeEnvelopeProjection.Build(fixture, full, 838);
        int high = (int)(fixture.XAt(20000) * e.BinCount), low = (int)(fixture.XAt(42000) * e.BinCount);
        int gap = (int)(fixture.XAt(30000) * e.BinCount), edge = (int)(fixture.XAt(49152) * e.BinCount);
        Check(fixture.Count == 65536 && fixture.YAt(20000) == 1.2 && fixture.YAt(42000) == -1.15,
            "64k fixture has two actual one-sample peaks");
        Check(e.BinAt(high).HasRange && e.BinAt(high).Max == 1.2
            && e.BinAt(low).HasRange && e.BinAt(low).Min == -1.15, "both peaks survive separate non-gap range buckets");
        Check(e.BinAt(gap).IsGap && !e.BinAt(gap).HasRange && double.IsNaN(e.BinAt(gap).Min)
            && e.BinAt(edge).IsGap && e.GapCount > 1, "missing interval and seam are conservatively marked");
        Check(e.VisibleSampleCount == 65536 && e.RangeCount + e.GapCount <= e.BinCount
            && e.MaskedFiniteSamples > 0, "bounded bucket counters distinguish masked samples");
        var denseFull = NativeDenseView.Build(fixture, full, 838);
        Check(!denseFull.IsDetail && !denseFull.DetailUnavailable && denseFull.SegmentCount == 0,
            "dense full view is range buckets, not a fabricated line");
        var detail = NativeDenseView.Build(fixture, View(.492, .508, -1.3, 1.3), 838);
        Check(detail.IsDetail && detail.SegmentCount > 900 && detail.SegmentCount < NativeDenseView.MaxDetailSamples,
            "zoom switches to adjacent original sample segments");
        Check(fixture.YAt(20000) == 1.2 && double.IsNaN(fixture.YAt(30000)) && fixture.BreakBefore(49152),
            "projection and zoom never modify dense source samples");

        var split = new NativeDenseAnalog(new[] { 0.0, 1, 2, 3, 4 },
            new[] { 0.0, 1, double.NaN, 3, 4 }, null);
        e = NativeEnvelopeProjection.Build(split, View(0, 4, -1, 5), 1);
        Check(e.BinAt(0).IsGap && !e.BinAt(0).HasRange && e.BinAt(0).FiniteSampleCount == 0
            && e.MaskedFiniteSamples == 4, "gap suppresses every finite sample in a shared bucket");
        var seamOnly = new NativeDenseAnalog(new[] { 0.0, 1, 2, 3 }, new[] { 0.0, 1, 2, 3 },
            new[] { false, false, true, false });
        e = NativeEnvelopeProjection.Build(seamOnly, View(1.25, 1.75, -1, 5), 10);
        Check(e.VisibleSampleCount == 0 && e.GapCount == 10 && e.RangeCount == 0,
            "outside neighbours mark a seam that spans an empty viewport");
        detail = NativeDenseView.Build(seamOnly, View(1.25, 1.75, -1, 5), 10);
        Check(detail.IsDetail && detail.SegmentCount == 0, "detail does not bridge a seam across empty viewport");
        var isolated = new NativeDenseAnalog(new[] { 0.0, 1.0, 2.0 }, new[] { double.NaN, 1.0, double.NaN }, null);
        detail = NativeDenseView.Build(isolated, View(0, 2, -1, 2), 10);
        Check(detail.IsDetail && detail.SegmentCount == 0 && isolated.YAt(1) == 1.0,
            "detail currently omits isolated point glyphs without changing the sample");
        var validCrossing = new NativeDenseAnalog(new[] { 0.0, 10.0 }, new[] { 0.0, 10.0 }, null);
        detail = NativeDenseView.Build(validCrossing, View(4, 6, 0, 10), 10);
        Check(detail.IsDetail && detail.SegmentCount == 1 && Near(detail.SegmentAt(0).X0, 0)
            && Near(detail.SegmentAt(0).X1, 1) && Near(detail.SegmentAt(0).Y0, .4)
            && Near(detail.SegmentAt(0).Y1, .6), "detail clips valid neighbour crossing without visible samples");
        var extreme = new NativeDenseAnalog(new[] { -1e9, 1e9 }, new[] { -1e9, 1e9 }, null);
        detail = NativeDenseView.Build(extreme, View(0, 1e-9, 0, 1e-9), 8);
        Check(!detail.IsDetail && detail.DetailUnavailable && detail.BucketSummary.RangeCount == 0 && detail.SegmentCount == 0,
            "unsafe extreme crossing reports numeric refusal and never draws a false line");
        var infinities = new NativeDenseAnalog(new[] { 0.0, 1, 2, 3 },
            new[] { 0.0, double.PositiveInfinity, double.NegativeInfinity, 1.0 }, null);
        e = NativeEnvelopeProjection.Build(infinities, View(0, 3, -1, 2), 12);
        Check(e.GapCount == 12 && e.RangeCount == 0, "both signs of infinity mark gaps");
        Check(NativeDenseView.Build(Sequence(2048), full, 100).IsDetail
            && !NativeDenseView.Build(Sequence(2049), full, 100).IsDetail, "detail sample cap is exact");
        NativeDenseAnalog maximum = Sequence(NativeDenseAnalog.MaxSamples);
        NativeDenseView maximumView = NativeDenseView.Build(maximum, full, NativeEnvelopeProjection.MaxBins);
        Check(NativeDenseAnalog.MaxSamples == 262144 && maximum.Count == 262144 && !maximumView.IsDetail
            && maximumView.BucketSummary.VisibleSampleCount == 262144 && maximumView.BucketSummary.BinCount == 2048,
            "maximum bounded record projects without truncating source samples");
        DenseOracleTests();
    }

    // Independent brute-force bin/interval oracle (not the production binary
    // search or difference array). Binary-exact times and bucket boundaries.
    private static void DenseOracleTests()
    {
        var random = new Random(334); int failures = 0, cases = 1200;
        for (int trial = 0; trial < cases; trial++)
        {
            const int n = 33;
            var x = new double[n]; var y = new double[n]; var breaks = new bool[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = i / 2.0;
                int kind = random.Next(12);
                y[i] = kind == 0 ? double.NaN : (kind == 1 ? double.PositiveInfinity : random.Next(-5, 6));
                breaks[i] = random.Next(13) == 0;
            }
            double xmin = random.Next(0, 15), xmax = random.Next((int)xmin + 1, 17);
            int bins = 1 << random.Next(0, 7);
            NativeEnvelope actual = NativeEnvelopeProjection.Build(new NativeDenseAnalog(x, y, breaks), View(xmin, xmax, -6, 6), bins);
            int visible = 0, masked = 0, rangeCount = 0, gapCount = 0;
            for (int i = 0; i < n; i++) if (x[i] >= xmin && x[i] <= xmax) visible++;
            bool good = actual.VisibleSampleCount == visible && actual.BinCount == bins;
            for (int b = 0; b < bins && good; b++)
            {
                double left = xmin + (xmax - xmin) * b / bins, right = xmin + (xmax - xmin) * (b + 1) / bins;
                int count = 0; double min = 0, max = 0; bool isGap = false;
                for (int i = 0; i < n; i++)
                    if (x[i] >= left && (x[i] < right || (b == bins - 1 && x[i] <= right)) && NativeTrace.IsFinite(y[i]))
                    {
                        if (count == 0) min = max = y[i];
                        else { min = Math.Min(min, y[i]); max = Math.Max(max, y[i]); }
                        count++;
                    }
                for (int i = 1; i < n; i++)
                {
                    if (!breaks[i] && NativeTrace.IsFinite(y[i - 1]) && NativeTrace.IsFinite(y[i])) continue;
                    if (x[i] < xmin || x[i - 1] > xmax) continue;
                    double start = Math.Max(x[i - 1], xmin), end = Math.Min(x[i], xmax);
                    if ((start < right && end >= left) || (b == bins - 1 && start == right && end == right))
                    { isGap = true; break; }
                }
                NativeEnvelopeBin got = actual.BinAt(b);
                if (isGap) { gapCount++; masked += count; }
                else if (count > 0) rangeCount++;
                good = got.IsGap == isGap && got.HasRange == (!isGap && count > 0)
                    && got.FiniteSampleCount == (isGap ? 0 : count)
                    && (got.HasRange ? got.Min == min && got.Max == max : double.IsNaN(got.Min) && double.IsNaN(got.Max));
            }
            good &= actual.MaskedFiniteSamples == masked && actual.RangeCount == rangeCount && actual.GapCount == gapCount;
            if (!good) failures++;
        }
        Check(failures == 0, "1200 brute-force interval/bucket oracle cases (failures=" + failures + ")");
    }

    private static bool ValidTicks(NativeAxisTicks ticks)
    {
        double previous = double.NegativeInfinity, step = double.PositiveInfinity;
        for (int i = 1; i < ticks.Count; i++) step = Math.Min(step, ticks.ValueAt(i) - ticks.ValueAt(i - 1));
        for (int i = 0; i < ticks.Count; i++)
        {
            double parsed;
            if (!double.TryParse(ticks.LabelAt(i), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                || parsed <= previous || Math.Abs(parsed - ticks.ValueAt(i)) > step * .01) return false;
            previous = parsed;
        }
        return true;
    }

    private static void AxisTests()
    {
        NativeAxisTicks ticks = NativeAxisTicks.Create(0, 1e-9);
        Check(ticks.Count == 5 && ValidTicks(ticks) && ticks.LabelAt(0) != ticks.LabelAt(1), "nanosecond ticks remain distinct and accurate");
        ticks = NativeAxisTicks.Create(1e9 - 1e-6, 1e9);
        Check(ValidTicks(ticks), "large-offset, tiny-span axis labels stay distinct");
        double next = 1e9, a = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(next) - 1);
        ticks = NativeAxisTicks.Create(a, next);
        Check(ticks.Count == 2 && ValidTicks(ticks), "one-ULP axis falls back to two representable endpoints");
        Check(Throws(delegate { NativeAxisTicks.Create(0, 0); }) && Throws(delegate { NativeAxisTicks.Create(double.NaN, 1); }),
            "invalid axis ranges refused");
        ticks = NativeAxisTicks.Create(-.8, .8);
        Check(ticks.LabelAt(0) == "-0.8" && ticks.LabelAt(2) == "0" && ticks.LabelAt(4) == "0.8",
            "ordinary axis stays short, invariant and sign-correct");
        ticks = NativeAxisTicks.Create(0, 1e-9);
        string position = ticks.FormatPosition(0.000000000123);
        double parsedPosition;
        Check(double.TryParse(position, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedPosition)
            && Math.Abs(parsedPosition - 0.000000000123) <= 1e-13 && ticks.FormatPosition(double.NaN) == "—",
            "pointer formatting resolves small spans and rejects nonfinite positions");
        var random = new Random(33401); int bad = 0;
        for (int i = 0; i < 3000; i++)
        {
            double min = (random.NextDouble() - .5) * 100000.0;
            double span = Math.Pow(10, -7 + 9 * random.NextDouble());
            ticks = NativeAxisTicks.Create(min, min + span);
            if (!ValidTicks(ticks)) bad++;
        }
        Check(bad == 0, "3000 randomized axis label accuracy cases (failures=" + bad + ")");
    }
}
