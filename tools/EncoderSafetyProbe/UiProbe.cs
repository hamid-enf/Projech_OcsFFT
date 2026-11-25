// A deterministic dispatcher/control double wraps the four actual encoder UI
// method bodies extracted at test time. The real EnfDevice and Core encoder
// assemblies run against the scripted PatternBoard. This is not WPF/board I/O.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class ProbeButton { public object Content; }
    public sealed class ProbeText { public string Text; }
    public sealed class ProbeDispatcher
    {
        private readonly Queue<Action> actions = new Queue<Action>();
        public void BeginInvoke(Action a) { lock (actions) { actions.Enqueue(a); Monitor.PulseAll(actions); } }
        public bool WaitForAction(int milliseconds)
        {
            lock (actions) { if (actions.Count == 0) Monitor.Wait(actions, milliseconds); return actions.Count > 0; }
        }
        public void PumpOne()
        { Action a; lock (actions) { if (actions.Count == 0) throw new Exception("empty dispatcher queue"); a = actions.Dequeue(); } a(); }
    }
    public partial class DigitalScopeWindow
    {
        private readonly List<PwmOutputInfo> _encoderBoardOutputs = new List<PwmOutputInfo>();
        private volatile bool _encoderCancel;
        private bool _encoderRunning, _encoderContinuousArmed, _hardwareLive = true;
        private int[] _activeEncoderOutputs = new int[0];
        private readonly ProbeButton _encRunBtn = new ProbeButton();
        private readonly ProbeText _encVerdictText = new ProbeText();
        public readonly ProbeDispatcher Dispatcher = new ProbeDispatcher();
        public EnfDevice Board;
        public CompiledProtocolPlan Plan;
        public bool Running { get { return _encoderRunning; } }
        public string Verdict { get { return _encVerdictText.Text; } }
        public void UseCaps() { _encoderBoardOutputs.Clear(); _encoderBoardOutputs.AddRange(Board.Capabilities.PwmOutputs); }
        private EnfDevice SessionBoard() { return Board; }
        private CompiledProtocolPlan BuildCurrentEncoderPlan(out int parity, out int cpol, out int cpha)
        { parity = cpol = cpha = 0; return Plan; }
        private void PaintEncoderPlanOnPreview(CompiledProtocolPlan plan, bool verified) { }
        private static string FormatDurationEngineering(double seconds) { return seconds.ToString(CultureInfo.InvariantCulture); }
        public bool Fire(CompiledProtocolPlan plan, ProtocolBurstSegment segment) { return FireHardwareBurstSegment(Board, plan, segment); }
        public void Run() { OnEncoderRunHardware(null, new RoutedEventArgs()); }
        public void Stop() { OnEncoderStopHardware(null, new RoutedEventArgs()); }
        // The actual product method bodies are compiled in the generated partial.
    }
}

