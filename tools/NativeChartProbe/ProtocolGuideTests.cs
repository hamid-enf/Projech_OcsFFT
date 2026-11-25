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
        Check(typeof(NativeProtocolGuides).GetMethod("KnownMarkerCount") != null
            && typeof(NativeProtocolGuides).GetMethod("TryMarkerIndex") != null
            && typeof(NativeProtocolGuides).GetMethod("MarkerRank") != null
            && typeof(NativeProtocolGuides).GetMethod("TryMarkerView") != null,
            "known explicit marker events have deterministic bounded navigation");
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
        var navigationDoc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("gap", new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("clean", new NativeTrace(x, new[] { 0.0, 1, 0, 1, 0, 1 }, new bool[6], NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var navMarkerItems = new[] {
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 1, 4, 4, "lane1 last"),
            new NativeProtocolGuide(e, marker, 0, .5, .5, "first"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 0, .5, .5, "tie dec"),
            new NativeProtocolGuide(e, marker, 1, .5, .5, "tie lane"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 0, 1, 1, "seam"),
            new NativeProtocolGuide(e, marker, 0, 4, 4, "nan edge"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 0, 5, 5, "end"),
            new NativeProtocolGuide(e, frame, 0, 0, 1, "not marker"),
            new NativeProtocolGuide(e, marker, 0, .5, .5, "tie enc") };
        var events = new NativeProtocolGuides(navigationDoc, navMarkerItems);
        int[] expectedOrder = { 1, 2, 8, 3, 0, 6 }; bool fixedOrder = events.KnownMarkerCount(3, 3) == expectedOrder.Length;
        for (int r = 0; r < expectedOrder.Length; r++)
        {
            int foundIndex;
            fixedOrder &= events.TryMarkerIndex(3, 3, r, out foundIndex) && foundIndex == expectedOrder[r]
                && events.MarkerRank(3, 3, expectedOrder[r]) == r;
        }
        Check(fixedOrder && events.KnownMarkerCount(1, 1) == 2 && events.KnownMarkerCount(2, 1) == 2
            && events.KnownMarkerCount(2, 2) == 1 && events.KnownMarkerCount(0, 3) == 0
            && events.MarkerRank(3, 3, 4) == -1 && events.MarkerRank(3, 3, 5) == -1,
            "marker order uses explicit time, lane and input ties; seam and NaN coverage are suppressed");
        Check(!events.TryMarkerIndex(-1, 3, 0, out refusedIndex) && refusedIndex == -1
            && !events.TryMarkerIndex(4, 3, 0, out refusedIndex) && refusedIndex == -1
            && !events.TryMarkerIndex(3, 4, 0, out refusedIndex) && refusedIndex == -1
            && !events.TryMarkerIndex(3, 3, -1, out refusedIndex) && refusedIndex == -1
            && !events.TryMarkerIndex(3, 3, 6, out refusedIndex) && refusedIndex == -1
            && events.MarkerRank(3, -1, 1) == -1,
            "invalid source, lane and marker ranks refuse without a fabricated index");
        NativeViewport markerView;
        bool madeMarkerView = NativeViewport.TryCreate(1, 2, -2, 3, out markerView);
        Check(madeMarkerView && events.TryMarkerView(1, markerView, out focused)
            && Near(focused.XMin, 0) && Near(focused.XMax, 1) && focused.YMin == -2 && focused.YMax == 3
            && events.TryMarkerView(6, markerView, out focused) && Near(focused.XMin, 4.5) && Near(focused.XMax, 5.5)
            && focused.XSpan == markerView.XSpan && focused.YMin == markerView.YMin && focused.YMax == markerView.YMax,
            "marker jump preserves time scale and Y, even when the jump crosses unknown time");
        Check(!events.TryMarkerView(4, markerView, out focused) && focused.XMin == markerView.XMin
            && !events.TryMarkerView(5, markerView, out focused) && focused.XMax == markerView.XMax
            && !events.TryMarkerView(7, markerView, out focused) && focused.XMin == markerView.XMin
            && !events.TryMarkerView(-1, markerView, out focused)
            && !events.TryMarkerView(1, default(NativeViewport), out focused),
            "suppressed, non-marker, invalid-index and invalid-view navigation fail atomically");
        bool eventOracle = true; var eventRng = new Random(384);
        for (int trial = 0; trial < 300; trial++)
        {
            int n = eventRng.Next(1, 90); var shuffled = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                double t = eventRng.Next(0, 11) * .5;
                shuffled[k] = new NativeProtocolGuide(eventRng.Next(2) == 0 ? e : NativeProtocolSource.Decoder,
                    marker, eventRng.Next(2), t, t, "m" + k.ToString());
            }
            var nav = new NativeProtocolGuides(navigationDoc, shuffled); int sourceMask = eventRng.Next(4), laneMask = eventRng.Next(4);
            bool[] used = new bool[n]; int count = 0;
            for (int rank = 0; rank < n; rank++)
            {
                int best = -1;
                for (int k = 0; k < n; k++)
                {
                    var item = shuffled[k];
                    bool known = item.Lane == 0 ? ProtocolOracle(x, y, breaks, item.Start, item.Start, true) : true;
                    if (used[k] || !known || (sourceMask & (int)item.Source) == 0 || (laneMask & (1 << item.Lane)) == 0) continue;
                    if (best < 0 || item.Start < shuffled[best].Start || (item.Start == shuffled[best].Start
                        && (item.Lane < shuffled[best].Lane || (item.Lane == shuffled[best].Lane && k < best)))) best = k;
                }
                if (best < 0) break;
                int actual;
                if (!nav.TryMarkerIndex(sourceMask, laneMask, rank, out actual) || actual != best
                    || nav.MarkerRank(sourceMask, laneMask, best) != rank) eventOracle = false;
                used[best] = true; count++;
            }
            if (nav.KnownMarkerCount(sourceMask, laneMask) != count) eventOracle = false;
        }
        Check(eventOracle, "300 shuffled marker lists match independent gap, filter and stable-order oracle");
        var bitItems = new[] {
            new NativeProtocolGuide(e, bit, 0, 0, .5, "bit0"),
            new NativeProtocolGuide(e, bit, 0, .5, 1, "bit1"),
            new NativeProtocolGuide(e, bit, 0, 1, 2, "seam bit"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, bit, 0, 4, 5, "decoder bit"),
            new NativeProtocolGuide(e, frame, 0, 0, 1, "not bit") };
        var bitNav = new NativeProtocolGuides(doc, bitItems); double boundary; int guideIndex; bool isStart;
        Check(bitNav.TryNearestBitBoundary(0, 1, .45, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && boundary == .5 && guideIndex == 0 && !isStart
            && bitNav.TryNearestBitBoundary(0, 1, .25, .3, 0, 5, out boundary, out guideIndex, out isStart)
            && boundary == 0 && guideIndex == 0 && isStart
            && bitNav.TryNearestBitBoundary(0, 2, 4.1, .2, 0, 5, out boundary, out guideIndex, out isStart)
            && boundary == 4 && guideIndex == 3 && isStart,
            "bit snap uses supplied endpoints, nearest earlier ties and deterministic source provenance");
        Check(!bitNav.TryNearestBitBoundary(0, 1, 1.05, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && double.IsNaN(boundary) && guideIndex == -1
            && !bitNav.TryNearestBitBoundary(0, 2, 3.95, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 1, 1.9, .2, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 1, .55, .1, .51, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 2, .45, .1, 0, 5, out boundary, out guideIndex, out isStart),
            "bit snap refuses paths across seams/gaps, suppressed cells, clipped endpoints and hidden sources");
        var seamOnly = new NativeProtocolGuides(doc, new[] { new NativeProtocolGuide(e, bit, 0, 1, 2, "seam bit") });
        Check(!seamOnly.TryNearestBitBoundary(0, 1, .95, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && double.IsNaN(boundary) && guideIndex == -1,
            "a locally reachable endpoint stays suppressed when its whole supplied bit crosses a seam");
        var frameOnly = new NativeProtocolGuides(doc, new[] { new NativeProtocolGuide(e, frame, 0, 0, 1, "frame") });
        Check(!frameOnly.TryNearestBitBoundary(0, 1, .05, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && double.IsNaN(boundary) && guideIndex == -1, "a frame never manufactures bit endpoints");
        Check(!bitNav.TryNearestBitBoundary(-1, 1, .5, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(1, 1, .5, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 0, .5, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 4, .5, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 1, double.NaN, .1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 1, .5, -1, 0, 5, out boundary, out guideIndex, out isStart)
            && !bitNav.TryNearestBitBoundary(0, 1, .5, .1, 1, 0, out boundary, out guideIndex, out isStart),
            "bit snap rejects invalid lane, source, radius and visible bounds");
        var twoLane = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("L0", cleanDoc.SeriesAt(0).Trace), new NativeChartSeries("L1", cleanDoc.SeriesAt(0).Trace) }, -.2, 1.2);
        var laneBits = new NativeProtocolGuides(twoLane, new[] {
            new NativeProtocolGuide(e, bit, 0, 1, 2, "encoder"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, bit, 1, 1, 2, "decoder") });
        Check(laneBits.TryNearestBitBoundary(1, 3, 1.1, .2, 0, 10, out boundary, out guideIndex, out isStart)
            && boundary == 1 && guideIndex == 1 && isStart
            && !laneBits.TryNearestBitBoundary(1, 1, 1.1, .2, 0, 10, out boundary, out guideIndex, out isStart),
            "bit snap cannot borrow another lane or a filtered source");
        bool bitOracle = true; var bitRng = new Random(376);
        for (int trial = 0; trial < 1000; trial++)
        {
            int n = bitRng.Next(1, 65), sources = bitRng.Next(1, 4); var supplied = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                double start = bitRng.Next(0, 80) / 10.0, end = start + bitRng.Next(1, 10) / 10.0;
                supplied[k] = new NativeProtocolGuide(k % 2 == 0 ? e : NativeProtocolSource.Decoder, bit, 0, start, end, "b" + k.ToString());
            }
            double lo = bitRng.Next(0, 40) / 10.0, hi = 6 + bitRng.Next(0, 41) / 10.0;
            double target = lo + bitRng.NextDouble() * (hi - lo), radius = bitRng.NextDouble();
            bool expectedFound = false, expectedStart = false; int expectedIndex = -1;
            double expectedBoundary = double.NaN, bestDistance = radius;
            for (int k = 0; k < n; k++)
                if ((sources & (int)supplied[k].Source) != 0)
                    for (int side = 0; side < 2; side++)
                    {
                        double point = side == 0 ? supplied[k].Start : supplied[k].End;
                        double distance = Math.Abs(point - target);
                        if (point < lo || point > hi || distance > bestDistance) continue;
                        if (expectedFound && (distance > bestDistance || (distance == bestDistance && point >= expectedBoundary))) continue;
                        expectedFound = true; bestDistance = distance; expectedBoundary = point; expectedIndex = k; expectedStart = side == 0;
                    }
            var nav = new NativeProtocolGuides(cleanDoc, supplied);
            bool found = nav.TryNearestBitBoundary(0, sources, target, radius, lo, hi, out boundary, out guideIndex, out isStart);
            bitOracle &= found == expectedFound && (found ? boundary == expectedBoundary && guideIndex == expectedIndex && isStart == expectedStart
                : double.IsNaN(boundary) && guideIndex == -1);
        }
        Check(bitOracle, "1000 independently enumerated bit-boundary source/range/tie cases");
        Check(typeof(NativeProtocolGuides).GetMethod("TryNearestMarker") != null,
            "explicit known marker snapping has a lane-local query");
        var markerItems = new[] {
            new NativeProtocolGuide(e, marker, 0, .5, .5, "encoder"),
            new NativeProtocolGuide(e, marker, 0, 0, 0, "first"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 0, .5, .5, "duplicate"),
            new NativeProtocolGuide(e, marker, 0, 1, 1, "at seam"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 0, 4.5, 4.5, "after gap"),
            new NativeProtocolGuide(e, marker, 0, 5, 5, "last"),
            new NativeProtocolGuide(e, frame, 0, 0, 1, "not a marker") };
        var markerNav = new NativeProtocolGuides(doc, markerItems); double position; int markerIndex;
        Check(markerNav.TryNearestMarker(0, 1, .45, .1, 0, 5, out position, out markerIndex)
            && position == .5 && markerIndex == 0
            && markerNav.TryNearestMarker(0, 1, .25, .3, 0, 5, out position, out markerIndex)
            && position == 0 && markerIndex == 1
            && markerNav.TryNearestMarker(0, 3, .5, 0, 0, 5, out position, out markerIndex)
            && position == .5 && markerIndex == 0
            && markerNav.TryNearestMarker(0, 2, .5, 0, 0, 5, out position, out markerIndex)
            && position == .5 && markerIndex == 2,
            "marker snap uses explicit source, earlier-time ties and supplied-order duplicate ties");
        Check(!markerNav.TryNearestMarker(0, 1, .95, .1, 0, 5, out position, out markerIndex)
            && double.IsNaN(position) && markerIndex == -1
            && !markerNav.TryNearestMarker(0, 2, 3.95, 1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 1, .55, .1, .51, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 2, .2, .1, 0, 5, out position, out markerIndex)
            && markerNav.TryNearestMarker(0, 2, 4.4, .2, 0, 5, out position, out markerIndex)
            && position == 4.5 && markerIndex == 4,
            "marker snap excludes suppressed seams, paths across gaps, clipping and hidden sources");
        Check(!markerNav.TryNearestMarker(-1, 1, .5, .1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(1, 1, .5, .1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 0, .5, .1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 4, .5, .1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 1, double.NaN, .1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 1, .5, -1, 0, 5, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 1, .5, .1, 1, 0, out position, out markerIndex)
            && !markerNav.TryNearestMarker(0, 1, .5, double.PositiveInfinity, 0, 5, out position, out markerIndex),
            "invalid marker lane, source, target, radius or bounds fail closed");
        var laneMarkers = new NativeProtocolGuides(twoLane, new[] {
            new NativeProtocolGuide(e, marker, 0, 1, 1, "left"),
            new NativeProtocolGuide(NativeProtocolSource.Decoder, marker, 1, 1, 1, "right") });
        Check(laneMarkers.TryNearestMarker(1, 3, 1.1, .2, 0, 10, out position, out markerIndex)
            && position == 1 && markerIndex == 1
            && !laneMarkers.TryNearestMarker(1, 1, 1.1, .2, 0, 10, out position, out markerIndex),
            "marker snap cannot borrow an enabled source from a different lane");
        bool markerOracle = true; var markerRng = new Random(381);
        for (int trial = 0; trial < 1000; trial++)
        {
            const int points = 8; var tx = new double[points]; var ty = new double[points]; var seams = new bool[points];
            for (int j = 0; j < points; j++)
            {
                tx[j] = j; ty[j] = markerRng.Next(8) == 0 ? double.NaN : markerRng.Next(2);
                seams[j] = j > 0 && markerRng.Next(9) == 0;
            }
            int n = markerRng.Next(1, 50), sources = markerRng.Next(1, 4); var supplied = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                double point = markerRng.Next(0, 15) * .5;
                supplied[k] = new NativeProtocolGuide(k % 2 == 0 ? e : NativeProtocolSource.Decoder,
                    marker, 0, point, point, "m" + k.ToString());
            }
            double lo = markerRng.Next(0, 4) * .5, hi = 5.0 + markerRng.Next(0, 5) * .5;
            double target = lo + markerRng.NextDouble() * (hi - lo), radius = markerRng.NextDouble() * 2;
            bool expectedFound = false; int expectedIndex = -1; double expectedPosition = double.NaN, bestDistance = radius;
            for (int k = 0; k < n; k++)
            {
                double point = supplied[k].Start, distance = Math.Abs(point - target);
                double left = Math.Min(point, target), right = Math.Max(point, target);
                if ((sources & (int)supplied[k].Source) == 0 || point < lo || point > hi || distance > bestDistance
                    || !ProtocolOracle(tx, ty, seams, point, point, true)
                    || !ProtocolOracle(tx, ty, seams, left, right, left == right)) continue;
                if (expectedFound && distance == bestDistance && point >= expectedPosition) continue;
                expectedFound = true; bestDistance = distance; expectedPosition = point; expectedIndex = k;
            }
            var nav = new NativeProtocolGuides(ProtocolDocument(tx, ty, seams), supplied);
            bool found = nav.TryNearestMarker(0, sources, target, radius, lo, hi, out position, out markerIndex);
            markerOracle &= found == expectedFound && (found ? position == expectedPosition && markerIndex == expectedIndex
                : double.IsNaN(position) && markerIndex == -1);
        }
        Check(markerOracle, "1000 marker source/range/gap/seam cases match an independent linear coverage oracle");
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

    private static void BitInspectionTests()
    {
        var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder;
        var bit = NativeProtocolShape.Bit;
        var clean = ProtocolDocument(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 0.0, 1.0 }, new[] { false, false, false, false });
        var guides = new NativeProtocolGuides(clean, new[] {
            new NativeProtocolGuide(e, bit, 0, 0, 1, "left"),
            new NativeProtocolGuide(e, bit, 0, 1, 2, "right"),
            new NativeProtocolGuide(d, bit, 0, .25, .75, "overlap"),
            new NativeProtocolGuide(e, NativeProtocolShape.Frame, 0, 0, 3, "frame") });
        int index;
        Check(guides.HitBit(0, 1, .2, 0, 3, out index) == NativeProtocolHit.One && index == 0
            && guides.HitBit(0, 1, 1, 0, 3, out index) == NativeProtocolHit.One && index == 1
            && guides.HitBit(0, 1, 2, 0, 3, out index) == NativeProtocolHit.None && index == -1,
            "bit inspection uses only supplied half-open cells, including shared boundaries");
        Check(guides.HitBit(0, 3, .5, 0, 3, out index) == NativeProtocolHit.Ambiguous && index == -1
            && guides.HitBit(0, 2, .5, 0, 3, out index) == NativeProtocolHit.One && index == 2
            && guides.HitBit(0, 1, .5, 0, 3, out index) == NativeProtocolHit.One && index == 0,
            "overlap is explicitly ambiguous and source filtering can disambiguate it");
        Check(guides.HitBit(-1, 1, .5, 0, 3, out index) == NativeProtocolHit.None && index == -1
            && guides.HitBit(1, 1, .5, 0, 3, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 0, .5, 0, 3, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 4, .5, 0, 3, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 1, double.NaN, 0, 3, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 1, .5, .6, 2, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 1, 1.5, 0, 1, out index) == NativeProtocolHit.None
            && guides.HitBit(0, 1, .5, 1, 1, out index) == NativeProtocolHit.None,
            "bit hit refuses invalid lanes, masks, nonfinite coordinates and offscreen positions");
        var twoLanes = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("A", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("B", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 1.0, 0.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var laneGuides = new NativeProtocolGuides(twoLanes, new[] {
            new NativeProtocolGuide(e, bit, 0, 0, 1, "A"), new NativeProtocolGuide(e, bit, 1, 0, 1, "B") });
        Check(laneGuides.HitBit(1, 1, .5, 0, 1, out index) == NativeProtocolHit.One && index == 1,
            "overlapping bits on other lanes do not steal or make a hit ambiguous");
        var seam = ProtocolDocument(new[] { 0.0, 1.0, 2.0, 3.0, 4.0 }, new[] { 0.0, 1.0, 1.0, 0.0, 1.0 }, new[] { false, false, true, false, false });
        var seamGuides = new NativeProtocolGuides(seam, new[] {
            new NativeProtocolGuide(e, bit, 0, 2, 3, "after seam"),
            new NativeProtocolGuide(e, bit, 0, 1, 3, "crosses seam") });
        Check(seamGuides.KnownAt(0) && !seamGuides.KnownAt(1)
            && seamGuides.HitBit(0, 1, 2, 0, 4, out index) == NativeProtocolHit.None && index == -1
            && seamGuides.HitBit(0, 1, 2.5, 0, 4, out index) == NativeProtocolHit.One && index == 0,
            "hit at seam and gap-crossing bits are refused; a separate clean interval is inspectable");
        bool oracle = true; var rng = new Random(386);
        for (int trial = 0; trial < 200; trial++)
        {
            var items = new NativeProtocolGuide[rng.Next(1, 25)];
            for (int k = 0; k < items.Length; k++)
            {
                int start = rng.Next(0, 20), end = rng.Next(start + 1, 31);
                items[k] = new NativeProtocolGuide(rng.Next(2) == 0 ? e : d, bit, 0, start / 10.0, end / 10.0, "b" + k);
            }
            var snapshot = new NativeProtocolGuides(clean, items);
            for (int q = 0; q < 20; q++)
            {
                double time = rng.Next(0, 31) / 10.0; int mask = rng.Next(1, 4), count = 0, expected = -1;
                for (int k = 0; k < items.Length; k++)
                    if ((mask & (int)items[k].Source) != 0 && items[k].Start <= time && time < items[k].End) { count++; expected = k; }
                NativeProtocolHit actual = snapshot.HitBit(0, mask, time, 0, 3, out index);
                oracle &= count == 0 ? actual == NativeProtocolHit.None && index == -1
                    : count == 1 ? actual == NativeProtocolHit.One && index == expected
                    : actual == NativeProtocolHit.Ambiguous && index == -1;
            }
        }
        Check(oracle, "independent randomized bit-hit oracle verifies filters, overlap and half-open boundaries");
    }

    private static void BitNavigationTests()
    {
        var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder; var bit = NativeProtocolShape.Bit;
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("A", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("B", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 1.0, 0.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var items = new[] {
            new NativeProtocolGuide(e, bit, 1, 2, 3, "last"),
            new NativeProtocolGuide(d, bit, 0, 1, 2, "dec"),
            new NativeProtocolGuide(e, bit, 0, 1, 2, "enc"),
            new NativeProtocolGuide(e, bit, 0, 0, 1, "first"),
            new NativeProtocolGuide(e, bit, 0, 1, 1.5, "short"),
            new NativeProtocolGuide(e, bit, 0, 1, 1.5, "duplicate"),
            new NativeProtocolGuide(e, NativeProtocolShape.Marker, 0, 1, 1, "marker"),
            new NativeProtocolGuide(e, bit, 0, 4.5, 5.5, "outside") };
        var nav = new NativeProtocolGuides(doc, items); int index;
        int[] expected = { 3, 4, 5, 1, 2, 0 }; bool order = nav.KnownBitCount(3, 3) == expected.Length;
        for (int rank = 0; rank < expected.Length; rank++)
            order &= nav.TryBitIndex(3, 3, rank, out index) && index == expected[rank]
                && nav.BitRank(3, 3, index) == rank;
        Check(order && nav.BitRank(3, 3, 6) == -1 && nav.BitRank(3, 3, 7) == -1,
            "bit navigation orders known supplied spans by start/end/lane/input, excluding other shapes and unknowns");
        Check(nav.KnownBitCount(1, 3) == 5 && nav.KnownBitCount(2, 3) == 1
            && nav.KnownBitCount(3, 2) == 1 && nav.KnownBitCount(3, 1) == 5
            && nav.KnownBitCount(0, 3) == 0 && nav.KnownBitCount(4, 3) == 0
            && nav.KnownBitCount(3, 4) == 0 && nav.BitRank(1, 3, 1) == -1
            && nav.TryBitIndex(1, 3, 4, out index) && index == 0,
            "bit navigation applies source and visible-lane filters independently");
        Check(!nav.TryBitIndex(3, 3, -1, out index) && index == -1
            && !nav.TryBitIndex(3, 3, 6, out index) && index == -1
            && !nav.TryBitIndex(4, 3, 0, out index) && index == -1,
            "bit ranks never wrap or admit invalid filters");
        NativeViewport current = View(0, 3, -2, 3), focused;
        Check(nav.TryBitView(4, current, out focused) && Near(focused.XMin, -.25) && Near(focused.XMax, 2.75)
            && focused.YMin == -2 && focused.YMax == 3 && Near(focused.XSpan, current.XSpan),
            "bit focus recenters the explicit midpoint while retaining X scale and Y");
        Check(!nav.TryBitView(7, current, out focused) && focused.XMin == current.XMin && focused.XMax == current.XMax
            && !nav.TryBitView(6, current, out focused) && !nav.TryBitView(-1, current, out focused)
            && !nav.TryBitView(0, default(NativeViewport), out focused),
            "unknown spans, non-bit guides, invalid indices and invalid views are refused atomically");
        bool oracle = true; var rng = new Random(387);
        for (int trial = 0; trial < 180; trial++)
        {
            int n = rng.Next(1, 55); var input = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                int start = rng.Next(0, 40), end = rng.Next(start + 1, 51);
                input[k] = new NativeProtocolGuide(rng.Next(2) == 0 ? e : d, bit, rng.Next(2), start / 10.0, end / 10.0, "b" + k);
            }
            var snapshot = new NativeProtocolGuides(doc, input);
            foreach (int source in new[] { 1, 2, 3 }) foreach (int lanes in new[] { 1, 2, 3 })
            {
                var sorted = new System.Collections.Generic.List<int>();
                for (int k = 0; k < n; k++) if ((source & (int)input[k].Source) != 0 && (lanes & (1 << input[k].Lane)) != 0) sorted.Add(k);
                sorted.Sort(delegate(int a, int b) {
                    if (input[a].Start != input[b].Start) return input[a].Start < input[b].Start ? -1 : 1;
                    if (input[a].End != input[b].End) return input[a].End < input[b].End ? -1 : 1;
                    if (input[a].Lane != input[b].Lane) return input[a].Lane < input[b].Lane ? -1 : 1;
                    return a.CompareTo(b);
                });
                oracle &= snapshot.KnownBitCount(source, lanes) == sorted.Count;
                for (int r = 0; r < sorted.Count; r++)
                    oracle &= snapshot.TryBitIndex(source, lanes, r, out index) && index == sorted[r]
                        && snapshot.BitRank(source, lanes, sorted[r]) == r;
            }
        }
        Check(oracle, "independent randomized ordering covers 180 snapshots and all source/lane combinations");
    }

    private static void BitProjectionTests()
    {
        var bit = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, 1, 3, "bit");
        var frame = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, 0, 1, 3, "frame");
        NativeProtocolBitProjection p;
        Check(NativeProtocolBitProjection.TryCreate(bit, View(0, 4, -1, 1), out p)
            && p.StartFraction == .25 && p.EndFraction == .75 && p.HasStartBoundary && p.HasEndBoundary,
            "unclipped selected bit has its two original boundaries");
        Check(NativeProtocolBitProjection.TryCreate(bit, View(2, 4, -1, 1), out p)
            && p.StartFraction == 0 && p.EndFraction == .5 && !p.HasStartBoundary && p.HasEndBoundary
            && NativeProtocolBitProjection.TryCreate(bit, View(0, 2, -1, 1), out p)
            && p.StartFraction == .5 && p.EndFraction == 1 && p.HasStartBoundary && !p.HasEndBoundary,
            "left and right viewport clips do not become invented endpoint caps");
        Check(NativeProtocolBitProjection.TryCreate(bit, View(1.25, 2.75, -1, 1), out p)
            && p.StartFraction == 0 && p.EndFraction == 1 && !p.HasStartBoundary && !p.HasEndBoundary
            && NativeProtocolBitProjection.TryCreate(bit, View(1, 3, -1, 1), out p)
            && p.HasStartBoundary && p.HasEndBoundary,
            "both-clipped and exact-border spans retain distinct boundary provenance");
        Check(!NativeProtocolBitProjection.TryCreate(bit, View(3, 4, -1, 1), out p)
            && !NativeProtocolBitProjection.TryCreate(bit, View(0, 1, -1, 1), out p)
            && !NativeProtocolBitProjection.TryCreate(null, View(0, 4, -1, 1), out p)
            && !NativeProtocolBitProjection.TryCreate(frame, View(0, 4, -1, 1), out p)
            && !NativeProtocolBitProjection.TryCreate(bit, default(NativeViewport), out p),
            "touching, offscreen, non-bit and invalid spans produce no highlight");
        var tiny = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, 1, 1 + 1e-9, "tiny");
        Check(!NativeProtocolBitProjection.TryCreate(tiny, View(-1e9, 1e9, -1, 1), out p),
            "bit projection refuses endpoints collapsed by floating-point precision");
        bool oracle = true; var rng = new Random(388);
        for (int i = 0; i < 5000; i++)
        {
            double start = rng.Next(0, 100) / 10.0, end = start + rng.Next(1, 80) / 10.0;
            double v0 = rng.Next(0, 100) / 10.0, v1 = v0 + rng.Next(1, 80) / 10.0;
            var g = new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Bit, 0, start, end, "x");
            bool expected = end > v0 && start < v1;
            bool actual = NativeProtocolBitProjection.TryCreate(g, View(v0, v1, -1, 1), out p);
            oracle &= actual == expected;
            if (actual) oracle &= Near(p.StartFraction, (Math.Max(start, v0) - v0) / (v1 - v0))
                && Near(p.EndFraction, (Math.Min(end, v1) - v0) / (v1 - v0))
                && p.HasStartBoundary == (start >= v0) && p.HasEndBoundary == (end <= v1);
        }
        Check(oracle, "5000 independent viewport intersections preserve real endpoint flags");
    }
    private static void BitFitTests()
    {
        var e = NativeProtocolSource.Encoder; var b = NativeProtocolShape.Bit;
        var clean = ProtocolDocument(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 0.0, 1.0 }, new[] { false, false, false, false });
        var nav = new NativeProtocolGuides(clean, new[] {
            new NativeProtocolGuide(e, b, 0, .5, .7, "bit"),
            new NativeProtocolGuide(e, b, 0, 0, .1, "edge"),
            new NativeProtocolGuide(e, b, 0, 1, 1.0000000001, "tiny"),
            new NativeProtocolGuide(e, NativeProtocolShape.Frame, 0, .5, .7, "frame") });
        NativeViewport start = View(0, 3, -2, 3), result;
        Check(nav.TryBitFit(0, start, out result) && Near(result.XMin, .476) && Near(result.XMax, .724)
            && result.YMin == -2 && result.YMax == 3, "bit fit uses only explicit endpoints, 12 percent context and preserves Y");
        Check(nav.TryBitFit(1, start, out result) && result.XMin == 0 && result.XMax >= .1
            && Near(result.XSpan, .124), "bit fit clips context at original data fit without clipping the bit");
        Check(nav.TryBitFit(2, start, out result) && result.XMin <= 1 && result.XMax >= 1.0000000001
            && Near(result.XSpan, .0003), "bit fit honors the fit-relative minimum zoom for a tiny cell");
        Check(!nav.TryBitFit(3, start, out result) && result.XMin == start.XMin && result.XMax == start.XMax
            && !nav.TryBitFit(-1, start, out result) && !nav.TryBitFit(4, start, out result)
            && !nav.TryBitFit(0, default(NativeViewport), out result),
            "bit fit refuses non-bit shapes, invalid indices and invalid current view atomically");
        var seam = ProtocolDocument(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 0.0, 1.0 }, new[] { false, false, true, false });
        var unknown = new NativeProtocolGuides(seam, new[] { new NativeProtocolGuide(e, b, 0, .5, 2.5, "cross seam") });
        Check(!unknown.TryBitFit(0, start, out result) && result.XMin == start.XMin && result.XMax == start.XMax,
            "bit fit never promotes a seam-crossing suppressed bit into known metadata");
        var rng = new Random(391); bool correct = true;
        for (int i = 0; i < 2000; i++)
        {
            double a = rng.Next(0, 2900) / 1000.0, z = a + rng.Next(1, (int)((3.0 - a) * 1000.0)) / 1000.0;
            var item = new NativeProtocolGuide(e, b, 0, a, z, "b");
            var snapshot = new NativeProtocolGuides(clean, new[] { item });
            if (!snapshot.TryBitFit(0, start, out result)) { correct = false; continue; }
            double wanted = Math.Min(3.0, Math.Max((z - a) * 1.24, .0003));
            double wantedMin = Math.Max(0.0, Math.Min(3.0 - wanted, (a + z) * .5 - wanted * .5));
            correct &= Near(result.XMin, wantedMin) && Near(result.XSpan, wanted) && result.XMin <= a && result.XMax >= z
                && result.YMin == start.YMin && result.YMax == start.YMax;
        }
        Check(correct, "2000 independently checked bit fits retain explicit endpoints and bounded context");
    }
    private static void FrameNavigationTests()
    {
        var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder; var shape = NativeProtocolShape.Frame;
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("A", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("B", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 1.0, 0.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var items = new[] {
            new NativeProtocolGuide(e, shape, 1, 2, 3, "last", 2),
            new NativeProtocolGuide(d, shape, 0, 1, 2, "decoder"),
            new NativeProtocolGuide(e, shape, 0, 1, 2, "encoder", 4),
            new NativeProtocolGuide(e, shape, 0, 0, 1, "first", 4),
            new NativeProtocolGuide(e, shape, 0, 1, 1.5, "short", 0),
            new NativeProtocolGuide(e, shape, 0, 1, 1.5, "duplicate", 0),
            new NativeProtocolGuide(e, NativeProtocolShape.Bit, 0, 1, 2, "not frame", 4),
            new NativeProtocolGuide(e, shape, 0, 4.5, 5.5, "unknown", 4) };
        var nav = new NativeProtocolGuides(doc, items); int index;
        int[] expected = { 3, 4, 5, 1, 2, 0 }; bool ordered = nav.KnownFrameCount(3, 3) == expected.Length;
        for (int rank = 0; rank < expected.Length; rank++)
            ordered &= nav.TryFrameIndex(3, 3, rank, out index) && index == expected[rank] && nav.FrameRank(3, 3, index) == rank;
        Check(ordered && nav.FrameRank(3, 3, 6) == -1 && nav.FrameRank(3, 3, 7) == -1,
            "frames enumerate supplied known shapes by start/end/lane/input without inventing group membership");
        Check(nav.KnownFrameCount(1, 3) == 5 && nav.KnownFrameCount(2, 3) == 1
            && nav.KnownFrameCount(3, 2) == 1 && nav.KnownFrameCount(0, 3) == 0 && nav.KnownFrameCount(4, 3) == 0
            && !nav.TryFrameIndex(3, 3, -1, out index) && !nav.TryFrameIndex(3, 3, 6, out index),
            "frame list respects source and lane masks and never wraps");
        NativeViewport start = View(0, 3, -2, 3), result;
        Check(nav.TryFrameView(4, start, out result) && Near(result.XMin, .94) && Near(result.XMax, 1.56)
            && result.YMin == -2 && result.YMax == 3, "frame focus fits supplied boundaries with 12 percent context and preserves Y");
        Check(!nav.TryFrameView(6, start, out result) && result.XMin == start.XMin && result.XMax == start.XMax
            && !nav.TryFrameView(7, start, out result) && !nav.TryFrameView(-1, start, out result),
            "frame focus refuses non-frame and unknown intervals atomically");
        bool oracle = true; var rng = new Random(392);
        for (int trial = 0; trial < 180; trial++)
        {
            int n = rng.Next(1, 55); var supplied = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                int begin = rng.Next(0, 40), end = rng.Next(begin + 1, 51);
                supplied[k] = new NativeProtocolGuide(rng.Next(2) == 0 ? e : d, shape, rng.Next(2), begin / 10.0, end / 10.0, "f" + k);
            }
            var snapshot = new NativeProtocolGuides(doc, supplied);
            foreach (int sources in new[] { 1, 2, 3 }) foreach (int lanes in new[] { 1, 2, 3 })
            {
                var sorted = new System.Collections.Generic.List<int>();
                for (int k = 0; k < n; k++) if ((sources & (int)supplied[k].Source) != 0 && (lanes & (1 << supplied[k].Lane)) != 0) sorted.Add(k);
                sorted.Sort(delegate(int a, int b) {
                    if (supplied[a].Start != supplied[b].Start) return supplied[a].Start < supplied[b].Start ? -1 : 1;
                    if (supplied[a].End != supplied[b].End) return supplied[a].End < supplied[b].End ? -1 : 1;
                    if (supplied[a].Lane != supplied[b].Lane) return supplied[a].Lane < supplied[b].Lane ? -1 : 1;
                    return a.CompareTo(b);
                });
                oracle &= snapshot.KnownFrameCount(sources, lanes) == sorted.Count;
                for (int r = 0; r < sorted.Count; r++)
                    oracle &= snapshot.TryFrameIndex(sources, lanes, r, out index) && index == sorted[r]
                        && snapshot.FrameRank(sources, lanes, sorted[r]) == r;
            }
        }
        Check(oracle, "180 random frame snapshots match independent chronological source/lane oracle");
    }
    private static void MarkerProjectionTests()
    {
        var e = NativeProtocolSource.Encoder;
        var marker = new NativeProtocolGuide(e, NativeProtocolShape.Marker, 0, 1, 1, "m");
        var frame = new NativeProtocolGuide(e, NativeProtocolShape.Frame, 0, 1, 2, "f");
        double fraction;
        Check(NativeProtocolMarkerProjection.TryCreate(marker, View(0, 4, -1, 1), out fraction) && fraction == .25
            && NativeProtocolMarkerProjection.TryCreate(marker, View(1, 3, -1, 1), out fraction) && fraction == 0
            && NativeProtocolMarkerProjection.TryCreate(marker, View(0, 1, -1, 1), out fraction) && fraction == 1,
            "marker projection uses the actual time including exact viewport edges");
        Check(!NativeProtocolMarkerProjection.TryCreate(marker, View(1.1, 3, -1, 1), out fraction) && double.IsNaN(fraction)
            && !NativeProtocolMarkerProjection.TryCreate(frame, View(0, 4, -1, 1), out fraction)
            && !NativeProtocolMarkerProjection.TryCreate(null, View(0, 4, -1, 1), out fraction)
            && !NativeProtocolMarkerProjection.TryCreate(marker, default(NativeViewport), out fraction),
            "offscreen, non-marker and invalid items cannot fabricate a visible focus");
        bool oracle = true; var rng = new Random(393);
        for (int i = 0; i < 5000; i++)
        {
            double x = rng.Next(0, 1000) / 100.0, a = rng.Next(0, 1000) / 100.0, b = a + rng.Next(1, 300) / 100.0;
            var item = new NativeProtocolGuide(e, NativeProtocolShape.Marker, 0, x, x, "m");
            bool actual = NativeProtocolMarkerProjection.TryCreate(item, View(a, b, -1, 1), out fraction);
            bool expected = a <= x && x <= b;
            oracle &= actual == expected && (actual ? Near(fraction, (x - a) / (b - a)) : double.IsNaN(fraction));
        }
        Check(oracle, "5000 independent marker projections retain true time and offscreen refusal");
    }
    private static void FrameProjectionTests()
    {
        var frame = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, 0, 1, 3, "frame");
        var bit = new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0, 1, 3, "bit");
        NativeProtocolFrameProjection p;
        Check(NativeProtocolFrameProjection.TryCreate(frame, View(0, 4, -1, 1), out p)
            && p.StartFraction == .25 && p.EndFraction == .75 && p.HasStartBoundary && p.HasEndBoundary,
            "frame projection preserves both explicit boundaries when fully visible");
        Check(NativeProtocolFrameProjection.TryCreate(frame, View(2, 4, -1, 1), out p)
            && p.StartFraction == 0 && p.EndFraction == .5 && !p.HasStartBoundary && p.HasEndBoundary
            && NativeProtocolFrameProjection.TryCreate(frame, View(0, 2, -1, 1), out p)
            && p.StartFraction == .5 && p.EndFraction == 1 && p.HasStartBoundary && !p.HasEndBoundary,
            "frame projection marks viewport cuts as clipping rather than protocol endpoints");
        Check(NativeProtocolFrameProjection.TryCreate(frame, View(1.5, 2.5, -1, 1), out p)
            && !p.HasStartBoundary && !p.HasEndBoundary && p.StartFraction == 0 && p.EndFraction == 1
            && !NativeProtocolFrameProjection.TryCreate(frame, View(3, 4, -1, 1), out p)
            && !NativeProtocolFrameProjection.TryCreate(bit, View(0, 4, -1, 1), out p)
            && !NativeProtocolFrameProjection.TryCreate(null, View(0, 4, -1, 1), out p)
            && !NativeProtocolFrameProjection.TryCreate(frame, default(NativeViewport), out p),
            "frame projection refuses offscreen, wrong shape and invalid inputs without inventing caps");
        var rng = new Random(396); bool oracle = true;
        for (int i = 0; i < 5000; i++)
        {
            double start = rng.Next(0, 990) / 100.0, end = start + rng.Next(1, 500) / 100.0;
            double left = rng.Next(0, 990) / 100.0, right = left + rng.Next(1, 500) / 100.0;
            var item = new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Frame, 0, start, end, "f");
            bool got = NativeProtocolFrameProjection.TryCreate(item, View(left, right, -1, 1), out p);
            bool intersects = start < right && left < end;
            oracle &= got == intersects;
            if (got) oracle &= Near(p.StartFraction, (Math.Max(start, left) - left) / (right - left))
                && Near(p.EndFraction, (Math.Min(end, right) - left) / (right - left))
                && p.HasStartBoundary == (start >= left) && p.HasEndBoundary == (end <= right);
        }
        Check(oracle, "5000 independent frame intersections preserve explicit endpoint flags");
    }
    private static void FrameHitTests()
    {
        var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder; var f = NativeProtocolShape.Frame;
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("A", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("B", new NativeTrace(new[] { 0.0, 5.0 }, new[] { 1.0, 0.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var guides = new NativeProtocolGuides(doc, new[] {
            new NativeProtocolGuide(e, f, 0, 0, 1, "a"),
            new NativeProtocolGuide(e, f, 0, 1, 2, "b"),
            new NativeProtocolGuide(d, f, 0, .5, 1.5, "overlap"),
            new NativeProtocolGuide(d, f, 1, .5, 1.5, "other lane"),
            new NativeProtocolGuide(e, NativeProtocolShape.Bit, 0, .5, 1, "bit"),
            new NativeProtocolGuide(e, f, 0, 4.5, 5.5, "unknown") });
        int index;
        Check(guides.HitFrame(0, 1, .5, 0, 5, out index) == NativeProtocolHit.One && index == 0
            && guides.HitFrame(0, 1, 1, 0, 5, out index) == NativeProtocolHit.One && index == 1
            && guides.HitFrame(0, 1, 2, 0, 5, out index) == NativeProtocolHit.None && index == -1,
            "frame hit uses explicit half-open endpoints without inferring membership");
        Check(guides.HitFrame(0, 3, .75, 0, 5, out index) == NativeProtocolHit.Ambiguous && index == -1
            && guides.HitFrame(0, 2, .75, 0, 5, out index) == NativeProtocolHit.One && index == 2
            && guides.HitFrame(1, 3, .75, 0, 5, out index) == NativeProtocolHit.One && index == 3,
            "frame hit refuses overlap and respects source and lane filters");
        Check(guides.HitFrame(0, 1, 4.75, 0, 5, out index) == NativeProtocolHit.None
            && guides.HitFrame(0, 0, .75, 0, 5, out index) == NativeProtocolHit.None
            && guides.HitFrame(0, 3, .75, 1, 5, out index) == NativeProtocolHit.None
            && guides.HitFrame(-1, 3, .75, 0, 5, out index) == NativeProtocolHit.None
            && guides.HitFrame(0, 3, double.NaN, 0, 5, out index) == NativeProtocolHit.None,
            "unknown frame, invalid filters, outside view and nonfinite hits are refused");
        var seam = ProtocolDocument(new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { 0.0, 1.0, 0.0, 1.0 }, new[] { false, false, true, false });
        var broken = new NativeProtocolGuides(seam, new[] { new NativeProtocolGuide(e, f, 0, 0, 1, "prior"),
            new NativeProtocolGuide(e, f, 0, 1, 1.5, "seam"), new NativeProtocolGuide(e, f, 0, 2, 2.5, "after seam") });
        Check(broken.HitFrame(0, 1, .5, 0, 3, out index) == NativeProtocolHit.One && index == 0
            && broken.HitFrame(0, 1, 2.2, 0, 3, out index) == NativeProtocolHit.One && index == 2
            && broken.HitFrame(0, 1, 2, 0, 3, out index) == NativeProtocolHit.None && index == -1,
            "a hit exactly on a seam is rejected even at the start of a locally known frame");
        var rng = new Random(397); bool oracle = true;
        for (int trial = 0; trial < 150; trial++)
        {
            int n = rng.Next(1, 45); var supplied = new NativeProtocolGuide[n];
            for (int k = 0; k < n; k++)
            {
                int start = rng.Next(0, 45), end = rng.Next(start + 1, 51);
                supplied[k] = new NativeProtocolGuide(rng.Next(2) == 0 ? e : d, f, rng.Next(2), start / 10.0, end / 10.0, "f" + k);
            }
            var snapshot = new NativeProtocolGuides(doc, supplied);
            for (int q = 0; q < 25; q++)
            {
                int lane = rng.Next(2), mask = rng.Next(1, 4), found = -1, matches = 0;
                double t = rng.Next(0, 51) / 10.0;
                for (int k = 0; k < n; k++) if (supplied[k].Lane == lane && ((int)supplied[k].Source & mask) != 0
                    && supplied[k].Start <= t && t < supplied[k].End) { matches++; found = k; }
                NativeProtocolHit actual = snapshot.HitFrame(lane, mask, t, 0, 5, out index);
                NativeProtocolHit expected = matches == 0 ? NativeProtocolHit.None : matches == 1 ? NativeProtocolHit.One : NativeProtocolHit.Ambiguous;
                oracle &= actual == expected && index == (matches == 1 ? found : -1);
            }
        }
        Check(oracle, "3750 frame hit queries match independent interval, source and ambiguity oracle");
    }
    private static void FrameGroupMemberTests()
    {
        var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder;
        var f = NativeProtocolShape.Frame; var b = NativeProtocolShape.Bit; var m = NativeProtocolShape.Marker;
        double[] x = { 0, 1, 2, 3, 4, 5 }, y = { 0, 1, 1, double.NaN, 0, 1 };
        bool[] breaks = { false, false, true, false, false, false };
        var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
            new NativeChartSeries("A", new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep)),
            new NativeChartSeries("B", new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        var items = new[] {
            new NativeProtocolGuide(e, f, 0, 0, .8, "frame", 5),
            new NativeProtocolGuide(d, b, 0, 0, .5, "other source", 5),
            new NativeProtocolGuide(e, b, 1, 0, .5, "other lane", 5),
            new NativeProtocolGuide(e, b, 0, 0, .5, "other group", 6),
            new NativeProtocolGuide(e, b, 0, 1, 2, "seam", 5),
            new NativeProtocolGuide(e, b, 0, 4.5, 5, "after gap", 5),
            new NativeProtocolGuide(e, m, 0, 4.5, 4.5, "after marker", 5),
            new NativeProtocolGuide(e, f, 0, 0, .8, "no group", 0),
            new NativeProtocolGuide(e, f, 0, 1, 2, "unknown", 5),
            new NativeProtocolGuide(e, m, 0, .5, .5, "wrong group", 0) };
        var nav = new NativeProtocolGuides(doc, items); int index;
        Check(nav.TryFirstFrameGroupMember(0, b, out index) && index == 5
            && nav.TryFirstFrameGroupMember(0, m, out index) && index == 6,
            "group link matches explicit ID plus exact source/lane, excludes seam and can point outside the frame");
        Check(!nav.TryFirstFrameGroupMember(7, b, out index) && index == -1
            && !nav.TryFirstFrameGroupMember(8, b, out index) && index == -1
            && !nav.TryFirstFrameGroupMember(5, b, out index) && index == -1
            && !nav.TryFirstFrameGroupMember(0, f, out index) && index == -1
            && !nav.TryFirstFrameGroupMember(-1, b, out index) && index == -1
            && !nav.TryFirstFrameGroupMember(items.Length, m, out index) && index == -1,
            "group link refuses unspecified IDs, suppressed frames, nonframes, invalid shapes and invalid indices");
        var rng = new Random(403); bool correct = true; int queries = 0;
        for (int trial = 0; trial < 120; trial++)
        {
            var random = new NativeProtocolGuide[48];
            for (int i = 0; i < random.Length; i++)
            {
                NativeProtocolShape shape = (NativeProtocolShape)rng.Next(4);
                double start = rng.Next(20) * .25, finish = shape == m ? start : start + rng.Next(1, 21 - (int)(start * 4)) * .25;
                random[i] = new NativeProtocolGuide(rng.Next(2) == 0 ? e : d, shape, rng.Next(2), start, finish, "g" + i, rng.Next(4));
            }
            var snapshot = new NativeProtocolGuides(doc, random);
            for (int frameIndex = 0; frameIndex < random.Length; frameIndex++) foreach (NativeProtocolShape target in new[] { b, m })
            {
                NativeProtocolGuide frame = random[frameIndex]; int expected = -1;
                bool frameKnown = ProtocolOracle(x, y, breaks, frame.Start, frame.End, frame.Shape == m);
                if (frame.Shape == f && frame.GroupId > 0 && frameKnown)
                    for (int j = 0; j < random.Length; j++)
                    {
                        NativeProtocolGuide item = random[j];
                        if (item.Shape != target || item.GroupId != frame.GroupId || item.Source != frame.Source || item.Lane != frame.Lane
                            || !ProtocolOracle(x, y, breaks, item.Start, item.End, target == m)) continue;
                        if (expected < 0 || item.Start < random[expected].Start
                            || (item.Start == random[expected].Start && target == b && item.End < random[expected].End)
                            || (item.Start == random[expected].Start && (target == m || item.End == random[expected].End) && j < expected)) expected = j;
                    }
                bool found = snapshot.TryFirstFrameGroupMember(frameIndex, target, out index);
                correct &= found == (expected >= 0) && index == expected; queries++;
            }
        }
        Check(correct && queries == 11520, "11520 random group links match an independent local coverage, identity and ordering oracle");
    }

}
