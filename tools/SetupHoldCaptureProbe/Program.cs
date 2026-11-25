// Real triggered acquisition + setup/hold engine. Synthetic inputs only.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;

internal static class SetupHoldCaptureProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    private sealed class Source : ISampleSource
    {
        private readonly double[] _values; private int _at; public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get { return _at; } }
        public Source(double[] values, double rate) { _values = values; SampleRateHz = rate; }
        public double[] Generate(int count) { int n = Math.Min(count, _values.Length - _at); var a = new double[n]; Array.Copy(_values, _at, a, 0, n); _at += n; return a; }
        public void Reset() { _at = 0; }
    }
    private sealed class DribbleLive : ISampleSource, ILiveSampleSource
    {
        private readonly double[] _values; private int _at, _available;
        public int Waits { get; private set; }
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get { return _at; } }
        public DribbleLive(double[] values) { _values = values; }
        public double[] Generate(int count)
        {
            int n = Math.Min(Math.Min(count, 2), _available - _at);
            var a = new double[n]; Array.Copy(_values, _at, a, 0, n); _at += n; return a;
        }
        public bool WaitForData(int timeoutMs) { Waits++; _available = Math.Min(_values.Length, _available + 3); return _at < _available; }
        public void Reset() { _at = _available = Waits = 0; }
    }
    private static SetupHoldFeed Feed() { return new SetupHoldFeed(new SetupHoldTrigger(1000, .003, .003, .5, .5, 0, TriggerEdge.Rising)); }
    private static TriggeredCaptureResult Capture(ISampleSource[] s, int clock, IStreamTrigger trigger, int chunk, int data)
    {
        // The old API is intentionally exercised as the baseline if the new
        // paired overload is not present; this makes the historical bug red.
        var types = new[] { typeof(ISampleSource[]), typeof(int), typeof(IStreamTrigger), typeof(int), typeof(int), typeof(int), typeof(Func<bool>), typeof(int) };
        MethodInfo pair = typeof(TriggeredAcquisition).GetMethod("CaptureMultiAdvanced", types);
        if (pair == null) return TriggeredAcquisition.CaptureMultiAdvanced(s, clock, trigger, 4, 5, chunk, null);
        try { return (TriggeredCaptureResult)pair.Invoke(null, new object[] { s, clock, trigger, 4, 5, chunk, null, data }); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    private static double[] Edge(int length, int at)
    { var a = new double[length]; for (int i = at; i < a.Length; i++) a[i] = 1; return a; }
    private static void Case(int edge, bool fires, int expected, int chunk)
    {
        var c = Edge(50, 20); var d = Edge(50, edge);
        var r = Capture(new ISampleSource[] { new Source(c, 1000), new Source(d, 1000) }, 0, Feed(), chunk, 1);
        bool ok = r.Triggered == fires;
        if (fires) ok &= r.TriggerAbsoluteIndex == expected && r.TriggerIndexInWindow == 4
            && r.Windows[0].Length == 9 && r.Windows[1].Length == 9
            && r.Windows[0][4] == c[expected] && r.Windows[1][4] == d[expected];
        Check("data edge " + edge + ", chunk " + chunk, ok, "fired=" + r.Triggered + " absolute=" + r.TriggerAbsoluteIndex);
    }
    private static bool Refuses(ISampleSource[] sources, int clock, IStreamTrigger trigger, int data, int chunk = 8)
    {
        try { Capture(sources, clock, trigger, chunk, data); return false; }
        catch (ArgumentException) { return true; } catch (InvalidOperationException) { return true; }
    }
    public static int Main()
    {
        foreach (int chunk in new[] { 1, 5, 16, 32 })
        { Case(19, true, 20, chunk); Case(20, true, 20, chunk); Case(22, true, 22, chunk); Case(10, false, -1, chunk); }
        foreach (int chunk in new[] { 1, 5, 16, 32 })
        {
            var gapClock = Edge(80, 20); var gapData = Edge(80, 19); gapData[19] = double.NaN;
            var gapResult = Capture(new ISampleSource[] { new Source(gapClock, 1000), new Source(gapData, 1000) }, 0, Feed(), chunk, 1);
            Check("nonfinite paired data cannot fabricate setup across chunk " + chunk, !gapResult.Triggered);
            gapClock = Edge(80, 20); gapData = Edge(80, 19); gapClock[19] = double.PositiveInfinity;
            gapResult = Capture(new ISampleSource[] { new Source(gapClock, 1000), new Source(gapData, 1000) }, 0, Feed(), chunk, 1);
            Check("nonfinite clock cannot fabricate setup across chunk " + chunk, !gapResult.Triggered);
            // A later, entirely observed setup violation must still be found.
            gapClock = Edge(80, 20); for (int i=30;i<50;i++) gapClock[i]=0;
            gapData = Edge(80, 19); gapData[19]=double.NaN; for (int i=45;i<49;i++) gapData[i]=0;
            gapResult = Capture(new ISampleSource[] { new Source(gapClock, 1000), new Source(gapData, 1000) }, 0, Feed(), chunk, 1);
            Check("valid setup after nonfinite gap remains capturable, chunk " + chunk,
                gapResult.Triggered && gapResult.TriggerAbsoluteIndex==50, "fired="+gapResult.Triggered+" at="+gapResult.TriggerAbsoluteIndex);
        }
        var c = Edge(50, 20); var d = Edge(50, 19);
        Check("missing paired channel is refused", Refuses(new ISampleSource[] { new Source(c, 1000), null }, 0, Feed(), 1));
        Check("same clock/data channel is refused", Refuses(new ISampleSource[] { new Source(c, 1000), new Source(d, 1000) }, 0, Feed(), 0));
        Check("different sample rates are refused", Refuses(new ISampleSource[] { new Source(c, 1000), new Source(d, 2000) }, 0, Feed(), 1));
        var shortData = Edge(17, 10);
        Check("short data cannot be replaced by clock samples", Refuses(new ISampleSource[] { new Source(c, 1000), new Source(shortData, 1000) }, 0, Feed(), 1));
        Check("short paired post-window is refused after a real fire",
            Refuses(new ISampleSource[] { new Source(c, 1000), new Source(Edge(22, 19), 1000) }, 0, Feed(), 1, 1));
        // Both channels can end equally short; equal lengths alone do not
        // make the requested trigger window complete.
        Check("equally short paired post-windows are refused after a real fire",
            Refuses(new ISampleSource[] { new Source(Edge(22, 20), 1000), new Source(Edge(22, 19), 1000) }, 0, Feed(), 1, 1));
        var cancelClock = new Source(Edge(50, 20), 1000);
        var cancelled = TriggeredAcquisition.CaptureMultiAdvanced(
            new ISampleSource[] { cancelClock, new Source(Edge(50, 19), 1000) }, 0, Feed(), 4, 5, 1,
            delegate { return cancelClock.SamplesEmitted >= 22; }, 1);
        Check("cancelled partial paired post-window is not published as triggered", !cancelled.Triggered);
        double[] filled;
        var live = new DribbleLive(new double[] { 11, 12, 13, 14, 15, 16, 17 });
        bool complete = TriggeredAcquisition.TryFillPairedChunk(live, 7, null, out filled);
        Check("segmented pair waits for and preserves partial live arrivals", complete && live.Waits == 3
            && filled.Length == 7 && filled[0] == 11 && filled[6] == 17 && live.SamplesEmitted == 7);
        complete = TriggeredAcquisition.TryFillPairedChunk(new Source(new double[] { 3, 4 }, 1000), 4, null, out filled);
        Check("finite segmented pair returns its real short data without padding", !complete && filled.Length == 2 && filled[1] == 4);
        var stalled = new DribbleLive(new double[0]);
        complete = TriggeredAcquisition.TryFillPairedChunk(stalled, 4, delegate { return stalled.Waits >= 2; }, out filled);
        Check("stalled segmented pair observes cancellation", !complete && stalled.Waits == 2 && filled.Length == 0);
        try
        {
            TriggeredAcquisition.CaptureMultiAdvanced(new ISampleSource[] { new Source(c, 1000), new Source(d, 1000) }, 0, Feed(), 4, 5, 8, null);
            Check("legacy overload does not silently accept a paired trigger without data", false);
        }
        catch (ArgumentException) { Check("legacy overload does not silently accept a paired trigger without data", true); }
        catch (InvalidOperationException) { Check("legacy overload does not silently accept a paired trigger without data", true); }
        var clockCfg = new ScopeChannel(); clockCfg.Configure(1, ChannelCoupling.DC, false, false, 2, 1);
        var dataCfg = new ScopeChannel(); dataCfg.Configure(10, ChannelCoupling.DC, false, false, 4, -2);
        Check("per-channel front-end inverse distinguishes data from clock", Math.Abs(clockCfg.RawFromVolts(2) - .5) < 1e-12
            && Math.Abs(dataCfg.RawFromVolts(2) - .1) < 1e-12);
        var edgeResult = TriggeredAcquisition.CaptureMultiAdvanced(new ISampleSource[] { new Source(c, 1000) }, 0,
            new EdgeStreamTrigger(.5, TriggerEdge.Rising), 4, 5, 8, null);
        Check("single-input edge trigger remains compatible with the original overload", edgeResult.Triggered
            && edgeResult.TriggerAbsoluteIndex == 20 && edgeResult.Windows[0].Length == 9);
        Console.WriteLine("SETUP/HOLD CAPTURE PROBE: " + passed + " passed / " + failed + " failed (synthetic; no board)"); return failed == 0 ? 0 : 1;
    }
}