internal static class EncoderUiProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    private static CompiledProtocolPlan Uart(EncoderRepeatMode repeat)
    {
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Uart,
            new List<ProtocolQueueCommand> { new ProtocolQueueCommand { Payload = "45", PostGapTicks = 8 } },
            9600, 0, 0, 0, repeat, 1, new[] { 7 }, new[] { 5 }, new[] { true });
    }
    private static CompiledProtocolPlan Spi(int count)
    {
        var payload = new System.Text.StringBuilder();
        for (int i = 0; i < count; i++) { if (i > 0) payload.Append(' '); payload.Append((i & 255).ToString("X2")); }
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Spi,
            new List<ProtocolQueueCommand> { new ProtocolQueueCommand { Payload = payload.ToString(), PostGapTicks = 8 } },
            250000, 0, 0, 0, EncoderRepeatMode.SingleShot, 1,
            new[] { 0, 1, 2 }, new[] { 2, 3, 4 }, new[] { true, true, true });
    }
    private static CompiledProtocolPlan TwoWires()
    {
        CompiledProtocolPlan p = Uart(EncoderRepeatMode.SingleShot);
        p.Outputs = new[] { 7, 0 }; p.Roles = new[] { "TX", "other" };
        foreach (var s in p.Segments) s.RoleDuties = new[] { s.RoleDuties[0], s.RoleDuties[0] };
        return p;
    }
    private static bool WaitUntil(Func<bool> predicate)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 5000) { if (predicate()) return true; Thread.Sleep(2); }
        return predicate();
    }
    private static bool PumpCompletion(Enf.OcsFFT.App.Views.DigitalScopeWindow ui)
    {
        if (!ui.Dispatcher.WaitForAction(5000)) return false;
        ui.Dispatcher.PumpOne(); return true;
    }
    public static int Main()
    {
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d }; ui.UseCaps();
            var p = TwoWires(); p.Outputs = new[] { 7, 7 }; bool bad = false;
            try { ui.Fire(p, p.Segments[0]); } catch (InvalidOperationException) { bad = true; }
            Check("duplicate multi-wire output rejected before upload", bad && b.Plans == 0);
            p.Outputs = new[] { 7, 8 }; bad = false;
            try { ui.Fire(p, p.Segments[0]); } catch (InvalidOperationException) { bad = true; }
            Check("unrepresentable sync output rejected before upload", bad && b.Plans == 0);
            p.Outputs = new[] { 7, 0 };
            Check("valid multi-wire plan uploads and acknowledges sync", ui.Fire(p, p.Segments[0]) && b.Chunks == 2);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            b.Sync = SyncMode.Partial; d.Open();
            var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = TwoWires() }; ui.UseCaps(); ui.Run();
            bool first = PumpCompletion(ui); bool second = first && PumpCompletion(ui);
            Check("partial sync error stops every selected output", second && b.Stops == 2 && !ui.Running
                && ui.Verdict.Contains("Hardware TX error") && ui.Verdict.Contains("Stop commands acknowledged"),
                "stops=" + b.Stops + " verdict=" + ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            b.Sync = SyncMode.Unsupported; b.FailStop = true; d.Open();
            var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = TwoWires() }; ui.UseCaps(); ui.Run();
            bool first = PumpCompletion(ui); bool second = first && PumpCompletion(ui);
            Check("unsupported sync refuses fallback and reports stop failure", second && b.Stops == 2
                && ui.Verdict.Contains("no sequential fallback") && ui.Verdict.Contains("Stop NOT acknowledged"), ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Uart(EncoderRepeatMode.ContinuousLoop) }; ui.UseCaps(); ui.Run();
            bool queued = ui.Dispatcher.WaitForAction(5000); ui.Run(); // click after worker finished, before UI completion
            if (queued) ui.Dispatcher.PumpOne();
            bool done = queued && PumpCompletion(ui);
            Check("late cancel before completion still stops the continuous output", done && b.Stops == 1 && !ui.Running
                && ui.Verdict.Contains("cancellation requested") && ui.Verdict.Contains("pin state not measured"),
                "stops=" + b.Stops + " verdict=" + ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Uart(EncoderRepeatMode.ContinuousLoop) }; ui.UseCaps(); ui.Run();
            bool done = PumpCompletion(ui);
            Check("continuous DMA stays armed after upload acknowledgement", done && ui.Running
                && ui.Verdict.Contains("running until Stop"), ui.Verdict);
            if (done) ui.Run(); // the Run button is now an actual stop, not a dead cancel flag
            Check("continuous Run/Stop click parks output", done && !ui.Running && b.Stops == 1,
                "stops=" + b.Stops);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            b.ChunkEntered = new ManualResetEvent(false); b.ReleaseChunk = new ManualResetEvent(false); d.Open();
            var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Uart(EncoderRepeatMode.ContinuousLoop) }; ui.UseCaps(); ui.Run();
            bool blocked = b.ChunkEntered.WaitOne(5000); if (blocked) ui.Run(); b.ReleaseChunk.Set();
            bool first = PumpCompletion(ui); bool second = first && PumpCompletion(ui);
            Check("cancel during upload stops after the command batch", blocked && second && b.Stops == 1 && !ui.Running
                && ui.Verdict.Contains("cancellation requested"), "stops=" + b.Stops + " verdict=" + ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Uart(EncoderRepeatMode.SingleShot) }; ui.UseCaps(); ui.Run();
            bool done = PumpCompletion(ui);
            Check("success reports acknowledged upload, not measured completion", done && !ui.Running
                && ui.Verdict.Contains("upload acknowledged") && ui.Verdict.Contains("Completion and pin waveform not measured"), ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var plan = Spi(4); int t = plan.CommandSpans[0].StartTick + 6;
            plan.PreviewWords[t] ^= 1u << 1; plan.PreviewWords[t + 1] ^= 1u << 1;
            var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = plan }; ui.UseCaps(); ui.Run();
            Check("SPI preview mismatch refuses UI hardware TX before any upload", !ui.Running && b.Plans == 0
                && ui.Verdict.Contains("did not match") && ui.Verdict.Contains("not started"), ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Spi(128) }; ui.UseCaps(); ui.Run();
            Check("128-byte SPI command refuses non-atomic hardware TX before upload", !ui.Running && b.Plans == 0
                && ui.Verdict.Contains("cannot fit") && ui.Verdict.Contains("refused"), ui.Verdict);
        }
        using (var b = new PatternBoard(PatternMode.Good))
        using (var d = new EnfDevice(b, b, null))
        {
            d.Open(); var ui = new Enf.OcsFFT.App.Views.DigitalScopeWindow { Board = d, Plan = Spi(127) }; ui.UseCaps(); ui.Run();
            bool done = PumpCompletion(ui);
            Check("127-byte SPI command reaches fake upload and synchronized start", done && !ui.Running && b.Plans == 3
                && ui.Verdict.Contains("upload acknowledged") && ui.Verdict.Contains("not measured"),
                "plans=" + b.Plans + " verdict=" + ui.Verdict);
        }
        Console.WriteLine("Encoder fake-UI probe: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
