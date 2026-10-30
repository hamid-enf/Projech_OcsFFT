using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using Instrumented = AcPowerInstrumented;

// A1 uses shipped Core; A2 uses a generated copy with test-only callbacks.
internal static class AcPowerCoreCases
{
    private static int passed, failed;
    private static void Check(bool value, string name)
    {
        if (value) passed++;
        else { failed++; Console.WriteLine("  [FAIL] " + name); }
    }
    private static bool Canceled(Action action)
    {
        try { action(); return false; }
        catch (OperationCanceledException) { return true; }
        catch (Exception ex) { Console.WriteLine("  Expected cancellation, got " + ex.GetType().Name); return false; }
    }
    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static bool Same(double a, double b)
    { return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b); }
    private static bool SameMetrics(PowerMetrics a, PowerMetrics b)
    {
        if (a.SampleCount != b.SampleCount || !Same(a.SampleRateHz,b.SampleRateHz)
            || !Same(a.FundamentalHz,b.FundamentalHz) || !Same(a.Vrms,b.Vrms) || !Same(a.Irms,b.Irms)
            || !Same(a.ActiveW,b.ActiveW) || !Same(a.ApparentVa,b.ApparentVa)
            || !Same(a.NonActiveVar,b.NonActiveVar) || !Same(a.PowerFactor,b.PowerFactor)
            || !Same(a.DisplacementFactor,b.DisplacementFactor) || !Same(a.PhaseDeg,b.PhaseDeg)
            || !Same(a.VoltageThdPercent,b.VoltageThdPercent) || !Same(a.CurrentThdPercent,b.CurrentThdPercent)
            || a.Harmonics.Count != b.Harmonics.Count) return false;
        for (int n = 0; n < a.Harmonics.Count; n++)
        {
            var x = a.Harmonics[n]; var y = b.Harmonics[n];
            if (x.Order != y.Order || x.IsMeasured != y.IsMeasured || !Same(x.FrequencyHz,y.FrequencyHz)
                || !Same(x.VoltsRms,y.VoltsRms) || !Same(x.AmpsRms,y.AmpsRms)
                || !Same(x.Watts,y.Watts) || !Same(x.PhaseDeg,y.PhaseDeg)) return false;
        }
        return true;
    }
    internal static int CoreApi(out int failures)
    {
        passed = failed = 0;
        using (var c = new CancellationTokenSource())
        {
            c.Cancel();
            Check(Canceled(delegate { PowerProfiler.FromShunt(null, 0, c.Token); }), "A1 pre-canceled shunt before invalid arguments");
            Check(Canceled(delegate { PowerAnalysis.Analyze(null, null, 0, 0, c.Token); }), "A1 pre-canceled AC before invalid arguments");
            Check(Canceled(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(null, null, "bad", false, 20, c.Token); }), "A1 pre-canceled capture boundary before invalid arguments");
        }
        double[] v = new double[512], a = new double[512];
        for (int n = 0; n < v.Length; n++)
        { v[n] = Math.Sin(2 * Math.PI * 8 * n / v.Length); a[n] = 0.5 * v[n]; }
        CaptureData vc = PowerGuardChecks.Capture(v, 5120), ac = PowerGuardChecks.Capture(a, 5120);
        Check(SameMetrics(PowerAnalysis.Analyze(v,a,5120,20), PowerAnalysis.Analyze(v,a,5120,20,CancellationToken.None)), "A1 original and cancellable AC outputs are bit-identical");
        Check(SameMetrics(PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"2",true,20),
                          PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"2",true,20,CancellationToken.None)), "A1 original and cancellable capture outputs are bit-identical including shunt");
        var old = PowerProfiler.FromShunt(a, 2); var current = PowerProfiler.FromShunt(a, 2, CancellationToken.None);
        bool same = old.Length == current.Length;
        for (int n = 0; same && n < old.Length; n++) same = Same(old[n],current[n]);
        Check(same, "A1 original and cancellable shunt arrays are bit-identical");
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"",false,20,CancellationToken.None); }), "A1 alignment acknowledgement remains mandatory");
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"NaN",true,20,CancellationToken.None); }), "A1 bad shunt remains refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.PositiveInfinity }, 1, CancellationToken.None); }), "A1 non-finite shunt input remains refused");
        Check(Refused(delegate { PowerProfiler.FromShunt(new[] { double.Epsilon }, 2, CancellationToken.None); }), "A1 shunt underflow remains refused");
        var different = PowerGuardChecks.Capture(a, 5121);
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(vc,different,"",true,20,CancellationToken.None); }), "A1 different binary rates remain refused");
        different = PowerGuardChecks.Capture(a, 5120); different.Gaps = new[] { new CaptureGap(5, 1) }; different.GapsTotalMissing = 1;
        Check(Refused(delegate { PowerCaptureGuard.AnalyzeAssumingAligned(vc,different,"",true,20,CancellationToken.None); }), "A1 reported capture gap remains refused");
        double[] zero = new double[512];
        Check(SameMetrics(PowerAnalysis.Analyze(zero,zero,5120,20), PowerAnalysis.Analyze(zero,zero,5120,20,CancellationToken.None)), "A1 zero signals preserve no-fundamental semantics");
        failures = failed; return passed;
    }
    private static void ClearHooks()
    {
        Instrumented.ProbeHooks.OnShunt = null; Instrumented.ProbeHooks.OnFinite = null;
        Instrumented.ProbeHooks.OnAccumulate = null; Instrumented.ProbeHooks.OnSpectrumRe = null;
        Instrumented.ProbeHooks.OnSpectrumAmplitude = null; Instrumented.ProbeHooks.OnHarmonic = null;
        Instrumented.ProbeHooks.OnMetricRow = null; Instrumented.ProbeHooks.OnAfterShunt = null;
        Instrumented.ProbeHooks.OnBeforeVoltageSpectrum = null; Instrumented.ProbeHooks.OnAfterVoltageSpectrum = null;
        Instrumented.ProbeHooks.OnAfterCurrentSpectrum = null; Instrumented.ProbeHooks.OnBeforePublish = null;
        Instrumented.ProbeHooks.OnAfterVoltageValidation = null; Instrumented.ProbeHooks.OnAfterCurrentValidation = null;
    }
    internal static int Checkpoints(out int failures)
    {
        passed = failed = 0;
        double[] v = new double[16384], a = new double[16384];
        for (int n = 0; n < v.Length; n++)
        { v[n] = Math.Sin(2 * Math.PI * 8 * n / v.Length); a[n] = 0.5 * v[n]; }
        CaptureData vc = PowerGuardChecks.Capture(v, 16384), ac = PowerGuardChecks.Capture(a, 16384);
        try
        {
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnShunt = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerProfiler.FromShunt(a,2,c.Token); }), "A2 mid-shunt cancellation cannot return a partial array");
                Check(last == 4096, "A2 shunt observes the next 4096-sample checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                Instrumented.ProbeHooks.OnAfterShunt = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerProfiler.FromShunt(a,2,c.Token); }), "A2 completed shunt checks before publishing its array");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnFinite = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }), "A2 finite-input scan cancels without returning metrics");
                Check(last == 4096, "A2 finite scan reaches the next 4096-sample checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnAccumulate = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }), "A2 time-domain accumulation cancels without returning metrics");
                Check(last == 4096, "A2 accumulation reaches the next 4096-sample checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int voltageDone = 0;
                Instrumented.ProbeHooks.OnBeforeVoltageSpectrum = delegate { c.Cancel(); };
                Instrumented.ProbeHooks.OnAfterVoltageSpectrum = delegate { voltageDone++; };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }) && voltageDone == 0, "A2 cancellation before first spectrum avoids that spectrum");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int currentDone = 0;
                Instrumented.ProbeHooks.OnAfterVoltageSpectrum = delegate { c.Cancel(); };
                Instrumented.ProbeHooks.OnAfterCurrentSpectrum = delegate { currentDone++; };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }) && currentDone == 0, "A2 cancellation after voltage spectrum avoids current spectrum");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int visited = 0;
                Instrumented.ProbeHooks.OnAfterCurrentSpectrum = delegate { c.Cancel(); };
                Instrumented.ProbeHooks.OnSpectrumRe = delegate(int i) { visited++; };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }) && visited == 0, "A2 cancellation after current spectrum avoids validation scans");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnSpectrumRe = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }), "A2 complex spectrum validation can cancel");
                Check(last == 4096, "A2 complex spectrum scan reaches the next checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnSpectrumAmplitude = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }), "A2 spectrum amplitude validation can cancel");
                Check(last == 4096, "A2 amplitude scan reaches the next checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnHarmonic = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,5000,c.Token); }), "A2 harmonic construction can cancel");
                Check(last == 4096, "A2 long harmonic construction reaches the next checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnMetricRow = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,5000,c.Token); }), "A2 long metric-validation scan can cancel");
                Check(last == 4096, "A2 metric scan reaches the next checkpoint");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                Instrumented.ProbeHooks.OnBeforePublish = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerAnalysis.Analyze(v,a,16384,20,c.Token); }), "A2 cancellation at final publication boundary returns no metrics");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int currentValidated = 0;
                Instrumented.ProbeHooks.OnAfterVoltageValidation = delegate { c.Cancel(); };
                Instrumented.ProbeHooks.OnAfterCurrentValidation = delegate { currentValidated++; };
                Check(Canceled(delegate { Instrumented.PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"",true,20,c.Token); }) && currentValidated == 0,
                    "A2 cancellation after voltage ledger prevents current validation");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                Instrumented.ProbeHooks.OnAfterCurrentValidation = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"bad",true,20,c.Token); }),
                    "A2 cancellation after both ledgers precedes bad-shunt parsing");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnShunt = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"2",true,20,c.Token); }) && last == 4096,
                    "A2 capture token reaches shunt conversion");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int last = -1;
                Instrumented.ProbeHooks.OnFinite = delegate(int i) { last = i; if (i == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"",true,20,c.Token); }) && last == 4096,
                    "A2 capture token reaches AC input scanning");
            }
            ClearHooks();
            PowerMetrics actual = PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"2",true,20,CancellationToken.None);
            Instrumented.PowerMetrics copy = Instrumented.PowerCaptureGuard.AnalyzeAssumingAligned(vc,ac,"2",true,20,CancellationToken.None);
            Check(Same(actual.ActiveW,copy.ActiveW) && Same(actual.FundamentalHz,copy.FundamentalHz)
                && actual.Harmonics.Count == copy.Harmonics.Count, "A2 instrumented copy preserves selected no-cancellation outputs");
        }
        finally { ClearHooks(); }
        failures = failed; return passed;
    }
}
