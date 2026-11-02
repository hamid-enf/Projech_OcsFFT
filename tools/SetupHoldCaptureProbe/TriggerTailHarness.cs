// Synthetic host for the verbatim normal capture worker and its real UI tail.
// Core acquisition is real; dispatcher, WPF, chart, history and device are stubs.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;

internal sealed class ScopeTapProducer { }
internal sealed class ChannelFrontEndState { }
internal sealed class Hint { public string Text; }
internal sealed class Button { public object Content; }
internal sealed class Chart { public int Ranges; public void SetXRange(double a, double b) { Ranges++; } }
internal static class KnobFormat { public static string Engineering(double x, string unit) { return x.ToString(CultureInfo.InvariantCulture) + unit; } }
internal sealed class DelayedDispatcher
{
    public readonly Queue<Action> Queue = new Queue<Action>();
    public void BeginInvoke(Action action) { Queue.Enqueue(action); }
    public void Flush() { while (Queue.Count > 0) Queue.Dequeue()(); }
}
internal class Source : ISampleSource
{
    protected readonly double[] Values; protected int At;
    public double SampleRateHz { get { return 1000; } }
    public long SamplesEmitted { get { return At; } }
    public Source(double[] values) { Values = values; }
    public virtual double[] Generate(int count)
    { int n = Math.Min(count, Values.Length - At); var r = new double[n]; Array.Copy(Values, At, r, 0, n); At += n; return r; }
    public void Reset() { At = 0; }
}
internal sealed class EditDuringCapture : Source
{
    public Action OnGenerate;
    public EditDuringCapture(double[] values) : base(values) { }
    public override double[] Generate(int count)
    { if (OnGenerate != null) { var action = OnGenerate; OnGenerate = null; action(); } return base.Generate(count); }
}
internal sealed class ThrowingSource : Source
{
    public ThrowingSource() : base(new double[0]) { }
    public override double[] Generate(int count) { throw new InvalidOperationException("fixture-acquisition-fault"); }
}
internal sealed class GenerationSource : Source, ILiveSampleSource
{
    public Action DuringWait;
    public GenerationSource() : base(new double[0]) { }
    public override double[] Generate(int count) { return new double[0]; }
    public bool WaitForData(int ms) { DuringWait(); return true; }
}
internal sealed class TailHarness
{
    public readonly object _triggerOptionsGate = new object();
    public ISampleSource[] _sources;
    public int _triggerGeneration = 5, _trigChannel = 0, _trigType = 0, _trigStable = 1, _preSamples = 4, _postSamples = 5;
    public int _setupHoldDataChannel = 1, _displayQueued, _captureCount, Published, History, Stops, Badge, Busy;
    public int HistoryChannel = -1, HistoryType = -1;
    public bool HistoryTriggered; public long HistoryTriggerIndex = -1;
    public bool _stopTriggered = false, _singleShot = true, _viewLocked = false, _running = true, DisplayFault;
    public double _trigBand = .05, _trigLevel = .5, _lastWindowT0 = -1, _lastWindowSpanSeconds = 2;
    public ScopeChannel[] _chanCfg = { new ScopeChannel() };
    public TriggerEdge _trigEdge = TriggerEdge.Rising;
    public TriggerCoupling _trigCoupling = TriggerCoupling.DC;
    public readonly DelayedDispatcher Dispatcher = new DelayedDispatcher();
    public readonly Hint ConfigHint = new Hint();
    public readonly Button RunButton = new Button { Content = "Stop" };
    public readonly Chart ScopeChart = new Chart();
    public TailHarness(ISampleSource source) { _sources = new[] { source }; }
    private void RefreshTriggerWindow() { }
    private IStreamTrigger BuildAdvancedTrigger(double rate, double level) { throw new InvalidOperationException("unused advanced fixture"); }
    private ChannelFrontEndState[] ApplyChannelFrontEnd(TriggeredCaptureResult result, out long epoch)
    { epoch = 0; if (DisplayFault) throw new InvalidOperationException("fixture-display-fault"); return null; }
    private void PushCaptureHistory(TriggeredCaptureResult r, int channel, int type)
    { History++; HistoryChannel = channel; HistoryType = type; HistoryTriggered = r.Triggered; HistoryTriggerIndex = r.TriggerAbsoluteIndex; }
    private bool TryPublishTriggeredDisplay(TriggerDisplay d) { Published++; return true; }
    private void DisplayLatestTriggered() { _captureCount++; }
    private void StopRunDevice() { Stops++; }
    private void RefreshTransferPendingBadge() { Badge++; }
    private void UpdateStatus() { }
    private void ReportWorkbenchBusy() { Busy++; }
    private sealed class TriggerDisplay
    { public TriggerDisplay(TriggeredCaptureResult capture, int generation, ScopeTapProducer producer, ChannelFrontEndState[] states, long epoch) { } }
    // BEGIN_METHODS_INSERTED_HERE
    // END_METHODS_INSERTED_HERE
    public void Run(int generation)
    { bool faulted = CollectTriggeredWindows(generation, null); TriggerLoopTail(generation, faulted); }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static Source Edge()
    { var data = new double[50]; for (int i = 20; i < data.Length; i++) data[i] = 1; return new Source(data); }
    public static int Main()
    {
        var success = new TailHarness(Edge()); success.Run(5);
        Check("normal worker queues one actual edge window and history", success.Published == 1 && success.History == 1 && success.Stops == 0);
        success.Dispatcher.Flush();
        Check("successful single tail stops the device and reports held capture", !success._running && success.Stops == 1
            && (string)success.RunButton.Content == "Run" && success._captureCount == 1
            && success.ConfigHint.Text.Contains("held on screen") && success.ScopeChart.Ranges == 1);
        var invData = new double[50]; for (int i = 20; i < invData.Length; i++) invData[i] = -1;
        var inverted = new TailHarness(new Source(invData));
        inverted._chanCfg[0].Configure(1, ChannelCoupling.DC, false, true);
        inverted.Run(5); inverted.Dispatcher.Flush();
        Check("normal capture uses the displayed rising edge for an inverted channel",
            inverted.Published == 1 && inverted.History == 1 && inverted.Stops == 1);
        var edgeData = new double[50]; for (int i = 20; i < edgeData.Length; i++) edgeData[i] = 1;
        var editSource = new EditDuringCapture(edgeData); var edited = new TailHarness(editSource);
        editSource.OnGenerate = delegate { lock (edited._triggerOptionsGate) { edited._trigChannel = 1; edited._trigType = 11; } };
        edited.Run(5); edited.Dispatcher.Flush();
        Check("normal capture and history keep the armed channel and family during live edit",
            edited.Published == 1 && edited.History == 1 && edited.HistoryChannel == 0 && edited.HistoryType == 0 && edited.Stops == 1);
        var invertSource = new EditDuringCapture(edgeData); var invertEdited = new TailHarness(invertSource);
        invertSource.OnGenerate = delegate { lock (invertEdited._triggerOptionsGate)
        { invertEdited._chanCfg[0].Configure(1, ChannelCoupling.DC, false, true); invertEdited._trigLevel = 2; } };
        invertEdited.Run(5); invertEdited.Dispatcher.Flush();
        Check("front-end and threshold edits during an armed capture do not replace the armed comparator",
            invertEdited._chanCfg[0].Invert && invertEdited._trigLevel == 2 && invertEdited.HistoryTriggered
            && invertEdited.HistoryTriggerIndex == 20 && invertEdited.Stops == 1);
        var bad = new TailHarness(new ThrowingSource()); bad._captureCount = 2; bad.Run(5); bad.Dispatcher.Flush();
        Check("acquisition fault stops device and is not overwritten by success text", !bad._running && bad.Stops == 1
            && bad.ConfigHint.Text.Contains("fixture-acquisition-fault") && !bad.ConfigHint.Text.Contains("held on screen"));
        var display = new TailHarness(Edge()); display._captureCount = 1; display.DisplayFault = true; display.Run(5); display.Dispatcher.Flush();
        Check("display-path fault stops device and remains visible", !display._running && display.Stops == 1
            && display.ConfigHint.Text.Contains("fixture-display-fault") && display.Published == 0);
        var delayedTail = new TailHarness(Edge()); delayedTail.Run(5); delayedTail._triggerGeneration = 6; delayedTail.Dispatcher.Flush();
        Check("queued stale tail cannot stop or alter the successor run", delayedTail._running && delayedTail.Stops == 0
            && (string)delayedTail.RunButton.Content == "Stop");
        var live = new GenerationSource(); var changed = new TailHarness(live); live.DuringWait = delegate { changed._triggerGeneration++; };
        changed.Run(5); changed.Dispatcher.Flush();
        Check("generation change while waiting cancels without consuming or publishing", changed._running && changed.Stops == 0
            && changed.Published == 0 && changed.History == 0 && live.SamplesEmitted == 0);
        var staleFault = new TailHarness(new ThrowingSource()); staleFault.ConfigHint.Text = "successor";
        staleFault.Run(5); staleFault._triggerGeneration = 6; staleFault.Dispatcher.Flush();
        Check("queued stale fault hint and tail leave successor untouched", staleFault.ConfigHint.Text == "successor"
            && staleFault.Stops == 0 && staleFault._running);
        Console.WriteLine("ACTUAL NORMAL WORKER + TAIL: " + pass + " passed / " + fail + " failed (stub dispatcher/device; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
