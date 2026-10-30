using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

internal static partial class PowerWindowChecks
{
    public static int RunLoadAsync(int group, string scratch, out int failures)
    {
        return Harness.RunLoadAsync(group, scratch, out failures);
    }
    private sealed class LoadPump : IDisposable
    {
        private readonly PumpContext pump = new PumpContext();
        private readonly SynchronizationContext previous = SynchronizationContext.Current;
        private readonly bool wasEnforced = FakeUiThread.Enforce;
        private readonly int priorOwner = FakeUiThread.Owner;
        public LoadPump()
        {
            FakeUiThread.Owner = Thread.CurrentThread.ManagedThreadId;
            FakeUiThread.Enforce = true;
            SynchronizationContext.SetSynchronizationContext(pump);
        }
        public void WaitForCount(int count) { pump.WaitForCount(count); }
        public bool RunOne(bool newest) { return pump.RunOne(newest); }
        public void Until(Func<bool> condition) { pump.Until(condition); }
        public void Finish(params Task[] tasks) { pump.Finish(tasks); }
        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            FakeUiThread.Enforce = wasEnforced; FakeUiThread.Owner = priorOwner; pump.Dispose();
        }
    }
    private sealed partial class Harness
    {
        public static int RunLoadAsync(int group, string scratch, out int failures)
        {
            passed = failed = 0;
            try
            {
                switch (group)
                {
                    case 2: Load2(scratch); break;
                    case 3: Load3(); break;
                    case 4: Load4(); break;
                    case 5: Load5(scratch); break;
                    case 6: Load6(); break;
                    case 7: Load7(); break;
                    case 8: Load8(); break;
                    default: throw new ArgumentOutOfRangeException("group");
                }
            }
            catch (Exception ex) { failed++; Console.WriteLine("  [FAIL] LOAD-A" + group + " exception: " + ex); }
            finally { Microsoft.Win32.OpenFileDialog.DuringShow = null; }
            failures = failed; return passed;
        }
        private static bool Disposed(CancellationTokenSource source)
        {
            try { CancellationToken ignored = source.Token; return false; }
            catch (ObjectDisposedException) { return true; }
        }
        private static CaptureData Marker(double value)
        {
            var samples = new double[512]; for (int k = 0; k < samples.Length; k++) samples[k] = value;
            return PowerGuardChecks.Capture(samples, 5120);
        }
        private static string SaveMarker(string scratch, string name, double value)
        {
            string path = Path.Combine(scratch, name); CaptureFile.Save(path, Marker(value)); return path;
        }
        private static void Load2(string scratch)
        {
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture, priorI = h._currentCapture, next = Marker(3);
                int owner = Thread.CurrentThread.ManagedThreadId, worker = owner; string pathSeen = null;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                {
                    worker = Thread.CurrentThread.ManagedThreadId; pathSeen = path; entered.Set(); Wait(release, "LOAD A2 release"); return next;
                };
                Task load = null; CancellationTokenSource source = null;
                try
                {
                    load = h.LoadVoltageTask("captured-V"); source = h._loadJob; Wait(entered, "LOAD A2 worker did not start");
                    Check(!load.IsCompleted && source != null, "A2 handler returns while load remains pending");
                    Check(worker != owner && pathSeen == "captured-V", "A2 worker is off the fake UI thread and has the selected path");
                    Check(object.ReferenceEquals(h._voltageCapture, priorV) && object.ReferenceEquals(h._currentCapture, priorI),
                        "A2 inputs stay unchanged during load");
                    Check(Has(h.StatusText.Text, "Loading voltage"), "A2 loading status visible while worker is pending");
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._voltageCapture, next) && object.ReferenceEquals(h._currentCapture, priorI),
                    "A2 successful voltage replaces only voltage");
                Check(h.AssumeAlignedCheck.IsChecked == false, "A2 successful replacement clears alignment acknowledgement");
                Check(Has(h.StatusText.Text, "V loaded") && Has(h.StatusText.Text, "not verified"), "A2 status is conditional");
                Check(h._loadJob == null && Disposed(source), "A2 owner clears and disposes completed job");
            }
            using (var pump = new LoadPump())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture;
                string path = SaveMarker(scratch, "actual-current.enfcap", 7);
                Task load = h.LoadCurrentTask(path); pump.Finish(load);
                Check(object.ReferenceEquals(h._voltageCapture, priorV) && h._currentCapture.Samples[17] == 7,
                    "A2 actual Core I/O and validation publish the current file");
                Check(h.AssumeAlignedCheck.IsChecked == false && Has(h.StatusText.Text, "I file loaded"),
                    "A2 current load resets acknowledgement and reports I");
            }
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData next = Marker(8);
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { entered.Set(); Wait(release, "LOAD A2 event release"); return next; };
                try
                {
                    Microsoft.Win32.OpenFileDialog.NextResult = true; Microsoft.Win32.OpenFileDialog.NextPath = "event-V";
                    h.OnLoadVoltage(null, null); Wait(entered, "LOAD A2 event worker");
                    Check(h._loadJob != null && Has(h.StatusText.Text, "Loading voltage"),
                        "A2 async-void event returns while load is pending");
                }
                finally { release.Set(); }
                pump.Until(delegate { return h._loadJob == null; });
                Check(object.ReferenceEquals(h._voltageCapture, next) && Has(h.StatusText.Text, "V loaded"),
                    "A2 event resumes and publishes on fake UI context");
                while (pump.RunOne(false)) { }
            }
        }
        private static void Load3()
        {
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture, priorI = h._currentCapture, next = Marker(9);
                h._metrics = AcCompute(h._voltageCapture, h._currentCapture, "", true, 20); h.PValue.Text = "old power"; h.SwitchingResultText.Text = "old energy";
                CancellationToken seen = CancellationToken.None; CancellationTokenSource source = null; Task load = null;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                {
                    seen = token; entered.Set(); Wait(release, "LOAD A3 release"); return next; // deliberately ignores cancellation
                };
                string canceledStatus = null;
                try
                {
                    load = h.LoadVoltageTask("cancel-me"); source = h._loadJob; Wait(entered, "LOAD A3 worker did not start");
                    Check(h._metrics == null && h.PValue.Text == "—" && Has(h.SwitchingResultText.Text, "No current"),
                        "A3 starting load retires and clears both result families");
                    h.OnCancelLoad(null, null); canceledStatus = h.StatusText.Text;
                    Check(seen.IsCancellationRequested && h._loadJob == null, "A3 cancel retires and signals the active job");
                    Check(!Disposed(source), "A3 cancel does not dispose while the worker is using its token");
                    Check(object.ReferenceEquals(h._voltageCapture, priorV) && object.ReferenceEquals(h._currentCapture, priorI),
                        "A3 cancel keeps prior inputs");
                    Check(Has(canceledStatus, "Load canceled"), "A3 cancel reports the retained inputs");
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._voltageCapture, priorV) && h.StatusText.Text == canceledStatus,
                    "A3 late uncooperative success cannot publish or replace cancel status");
                Check(Disposed(source), "A3 owner disposes source only after worker completion");
                h.OnCancelLoad(null, null);
                Check(h.StatusText.Text == canceledStatus && h._loadJob == null, "A3 idle cancel is a no-op");
            }
        }
        private static void Ordering(int oldMode)
        {
            using (var pump = new LoadPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newWaiting = new ManualResetEventSlim())
            using (var newPermit = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture, nextI = Marker(21 + oldMode);
                CancellationToken oldToken = CancellationToken.None; Task old = null, newer = null;
                h._beforeLoadWait = delegate(CancellationToken token)
                {
                    if (oldEntered.IsSet) { newWaiting.Set(); Wait(newPermit, "LOAD A4 new permit"); }
                };
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                {
                    if (path == "old")
                    {
                        oldToken = token; oldEntered.Set(); Wait(oldRelease, "LOAD A4 old release");
                        if (oldMode == 1) throw new InvalidDataException("stale synthetic error");
                        if (oldMode == 2) throw new OperationCanceledException(token);
                        return Marker(11);
                    }
                    if (path != "new") throw new InvalidOperationException("wrong selected path");
                    return nextI;
                };
                try
                {
                    old = h.LoadVoltageTask("old"); Wait(oldEntered, "LOAD A4 old worker");
                    newer = h.LoadCurrentTask("new"); Wait(newWaiting, "LOAD A4 new waiter");
                    Check(oldToken.IsCancellationRequested, "A4 newer selection signals older load (error=" + oldMode + ")");
                    oldRelease.Set(); pump.WaitForCount(1); // old continuation is definitely queued first
                    newPermit.Set(); pump.WaitForCount(2); // newer completion is queued second
                    pump.RunOne(true); // deliver newer result before older continuation
                    Check(object.ReferenceEquals(h._currentCapture, nextI) && Has(h.StatusText.Text, "I file loaded"),
                        "A4 newer result wins before older callback (error=" + oldMode + ")");
                    string status = h.StatusText.Text;
                    pump.Finish(old, newer);
                    Check(object.ReferenceEquals(h._voltageCapture, priorV) && object.ReferenceEquals(h._currentCapture, nextI),
                        "A4 stale completion cannot replace either selected input (error=" + oldMode + ")");
                    Check(h.StatusText.Text == status && h._loadJob == null,
                        "A4 stale completion cannot replace newer status (error=" + oldMode + ")");
                }
                finally { oldRelease.Set(); newPermit.Set(); }
            }
        }
        private static void Load4()
        {
            Ordering(0); Ordering(1); Ordering(2);
            using (var pump = new LoadPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            using (var newRelease = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData next = Marker(44); Task old = null, newer = null;
                CancellationTokenSource current = null;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                {
                    if (path == "old-owner") { oldEntered.Set(); Wait(oldRelease, "LOAD A4 owner old release"); return Marker(43); }
                    newEntered.Set(); Wait(newRelease, "LOAD A4 owner new release"); return next;
                };
                try
                {
                    old = h.LoadVoltageTask("old-owner"); Wait(oldEntered, "LOAD A4 owner old worker");
                    newer = h.LoadCurrentTask("new-owner"); current = h._loadJob;
                    oldRelease.Set(); Wait(newEntered, "LOAD A4 owner newer worker");
                    pump.WaitForCount(1); pump.RunOne(false); // retire old continuation while new job is still running
                    Check(object.ReferenceEquals(h._loadJob, current) && !Disposed(current),
                        "A4 old cleanup cannot clear or dispose a newer still-running job");
                }
                finally { oldRelease.Set(); newRelease.Set(); }
                pump.Finish(old, newer);
                Check(object.ReferenceEquals(h._currentCapture, next) && h._loadJob == null,
                    "A4 newer job still publishes after old owner cleanup");
            }
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData prior = h._voltageCapture; CancellationToken seen = CancellationToken.None;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "LOAD A4 dialog release"); return Marker(50); };
                Task first = null, canceled = null; string status = null;
                try
                {
                    first = h.LoadVoltageTask("old"); Wait(entered, "LOAD A4 dialog old worker");
                    Microsoft.Win32.OpenFileDialog.NextResult = false; canceled = h.LoadCaptureAsync(false);
                    status = h.StatusText.Text;
                    Check(seen.IsCancellationRequested && Has(status, "Load canceled"), "A4 canceled new dialog also retires older worker");
                }
                finally { release.Set(); }
                pump.Finish(first, canceled);
                Check(object.ReferenceEquals(h._voltageCapture, prior) && h.StatusText.Text == status,
                    "A4 old result does not resurrect after canceled replacement dialog");
            }
        }
        private static void Load5(string scratch)
        {
            string good = SaveMarker(scratch, "load-error-good.enfcap", 5);
            string bad = Path.Combine(scratch, "load-error-bad.enfcap");
            byte[] bytes = File.ReadAllBytes(good); bytes[bytes.Length - 1] ^= 0x40; File.WriteAllBytes(bad, bytes);
            string gapped = Path.Combine(scratch, "load-error-gap.enfcap");
            CaptureData gap = Marker(2); gap.Gaps = new[] { new CaptureGap(2, 1) }; gap.GapsTotalMissing = 1; CaptureFile.Save(gapped, gap);
            foreach (string file in new[] { Path.Combine(scratch, "missing.enfcap"), bad, gapped })
            {
                using (var pump = new LoadPump())
                {
                    Harness h = ReadyAc(); CaptureData v = h._voltageCapture, i = h._currentCapture;
                    h._metrics = AcCompute(h._voltageCapture, h._currentCapture, "", true, 20); h.PValue.Text = "old";
                    Task load = h.LoadCurrentTask(file); pump.Finish(load);
                    Check(object.ReferenceEquals(h._voltageCapture, v) && object.ReferenceEquals(h._currentCapture, i),
                        "A5 failed real load retains both inputs: " + Path.GetFileName(file));
                    Check(h._metrics == null && h.PValue.Text == "—" && h.AssumeAlignedCheck.IsChecked == true
                        && Has(h.StatusText.Text, "Cannot load"), "A5 real load or validation error is shown without stale result");
                }
            }
            using (var pump = new LoadPump())
            {
                Harness h = ReadyAc(); CaptureData priorI = h._currentCapture;
                CaptureData prefix = Marker(6); prefix.Interrupted = true;
                string file = Path.Combine(scratch, "load-prefix-real.enfcap"); CaptureFile.Save(file, prefix);
                Task load = h.LoadVoltageTask(file); pump.Finish(load);
                Check(h._voltageCapture.Interrupted && h._voltageCapture.Samples[0] == 6 && object.ReferenceEquals(h._currentCapture, priorI),
                    "A5 actual voltage load retains interrupted-prefix marker");
                Check(h.AssumeAlignedCheck.IsChecked == false && Has(h.StatusText.Text, "not verified"),
                    "A5 prefix load is conditional and withdraws alignment");
            }
            using (var pump = new LoadPump())
            {
                Harness h = ReadyAc(); CaptureData v = h._voltageCapture;
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate { throw new InvalidOperationException("dialog test"); };
                Task load = h.LoadVoltageTask("ignored"); pump.Finish(load); Microsoft.Win32.OpenFileDialog.DuringShow = null;
                Check(object.ReferenceEquals(h._voltageCapture, v) && Has(h.StatusText.Text, "Cannot load") && h._loadJob == null,
                    "A5 dialog exception is reported and owner released");
            }
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData prior = h._currentCapture; CancellationToken seen = CancellationToken.None;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "LOAD A5 close release"); throw new InvalidDataException("stale closed error"); };
                Task load = null; string beforeClose = null;
                try
                {
                    load = h.LoadCurrentTask("close"); Wait(entered, "LOAD A5 close worker");
                    beforeClose = h.StatusText.Text; h.OnPowerAnalyzerClosed(null, EventArgs.Empty);
                    Check(seen.IsCancellationRequested && h._loadJob == null, "A5 close retires and signals load");
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._currentCapture, prior) && h.StatusText.Text == beforeClose,
                    "A5 closed window rejects late error and input updates");
                Task afterClose = h.LoadVoltageTask("after-close"); pump.Finish(afterClose);
                Check(h.StatusText.Text == beforeClose && h._loadJob == null, "A5 closed window starts no new load");
            }
        }
        private static void LoadBehindAnalysis(bool switching)
        {
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var loadEntered = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CancellationToken oldToken = CancellationToken.None; CaptureData next = Marker(12);
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int order, CancellationToken token)
                { oldToken = token; entered.Set(); Wait(release, "LOAD A6 AC release"); return AcCompute(v, i, shunt, aligned, order); };
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { oldToken = token; entered.Set(); Wait(release, "LOAD A6 SW release"); return Compute(v, i, shunt, aligned, on, off, frequency); };
                h._beforeLoadWait = delegate(CancellationToken token) { waiting.Set(); };
                h._loadWorkerOverride = delegate(string path, CancellationToken token) { loadEntered.Set(); return next; };
                Task old = null, load = null;
                try
                {
                    old = switching ? h.AnalyzeSwitchingAsync() : h.AnalyzeAcAsync(); Wait(entered, "LOAD A6 analysis worker");
                    load = h.LoadVoltageTask("wait"); Wait(waiting, "LOAD A6 load waiter");
                    Check(oldToken.IsCancellationRequested, "A6 load retires " + (switching ? "SW" : "AC") + " worker");
                    Check(!loadEntered.Wait(150), "A6 load cannot enter while " + (switching ? "SW" : "AC") + " owns gate");
                }
                finally { release.Set(); }
                pump.Finish(old, load);
                Check(loadEntered.IsSet && object.ReferenceEquals(h._voltageCapture, next) && h._metrics == null,
                    "A6 load follows " + (switching ? "SW" : "AC") + " and old result stays retired");
            }
        }
        private static void AnalysisBehindCanceledLoad(bool switching)
        {
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var analysisEntered = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture, priorI = h._currentCapture;
                CancellationToken seen = CancellationToken.None; Task load = null, analysis = null;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "LOAD A6 canceled load release"); return Marker(55); };
                h._beforeAcWait = delegate(CancellationToken token) { waiting.Set(); };
                h._beforeSwitchingWait = delegate(CancellationToken token) { waiting.Set(); };
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int order, CancellationToken token)
                { analysisEntered.Set(); return AcCompute(v, i, shunt, aligned, order); };
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { analysisEntered.Set(); return Compute(v, i, shunt, aligned, on, off, frequency); };
                try
                {
                    load = h.LoadVoltageTask("cancel-before-analysis"); Wait(entered, "LOAD A6 canceled load worker");
                    h.OnCancelLoad(null, null);
                    Check(seen.IsCancellationRequested && object.ReferenceEquals(h._voltageCapture, priorV)
                        && object.ReferenceEquals(h._currentCapture, priorI), "A6 canceled load keeps prior inputs for " + (switching ? "SW" : "AC"));
                    analysis = switching ? h.AnalyzeSwitchingAsync() : h.AnalyzeAcAsync(); Wait(waiting, "LOAD A6 analysis waiter");
                    Check(!analysisEntered.Wait(150), "A6 " + (switching ? "SW" : "AC") + " waits for canceled uncooperative load");
                }
                finally { release.Set(); }
                pump.Finish(load, analysis);
                Check(object.ReferenceEquals(h._voltageCapture, priorV) && object.ReferenceEquals(h._currentCapture, priorI)
                    && analysisEntered.IsSet && (switching ? Has(h.SwitchingResultText.Text, "not verified") : h._metrics != null),
                    "A6 " + (switching ? "SW" : "AC") + " publishes prior-input result after canceled load releases gate");
            }
        }
        private static void Load6()
        {
            LoadBehindAnalysis(false); LoadBehindAnalysis(true);
            AnalysisBehindCanceledLoad(false); AnalysisBehindCanceledLoad(true);
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var secondEntered = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData priorV = h._voltageCapture, nextI = Marker(33);
                CancellationToken seen = CancellationToken.None; Task first = null, second = null;
                h._beforeLoadWait = delegate(CancellationToken token) { if (entered.IsSet) waiting.Set(); };
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                {
                    if (path == "first") { seen = token; entered.Set(); Wait(release, "LOAD A6 first load release"); return Marker(32); }
                    secondEntered.Set(); return nextI;
                };
                try
                {
                    first = h.LoadVoltageTask("first"); Wait(entered, "LOAD A6 first load");
                    second = h.LoadCurrentTask("second"); Wait(waiting, "LOAD A6 second load wait");
                    Check(seen.IsCancellationRequested && !secondEntered.Wait(150), "A6 newer load waits for canceled uncooperative older load");
                }
                finally { release.Set(); }
                pump.Finish(first, second);
                Check(secondEntered.IsSet && object.ReferenceEquals(h._voltageCapture, priorV) && object.ReferenceEquals(h._currentCapture, nextI),
                    "A6 same-window loads serialize and only newer input publishes");
            }
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var loadEntered = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData prior = h._voltageCapture;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int order, CancellationToken token)
                { entered.Set(); Wait(release, "LOAD A6 waiter release"); return AcCompute(v, i, shunt, aligned, order); };
                h._beforeLoadWait = delegate(CancellationToken token) { waiting.Set(); };
                h._loadWorkerOverride = delegate(string path, CancellationToken token) { loadEntered.Set(); return Marker(13); };
                Task old = null, load = null;
                try
                {
                    old = h.AnalyzeAcAsync(); Wait(entered, "LOAD A6 holder");
                    load = h.LoadVoltageTask("wait-cancel"); Wait(waiting, "LOAD A6 canceled waiter");
                    h.OnCancelLoad(null, null); pump.Finish(load);
                    Check(!old.IsCompleted && !loadEntered.IsSet, "A6 canceled load waiter finishes without entering held gate");
                    Check(object.ReferenceEquals(h._voltageCapture, prior) && Has(h.StatusText.Text, "Load canceled"),
                        "A6 canceled waiter retains input and reports cancellation");
                }
                finally { release.Set(); }
                pump.Finish(old);
            }
            using (var pump = new LoadPump())
            using (var both = new CountdownEvent(2))
            using (var release = new ManualResetEventSlim())
            {
                Harness a = ReadyAc(), b = ReadyAc();
                LoadWorkerOverride worker = delegate(string path, CancellationToken token)
                { both.Signal(); Wait(release, "LOAD A6 two windows release"); return Marker(14); };
                a._loadWorkerOverride = worker; b._loadWorkerOverride = worker; Task one = null, two = null;
                try
                {
                    one = a.LoadVoltageTask("window-one"); two = b.LoadCurrentTask("window-two");
                    Check(both.Wait(5000), "A6 separate windows may load concurrently (no global gate)");
                }
                finally { release.Set(); }
                pump.Finish(one, two);
                Check(a._voltageCapture.Samples[0] == 14 && b._currentCapture.Samples[0] == 14,
                    "A6 each separate window publishes its own load");
            }
        }
        private static void Load7()
        {
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData next = Marker(15); CancellationToken seen = CancellationToken.None;
                h._metrics = AcCompute(h._voltageCapture, h._currentCapture, "", true, 20); h.PValue.Text = "old"; h.SwitchingResultText.Text = "old";
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "LOAD A7 release"); return next; };
                Task load = null;
                try
                {
                    load = h.LoadCurrentTask("pending"); Wait(entered, "LOAD A7 load worker");
                    Check(h._metrics == null && h.PValue.Text == "—" && Has(h.SwitchingResultText.Text, "No current"),
                        "A7 load clears both existing result families");
                    Task ac = h.AnalyzeAcAsync(); Task sw = h.AnalyzeSwitchingAsync();
                    Check(ac.IsCompleted && h._analysisJob == null && Has(h.StatusText.Text, "Wait for the file load"),
                        "A7 AC analysis cannot start while a load is current");
                    Check(sw.IsCompleted && h._switchingJob == null && Has(h.SwitchingResultText.Text, "Wait for the file load"),
                        "A7 switching cannot start while a load is current");
                    h.ShuntBox.Text = "2.5"; h.OnAnalysisInputChanged(null, null);
                    h.AssumeAlignedCheck.IsChecked = true; h.OnCancelAnalysis(null, null); h.OnCancelSwitching(null, null);
                    Check(!seen.IsCancellationRequested && h._loadJob != null, "A7 editing settings and other cancel buttons do not cancel load");
                    Check(h.ShuntBox.Text == "2.5", "A7 new setting is retained while loading");
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._currentCapture, next) && h.AssumeAlignedCheck.IsChecked == false,
                    "A7 successful replacement clears alignment even if checked during loading");
                Check(h.ShuntBox.Text == "2.5" && Has(h.StatusText.Text, "I file loaded"), "A7 load does not silently change the shunt");
                Check(Has(h.SwitchingResultText.Text, "No current"), "A7 successful publication clears waiting text");
                h.AssumeAlignedCheck.IsChecked = true;
                Task afterAc = h.AnalyzeAcAsync(); pump.Finish(afterAc);
                Check(h._metrics != null && Has(h.StatusText.Text, "CONDITIONAL"), "A7 AC can run again after acknowledgement");
                Task afterSw = h.AnalyzeSwitchingAsync(); pump.Finish(afterSw);
                Check(Has(h.SwitchingResultText.Text, "not verified") && !Has(h.SwitchingResultText.Text, "Wait for the file load"),
                    "A7 switching can run again after acknowledgement");
            }
        }
        private static void Load8()
        {
            using (var pump = new LoadPump())
            {
                Harness h = ReadyAc(); CaptureData v = h._voltageCapture; CancellationTokenSource outer = null; int workers = 0;
                h._loadWorkerOverride = delegate(string path, CancellationToken token) { workers++; return Marker(30); };
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate
                { outer = h._loadJob; h.OnPowerAnalyzerClosed(null, EventArgs.Empty); };
                Task load = h.LoadVoltageTask("close-inside-dialog"); pump.Finish(load); Microsoft.Win32.OpenFileDialog.DuringShow = null;
                Check(workers == 0 && object.ReferenceEquals(h._voltageCapture, v), "A8 close in modal dialog cannot start worker or publish");
                Check(h._loadJob == null && outer != null && Disposed(outer), "A8 close in dialog retires and disposes owner");
            }
            using (var pump = new LoadPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = ReadyAc(); CaptureData v = h._voltageCapture, newer = Marker(31); Task nested = null, first = null;
                CancellationTokenSource outer = null; string pathSeen = null; int workers = 0;
                h._loadWorkerOverride = delegate(string path, CancellationToken token)
                { pathSeen = path; Interlocked.Increment(ref workers); entered.Set(); Wait(release, "LOAD A8 nested release"); return newer; };
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate
                {
                    Microsoft.Win32.OpenFileDialog.DuringShow = null;
                    outer = h._loadJob; nested = h.LoadCurrentTask("nested-current");
                };
                try
                {
                    first = h.LoadVoltageTask("outer-voltage"); Wait(entered, "LOAD A8 nested worker");
                    Check(Has(h.StatusText.Text, "Loading current"), "A8 stale modal return cannot replace newer loading status");
                }
                finally { release.Set(); }
                pump.Finish(first, nested);
                Check(workers == 1 && pathSeen == "nested-current", "A8 nested selection retires outer modal selection");
                Check(object.ReferenceEquals(h._voltageCapture, v) && object.ReferenceEquals(h._currentCapture, newer),
                    "A8 only nested current is published");
                Check(outer != null && Disposed(outer) && h._loadJob == null, "A8 both nested and outer owners are released");
            }
            using (var pump = new LoadPump())
            {
                Harness h = ReadyAc();
                for (int k = 0; k < 24; k++)
                {
                    int mode = k % 3; CaptureData before = h._voltageCapture, result = Marker(100 + k);
                    using (var entered = new ManualResetEventSlim())
                    using (var release = new ManualResetEventSlim())
                    {
                        h._loadWorkerOverride = delegate(string path, CancellationToken token)
                        {
                            entered.Set(); Wait(release, "LOAD A8 repeated worker release");
                            if (mode == 1) throw new InvalidDataException("synthetic stress error");
                            return result;
                        };
                        Task load = null; CancellationTokenSource source = null;
                        try
                        {
                            load = h.LoadVoltageTask("stress-" + k); Wait(entered, "LOAD A8 repeated worker start");
                            source = h._loadJob;
                            if (mode == 0) h.OnCancelLoad(null, null);
                        }
                        finally { release.Set(); }
                        pump.Finish(load);
                        bool correct = mode == 2 ? object.ReferenceEquals(h._voltageCapture, result) && Has(h.StatusText.Text, "V loaded")
                            : object.ReferenceEquals(h._voltageCapture, before) && Has(h.StatusText.Text, mode == 0 ? "Load canceled" : "Cannot load");
                        Check(correct && h._loadJob == null && source != null && Disposed(source),
                            "A8 repeated cancel/error/success preserves owner and state: " + k);
                    }
                }
            }
        }
    }
}
