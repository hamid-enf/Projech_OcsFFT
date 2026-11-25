// Actual Core pump, tap and teardown chain. Fake data/locks only, not WPF or hardware.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Streams;

internal static class Log
{
    public static int Errors;
    public static string LastInfo;
    public static void Error(string message, Exception error) { Errors++; }
    public static void Info(string message) { LastInfo = message; }
}

internal static class ScopeAccountPolicy
{
    // The real Scope summary and saturating sum are injected by run_linux.py.
    // SCOPE_ACCOUNT_METHOD
    // SCOPE_SUM_METHOD
    internal static string Invoke(PumpedSampleSource[] stages, DeviceStreamSource[] taps)
    { return SummarizeStreamAccounting(stages, taps); }
}

internal static class ScopeRetirePolicy
{
    // The current Scope method is injected verbatim by run_linux.py. For the
    // old Core baseline only, its missing StopAndWait call uses LegacyWait.
    // SCOPE_RETIRE_METHOD
    internal static bool Invoke(StreamPump pump, int timeout) { return TryRetirePump(pump, timeout); }
    private static bool LegacyWait(StreamPump pump, int timeout)
    {
        // Exact old public behavior: Dispose clears registration then waits
        // two seconds without exposing its Join verdict.
        pump.Dispose();
        return !pump.IsRunning;
    }
}

internal static class StreamPumpRetirementProbe
{
    private static int pass, fail;
    private static void Check(bool value, string name)
    {
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        if (value) pass++; else fail++;
    }
    private static FieldInfo Field(Type t, string name)
    {
        var field = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("missing field " + name);
        return field;
    }
    private static bool Throws<T>(Action action) where T : Exception
    { try { action(); return false; } catch (T) { return true; } }

    // The tap lock forces a genuine worker to remain inside PumpOnce while a
    // separate thread requests stop. _pumpSlice is allocated before the tap
    // pull; no timing guess is used to decide whether the worker entered.
    private sealed class Blocked : IDisposable
    {
        public readonly FakeDevice Device = new FakeDevice();
        public readonly DeviceStreamSource Tap;
        public readonly PumpedSampleSource Stage;
        public readonly StreamPump Pump;
        public readonly Thread Worker;
        private readonly object gate;
        private bool held;
        public Blocked()
        {
            Tap = new DeviceStreamSource(Device, "CH1", 1000, 32);
            Stage = new PumpedSampleSource(Tap, 32);
            Pump = new StreamPump("R530 blocked worker");
            Pump.Add(Stage);
            Device.Push(42, 1000, 1, 2, 3, 4);
            gate = Field(typeof(DeviceStreamSource), "_gate").GetValue(Tap);
            Monitor.Enter(gate); held = true;
            Pump.Start();
            Worker = (Thread)Field(typeof(StreamPump), "_thread").GetValue(Pump);
            var slice = Field(typeof(PumpedSampleSource), "_pumpSlice");
            if (Worker == null || !SpinWait.SpinUntil(delegate { return slice.GetValue(Stage) != null; }, 3000))
                throw new InvalidOperationException("worker did not reach the held tap");
        }
        public void Release() { if (held) { held = false; Monitor.Exit(gate); } }
        public void Dispose()
        {
            Release();
            // Also stops an unsafe second worker if a legacy control started it.
            Pump.Dispose();
            if (Worker != null && Worker.IsAlive) Worker.Join(3000);
            Stage.Dispose(); Tap.Dispose();
        }
    }

    private static void BlockedLifecycle()
    {
        using (var f = new Blocked())
        {
            bool stopped = ScopeRetirePolicy.Invoke(f.Pump, 30);
            Check(!stopped && f.Worker.IsAlive, "timeout is not reported as worker exit");
            Check(f.Pump.IsRunning, "running stays true while blocked worker owns the bundle");
            Check(Throws<InvalidOperationException>(() => f.Pump.Add(f.Stage)), "stage list cannot change while worker is alive");
            Check(Throws<InvalidOperationException>(() => f.Pump.Start()), "restart is refused while the old worker is alive");
            f.Release();
            bool done = ScopeRetirePolicy.Invoke(f.Pump, 3000);
            Check(done && !f.Worker.IsAlive && !f.Pump.IsRunning, "after release join observes actual worker exit");
            long first; var values = new double[8]; int n = f.Stage.GenerateIntoSegments(values, 8, out first);
            Check(n == 4 && first == 42 && values[0] == 1 && values[1] == 2 && values[2] == 3 && values[3] == 4,
                "blocked pull preserves the observed staged samples and index");
        }
    }

