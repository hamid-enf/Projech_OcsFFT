using System;
using System.IO;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

// Synthetic inputs against real Core; no physical or WPF claims.
internal static class SwitchingCoreChecks
{
    private static int passed, failed;
    private static void Reset() { passed = failed = 0; }
    private static int Finish(out int failures) { failures = failed; return passed; }
    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] switching Core: " + name); }
    }
    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static bool Near(double a, double b)
    {
        return !double.IsNaN(a) && !double.IsInfinity(a)
            && Math.Abs(a - b) <= 1e-12 * Math.Max(1.0, Math.Abs(b));
    }
    private static SwitchingSampleWindow W(int first, int last) { return new SwitchingSampleWindow(first, last); }
    private static double[] Ones(int n)
    {
        var a = new double[n]; for (int i = 0; i < n; i++) a[i] = 1.0; return a;
    }

    public static int Windows(out int failures)
    {
        Reset();
        var v = new double[] { 0, 2, 4, 6, 8, 10, 12, 14 };
        var i = Ones(v.Length);
        var window = SwitchingPowerAnalysis.IntegrateWindow(v, i, 2, W(0, 7));
        Check(window.FirstIndex == 0 && window.LastIndex == 7 && Near(window.DurationSeconds, 3.5),
            "inclusive sample instants have N-1 intervals");
        Check(Near(window.SignedEnergyJoules, 24.5), "power trapezoid is not N/fs times block mean");
        Check(window.MinimumSampledPowerWatts == 0 && window.MaximumSampledPowerWatts == 14,
            "sampled extrema include both endpoints");
        Check(!window.HasNegativeSampledPower, "nonnegative samples not flagged negative");
        window = SwitchingPowerAnalysis.IntegrateWindow(v, i, 2, W(1, 2));
        Check(Near(window.DurationSeconds, 0.5) && Near(window.SignedEnergyJoules, 1.5), "minimum two-sample interval");
        Check(Refused(delegate { W(-1, 2); }), "negative start refused");
        Check(Refused(delegate { W(2, 2); }), "zero-width window refused");
        Check(Refused(delegate { W(3, 2); }), "reversed window refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(v, i, 2, null); }), "null window refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(v, i, 2, W(0, 8)); }), "last index past length refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(null, i, 2, W(0, 2)); }), "missing voltage refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(v, null, 2, W(0, 2)); }), "missing current refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(v, new double[7], 2, W(0, 2)); }), "unequal array lengths refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new double[1], new double[1], 2, W(0, 1)); }), "one sample has no interval");
        foreach (double rate in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon })
            Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(v, i, rate, W(0, 1)); }), "invalid or unrepresentable sample interval");
        var outside = (double[])v.Clone(); outside[7] = double.NaN;
        Check(Near(SwitchingPowerAnalysis.IntegrateWindow(outside, i, 2, W(0, 2)).SignedEnergyJoules, 2.0),
            "nonfinite samples outside the selected interval are not inspected");
        outside[1] = double.NaN;
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(outside, i, 2, W(0, 2)); }),
            "nonfinite selected sample is refused");
        return Finish(out failures);
    }

    public static int Numeric(out int failures)
    {
        Reset();
        var ones = Ones(4);
        var signed = new double[] { 2e16, 0, 1, -2e16 };
        var result = SwitchingPowerAnalysis.IntegrateWindow(ones, signed, 1, W(0, 3));
        Check(result.SignedEnergyJoules == 1.0, "compensation retains a small contribution across large cancellation");
        Check(result.HasNegativeSampledPower && result.MinimumSampledPowerWatts == -2e16
            && result.MaximumSampledPowerWatts == 2e16, "signed sampled power is not clamped");
        var extrema = SwitchingPowerAnalysis.IntegrateWindow(Ones(4), new[] { 1.0, -3, 5, 2 }, 1, W(0, 3));
        Check(extrema.MinimumSampledPowerWatts == -3 && extrema.MaximumSampledPowerWatts == 5,
            "minimum and maximum include interior samples, not only the first endpoint");
        result = SwitchingPowerAnalysis.IntegrateWindow(new double[] { 1, 1 }, new double[] { -2, -2 }, 2, W(0, 1));
        Check(Near(result.SignedEnergyJoules, -1) && result.HasNegativeSampledPower, "negative energy remains signed");
        result = SwitchingPowerAnalysis.IntegrateWindow(new double[] { 0, 0 }, new double[] { 0, 0 }, 1, W(0, 1));
        Check(result.SignedEnergyJoules == 0 && !result.HasNegativeSampledPower, "true zero remains valid");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { 1e200, 1e200 }, new[] { 1e200, 1e200 }, 1, W(0, 1)); }), "power product overflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { double.Epsilon, double.Epsilon }, new[] { 0.5, 0.5 }, 1, W(0, 1)); }), "nonzero power product underflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { double.Epsilon, double.Epsilon }, new[] { 1.0, 1.0 }, 1, W(0, 1)); }), "endpoint weighting underflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { 1e308, 1e308, 1e308 }, Ones(3), 1, W(0, 2)); }), "weighted power sum overflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { 1e-250, 1e-250 }, Ones(2), 1e100, W(0, 1)); }), "nonzero energy underflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { 1e200, 1e200 }, Ones(2), 1e-200, W(0, 1)); }), "energy overflow refused");
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(new[] { 1.0, bad }, Ones(2), 1, W(0, 1)); }), "nonfinite selected V refused");
            Check(Refused(delegate { SwitchingPowerAnalysis.IntegrateWindow(Ones(2), new[] { bad, 1.0 }, 1, W(0, 1)); }), "nonfinite selected I refused");
        }
        for (int k = -100; k <= 100; k += 10)
        {
            double scale = Math.Pow(10, k);
            result = SwitchingPowerAnalysis.IntegrateWindow(new[] { scale, scale, scale }, new[] { 1.0, 1.0, 1.0 }, 2, W(0, 2));
            Check(result.SignedEnergyJoules != 0 && Math.Abs(result.SignedEnergyJoules / scale - 1) < 1e-12,
                "finite scale retained, exponent " + k);
        }
        return Finish(out failures);
    }

    public static int Events(out int failures)
    {
        Reset();
        var v = new double[] { 0, 2, 4, 6, 8, 10, 12, 14 }; var i = Ones(v.Length);
        var result = SwitchingPowerAnalysis.Analyze(v, i, 2, W(4, 7), W(0, 4), null);
        Check(Near(result.OnWindow.SignedEnergyJoules, 16.5) && Near(result.OffWindow.SignedEnergyJoules, 8),
            "on may occur after off; labels do not infer edges");
        Check(Near(result.SumSignedEnergyJoules, 24.5), "windows sharing a single endpoint do not double-count an interval");
        Check(!result.AssumedFrequencyHz.HasValue && !result.EstimatedRepeatedPowerWatts.HasValue,
            "no frequency means no repeated-event power estimate");
        result = SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 2), W(5, 7), 100);
        Check(Near(result.SumSignedEnergyJoules, 14) && Near(result.EstimatedRepeatedPowerWatts.Value, 1400),
            "explicit frequency multiplies only the two selected energies");
        result = SwitchingPowerAnalysis.Analyze(Ones(5), new[] { -2.0, -2.0, 0.0, 4.0, 4.0 }, 1, W(0, 1), W(3, 4), 5);
        Check(result.OnWindow.HasNegativeSampledPower && Near(result.OnWindow.SignedEnergyJoules, -2)
            && Near(result.OffWindow.SignedEnergyJoules, 4) && Near(result.EstimatedRepeatedPowerWatts.Value, 10),
            "signed event energy and signed estimate are retained");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 3), W(2, 4), null); }), "partial overlap refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(2, 4), W(0, 3), null); }), "overlap refused in reverse label order");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 3), W(0, 3), null); }), "identical windows refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, null, W(0, 2), null); }), "missing on window refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 2), null, null); }), "missing off window refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 2), W(6, 8), null); }), "off window beyond array refused");
        foreach (double bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(v, i, 2, W(0, 2), W(5, 7), bad); }), "invalid assumed repetition frequency refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(Ones(4), new[] { 1e308, 1e308, 1e308, 1e308 }, 1, W(0, 1), W(2, 3), null); }),
            "two representable event energies cannot overflow in their sum");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(Ones(4), Ones(4), 1, W(0, 1), W(2, 3), 1e308); }),
            "repetition estimate overflow refused");
        Check(Refused(delegate { SwitchingPowerAnalysis.Analyze(Ones(4), new[] { 1e-250, 1e-250, 1e-250, 1e-250 }, 1, W(0, 1), W(2, 3), 1e-100); }),
            "nonzero repetition estimate underflow refused");
        return Finish(out failures);
    }

    public static int Captures(string scratch, out int failures)
    {
        Reset();
        double[] v = { 0, 2, 4, 6, 8, 10, 12, 14 }, i = Ones(8);
        string vp = Path.Combine(scratch, "switch-v.enfcap"), ip = Path.Combine(scratch, "switch-i.enfcap");
        CaptureFile.Save(vp, PowerGuardChecks.Capture(v, 2));
        CaptureFile.Save(ip, PowerGuardChecks.Capture(i, 2));
        CaptureData vc = CaptureFile.Load(vp), ic = CaptureFile.Load(ip);
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, ic, "", false, W(4, 7), W(0, 4), null); }),
            "separate-file timing requires explicit acknowledgement");
        var result = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, ic, "", true, W(4, 7), W(0, 4), null);
        Check(Near(result.SumSignedEnergyJoules, 24.5) && result.LegacyProvenanceAssumed && !result.ContainsInterruptedPrefix,
            "checksummed legacy synthetic captures report the assumed provenance");
        result = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, ic, "2", true, W(4, 7), W(0, 4), null);
        Check(Near(result.SumSignedEnergyJoules, 12.25) && ic.Samples[0] == 1 && ic.Samples[7] == 1,
            "current shunt converts selected samples without mutating the capture");
        foreach (string bad in new[] { "garbage", "0", "-1", "NaN", "Infinity", "1e-500", "1,2" })
            Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, ic, bad, true, W(4, 7), W(0, 4), null); }),
                "nonblank invalid shunt refused");
        var wrongRate = PowerGuardChecks.Capture(i, 2.0000000005);
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, wrongRate, "", true, W(4, 7), W(0, 4), null); }),
            "unequal recorded rates are not guessed into alignment");
        var wrongCount = PowerGuardChecks.Capture(Ones(9), 2);
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, wrongCount, "", true, W(4, 7), W(0, 4), null); }),
            "unequal recorded lengths refused");
        var gapped = PowerGuardChecks.Capture(i, 2); gapped.Gaps = new[] { new CaptureGap(4, 1) }; gapped.GapsTotalMissing = 1;
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, gapped, "", true, W(4, 7), W(0, 4), null); }),
            "a known gap is refused even at a selected endpoint");
        var gapOutside = PowerGuardChecks.Capture(i, 2); gapOutside.Gaps = new[] { new CaptureGap(7, 1) }; gapOutside.GapsTotalMissing = 1;
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, gapOutside, "", true, W(0, 1), W(2, 3), null); }),
            "a known gap elsewhere in the same file is conservatively refused");
        var rawMismatch = PowerGuardChecks.Capture(i, 2); rawMismatch.SourceParams["gaps_total_missing"] = 1L;
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, rawMismatch, "", true, W(4, 7), W(0, 4), null); }),
            "inconsistent raw and typed gap metadata is refused");
        var tinyShuntSample = PowerGuardChecks.Capture(new[] { double.Epsilon, double.Epsilon, double.Epsilon, double.Epsilon }, 1);
        var fourVolts = PowerGuardChecks.Capture(Ones(4), 1);
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(fourVolts, tinyShuntSample, "2", true, W(0, 1), W(2, 3), null); }),
            "nonzero shunt conversion underflow is refused");
        var truncated = PowerGuardChecks.Capture(i, 2); truncated.Gaps = new[] { new CaptureGap(4, 1) };
        truncated.GapsTotalMissing = 2; truncated.GapsTruncated = true;
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, truncated, "", true, W(4, 7), W(0, 4), null); }),
            "truncated loss ledger refused");
        var recovered = PowerGuardChecks.Capture(i, 2); recovered.Recovered = true;
        Check(Refused(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, recovered, "", true, W(4, 7), W(0, 4), null); }),
            "recovered unverified source refused");
        ic.Interrupted = true;
        result = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(vc, ic, "", true, W(4, 7), W(0, 4), null);
        Check(result.ContainsInterruptedPrefix, "interrupted stored prefix remains explicitly flagged");
        byte[] bytes = File.ReadAllBytes(ip); bytes[bytes.Length - 1] ^= 1;
        string corrupt = Path.Combine(scratch, "switch-corrupt.enfcap"); File.WriteAllBytes(corrupt, bytes);
        bool checksumRefused = false;
        try { CaptureFile.Load(corrupt); }
        catch (InvalidDataException ex) { checksumRefused = ex.Message.IndexOf("checksum", StringComparison.OrdinalIgnoreCase) >= 0; }
        Check(checksumRefused, "the real file loader refuses a corrupted payload before analysis");
        return Finish(out failures);
    }
}
