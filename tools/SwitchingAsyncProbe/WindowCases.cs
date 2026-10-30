using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

// This partial extension uses the generated fake-control harness and injected
// worker seam. Its dispatcher is a synthetic SynchronizationContext, not WPF.
internal static partial class PowerWindowChecks
{
    private sealed class PumpContext : SynchronizationContext, IDisposable
    {
        private sealed class Item { public SendOrPostCallback Callback; public object State; }
        private readonly List<Item> pending = new List<Item>();
        private readonly AutoResetEvent ready = new AutoResetEvent(false);
        public override void Post(SendOrPostCallback callback, object state)
        {
            lock (pending) pending.Add(new Item { Callback = callback, State = state });
            ready.Set();
        }
        private int Count { get { lock (pending) return pending.Count; } }
        public void WaitForCount(int count)
        {
            var watch = Stopwatch.StartNew();
            while (Count < count)
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("Synthetic UI callback was not posted.");
                ready.WaitOne(50);
            }
        }
        public bool RunOne(bool newest)
        {
            Item item;
            lock (pending)
            {
                if (pending.Count == 0) return false;
                int n = newest ? pending.Count - 1 : 0;
                item = pending[n]; pending.RemoveAt(n);
            }
            item.Callback(item.State);
            return true;
        }
        public void Until(Func<bool> condition)
        {
            var watch = Stopwatch.StartNew();
            while (!condition())
            {
                if (!RunOne(false)) ready.WaitOne(50);
                if (watch.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("Synthetic UI operation did not settle.");
            }
        }
        public void Finish(params Task[] tasks)
        {
            Until(delegate
            {
                foreach (Task task in tasks) if (!task.IsCompleted) return false;
                return true;
            });
            foreach (Task task in tasks) task.GetAwaiter().GetResult();
        }
        public void Dispose() { ready.Dispose(); }
    }

