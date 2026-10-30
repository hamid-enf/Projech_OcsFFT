using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

// These cases use product-extracted handler bodies with a thread-affine fake
// dispatcher, fake chart/controls and test-only worker barriers. Not WPF.
internal static partial class ProfilerWindowChecks
{
    public static int RunAsync(int group, string scratch, out int failures)
    {
        return Harness.RunAsync(group, scratch, out failures);
    }
    private sealed partial class Harness
    {
        private static void Wait(ManualResetEventSlim signal, string what)
        { if (!signal.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException(what); }
        private static bool Disposed(CancellationTokenSource source)
        {
            try { CancellationToken token = source.Token; return false; }
            catch (ObjectDisposedException) { return true; }
        }
        private static CaptureData Marker(double value, int n = 512)
        {
            var samples = new double[n]; for (int i = 0; i < n; i++) samples[i] = value;
            return new CaptureData { Samples = samples, SampleRateHz = 1000, CreatedUtc = DateTime.UtcNow,
                SourceType = "synthetic", SourceParams = new Dictionary<string, object>() };
        }
        private static Harness Ready()
        {
            var h = new Harness(); h._capture = Marker(0.02); h._captureName = "prior.enfcap";
            return h;
        }
        private static Tuple<PowerProfile, PowerProfileTrace> Compute(CaptureData capture, PowerBand[] bands, double volts, string shunt)
        {
            // Deliberately ignore a retired token; this challenges the UI
            // identity checks even if a worker is slow or uncooperative.
            return ComputeProfilerResult(capture, bands, volts, shunt, CancellationToken.None);
        }
        private Task BeginLoad(string path)
        {
            Microsoft.Win32.OpenFileDialog.NextResult = true;
            Microsoft.Win32.OpenFileDialog.NextPath = path;
            return LoadProfileCaptureAsync();
        }
        public static int RunAsync(int group, string scratch, out int failures)
        {
            Reset();
            try
            {
                switch (group)
                {
                    case 3: A3(); break;
                    case 4: A4(); A4CanceledOrdering(); break;
                    case 5: A5(scratch); A5Extra(scratch); A5CanceledOrdering(); break;
                    case 6: A6(); A6Extra(); break;
                    case 7: A7(); A7CoreTokens(scratch); break;
                    case 8: A8(); break;
                    default: throw new ArgumentOutOfRangeException("group");
                }
            }
            catch (Exception ex) { failed++; Console.WriteLine("  [FAIL] profiler A" + group + " exception: " + ex); }
            finally { Microsoft.Win32.OpenFileDialog.DuringShow = null; Microsoft.Win32.OpenFileDialog.FileNameRead = null; }
            failures = failed; return passed;
        }
        private static void A3()
        {
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); h.ShuntBox.Text = "2"; h.VoltageBox.Text = "4";
                CaptureData seen = null; PowerBand[] capturedBands = null; double seenVolts = -1; string seenShunt = null;
                int worker = ProfilerFakeUi.Owner; CancellationTokenSource source = null; Task task = null;
                h._analysisOverride = delegate(CaptureData capture, PowerBand[] bands, double volts, string shunt, CancellationToken token)
                {
                    seen = capture; capturedBands = bands; seenVolts = volts; seenShunt = shunt;
                    worker = Thread.CurrentThread.ManagedThreadId; entered.Set(); Wait(release, "A3 release");
                    return Compute(capture, bands, volts, shunt);
                };
                try
                {
                    task = h.AnalyzeProfileAsync(); source = h._analysisJob; Wait(entered, "A3 analysis worker");
                    Check(!task.IsCompleted && source != null && Has(h.StatusText.Text, "Analyzing profile"), "A3 analysis returns pending with status");
                    Check(worker != ProfilerFakeUi.Owner, "A3 profile worker is off the fake UI thread");
                    Check(object.ReferenceEquals(seen, h._capture) && capturedBands != null && capturedBands.Length == 2,
                        "A3 worker receives captured data and parsed band snapshot");
                    Check(seenVolts == 4 && seenShunt == "2", "A3 worker receives captured supply and shunt, not controls");
                    Check(h._profile == null && h.TraceChart.Points == 0, "A3 no profile publishes before worker completion");
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(h._profile != null && Math.Abs(h._profile.MeanAmps - 0.01) < 1e-12,
                    "A3 shunt is applied and current profile is published");
                Check(h.TraceChart.Points == 512 && h.TraceChart.PreparedValues == 512 && h.StatesList.Items.Count == 1,
                    "A3 bounded prepared trace and state table publish on fake UI");
                Check(Has(h.StatusText.Text, "CONDITIONAL") && Has(h.StatusText.Text, "not verified")
                    && Has(h.StatusText.Text, "does not prove continuity"), "A3 limitations remain visible");
                Check(h._analysisJob == null && Disposed(source), "A3 owner clears and disposes completed source");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready();
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { entered.Set(); Wait(release, "A3 event release"); return Compute(c, b, v, s); };
                try
                {
                    h.OnAnalyze(null, null); Wait(entered, "A3 event worker");
                    Check(h._analysisJob != null && Has(h.StatusText.Text, "Analyzing"), "A3 async-void event returns while worker is pending");
                }
                finally { release.Set(); }
                pump.Until(delegate { return h._analysisJob == null; });
                Check(h._profile != null && Has(h.StatusText.Text, "CONDITIONAL"), "A3 event continuation publishes on fake dispatcher");
                while (pump.RunOne(false)) { }
            }
        }
        private static void A4()
        {
            string[] names = { "shunt", "voltage", "bands" };
            for (int which = 0; which < names.Length; which++)
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CancellationToken seen = CancellationToken.None; CancellationTokenSource source = null; Task task = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A4 settings release"); return Compute(c, b, v, s); };
                string message = null; bool signaled = false, stillAlive = false;
                try
                {
                    task = h.AnalyzeProfileAsync(); source = h._analysisJob; Wait(entered, "A4 settings worker");
                    if (which == 0) h.ShuntBox.Text = "2";
                    else if (which == 1) h.VoltageBox.Text = "2";
                    else h.BandsBox.Text = "all, 0, 1";
                    signaled = seen.IsCancellationRequested; stillAlive = !Disposed(source); message = h.StatusText.Text;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(signaled && stillAlive && Disposed(source), "A4 editing " + names[which] + " signals but does not dispose the running source");
                Check(h._profile == null && h.TraceChart.Points == 0 && h.StatusText.Text == message && Has(message, "settings changed"),
                    "A4 stale success after changing " + names[which] + " cannot publish");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture; CancellationToken seen = CancellationToken.None;
                Task task = null; CancellationTokenSource source = null; string status = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A4 cancel release"); return Compute(c, b, v, s); };
                try
                {
                    task = h.AnalyzeProfileAsync(); source = h._analysisJob; Wait(entered, "A4 cancel worker");
                    h.OnCancelWork(null, null); status = h.StatusText.Text;
                    Check(seen.IsCancellationRequested && h._analysisJob == null && !Disposed(source), "A4 Cancel work retires and signals without early disposal");
                    Check(object.ReferenceEquals(h._capture, prior) && Has(status, "Analysis canceled"), "A4 cancel preserves input and reports the action");
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(h._profile == null && h.StatusText.Text == status && Disposed(source), "A4 late uncooperative success is suppressed and source disposed");
                h.OnCancelWork(null, null);
                Check(h.StatusText.Text == status && h._analysisJob == null, "A4 idle cancel is a no-op");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); Task task = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { entered.Set(); Wait(release, "A4 old error release"); throw new InvalidOperationException("OLD PROFILE FAILURE"); };
                try
                {
                    task = h.AnalyzeProfileAsync(); Wait(entered, "A4 old error worker");
                    h.VoltageBox.Text = "2";
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(h._profile == null && Has(h.StatusText.Text, "settings changed") && !Has(h.StatusText.Text, "OLD PROFILE FAILURE"),
                    "A4 stale analysis failure cannot overwrite newer status");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); Task task = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { entered.Set(); Wait(release, "A4 queued release"); return Compute(c, b, v, s); };
                try { task = h.AnalyzeProfileAsync(); Wait(entered, "A4 queued worker"); }
                finally { release.Set(); }
                pump.WaitForCount(1);
                Check(!task.IsCompleted && h._analysisJob != null, "A4 result can be complete while UI callback is still queued");
                h.BandsBox.Text = "all, 0, 1"; pump.Finish(task);
                Check(h._profile == null && Has(h.StatusText.Text, "settings changed"), "A4 edit after computation but before callback rejects stale result");
            }
            using (var pump = new ProfilerPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            using (var newRelease = new ManualResetEventSlim())
            {
                Harness h = Ready(); Task old = null, newer = null; CancellationTokenSource oldSource = null, newSource = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { oldEntered.Set(); Wait(oldRelease, "A4 old ordering release"); return Compute(c, b, v, s); };
                try
                {
                    old = h.AnalyzeProfileAsync(); oldSource = h._analysisJob; Wait(oldEntered, "A4 old ordering worker");
                    h.OnCancelWork(null, null);
                    h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                    { newEntered.Set(); Wait(newRelease, "A4 new ordering release"); return Compute(c, b, v, s); };
                    newer = h.AnalyzeProfileAsync(); newSource = h._analysisJob;
                    oldRelease.Set(); Wait(newEntered, "A4 new ordering worker");
                    pump.WaitForCount(1); // old completion is queued before the new one can finish
                    newRelease.Set(); pump.WaitForCount(2);
                    Check(pump.RunOne(true) && h._profile != null && h._analysisJob == null, "A4 newer callback can publish before old callback");
                    PowerProfile accepted = h._profile; string status = h.StatusText.Text;
                    Check(pump.RunOne(false) && object.ReferenceEquals(h._profile, accepted) && h.StatusText.Text == status,
                        "A4 old callback cannot erase the newer profile or status");
                }
                finally { oldRelease.Set(); newRelease.Set(); }
                pump.Finish(old, newer);
                Check(Disposed(oldSource) && Disposed(newSource), "A4 both callback owners dispose their own sources");
            }
        }
        private static void A4CanceledOrdering()
        {
            for (int newestFirst = 0; newestFirst < 2; newestFirst++)
            using (var pump = new ProfilerPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            using (var newRelease = new ManualResetEventSlim())
            {
                Harness h = Ready(); Task old = null, newer = null; CancellationTokenSource newSource = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { oldEntered.Set(); Wait(oldRelease, "A4 canceled-order old release"); throw new OperationCanceledException(token); };
                try
                {
                    old = h.AnalyzeProfileAsync(); Wait(oldEntered, "A4 canceled-order old worker"); h.OnCancelWork(null, null);
                    h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                    { newEntered.Set(); Wait(newRelease, "A4 canceled-order new release"); return Compute(c, b, v, s); };
                    newer = h.AnalyzeProfileAsync(); newSource = h._analysisJob;
                    oldRelease.Set(); Wait(newEntered, "A4 canceled-order new worker"); pump.WaitForCount(1);
                    if (newestFirst == 0)
                    {
                        pump.RunOne(false);
                        Check(object.ReferenceEquals(h._analysisJob, newSource) && !newer.IsCompleted
                            && h._profile == null && Has(h.StatusText.Text, "Analyzing"),
                            "A4 canceled old owner cannot clear a newer still-running analysis job or status");
                        newRelease.Set(); pump.Finish(old, newer);
                        Check(h._profile != null && Has(h.StatusText.Text, "CONDITIONAL"), "A4 newer analysis succeeds after old cancellation callback");
                    }
                    else
                    {
                        newRelease.Set(); pump.WaitForCount(2); pump.RunOne(true);
                        PowerProfile accepted = h._profile; string status = h.StatusText.Text;
                        pump.RunOne(false); pump.Finish(old, newer);
                        Check(accepted != null && object.ReferenceEquals(h._profile, accepted) && h.StatusText.Text == status,
                            "A4 stale canceled analysis cannot clear a newer completed profile or status");
                        Check(Disposed(newSource), "A4 new analysis owner disposes its own source after reordered cancellation");
                    }
                }
                finally { oldRelease.Set(); newRelease.Set(); }
            }
        }
        private static void A5(string scratch)
        {
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture, next = Marker(0.001); string seenPath = null;
                int worker = ProfilerFakeUi.Owner; CancellationTokenSource source = null; Task load = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { seenPath = path; worker = Thread.CurrentThread.ManagedThreadId; entered.Set(); Wait(release, "A5 load release"); return next; };
                try
                {
                    load = h.BeginLoad("selected.enfcap"); source = h._loadJob; Wait(entered, "A5 load worker");
                    Check(!load.IsCompleted && object.ReferenceEquals(h._capture, prior), "A5 old input stays intact while load is pending");
                    Check(seenPath == "selected.enfcap" && worker != ProfilerFakeUi.Owner && Has(h.StatusText.Text, "Loading current"),
                        "A5 path snapshot and read use worker, loading status on fake UI");
                    Task blocked = h.AnalyzeProfileAsync();
                    bool refused = pump.UntilWithin(delegate { return blocked.IsCompleted; }, TimeSpan.FromSeconds(5));
                    Check(refused && h._analysisJob == null && Has(h.StatusText.Text, "Wait for the capture load"),
                        "A5 analysis cannot start while a load is current");
                    if (!refused) release.Set(); // clean up even when the guard is deliberately mutated
                    pump.Finish(blocked);
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._capture, next) && h._captureName == "selected.enfcap", "A5 successful current load replaces input/name");
                Check(h._loadJob == null && Disposed(source) && Has(h.StatusText.Text, "not verified"), "A5 completed load cleans its source and retains warning");
            }
            using (var pump = new ProfilerPump())
            {
                Harness h = Ready(); string path = Path.Combine(scratch, "actual-profiler.enfcap");
                CaptureFile.Save(path, Marker(0.012));
                pump.Finish(h.BeginLoad(path));
                Check(h._capture != null && h._capture.Samples[15] == 0.012 && h._captureName == "actual-profiler.enfcap",
                    "A5 actual checksum-verifying Core file I/O loads a synthetic file");
                CaptureData prior = h._capture; pump.Finish(h.AnalyzeProfileAsync()); h.OnSetBaseline(null, null);
                PowerProfile baseline = h._baseline;
                string corrupt = Path.Combine(scratch, "bad-profiler.enfcap");
                byte[] bytes = File.ReadAllBytes(path); bytes[bytes.Length - 1] ^= 1; File.WriteAllBytes(corrupt, bytes);
                pump.Finish(h.BeginLoad(corrupt));
                Check(object.ReferenceEquals(h._capture, prior) && h._profile == null && Has(h.StatusText.Text, "checksum"),
                    "A5 corrupt payload preserves old input and clears result");
                Check(object.ReferenceEquals(h._baseline, baseline), "A5 failed load preserves an explicitly saved baseline");
                var gap = Marker(0.012); gap.Gaps = new[] { new CaptureGap(1, 1) }; gap.GapsTotalMissing = 1;
                string gapPath = Path.Combine(scratch, "profiler-gap.enfcap"); CaptureFile.Save(gapPath, gap);
                pump.Finish(h.BeginLoad(gapPath));
                Check(object.ReferenceEquals(h._capture, prior) && Has(h.StatusText.Text, "gap"), "A5 reported gap is refused before input replacement");
                gap.GapsTotalMissing = 2; gap.GapsTruncated = true;
                string truncPath = Path.Combine(scratch, "profiler-truncated.enfcap"); CaptureFile.Save(truncPath, gap);
                pump.Finish(h.BeginLoad(truncPath));
                Check(object.ReferenceEquals(h._capture, prior) && Has(h.StatusText.Text, "truncated"), "A5 truncated loss ledger is refused before input replacement");
                pump.Finish(h.BeginLoad(Path.Combine(scratch, "missing-profiler.enfcap")));
                Check(object.ReferenceEquals(h._capture, prior) && Has(h.StatusText.Text, "Cannot load"), "A5 missing file leaves old input intact");
                Microsoft.Win32.OpenFileDialog.NextResult = false; pump.Finish(h.LoadProfileCaptureAsync());
                Check(object.ReferenceEquals(h._capture, prior) && Has(h.StatusText.Text, "Load canceled"), "A5 canceled dialog retains input");
                Microsoft.Win32.OpenFileDialog.NextResult = true;
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate { throw new InvalidOperationException("synthetic dialog failure"); };
                try { pump.Finish(h.BeginLoad("ignored")); }
                finally { Microsoft.Win32.OpenFileDialog.DuringShow = null; }
                Check(object.ReferenceEquals(h._capture, prior) && Has(h.StatusText.Text, "synthetic dialog failure"), "A5 dialog exception is reported without replacing input");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture; CancellationToken seen = CancellationToken.None;
                Task task = null; CancellationTokenSource source = null; string status = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A5 cancelled error release"); throw new InvalidOperationException("OLD LOAD FAILURE"); };
                try
                {
                    task = h.BeginLoad("old.enfcap"); source = h._loadJob; Wait(entered, "A5 cancelled error worker");
                    h.OnCancelWork(null, null); status = h.StatusText.Text;
                    Check(seen.IsCancellationRequested && !Disposed(source) && Has(status, "Load canceled"), "A5 cancel signals active load without early disposal");
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(object.ReferenceEquals(h._capture, prior) && h.StatusText.Text == status && Disposed(source), "A5 late load error cannot replace cancel status/input");
            }
        }
        private static void A5Extra(string scratch)
        {
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData next = Marker(0.001);
                h._loadOverride = delegate(string path, CancellationToken token)
                { entered.Set(); Wait(release, "A5 event load release"); return next; };
                try
                {
                    Microsoft.Win32.OpenFileDialog.NextResult = true; Microsoft.Win32.OpenFileDialog.NextPath = "event.enfcap";
                    h.OnLoad(null, null); Wait(entered, "A5 event load worker");
                    Check(h._loadJob != null && Has(h.StatusText.Text, "Loading current"), "A5 async-void load event returns while its worker is pending");
                }
                finally { release.Set(); }
                pump.Until(delegate { return h._loadJob == null; });
                Check(object.ReferenceEquals(h._capture, next) && h._captureName == "event.enfcap", "A5 load event publishes on the fake dispatcher");
                while (pump.RunOne(false)) { }
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture; CancellationToken seen = CancellationToken.None;
                Task load = null; string status = null; CancellationTokenSource source = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A5 close load release"); return Marker(0.001); };
                try
                {
                    load = h.BeginLoad("close.enfcap"); source = h._loadJob; Wait(entered, "A5 close load worker");
                    status = h.StatusText.Text; h.OnProfilerClosed(null, EventArgs.Empty);
                    Check(seen.IsCancellationRequested && h._loadJob == null && !Disposed(source), "A5 close retires load without disposing a live worker source");
                }
                finally { release.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._capture, prior) && h.StatusText.Text == status && Disposed(source),
                    "A5 worker finishing after close cannot publish or change UI status");
            }
            using (var pump = new ProfilerPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            using (var newRelease = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData accepted = Marker(0.001); Task old = null, newer = null;
                CancellationTokenSource oldSource = null, newSource = null;
                h._loadOverride = delegate(string p, CancellationToken t)
                { oldEntered.Set(); Wait(oldRelease, "A5 old load order release"); return Marker(0.02); };
                try
                {
                    old = h.BeginLoad("old.enfcap"); oldSource = h._loadJob; Wait(oldEntered, "A5 old load order worker");
                    h._loadOverride = delegate(string p, CancellationToken t)
                    { newEntered.Set(); Wait(newRelease, "A5 new load order release"); return accepted; };
                    newer = h.BeginLoad("new.enfcap"); newSource = h._loadJob;
                    oldRelease.Set(); Wait(newEntered, "A5 new load order worker");
                    pump.WaitForCount(1); // pin the old callback before releasing the new worker
                    newRelease.Set(); pump.WaitForCount(2);
                    Check(pump.RunOne(true) && object.ReferenceEquals(h._capture, accepted) && h._loadJob == null,
                        "A5 newer load callback publishes before the older one");
                    string status = h.StatusText.Text;
                    Check(pump.RunOne(false) && object.ReferenceEquals(h._capture, accepted) && h._captureName == "new.enfcap" && h.StatusText.Text == status,
                        "A5 old load callback cannot overwrite the new capture or status");
                }
                finally { oldRelease.Set(); newRelease.Set(); }
                pump.Finish(old, newer);
                Check(Disposed(oldSource) && Disposed(newSource), "A5 old/new load continuations dispose their own sources");
            }
        }
        private static void A5CanceledOrdering()
        {
            for (int newestFirst = 0; newestFirst < 2; newestFirst++)
            using (var pump = new ProfilerPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            using (var newRelease = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData accepted = Marker(0.001); Task old = null, newer = null; CancellationTokenSource newSource = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { oldEntered.Set(); Wait(oldRelease, "A5 canceled-order old release"); throw new OperationCanceledException(token); };
                try
                {
                    old = h.BeginLoad("old.enfcap"); Wait(oldEntered, "A5 canceled-order old worker");
                    h._loadOverride = delegate(string path, CancellationToken token)
                    { newEntered.Set(); Wait(newRelease, "A5 canceled-order new release"); return accepted; };
                    newer = h.BeginLoad("new.enfcap"); newSource = h._loadJob;
                    oldRelease.Set(); Wait(newEntered, "A5 canceled-order new worker"); pump.WaitForCount(1);
                    if (newestFirst == 0)
                    {
                        pump.RunOne(false);
                        Check(object.ReferenceEquals(h._loadJob, newSource) && !newer.IsCompleted && Has(h.StatusText.Text, "Loading current"),
                            "A5 canceled old owner cannot clear a newer still-running load job or status");
                        newRelease.Set(); pump.Finish(old, newer);
                        Check(object.ReferenceEquals(h._capture, accepted) && h._captureName == "new.enfcap", "A5 new load publishes after old cancellation callback");
                    }
                    else
                    {
                        newRelease.Set(); pump.WaitForCount(2); pump.RunOne(true);
                        string status = h.StatusText.Text; pump.RunOne(false); pump.Finish(old, newer);
                        Check(object.ReferenceEquals(h._capture, accepted) && h._captureName == "new.enfcap" && h.StatusText.Text == status,
                            "A5 stale canceled load cannot overwrite newer completed input or status");
                        Check(Disposed(newSource), "A5 new load owner disposes its source after reordered cancellation");
                    }
                }
                finally { oldRelease.Set(); newRelease.Set(); }
            }
        }
        private static void A6()
        {
            using (var pump = new ProfilerPump())
            using (var firstEntered = new ManualResetEventSlim())
            using (var firstRelease = new ManualResetEventSlim())
            using (var secondWaiting = new ManualResetEventSlim())
            using (var secondEntered = new ManualResetEventSlim())
            using (var secondRelease = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData next = Marker(0.001); Task analysis = null, load = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { firstEntered.Set(); Wait(firstRelease, "A6 first analysis release"); return Compute(c, b, v, s); };
                h._beforeLoadWait = delegate(CancellationToken token) { secondWaiting.Set(); };
                h._loadOverride = delegate(string path, CancellationToken token)
                { secondEntered.Set(); Wait(secondRelease, "A6 next load release"); return next; };
                try
                {
                    analysis = h.AnalyzeProfileAsync(); Wait(firstEntered, "A6 old analysis worker");
                    load = h.BeginLoad("next.enfcap"); Wait(secondWaiting, "A6 load waiter");
                    bool enteredWhileHeld = secondEntered.Wait(TimeSpan.FromMilliseconds(250));
                    Check(!enteredWhileHeld && h._analysisJob == null && h._loadJob != null, "A6 a new load retires analysis and waits behind its worker");
                    firstRelease.Set(); Wait(secondEntered, "A6 next load worker");
                    Check(h._profile == null && !load.IsCompleted, "A6 retired analysis does not publish while load owns gate");
                }
                finally { firstRelease.Set(); secondRelease.Set(); }
                pump.Finish(analysis, load);
                Check(object.ReferenceEquals(h._capture, next) && h._profile == null && Has(h.StatusText.Text, "Loaded"),
                    "A6 current load wins after retired analysis settles");
            }
            using (var pump = new ProfilerPump())
            using (var firstEntered = new ManualResetEventSlim())
            using (var firstRelease = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var secondEntered = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture; Task load = null, analysis = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { firstEntered.Set(); Wait(firstRelease, "A6 old load release"); return Marker(0.001); };
                h._beforeAnalysisWait = delegate(CancellationToken token) { waiting.Set(); };
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { secondEntered.Set(); return Compute(c, b, v, s); };
                try
                {
                    load = h.BeginLoad("retired.enfcap"); Wait(firstEntered, "A6 old load worker");
                    h.OnCancelWork(null, null);
                    analysis = h.AnalyzeProfileAsync(); Wait(waiting, "A6 analysis waiter");
                    Check(!secondEntered.IsSet && h._analysisJob != null, "A6 analysis after canceled load waits for the prior worker");
                    h.OnCancelWork(null, null);
                    bool settled = pump.UntilWithin(delegate { return analysis.IsCompleted; }, TimeSpan.FromSeconds(5));
                    // If the waiter ignored cancellation, let the old worker go
                    // before asserting, so a slow mutant is a real failed pin,
                    // not a test timeout or an abandoned worker.
                    if (!settled) firstRelease.Set();
                    pump.Finish(analysis);
                    Check(settled && !secondEntered.IsSet && h._analysisJob == null && Has(h.StatusText.Text, "Analysis canceled"),
                        "A6 a canceled gate waiter finishes without entering the worker");
                }
                finally { firstRelease.Set(); }
                pump.Finish(load);
                Check(object.ReferenceEquals(h._capture, prior) && h._profile == null, "A6 neither canceled operation replaces retained input or publishes a profile");
            }
            using (var pump = new ProfilerPump())
            using (var both = new CountdownEvent(2))
            using (var release = new ManualResetEventSlim())
            {
                Harness a = Ready(), b = Ready(); Task one = null, two = null;
                a._loadOverride = b._loadOverride = delegate(string path, CancellationToken token)
                { both.Signal(); Wait(release, "A6 separate windows release"); return Marker(0.001); };
                bool concurrent = false;
                try
                {
                    one = a.BeginLoad("a.enfcap"); two = b.BeginLoad("b.enfcap");
                    concurrent = both.Wait(TimeSpan.FromSeconds(5));
                }
                finally { release.Set(); }
                pump.Finish(one, two);
                Check(concurrent && a._captureName == "a.enfcap" && b._captureName == "b.enfcap", "A6 separate windows may load concurrently; the gate is not global");
            }
        }
        private static void A6Extra()
        {
            using (var pump = new ProfilerPump())
            using (var oldEntered = new ManualResetEventSlim())
            using (var oldRelease = new ManualResetEventSlim())
            using (var waiting = new ManualResetEventSlim())
            using (var newEntered = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData prior = h._capture; Task load = null, analysis = null;
                h._loadOverride = delegate(string path, CancellationToken token)
                { oldEntered.Set(); Wait(oldRelease, "A6 success old release"); return Marker(0.001); };
                h._beforeAnalysisWait = delegate(CancellationToken token) { waiting.Set(); };
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { newEntered.Set(); return Compute(c, b, v, s); };
                try
                {
                    load = h.BeginLoad("retired.enfcap"); Wait(oldEntered, "A6 success old load worker");
                    h.OnCancelWork(null, null); analysis = h.AnalyzeProfileAsync(); Wait(waiting, "A6 success analysis waiter");
                    Check(!newEntered.IsSet, "A6 successful analysis waits while the retired load owns the gate");
                }
                finally { oldRelease.Set(); }
                pump.Finish(load, analysis);
                Check(newEntered.IsSet && object.ReferenceEquals(h._capture, prior) && h._profile != null
                    && Has(h.StatusText.Text, "CONDITIONAL"), "A6 analysis after canceled load uses retained input and can succeed");
            }
        }
        private static void A7()
        {
            using (var pump = new ProfilerPump())
            {
                Harness h = Ready(); pump.Finish(h.AnalyzeProfileAsync()); h.OnSetBaseline(null, null);
                PowerProfile baseline = h._baseline; Check(baseline != null, "A7 successful result can be saved as baseline");
                h._capture = Marker(0.021); h._captureName = "candidate.enfcap"; pump.Finish(h.AnalyzeProfileAsync()); h.OnCompare(null, null);
                Check(Has(h.CompareText.Text, "STATE-MEAN PASS (conditional)") && Has(h.CompareText.Text, "dwell time"),
                    "A7 a new candidate compares with the saved baseline using limited state means");
                h.TraceChart.ThrowOnNextSet = true; pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile == null && h.TraceChart.Points == 0 && h.StatesList.Items.Count == 0
                    && Has(h.StatusText.Text, "synthetic chart failure") && object.ReferenceEquals(h._baseline, baseline),
                    "A7 failed chart publication clears partial current output but preserves baseline");
                h.StatesList.Items.ThrowOnNextAdd = true; pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile == null && h.TraceChart.Points == 0 && h.StatesList.Items.Count == 0
                    && Has(h.StatusText.Text, "synthetic list failure"), "A7 table failure also clears partial chart and current profile");
                pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile != null && h._analysisJob == null, "A7 analysis can retry after a presentation failure");
                h._capture.Recovered = true; pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile == null && Has(h.StatusText.Text, "checksum"), "A7 analysis revalidates the input before profiling");
                h._capture.Recovered = false;
                h.ShuntBox.Text = "bad"; pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile == null && Has(h.StatusText.Text, "Shunt"), "A7 malformed shunt fails in current worker with no partial result");
                h.ShuntBox.Text = ""; h.BandsBox.Text = "bad"; pump.Finish(h.AnalyzeProfileAsync());
                Check(h._profile == null && Has(h.StatusText.Text, "line 1"), "A7 malformed bands fail before scheduling a worker");
                h.BandsBox.Text = "all, 0, 100"; var large = Marker(0.5, 65537);
                large.Samples[17] = 40; large.Samples[32769] = 80; h._capture = large; h._captureName = "large.enfcap";
                pump.Finish(h.AnalyzeProfileAsync());
                bool maxFound = false; foreach (double x in h.TraceChart.LastValues) if (x == 80) maxFound = true;
                Check(h._profile != null && h._profile.SampleCount == 65537 && h.TraceChart.PreparedValues <= 40000,
                    "A7 full analysis feeds a bounded chart handoff");
                Check(maxFound && h.TraceChart.Stride > 1 && Has(h.StatusText.Text, "decimated envelope"),
                    "A7 prepared chart keeps the spike and discloses the envelope");
            }
        }
        private static void A7CoreTokens(string scratch)
        {
            var capture = Marker(0.02);
            var bands = new[] { new PowerBand("all", 0, 1) };
            for (int stage = 0; stage < 4; stage++)
            using (var cts = new CancellationTokenSource())
            {
                bool after = false, canceled = false; string name = new[] { "read", "shunt", "profile", "trace" }[stage];
                Action<CancellationToken> stop = delegate(CancellationToken ignored) { cts.Cancel(); };
                Action<CancellationToken> reachedAfter = delegate(CancellationToken ignored) { after = true; };
                try
                {
                    if (stage == 0) { _beforeReadCore = stop; _afterReadCore = reachedAfter; }
                    else if (stage == 1) { _beforeShuntCore = stop; _afterShuntCore = reachedAfter; }
                    else if (stage == 2) { _beforeProfileCore = stop; _afterProfileCore = reachedAfter; }
                    else { _beforeTraceCore = stop; _afterTraceCore = reachedAfter; }
                    try
                    {
                        if (stage == 0)
                        {
                            string path = Path.Combine(scratch, "token-propagation.enfcap");
                            CaptureFile.Save(path, capture);
                            ReadProfilerCapture(path, cts.Token);
                        }
                        else ComputeProfilerResult(capture, bands, 3.3, "2", cts.Token);
                    }
                    catch (OperationCanceledException) { canceled = true; }
                }
                finally
                {
                    _beforeReadCore = _afterReadCore = _beforeShuntCore = _afterShuntCore = null;
                    _beforeProfileCore = _afterProfileCore = _beforeTraceCore = _afterTraceCore = null;
                }
                Check(canceled && !after, "A7 the real " + name + " Core call receives the token and stops at its boundary");
            }
        }
        private static void A8()
        {
            using (var pump = new ProfilerPump())
            {
                Harness h = Ready(); CaptureData original = h._capture; bool called = false;
                h._loadOverride = delegate(string p, CancellationToken t) { called = true; return Marker(0.001); };
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate { h.OnProfilerClosed(null, EventArgs.Empty); };
                try { pump.Finish(h.BeginLoad("old.enfcap")); }
                finally { Microsoft.Win32.OpenFileDialog.DuringShow = null; }
                Check(h._profilerClosed && h._loadJob == null && !called && object.ReferenceEquals(h._capture, original),
                    "A8 close during the modal dialog prevents a worker and later publication");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CaptureData replacement = Marker(0.001); Task newer = null;
                var reads = new List<string>(); Microsoft.Win32.OpenFileDialog.FileNameRead = delegate(string path) { reads.Add(path); };
                CancellationTokenSource oldSource = null, newSource = null;
                h._loadOverride = delegate(string p, CancellationToken t)
                { entered.Set(); Wait(release, "A8 nested load release"); return replacement; };
                Microsoft.Win32.OpenFileDialog.DuringShow = delegate
                {
                    oldSource = h._loadJob;
                    Microsoft.Win32.OpenFileDialog.DuringShow = null;
                    newer = h.BeginLoad("new.enfcap"); newSource = h._loadJob;
                };
                Task old = null;
                try
                {
                    old = h.BeginLoad("old.enfcap"); Wait(entered, "A8 nested load worker");
                    Check(old.IsCompleted && object.ReferenceEquals(h._loadJob, newSource) && Disposed(oldSource)
                        && Has(h.StatusText.Text, "Loading current"), "A8 modal reentrancy cannot clear the newer load job or status");
                    Check(reads.Count == 1 && reads[0] == "new.enfcap", "A8 stale modal selection is not read after a nested load begins");
                }
                finally { Microsoft.Win32.OpenFileDialog.DuringShow = null; Microsoft.Win32.OpenFileDialog.FileNameRead = null; release.Set(); }
                pump.Finish(old, newer);
                Check(object.ReferenceEquals(h._capture, replacement) && h._captureName == "new.enfcap" && Disposed(newSource),
                    "A8 only the nested current load publishes and disposes its source");
            }
            using (var pump = new ProfilerPump())
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                Harness h = Ready(); CancellationToken seen = CancellationToken.None; Task work = null; string status = null;
                h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                { seen = token; entered.Set(); Wait(release, "A8 close analysis release"); return Compute(c, b, v, s); };
                try
                {
                    work = h.AnalyzeProfileAsync(); Wait(entered, "A8 close analysis worker"); status = h.StatusText.Text;
                    h.OnProfilerClosed(null, EventArgs.Empty);
                    Check(seen.IsCancellationRequested && h._analysisJob == null, "A8 closing signals and retires active analysis");
                }
                finally { release.Set(); }
                pump.Finish(work);
                Check(h._profile == null && h.TraceChart.Points == 0 && h.StatusText.Text == status,
                    "A8 late completion after close cannot touch current fake UI");
            }
            // Every cycle has a start barrier and a release barrier: the worker
            // cannot complete before the intended cancel/error/success action.
            using (var pump = new ProfilerPump())
            {
                for (int cycle = 0; cycle < 24; cycle++)
                using (var entered = new ManualResetEventSlim())
                using (var release = new ManualResetEventSlim())
                {
                    int mode = cycle % 3; Harness h = Ready(); Task task = null;
                    h._analysisOverride = delegate(CaptureData c, PowerBand[] b, double v, string s, CancellationToken token)
                    {
                        entered.Set(); Wait(release, "A8 repeat release");
                        if (mode == 1) throw new InvalidOperationException("selected failure");
                        return Compute(c, b, v, s);
                    };
                    try
                    {
                        task = h.AnalyzeProfileAsync(); Wait(entered, "A8 repeat worker");
                        if (mode == 0) h.OnCancelWork(null, null);
                    }
                    finally { release.Set(); }
                    pump.Finish(task);
                    bool ok = mode == 0 ? h._profile == null && Has(h.StatusText.Text, "Analysis canceled")
                        : mode == 1 ? h._profile == null && Has(h.StatusText.Text, "selected failure")
                        : h._profile != null && Has(h.StatusText.Text, "CONDITIONAL");
                    Check(ok && h._analysisJob == null, "A8 deterministic cancel/error/success cycle " + cycle);
                }
            }
        }
    }
}
