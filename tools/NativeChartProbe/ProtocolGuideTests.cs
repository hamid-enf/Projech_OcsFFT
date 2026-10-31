// Explicit protocol metadata and conservative gap coverage; no decoder runs.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static NativeChartDocument ProtocolDocument(double[] x, double[] y, bool[] breaks)
    {
        return new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("D", new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
    }
    private static bool ProtocolOracle(double[] x, double[] y, bool[] breaks, double start, double end, bool marker)
    {
        if (start < x[0] || end > x[x.Length - 1]) return false;
        if (marker)
        {
            for (int k = 0; k < x.Length; k++) if (x[k] == start)
            {
                if (!NativeTrace.IsFinite(y[k])) return false;
                if (k > 0 && (!NativeTrace.IsFinite(y[k - 1]) || breaks[k])) return false;
                if (k + 1 < x.Length && (!NativeTrace.IsFinite(y[k + 1]) || breaks[k + 1])) return false;
                return true;
            }
            for (int k = 0; k + 1 < x.Length; k++) if (x[k] < start && start < x[k + 1])
                return NativeTrace.IsFinite(y[k]) && NativeTrace.IsFinite(y[k + 1]) && !breaks[k + 1];
            return false;
        }
        for (int k = 0; k + 1 < x.Length; k++)
            if (x[k] < end && x[k + 1] > start &&
                (!NativeTrace.IsFinite(y[k]) || !NativeTrace.IsFinite(y[k + 1]) || breaks[k + 1])) return false;
        return true;
    }
    private static void ProtocolGuideTests()
    {
        var e = NativeProtocolSource.Encoder; var bit = NativeProtocolShape.Bit;
        var frame = NativeProtocolShape.Frame; var marker = NativeProtocolShape.Marker;
        double[] x = { 0, 1, 2, 3, 4, 5 }, y = { 0, 1, 1, double.NaN, 0, 1 };
        bool[] breaks = { false, false, true, false, false, false };
        var doc = ProtocolDocument(x, y, breaks);
        var items = new[] {
            new NativeProtocolGuide(e, frame, 0, 0, 1, "frame"),
            new NativeProtocolGuide(e, bit, 0, 1, 2, "bit"),
            new NativeProtocolGuide(e, bit, 0, 2, 4, "gap"),
            new NativeProtocolGuide(e, bit, 0, 4, 5, "after"),
            new NativeProtocolGuide(e, marker, 0, 1, 1, "seam"),
            new NativeProtocolGuide(e, marker, 0, 4, 4, "gap edge"),
            new NativeProtocolGuide(e, marker, 0, 5, 5, "end"),
            new NativeProtocolGuide(e, marker, 0, .5, .5, "inside"),
            new NativeProtocolGuide(e, frame, 0, -1, .5, "outside") };
        NativeProtocolGuides guides;
        try { guides = new NativeProtocolGuides(doc, items); }
        catch (Exception) { Check(false, "valid explicit guides must not throw"); return; }
        items[0] = null;
        Check(guides.Count == 9 && guides.Suppressed == 5 && guides.At(0) != null && guides.At(0).Start == 0 && guides.At(0).End == 1
            && ReferenceEquals(doc, guides.Document), "protocol metadata copied and tied to its exact digital document");
        Check(guides.KnownAt(0) && !guides.KnownAt(1) && !guides.KnownAt(2) && guides.KnownAt(3)
            && !guides.KnownAt(4) && !guides.KnownAt(5) && guides.KnownAt(6) && guides.KnownAt(7) && !guides.KnownAt(8),
            "explicit seams, NaN and outside intervals are suppressed; adjacent clean intervals remain");
        Check(Throws(delegate { new NativeProtocolGuide((NativeProtocolSource)0, bit, 0, 0, 1, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, (NativeProtocolShape)99, 0, 0, 1, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 16, 0, 1, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, 1, 1, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, marker, 0, 1, 2, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, double.NaN, 1, "x"); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, 0, 1, "x", -1); }),
            "guide kind, lane, finite endpoints and marker/span topology validated");
        Check(Throws(delegate { new NativeProtocolGuide(e, bit, 0, 0, 1, " "); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, 0, 1, "x\ny"); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, 0, 1, new string('a', 25)); })
            && Throws(delegate { new NativeProtocolGuide(e, bit, 0, 0, 1, " x"); }), "guide labels bounded and safe");
        var tooMany = new NativeProtocolGuide[129];
        for (int i = 0; i < tooMany.Length; i++) tooMany[i] = new NativeProtocolGuide(e, bit, 0, 0, 1, "x");
        Check(Throws(delegate { new NativeProtocolGuides(null, new NativeProtocolGuide[0]); })
            && Throws(delegate { new NativeProtocolGuides(doc, null); })
            && Throws(delegate { new NativeProtocolGuides(doc, tooMany); })
            && Throws(delegate { new NativeProtocolGuides(doc, new NativeProtocolGuide[] { null }); })
            && Throws(delegate { new NativeProtocolGuides(doc, new[] { new NativeProtocolGuide(e, bit, 1, 0, 1, "x") }); })
            && Throws(delegate { new NativeProtocolGuides(ChartLabSamples.AnalogPair(), new NativeProtocolGuide[0]); }),
            "guide array, cap, lane ownership and digital layout enforced");
        var demo = ChartLabSamples.ProtocolDemo(); var explicitGuides = ChartLabSamples.ProtocolDemoGuides(demo);
        Check(demo.Count == 2 && explicitGuides.Count == 12 && explicitGuides.Suppressed == 2
            && explicitGuides.At(1).Start == .08 && explicitGuides.At(1).End == .17
            && explicitGuides.At(2).Start == .17 && explicitGuides.At(2).End == .25
            && explicitGuides.At(3).Start == .25 && explicitGuides.At(3).End == .38
            && explicitGuides.At(0).GroupId == 1 && explicitGuides.At(3).GroupId == 1
            && explicitGuides.At(6).GroupId == 2 && explicitGuides.At(9).GroupId == 2,
            "synthetic fixture keeps supplied irregular bit boundaries, frame, markers and two unknown spans");
        var cycleItems = new[] {
            new NativeProtocolGuide(e, NativeProtocolShape.Cycle, 0, 4, 5, "last"),
            new NativeProtocolGuide(e, NativeProtocolShape.Cycle, 0, 0, 1, "first"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Cycle, 0, 0, 1, "decoder"),
            new NativeProtocolGuide(e, NativeProtocolShape.Cycle, 0, 1, 2, "seam"),
            new NativeProtocolGuide(e, marker, 0, 0, 0, "not cycle") };
        var navigation = new NativeProtocolGuides(doc, cycleItems); int firstIndex, lastIndex;
        Check(navigation.KnownCycleCount(e, 1) == 2 && navigation.KnownCycleCount(NativeProtocolSource.Decoder, 1) == 1
            && navigation.KnownCycleCount(e, 0) == 0 && navigation.KnownCycleCount(e, 2) == 0
            && navigation.KnownCycleCount((NativeProtocolSource)99, 1) == 0
            && navigation.TryCycleIndex(e, 1, 0, out firstIndex) && firstIndex == 1
            && navigation.TryCycleIndex(e, 1, 1, out lastIndex) && lastIndex == 0
            && navigation.CycleRank(e, 1, 1) == 0 && navigation.CycleRank(e, 1, 0) == 1
            && navigation.CycleRank(e, 1, 3) == -1,
            "cycle navigation sorts explicit known spans, filters source/lane and excludes seams");
        int refusedIndex; NativeViewport original = doc.Fit, focused;
        Check(!navigation.TryCycleIndex(e, 1, -1, out refusedIndex) && refusedIndex == -1
            && !navigation.TryCycleIndex(e, 1, 2, out refusedIndex) && refusedIndex == -1
            && !navigation.TryCycleView(3, original, out focused) && focused.XMin == original.XMin
            && !navigation.TryCycleView(4, original, out focused) && focused.XMax == original.XMax,
            "invalid ranks and unknown or non-cycle views refuse without changing the viewport");
        NativeViewport unusual;
        bool made = NativeViewport.TryCreate(-1, 6, -2, 3, out unusual);
        Check(made && navigation.TryCycleView(1, unusual, out focused) && Near(focused.XMin, 0)
            && Near(focused.XMax, 1.24) && focused.YMin == -2 && focused.YMax == 3
            && navigation.TryCycleView(0, unusual, out focused) && Near(focused.XMin, 3.76)
            && Near(focused.XMax, 5) && focused.YMin == -2 && focused.YMax == 3,
            "cycle views apply bounded padding and retain the current Y range");
        bool cycleOrderCorrect = true; var cycleRng = new Random(374);
        var cleanDoc = ProtocolDocument(new[] { 0.0, 10.0 }, new[] { 0.0, 1.0 }, new[] { false, false });
        for (int trial = 0; trial < 300; trial++)
        {
            int n = cycleRng.Next(1, 80); var shuffled = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                double start = cycleRng.Next(0, 80) / 10.0, end = start + cycleRng.Next(1, 10) / 10.0;
                shuffled[k] = new NativeProtocolGuide(k % 3 == 0 ? NativeProtocolSource.Decoder : e,
                    NativeProtocolShape.Cycle, 0, start, end, "c" + k.ToString());
            }
            var nav = new NativeProtocolGuides(cleanDoc, shuffled); int previous = -1;
            for (int rank = 0; rank < nav.KnownCycleCount(e, 1); rank++)
            {
                int candidate;
                if (!nav.TryCycleIndex(e, 1, rank, out candidate)) { cycleOrderCorrect = false; break; }
                int best = -1;
                for (int k = 0; k < n; k++)
                {
                    if (shuffled[k].Source != e || (previous >= 0 &&
                        (shuffled[k].Start < shuffled[previous].Start || (shuffled[k].Start == shuffled[previous].Start &&
                         (shuffled[k].End < shuffled[previous].End || (shuffled[k].End == shuffled[previous].End && k <= previous)))))) continue;
                    if (best < 0 || shuffled[k].Start < shuffled[best].Start || (shuffled[k].Start == shuffled[best].Start &&
                        (shuffled[k].End < shuffled[best].End || (shuffled[k].End == shuffled[best].End && k < best)))) best = k;
                }
                if (candidate != best || nav.CycleRank(e, 1, candidate) != rank) cycleOrderCorrect = false;
                previous = candidate;
            }
        }
        Check(cycleOrderCorrect, "300 shuffled cycle lists match an independent chronological ordering oracle");
        bool correct = true; var rng = new Random(356);
        for (int trial = 0; trial < 2500; trial++)
        {
            int n = rng.Next(4, 50); var tx = new double[n]; var ty = new double[n]; var seam = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (i > 0) tx[i] = tx[i - 1] + .01 + rng.NextDouble();
                ty[i] = rng.Next(10) == 0 ? double.NaN : rng.Next(2); seam[i] = i > 0 && rng.Next(13) == 0;
            }
            int a = rng.Next(n), b = rng.Next(a, n); bool mark = rng.Next(3) == 0;
            double start = tx[a], end = tx[b];
            if (mark) { if (a + 1 < n && rng.Next(2) == 0) start = (tx[a] + tx[a + 1]) * .5; end = start; }
            else if (a == b) { if (b + 1 < n) end = tx[b + 1]; else start = tx[a - 1]; }
            if (rng.Next(12) == 0) start = -1;
            if (mark) end = start;
            else if (rng.Next(12) == 0) end = tx[n - 1] + 1;
            var g = new NativeProtocolGuide(e, mark ? marker : bit, 0, start, end, "oracle");
            bool actual = new NativeProtocolGuides(ProtocolDocument(tx, ty, seam), new[] { g }).KnownAt(0);
            if (actual != ProtocolOracle(tx, ty, seam, start, end, mark)) correct = false;
        }
        Check(correct, "2500 irregular sample/marker/seam/gap cases match independent linear coverage oracle");
    }
}
