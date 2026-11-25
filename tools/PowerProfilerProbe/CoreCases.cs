using System;
using Enf.OcsFFT.Core.Power;

// Real Core, with synthetic numeric inputs. No file, WPF or board claim.
internal static class ProfilerCoreChecks
{
    private static int passed, failed;
    private static void Reset() { passed = failed = 0; }
    private static int Finish(out int failures) { failures = failed; return passed; }
    private static void Check(bool value, string name)
    {
        if (value) passed++;
        else { failed++; Console.WriteLine("  [FAIL] profiler Core: " + name); }
    }
    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static bool RefusedWith(Action action, string quantity)
    {
        try { action(); return false; }
        catch (ArgumentException ex) { return ex.Message.IndexOf(quantity, StringComparison.OrdinalIgnoreCase) >= 0; }
    }
    private static bool Near(double actual, double expected, double relative = 1e-10)
    {
        if (double.IsNaN(actual) || double.IsInfinity(actual)) return false;
        if (expected == 0.0) return actual == 0.0;
        return Math.Abs((actual - expected) / expected) <= relative;
    }
    private static PowerBand[] Wide()
    {
        return new[] { new PowerBand("all", -1e200, 1e200) };
    }
    private static PowerProfile One(double value, PowerBand[] bands)
    {
        return PowerProfiler.Analyze(new[] { value }, 1.0, bands, 0.0);
    }

