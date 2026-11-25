// Display-only MSO slice adapter: original aligned-view coordinates, not board truth.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static bool RejectMso(double[][] rows, double fs, int segment, double min, double max)
    {
        try { NativeMsoSlice.FromVisibleAnalog(rows, fs, segment, min, max); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void MsoSliceTests()
    {
        double[] a = new double[20000], b = new double[20000];
        for (int i = 0; i < a.Length; i++) { a[i] = i * .125; b[i] = -i; }
        var snap = NativeMsoSlice.FromVisibleAnalog(new[] { a, b }, 1000, 0, 2.0002, 2.0098);
        var ta = snap.Document.SeriesAt(0).Trace; var tb = snap.Document.SeriesAt(1).Trace;
        bool exact = snap.FirstSampleIndex == 2001 && snap.SampleCount == 9 && snap.SeriesCount == 2;
        for (int i = 0; i < snap.SampleCount; i++)
            exact &= ta.XAt(i) == (2001 + i) / 1000.0 && tb.XAt(i) == (2001 + i) / 1000.0
                && ta.YAt(i) == a[2001 + i] && tb.YAt(i) == b[2001 + i];
        Check(exact, "MSO viewport slice preserves every aligned sample and its absolute index/fs, without resampling");
        a[2001] = 999; b[2001] = 999;
        Check(ta.YAt(0) == 2001 * .125 && tb.YAt(0) == -2001, "later source edits cannot change an open MSO snapshot");
        var first = NativeMsoSlice.FromVisibleAnalog(new[] { a }, 1000, 0, -10, .003);
        Check(first.FirstSampleIndex == 0 && first.SampleCount == 4 && first.Document.SeriesAt(0).Trace.XAt(3) == .003,
            "viewport clipping includes only existing sample instants");
        var exactBoundary = NativeMsoSlice.FromVisibleAnalog(new[] { a }, 48000, 0, 7.0 / 48000, 27.0 / 48000);
        Check(exactBoundary.FirstSampleIndex == 7 && exactBoundary.SampleCount == 21,
            "viewport endpoints exactly at representable source times include both boundary samples");
        var max = NativeMsoSlice.FromVisibleAnalog(new[] { a }, 1, 0, 0, 8191);
        Check(max.SampleCount == 8192 && max.FirstSampleIndex == 0, "MSO slice accepts exactly 8192 values without dropping any");
        Check(RejectMso(new[] { a }, 1, 0, 0, 8192), "oversized visible MSO window is refused rather than silently cropped");
        Check(RejectMso(new[] { a }, 1, 1000, 0, 10), "multi-burst MSO view is refused rather than sewing unknown segment timing");
        Check(RejectMso(new[] { a }, 1, -1, 0, 10), "invalid negative segment metadata is refused");
        Check(RejectMso(new[] { a }, 1000, 0, 100, 101) && RejectMso(new[] { a }, 1000, 0, .0001, .0011),
            "off-record or fewer-than-two visible samples refuse without fabricated points");
        Check(RejectMso(new[] { a }, 1, 0, double.NaN, 1) && RejectMso(new[] { a }, 1, 0, 1, double.PositiveInfinity)
            && RejectMso(new[] { a }, double.NaN, 0, 0, 1) && RejectMso(new[] { a }, 0, 0, 0, 1)
            && RejectMso(new[] { a }, 1, 0, 2, 1), "nonfinite, invalid rate or reversed viewport is refused");
        Check(RejectMso(new[] { a, new double[2] }, 1, 0, 0, 1)
            && RejectMso(new double[][] { null }, 1, 0, 0, 1)
            && RejectMso(new[] { a, b, a, b, a }, 1, 0, 0, 1), "unequal, null or unsupported channel collections are refused");
        bool originReject = false;
        try { new NativeTimeSnapshot(1, long.MaxValue, new[] { "A" }, new[] { new double[2] }, null); }
        catch (ArgumentException) { originReject = true; }
        Check(originReject, "unrepresentable starting sample index is refused rather than wrapped");
        bool oracle = true; var rng = new Random(433);
        for (int trial = 0; trial < 400; trial++)
        {
            int start = rng.Next(1, 18000), count = rng.Next(2, 2000); double fs = 4096;
            var one = NativeMsoSlice.FromVisibleAnalog(new[] { a, b }, fs, 0,
                (start - .25) / fs, (start + count - .75) / fs);
            oracle &= one.FirstSampleIndex == start && one.SampleCount == count;
            var t = one.Document.SeriesAt(1).Trace;
            for (int i = 0; i < count; i++)
                oracle &= t.XAt(i) == (start + i) / fs && t.YAt(i) == b[start + i];
        }
        Check(oracle, "400 independent indexed viewport slices preserve every selected sample and source time");

        var words = new uint[20000];
        for (int i = 0; i < words.Length; i++) words[i] = (uint)((i * 257) ^ (i >> 2));
        var digital = NativeMsoSlice.FromVisibleDigital(words, 1000, 16, 0, 2.0002, 2.0098);
        bool digitalExact = digital.FirstSampleIndex == 2001 && digital.SampleCount == 9 && digital.LaneCount == 16
            && digital.Document.Layout == NativeChartLayout.DigitalLanes;
        for (int lane = 0; lane < digital.LaneCount; lane++)
        {
            var trace = digital.Document.SeriesAt(lane).Trace;
            digitalExact &= digital.Document.SeriesAt(lane).Name == "D" + lane && trace.Mode == NativeTraceMode.DigitalStep;
            for (int i = 0; i < digital.SampleCount; i++)
                digitalExact &= trace.XAt(i) == (2001 + i) / 1000.0
                    && trace.YAt(i) == ((words[2001 + i] >> lane) & 1u) && !trace.BreakBefore(i);
        }
        Check(digitalExact, "MSO digital slice preserves every selected source word bit and exact source index time across 16 lanes");
        Check(digital.RecordBreaks == 0, "aligned MSO slice reports no annotated internal breaks, not a continuity guarantee");
        double savedBit = digital.Document.SeriesAt(15).Trace.YAt(0); words[2001] ^= 1u << 15;
        Check(digital.Document.SeriesAt(15).Trace.YAt(0) == savedBit, "digital snapshot owns copied lane values");
        var seven = NativeMsoSlice.FromVisibleDigital(words, 48000, 7, 0, 7.0 / 48000, 27.0 / 48000);
        Check(seven.LaneCount == 7 && seven.FirstSampleIndex == 7 && seven.SampleCount == 21
            && seven.Document.SeriesAt(6).Name == "D6", "authorized seven-lane view includes both exact source-time boundaries");
        var maxDigital = NativeMsoSlice.FromVisibleDigital(words, 1, 1, 0, 0, 8191);
        Check(maxDigital.SampleCount == 8192, "digital slice accepts the full 8192-sample limit");
        Check(Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, 1, 1, 0, 0, 8192); })
            && Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, 1, 1, 7, 0, 10); })
            && Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, 1, 1, -1, 0, 10); }),
            "digital slice refuses oversized and unverified burst windows");
        Check(Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, 1, 0, 0, 0, 10); })
            && Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, 1, 17, 0, 0, 10); })
            && Throws(delegate { NativeMsoSlice.FromVisibleDigital(null, 1, 1, 0, 0, 10); })
            && Throws(delegate { NativeMsoSlice.FromVisibleDigital(words, double.NaN, 1, 0, 0, 10); }),
            "digital slice rejects unavailable lane counts, invalid input and rate");
        var edges = NativeProjection.Build(seven.Document.SeriesAt(0).Trace, seven.Document.Fit);
        Check(edges.TrueForAll(e => Near(e.X0, e.X1) || Near(e.Y0, e.Y1)),
            "digital slice renders steps, never invented diagonal edges");
    }
}
