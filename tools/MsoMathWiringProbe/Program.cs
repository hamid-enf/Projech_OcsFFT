using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

// Real window methods, synthetic controls/chart: not a WPF or device test.
internal static class MsoUnifiedChart
{
    public const int AnalogCount = 4, DigitalCount = 16, FirstDigitalSlot = 4,
        FirstMathSlot = 20, MathCount = 6, TotalSlotCount = 26;
}
internal sealed class FakeText { public string Text; }
internal sealed class FakeChart
{
    public double[][] Data = new double[MsoUnifiedChart.MathCount][];
    public void SetMathSlotData(int i, double[] samples, double fs, string label) { Data[i] = samples; }
    public void ConfigureSlot(int slot, bool visible, double v, double y, double skew, string label) { }
    public void SetSlotMidlineVisible(int slot, bool visible) { }
}
internal sealed class Harness
{
    internal sealed class MathCardState
    {
        public int MathIndex;
        public bool Active = true, Visible = true, ShowMidline = false, IsPeelerStage = false, PeelerOutputExtracted = false;
        public int SourceASlot, SourceBSlot, PeelerHarmonics = 1;
        public MsoMathOp Op = MsoMathOp.Add;
        public MsoPeelerMode PeelerMode = MsoPeelerMode.PeelToneHarmonics;
        public double PeelerFreqHz = 1222, PeelerBwHz = 321, PeelerTolPct = 10, VoltsPerDiv = 1, YPosDiv = 0, XSkewUs = 0;
        public double[] EvaluatedSamples;
        public string LastPeelerSummary;
        public MsoMathImpact LastImpact;
        public FakeText ImpactText = new FakeText();
    }
    internal MixedCapture _capture;
    internal List<MathCardState> _mathCards = new List<MathCardState>();
    internal FakeChart MsoChart = new FakeChart();
    private Enf.OcsFFT.Core.Devices.DeviceCapabilities CurrentBoardCapabilities() { return null; }
    // INSERT_OPTIONS
    internal List<KeyValuePair<int, string>> Options(int index) { return BuildOperandOptions(index); }
    // INSERT_LANE_LIMIT
    private void SyncCursorReferenceScale() { }
    // INSERT_DIGITAL
    // INSERT_AVAILABLE
    // INSERT_EXTRACT
    // INSERT_EVALUATE
    // INSERT_AUTO
    internal bool Unavailable(int slot) { return IsUnavailableMathInput(slot); }
    internal double[] Extract(int slot, int n) { return ExtractSlotVoltageVector(slot, n); }
    internal void Run() { ReevaluateAllMathCards(); }
    internal bool Auto(MathCardState c) { bool det; AutoDetectCardPeelerParameters(c, out det); return det; }
}
internal static class Program
{
    private static int passed, failed;
    private static void Check(bool b, string name) { Console.WriteLine("[{0}] {1}", b ? "PASS" : "FAIL", name); if (b) passed++; else failed++; }
    private static Harness NewWindow()
    {
        var h = new Harness();
        h._capture = new MixedCapture(new[] { new[] { 1.0, 2.0, 3.0, 4.0 } }, new uint[] { 0, 1, 0, 1 }, 1000, 1);
        return h;
    }
    private static bool Same(double[] v, params double[] exp)
    {
        if (v == null || v.Length != exp.Length) return false;
        for (int i = 0; i < v.Length; i++) if (Math.Abs(v[i] - exp[i]) > 1e-10) return false;
        return true;
    }
    private static void MainCases()
    {
        var h = NewWindow();
        Check(!h.Unavailable(0), "real CH1 is available");
        Check(h.Unavailable(1) && h.Unavailable(3), "absent analog channels are unavailable");
        Check(h.Unavailable(-1) && h.Unavailable(26), "invalid slot identifiers are unavailable");
        Check(h.Unavailable(5), "digital lane not in capture or board is unavailable");
        Check(h.Extract(1, 4) == null, "absent CH2 never becomes a zero-valued vector");

        var m0 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 1, SourceBSlot = 0 };
        h._mathCards.Add(m0); h.Run();
        Check(m0.EvaluatedSamples == null && h.MsoChart.Data[0] == null && m0.ImpactText.Text.Contains("unavailable"),
            "absent analog input clears chart and reports unavailable");
        m0.SourceASlot = 0; m0.SourceBSlot = 1; h.Run();
        Check(m0.EvaluatedSamples == null && h.MsoChart.Data[0] == null, "absent required B clears math output");
        m0.Op = MsoMathOp.Derivative; h.Run();
        Check(m0.EvaluatedSamples != null, "unary operation ignores unavailable B");

