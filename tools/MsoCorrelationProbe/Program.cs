// Synthetic data through actual MixedCapture/MixedCorrelationMath product DLL.
// It does not validate physical time alignment or real signal measurements.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;

internal static class MsoCorrelationProbe
{
    private static int passed, failed;
    private static void Check(string text, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + text); if (ok) passed++; else failed++; }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-12; }
    private static MixedCapture Capture(double[] analog, uint[] words, int lanes)
    { return new MixedCapture(new[] { analog }, words, 4, lanes); }
    public static int Main()
    {
        double[] a = { -1, -1, 1, 1, -1, -1, 1, 1 };
        uint[] words = { 0, 0, 1, 1, 0, 0, 1, 1 };
        var cap = Capture(a, words, 1); var clean = MixedCorrelationMath.Analyze(cap, 0, 0, true);
        Check("clean single-clock Vpp/RMS and digital duty/frequency remain unchanged", Near(clean.AnalogVpp, 2)
            && Near(clean.AnalogVrms, 1) && Near(clean.AnalogFreqHz, 1) && Near(clean.DigitalDutyPercent, 50)
            && Near(clean.DigitalFreqHz, 1) && clean.DigitalEdgeCount == 3);
        Check("unknown origin never leaks a physical delay even when index pairs exist",
            clean.MatchedDelayCount == 2 && !clean.DelayIsMeasured
            && double.IsNaN(clean.MeanDelaySec) && double.IsNaN(clean.MinDelaySec)
            && double.IsNaN(clean.MaxDelaySec) && double.IsNaN(clean.MeanAnalogAtEdgeV)
            && clean.StrobeVoltageCount == 0);
        var proved = new MixedCapture(new[] { a }, words, 4, 1,
            TimeAlignment.SameAcquisition(4, "synthetic shared buffer"));
        var measured = MixedCorrelationMath.Analyze(proved, 0, 0, true);
        Check("proved origin: midpoint estimate, floor, and complete edge census",
            measured.DelayIsMeasured && measured.MatchedDelayCount == 2
            && measured.SelectedDigitalEdges == 2 && measured.UnpairedDigitalEdges == 0
            && measured.StrobeVoltageCount == 2 && Near(measured.MeanAnalogAtEdgeV, 0)
            && Near(measured.MeanDelaySec, 0) && measured.DelayFloorSeconds >= 0.125);
        uint[] leadingWords = { 0, 1, 1, 0, 0, 1, 1, 0 };
        var leading = MixedCorrelationMath.Analyze(
            new MixedCapture(new[] { a }, leadingWords, 4, 1,
                TimeAlignment.SameAcquisition(4, "synthetic shared buffer")), 0, 0, true);
        Check("signed leading digital edges remain negative with one-to-one pairs",
            leading.DelayIsMeasured && leading.MatchedDelayCount == 2
            && leading.LeadingDigitalEdges == 2 && leading.UnpairedDigitalEdges == 0
            && Near(leading.MeanDelaySec, -0.25));
        var calibrated = new MixedCapture(new[] { a }, leadingWords, 4, 1,
            TimeAlignment.MeasuredOffset(0.5, 0.01, "synthetic B origin 2 samples after A"));
        var shifted = MixedCorrelationMath.Analyze(calibrated, 0, 0, true);
        Check("calibrated origin offset enters both edge pairs and V@D sampling",
            shifted.DelayIsMeasured && shifted.CaptureAlignment.Relation == TimeOriginRelation.MeasuredOffset
            && shifted.MatchedDelayCount == 2 && shifted.StrobeVoltageCount == 2
            && Near(shifted.MeanDelaySec, 0.25) && Near(shifted.MeanAnalogAtEdgeV, 1));
        var negativeOffset = MixedCorrelationMath.Analyze(new MixedCapture(new[] { a }, words, 4, 1,
            TimeAlignment.MeasuredOffset(-0.5, 0.01, "synthetic B before A")), 0, 0, true);
        Check("negative offset shifts selected edge outside the analog record, not to zero volts",
            negativeOffset.StrobeVoltageCount == 1 && negativeOffset.SelectedDigitalEdges == 2
            && Near(negativeOffset.MeanAnalogAtEdgeV, 0)
            && negativeOffset.MatchedDelayCount == 2 && Near(negativeOffset.MeanDelaySec, -0.5));
        var outOfRange = MixedCorrelationMath.Analyze(new MixedCapture(new[] { a }, words, 4, 1,
            TimeAlignment.MeasuredOffset(50, 0.01, "synthetic out-of-view B")), 0, 0, true);
        Check("disjoint calibrated windows refuse V@D rather than clamping to a boundary",
            outOfRange.SelectedDigitalEdges == 2 && outOfRange.StrobeVoltageCount == 0
            && double.IsNaN(outOfRange.MeanAnalogAtEdgeV) && !outOfRange.DelayIsMeasured);
        uint[] hidden = { 0, 0, 128, 128, 0, 0, 128, 128 };
        var narrow = MixedCorrelationMath.Analyze(Capture(a, hidden, 1), 0, 7, true);
        Check("a lane outside the capture extent is unavailable, not a hidden bit measurement",
            double.IsNaN(narrow.DigitalDutyPercent) && double.IsNaN(narrow.DigitalFreqHz)
            && narrow.DigitalEdgeCount == 0 && narrow.MatchedDelayCount == 0 && double.IsNaN(narrow.MeanAnalogAtEdgeV));
        var wide = MixedCorrelationMath.Analyze(Capture(a, hidden, 16), 0, 7, true);
        Check("the same lane remains supported on an actual 16-lane capture", Near(wide.DigitalDutyPercent, 50)
            && wide.DigitalEdgeCount == 3 && wide.MatchedDelayCount == 2);
        var burstCore = MixedCorrelationMath.Analyze(proved.WithSegmentLength(4), 0, 0, true);
        Check("Core refuses cross-burst statistics even without UI guard",
            double.IsNaN(burstCore.AnalogVpp) && double.IsNaN(burstCore.DigitalFreqHz)
            && burstCore.MatchedDelayCount == 0 && !burstCore.DelayIsMeasured
            && burstCore.CaptureAlignment.Relation == TimeOriginRelation.Unknown);
        var absent = MixedCorrelationMath.Analyze(cap, 8, 0, true);
        Check("an absent analog channel returns unknown rather than zero Vpp/RMS",
            double.IsNaN(absent.AnalogVpp) && double.IsNaN(absent.AnalogVrms) && double.IsNaN(absent.AnalogMidV)
            && double.IsNaN(absent.MeanAnalogAtEdgeV) && Near(absent.DigitalDutyPercent, 50));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e200 })
        {
            var values = (double[])a.Clone(); values[3] = invalid;
            var r = MixedCorrelationMath.Analyze(Capture(values, words, 1), 0, 0, true);
            Check("unsafe analog " + invalid + " invalidates analog/cross-domain results but preserves digital",
                double.IsNaN(r.AnalogVpp) && double.IsNaN(r.AnalogVrms) && double.IsNaN(r.AnalogMidV)
                && double.IsNaN(r.AnalogFreqHz) && double.IsNaN(r.MeanAnalogAtEdgeV)
                && double.IsNaN(r.MeanDelaySec) && r.MatchedDelayCount == 0
                && Near(r.DigitalDutyPercent, 50) && r.DigitalEdgeCount == 3);
        }
        double bound = 0.5 * Math.Sqrt(double.MaxValue / a.Length);
        var atBound = new double[a.Length];
        for (int i = 0; i < atBound.Length; i++) atBound[i] = (i % 2 == 0 ? -bound : bound);
        var boundary = MixedCorrelationMath.Analyze(Capture(atBound, words, 1), 0, 0, true);
        Check("safe RMS magnitude boundary remains finite", !double.IsNaN(boundary.AnalogVrms)
            && !double.IsInfinity(boundary.AnalogVrms) && !double.IsInfinity(boundary.AnalogVpp));
        atBound[0] = bound * 1.01;
        var outside = MixedCorrelationMath.Analyze(Capture(atBound, words, 1), 0, 0, true);
        Check("value above RMS bound is unknown rather than overflow", double.IsNaN(outside.AnalogVrms)
            && double.IsNaN(outside.AnalogVpp) && Near(outside.DigitalDutyPercent, 50));
        var nativeGrid = MsoMathEngine.Describe(128, 128, "source A");
        var foreignGrid = MsoMathEngine.Describe(128, 256, "source A");
        Check("equal source/target length is native; floor mapping is <1 source sample",
            nativeGrid.Native && nativeGrid.Note == null && Near(nativeGrid.WorstShiftSamples, 0)
            && !foreignGrid.Native && Near(foreignGrid.WorstShiftSamples, 1)
            && foreignGrid.Note.Contains("less than 1 source sample"));
        var solver = typeof(MsoSignalPeeler).GetMethod("SolveLinearSystem",
            BindingFlags.NonPublic | BindingFlags.Static);
        bool singularRefused = solver != null;
        if (solver != null)
        {
            foreach (double scale in new[] { 1.0, 1e-6, 1e6 })
            {
                try
                {
                    solver.Invoke(null, new object[] { new double[,] { { 1 * scale, 2 * scale },
                        { 2 * scale, 4 * scale } }, new double[] { 3 * scale, 7 * scale }, 2 });
                    singularRefused = false;
                }
                catch (TargetInvocationException ex)
                { singularRefused &= ex.InnerException is InvalidOperationException; }
            }
        }
        Check("rank-deficient inconsistent Gram fit is refused at every amplitude", singularRefused);
        var tooDeep = MsoSignalPeeler.Process(new double[262145], null, new MsoPeelerRequest
        { Mode = MsoPeelerMode.PeelFmLayer, SampleRateHz = 48000 });
        Check("FM memory guard refuses before allocating processing vectors",
            tooDeep.OutputSamples == null && tooDeep.TelemetrySummary.Contains("262,144"));
        var bigTone = MsoSignalPeeler.Process(new double[1048577], null, new MsoPeelerRequest
        { Mode = MsoPeelerMode.PeelToneHarmonics, SampleRateHz = 48000 });
        Check("all Peeler modes have a finite per-stage memory cap",
            bigTone.OutputSamples == null && bigTone.TelemetrySummary.Contains("1,048,576"));
        var ui = new CorrelationUiBlock { _capture = cap, _captureSegmentLen = 4 };
        string burst = ui.Render();
        Check("actual correlation UI block refuses unknown multi-burst time and seam", burst.Contains("unavailable")
            && burst.Contains("multi-burst") && !burst.Contains("Vpp"));
        ui._captureSegmentLen = 0; string normal = ui.Render();
        Check("unknown origin: UI refuses skew, even with valid grid pairs", normal.Contains("2 Vpp")
            && normal.Contains("50.0% duty") && normal.Contains("Cross-domain delay unavailable")
            && !normal.Contains("\u0394t(A") && !normal.Contains("n=2"));
        ui._capture = proved;
        string physical = ui.Render();
        Check("proved origin: UI includes estimate, floor, pairing and V@D census",
            physical.Contains("\u0394t(A") && physical.Contains("n=2/2")
            && physical.Contains("V@D") && physical.Contains("floor")
            && physical.Contains("indistinguishable from zero"));
        ui._capture = new MixedCapture(new[] { a }, words, 4, 1,
            TimeAlignment.MeasuredOffset(50, 0.01, "synthetic out-of-view B"));
        Check("out-of-view calibrated strobe is explicitly unavailable on the UI",
            ui.Render().Contains("V@D unavailable: no valid analog samples"));
        double[] oneRise = new double[48]; uint[] manyEdges = new uint[48];
        for (int i = 0; i < 48; i++)
        { oneRise[i] = i < 10 ? -1 : 1; manyEdges[i] = (uint)((i & 1) != 0 ? 1 : 0); }
        var noPeriod = MixedCorrelationMath.Analyze(
            new MixedCapture(new[] { oneRise }, manyEdges, 4, 1,
                TimeAlignment.SameAcquisition(4, "synthetic shared buffer")), 0, 0, true);
        Check("one analog rise cannot authorize an infinite pairing window",
            double.IsNaN(noPeriod.AnalogFreqHz) && noPeriod.SelectedDigitalEdges > 10
            && noPeriod.MatchedDelayCount == 0
            && noPeriod.UnpairedDigitalEdges == noPeriod.SelectedDigitalEdges
            && !noPeriod.DelayIsMeasured && double.IsNaN(noPeriod.MeanDelaySec));
        double[] broken = (double[])a.Clone(); broken[3] = double.NaN;
        ui._capture = Capture(broken, words, 1); string invalidText = ui.Render();
        Check("actual correlation UI block marks invalid analog as n/a without hiding digital", invalidText.Contains("n/a (non-finite or excessive analog samples)")
            && invalidText.Contains("50.0% duty") && !invalidText.Contains("n=2"));
        ui._capture = null; Check("actual correlation UI block guides an empty capture", ui.Render().Contains("Capture or open"));
        Console.WriteLine("MSO CORRELATION PROBE: " + passed + " passed / " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
