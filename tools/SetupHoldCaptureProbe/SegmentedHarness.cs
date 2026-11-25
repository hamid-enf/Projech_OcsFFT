// Compiled with the real App methods inserted by segmented_probe.py.
// Only WPF/history surroundings are stubbed; Core and collectors are real.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;

internal sealed class ScopeTapProducer { }
internal sealed class Hint { public string Text; }
internal sealed class ImmediateDispatcher { public void BeginInvoke(Action action) { action(); } }

internal class SampleSource : ISampleSource
{
    protected readonly double[] Values;
    protected int At;
    private readonly int _max;
    public double SampleRateHz { get; private set; }
    public long SamplesEmitted { get { return At; } }
    public SampleSource(double[] values, double rate = 1000, int max = int.MaxValue) { Values = values; SampleRateHz = rate; _max = max; }
    public virtual double[] Generate(int count)
    {
        int n = Math.Min(Math.Min(count, _max), Values.Length - At);
        var result = new double[n]; Array.Copy(Values, At, result, 0, n); At += n; return result;
    }
    public void Reset() { At = 0; }
}
internal sealed class EmptyFirstClock : SampleSource, ILiveSampleSource
{
    private bool _first = true;
    public Action OnWait;
    public EmptyFirstClock(double[] values) : base(values) { }
    public override double[] Generate(int count) { if (_first) { _first = false; return new double[0]; } return base.Generate(count); }
    public bool WaitForData(int timeoutMs) { if (OnWait != null) OnWait(); return true; }
}
internal sealed class ThrowingSource : ISampleSource
{
    public double SampleRateHz { get { return 1000; } }
    public long SamplesEmitted { get { return 0; } }
    public double[] Generate(int count) { throw new InvalidOperationException("scripted source error"); }
    public void Reset() { }
}

internal sealed class SegmentedHarness
{
    public readonly object _triggerOptionsGate = new object();
    public ISampleSource[] _sources;
    public int _trigChannel = 0, _shDataChannel = 1, _trigType = 11, _setupHoldDataChannel;
    public int _preSamples = 4, _postSamples = 5, _segmentCount = 1, _triggerGeneration = 7, _trigStable = 2;
    public double _shSetup = .003, _shHold = .003, _shDataLevel = 2, _trigBand = .05, _trigLevel = 2;
    public TriggerEdge _trigEdge = TriggerEdge.Rising;
    public TriggerCoupling _trigCoupling = TriggerCoupling.DC;
    public ScopeChannel[] _chanCfg;
    public SetupHoldFeed _setupHoldFeed;
    public bool _stopTriggered = false, _segmented = true, TailRan, TailFault;
    public string _lastTriggerStatus;
    public readonly Hint ConfigHint = new Hint();
    public readonly ImmediateDispatcher Dispatcher = new ImmediateDispatcher();
    public readonly List<AcquisitionSegment> Captures = new List<AcquisitionSegment>();
    public readonly List<double[]> DataWindows = new List<double[]>();
    public readonly List<int> HistoryChannels = new List<int>();
    public readonly List<int> HistoryTypes = new List<int>();

    public SegmentedHarness(ISampleSource clock, ISampleSource data)
    {
        _sources = new ISampleSource[] { clock, data };
        var c = new ScopeChannel(); c.Configure(1, ChannelCoupling.DC, false, false, 2, 1);
        var d = new ScopeChannel(); d.Configure(10, ChannelCoupling.DC, false, false, 4, -2);
        _chanCfg = new[] { c, d };
    }
    private void RefreshTriggerWindow() { }
    private void UpdateStatus() { }
    private void RefreshHistoryList() { }
    private bool CollectTriggeredWindows(int generation, ScopeTapProducer producer) { throw new Exception("unexpected normal path"); }
    private void TriggerLoopTail(int generation, bool faulted) { TailRan = true; TailFault = faulted; }
    private static void EnqueueBounded(Queue<double> queue, double value, int capacity)
    { queue.Enqueue(value); while (queue.Count > capacity) queue.Dequeue(); }
    private void PushSegmentHistory(SegmentedCollector collector, Queue<double>[] queues, int segmentIndex, int generation, ScopeTapProducer producer, int triggerChannel, int triggerType)
    {
        AcquisitionSegment segment = collector.Segments()[segmentIndex]; Captures.Add(segment);
        HistoryChannels.Add(triggerChannel); HistoryTypes.Add(triggerType);
        double[] data = queues[_setupHoldDataChannel].ToArray();
        if (data.Length > segment.Samples.Length)
        { var tail = new double[segment.Samples.Length]; Array.Copy(data, data.Length - tail.Length, tail, 0, tail.Length); data = tail; }
        DataWindows.Add(data);
    }
    // BEGIN_METHODS_INSERTED_HERE
    // END_METHODS_INSERTED_HERE
    public void Run() { TriggerLoop(_triggerGeneration, null); }
    public IStreamTrigger Build() { return BuildAdvancedTrigger(_sources[_trigChannel].SampleRateHz, .5); }
}

internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static double[] Edge(int n, int edge, double high)
    { var a = new double[n]; for (int i = edge; i < n; i++) a[i] = high; return a; }
    private static bool Invalid(SegmentedHarness h)
    { try { h.Build(); return false; } catch (InvalidOperationException) { return true; } }
    public static int Main()
    {
        var clock = Edge(50, 20, 1); var data = Edge(50, 19, .15);
        var h = new SegmentedHarness(new SampleSource(clock), new SampleSource(data)); h.Run();
        bool aligned = h.Captures.Count == 1 && h.Captures[0].Complete && h.Captures[0].TriggerIndex == 20
            && h.Captures[0].Samples.Length == 9 && h.DataWindows[0].Length == 9;
        for (int i = 0; aligned && i < 9; i++)
            aligned = h.Captures[0].Samples[i] == clock[16 + i] && h.DataWindows[0][i] == data[16 + i];
        Check("actual segmented method triggers on the data channel's own volts transform", aligned,
            "segments=" + h.Captures.Count + "; status=" + h._lastTriggerStatus);
        Check("normal segmented completion calls the trigger tail", h.TailRan);
        for (int mask = 1; mask <= 3; mask++)
        {
            bool flipClock = (mask & 1) != 0, flipData = (mask & 2) != 0;
            var rawClock = new double[clock.Length]; var rawData = new double[data.Length];
            for (int i = 0; i < clock.Length; i++)
            {
                rawClock[i] = flipClock ? -clock[i] - 1.0 : clock[i];
                rawData[i] = flipData ? -data[i] + .1 : data[i];
            }
            var inverted = new SegmentedHarness(new SampleSource(rawClock), new SampleSource(rawData));
            inverted._chanCfg[0].Configure(1, ChannelCoupling.DC, false, flipClock, 2, 1);
            inverted._chanCfg[1].Configure(10, ChannelCoupling.DC, false, flipData, 4, -2);
            inverted.Run();
            bool correct = inverted.Captures.Count == 1 && inverted.Captures[0].Complete
                && inverted.Captures[0].TriggerIndex == 20 && inverted.DataWindows[0].Length == 9;
            for (int i = 0; correct && i < 9; i++)
                correct &= inverted.Captures[0].Samples[i] == rawClock[16 + i]
                    && inverted.DataWindows[0][i] == rawData[16 + i];
            Check("segmented setup/hold independently orients clock/data mask=" + mask, correct);
        }
        h._trigType = 0; h._sources = new ISampleSource[] { new SampleSource(clock), null }; h.Run();
        Check("rearming segmented edge after setup/hold does not reuse a stale paired feed",
            h.Captures.Count == 2 && h.Captures[1].Complete && h.Captures[1].TriggerIndex == 20,
            "segments=" + h.Captures.Count + "; hint=" + h.ConfigHint.Text);

        var missing = new SegmentedHarness(new SampleSource(clock), new SampleSource(Edge(17, 10, .15))); missing.Run();
        Check("short segmented data stops visibly, no substituted segment", missing.Captures.Count == 0
            && missing.ConfigHint.Text != null && missing.ConfigHint.Text.Contains("incomplete") && missing.TailRan && missing.TailFault);
        var partial = new SegmentedHarness(new SampleSource(clock, 1000, 8), new SampleSource(Edge(24, 19, .15), 1000, 8)); partial.Run();
        Check("a completed prefix survives as an honest partial segment", partial.Captures.Count == 1
            && !partial.Captures[0].Complete && partial.Captures[0].TriggerIndex == 20
            && partial.DataWindows[0].Length == partial.Captures[0].Samples.Length
            && partial.ConfigHint.Text.Contains("incomplete"));
        var ahead = new SampleSource(data); ahead.Generate(1);
        var outOfSync = new SegmentedHarness(new SampleSource(clock), ahead); outOfSync.Run();
        Check("unequal initial source indices stop before clock consumption", outOfSync.Captures.Count == 0
            && outOfSync._sources[0].SamplesEmitted == 0 && outOfSync.ConfigHint.Text.Contains("not aligned"));

        var sibling = new SampleSource(data); var delayed = new EmptyFirstClock(clock);
        long before = -1; delayed.OnWait = delegate { before = sibling.SamplesEmitted; };
        var dry = new SegmentedHarness(delayed, sibling); dry.Run();
        Check("an empty live clock poll does not drain its data sibling", before == 0 && dry.Captures.Count == 1);

        var changeClock = new EmptyFirstClock(clock);
        var frozen = new SegmentedHarness(changeClock, new SampleSource(data));
        changeClock.OnWait = delegate { lock (frozen._triggerOptionsGate) {
            frozen._trigChannel = 1; frozen._trigType = 0;
            frozen._chanCfg[0].Configure(1, ChannelCoupling.DC, false, true, 2, 1);
        } };
        frozen.Run();
        Check("segmented collector freezes clock, pair and history identity across a live edit",
            frozen.Captures.Count == 1 && frozen.Captures[0].Complete && frozen.Captures[0].TriggerIndex == 20
            && frozen.HistoryChannels[0] == 0 && frozen.HistoryTypes[0] == 11 && frozen.DataWindows[0][3] == data[19]);
        Check("segmented collector retains its armed orientation after a live front-end invert",
            frozen._chanCfg[0].Invert && frozen.Captures.Count == 1 && frozen.Captures[0].TriggerIndex == 20);

        var bad = new SegmentedHarness(new SampleSource(clock), new SampleSource(data)); bad._shDataChannel = 0;
        Check("same data and clock channel is refused", Invalid(bad));
        bad._shDataChannel = -1; Check("unselected data channel is refused", Invalid(bad));
        bad._shDataChannel = 1; bad._sources[1] = null; Check("disabled data channel is refused", Invalid(bad));
        bad._sources[1] = new SampleSource(data, 2000); Check("different source rates are refused", Invalid(bad));
        var broken = new SegmentedHarness(new ThrowingSource(), new SampleSource(data)); broken.Run();
        Check("segmented exception is visible and still calls tail with a fault", broken.TailRan && broken.TailFault
            && broken.ConfigHint.Text != null && broken.ConfigHint.Text.Contains("scripted source error"));
        Console.WriteLine("SEGMENTED APP METHOD PROBE: " + pass + " passed / " + fail + " failed (synthetic; WPF surroundings stubbed)");
        return fail == 0 ? 0 : 1;
    }
}