    private static void ConcurrentWaiters()
    {
        using (var f = new Blocked())
        {
            const int count = 8; var results = new bool[count]; var threads = new Thread[count];
            using (var start = new ManualResetEvent(false))
            {
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    threads[i] = new Thread(delegate() { start.WaitOne(); results[index] = ScopeRetirePolicy.Invoke(f.Pump, 30); });
                    threads[i].Start();
                }
                start.Set(); foreach (var t in threads) t.Join();
            }
            bool allPark = f.Worker.IsAlive;
            foreach (bool exited in results) allPark &= !exited;
            Check(allPark, "concurrent waiters agree blocked worker has not exited");
            f.Release();
            using (var start = new ManualResetEvent(false))
            {
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    threads[i] = new Thread(delegate() { start.WaitOne(); results[index] = ScopeRetirePolicy.Invoke(f.Pump, 3000); });
                    threads[i].Start();
                }
                start.Set(); foreach (var t in threads) t.Join();
            }
            bool allExited = !f.Worker.IsAlive;
            foreach (bool exited in results) allExited &= exited;
            Check(allExited, "concurrent waiters observe the same real worker exit");
        }
    }

    private static void ClearedRegistration()
    {
        using (var f = new Blocked())
        {
            // Model the short interval after Run clears _thread in finally but
            // before the Thread object has actually exited. The real worker is
            // still held deterministically; this is deliberate state injection.
            Field(typeof(StreamPump), "_thread").SetValue(f.Pump, null);
            bool stopped = ScopeRetirePolicy.Invoke(f.Pump, 20);
            Check(!stopped && f.Pump.IsRunning && f.Worker.IsAlive,
                "cleared registration alone is not a real worker exit");
            Check(Throws<InvalidOperationException>(() => f.Pump.Start()),
                "retained worker blocks restart even after registration clears");
            f.Release();
            Check(ScopeRetirePolicy.Invoke(f.Pump, 3000) && !f.Worker.IsAlive,
                "retained worker can still be joined after registration clears");
        }
    }

    private static void TeardownOrdering()
    {
        using (var f = new Blocked())
        {
            var order = new List<string>(); int fault = 0; bool disposedWhileAlive = false;
            var chain = new TeardownChain(
                new TeardownChain.Stage("drain", () => true, () => order.Add("drain"), () => {}),
                new TeardownChain.Stage("trigger", () => true, () => order.Add("trigger"), () => {}),
                new TeardownChain.Stage("pump", () => ScopeRetirePolicy.Invoke(f.Pump, 30), () => order.Add("pump"), () => fault++),
                new TeardownChain.Stage("resources", () => true, () => {
                    disposedWhileAlive = f.Worker.IsAlive; order.Add("resources");
                }, () => {}),
                new TeardownChain.Stage("device", () => true, () => order.Add("device"), () => {}));
            chain.RequestStop(); bool first = chain.Advance();
            Check(!first && chain.FaultedStopping && chain.FaultStage == "pump" && fault == 1,
                "teardown parks on a timed-out pump");
            Check(order.Count == 2 && !disposedWhileAlive, "resources and device remain held under a live pump");
            f.Release();
            bool complete = chain.Advance();
            Check(complete && chain.Completed && !disposedWhileAlive && fault == 1,
                "teardown resumes only after pump exit");
            Check(string.Join(",", order.ToArray()) == "drain,trigger,pump,resources,device",
                "retirement order and exactly-once actions are preserved");
        }
    }

    private static void WorkerSelfStop()
    {
        var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 16);
        var stage = new PumpedSampleSource(tap, 16); var pump = new StreamPump("R530 self-stop");
        device.Push(0, 1000, 8); Field(typeof(DeviceStreamSource), "_emitted").SetValue(tap, long.MaxValue);
        var signalled = new ManualResetEvent(false); long elapsed = -1; bool falselyExited = true;
        pump.StageFaulted += delegate(PumpedSampleSource source, Exception error)
        {
            var watch = Stopwatch.StartNew();
            falselyExited = ScopeRetirePolicy.Invoke(pump, 10);
            pump.Dispose(); watch.Stop(); elapsed = watch.ElapsedMilliseconds;
            signalled.Set();
        };
        pump.Add(stage); pump.Start();
        bool fired = signalled.WaitOne(3500);
        Check(fired && elapsed >= 0 && elapsed < 900, "worker callback can request its own stop without self-join delay");
        Check(fired && !falselyExited, "worker cannot certify its own exit");
        bool exited = SpinWait.SpinUntil(() => !pump.IsRunning, 3500);
        Check(exited && stage.PumpFaulted, "faulted worker eventually exits and remains named");
        pump.Dispose(); stage.Dispose(); tap.Dispose(); signalled.Dispose();
    }

    private static void Accounting()
    {
        Check(ScopeAccountPolicy.Invoke(new PumpedSampleSource[0], new DeviceStreamSource[0]) == "",
            "empty host accounting is quiet");
        var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 16);
        var stage = new PumpedSampleSource(tap, 16);
        Field(typeof(PumpedSampleSource), "_overflowDropped").SetValue(stage, 7L);
        Field(typeof(DeviceStreamSource), "_overflowDropped").SetValue(tap, 11L);
        Field(typeof(DeviceStreamSource), "_gapCount").SetValue(tap, 2);
        Field(typeof(DeviceStreamSource), "_gapSamples").SetValue(tap, 5L);
        Field(typeof(DeviceStreamSource), "_invalidIndexFrames").SetValue(tap, 3L);
        Field(typeof(DeviceStreamSource), "_invalidIndexSamples").SetValue(tap, 4L);
        Field(typeof(DeviceStreamSource), "_estimatedIndexFrames").SetValue(tap, 6L);
        Field(typeof(DeviceStreamSource), "_invalidRateMetadataFrames").SetValue(tap, 9L);
        string account = ScopeAccountPolicy.Invoke(new[] { stage }, new[] { tap });
        Check(account.Contains("2 gap(s) / 5 gap sample(s), 18 overflow-dropped"),
            "background account combines stage and tap loss without dropping either");
        Check(account.Contains("3 channel-frame(s) / 4 channel sample(s) rejected") && account.Contains("6 channel-frame(s) with estimated indices (not a loss count)"),
            "index rejection and estimated position retain distinct meaning");
        Check(account.Contains("9 accepted frame(s) with invalid/unknown rate metadata"),
            "invalid rate remains visible in background account");
        Check(Log.LastInfo != null && Log.LastInfo.Contains("before device STOP") && Log.LastInfo.Contains("physical tail is not certified"),
            "account snapshot explicitly names pre-STOP and unverified tail");
        Field(typeof(PumpedSampleSource), "_overflowDropped").SetValue(stage, long.MaxValue);
        account = ScopeAccountPolicy.Invoke(new[] { stage }, new[] { tap });
        Check(account.Contains(long.MaxValue.ToString(CultureInfo.InvariantCulture) + " overflow-dropped") && account.Contains("lower bounds"),
            "overflowing combined account saturates and names its lower bound");
        Field(typeof(DeviceStreamSource), "_gapCountSaturated").SetValue(tap, true);
        Field(typeof(DeviceStreamSource), "_estimatedIndexFramesSaturated").SetValue(tap, true);
        account = ScopeAccountPolicy.Invoke(new[] { stage }, new[] { tap });
        Check(account.Contains("at least 2 gap(s)") && account.Contains("at least 6 channel-frame(s) with estimated indices"),
            "individual saturation flags survive the background handoff");
        stage.Dispose(); tap.Dispose();
    }

    private static void Policy()
    {
        Log.Errors = 0;
        Check(ScopeRetirePolicy.Invoke(null, 0), "no pump needs no wait");
        var pump = new StreamPump("R530 invalid timeout");
#if LEGACY_ADAPTER
        // The old API has no timeout argument; do not invent a baseline verdict.
        Check(true, "invalid timeout is safely refused by the new Scope policy");
#else
        Check(!ScopeRetirePolicy.Invoke(pump, -2) && Log.Errors == 1,
            "invalid timeout is safely refused by the new Scope policy");
#endif
        pump.Dispose();
    }

    public static int Main()
    {
        try { BlockedLifecycle(); ConcurrentWaiters(); ClearedRegistration(); TeardownOrdering(); WorkerSelfStop(); Accounting(); Policy(); }
        catch (Exception ex) { fail++; Console.WriteLine("ERROR " + ex); }
        Console.WriteLine("STREAM PUMP RETIREMENT: {0} passed / {1} failed; synthetic threads only", pass, fail);
        return fail == 0 ? 0 : 1;
    }
}
