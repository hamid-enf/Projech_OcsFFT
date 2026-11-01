// Real history publication methods and Core HistoryStore/SegmentedCollector.
// Front-end processing, dispatcher and display are stubs, not WPF or hardware.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;
internal sealed class ScopeTapProducer { }
internal sealed class ChannelFrontEndState { }
internal sealed class ImmediateDispatcher { public void BeginInvoke(Action action) { action(); } }
internal sealed class Source : ISampleSource
{
    public double SampleRateHz { get; private set; } public long SamplesEmitted { get { return 0; } }
    public Source(double rate) { SampleRateHz = rate; } public double[] Generate(int n) { return new double[0]; } public void Reset() { }
}
internal sealed class HistoryHarness
{
    public ISampleSource[] _sources = { new Source(1000), new Source(2000) };
    public int _trigChannel = 1, _trigType = 4, _triggerGeneration = 5, _segmentCount = 1;
    public readonly HistoryStore _history = new HistoryStore(4);
    public readonly Dictionary<int, int[]> _historyChannelMap = new Dictionary<int, int[]>();
    public readonly Dictionary<int, int> _historyTriggerOffsets = new Dictionary<int, int>();
    public readonly ImmediateDispatcher Dispatcher = new ImmediateDispatcher();
    public TriggeredCaptureResult Shown;
    private ChannelFrontEndState[] ApplyChannelFrontEnd(TriggeredCaptureResult result, out long epoch) { epoch = 0; return null; }
    private void DisplayTriggered(TriggeredCaptureResult result, bool running, ScopeTapProducer producer, ChannelFrontEndState[] states, long epoch) { Shown = result; }
    private void RefreshHistoryList() { }
    // BEGIN_METHODS_INSERTED_HERE
    // END_METHODS_INSERTED_HERE
    public void Normal(TriggeredCaptureResult result, int ch, int type) { PushCaptureHistory(result, ch, type); }
    public void Segment(SegmentedCollector collector, Queue<double>[] queues, int ch, int type)
    { PushSegmentHistory(collector, queues, 0, 5, null, ch, type); }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    public static int Main()
    {
        var h = new HistoryHarness(); var clock = new double[9]; var data = new double[9];
        for (int i = 0; i < 9; i++) { clock[i] = i; data[i] = 100 + i; }
        var normal = new TriggeredCaptureResult { Windows = new[] { clock, data }, Triggered = true, TriggerIndexInWindow = 4 };
        h.Normal(normal, 0, 11); var entry = h._history.MostRecent;
        Check("normal history uses armed channel rate and family after a live edit", entry != null && entry.SampleRateHz == 1000
            && entry.Detail.Contains("setup&hold CH1") && entry.Channels[0] == clock && entry.Channels[1] == data
            && h._historyTriggerOffsets[entry.Id] == 4 && h._historyChannelMap[entry.Id][0] == 0 && h._historyChannelMap[entry.Id][1] == 1);
        var detector = new EdgeStreamTrigger(.5, TriggerEdge.Rising);
        var collector = new SegmentedCollector(detector, 4, 5, 1, 0, 0);
        var queue = new Queue<double>();
        for (int i = 0; i < 50 && !collector.Finished; i++)
        { queue.Enqueue(100 + i); while (queue.Count > 9) queue.Dequeue(); collector.Feed(i, i < 20 ? 0 : 1); }
        Check("fixture captures one actual complete segment", collector.SegmentCount == 1 && collector.Segments()[0].Complete);
        h.Segment(collector, new Queue<double>[] { null, queue }, 0, 11); entry = h._history.MostRecent;
        bool shape = entry != null && entry.SampleRateHz == 1000 && entry.Detail.Contains("setup&hold CH1")
            && entry.Channels.Length == 2 && entry.Channels[0].Length == 9 && entry.Channels[1].Length == 9
            && entry.Channels[1][0] == 116 && entry.Channels[1][8] == 124 && h._historyTriggerOffsets[entry.Id] == 4
            && h._historyChannelMap[entry.Id][0] == 0 && h._historyChannelMap[entry.Id][1] == 1;
        Check("actual segmented history uses the frozen channel, data and family", shape);
        Check("actual segmented display receives the same frozen channel windows", h.Shown != null
            && h.Shown.Windows[0] == entry.Channels[0] && h.Shown.Windows[1] == entry.Channels[1]);
        Console.WriteLine("ACTUAL TRIGGER HISTORY: " + pass + " passed / " + fail + " failed (stub frontend/display; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
