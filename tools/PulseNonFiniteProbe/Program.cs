// Synthetic product-Core regression: invalid samples are neither interpolated
// across nor allowed to crash the single-edge ThresholdMath fallback.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class PulseNonFiniteProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static int Field(IeeePulseReport r, string name)
    { FieldInfo f = typeof(IeeePulseReport).GetField(name); return f == null ? -1 : (int)f.GetValue(r); }
    private static IeeePulseReport TryAnalyze(double[] samples, int start, int end, ThresholdSet set, out bool threw)
    {
        try { threw = false; return IeeePulseMetrics.Analyze(samples, 1000, start, end, set, IeeeReferenceMode.PeakMinMax); }
        catch (Exception ex) { Console.WriteLine("  exception: " + ex.GetType().Name + " " + ex.Message); threw = true; return null; }
    }
    public static int Main()
    {
        bool threw;
        var raw = new double[] { 0, 0, .25, .5, .75, 1, 1 };
        var clean = TryAnalyze(raw, 0, 6, ThresholdSet.Relative10_50_90(), out threw);
        Check("finite single edge still measures correct interpolated rise", !threw && clean != null && Math.Abs(clean.MeanRiseSeconds - .0032) < 1e-12);
        Check("finite window reports all samples valid", clean != null && Field(clean, "ValidSamples") == 7 && Field(clean, "NonFiniteSamples") == 0);
        foreach (double bad in new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            double[] withGap = { 0, 0, bad, 1, 1 };
            foreach (ThresholdSet threshold in new ThresholdSet[] { ThresholdSet.Relative10_50_90(), ThresholdSet.Absolute(.1,.5,.9) })
            {
                var r = TryAnalyze(withGap, 0, 4, threshold, out threw);
                Check("non-finite single edge: no exception or fabricated timing (" + bad + ")", !threw && r != null
                    && Field(r, "ValidSamples") == 4 && Field(r, "NonFiniteSamples") == 1
                    && Math.Abs(r.Mean - .5) < 1e-12 && r.Vpp == 1 && double.IsNaN(r.MeanRiseSeconds)
                    && double.IsNaN(r.MeanFallSeconds) && double.IsNaN(r.DcDriftVoltsPerSec) && r.CycleCount == 0 && r.Cycles.Count == 0);
            }
        }
        var all = TryAnalyze(new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }, 0, 2, ThresholdSet.Relative10_50_90(), out threw);
        Check("all non-finite: no invented zero moments", !threw && all != null && Field(all, "ValidSamples") == 0
            && Field(all, "NonFiniteSamples") == 3 && double.IsNaN(all.Vmin) && double.IsNaN(all.Vmax)
            && double.IsNaN(all.Vpp) && double.IsNaN(all.Mean) && double.IsNaN(all.Rms)
            && double.IsNaN(all.ResolvedMidVolts) && double.IsNaN(all.MeanFrequencyHz));
        double[] many = {0,0,1,1,0,0,1,1,double.NaN,0,0,1,1,0,0};
        var gap = TryAnalyze(many, 0, many.Length - 1, ThresholdSet.Relative10_50_90(), out threw);
        Check("missing sample suppresses cycle/jitter results, not just single-edge fallback", !threw && gap != null
            && Field(gap, "NonFiniteSamples") == 1 && gap.CycleCount == 0 && double.IsNaN(gap.MeanFrequencyHz)
            && double.IsNaN(gap.TieRmsSeconds));
        double[] outside = { double.NaN, 0,0,.25,.5,.75,1,1,double.PositiveInfinity };
        var gated = TryAnalyze(outside, 1, 7, ThresholdSet.Relative10_50_90(), out threw);
        Check("non-finite outside selected gate does not poison the gate", !threw && gated != null
            && Field(gated, "ValidSamples") == 7 && Field(gated, "NonFiniteSamples") == 0
            && Math.Abs(gated.MeanRiseSeconds - .0032) < 1e-12);
        // The companion per-cycle analyzer must not make cycles over the
        // same missing samples, with either threshold overload or a ledger.
        double[] deepWave = {0, 1, 1, 0, 0, 1, 1, double.NaN, 0, 1, 1, 0, 0, 1, 1};
        foreach (int mode in new int[] {0, 1, 2})
        {
            DeepMeasureResult d = mode == 0 ? DeepMeasure.Analyze(deepWave, 1000)
                : mode == 1 ? DeepMeasure.AnalyzeWithThresholds(deepWave, 1000, ThresholdSet.Absolute(.1,.5,.9))
                : DeepMeasure.Analyze(deepWave, 1000, new int[] {8});
            FieldInfo vf = typeof(DeepMeasureResult).GetField("ValidSamples");
            FieldInfo nf = typeof(DeepMeasureResult).GetField("NonFiniteSamples");
            Check("DeepMeasure refuses cycles over invalid samples (overload " + mode + ")", vf != null && nf != null
                && (int)vf.GetValue(d) == deepWave.Length - 1 && (int)nf.GetValue(d) == 1
                && d.CycleCount == 0 && d.Cycles.Count == 0 && d.Vmin == 0 && d.Vmax == 1
                && !double.IsNaN(d.Mean) && (mode != 2 || d.SeamCount == 1));
        }
        double[] allBad = {double.NaN, double.PositiveInfinity};
        DeepMeasureResult badDeep = DeepMeasure.Analyze(allBad, 1000);
        Check("DeepMeasure all-invalid block is not a zero-valued measurement", double.IsNaN(badDeep.Mean)
            && double.IsNaN(badDeep.Rms) && double.IsNaN(badDeep.Vmin) && double.IsNaN(badDeep.Vmax));
        bool badLedgerRejected = false;
        try { DeepMeasure.Analyze(deepWave, 1000, new int[] { 8, 8 }); }
        catch (ArgumentException) { badLedgerRejected = true; }
        Check("non-finite input does not bypass seam-ledger validation", badLedgerRejected);
        double[] tone = new double[32768];
        for (int i = 0; i < tone.Length; i++) tone[i] = Math.Sin(2 * Math.PI * 100 * i / 1000.0);
        var validFit = IeeePulseMetrics.AnalyzeSineFit(tone, 1000, 0, tone.Length - 1, 100);
        double[] damaged = (double[])tone.Clone(); damaged[1] = double.NaN; // excluded by the old stride=2 fit
        var badFit = IeeePulseMetrics.AnalyzeSineFit(damaged, 1000, 0, damaged.Length - 1, 100);
        Check("sine fit rejects a gap even when subsampling would skip it", validFit.IsValid && !badFit.IsValid);
        var dualGood = IeeePulseMetrics.AnalyzeDualChannel(tone, tone, 1000, 0, tone.Length - 1, 100);
        var dualPrimary = IeeePulseMetrics.AnalyzeDualChannel(damaged, tone, 1000, 0, tone.Length - 1, 100);
        var dualReference = IeeePulseMetrics.AnalyzeDualChannel(tone, damaged, 1000, 0, tone.Length - 1, 100);
        Check("dual-channel report rejects non-finite values in either input", dualGood.IsValid && !dualPrimary.IsValid && !dualReference.IsValid);
        var dualOutside = IeeePulseMetrics.AnalyzeDualChannel(damaged, tone, 1000, 16, 1023, 100);
        Check("invalid sample outside the dual-channel gate does not poison that gate", dualOutside.IsValid);
        Console.WriteLine("PULSE NON-FINITE: " + pass + " passed / " + fail + " failed (synthetic; no hardware/WPF)");
        return fail == 0 ? 0 : 1;
    }
}