        // Removal/re-add can leave cards in insertion order M2, M1. M2
        // must consume this pass's M1, not a stale previous capture.
        h = NewWindow();
        var m1 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 0, SourceBSlot = 0,
            EvaluatedSamples = new[] { 100.0, 100.0, 100.0, 100.0 } };
        var m2 = new Harness.MathCardState { MathIndex = 1, SourceASlot = 20, SourceBSlot = 0 };
        h._mathCards.Add(m2); h._mathCards.Add(m1); h.Run();
        Check(Same(m1.EvaluatedSamples, 2, 4, 6, 8), "re-added M1 computes from this capture");
        Check(Same(m2.EvaluatedSamples, 3, 6, 9, 12), "M2 uses fresh M1 despite reverse insertion order");
        m1.SourceASlot = 1; m1.LastPeelerSummary = "old successful summary"; h.Run();
        Check(m1.EvaluatedSamples == null && m2.EvaluatedSamples == null && h.MsoChart.Data[1] == null,
            "invalid upstream card cannot leak its previous output into M2");

        h = NewWindow(); m0 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 1, IsPeelerStage = true,
            LastPeelerSummary = "old successful summary" };
        h._mathCards.Add(m0); h.Run();
        Check(m0.EvaluatedSamples == null && m0.LastPeelerSummary != "old successful summary",
            "unavailable Peeler does not retain a success summary");
        Check(!h.Auto(m0) && m0.PeelerFreqHz == 1222 && m0.PeelerBwHz == 321,
            "failed auto-detect retains the operator's prior parameters");
        h._capture = null; h.Run();
        Check(m0.EvaluatedSamples == null && m0.LastPeelerSummary != "old successful summary",
            "no capture clears prior Peeler state");

        string originNote;
        var onlyDigital = MixedCapture.AlignStreams(null, 0, new uint[] {0,1,0,1}, 1000, 1, 4, out originNote);
        h = new Harness(); h._capture = onlyDigital;
        Check(h.Unavailable(0) && !h.Unavailable(4), "digital-only monitor is not offered as a measured analog input");
        m0 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 0, SourceBSlot = 4 };
        h._mathCards.Add(m0); h.Run();
        Check(m0.EvaluatedSamples == null && h.MsoChart.Data[0] == null, "math refuses a derived analog monitor as CH1");
        var onlyAnalog = MixedCapture.AlignStreams(new[] { new[] {1.0,2,3,4} }, 1000, null, 0, 0, 4, out originNote);
        h = new Harness(); h._capture = onlyAnalog;
        Check(!h.Unavailable(0) && h.Unavailable(4), "analog-only comparator is not offered as a physical digital lane");
        m0 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 0, SourceBSlot = 4 };
        h._mathCards.Add(m0); h.Run();
        Check(m0.EvaluatedSamples == null && h.MsoChart.Data[0] == null, "math refuses an automatic comparator as D0");
        // Only active lower-numbered stages can be picked; sorting by index
        // is thus a topological order, including after removal/re-add.
        h = NewWindow();
        m1 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 0, SourceBSlot = 0 };
        m2 = new Harness.MathCardState { MathIndex = 1, SourceASlot = 20, SourceBSlot = 0 };
        h._mathCards.Add(m2); h._mathCards.Add(m1);
        var opts = h.Options(1); bool hasM1 = false, hasM2 = false;
        foreach (var option in opts) { hasM1 |= option.Key == 20; hasM2 |= option.Key == 21; }
        Check(hasM1 && !hasM2, "operand chooser offers active lower stages but not self or later stages");
        h.Run(); h._mathCards.Remove(m1); h.Run();
        Check(m2.EvaluatedSamples == null && h.MsoChart.Data[1] == null,
            "removed prerequisite clears its dependent instead of using its last result");
        h._mathCards.Add(m1); h.Run();
        Check(Same(m2.EvaluatedSamples, 3, 6, 9, 12), "re-added prerequisite is recomputed before dependent");
        m1.SourceASlot = 20; h.Run();
        Check(m1.EvaluatedSamples == null && m2.EvaluatedSamples == null
            && m1.ImpactText.Text.Contains("itself or a later"),
            "self dependency is rejected explicitly and cannot leak stale data downstream");
        m1.SourceASlot = 21; m2.SourceASlot = 20; h.Run();
        Check(m1.EvaluatedSamples == null && m2.EvaluatedSamples == null
            && m1.ImpactText.Text.Contains("itself or a later"),
            "two-card cycle is rejected explicitly rather than reading prior results");
        m1.SourceASlot = 0; m1.Op = MsoMathOp.Derivative; m1.SourceBSlot = 21; h.Run();
        Check(m1.EvaluatedSamples != null, "unused B of unary operator cannot create a false dependency");
        m1.Op = MsoMathOp.Add; h.Run();
        Check(m1.EvaluatedSamples == null && m1.ImpactText.Text.Contains("itself or a later"),
            "required B cannot use a later stage even if input A is valid");
        m1.IsPeelerStage = true; m1.PeelerMode = MsoPeelerMode.CancelReferenceChannel; h.Run();
        Check(m1.EvaluatedSamples == null && m1.LastPeelerSummary.Contains("itself or a later"),
            "Peeler requiring B rejects a later reference and explains why");

        h=NewWindow();
        Check(!h.Unavailable(0) && !h.Unavailable(4), "paired inputs still remain selectable without asserting physical provenance");
        var digStats = MixedCorrelationMath.Analyze(onlyDigital, 0, 0, true);
        var anaStats = MixedCorrelationMath.Analyze(onlyAnalog, 0, 0, true);
        Check(double.IsNaN(digStats.AnalogVpp) && !double.IsNaN(digStats.DigitalDutyPercent)
            && digStats.MatchedDelayCount == 0, "digital-only correlation keeps digital stats but refuses monitor measurements");
        Check(!double.IsNaN(anaStats.AnalogVpp) && double.IsNaN(anaStats.DigitalDutyPercent)
            && anaStats.MatchedDelayCount == 0, "analog-only correlation keeps analog stats but refuses comparator measurements");
        var bothStats = MixedCorrelationMath.Analyze(h._capture, 0, 0, true);
        Check(!double.IsNaN(bothStats.AnalogVpp) && !double.IsNaN(bothStats.DigitalDutyPercent),
            "paired correlation still computes both supplied domains");

        h = NewWindow();
        h._capture.Analog[0][2] = double.NaN;
        // Keep B finite so its own guard cannot mask a missing A guard.
        m0 = new Harness.MathCardState { MathIndex = 0, SourceASlot = 0, SourceBSlot = 4 };
        m1 = new Harness.MathCardState { MathIndex = 1, SourceASlot = 20, SourceBSlot = 0 };
        h._mathCards.Add(m0); h._mathCards.Add(m1); h.Run();
        Check(m0.EvaluatedSamples == null && m1.EvaluatedSamples == null && h.MsoChart.Data[0] == null,
            "non-finite capture is unavailable and propagates to a dependent stage");
    }
    private static int Main()
    {
        try { MainCases(); } catch (Exception e) { failed++; Console.WriteLine("[ERROR] " + e); }
        Console.WriteLine("RESULT: {0} passed / {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
