// Test actual pure native-chart source; no WPF, GPU, SciChart or hardware.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static int _passed, _failed;

    private static void Check(bool ok, string name)
    {
        if (ok) _passed++;
        else { _failed++; Console.WriteLine("FAIL: " + name); }
    }

    private static bool Near(double a, double b) { return Math.Abs(a - b) <= 1e-9; }
    private static NativeViewport View(double x0, double x1, double y0, double y1)
    {
        NativeViewport v;
        if (!NativeViewport.TryCreate(x0, x1, y0, y1, out v)) throw new Exception("bad test viewport");
        return v;
    }

    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void InputTests()
    {
        double[] x = { 0, 1, 2 }; double[] y = { 0, 1, 0 }; bool[] breaks = { false, false, true };
        var trace = new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
        x[1] = 9; y[1] = 9; breaks[2] = false;
        Check(trace.XAt(1) == 1 && trace.YAt(1) == 1 && trace.BreakBefore(2), "trace owns immutable copies");
        Check(Throws(delegate { new NativeTrace(null, y, null, NativeTraceMode.Analog); }), "null x refused");
        Check(Throws(delegate { new NativeTrace(new double[2], new double[1], null, NativeTraceMode.Analog); }), "length mismatch refused");
        Check(Throws(delegate { new NativeTrace(new double[1], new double[1], null, NativeTraceMode.Analog); }), "single point refused");
        var tooManyX = new double[8193]; var tooManyY = new double[8193];
        for (int i = 0; i < tooManyX.Length; i++) tooManyX[i] = i / 8192.0;
        Check(Throws(delegate { new NativeTrace(tooManyX, tooManyY, null, NativeTraceMode.Analog); }),
            "small trace cap rejects otherwise-valid samples");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, new bool[1], NativeTraceMode.Analog); }), "break length refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 0.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog); }), "duplicate x refused");
        Check(Throws(delegate { new NativeTrace(new[] { 1.0, 0.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog); }), "descending x refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, double.NaN }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog); }), "nonfinite x refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1000000001.0 }, null, NativeTraceMode.Analog); }), "extreme y refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 0.5 }, null, NativeTraceMode.DigitalStep); }), "digital nonbinary refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, (NativeTraceMode)99); }), "unknown mode refused");
        Check(Throws(delegate { new NativeTrace(new[] { 0.0, 1e-10 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog); }), "unusable span refused");
        NativeViewport invalid;
        Check(!NativeViewport.TryCreate(0, 0, -1, 1, out invalid) && !invalid.IsValid, "zero span refused");
        Check(!NativeViewport.TryCreate(double.NaN, 1, -1, 1, out invalid), "NaN viewport refused");
        Check(!NativeViewport.TryCreate(0, 1, -1, double.PositiveInfinity, out invalid), "infinite viewport refused");
        Check(!default(NativeViewport).IsValid, "default viewport is not valid");
    }

    private static void ProjectionTests()
    {
        NativeViewport v = View(0, 5, -1, 5);
        var trace = new NativeTrace(new[] { 0.0, 1, 2, 3, 4, 5 },
            new[] { 0.0, 1, double.NaN, 3, 4, 5 }, new[] { false, false, false, false, false, true }, NativeTraceMode.Analog);
        List<NativeSegment> a = NativeProjection.Build(trace, v);
        Check(a.Count == 2 && Near(a[0].X0, 0) && Near(a[0].X1, .2)
            && Near(a[1].X0, .6) && Near(a[1].X1, .8), "NaN and explicit break split, no bridge");
        var inf = new NativeTrace(new[] { 0.0, 1, 2 }, new[] { 0.0, double.PositiveInfinity, 0 }, null, NativeTraceMode.Analog);
        Check(NativeProjection.Build(inf, View(0, 2, -1, 1)).Count == 0, "infinity is a gap, not zero");
        var peak = new NativeTrace(new[] { 0.0, 1, 2 }, new[] { 0.0, 1, 0 }, null, NativeTraceMode.Analog);
        a = NativeProjection.Build(peak, View(0, 2, -1, 1));
        Check(a.Count == 2 && Near(a[0].X1, .5) && Near(a[0].Y1, 1) && Near(a[1].Y0, 1), "single-sample peak retained");
        var step = new NativeTrace(new[] { 0.0, .5, .75, 1.0 }, new[] { 0.0, 1, 0, 0 }, null, NativeTraceMode.DigitalStep);
        a = NativeProjection.Build(step, View(0, 1, 0, 1));
        Check(a.Count == 5, "digital uses horizontal plateaus and vertical transitions");
        Check(a.Count == 5 && Near(a[0].X0, 0) && Near(a[0].X1, .5) && Near(a[0].Y0, 0) && Near(a[0].Y1, 0)
            && Near(a[1].X0, .5) && Near(a[1].X1, .5) && Near(a[1].Y0, 0) && Near(a[1].Y1, 1), "first digital edge at actual sample time");
        Check(a.TrueForAll(s => Near(s.X0, s.X1) || Near(s.Y0, s.Y1)), "no diagonal digital edge");
        var clipped = new NativeTrace(new[] { -1.0, 2.0 }, new[] { .5, .5 }, null, NativeTraceMode.Analog);
        a = NativeProjection.Build(clipped, View(0, 1, 0, 1));
        Check(a.Count == 1 && Near(a[0].X0, 0) && Near(a[0].X1, 1) && Near(a[0].Y0, .5), "crossing line clipped at both sides");
        var outside = new NativeTrace(new[] { -1.0, 2.0 }, new[] { 2.0, 2.0 }, null, NativeTraceMode.Analog);
        Check(NativeProjection.Build(outside, View(0, 1, 0, 1)).Count == 0, "outside parallel line omitted");
        Check(Throws(delegate { NativeProjection.Build(null, View(0, 1, 0, 1)); }), "null trace refused");
        Check(Throws(delegate { NativeProjection.Build(peak, default(NativeViewport)); }), "invalid view refused");
        var extreme = new NativeTrace(new[] { -1000000000.0, 1000000000.0 }, new[] { -1000000000.0, 1000000000.0 }, null, NativeTraceMode.Analog);
        Check(Throws(delegate { NativeProjection.Build(extreme, View(0, 1e-9, 0, 1e-9)); }),
            "unsafe extreme crossing is refused rather than collapsed by rounding");
        var farOutside = new NativeTrace(new[] { -1000000000.0, -1.0 }, new[] { .5, .5 }, null, NativeTraceMode.Analog);
        Check(NativeProjection.Build(farOutside, View(0, 1e-9, 0, 1)).Count == 0,
            "far-off segment on one side is safely omitted");
    }

    private static void NavigationTests()
    {
        NativeViewport fit = View(0, 10, -1, 1), zoom;
        Check(NativeNavigation.TryZoomX(fit, 0, 10, .25, .5, out zoom)
            && Near(zoom.XMin, 1.25) && Near(zoom.XMax, 6.25), "zoom anchored at pointer");
        NativeViewport pan;
        Check(NativeNavigation.TryPanX(zoom, 0, 10, 100, out pan)
            && Near(pan.XMin, 25) && Near(pan.XMax, 30), "pan clamps right at extended limit and keeps span");
        Check(NativeNavigation.TryPanX(zoom, 0, 10, -100, out pan)
            && Near(pan.XMin, -20) && Near(pan.XMax, -15), "pan clamps left at extended limit and keeps span");
        Check(NativeNavigation.TryZoomX(zoom, 0, 10, .5, 1000, out pan)
            && Near(pan.XMin, -20) && Near(pan.XMax, 30), "zoom out clamps to extended limit");
        Check(!NativeNavigation.TryZoomX(fit, 0, 10, double.NaN, .5, out pan), "invalid anchor refused");
        Check(!NativeNavigation.TryZoomX(fit, 0, 10, .5, -1, out pan), "negative factor refused");
        Check(!NativeNavigation.TryPanX(fit, 0, 10, double.NaN, out pan), "invalid pan refused");
        Check(!NativeNavigation.TryPanX(View(-100, -99, -1, 1), 0, 10, 1, out pan), "view beyond extended bounds refused");
        Check(!NativeNavigation.TryZoomX(fit, double.NaN, 10, .5, .5, out pan), "invalid X zoom fit refused");
        Check(!NativeNavigation.TryPanX(fit, 10, 0, 1, out pan), "inverted X pan fit refused");
        var current = fit;
        bool bounded = true;
        for (int i = 0; i < 100; i++)
        {
            NativeViewport next;
            if (!NativeNavigation.TryZoomX(current, 0, 10, .5, .5, out next)) { bounded = false; break; }
            current = next;
            bounded &= current.IsValid && current.XMin >= -20 && current.XMax <= 30 && current.XSpan >= .001 - 1e-12;
        }
        Check(bounded, "repeated zoom stays within finite minimum span");
        var random = new Random(331);
        current = View(0, 1, -1, 1);
        int bad = 0;
        for (int i = 0; i < 10000; i++)
        {
            NativeViewport next;
            bool ok = (i % 2 == 0)
                ? NativeNavigation.TryZoomX(current, 0, 1, random.NextDouble(), random.Next(2) == 0 ? .8 : 1.25, out next)
                : NativeNavigation.TryPanX(current, 0, 1, (random.NextDouble() - .5) * current.XSpan * 4, out next);
            if (!ok || !next.IsValid || next.XMin < -2 || next.XMax > 3 || next.XSpan > 5 + 1e-12) { bad++; break; }
            current = next;
        }
        Check(bad == 0, "10000 mixed zoom/pan operations remain finite and bounded");
    }

    private static int Outcode(double x, double y)
    {
        int code = 0;
        if (x < 0) code |= 1; else if (x > 1) code |= 2;
        if (y < 0) code |= 4; else if (y > 1) code |= 8;
        return code;
    }

    // Independent Cohen-Sutherland oracle; production uses Liang-Barsky.
    private static bool Oracle(ref double x0, ref double y0, ref double x1, ref double y1)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            int a = Outcode(x0, y0), b = Outcode(x1, y1);
            if ((a | b) == 0) return true;
            if ((a & b) != 0) return false;
            int c = a != 0 ? a : b;
            double x, y;
            if ((c & 8) != 0) { x = x0 + (x1 - x0) * (1 - y0) / (y1 - y0); y = 1; }
            else if ((c & 4) != 0) { x = x0 + (x1 - x0) * (0 - y0) / (y1 - y0); y = 0; }
            else if ((c & 2) != 0) { y = y0 + (y1 - y0) * (1 - x0) / (x1 - x0); x = 1; }
            else { y = y0 + (y1 - y0) * (0 - x0) / (x1 - x0); x = 0; }
            if (c == a) { x0 = x; y0 = y; } else { x1 = x; y1 = y; }
        }
        throw new Exception("Oracle iteration guard");
    }

    private static void RandomOracleTests()
    {
        var rng = new Random(20261030);
        NativeViewport view = View(0, 1, 0, 1);
        int mismatches = 0, visible = 0;
        for (int i = 0; i < 10000; i++)
        {
            double x0 = rng.NextDouble() * 8 - 4, x1 = rng.NextDouble() * 8 - 4;
            if (x1 < x0) { double tmp = x0; x0 = x1; x1 = tmp; }
            if (x1 - x0 < 1e-8) x1 = x0 + 1e-8;
            double y0 = rng.NextDouble() * 8 - 4, y1 = rng.NextDouble() * 8 - 4;
            var trace = new NativeTrace(new[] { x0, x1 }, new[] { y0, y1 }, null, NativeTraceMode.Analog);
            List<NativeSegment> got = NativeProjection.Build(trace, view);
            bool expected = Oracle(ref x0, ref y0, ref x1, ref y1);
            if (expected) visible++;
            if (got.Count != (expected ? 1 : 0) || (expected && (!Near(got[0].X0, x0)
                || !Near(got[0].Y0, y0) || !Near(got[0].X1, x1) || !Near(got[0].Y1, y1)))) mismatches++;
        }
        Check(mismatches == 0 && visible > 100, "10000 independent clipping cases; mismatches=" + mismatches);
        Console.WriteLine("Clip oracle: 10000 cases, " + visible + " visible, " + mismatches + " mismatches.");
    }

    private static void FixtureAndWorkbenchTests()
    {
        NativeTrace analog = ChartLabSamples.AnalogWithArtifacts(), digital = ChartLabSamples.DigitalWithGaps();
        NativeTrace cleanAnalog = ChartLabSamples.AnalogClean(), cleanDigital = ChartLabSamples.DigitalClean();
        bool cleanA = cleanAnalog.Count == 1025, cleanD = cleanDigital.Count == 17;
        for (int i = 0; i < cleanAnalog.Count; i++)
            cleanA &= NativeTrace.IsFinite(cleanAnalog.YAt(i)) && Math.Abs(cleanAnalog.YAt(i)) <= 0.65 + 1e-12
                && !cleanAnalog.BreakBefore(i);
        for (int i = 0; i < cleanDigital.Count; i++)
            cleanD &= (cleanDigital.YAt(i) == 0 || cleanDigital.YAt(i) == 1) && !cleanDigital.BreakBefore(i);
        Check(cleanA, "clean analog has no test peak, NaN or break");
        Check(cleanD, "clean digital has no missing samples or break");
        bool analogDiffOnlyAtArtifacts = true, digitalDiffOnlyAtArtifacts = true;
        for (int i = 0; i < cleanAnalog.Count; i++)
        {
            analogDiffOnlyAtArtifacts &= analog.XAt(i) == cleanAnalog.XAt(i);
            if (i != 274 && (i < 460 || i > 500)) analogDiffOnlyAtArtifacts &= analog.YAt(i) == cleanAnalog.YAt(i);
            if (i != 750) analogDiffOnlyAtArtifacts &= analog.BreakBefore(i) == cleanAnalog.BreakBefore(i);
        }
        for (int i = 0; i < cleanDigital.Count; i++)
        {
            digitalDiffOnlyAtArtifacts &= digital.XAt(i) == cleanDigital.XAt(i);
            if (i != 7) digitalDiffOnlyAtArtifacts &= digital.YAt(i) == cleanDigital.YAt(i);
            if (i != 13) digitalDiffOnlyAtArtifacts &= digital.BreakBefore(i) == cleanDigital.BreakBefore(i);
        }
        Check(analogDiffOnlyAtArtifacts && digitalDiffOnlyAtArtifacts,
            "artifact fixtures differ from clean fixtures only at explicitly marked samples");
        Check(NativeProjection.Build(cleanAnalog, View(0, 1, -1.4, 1.4)).Count == 1024,
            "clean analog connects all adjacent samples");
        var cleanSteps = NativeProjection.Build(cleanDigital, View(0, 1, -0.2, 1.2));
        bool digitalEdge = cleanSteps.Exists(s => Near(s.X0, .78) && Near(s.X1, .78) && s.Y1 > s.Y0);
        Check(digitalEdge && cleanSteps.Count > cleanDigital.Count - 1,
            "clean digital includes the explicit sample edge at 0.78 s");
        Check(analog.Count == 1025 && analog.YAt(274) == 1.2 && double.IsNaN(analog.YAt(460))
            && analog.BreakBefore(750), "analog demo contains explicit peak and gaps");
        Check(digital.Mode == NativeTraceMode.DigitalStep && digital.Count == 17
            && double.IsNaN(digital.YAt(7)) && digital.BreakBefore(13), "digital demo contains explicit gaps");
        var analogSegments = NativeProjection.Build(analog, View(0, 1, -1.4, 1.4));
        double gapStart = 459.0 / 1024, gapEnd = 501.0 / 1024;
        Check(analogSegments.TrueForAll(s => !(s.X0 < gapStart && s.X1 > gapEnd)), "analog fixture has no invented bridge across gap");
        Check(WorkbenchInstruments.All.Length == 28 && WorkbenchInstruments.IsKnown(WorkbenchInstruments.NativeChartLab), "lab registered in catalogue");
        int rob = Array.FindIndex(WorkbenchInstruments.All, item => item.Id == WorkbenchInstruments.RoboticsLab);
        int lab = Array.FindIndex(WorkbenchInstruments.All, item => item.Id == WorkbenchInstruments.NativeChartLab);
        Check(rob >= 0 && lab == rob + 1, "lab follows Robotics Lab");
        Check(WorkbenchInstruments.TierOf(WorkbenchInstruments.NativeChartLab) == WorkbenchInstrumentTier.DevelopmentLab
            && WorkbenchInstruments.BadgeOf(WorkbenchInstruments.NativeChartLab) == "LAB"
            && !WorkbenchInstruments.IsSimulationOnly(WorkbenchInstruments.NativeChartLab), "lab is visible and not a real instrument");
        Check(WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.DevelopmentLab) == 2
            && WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.SimulationDemo) == 4
            && WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.HardwareBoard) == 11, "existing tier counts match catalogue after DSP lab split");
    }

    private static void DocumentTests()
    {
        var a = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.Analog);
        var b = new NativeTrace(new[] { 1.0, 2.0 }, new[] { -1.0, 0.0 }, null, NativeTraceMode.Analog);
        var digital = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep);
        var items = new[] { new NativeChartSeries("A", a), new NativeChartSeries("B", b) };
        var doc = new NativeChartDocument(NativeChartLayout.AnalogOverlay, items, -1, 1);
        items[0] = new NativeChartSeries("replaced", b);
        Check(doc.Count == 2 && doc.SeriesAt(0).Name == "A" && doc.FullMask == 3,
            "document owns immutable series array and preserves ordering");
        Check(Near(doc.Fit.XMin, 0) && Near(doc.Fit.XMax, 2), "document uses union of actual time domains");
        var projected = NativeDocumentProjection.Build(doc, doc.Fit, doc.FullMask);
        Check(projected.Count == 2 && projected.TotalSegments == 2 && projected.LayerAt(0).SeriesIndex == 0
            && projected.LayerAt(1).SeriesIndex == 1, "per-series geometry remains separate and ordered");
        Check(Near(projected.LayerAt(0).SegmentAt(0).X0, 0) && Near(projected.LayerAt(0).SegmentAt(0).X1, .5)
            && Near(projected.LayerAt(1).SegmentAt(0).X0, .5) && Near(projected.LayerAt(1).SegmentAt(0).X1, 1),
            "shorter time domains are not extrapolated across the union");
        var secondOnly = NativeDocumentProjection.Build(doc, doc.Fit, 2);
        Check(secondOnly.Count == 1 && secondOnly.LayerAt(0).SeriesIndex == 1 && secondOnly.TotalSegments == 1,
            "visibility mask retains original series identity");
        Check(NativeDocumentProjection.Build(doc, doc.Fit, 0).TotalSegments == 0, "empty mask produces no trace");
        Check(Throws(delegate { NativeDocumentProjection.Build(doc, doc.Fit, 4); })
            && Throws(delegate { NativeDocumentProjection.Build(doc, doc.Fit, -1); }), "invalid masks rejected");
        Check(Throws(delegate { NativeDocumentProjection.Build(null, doc.Fit, 0); })
            && Throws(delegate { NativeDocumentProjection.Build(doc, default(NativeViewport), 0); }), "invalid projection inputs rejected");
        Check(Throws(delegate { new NativeChartSeries(null, a); }) && Throws(delegate { new NativeChartSeries(" ", a); })
            && Throws(delegate { new NativeChartSeries(" A", a); }) && Throws(delegate { new NativeChartSeries("A\nB", a); })
            && Throws(delegate { new NativeChartSeries("1234567890123", a); }) && Throws(delegate { new NativeChartSeries("A", null); }),
            "series labels and null trace validated");
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay, null, -1, 1); })
            && Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay, new NativeChartSeries[0], -1, 1); })
            && Throws(delegate { new NativeChartDocument((NativeChartLayout)42, items, -1, 1); }), "missing or unknown document refused");
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay,
                new[] { new NativeChartSeries("A", a), new NativeChartSeries("a", b) }, -1, 1); })
            && Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay,
                new[] { new NativeChartSeries("A", a), (NativeChartSeries)null }, -1, 1); }), "duplicate names and null item refused");
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay,
                new[] { new NativeChartSeries("D", digital) }, -1, 1); })
            && Throws(delegate { new NativeChartDocument(NativeChartLayout.DigitalLanes,
                new[] { new NativeChartSeries("A", a) }, -1, 1); }), "layout must match series mode");
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay,
                new[] { new NativeChartSeries("A", a) }, 0, 0); }), "invalid shared Y scale refused");
        var tooMany = new NativeChartSeries[17];
        for (int i = 0; i < tooMany.Length; i++) tooMany[i] = new NativeChartSeries("L" + i, digital);
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.DigitalLanes, tooMany, -.2, 1.2); }),
            "17 digital lanes refused by explicit lab bound");
        var analogTooMany = new NativeChartSeries[5];
        for (int i = 0; i < analogTooMany.Length; i++) analogTooMany[i] = new NativeChartSeries("A" + i, a);
        Check(Throws(delegate { new NativeChartDocument(NativeChartLayout.AnalogOverlay, analogTooMany, -1, 1); }),
            "five analog overlays refused by explicit lab bound");
        Check(new NativeChartDocument(NativeChartLayout.AnalogOverlay,
            new[] { analogTooMany[0], analogTooMany[1], analogTooMany[2], analogTooMany[3] }, -1, 1).Count == 4,
            "four analog overlays are accepted at the lab boundary");
        var risky = new NativeChartDocument(NativeChartLayout.AnalogOverlay,
            new[] { new NativeChartSeries("good", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog)),
                new NativeChartSeries("bad", new NativeTrace(new[] { 0.0, 1.0 }, new[] { -1.0, 1.0 }, null, NativeTraceMode.Analog)) },
            -1e-9, 1e-9);
        var previous = NativeDocumentProjection.Build(risky, risky.Fit, 1);
        Check(Throws(delegate { NativeDocumentProjection.Build(risky, risky.Fit, 3); })
            && previous.Count == 1 && previous.LayerAt(0).SeriesIndex == 0 && previous.TotalSegments == 1,
            "late-layer precision failure does not mutate a previously published projection");
        var pair = ChartLabSamples.AnalogPair();
        Check(pair.Count == 2 && pair.Layout == NativeChartLayout.AnalogOverlay && pair.SeriesAt(0).Trace.Count == 1025
            && pair.SeriesAt(1).Trace.Count == 1025 && pair.SeriesAt(0).Name == "A" && pair.SeriesAt(1).Name == "B",
            "synthetic pair has two distinct labelled traces");
        projected = NativeDocumentProjection.Build(pair, pair.Fit, pair.FullMask);
        Check(projected.Count == 2 && projected.TotalSegments == 2048, "both clean analog series project all segments");
        var lanes = ChartLabSamples.DigitalLanes(false);
        var fault = ChartLabSamples.DigitalLanes(true);
        Check(lanes.Count == 16 && lanes.Layout == NativeChartLayout.DigitalLanes && lanes.FullMask == 65535
            && lanes.SeriesAt(0).Name == "L01" && lanes.SeriesAt(15).Name == "L16", "16 synthetic lanes labelled L01..L16");
        bool clean = true, faultOnlyLane = true;
        for (int lane = 0; lane < 16; lane++)
        {
            NativeTrace t = lanes.SeriesAt(lane).Trace, f = fault.SeriesAt(lane).Trace;
            for (int i = 0; i < t.Count; i++)
            {
                clean &= (t.YAt(i) == 0 || t.YAt(i) == 1) && !t.BreakBefore(i);
                if (lane != 7 || (i < 48 || i > 56)) faultOnlyLane &= t.YAt(i) == f.YAt(i);
                if (lane != 7 || i != 96) faultOnlyLane &= t.BreakBefore(i) == f.BreakBefore(i);
            }
        }
        Check(clean, "16 clean lane inputs contain no introduced gap");
        Check(faultOnlyLane && double.IsNaN(fault.SeriesAt(7).Trace.YAt(48))
            && fault.SeriesAt(7).Trace.BreakBefore(96), "test gaps isolated to named lane L08");
        projected = NativeDocumentProjection.Build(fault, fault.Fit, fault.FullMask);
        bool noBridge = true, verticalEdgesAuthentic = true;
        for (int lane = 0; lane < projected.Count; lane++)
        {
            NativeTrace t = fault.SeriesAt(lane).Trace;
            var layer = projected.LayerAt(lane);
            for (int j = 0; j < layer.Count; j++)
            {
                NativeSegment seg = layer.SegmentAt(j);
                if (lane == 7 && ((seg.X0 < 57.0 / 128 && seg.X1 > 47.0 / 128)
                    || (seg.X0 < 96.0 / 128 && seg.X1 > 95.0 / 128))) noBridge = false;
                if (!Near(seg.X0, seg.X1)) continue;
                double x = seg.X0;
                bool found = false;
                for (int k = 1; k < t.Count; k++)
                    if (Near(x, t.XAt(k)) && !t.BreakBefore(k) && NativeTrace.IsFinite(t.YAt(k - 1))
                        && NativeTrace.IsFinite(t.YAt(k)) && t.YAt(k - 1) != t.YAt(k)) { found = true; break; }
                verticalEdgesAuthentic &= found;
            }
        }
        Check(projected.Count == 16 && noBridge, "multi-lane geometry does not bridge the test gap");
        Check(verticalEdgesAuthentic, "all synthetic lane edges coincide with actual sample times");
        var first8 = NativeDocumentProjection.Build(lanes, lanes.Fit, 0x00FF);
        var last8 = NativeDocumentProjection.Build(lanes, lanes.Fit, 0xFF00);
        Check(first8.Count == 8 && first8.LayerAt(0).SeriesIndex == 0 && first8.LayerAt(7).SeriesIndex == 7
            && last8.Count == 8 && last8.LayerAt(0).SeriesIndex == 8 && last8.LayerAt(7).SeriesIndex == 15,
            "first and last banks retain exact lane identities");
    }

    public static int Main()
    {
        InputTests(); RenderStatsTests(); ProjectionTests(); NavigationTests(); RandomOracleTests(); FixtureAndWorkbenchTests(); DocumentTests(); DenseTests(); AxisTests(); GestureMathTests(); DisplayFeatureTests(); XyTests(); XyHitTests(); XyDensityTests(); XyTrailTests(); XyAspectTests(); PersistenceTests(); EditorTests(); FrequencyTests(); SpectrumBinInspectionTests(); SpectrumBinCenterTests(); MeshTests(); MeshNeighborTests(); MeshVertexTests(); MeshVertexHitTests(); MeshViewTests(); SpectrumBarTests(); HeatmapTests(); HeatmapSelectionProjectionTests(); HeatmapCellFitTests(); HeatmapColumnTests(); ProtocolGuideTests(); BitInspectionTests(); BitNavigationTests(); BitProjectionTests(); BitFitTests(); FrameNavigationTests(); FrameGroupMemberTests(); FrameProjectionTests(); FrameHitTests(); MarkerProjectionTests(); ComputedSpectrumTests(); FilterResponseTests(); TimeSnapshotTests(); MsoSliceTests(); LogicSliceTests(); SpectrumSliceTests(); PagedSpectrumTests(); StftOwnershipTests(); RobotModelTests(); KaiserSpectrumTests(); ComputedStftTests(); StftHopTests(); EncoderPreviewTests(); DecoderComparisonTests(); ComputedStftMeshTests();
        Console.WriteLine("NATIVE CHART PURE PROBE: " + _passed + " passed / " + _failed + " failed");
        Console.WriteLine("Not a Windows/WPF, SciChart, GPU, device or measurement test.");
        return _failed == 0 ? 0 : 1;
    }
}
