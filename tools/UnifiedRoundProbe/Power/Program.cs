// Switching/DPT and known integer-offset tests against shipped Core plus
// selected extracted fake-window handlers. No metrology or WPF claim.
using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using InstrumentedEventFixture;

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string label)
    {
        if (ok) passed++; else { failed++; Console.WriteLine("  FAIL " + label); }
    }
    private static bool Near(double a, double b) { return Math.Abs(a - b) <= 1e-10 * Math.Max(1, Math.Abs(b)); }
    private static bool Invalid(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }
    private static bool Canceled(Action action) { try { action(); return false; } catch (OperationCanceledException) { return true; } }
    internal static CaptureData Capture(double[] values) { return new CaptureData { Samples = values, SampleRateHz = 10 }; }
    internal static void Signals(out double[] v, out double[] i)
    {
        v = new double[20]; i = new double[20];
        // Realistic event order for this synthetic DPT-like record: OFF
        // first, ON second. Indices are not inferred from span duration.
        for (int k = 0; k < 20; k++)
        {
            v[k] = k < 3 ? 1 : k < 15 ? 9 : 1;
            i[k] = k < 5 ? 3 : k < 13 ? 0 : 3;
        }
    }
    private static SwitchingSampleWindow W(int a, int b) { return new SwitchingSampleWindow(a, b); }
    private static SwitchingDetectedPair Detect(double[] v, double[] i, int offset = 0, string shunt = "")
    {
        return SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(i), shunt, true,
            W(10, 17), W(0, 7), 5, 1.5, offset, 100, CancellationToken.None);
    }
    private static double[] Shifted(double[] aligned, int offset)
    {
        var raw = new double[aligned.Length];
        for (int k = 0; k < aligned.Length; k++)
        {
            int j = k + offset;
            if (j >= 0 && j < raw.Length) raw[j] = aligned[k];
        }
        return raw;
    }
    private static void DetectionCases()
    {
        double[] v, i; Signals(out v, out i);
        var r = Detect(v, i);
        Check(r.On.CurrentCrossingIndex == 13 && r.On.VoltageCrossingIndex == 15
            && r.On.Window.FirstIndex == 12 && r.On.Window.LastIndex == 16, "ON current-up then voltage-down conservative bracket");
        Check(r.Off.VoltageCrossingIndex == 3 && r.Off.CurrentCrossingIndex == 5
            && r.Off.Window.FirstIndex == 2 && r.Off.Window.LastIndex == 6, "OFF voltage-up then current-down conservative bracket");
        Check(Near(r.Energy.OnWindow.SignedEnergyJoules, 5.85) && Near(r.Energy.OffWindow.SignedEnergyJoules, 5.55)
            && Near(r.Energy.SumSignedEnergyJoules, 11.4) && Near(r.Energy.EstimatedRepeatedPowerWatts.Value, 1140), "known trapezoid and repeated estimate");
        Check(r.Energy.CurrentOffsetSamples == 0, "result records offset zero");
        var shifted = Shifted(i, 2); var plus = Detect(v, shifted, 2);
        Check(plus.On.CurrentCrossingIndex == 13 && Near(plus.Energy.SumSignedEnergyJoules, 11.4)
            && plus.Energy.CurrentOffsetSamples == 2, "positive current offset direction");
        var negRaw = Shifted(i, -2);
        var minus = SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(negRaw), "", true,
            W(10, 17), W(2, 7), 5, 1.5, -2, 100, CancellationToken.None);
        Check(minus.Off.VoltageCrossingIndex == 3 && Near(minus.Energy.SumSignedEnergyJoules, 11.4)
            && minus.Energy.CurrentOffsetSamples == -2, "negative current offset direction");
        var shuntVolts = (double[])i.Clone(); for (int k = 0; k < shuntVolts.Length; k++) shuntVolts[k] *= 0.25;
        var shunt = Detect(v, shuntVolts, 0, "0.25");
        Check(Near(shunt.Energy.SumSignedEnergyJoules, 11.4), "thresholds and energy use shunt current in amperes");
        Check(Invalid(delegate { Detect(v, i, 3); }), "offset beyond search range rejected");
        Check(Invalid(delegate { Detect(v, i, int.MinValue); }) && Invalid(delegate { Detect(v, i, int.MaxValue); }), "extreme signed offsets cannot wrap");
        var bad = (double[])v.Clone(); bad[13] = 5;
        Check(Invalid(delegate { Detect(bad, i); }), "threshold tie rejected");
        bad = (double[])v.Clone(); bad[12] = double.NaN;
        Check(Invalid(delegate { Detect(bad, i); }), "non-finite search sample rejected");
        bad = (double[])v.Clone(); bad[13] = 1; bad[14] = 9;
        Check(Invalid(delegate { Detect(bad, i); }), "repeated and reverse voltage crossings rejected");
        bad = (double[])i.Clone(); for (int k = 10; k <= 17; k++) bad[k] = 0;
        Check(Invalid(delegate { Detect(v, bad); }), "missing current crossing rejected");
        bad = (double[])i.Clone(); for (int k = 10; k <= 17; k++) bad[k] = k < 15 ? 0 : 3;
        Check(Invalid(delegate { Detect(v, bad); }), "same-interval crossings rejected");
        bad = (double[])i.Clone(); for (int k = 10; k <= 17; k++) bad[k] = k < 16 ? 0 : 3;
        Check(Invalid(delegate { Detect(v, bad); }), "wrong crossing order rejected");
        Check(Invalid(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(i), "", true,
            W(10, 17), W(0, 5), 5, 1.5, 0, null, CancellationToken.None); }), "post-crossing guard sample required");
        Check(Invalid(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(i), "", true,
            W(10, 17), W(0, 7), double.NaN, 1.5, 0, null, CancellationToken.None); }), "non-finite threshold rejected");
        Check(Invalid(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(i), "", false,
            W(10, 17), W(0, 7), 5, 1.5, 0, null, CancellationToken.None); }), "explicit alignment assumption remains required");
        var gap = Capture(v); gap.Gaps = new[] { new CaptureGap(19, 1) }; gap.GapsTotalMissing = 1;
        Check(Invalid(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(gap, Capture(i), "", true,
            W(10, 17), W(0, 7), 5, 1.5, 0, null, CancellationToken.None); }), "gap outside search still rejects power analysis");
        var recovered = Capture(v); recovered.Recovered = true;
        Check(Invalid(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(recovered, Capture(i), "", true,
            W(10, 17), W(0, 7), 5, 1.5, 0, null, CancellationToken.None); }), "recovered payload rejected");
        using (var c = new CancellationTokenSource())
        {
            c.Cancel(); Check(Canceled(delegate { SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(Capture(v), Capture(i), "", true,
                W(10, 17), W(0, 7), 5, 1.5, 0, null, c.Token); }), "pre-cancel yields no detected result");
        }
        using (var c = new CancellationTokenSource())
        {
            int visited = 0; var vv = new double[10001]; var ii = new double[10001];
            for (int k = 0; k < vv.Length; k++) { vv[k] = 9; ii[k] = 0; }
            InstrumentedEventScan.OnEntry = delegate(int index) { visited++; if (index == 1000) c.Cancel(); };
            bool canceled = Canceled(delegate { InstrumentedEventScan.Run(vv, ii, W(0, 10000), c.Token); });
            InstrumentedEventScan.OnEntry = null;
            Check(canceled && visited == 4097, "instrumented detector stops at next 4096-entry checkpoint");
        }
    }
    private static double Oracle(double[] v, double[] i, int first, int last, int offset, double shunt, double fs)
    {
        double sum = 0;
        for (int k = first; k <= last; k++) sum += v[k] * (i[k + offset] / shunt) * (k == first || k == last ? 0.5 : 1);
        return sum / fs;
    }
    private static void OffsetOracle()
    {
        var rng = new Random(20261030); int comparisons = 0;
        for (int n = 0; n < 500; n++)
        {
            var v = new double[30]; var i = new double[30];
            for (int k = 0; k < 30; k++) { v[k] = rng.Next(-8, 9) * 0.25; i[k] = rng.Next(-8, 9) * 0.25; }
            int offset = rng.Next(-2, 3); double shunt = 0.5;
            var r = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(Capture(v), Capture(i), "0.5", true,
                W(2, 7), W(15, 20), null, offset, CancellationToken.None);
            if (!Near(r.OnWindow.SignedEnergyJoules, Oracle(v, i, 2, 7, offset, shunt, 10))
                || !Near(r.OffWindow.SignedEnergyJoules, Oracle(v, i, 15, 20, offset, shunt, 10)))
                throw new InvalidOperationException("offset oracle mismatch at " + n);
            comparisons += 2;
        }
        Check(comparisons == 1000, "independent signed-offset trapezoid oracle 1000/1000");
        double[] v0, i0; Signals(out v0, out i0);
        var old = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(Capture(v0), Capture(i0), "", true, W(12, 16), W(2, 6), null);
        var zero = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(Capture(v0), Capture(i0), "", true, W(12, 16), W(2, 6), null, 0, CancellationToken.None);
        Check(Near(old.SumSignedEnergyJoules, zero.SumSignedEnergyJoules), "legacy manual overload parity at zero offset");
        Check(Invalid(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(Capture(v0), Capture(i0), "", true,
            W(0, 4), W(10, 15), null, -1, CancellationToken.None); }), "manual offset refuses out-of-range endpoints");
    }
    private static int Main()
    {
        try
        {
            DetectionCases(); OffsetOracle();
            int uiFailures; int ui = PowerWindowChecks.RunAuto(out uiFailures);
            passed += ui; failed += uiFailures;
        }
        catch (Exception ex) { failed++; Console.WriteLine("  ERROR " + ex); }
        Console.WriteLine("POWER {0} passed / {1} failed; synthetic offsets/events and fake controls, not WPF or calibrated DPT.", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
