// Product handler is inserted verbatim; all UI/dispatcher behavior is fake.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
internal sealed class FakeDispatcher
{
    private readonly List<Action> pending = new List<Action>();
    public void BeginInvoke(Action action) { pending.Add(action); }
    public void Flush() { var copy = pending.ToArray(); pending.Clear(); foreach (Action a in copy) a(); }
}
internal sealed class Label { public string Text = ""; }
internal sealed class ScopeHarness
{
    private int _boardFaultGeneration;
    private int _drainGeneration;
    private bool _running;
    private object _runDevice;
    private readonly FakeDispatcher Dispatcher = new FakeDispatcher();
    private readonly Label ConfigHint = new Label();
    public int Stops;
    private void Stop(string reason) { Stops++; _running = false; ConfigHint.Text = reason; _boardFaultGeneration++; }
    // INSERT_METHODS
    public void Configure(bool running, object device) { _running = running; _runDevice = device; }
    public void Inject(object device, string message) { OnBoardSessionError(device, new DeviceErrorEventArgs(message, null)); }
    public void Retire() { _boardFaultGeneration++; }
    public void SpawnDrain() { _drainGeneration++; }
    public int DrainGeneration { get { return _drainGeneration; } }
    public static string Count(long n) { return FormatCallbackFaultCount(n); }
    public void Dispatch() { Dispatcher.Flush(); }
    public bool Running { get { return _running; } }
    public string Hint { get { return ConfigHint.Text; } }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    public static int Main()
    {
        Check("saturated callback count is displayed as a lower bound", ScopeHarness.Count(long.MaxValue).StartsWith(">=") && ScopeHarness.Count(0) == "0");
        object a = new object(), b = new object();
        var active = new ScopeHarness(); active.Configure(true, a); active.Inject(a, "receive stopped");
        Check("board callback queues work without stopping on receive thread", active.Stops == 0 && active.Running);
        active.Dispatch(); Check("current board fault stops active run and shows reason", active.Stops == 1 && !active.Running && active.Hint.Contains("receive stopped"));
        var startup = new ScopeHarness(); startup.Configure(false, null); startup.Inject(a, "during START");
        startup.Configure(true, a); startup.SpawnDrain(); startup.Dispatch();
        Check("fault during START is not retired by spawning the same run's drain", startup.DrainGeneration == 1 && startup.Stops == 1 && !startup.Running);
        var wrong = new ScopeHarness(); wrong.Configure(true, a); wrong.Inject(b, "other board"); wrong.Dispatch();
        Check("unrelated board cannot stop or overwrite active run", wrong.Stops == 0 && wrong.Running && wrong.Hint == "");
        var stale = new ScopeHarness(); stale.Configure(true, a); stale.Inject(a, "old"); stale.Retire(); stale.Configure(true, a); stale.Dispatch();
        Check("queued old-generation fault cannot stop a new run on same board", stale.Stops == 0 && stale.Running && stale.Hint == "");
        var idle = new ScopeHarness(); idle.Configure(false, null); idle.Inject(a, "idle fault"); idle.Dispatch();
        Check("idle fault is visible without starting a teardown", idle.Stops == 0 && idle.Hint.Contains("idle fault"));
        Console.WriteLine("SCOPE FAULT STOP: " + pass + " passed / " + fail + " failed (fake dispatcher; no WPF/device)");
        return fail == 0 ? 0 : 1;
    }
}
