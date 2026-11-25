// Integrated Core/hub cases. The hub is real; producer and transport are
// synthetic. Welch's typed-loop hook is test-only, never linked into Core.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport { public sealed class EnfDevice { } }

internal sealed class CancelList : IList
{
    private readonly CancellationTokenSource _source; private readonly int _trigger;
    public int Seen;
    public CancelList(CancellationTokenSource source, int trigger) { _source = source; _trigger = trigger; }
    public int Count { get { return 10000; } }
    public bool IsReadOnly { get { return true; } }
    public bool IsFixedSize { get { return true; } }
    public bool IsSynchronized { get { return false; } }
    public object SyncRoot { get { return this; } }
    public object this[int index] { get { return new object[] { 1, 1 }; } set { throw new NotSupportedException(); } }
    public IEnumerator GetEnumerator()
    { for (int i = 0; i < Count; i++) { Seen++; if (Seen == _trigger) _source.Cancel(); yield return this[i]; } }
    public int Add(object value) { throw new NotSupportedException(); }
    public void Clear() { throw new NotSupportedException(); }
    public bool Contains(object value) { return false; }
    public int IndexOf(object value) { return -1; }
    public void Insert(int index, object value) { throw new NotSupportedException(); }
    public void Remove(object value) { throw new NotSupportedException(); }
    public void RemoveAt(int index) { throw new NotSupportedException(); }
    public void CopyTo(Array array, int index) { throw new NotSupportedException(); }
}

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string label)
    { if (ok) passed++; else { failed++; Console.WriteLine("  FAIL " + label); } }
    private static bool Canceled(Action a) { try { a(); return false; } catch (OperationCanceledException) { return true; } }
    private static bool Invalid(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }
    private static CaptureData RawCancelCapture(CancellationTokenSource c, out CancelList list)
    {
        list = new CancelList(c, 1000); var gaps = new CaptureGap[10000];
        for (int i = 0; i < gaps.Length; i++) gaps[i] = new CaptureGap(1, 1);
        return new CaptureData { Samples = new[] { 0.0, 1, 2 }, SampleRateHz = 1000,
            Gaps = gaps, GapsTotalMissing = 10000,
            SourceParams = new Dictionary<string, object> { { "gaps", list }, { "gaps_total_missing", 10000 } } };
    }
    private static void CancellationCases()
    {
        using (var c = new CancellationTokenSource())
        {
            CancelList list; var data = RawCancelCapture(c, out list);
            Check(Canceled(delegate { PowerCaptureGuard.ValidateCapture(data, c.Token); }) && list.Seen == 1025,
                "power validation cancels within raw ledger at next 256-entry checkpoint");
        }
        using (var c = new CancellationTokenSource())
        {
            CancelList list; var data = RawCancelCapture(c, out list);
            Check(Canceled(delegate { WelchPsd.CheckedCaptureBoundaries(data, c.Token); }) && list.Seen == 1025,
                "Welch propagates raw-ledger cancellation");
        }
        using (var c = new CancellationTokenSource())
        {
            CancelList list; var data = RawCancelCapture(c, out list);
            var volts = new CaptureData { Samples = new[] { 1.0, 1, 1 }, SampleRateHz = 1000 };
            Check(Canceled(delegate { SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(volts, data, "", true,
                new SwitchingSampleWindow(0, 1), new SwitchingSampleWindow(1, 2), null, c.Token); }) && list.Seen == 1025,
                "switching propagates raw-ledger cancellation without a partial result");
        }
        using (var c = new CancellationTokenSource())
        {
            var gaps = new CaptureGap[10000]; for (int i = 0; i < gaps.Length; i++) gaps[i] = new CaptureGap(1, 1);
            var data = new CaptureData { Samples = new[] { 0.0, 1, 2 }, SampleRateHz = 1000,
                Gaps = gaps, GapsTotalMissing = gaps.Length };
            int visited = 0; InstrumentedTypedLedger.OnTypedEntry = delegate(int index) { visited++; if (index == 1000) c.Cancel(); };
            bool canceled = Canceled(delegate { InstrumentedTypedLedger.CheckedCaptureBoundaries(data, c.Token); });
            InstrumentedTypedLedger.OnTypedEntry = null;
            Check(canceled && visited == 1025, "instrumented typed-ledger loop checks every 256 entries");
            int[] real = WelchPsd.CheckedCaptureBoundaries(data);
            Check(real.Length == 1 && real[0] == 1, "unmodified Welch typed-ledger result remains correct");
        }
        using (var c = new CancellationTokenSource())
        {
            c.Cancel(); Check(Canceled(delegate { PowerCaptureGuard.ValidateCapture(null, c.Token); }), "pre-cancel wins over invalid input");
        }
    }
    private static void GapIntegrationCases()
    {
        var data = new CaptureData { Samples = new double[20], SampleRateHz = 1000,
            Gaps = new[] { new CaptureGap(8, 3) }, GapsTotalMissing = 3 };
        int[] whole = CaptureGapBoundaries.ForWindow(data, 20, 0, 20);
        int[] outside = CaptureGapBoundaries.ForWindow(data, 20, 10, 5);
        Check(whole.Length == 1 && whole[0] == 8 && outside.Length == 0, "same ledger maps seams for a Zoom window");
        Check(Invalid(delegate { PowerCaptureGuard.ValidateCapture(data); }), "Power rejects a gap even when Zoom selects away from it");
        data.Gaps[0] = new CaptureGap(21, 3);
        try { CaptureGapBoundaries.ForWindow(data, 20, 10, 5); Check(false, "in-place ledger mutation is revalidated"); }
        catch (System.IO.InvalidDataException) { Check(true, "in-place ledger mutation is revalidated"); }
        var rows = new Dictionary<string, double[]> { { "CH1", new[] { 1.0, 2 } } };
        double[] legacy = MathEngine.Evaluate("CH1 / 0", rows, 10);
        Check(legacy.Length == 2 && legacy[0] == 0 && legacy[1] == 0, "legacy live Math keeps its hold-last behavior");
        Check(Invalid(delegate { MathEngine.Evaluate("CH1 / 0", rows, 10, true); }), "strict file Math refuses a non-finite formula");
    }
    private static void TelemetryCases()
    {
        MsoSnapshotCounters before = MsoSnapshotTelemetry.Read();
        using (ScopeTapHub.Subscribe())
        {
            ScopeTapProducer owner; ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
            double[][] rows; double rate; string reason;
            Check(!LiveRetryBenchMethods.Once(4, out rows, out rate, out reason) && reason == null, "real hub empty snapshot refused");
            Check(!LiveRetryBenchMethods.Once(0, out rows, out rate, out reason) && reason != null, "real snapshot invalid depth refused");
            long epoch = ScopeTapHub.MsoSubscriptionEpoch; var front = ChannelFrontEndState.Raw();
            Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new[] { 1.0, 2, 3, 4 }, front, epoch)
                && ScopeTapHub.TryFeedObservedChunk(owner, 1, new[] { 1.0, 2, 3, 4 }, front, epoch), "synthetic hub feeds accepted");
            Check(LiveRetryBenchMethods.Once(4, out rows, out rate, out reason) && rows.Length == 2, "real hub snapshot accepted");
            ScopeTapHub.TryFeedObservedChunk(owner, 1, new[] { 5.0 }, front, epoch);
            Check(!LiveRetryBenchMethods.Once(4, out rows, out rate, out reason) && reason.Contains("positions differ"), "unequal feed positions rejected");
        }
        MsoSnapshotCounters after = MsoSnapshotTelemetry.Read();
        Check(after.Accepted - before.Accepted == 1 && after.Rejected - before.Rejected == 3
            && after.Empty - before.Empty == 1 && after.Invalid - before.Invalid == 1
            && after.Position - before.Position == 1 && after.InFlight == 0, "raw attempt counts and refusal causes match real snapshot outcomes");
        Check(after.LastRefusal != null && after.LastRefusal.Contains("positions differ")
            && after.Describe().Contains("retries included"), "counter description reports last reason and scope");
        const int readers = 4;
        var entered = new CountdownEvent(readers); var release = new ManualResetEventSlim(false); var workers = new Thread[readers];
        for (int k = 0; k < readers; k++)
        {
            workers[k] = new Thread(delegate() { MsoSnapshotTelemetry.Begin(); entered.Signal(); release.Wait(); MsoSnapshotTelemetry.Complete(true, null, false); });
            workers[k].IsBackground = true;
            workers[k].Start();
        }
        MsoSnapshotCounters during;
        try
        {
            if (!entered.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("telemetry overlap");
            during = MsoSnapshotTelemetry.Read();
        }
        finally
        {
            // Even a timeout must release waiting readers; otherwise a failed
            // diagnostic could keep the Windows test process alive forever.
            release.Set();
            bool joined = true;
            foreach (Thread worker in workers) if (!worker.Join(10000)) joined = false;
            if (joined) { entered.Dispose(); release.Dispose(); }
            if (!joined) throw new TimeoutException("telemetry worker");
        }
        Check(during.InFlight == 4 && during.PeakInFlight >= 4 && MsoSnapshotTelemetry.Read().InFlight == 0,
            "concurrent pressure and high-water mark are observable without a gate");
        MsoSnapshotTelemetry.Begin(); MsoSnapshotTelemetry.Complete(false, null, true);
        after = MsoSnapshotTelemetry.Read();
        Check(after.Exception >= 1 && after.LastRefusal == "snapshot exception", "exception category is bounded and counted");
    }
    private static void FreshnessCases()
    {
        var freshness = new MsoViewFreshness(); object a = new object(), b = new object();
        Check(freshness.Describe(null, true, 100, 10, true, 1).Contains("no successfully applied"), "no-success state visible");
        var stamp = new MsoSnapshotStamp(); stamp.Set(1, 20, true); freshness.Applied(a, stamp, 100);
        string first = freshness.Describe(a, true, 150, 10, true, 1);
        Check(first.Contains("applied 5.0 s ago") && first.Contains("unchanged for at least 5.0 s"), "host-applied and tail-observation ages visible");
        freshness.Applied(b, stamp, 150);
        string repeated = freshness.Describe(b, true, 200, 10, false, 1);
        Check(repeated.Contains("applied 5.0 s ago") && repeated.Contains("unchanged for at least 10.0 s")
            && repeated.Contains("source stopped") && repeated.Contains("not sample age"), "repeated old tail does not reset observed tail age");
        stamp = new MsoSnapshotStamp(); stamp.Set(1, 25, true); freshness.Applied(a, stamp, 210);
        string fresh = freshness.Describe(a, false, 220, 10, true, 2);
        Check(fresh.Contains("Live stopped") && fresh.Contains("unchanged for at least 1.0 s")
            && fresh.Contains("source run changed"), "new tail resets observation and changed run is marked");
        Check(freshness.Describe(b, true, 220, 10, true, 1).Contains("update incomplete"), "unapplied replacement is not reported as a success");
        freshness.Applied(b, null, 230);
        Check(freshness.Describe(b, false, 240, 10, false, 1).Contains("no Scope Tap"), "file/demo view is not labelled as a live tap");
        Check(freshness.Describe(b, false, 220, 10, false, 1).Contains("unknown time"), "backwards clock is not guessed");
    }
    private static void WindowFreshnessCases()
    {
        ScopeTapProducer owner;
        ScopeTapHub.RunStarted(1, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
        long runId = ScopeTapHub.Current.RunId;
        var ui = new UnifiedMsoViewFixture.Window { FakeTicks = 100 };
        ui.Toggle();
        Check(ui.TimerRunning && ui.CapturePasses == 1 && ui.Freshness.Contains("no successfully applied"),
            "extracted MSO Live handler starts an honest empty view");
        var stamp = new MsoSnapshotStamp(); stamp.Set(runId, 20, true);
        ui.Apply(stamp);
        ui.FakeTicks = 150; ui.Tick();
        Check(ui.Freshness.Contains("applied 5.0 s ago") && ui.Freshness.Contains("unchanged for at least 5.0 s")
            && ui.Telemetry.Contains("retries included") && ui.CapturePasses == 2,
            "real observation handler refreshes age and counters during live ticks");
        ui.Apply(stamp);
        ui.FakeTicks = 200; ui.Tick();
        Check(ui.Freshness.Contains("applied 5.0 s ago") && ui.Freshness.Contains("unchanged for at least 10.0 s"),
            "extracted view handler cannot refresh the tail clock on repeated old samples");
        ui.FakeTicks = 210; ui.ThrowDuringRender = true;
        try { ui.Apply(stamp); Check(false, "failed render"); }
        catch (InvalidOperationException) { ui.Observe(); Check(ui.Freshness.Contains("update incomplete"), "failed render is not an applied success"); }
        ui.ThrowDuringRender = false;
        stamp = new MsoSnapshotStamp(); stamp.Set(runId, 25, true); ui.Apply(stamp);
        ScopeTapHub.TryRunStopped(owner); ui.FakeTicks = 220; ui.Tick();
        Check(ui.Freshness.Contains("source stopped") && ui.Freshness.Contains("unchanged for at least 1.0 s"),
            "real observation handler marks stopped producer and new tail");
        ui.Toggle();
        Check(!ui.TimerRunning && ui.Freshness.Contains("Live stopped"), "extracted toggle immediately reports Live stopped");
    }
    private static int Main()
    {
        try { CancellationCases(); GapIntegrationCases(); TelemetryCases(); FreshnessCases(); WindowFreshnessCases(); }
        catch (Exception ex) { failed++; Console.WriteLine("  ERROR " + ex); }
        Console.WriteLine("MSO/CORE {0} passed / {1} failed; synthetic hub and instrumented ledger, not physical timing or WPF.", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
