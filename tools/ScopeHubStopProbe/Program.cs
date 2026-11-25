// The real ScopeTapHub and real Core/Transport, with synthetic producer feeds.
// Scope policy helpers are extracted verbatim; this is not WPF or hardware.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

internal static class ScopePolicies
{
    // INJECT_BUNDLE_POLICY
    // INJECT_HINT_POLICY
    internal static bool Gate(bool device, StreamPump pump, int stages, int taps)
    { return HasDetachedRunBundle(device, pump, stages, taps); }
    internal static string Hint(string current, string account)
    { return CombineStopAccountingHint(current, account); }
}

internal static class ScopeHubStopProbe
{
    private static int passed, failed;
    private static string logDir;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (ok) passed++; else failed++;
    }
    private static object PrivateGate(Type type, object instance)
    {
        var field = type.GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("channel gate absent");
        return field.GetValue(instance);
    }
    private static object LoggerGate()
    {
        return typeof(Log).GetField("Gate", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
    }
    private static ScopeTapProducer Start()
    {
        ScopeTapProducer owner;
        ScopeTapHub.RunStarted(1, 1000, "rolling", 16, AcquisitionProvenance.AssumedRaw(1000, 1000), out owner);
        return owner;
    }
    private static void Feed(ScopeTapProducer owner, params double[] values)
    {
        if (!ScopeTapHub.TryFeedChunk(owner, 0, values, null)) throw new InvalidOperationException("synthetic feed refused");
    }
    private static string LogText()
    {
        string text = "";
        try { foreach (string p in Directory.GetFiles(logDir, "*.log")) text += File.ReadAllText(p); }
        catch (IOException) { }
        return text;
    }
    private static bool WaitLog(string s)
    { return SpinWait.SpinUntil(() => LogText().Contains(s), 5000); }
    private static Thread StopOnWorker(ScopeTapProducer owner, ManualResetEvent done, bool[] result)
    {
        var thread = new Thread(delegate() { try { result[0] = ScopeTapHub.TryRunStopped(owner); } finally { done.Set(); } });
        thread.IsBackground = true; thread.Start(); return thread;
    }

    private static void BusyChannel()
    {
        ScopeTapProducer owner = Start(); Feed(owner, 1, 2, 3); long run = ScopeTapHub.Current.RunId;
        object gate = PrivateGate(typeof(ScopeTapChannel), ScopeTapHub.Channels[0]);
        var done = new ManualResetEvent(false); var result = new bool[1]; Thread worker;
        Monitor.Enter(gate);
        try
        {
            worker = StopOnWorker(owner, done, result);
            bool returned = done.WaitOne(1200);
            Check(returned && result[0], "stop returns while an unrelated reader owns channel gate");
            Check(!ScopeTapHub.Current.Running, "run header stops even while the channel is busy");
        }
        finally { Monitor.Exit(gate); }
        Check(done.WaitOne(4000), "blocked legacy control and new stop eventually return");
        Check(WaitLog("run=" + run + " unavailable: channel gate busy."), "busy diagnostic is named for its actual run");
        double[] buffer = new double[8]; int n = ScopeTapHub.Channels[0].SnapshotLatest(buffer);
        Check(n == 3 && buffer[0] == 1 && buffer[2] == 3, "stopping retains observed ring data");
        Check(!ScopeTapHub.TryFeedChunk(owner, 0, new[] { 99.0 }, null), "retired producer cannot feed afterward");
        worker.Join(2000); done.Dispose();
    }

    private static void BusyLoggerAndSnapshotIdentity()
    {
        ScopeTapProducer old = Start(); Feed(old, 7); Feed(old, 8); long id = ScopeTapHub.Current.RunId;
        var done = new ManualResetEvent(false); var result = new bool[1]; Thread worker;
        object gate = LoggerGate(); Monitor.Enter(gate);
        try
        {
            worker = StopOnWorker(old, done, result);
            bool returned = done.WaitOne(1200);
            Check(returned && result[0], "stop does not wait for the shared logging gate");
            if (returned)
            {
                var successor = Start(); Feed(successor, 20); Feed(successor, 21); Feed(successor, 22);
                Check(ScopeTapHub.Current.RunId != id, "successor gets a distinct run id while old report waits");
                // Leave successor running until the logger gate is free.
            }
            else Check(false, "successor gets a distinct run id while old report waits");
        }
        finally { Monitor.Exit(gate); }
        Check(done.WaitOne(4000), "stop eventually returns after logger release");
        Check(WaitLog("run=" + id + ": feeds n=2"), "delayed old report keeps its own run id and immutable count");
        worker.Join(2000); done.Dispose();
        var current = ScopeTapHub.Current;
        if (current.Running) ScopeTapHub.TryRunStopped(current.Producer);
    }

    private static void ReplacedRun()
    {
        var owner = Start(); Feed(owner, 31); long id = ScopeTapHub.Current.RunId;
        // Deliberate channel-state injection models a concurrent new clear;
        // do not claim this exact ordering occurred on Windows.
        ScopeTapHub.Channels[0].Clear(id + 1000);
        var method = typeof(ScopeTapChannel).GetMethod("TryLockReportForRun", BindingFlags.Instance | BindingFlags.NonPublic);
        bool stale = false, empty = false;
        if (method != null)
        {
            object[] args = { id, null, false };
            bool read = (bool)method.Invoke(ScopeTapHub.Channels[0], args);
            stale = read && (bool)args[2]; empty = args[1] == null;
        }
        Check(stale && empty, "newer channel clear cannot be reported as old-run statistics");
        ScopeTapHub.TryRunStopped(owner);
        Check(WaitLog("run=" + id + " unavailable: a newer run already reset the channel."),
            "replaced diagnostic is explicitly unknown, not relabeled");
    }

    private static void BoundedDiagnostics()
    {
        var pending = typeof(ScopeTapHub).GetField("_pendingStopReports", BindingFlags.Static | BindingFlags.NonPublic);
        var skipped = typeof(ScopeTapHub).GetProperty("SkippedStopLockReports", BindingFlags.Public | BindingFlags.Static);
        if (pending == null || skipped == null)
        {
            Check(false, "diagnostic backlog is bounded and named");
            Check(false, "diagnostic skips are not called sample loss");
            return;
        }
        if (!SpinWait.SpinUntil(() => (int)pending.GetValue(null) == 0, 8000))
            throw new InvalidOperationException("prior reports did not drain");
        int before = (int)skipped.GetValue(null, null);
        object gate = LoggerGate(); Monitor.Enter(gate);
        ScopeTapProducer last = null;
        try
        {
            for (int i = 0; i < 12; i++)
            {
                last = Start(); Feed(last, i + 1); if (!ScopeTapHub.TryRunStopped(last)) throw new InvalidOperationException("stop refused");
            }
            int dropped = (int)skipped.GetValue(null, null) - before;
            double[] buffer = new double[2]; int n = ScopeTapHub.Channels[0].SnapshotLatest(buffer);
            Check(dropped >= 4 && (int)pending.GetValue(null) <= 8 && n == 1 && buffer[0] == 12,
                "diagnostic backlog is bounded and named");
        }
        finally { Monitor.Exit(gate); }
        Check(SpinWait.SpinUntil(() => (int)pending.GetValue(null) == 0, 8000)
            && WaitLog("this is not a count of lost samples."), "diagnostic skips are not called sample loss");
    }

    private static void SaturatingDiagnostics()
    {
        var value = typeof(ScopeTapHub).GetField("_skippedStopReports", BindingFlags.Static | BindingFlags.NonPublic);
        var increment = typeof(ScopeTapHub).GetMethod("CountSkippedStopReport", BindingFlags.Static | BindingFlags.NonPublic);
        if (value == null || increment == null)
        {
            Check(false, "diagnostic skip counter saturates under concurrent increments");
            return;
        }
        int saved = (int)value.GetValue(null);
        value.SetValue(null, int.MaxValue - 10); // synthetic boundary injection
        var threads = new Thread[32];
        for (int i = 0; i < threads.Length; i++)
        {
            threads[i] = new Thread(delegate() { increment.Invoke(null, null); });
            threads[i].Start();
        }
        foreach (var thread in threads) thread.Join();
        Check((int)value.GetValue(null) == int.MaxValue, "diagnostic skip counter saturates under concurrent increments");
        value.SetValue(null, saved); // isolate later fixture assertions
    }

    private static void Policies()
    {
        var pump = new StreamPump("scope policy");
        Check(!ScopePolicies.Gate(false, null, 0, 0), "empty stop chain does not gate a new run");
        Check(ScopePolicies.Gate(true, null, 0, 0), "live device gates on its retiring chain");
        Check(ScopePolicies.Gate(false, pump, 0, 0), "device-less old pump also gates a successor");
        Check(ScopePolicies.Gate(false, null, 1, 0), "device-less old stage also gates a successor");
        Check(ScopePolicies.Gate(false, null, 0, 1), "device-less old tap also gates a successor");
        Check(ScopePolicies.Hint("device fault", "account 2") == "device fault account 2", "delayed account preserves existing fault reason");
        Check(ScopePolicies.Hint("", "account 2") == "account 2" && ScopePolicies.Hint(null, "account 2") == "account 2", "empty reason uses the account directly");
        pump.Dispose();
    }

    public static int Main(string[] args)
    {
        try
        {
            logDir = Path.GetFullPath(args[0]); Directory.CreateDirectory(logDir); Log.Init(logDir, false);
            BusyChannel(); BusyLoggerAndSnapshotIdentity(); ReplacedRun(); BoundedDiagnostics(); SaturatingDiagnostics(); Policies();
        }
        catch (Exception ex) { failed++; Console.WriteLine("ERROR " + ex); }
        Console.WriteLine("SCOPE HUB STOP: {0} passed / {1} failed; synthetic hub and threads only", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
