using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Signals;

internal static class PolyPhaseCoreChecks
{
    private static int passed, failed;
    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] poly power core: " + name); }
    }
    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static bool Finite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
    private static bool Near(double actual, double expected, double tolerance = 1e-8)
    {
        return Finite(actual) && Math.Abs(actual - expected) <= tolerance * Math.Max(1.0, Math.Abs(expected));
    }
    internal static CaptureData Capture(double[] values, double fs)
    {
        return new CaptureData { Samples = values, SampleRateHz = fs, CreatedUtc = DateTime.UtcNow,
            SourceType = "synthetic", SourceParams = new Dictionary<string, object>() };
    }
    private static double[] Sine(int n, double cycles, double amplitude, double phase)
    {
        var x = new double[n];
        for (int k = 0; k < n; k++) x[k] = amplitude * Math.Sin(2 * Math.PI * cycles * k / n + phase);
        return x;
    }
    private static double[] Constant(int n, double value)
    {
        var x = new double[n]; for (int k = 0; k < n; k++) x[k] = value; return x;
    }
    public static int Run(out int failures)
    {
        passed = failed = 0;
        const int n = 512; const double fs = 5120;
        double[] va = Sine(n, 8, 1, 0), vb = Sine(n, 8, 1, -2 * Math.PI / 3),
            vc = Sine(n, 8, 1, 2 * Math.PI / 3), zeros = new double[n], dc = Constant(n, 1);
        var set = new CaptureData[8];
        for (int k = 0; k < set.Length; k++) set[k] = Capture(va, fs);
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(false, set); }), "set requires explicit alignment acknowledgement");
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, (CaptureData[])null); }), "null set refused");
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, set[0]); }), "single source is not an aligned set");
        PowerCaptureGuard.ValidateAlignedSet(true, set); Check(true, "clean synthetic set accepted only conditionally");
        for (int k = 0; k < set.Length; k++)
        {
            int slot = k; var altered = (CaptureData[])set.Clone();
            altered[slot] = Capture(va, fs + 0.0000000005);
            Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, altered); }), "every rate position is checked: " + slot);
            altered = (CaptureData[])set.Clone(); altered[slot] = Capture(new double[n / 2], fs);
            Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, altered); }), "every count position is checked: " + slot);
            altered = (CaptureData[])set.Clone(); altered[slot] = Capture(va, fs);
            altered[slot].Gaps = new[] { new CaptureGap(0, 2) }; altered[slot].GapsTotalMissing = 2;
            Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, altered); }), "every reported gap position is refused: " + slot);
        }
        var broken = (CaptureData[])set.Clone(); broken[4] = null;
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, broken); }), "null capture refused");
        broken[4] = Capture(va, fs); broken[4].Recovered = true;
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, broken); }), "unverified recovery refused");
        broken[4] = Capture(va, fs); broken[4].GapsTruncated = true;
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, broken); }), "truncated gap ledger refused");
        broken[4] = Capture(va, fs);
        broken[4].Provenance = new AcquisitionProvenance(1, fs, fs, WireFamily.MinMax, 2, AcquireMode.Sample, 12, 1, 0);
        Check(Refused(delegate { PowerCaptureGuard.ValidateAlignedSet(true, broken); }), "non-RAW representation refused");

        var zeroSequence = PolyPhaseAnalysis.Analyze(va, vb, vc, va, va, va, fs, 10);
        Check(zeroSequence.HasPhaseAReference && zeroSequence.SequenceOrder == "unknown"
            && zeroSequence.I0Rms > 0.7 && zeroSequence.I1Rms < 1e-12 && zeroSequence.I2Rms < 1e-12
            && double.IsNaN(zeroSequence.UnbalancePercent), "zero-sequence current does not invent ACB order");
        var tiedSequence = PolyPhaseAnalysis.Analyze(va, vb, vc, va, zeros, zeros, fs, 10);
        Check(tiedSequence.HasPhaseAReference && tiedSequence.I1Rms > 1e-12
            && Near(tiedSequence.I1Rms, tiedSequence.I2Rms) && tiedSequence.SequenceOrder == "unknown",
            "equal positive and negative components do not invent a dominant phase order");
        var noReference = PolyPhaseAnalysis.Analyze(zeros, vb, vc, va, vb, vc, fs, 10);
        Check(!noReference.HasPhaseAReference && noReference.SequenceOrder == "unknown"
            && double.IsNaN(noReference.UnbalancePercent), "no phase-A voltage reference is explicitly marked unavailable");
        var tinyReference = new double[n];
        for (int k = 0; k < n; k++) tinyReference[k] = 1.0 + 1e-12 * Math.Sin(2 * Math.PI * 8 * k / n);
        var belowFloor = PolyPhaseAnalysis.Analyze(tinyReference, vb, vc, va, vb, vc, fs, 10);
        Check(belowFloor.FundamentalHz > 0 && !belowFloor.HasPhaseAReference
            && double.IsNaN(belowFloor.UnbalancePercent), "a spectral peak below the voltage-reference floor is not a usable reference");
        var nyquist = new double[n]; for (int k = 0; k < n; k++) nyquist[k] = (k & 1) == 0 ? 1 : -1;
        var edge = PolyPhaseAnalysis.Analyze(nyquist, nyquist, nyquist, nyquist, nyquist, nyquist, fs, 1);
        Check(!edge.HasPhaseAReference && double.IsNaN(edge.UnbalancePercent), "Nyquist cannot become an ordinary sequence reference");
        var highV = Sine(n, 120, 1, 0); var highB = Sine(n, 120, 1, -2 * Math.PI / 3);
        var highC = Sine(n, 120, 1, 2 * Math.PI / 3);
        PolyPhaseMetrics extremeRate = null;
        try { extremeRate = PolyPhaseAnalysis.Analyze(highV, highB, highC, highV, highB, highC, double.MaxValue, 1); }
        catch (ArgumentException) { }
        Check(extremeRate != null && extremeRate.HasPhaseAReference && Finite(extremeRate.IdRms) && Finite(extremeRate.IqRms)
            && Near(extremeRate.IdRms, 1 / Math.Sqrt(2)) && Math.Abs(extremeRate.IqRms) < 1e-8,
            "finite extreme sample rate does not overflow the phase angle");

        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            double[] input = Constant(n, 1); input[17] = bad;
            Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(input, dc, va, va, fs, 10); }), "non-finite DC input refused");
        }
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(Constant(n, double.MaxValue), Constant(n, 2), va, va, fs, 10); }),
            "DC product overflow refused");
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(Constant(n, double.MaxValue / 2), dc, va, va, fs, 10); }),
            "DC accumulation overflow refused");
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(Constant(n, double.Epsilon), Constant(n, 0.5), va, va, fs, 10); }),
            "DC product underflow to zero refused");
        var mixedDc = Constant(n, 1); var mixedCurrent = Constant(n, 1);
        mixedDc[17] = double.Epsilon; mixedCurrent[17] = 0.5;
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(mixedDc, mixedCurrent, va, va, fs, 10); }),
            "one nonzero DC product underflow is not hidden by other samples");
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(Constant(n, 1e-308), dc, va, va, fs, 10); }),
            "unrepresentable efficiency ratio overflow refused");
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(Constant(n, 1e-307), dc, va, va, fs, 10); }),
            "finite ratio whose percent would overflow is refused");
        var tinyAc = Sine(n, 8, 1e-100, 0);
        Check(Refused(delegate { EfficiencyAnalysis.Measure2V2I(new[] { 1e300 }, new[] { 1.0 }, tinyAc, tinyAc, fs, 10); }),
            "nonzero efficiency ratio underflow refused");
        var normal = EfficiencyAnalysis.Measure2V2I(dc, dc, va, va, fs, 10);
        Check(Near(normal.PinW, 1) && Near(normal.PoutW, 0.5) && Near(normal.LossW, 0.5)
            && Near(normal.EfficiencyPercent, 50) && !normal.OverUnity, "ordinary DC-to-AC efficiency is preserved");
        var neg = EfficiencyAnalysis.Measure2V2I(dc, dc, va, Sine(n, 8, 1, Math.PI), fs, 10);
        Check(neg.PoutW < 0 && neg.EfficiencyPercent < 0 && !neg.OverUnity,
            "finite reverse power remains visible rather than clamped");

        // Independent closed-form cycle-complete phasors, not a synchronization claim.
        var random = new Random(73402);
        for (int k = 0; k < 100; k++)
        {
            int cycles = 3 + random.Next(40); double av = 0.2 + 3 * random.NextDouble();
            double ai = 0.2 + 3 * random.NextDouble(); double lag = -0.9 + 1.8 * random.NextDouble();
            double[] a = Sine(n, cycles, av, 0), b = Sine(n, cycles, av, -2 * Math.PI / 3), c = Sine(n, cycles, av, 2 * Math.PI / 3);
            double[] ia = Sine(n, cycles, ai, -lag), ib = Sine(n, cycles, ai, -2 * Math.PI / 3 - lag), ic = Sine(n, cycles, ai, 2 * Math.PI / 3 - lag);
            PolyPhaseMetrics m = PolyPhaseAnalysis.Analyze(a, b, c, ia, ib, ic, fs, 10);
            double iRms = ai / Math.Sqrt(2.0); double totalP = 1.5 * av * ai * Math.Cos(lag);
            Check(m.HasPhaseAReference && m.SequenceOrder == "ABC" && Near(m.TotalActiveW, totalP)
                && Near(m.I1Rms, iRms) && m.I2Rms < 1e-8 && m.I0Rms < 1e-8
                && Near(m.IdRms, iRms * Math.Cos(lag)) && Near(m.IqRms, -iRms * Math.Sin(lag)),
                "analytic balanced three-phase case " + k);
            PolyPhaseMetrics reversed = PolyPhaseAnalysis.Analyze(a, b, c, ia, ic, ib, fs, 10);
            Check(reversed.HasPhaseAReference && reversed.SequenceOrder == "ACB"
                && reversed.I1Rms < 1e-8 && Near(reversed.I2Rms, iRms) && reversed.I0Rms < 1e-8,
                "analytic reversed-current sequence case " + k);
            if (k < 10)
            {
                EfficiencyResult e = EfficiencyAnalysis.Measure3V3I(a, ia, a, b, c, ia, ib, ic, fs, 10);
                Check(Near(e.PinW, 0.5 * av * ai * Math.Cos(lag)) && Near(e.PoutW, totalP)
                    && Near(e.EfficiencyPercent, 300) && e.OverUnity,
                    "analytic three-phase efficiency case " + k);
            }
        }
        failures = failed;
        return passed;
    }
}
