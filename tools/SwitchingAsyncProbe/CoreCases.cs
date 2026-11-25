using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using Instrumented = SwitchingAsyncInstrumented;

// A1 tests the shipped Core; A2 tests a generated, instrumented copy of the
// same integration code so cancellation boundaries are deterministic.
internal static class SwitchingAsyncCoreCases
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
    private static bool Invalid(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }
    private static SwitchingSampleWindow W(int first, int last) { return new SwitchingSampleWindow(first, last); }
    private static Instrumented.SwitchingSampleWindow IW(int first, int last) { return new Instrumented.SwitchingSampleWindow(first, last); }

    internal static int CoreApi(out int failures)
    {
        passed = failed = 0;
        double[] volts = { 0, 2, 4, 6, 8, 10, 12, 14 }, amps = { 1, 1, 1, 1, 1, 1, 1, 1 };
        var on = W(4, 7); var off = W(0, 4);
        CaptureData v = PowerGuardChecks.Capture(volts, 2), i = PowerGuardChecks.Capture(amps, 2);
        using (var c = new CancellationTokenSource())
        {
            c.Cancel();
            Check(Canceled(delegate { SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 2, on, c.Token); }), "A1 pre-canceled single window");
            Check(Canceled(delegate { SwitchingPowerAnalysis.IntegrateWindow(null, null, 0, null, c.Token); }), "A1 single-window cancellation precedes invalid input validation");
            Check(Canceled(delegate { SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, null, c.Token); }), "A1 pre-canceled pair");
            Check(Canceled(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "", true, on, off, null, c.Token); }), "A1 pre-canceled captures");
            Check(Canceled(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(null, null, "bad", false, on, off, null, c.Token); }), "A1 cancel precedes invalid capture guard");
        }
        var oldSingle = SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 2, W(0, 7));
        var newSingle = SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 2, W(0, 7), CancellationToken.None);
        Check(oldSingle.SignedEnergyJoules == 24.5 && oldSingle.SignedEnergyJoules == newSingle.SignedEnergyJoules, "A1 old and new single-window overload agree");
        var oldPair = SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, 100);
        var newPair = SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, 100, CancellationToken.None);
        Check(oldPair.SumSignedEnergyJoules == newPair.SumSignedEnergyJoules && newPair.SumSignedEnergyJoules == 24.5, "A1 old and new paired sums agree");
        Check(oldPair.EstimatedRepeatedPowerWatts == newPair.EstimatedRepeatedPowerWatts && newPair.EstimatedRepeatedPowerWatts == 2450, "A1 repeated-event estimate unchanged");
        v.Interrupted = true;
        var oldCapture = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "2", true, on, off, 100);
        var newCapture = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "2", true, on, off, 100, CancellationToken.None);
        Check(oldCapture.SumSignedEnergyJoules == 12.25 && newCapture.SumSignedEnergyJoules == oldCapture.SumSignedEnergyJoules, "A1 shunt is applied on both overloads");
        Check(newCapture.ContainsInterruptedPrefix && newCapture.LegacyProvenanceAssumed, "A1 interruption and legacy assumptions preserved");
        Check(Invalid(delegate { SwitchingPowerAnalysis.Analyze(volts, amps, 2, W(0, 3), W(2, 4), null, CancellationToken.None); }), "A1 cancellable overload rejects overlap");
        Check(Invalid(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "NaN", true, on, off, null, CancellationToken.None); }), "A1 cancellable overload rejects bad shunt");
        i.Gaps = new[] { new CaptureGap(3, 1) }; i.GapsTotalMissing = 1;
        Check(Invalid(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "", true, on, off, null, CancellationToken.None); }), "A1 cancellable overload still validates entire gap ledger");
        failures = failed; return passed;
    }

    private static void ClearHooks()
    {
        Instrumented.ProbeHooks.OnSample = null; Instrumented.ProbeHooks.OnAfterOn = null;
        Instrumented.ProbeHooks.OnBeforePairReturn = null; Instrumented.ProbeHooks.OnAfterValidation = null;
    }

    internal static int Checkpoints(out int failures)
    {
        passed = failed = 0;
        double[] volts = new double[10000], amps = new double[10000];
        for (int j = 0; j < volts.Length; j++) { volts[j] = 1; amps[j] = 2; }
        try
        {
            using (var c = new CancellationTokenSource())
            {
                int lastVisited = -1;
                Instrumented.ProbeHooks.OnSample = delegate(int index) { lastVisited = index; if (index == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 1, IW(0, 9999), c.Token); }), "A2 mid-window cancellation throws rather than returning a partial result");
                Check(lastVisited == 4096, "A2 next checkpoint occurs after at most 4095 extra sampled iterations");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int lastVisited = -1;
                Instrumented.ProbeHooks.OnSample = delegate(int index) { lastVisited = index; if (index == 8) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 1, IW(7, 9999), c.Token); }), "A2 nonzero first-index window cancels");
                Check(lastVisited == 4103, "A2 interval is relative to the selected first index");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                Instrumented.ProbeHooks.OnSample = delegate(int index) { if (index == 5) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 1, IW(0, 5), c.Token); }), "A2 cancellation after final sample is caught before return");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int visits = 0;
                Instrumented.ProbeHooks.OnSample = delegate(int index) { visits++; };
                Instrumented.ProbeHooks.OnAfterOn = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.Analyze(volts, amps, 1, IW(0, 2), IW(3, 5), null, c.Token); }), "A2 cancellation between ON and OFF throws");
                Check(visits == 3, "A2 OFF samples are not read after ON completion is canceled");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int visits = 0;
                Instrumented.ProbeHooks.OnSample = delegate(int index) { visits++; };
                Instrumented.ProbeHooks.OnBeforePairReturn = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.Analyze(volts, amps, 1, IW(0, 2), IW(3, 5), 10, c.Token); }), "A2 cancellation immediately before pair publication throws");
                Check(visits == 6, "A2 both events finished before the publication-boundary test");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                int visits = 0;
                var v = PowerGuardChecks.Capture(volts, 1); var i = PowerGuardChecks.Capture(amps, 1);
                Instrumented.ProbeHooks.OnSample = delegate(int index) { visits++; };
                Instrumented.ProbeHooks.OnAfterValidation = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "", true, IW(0, 2), IW(3, 5), null, c.Token); }), "A2 cancellation after noninterruptible ledger validation throws");
                Check(visits == 0, "A2 no selected samples are read after validation cancellation");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                var v = PowerGuardChecks.Capture(volts, 1); var i = PowerGuardChecks.Capture(amps, 1);
                Instrumented.ProbeHooks.OnAfterValidation = delegate { c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "bad", true, IW(0, 2), IW(3, 5), null, c.Token); }),
                    "A2 post-validation cancellation precedes shunt parsing");
            }
            ClearHooks();
            using (var c = new CancellationTokenSource())
            {
                var v = PowerGuardChecks.Capture(volts, 1); var i = PowerGuardChecks.Capture(amps, 1);
                int last = -1;
                Instrumented.ProbeHooks.OnSample = delegate(int index) { last = index; if (index == 1) c.Cancel(); };
                Check(Canceled(delegate { Instrumented.SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, "", true, IW(0, 6000), IW(6001, 9999), null, c.Token); }),
                    "A2 capture token propagates into the integration loop");
                Check(last == 4096, "A2 capture integration observes the same periodic checkpoint");
            }
            ClearHooks();
            var expected = SwitchingPowerAnalysis.Analyze(volts, amps, 1, W(0, 2), W(3, 5), 10, CancellationToken.None);
            var instrumented = Instrumented.SwitchingPowerAnalysis.Analyze(volts, amps, 1, IW(0, 2), IW(3, 5), 10, CancellationToken.None);
            Check(expected.SumSignedEnergyJoules == instrumented.SumSignedEnergyJoules && expected.EstimatedRepeatedPowerWatts == instrumented.EstimatedRepeatedPowerWatts,
                "A2 instrumented copy preserves a no-cancellation numerical result");
        }
        finally { ClearHooks(); }
        failures = failed; return passed;
    }
}