    public static int Integration(out int failures)
    {
        Reset();
        var bands = new[]
        {
            new PowerBand("negative", -0.02, -0.001),
            new PowerBand("low", 0.0, 0.01),
            new PowerBand("high", 0.015, 0.03)
        };
        var values = new[] { 0.0, 0.02, 0.02, 0.5, -0.01, 0.02 };
        PowerProfile profile = PowerProfiler.Analyze(values, 10, bands, 3.3);
        Check(profile.SampleCount == 6 && Near(profile.DurationSeconds, 0.6), "count and duration");
        Check(profile.UnclassifiedCount == 1 && Near(profile.UnclassifiedChargeCoulombs, 0.05), "unclassified charge retained");
        Check(Near(profile.TotalChargeCoulombs, 0.055) && Near(profile.MeanAmps, 0.55 / 6), "total and mean retain signed samples");
        Check(profile.HasEnergy && Near(profile.EnergyJoules, 0.1815), "energy at positive supply");
        Check(profile.Segments.Count == 4 && profile.Segments[1].State == "high"
            && profile.Segments[1].StartIndex == 1 && profile.Segments[1].EndIndexInclusive == 2,
            "unclassified sample splits maximal segments");
        Check(Near(profile.Segments[1].MeanAmps, 0.02) && Near(profile.Segments[2].MeanAmps, -0.01), "segment means are populated and signed");
        PowerProfile negative = PowerProfiler.Analyze(new[] { -1.0 }, 1, Wide(), 2.0);
        Check(negative.HasEnergy && Near(negative.EnergyJoules, -2.0), "negative energy is computed, not suppressed");
        Check(!PowerProfiler.Analyze(new[] { 0.0 }, 1, Wide(), 0.0).HasEnergy, "zero supply disables energy");
        Check(PowerProfiler.Analyze(new[] { 0.0 }, 1, Wide(), 2.0).HasEnergy, "measured zero energy differs from unavailable");
        Check(Refused(delegate { PowerProfiler.Analyze(null, 1, bands, 0); }), "null capture refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new double[0], 1, bands, 0); }), "empty capture refused");
        foreach (double rate in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon })
            Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, rate, Wide(), 0); }), "invalid or unrepresentable sample rate " + rate);
        foreach (double supply in new[] { -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, Wide(), supply); }), "invalid supply " + supply);
        foreach (double sample in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Check(Refused(delegate { PowerProfiler.Analyze(new[] { sample }, 1, Wide(), 0); }), "nonfinite sample refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, null, 0); }), "null bands refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new PowerBand[0], 0); }), "no bands refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new PowerBand[] { null, new PowerBand("x", 0, 2) }, 0); }), "null band before sort refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("  ", 0, 2) }, 0); }), "blank name refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("unclassified", 0, 2) }, 0); }), "reserved name refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("state", 0, 1), new PowerBand(" STATE ", 2, 3) }, 0); }), "duplicate names refused ignoring case and whitespace");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("x", double.NegativeInfinity, 2) }, 0); }), "infinite band refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("x", 0, double.NaN) }, 0); }), "NaN band refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("x", 2, 1) }, 0); }), "reversed band refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1.0 }, 1, new[] { new PowerBand("x", 0, 1), new PowerBand("y", 1, 2) }, 0); }), "touching inclusive bands refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { double.Epsilon }, 10, Wide(), 0); }), "nonzero sample charge underflow refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1e200 }, 1e-200, Wide(), 0); }), "sample charge overflow refused");
        Check(RefusedWith(delegate { PowerProfiler.Analyze(new[] { 1e200, 1e200 }, 1e-108, Wide(), 0); }, "state charge"),
            "state charge sum overflow refused at its source");
        Check(RefusedWith(delegate { PowerProfiler.Analyze(new[] { 1e308, 1e308 }, 1e100,
            new[] { new PowerBand("extreme", 0, double.MaxValue) }, 0); }, "state current sum"),
            "state current sum overflow refused at its source");
        Check(RefusedWith(delegate { PowerProfiler.Analyze(new[] { 0.9e200, 1e200 }, 1e-108,
            new[] { new PowerBand("a", 0, 0.95e200), new PowerBand("b", 0.96e200, 1e200) }, 0); }, "total charge"),
            "total charge across distinct states overflow refused at its source");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 0.0, 0.0 }, 1e-308, Wide(), 0); }), "duration overflow refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { 1e200 }, 1e-108, Wide(), 2); }), "energy overflow refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { double.Epsilon }, 1, Wide(), 0.5); }), "nonzero energy underflow refused");
        Check(Refused(delegate { PowerProfiler.Analyze(new[] { double.Epsilon, 0.0 }, 1, Wide(), 0); }), "nonzero mean underflow refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { 1.0 }, double.Epsilon); }), "shunt overflow refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.Epsilon }, 2.0); }), "shunt underflow refused");
        var transitionBands = new[] { new PowerBand("zero", -0.1, 0.1), new PowerBand("one", 0.9, 1.1) };
        var transitions = new double[PowerProfiler.MaxSegments + 1];
        for (int i = 0; i < transitions.Length; i++) transitions[i] = i % 2;
        var atLimit = new double[PowerProfiler.MaxSegments];
        Array.Copy(transitions, atLimit, atLimit.Length);
        Check(PowerProfiler.Analyze(atLimit, 1, transitionBands, 0).Segments.Count == PowerProfiler.MaxSegments,
            "segment limit is inclusive, without truncation");
        Check(Refused(delegate { PowerProfiler.Analyze(transitions, 1, transitionBands, 0); }),
            "one more segment is refused, not silently truncated");
        for (int exponent = -120; exponent <= 120; exponent += 10)
        {
            double magnitude = Math.Pow(10, exponent);
            PowerProfile p = PowerProfiler.Analyze(new[] { magnitude, -magnitude }, 1, Wide(), 2);
            Check(p.TotalChargeCoulombs == 0.0 && p.MeanAmps == 0.0 && p.HasEnergy
                && p.EnergyJoules == 0.0 && p.Segments.Count == 1 && p.Segments[0].MeanAmps == 0.0,
                "finite signed cancellation, exponent " + exponent);
        }
        return Finish(out failures);
    }

    public static int Battery(out int failures)
    {
        Reset();
        double average = BatteryLife.AverageCurrent(10e-6, 100, 300e-6);
        Check(Near(average, 1.0347222222222223e-5), "battery average golden");
        Check(Near(BatteryLife.EstimateDays(1000, average), 4026.8456375838928), "battery life golden");
        Check(BatteryLife.AverageCurrent(0, 0, 0) == 0.0, "zero event model average is zero");
        Check(Refused(delegate { BatteryLife.EstimateDays(1000, 0); }), "zero average has no finite life estimate");
        foreach (double bad in new[] { -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(Refused(delegate { BatteryLife.AverageCurrent(bad, 1, 1); }), "invalid sleep refused");
            Check(Refused(delegate { BatteryLife.AverageCurrent(0, bad, 0); }), "invalid events refused even when charge is zero");
            Check(Refused(delegate { BatteryLife.AverageCurrent(0, 0, bad); }), "invalid charge refused even when events are zero");
            Check(Refused(delegate { BatteryLife.EstimateDays(bad, 1); }), "invalid capacity refused");
            Check(Refused(delegate { BatteryLife.EstimateDays(1, bad); }), "invalid average refused");
        }
        Check(Refused(delegate { BatteryLife.AverageCurrent(0, 1e200, 1e200); }), "daily charge overflow refused");
        Check(Refused(delegate { BatteryLife.AverageCurrent(0, double.Epsilon, 0.5); }), "daily charge underflow refused");
        Check(Refused(delegate { BatteryLife.AverageCurrent(0, 1, double.Epsilon); }), "event average underflow refused");
        Check(RefusedWith(delegate { BatteryLife.AverageCurrent(double.MaxValue, 1, 1e308); }, "average current"),
            "average sum overflow refused after finite intermediate values");
        Check(Refused(delegate { BatteryLife.EstimateDays(1000, 1e308); }), "daily battery charge overflow is not false zero life");
        Check(Refused(delegate { BatteryLife.EstimateDays(double.Epsilon, 1); }), "life underflow refused");
        Check(Refused(delegate { BatteryLife.EstimateDays(1, double.Epsilon); }), "life overflow refused");
        Check(Refused(delegate { BatteryLife.EstimateDays(double.MaxValue, 1); }), "capacity conversion overflow refused");
        for (int k = 1; k <= 20; k++)
        {
            double sleep = k * 0.00001, events = k * 2, charge = k * 0.001, capacity = 100 * k;
            double expected = sleep + events * charge / 86400.0;
            Check(Near(BatteryLife.AverageCurrent(sleep, events, charge), expected), "finite event model " + k);
            Check(Near(BatteryLife.EstimateDays(capacity, expected), capacity * 3.6 / (expected * 86400.0)), "finite life " + k);
        }
        return Finish(out failures);
    }

    public static int Compare(out int failures)
    {
        Reset();
        var b = new[] { new PowerBand("state", 0, 2) };
        var baseline = One(1.0, b); var candidate = One(1.25, b);
        PowerCompareResult result = PowerCompare.Compare(baseline, candidate, 25);
        Check(result.ComparisonComplete && result.OverallPassed && result.Rows.Count == 1
            && result.Rows[0].IsComparable && result.Rows[0].Pass && Near(result.Rows[0].DeltaPercent, 25), "inclusive tolerance and complete coverage");
        result = PowerCompare.Compare(baseline, candidate, 24);
        Check(result.ComparisonComplete && !result.OverallPassed && !result.Rows[0].Pass, "increase beyond tolerance is regression");
        result = PowerCompare.Compare(candidate, baseline, 0);
        Check(result.ComparisonComplete && result.OverallPassed && result.Rows[0].DeltaPercent < 0, "lower nonnegative mean passes");
        result = PowerCompare.Compare(One(0, b), One(1, b), 1000);
        Check(result.ComparisonComplete && !result.OverallPassed && result.Rows[0].IsComparable
            && double.IsPositiveInfinity(result.Rows[0].DeltaPercent), "positive vs zero is unbounded regression");
        result = PowerCompare.Compare(One(0, b), One(0, b), 0);
        Check(result.ComparisonComplete && result.OverallPassed && result.Rows[0].DeltaPercent == 0, "zero vs zero is comparable");
        var enormous = new[] { new PowerBand("huge", 0, 1e200) };
        result = PowerCompare.Compare(One(1e-150, enormous), One(1e200, enormous), double.MaxValue);
        Check(result.ComparisonComplete && !result.OverallPassed && double.IsPositiveInfinity(result.Rows[0].DeltaPercent),
            "finite increase beyond representable percent remains a regression");
        var signed = new[] { new PowerBand("signed", -3, 3) };
        result = PowerCompare.Compare(One(-2, signed), One(-1, signed), 20);
        Check(!result.ComparisonComplete && !result.OverallPassed && !result.Rows[0].IsComparable
            && double.IsNaN(result.Rows[0].DeltaPercent), "negative means are n/m, never false PASS");
        result = PowerCompare.Compare(One(1, signed), One(-1, signed), 20);
        Check(!result.ComparisonComplete && !result.OverallPassed && !result.Rows[0].IsComparable, "negative candidate is not judged");
        result = PowerCompare.Compare(One(3, b), One(4, b), 20);
        Check(!result.ComparisonComplete && !result.OverallPassed && result.Rows.Count == 0
            && result.HasUnclassifiedSamples, "two completely unclassified captures cannot pass");
        var partial = PowerProfiler.Analyze(new[] { 1.0, 3.0 }, 1, b, 0);
        result = PowerCompare.Compare(partial, baseline, 0);
        Check(result.HasUnclassifiedSamples && !result.OverallPassed, "partial classification blocks overall PASS");
        result = PowerCompare.Compare(baseline, One(1, new[] { new PowerBand("state", 0, 3) }), 0);
        Check(!result.BandDefinitionsMatch && !result.ComparisonComplete && !result.OverallPassed
            && !result.Rows[0].IsComparable, "same name with changed bounds is n/m");
        var extraBand = new[] { new PowerBand("state", 0, 2), new PowerBand("unused", 3, 4) };
        result = PowerCompare.Compare(baseline, One(1, extraBand), 0);
        Check(!result.BandDefinitionsMatch && !result.OverallPassed && result.Rows[0].IsComparable,
            "an unused changed band makes the overall result incomplete");
        var both = new[] { new PowerBand("a", 0, 1), new PowerBand("b", 2, 3) };
        result = PowerCompare.Compare(One(0.5, both), One(2.5, both), 0);
        Check(result.BaselineOnlyStates == 1 && result.CandidateOnlyStates == 1 && !result.OverallPassed,
            "one-sided states make comparison incomplete");
        result = PowerCompare.Compare(One(0.5, both), One(0.5, new[] { new PowerBand("b", 2, 3), new PowerBand("a", 0, 1) }), 0);
        Check(result.BandDefinitionsMatch && result.OverallPassed, "band declaration order does not affect comparison");
        var mutable = new[] { new PowerBand("state", 0, 2) };
        var snap = One(1, mutable); mutable[0].MaxAmps = 3;
        result = PowerCompare.Compare(snap, One(1, b), 0);
        Check(result.BandDefinitionsMatch && result.OverallPassed, "input band objects copied at analysis time");
        var fake = new PowerProfile { SampleCount = 1 };
        fake.States.Add(new PowerStateStats { State = "state", SampleCount = 1, MeanAmps = 1 });
        result = PowerCompare.Compare(fake, baseline, 0);
        Check(!result.BandDefinitionsMatch && !result.OverallPassed && !result.Rows[0].IsComparable,
            "an invented profile without band snapshot cannot pass");
        fake.SampleCount = 2;
        Check(Refused(delegate { PowerCompare.Compare(fake, baseline, 0); }), "inconsistent sample coverage refused");
        var damaged = One(1, b); damaged.States[0].MeanAmps = double.NaN;
        result = PowerCompare.Compare(baseline, damaged, 0);
        Check(!result.ComparisonComplete && !result.OverallPassed && !result.Rows[0].IsComparable, "nonfinite state mean n/m");
        foreach (double bad in new[] { -1.0, double.NaN, double.PositiveInfinity })
            Check(Refused(delegate { PowerCompare.Compare(baseline, candidate, bad); }), "invalid tolerance refused");
        var dutyBands = new[] { new PowerBand("sleep", 0, 0.01), new PowerBand("active", 0.1, 0.3) };
        var lowDuty = PowerProfiler.Analyze(new[] { 0.001, 0.2, 0.001, 0.001 }, 1, dutyBands, 0);
        var highDuty = PowerProfiler.Analyze(new[] { 0.001, 0.2, 0.2, 0.2 }, 1, dutyBands, 0);
        result = PowerCompare.Compare(lowDuty, highDuty, 1e-10);
        Check(result.OverallPassed && highDuty.MeanAmps > lowDuty.MeanAmps,
            "limitation: state-mean PASS does not judge duty cycle or total mean");
        return Finish(out failures);
    }
}