    private sealed partial class Harness
    {
        private static void Wait(ManualResetEventSlim signal, string what)
        {
            if (!signal.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException(what);
        }
        private static Harness ReadySwitching()
        {
            var h = new Harness();
            h._voltageCapture = PowerGuardChecks.Capture(new[] { 0.0, 2, 4, 6, 8, 10, 12, 14 }, 2);
            h._currentCapture = PowerGuardChecks.Capture(new[] { 1.0, 1, 1, 1, 1, 1, 1, 1 }, 2);
            h.SwitchOnFirstBox.Text = "4"; h.SwitchOnLastBox.Text = "7";
            h.SwitchOffFirstBox.Text = "0"; h.SwitchOffLastBox.Text = "4";
            h.SwitchFrequencyBox.Text = "100"; h.AssumeAlignedCheck.IsChecked = true;
            return h;
        }
        private static SwitchingPairResult Compute(CaptureData v, CaptureData i, string shunt, bool aligned,
            SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency)
        {
            // Intentionally ignore cancellation here to challenge the real
            // handler's stale-success guard independently of Core cooperation.
            return SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(v, i, shunt, aligned,
                on, off, frequency == 0.0 ? (double?)null : frequency, CancellationToken.None);
        }
        public static void A3(PumpContext pump)
        {
            var h = ReadySwitching();
            var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
            CaptureData seenV = null, seenI = null; string seenShunt = null; bool seenAligned = false;
            int workerThread = 0; int onFirst = -1, offLast = -1; double seenFrequency = 0;
            h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
            {
                seenV = v; seenI = i; seenShunt = shunt; seenAligned = aligned;
                onFirst = on.FirstIndex; offLast = off.LastIndex; seenFrequency = frequency;
                workerThread = Thread.CurrentThread.ManagedThreadId; entered.Set();
                Wait(release, "A3 worker release");
                return Compute(v, i, shunt, aligned, on, off, frequency);
            };
            Task task = null;
            try
            {
                task = h.AnalyzeSwitchingAsync();
                Wait(entered, "A3 worker did not start");
                Check(!task.IsCompleted && Has(h.SwitchingResultText.Text, "Integrating"), "A3 handler returns while worker is blocked");
                Check(workerThread != FakeUiThread.Owner, "A3 integration runs off the synthetic UI thread");
                Check(object.ReferenceEquals(seenV, h._voltageCapture) && object.ReferenceEquals(seenI, h._currentCapture), "A3 worker receives capture references snapshotted on UI thread");
                Check(seenShunt == "" && seenAligned && onFirst == 4 && offLast == 4 && seenFrequency == 100, "A3 worker receives the captured values, not controls");
            }
            finally { release.Set(); }
            pump.Finish(task);
            Check(Has(h.SwitchingResultText.Text, "sum 24.5 J") && Has(h.SwitchingResultText.Text, "2450 W"), "A3 result returns through synthetic UI context");
            Check(Has(h.SwitchingResultText.Text, "not verified") && h._switchingJob == null, "A3 warnings and completed-job cleanup remain intact");

            // Exercise the actual event wrapper as well as the awaitable body.
            entered = new ManualResetEventSlim(); release = new ManualResetEventSlim();
            h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
            { entered.Set(); Wait(release, "A3 event worker release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
            try
            {
                h.OnSwitchingAnalyze(null, null);
                Wait(entered, "A3 event worker did not start");
                Check(h._switchingJob != null && Has(h.SwitchingResultText.Text, "Integrating"), "A3 async-void event returns without waiting for worker");
            }
            finally { release.Set(); }
            pump.Until(delegate { return h._switchingJob == null; });
            Check(Has(h.SwitchingResultText.Text, "24.5 J"), "A3 event publishes on the synthetic dispatcher");
            while (pump.RunOne(false)) { } // drain the event-wrapper continuation
        }

        public static void A4(PumpContext pump)
        {
            string[] names = { "ON first", "ON last", "OFF first", "OFF last", "frequency", "shunt", "acknowledgement" };
            for (int which = 0; which < names.Length; which++)
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A4 worker release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                Task task = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeSwitchingAsync(); Wait(entered, "A4 worker did not start");
                    switch (which)
                    {
                        case 0: h.SwitchOnFirstBox.Text = "5"; break;
                        case 1: h.SwitchOnLastBox.Text = "6"; break;
                        case 2: h.SwitchOffFirstBox.Text = "1"; break;
                        case 3: h.SwitchOffLastBox.Text = "3"; break;
                        case 4: h.SwitchFrequencyBox.Text = "200"; break;
                        case 5: h.ShuntBox.Text = "2"; break;
                        default: h.AssumeAlignedCheck.IsChecked = false; break;
                    }
                    canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(canceled && Has(h.SwitchingResultText.Text, "No current") && !Has(h.SwitchingResultText.Text, "CONDITIONAL"),
                    "A4 changing " + names[which] + " cancels and suppresses a deliberately uncooperative stale success");
            }

            // The worker has already finished, but the UI callback is queued.
            // A later edit must still retire its identity before it can render.
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { entered.Set(); Wait(release, "A4 completed worker release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                Task task = null;
                try { task = h.AnalyzeSwitchingAsync(); Wait(entered, "A4 completed worker did not start"); }
                finally { release.Set(); }
                pump.WaitForCount(1);
                Check(!task.IsCompleted, "A4 completed worker waits for its UI callback");
                h.SwitchFrequencyBox.Text = "200";
                pump.Finish(task);
                Check(Has(h.SwitchingResultText.Text, "No current"), "A4 editing after computation but before UI callback suppresses result");
            }
        }

        public static void A5(PumpContext pump)
        {
            // Explicit cancel, followed by a worker which ignores its token and fails.
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A5 error release"); throw new InvalidOperationException("STALE FAILURE"); };
                Task task = null; bool canceled = false, aliveUntilDone = false, disposedAfterDone = false;
                string message = null; CancellationTokenSource retired = null;
                try
                {
                    task = h.AnalyzeSwitchingAsync(); Wait(entered, "A5 worker did not start");
                    retired = h._switchingJob;
                    h.OnCancelSwitching(null, null); canceled = seen.IsCancellationRequested; message = h.SwitchingResultText.Text;
                    try { CancellationToken stillAlive = retired.Token; aliveUntilDone = true; }
                    catch (ObjectDisposedException) { }
                }
                finally { release.Set(); }
                pump.Finish(task);
                try { CancellationToken shouldBeDisposed = retired.Token; }
                catch (ObjectDisposedException) { disposedAfterDone = true; }
                Check(canceled && Has(message, "Canceled"), "A5 explicit cancel signals the running token");
                Check(aliveUntilDone && disposedAfterDone, "A5 canceled source stays alive until its worker settles, then is disposed");
                Check(h.SwitchingResultText.Text == message && !Has(message, "FAILURE"), "A5 stale failure cannot replace cancel message");
            }
            // Invalid new input must survive the old successful job's callback.
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { entered.Set(); Wait(release, "A5 stale success release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                Task old = null, newer = null; string invalid = null;
                try
                {
                    old = h.AnalyzeSwitchingAsync(); Wait(entered, "A5 old worker did not start");
                    h.SwitchOnFirstBox.Text = "bad"; newer = h.AnalyzeSwitchingAsync();
                    invalid = h.SwitchingResultText.Text;
                }
                finally { release.Set(); }
                pump.Finish(old, newer);
                Check(Has(invalid, "INVALID") && Has(invalid, "ON first"), "A5 current parse error is visible");
                Check(h.SwitchingResultText.Text == invalid, "A5 stale success cannot replace newer input error");
            }
            // Real Core validation failure must still be shown for current job.
            {
                var h = ReadySwitching(); h.ShuntBox.Text = "bad";
                Task task = h.AnalyzeSwitchingAsync(); pump.Finish(task);
                Check(Has(h.SwitchingResultText.Text, "INVALID") && Has(h.SwitchingResultText.Text, "Shunt"), "A5 current worker error is visible");
                Check(h._switchingJob == null && !Has(h.SwitchingResultText.Text, "CONDITIONAL"), "A5 current worker error clears job and leaves no result");
            }
            // Failure already completed but has not yet reached UI.
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { entered.Set(); Wait(release, "A5 queued failure release"); throw new InvalidOperationException("STALE FAILURE"); };
                Task task = null;
                try { task = h.AnalyzeSwitchingAsync(); Wait(entered, "A5 queued error did not start"); }
                finally { release.Set(); }
                pump.WaitForCount(1); h.SwitchOnLastBox.Text = "6"; pump.Finish(task);
                Check(Has(h.SwitchingResultText.Text, "No current") && !Has(h.SwitchingResultText.Text, "FAILURE"), "A5 queued stale error is suppressed after edit");
            }
        }

        public static void A6(PumpContext pump, string scratch)
        {
            string valid = Path.Combine(scratch, "async-valid.enfcap");
            string corrupt = Path.Combine(scratch, "async-invalid.enfcap");
            CaptureFile.Save(valid, PowerGuardChecks.Capture(new[] { 2.0, 2, 2, 2, 2, 2, 2, 2 }, 2));
            File.WriteAllText(corrupt, "not a capture");
            for (int mode = 0; mode < 3; mode++)
            {
                var h = ReadySwitching(); CaptureData prior = h._currentCapture;
                var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A6 load release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                Task task = null, load = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeSwitchingAsync(); Wait(entered, "A6 load worker did not start");
                    if (mode == 0) { Microsoft.Win32.OpenFileDialog.NextResult = false; load = h.LoadCaptureAsync(false); }
                    else load = h.LoadCurrentTask(mode == 1 ? corrupt : valid);
                    canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task, load);
                string label = mode == 0 ? "canceled dialog" : mode == 1 ? "invalid file" : "new file";
                string expected = mode == 0 ? "Load canceled" : mode == 1 ? "Cannot load" : "I file loaded";
                Check(canceled && Has(h.SwitchingResultText.Text, "No current"), "A6 " + label + " retires old worker and suppresses output");
                Check(Has(h.StatusText.Text, expected) && (mode == 2 ? !object.ReferenceEquals(h._currentCapture, prior) : object.ReferenceEquals(h._currentCapture, prior)),
                    "A6 " + label + " retains the appropriate input and status");
            }
            {
                var h = ReadySwitching(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A6 close release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                Task task = null; string before = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeSwitchingAsync(); Wait(entered, "A6 close worker did not start");
                    before = h.SwitchingResultText.Text; h.OnPowerAnalyzerClosed(null, EventArgs.Empty); canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(canceled && h._switchingClosed && h._switchingJob == null, "A6 close cancels and retires current job");
                Check(h.SwitchingResultText.Text == before, "A6 no completion is rendered after close");
                h.AnalyzeSwitchingAsync().GetAwaiter().GetResult();
                Check(h.SwitchingResultText.Text == before, "A6 post-close start does not touch the synthetic control");
            }
        }

        public static void A7(PumpContext pump)
        {
            var h = ReadySwitching(); var firstEntered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
            var wait2 = new ManualResetEventSlim(); var wait3 = new ManualResetEventSlim();
            int waiting = 0, active = 0, maximum = 0, entered = 0;
            CancellationToken first = CancellationToken.None, second = CancellationToken.None;
            h._beforeSwitchingWait = delegate(CancellationToken token)
            {
                int n = Interlocked.Increment(ref waiting);
                if (n == 1) first = token;
                if (n == 2) { second = token; wait2.Set(); }
                if (n == 3) wait3.Set();
            };
            h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
            {
                int now = Interlocked.Increment(ref active);
                if (now > maximum) maximum = now;
                int n = Interlocked.Increment(ref entered);
                try
                {
                    if (n == 1) { firstEntered.Set(); Wait(release, "A7 first worker release"); }
                    return Compute(v, i, shunt, aligned, on, off, frequency);
                }
                finally { Interlocked.Decrement(ref active); }
            };
            Task one = null, two = null, three = null; bool firstCanceled = false, secondCanceled = false, onlyOne = false;
            try
            {
                one = h.AnalyzeSwitchingAsync(); Wait(firstEntered, "A7 first worker did not start");
                two = h.AnalyzeSwitchingAsync(); Wait(wait2, "A7 second did not wait for gate"); firstCanceled = first.IsCancellationRequested;
                h.SwitchFrequencyBox.Text = "200"; three = h.AnalyzeSwitchingAsync(); Wait(wait3, "A7 third did not wait for gate");
                secondCanceled = second.IsCancellationRequested; onlyOne = entered == 1 && active == 1;
            }
            finally { release.Set(); }
            pump.Finish(one, two, three);
            Check(firstCanceled && secondCanceled, "A7 superseded running and queued tokens are canceled");
            Check(onlyOne && maximum == 1 && entered == 2, "A7 gate serializes work and canceled waiter never integrates");
            Check(Has(h.SwitchingResultText.Text, "4900 W") && !Has(h.SwitchingResultText.Text, "2450 W"), "A7 latest job alone publishes its snapshot");
            Check(h._switchingJob == null && active == 0, "A7 all jobs release gate and clean up");
        }

        public static void Benchmark(PumpContext pump)
        {
            const int n = 8000000;
            var volts = new double[n]; var amps = new double[n];
            for (int i = 0; i < n; i++) { volts[i] = 1.0; amps[i] = 1.0; }
            CaptureData voltage = PowerGuardChecks.Capture(volts, 1000), current = PowerGuardChecks.Capture(amps, 1000);
            var on = new SwitchingSampleWindow(0, n / 2); var off = new SwitchingSampleWindow(n / 2, n - 1);
            Console.WriteLine("Synthetic benchmark: {0} samples per array (two 64 MB double arrays; not a peak-RAM measure).", n);
            for (int rep = 1; rep <= 3; rep++)
            {
                // This synchronous Core call approximates the old handler's
                // compute portion; it is not a real WPF message-pump test.
                var watch = Stopwatch.StartNew();
                SwitchingPairResult direct = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(
                    voltage, current, "", true, on, off, null);
                double synchronousMs = watch.Elapsed.TotalMilliseconds;
                if (Math.Abs(direct.SumSignedEnergyJoules - (n - 1) / 1000.0) > 1e-6)
                    throw new InvalidOperationException("Synthetic benchmark direct energy mismatch.");
                var h = new Harness(); h._voltageCapture = voltage; h._currentCapture = current;
                h.SwitchOnFirstBox.Text = "0"; h.SwitchOnLastBox.Text = (n / 2).ToString(CultureInfo.InvariantCulture);
                h.SwitchOffFirstBox.Text = (n / 2).ToString(CultureInfo.InvariantCulture); h.SwitchOffLastBox.Text = (n - 1).ToString(CultureInfo.InvariantCulture);
                h.AssumeAlignedCheck.IsChecked = true;
                watch.Restart(); Task task = h.AnalyzeSwitchingAsync(); double returnedMs = watch.Elapsed.TotalMilliseconds;
                pump.Finish(task); double completeMs = watch.Elapsed.TotalMilliseconds;
                if (!Has(h.SwitchingResultText.Text, "CONDITIONAL"))
                    throw new InvalidOperationException("Synthetic benchmark async output missing.");
                Console.WriteLine("rep {0}: synchronous Core {1:F1} ms; async call returned {2:F3} ms; async completed {3:F1} ms",
                    rep, synchronousMs, returnedMs, completeMs);
            }
            Console.WriteLine("Only fake controls/context; timings are illustrative, not WPF or latency guarantees.");
        }

        public static void A8(PumpContext pump)
        {
            // Force old failure's continuation to queue first, newer success's
            // continuation second, then deliberately dispatch the newer one first.
            {
                var h = ReadySwitching(); var firstEntered = new ManualResetEventSlim(); var firstRelease = new ManualResetEventSlim();
                var secondEntered = new ManualResetEventSlim(); var secondRelease = new ManualResetEventSlim();
                int number = 0;
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                {
                    if (Interlocked.Increment(ref number) == 1)
                    { firstEntered.Set(); Wait(firstRelease, "A8 first release"); throw new InvalidOperationException("OLD ERROR"); }
                    secondEntered.Set(); Wait(secondRelease, "A8 second release");
                    return Compute(v, i, shunt, aligned, on, off, frequency);
                };
                Task old = null, newer = null;
                try
                {
                    old = h.AnalyzeSwitchingAsync(); Wait(firstEntered, "A8 old worker did not start");
                    h.SwitchFrequencyBox.Text = "200"; newer = h.AnalyzeSwitchingAsync();
                    firstRelease.Set(); Wait(secondEntered, "A8 new worker did not start"); pump.WaitForCount(1);
                    secondRelease.Set(); pump.WaitForCount(2);
                    Check(pump.RunOne(true), "A8 explicitly dispatch newer completion first");
                    Check(Has(h.SwitchingResultText.Text, "4900 W"), "A8 newer completion displays correct value");
                    Check(pump.RunOne(false), "A8 explicitly dispatch stale failure second");
                    Check(Has(h.SwitchingResultText.Text, "4900 W") && !Has(h.SwitchingResultText.Text, "OLD ERROR"), "A8 stale failure cannot overwrite newer result");
                }
                finally { firstRelease.Set(); secondRelease.Set(); }
                pump.Finish(old, newer);
                string complete = h.SwitchingResultText.Text; h.OnCancelSwitching(null, null);
                Check(h.SwitchingResultText.Text == complete, "A8 idle cancel does not erase completed result");
            }
            int successes = 0, canceled = 0, errors = 0;
            for (int round = 0; round < 48; round++)
            {
                var h = ReadySwitching();
                if (round % 3 == 0)
                {
                    Task t = h.AnalyzeSwitchingAsync(); pump.Finish(t);
                    if (Has(h.SwitchingResultText.Text, "24.5 J") && h._switchingJob == null) successes++;
                }
                else if (round % 3 == 1)
                {
                    h.ShuntBox.Text = "bad"; Task t = h.AnalyzeSwitchingAsync(); pump.Finish(t);
                    if (Has(h.SwitchingResultText.Text, "INVALID") && h._switchingJob == null) errors++;
                }
                else
                {
                    var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                    h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                        SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                    { entered.Set(); Wait(release, "A8 stress release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                    Task t = null;
                    try { t = h.AnalyzeSwitchingAsync(); Wait(entered, "A8 stress worker did not start"); h.OnCancelSwitching(null, null); }
                    finally { release.Set(); }
                    pump.Finish(t);
                    if (Has(h.SwitchingResultText.Text, "Canceled") && h._switchingJob == null) canceled++;
                }
            }
            Check(successes == 16, "A8 repeated successful runs settle and dispose");
            Check(errors == 16, "A8 repeated current errors settle and dispose");
            Check(canceled == 16, "A8 repeated uncooperative cancellations never publish");
        }
    }

    internal static int RunBenchmark()
    {
        SynchronizationContext previous = SynchronizationContext.Current;
        using (var pump = new PumpContext())
        {
            FakeUiThread.Owner = Thread.CurrentThread.ManagedThreadId; FakeUiThread.Enforce = true;
            SynchronizationContext.SetSynchronizationContext(pump);
            try { Harness.Benchmark(pump); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); FakeUiThread.Enforce = false; }
        }
        return 0;
    }

    internal static int RunAsync(int group, string scratch, out int failures)
    {
        passed = failed = 0;
        SynchronizationContext previous = SynchronizationContext.Current;
        using (var pump = new PumpContext())
        {
            FakeUiThread.Owner = Thread.CurrentThread.ManagedThreadId;
            FakeUiThread.Enforce = true;
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                switch (group)
                {
                    case 3: Harness.A3(pump); break;
                    case 4: Harness.A4(pump); break;
                    case 5: Harness.A5(pump); break;
                    case 6: Harness.A6(pump, scratch); break;
                    case 7: Harness.A7(pump); break;
                    case 8: Harness.A8(pump); break;
                    default: throw new ArgumentOutOfRangeException("group");
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); FakeUiThread.Enforce = false; }
        }
        failures = failed; return passed;
    }
}
