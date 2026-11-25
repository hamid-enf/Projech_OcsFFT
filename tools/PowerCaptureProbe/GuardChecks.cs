using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Signals;

internal static class PowerGuardChecks
{
    private static int passed, failed;
    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] power guard: " + name); }
    }
    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static bool Near(double x, double expected, double tolerance)
    {
        return !double.IsNaN(x) && !double.IsInfinity(x)
            && Math.Abs(x - expected) <= tolerance * Math.Max(1.0, Math.Abs(expected));
    }
    internal static CaptureData Capture(double[] values, double fs)
    {
        return new CaptureData { Samples = values, SampleRateHz = fs, CreatedUtc = DateTime.UtcNow,
            SourceType = "synthetic", SourceParams = new Dictionary<string, object>() };
    }
    private static double[] Sine(int n, double amplitude, double phase)
    {
        var result = new double[n];
        for (int i = 0; i < n; i++) result[i] = amplitude * Math.Sin(2 * Math.PI * 8 * i / n + phase);
        return result;
    }
    public static int Run(string scratch, out int failures)
    {
        passed = failed = 0;
        const int n = 512;
        const double fs = 5120;
        var v = Capture(Sine(n, 1, 0), fs);
        var i = Capture(Sine(n, 1, 0), fs);
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(null); }), "null source refused");
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(Capture(new double[0], fs)); }), "empty source refused");
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(Capture(null, fs)); }), "missing samples refused");
        foreach (double bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
        {
            CaptureData source = Capture(v.Samples, bad);
            Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(source); }), "invalid source rate refused");
        }
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(v, i, "", false, 20); }),
            "separate-file alignment must be explicitly assumed");
        PowerMetrics reference = PowerCaptureGuard.AnalyzeAssumingAligned(v, i, "", true, 20);
        Check(Near(reference.ActiveW, 0.5, 1e-10) && Near(reference.PowerFactor, 1, 1e-10),
            "clean legacy synthetic pair is conditional and numerically usable");
        i.Interrupted = true;
        Check(Near(PowerCaptureGuard.AnalyzeAssumingAligned(v, i, "", true, 20).ActiveW, 0.5, 1e-10),
            "a verified interrupted prefix can be analyzed conditionally");
        i.Interrupted = false;
        foreach (long index in new long[] { 0, 1, 100, n })
        {
            var gapped = Capture(i.Samples, fs);
            gapped.Gaps = new[] { new CaptureGap(index, 3) };
            gapped.GapsTotalMissing = 3;
            Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(gapped); }), "every known seam is refused, including endpoints");
        }
        var incomplete = Capture(i.Samples, fs); incomplete.GapsTruncated = true;
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(incomplete); }), "truncated ledger refused");
        var recovered = Capture(i.Samples, fs); recovered.Recovered = true;
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(recovered); }), "checksum-unverified recovery refused");
        var mismatch = Capture(i.Samples, fs); mismatch.GapsTotalMissing = 2;
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(mismatch); }), "typed loss total without entries refused");
        var rawOnly = Capture(i.Samples, fs);
        rawOnly.SourceParams["gaps"] = new object[] { new object[] { 2L, 1L } };
        rawOnly.SourceParams["gaps_total_missing"] = 1L;
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(rawOnly); }), "raw and typed ledgers must agree");
        var badOrder = Capture(i.Samples, fs);
        badOrder.Gaps = new[] { new CaptureGap(20, 1), new CaptureGap(10, 1) };
        badOrder.GapsTotalMissing = 2;
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(badOrder); }), "unordered gap indices refused");
        var raw = Capture(i.Samples, fs); raw.Provenance = AcquisitionProvenance.AssumedRaw(fs, fs);
        PowerCaptureGuard.ValidateCapture(raw); Check(true, "eligible RAW metadata accepted as metadata, not calibration proof");
        var nonraw = Capture(i.Samples, fs);
        nonraw.Provenance = new AcquisitionProvenance(1, fs, fs, WireFamily.MinMax, 2, AcquireMode.Sample, 12, 1, 0);
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(nonraw); }), "min/max representation refused");
        var badRate = Capture(i.Samples, fs);
        badRate.Provenance = AcquisitionProvenance.AssumedRaw(fs + 1, fs + 1);
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(badRate); }), "provenance/sample rate mismatch refused");
        var badEnum = Capture(i.Samples, fs);
        badEnum.Provenance = new AcquisitionProvenance(1, fs, fs, (WireFamily)999, 1, AcquireMode.Sample, 12, 1, 0);
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(badEnum); }), "unknown provenance refused");
        var different = Capture(i.Samples, fs + 0.0000000005);
        Check(different.SampleRateHz != fs && Math.Abs(different.SampleRateHz - fs) < 1e-9
            && Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(v, different, "", true, 20); }),
            "distinct rates that previously fell within the fixed epsilon are refused");
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(v, Capture(new double[n / 2], fs), "", true, 20); }),
            "unequal counts are refused");
        foreach (string text in new[] { "0", "-1", "garbage", "NaN", "Infinity", "1e9999", "1,5" })
        {
            string bad = text;
            Check(Refused(delegate { PowerCaptureGuard.ParseOptionalPositive(bad, "test"); }), "invalid explicit setting refused: " + bad);
        }
        Check(PowerCaptureGuard.ParseOptionalPositive(null, "test") == 0
            && PowerCaptureGuard.ParseOptionalPositive("  ", "test") == 0
            && PowerCaptureGuard.ParseOptionalPositive(" 1.25e-3 ", "test") == 0.00125,
            "blank is explicit no-shunt and invariant scientific notation is accepted");
        Check(Near(PowerCaptureGuard.AnalyzeAssumingAligned(v, i, "2", true, 20).ActiveW, 0.25, 1e-10),
            "shunt converts V/R before analysis");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.PositiveInfinity }, 1); }), "infinite shunt input refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.NegativeInfinity }, 1); }), "negative infinite shunt input refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.NaN }, 1); }), "NaN shunt input refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { 1.0 }, double.Epsilon); }), "shunt division overflow refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.Epsilon }, 2.0); }),
            "nonzero shunt input cannot underflow silently to zero amps");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1e-200, 0), Sine(n, 1, 0), fs, 20); }),
            "nonzero voltage whose squared mean underflows to zero is refused");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1, 0), Sine(n, 1e-200, 0), fs, 20); }),
            "nonzero current whose squared mean underflows to zero is refused");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1e-155, 0), Sine(n, 1, 0), fs, 20); }),
            "a subnormal squared mean is refused rather than treated as a precise RMS");
        PowerMetrics small = PowerAnalysis.Analyze(Sine(n, 1e-150, 0), Sine(n, 1, 0), fs, 20);
        Check(small.Vrms > 0 && Math.Abs(small.Vrms / (1e-150 / Math.Sqrt(2)) - 1) < 1e-9,
            "a small waveform with a normal squared mean remains measurable");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1e154, 0), Sine(n, 1e154, 0), fs, 20); }),
            "finite inputs with overflowing power sums are refused");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1e80, 0), Sine(n, 1e80, 0.3), fs, 20); }),
            "finite power with overflowing non-active intermediate is refused");
        Check(Refused(delegate { PowerAnalysis.Analyze(Sine(n, 1e152, 0), Sine(n, 1e152, 0), fs, 20); }),
            "overflow in spectral or derived values is refused");
        var high = new double[n];
        for (int j = 0; j < n; j++) high[j] = Math.Sin(2 * Math.PI * 120 * j / n);
        PowerMetrics highPower = PowerAnalysis.Analyze(high, high, fs, 20);
        Check(highPower.Harmonics[0].IsMeasured && highPower.Harmonics[1].IsMeasured
            && !highPower.Harmonics[2].IsMeasured && !highPower.Harmonics[3].IsMeasured,
            "above-Nyquist negative FFT bins are not treated as harmonics");
        var highGate = PowerCompliance.EvaluateCurrent(highPower, HarmonicLimitTable.Iec61000_3_2_ClassA(230));
        HarmonicVerdict h3 = null;
        foreach (HarmonicVerdict row in highGate.Verdicts) if (row.Order == 3) h3 = row;
        Check(h3 != null && h3.Status == LimitStatus.NotMeasured,
            "fixed current table receives H3 as NotMeasured, not a fabricated zero");
        var derived = PowerCompliance.EvaluateClassC(highPower); h3 = null;
        foreach (HarmonicVerdict row in derived.Verdicts) if (row.Order == 3) h3 = row;
        Check(h3 != null && h3.Status == LimitStatus.NotMeasured,
            "derived class C limits also respect unmeasured rows");
        var nyquist = new double[n];
        for (int j = 0; j < n; j++) nyquist[j] = Math.Sin(2 * Math.PI * 64 * j / n);
        PowerMetrics edge = PowerAnalysis.Analyze(nyquist, nyquist, fs, 20);
        Check(edge.Harmonics[2].IsMeasured && !edge.Harmonics[3].IsMeasured,
            "a harmonic exactly at Nyquist is conservatively unmeasured");
        var shortCycle = new double[n];
        for (int j = 0; j < n; j++) shortCycle[j] = Math.Sin(2 * Math.PI * 0.75 * j / n);
        PowerMetrics lowResolution = PowerAnalysis.Analyze(shortCycle, shortCycle, fs, 20);
        double fittedBins = lowResolution.FundamentalHz * n / fs;
        Check(fittedBins > 0.5 && fittedBins < 0.75 && lowResolution.Harmonics[0].IsMeasured
            && !lowResolution.Harmonics[1].IsMeasured && lowResolution.Harmonics[2].IsMeasured,
            "orders rounding to the same FFT bin are not two independent measurements");
        var lowGate = PowerCompliance.EvaluateCurrent(lowResolution, HarmonicLimitTable.Iec61000_3_2_ClassA(230));
        HarmonicVerdict h2 = null;
        foreach (HarmonicVerdict row in lowGate.Verdicts) if (row.Order == 2) h2 = row;
        Check(h2 != null && h2.Status == LimitStatus.NotMeasured,
            "an unresolved duplicate-bin H2 cannot pass a limit comparison");
        var zeros = new double[n];
        PowerMetrics noFundamental = PowerAnalysis.Analyze(zeros, zeros, fs, 20);
        Check(!noFundamental.Harmonics[0].IsMeasured && !PowerCompliance.HasFundamentalVoltage(noFundamental)
            && !PowerCompliance.HasFundamentalCurrent(noFundamental)
            && PowerCompliance.EvaluateCurrentThd(noFundamental, 5) == LimitStatus.NotMeasured,
            "no fundamental does not become a measured zero-THD reference");
        var zeroGate = PowerCompliance.EvaluateCurrent(noFundamental, HarmonicLimitTable.Iec61000_3_2_ClassA(230));
        bool noOrders = true;
        foreach (HarmonicVerdict row in zeroGate.Verdicts) if (row.Status != LimitStatus.NotMeasured) noOrders = false;
        Check(noOrders, "no-fundamental input has no measured limit-table orders");
        var highFundamental = new double[n];
        for (int j = 0; j < n; j++) highFundamental[j] = Math.Sin(2 * Math.PI * 160 * j / n);
        PowerMetrics noOvertone = PowerAnalysis.Analyze(highFundamental, highFundamental, fs, 20);
        Check(PowerCompliance.HasFundamentalCurrent(noOvertone) && !PowerCompliance.HasMeasuredOvertones(noOvertone)
            && PowerCompliance.EvaluateCurrentThd(noOvertone, 5) == LimitStatus.NotMeasured,
            "a fundamental without a measurable overtone cannot receive a zero-THD PASS");
        string clean = Path.Combine(scratch, "guard-clean.enfcap");
        CaptureFile.Save(clean, v);
        CaptureData loaded = CaptureFile.Load(clean);
        PowerCaptureGuard.ValidateCapture(loaded);
        Check(loaded.Samples.Length == n, "checksum-verifying loader and guard accept clean synthetic file");
        var diskGap = Capture(i.Samples, fs);
        diskGap.Gaps = new[] { new CaptureGap(32, 3) }; diskGap.GapsTotalMissing = 3;
        string gapFile = Path.Combine(scratch, "guard-gap.enfcap");
        CaptureFile.Save(gapFile, diskGap);
        CaptureData roundTrip = CaptureFile.Load(gapFile);
        Check(Refused(delegate { PowerCaptureGuard.ValidateCapture(roundTrip); }), "on-disk recorded seam is refused");
        byte[] payload = File.ReadAllBytes(clean); payload[payload.Length - 1] ^= 1;
        string corrupt = Path.Combine(scratch, "guard-corrupt.enfcap"); File.WriteAllBytes(corrupt, payload);
        bool damagedRefused = false;
        try { CaptureFile.Load(corrupt); } catch (InvalidDataException) { damagedRefused = true; }
        Check(damagedRefused, "the ordinary loader refuses a damaged payload before the guard");

        // Exact-cycle sinusoidal oracle: independent analytical RMS/P/Q,
        // not an assertion that two real acquisitions share a clock.
        var random = new Random(72351);
        for (int k = 0; k < 100; k++)
        {
            double av = 0.1 + 4.0 * random.NextDouble();
            double ai = 0.1 + 4.0 * random.NextDouble();
            double phase = -1.1 + 2.2 * random.NextDouble();
            double resistance = 0.1 + 4.0 * random.NextDouble();
            PowerMetrics result = PowerCaptureGuard.AnalyzeAssumingAligned(
                Capture(Sine(n, av, 0), fs), Capture(Sine(n, ai, phase), fs),
                resistance.ToString("R", System.Globalization.CultureInfo.InvariantCulture), true, 20);
            double apparent = av * ai / resistance / 2.0;
            Check(Near(result.Vrms, av / Math.Sqrt(2), 1e-9)
                && Near(result.Irms, ai / resistance / Math.Sqrt(2), 1e-9)
                && Near(result.ActiveW, apparent * Math.Cos(phase), 1e-9)
                && Near(result.NonActiveVar, -apparent * Math.Sin(phase), 1e-8),
                "analytic exact-cycle sinusoid case " + k);
        }
        failures = failed;
        return passed;
    }
}
