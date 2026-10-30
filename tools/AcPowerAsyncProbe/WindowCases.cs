using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

// Adds AC tests to the existing generated fake-window harness. PumpContext,
// controls and worker seams are synthetic; no WPF/Windows dispatcher runs.
internal static partial class PowerWindowChecks
{
    private sealed partial class Harness
    {
        private static Harness ReadyAc()
        {
            const int n = 512;
            var v = new double[n]; var i = new double[n];
            for (int k = 0; k < n; k++) { v[k] = Math.Sin(2 * Math.PI * 8 * k / n); i[k] = v[k]; }
            var h = new Harness();
            h._voltageCapture = PowerGuardChecks.Capture(v, 5120);
            h._currentCapture = PowerGuardChecks.Capture(i, 5120);
            h.SwitchOnFirstBox.Text = "0"; h.SwitchOnLastBox.Text = "64";
            h.SwitchOffFirstBox.Text = "64"; h.SwitchOffLastBox.Text = "128";
            h.AssumeAlignedCheck.IsChecked = true;
            return h;
        }
        private static PowerMetrics AcCompute(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder)
        {
            // Ignoring the token deliberately tests UI job identity even when
            // a noninterruptible or uncooperative worker finishes late.
            return PowerCaptureGuard.AnalyzeAssumingAligned(v, i, shunt, aligned, maxOrder, CancellationToken.None);
        }
        public static void Ac3(PumpContext pump)
        {
            var h = ReadyAc(); h.ShuntBox.Text = "2"; h.ThdLimitBox.Text = "10"; h.LimitCombo.SelectedIndex = 1;
            var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
            CaptureData seenV = null, seenI = null; string seenShunt = null; bool seenAligned = false;
            int workerThread = 0, seenMax = 0;
            h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
            {
                seenV = v; seenI = i; seenShunt = shunt; seenAligned = aligned; seenMax = maxOrder;
                workerThread = Thread.CurrentThread.ManagedThreadId; entered.Set();
                Wait(release, "AC A3 worker release"); return AcCompute(v,i,shunt,aligned,maxOrder);
            };
            Task task = null;
            try
            {
                task = h.AnalyzeAcAsync(); Wait(entered, "AC A3 worker did not start");
                Check(!task.IsCompleted && Has(h.StatusText.Text,"Analyzing"), "A3 AC handler returns while worker is blocked");
                Check(workerThread != FakeUiThread.Owner, "A3 AC worker runs away from synthetic UI thread");
                Check(object.ReferenceEquals(seenV,h._voltageCapture) && object.ReferenceEquals(seenI,h._currentCapture), "A3 AC worker receives captured data references");
                Check(seenShunt == "2" && seenAligned && seenMax == 20, "A3 AC worker receives captured settings rather than controls");
            }
            finally { release.Set(); }
            pump.Finish(task);
            Check(h._metrics != null && Near(h._metrics.ActiveW,0.25) && h._analysisJob == null, "A3 current AC job publishes and cleans up");
            Check(Has(h.StatusText.Text,"CONDITIONAL") && Has(h.StatusText.Text,"not verified"), "A3 successful AC still discloses unverified assumptions");
            Check(Has(h.GateText.Text,"not certification") && Has(h.GateText.Text,"Partial THD I"), "A3 captured limit settings drive non-certifying presentation");
            Check(h.PhasorCanvas.Children.Count > 0 && h.HarmonicsList.Items.Count > 0, "A3 synthetic UI presentation completed on its owner thread");

            entered = new ManualResetEventSlim(); release = new ManualResetEventSlim();
            h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
            { entered.Set(); Wait(release,"AC A3 event worker release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
            try
            {
                h.OnAnalyze(null,null); Wait(entered,"AC A3 event worker did not start");
                Check(h._analysisJob != null && Has(h.StatusText.Text,"Analyzing"), "A3 async-void AC event returns before worker finishes");
            }
            finally { release.Set(); }
            pump.Until(delegate { return h._analysisJob == null; });
            Check(h._metrics != null && Near(h._metrics.ActiveW,0.25), "A3 AC event continuation publishes on fake dispatcher");
            while (pump.RunOne(false)) { }
        }
        public static void Ac4(PumpContext pump)
        {
            string[] names = { "shunt", "alignment", "THD limit", "harmonic limit" };
            for (int mode = 0; mode < names.Length; mode++)
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { seen = token; entered.Set(); Wait(release,"AC A4 worker release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task task = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeAcAsync(); Wait(entered,"AC A4 worker did not start");
                    if (mode == 0) h.ShuntBox.Text = "2";
                    else if (mode == 1) h.AssumeAlignedCheck.IsChecked = false;
                    else if (mode == 2) h.ThdLimitBox.Text = "10";
                    else h.LimitCombo.SelectedIndex = 1;
                    canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(canceled && h._metrics == null && h.PValue.Text == "—" && h.HarmonicsList.Items.Count == 0
                    && Has(h.StatusText.Text,"Settings changed"), "A4 editing " + names[mode] + " cancels and suppresses stale success");
            }
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { entered.Set(); Wait(release,"AC A4 queued release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task task = null;
                try { task = h.AnalyzeAcAsync(); Wait(entered,"AC A4 queued worker did not start"); }
                finally { release.Set(); }
                pump.WaitForCount(1);
                Check(!task.IsCompleted && h._analysisJob != null, "A4 finished AC work is still queued before UI callback");
                h.ThdLimitBox.Text = "20"; pump.Finish(task);
                Check(h._metrics == null && h.PValue.Text == "—" && Has(h.StatusText.Text,"Settings changed"), "A4 edit after computation but before callback suppresses result");
            }
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { seen = token; entered.Set(); Wait(release,"AC A4 switching edit release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task task = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeAcAsync(); Wait(entered,"AC A4 switching edit worker did not start");
                    h.SwitchOnLastBox.Text = "65"; canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(!canceled && h._metrics != null && Has(h.StatusText.Text,"CONDITIONAL"), "A4 switching-only index edit does not cancel unrelated AC job");
            }
        }
        public static void Ac5(PumpContext pump)
        {
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                CancellationToken seen = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { seen = token; entered.Set(); Wait(release,"AC A5 error release"); throw new InvalidOperationException("OLD AC FAILURE"); };
                Task task = null; CancellationTokenSource retired = null;
                bool canceled = false, alive = false, disposed = false; string message = null;
                try
                {
                    task = h.AnalyzeAcAsync(); Wait(entered,"AC A5 worker did not start"); retired = h._analysisJob;
                    h.OnCancelAnalysis(null,null); canceled = seen.IsCancellationRequested; message = h.StatusText.Text;
                    try { CancellationToken unused = retired.Token; alive = true; } catch (ObjectDisposedException) { }
                }
                finally { release.Set(); }
                pump.Finish(task);
                try { CancellationToken unused = retired.Token; } catch (ObjectDisposedException) { disposed = true; }
                Check(canceled && Has(message,"canceled") && h._analysisJob == null, "A5 Cancel AC retires identity and signals the token");
                Check(alive && disposed, "A5 canceled source stays alive until its worker settles and is then disposed");
                Check(h.StatusText.Text == message && h._metrics == null && !Has(message,"FAILURE"), "A5 stale failure cannot overwrite the cancel message");
            }
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { entered.Set(); Wait(release,"AC A5 old success release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task old = null, newer = null; string invalid = null;
                try
                {
                    old = h.AnalyzeAcAsync(); Wait(entered,"AC A5 old worker did not start");
                    h.ThdLimitBox.Text = "bad"; newer = h.AnalyzeAcAsync(); invalid = h.StatusText.Text;
                }
                finally { release.Set(); }
                pump.Finish(old,newer);
                Check(Has(invalid,"INVALID") && Has(invalid,"THD"), "A5 current synchronous THD parse error is visible");
                Check(h.StatusText.Text == invalid && h._metrics == null, "A5 stale success cannot overwrite newer input error");
            }
            {
                var h = ReadyAc(); h.ShuntBox.Text = "bad";
                Task task = h.AnalyzeAcAsync(); pump.Finish(task);
                Check(Has(h.StatusText.Text,"INVALID") && Has(h.StatusText.Text,"Shunt"), "A5 current Core validation error is visible");
                Check(h._analysisJob == null && h._metrics == null && h.PValue.Text == "—", "A5 current error cleans up with no partial result");
            }
            {
                var h = ReadyAc(); Task task = h.AnalyzeAcAsync(); pump.Finish(task);
                PowerMetrics completed = h._metrics; string message = h.StatusText.Text;
                h.OnCancelAnalysis(null,null);
                Check(completed != null && object.ReferenceEquals(h._metrics,completed) && h.StatusText.Text == message, "A5 idle Cancel AC does not erase a completed result");
            }
            {
                var h = ReadyAc(); h.drawThrows = true; Task task = h.AnalyzeAcAsync(); pump.Finish(task);
                Check(h._metrics == null && h.PValue.Text == "—" && Has(h.StatusText.Text,"INVALID") && Has(h.StatusText.Text,"drawing failure"),
                    "A5 presentation exception clears partial AC rendering and displays its error");
            }
        }
        public static void Ac6(PumpContext pump, string scratch)
        {
            string valid = Path.Combine(scratch,"ac-valid.enfcap"), corrupt = Path.Combine(scratch,"ac-invalid.enfcap");
            CaptureFile.Save(valid, ReadyAc()._currentCapture); File.WriteAllText(corrupt,"not a capture");
            for (int side = 0; side < 2; side++)
            for (int mode = 0; mode < 3; mode++)
            {
                var h = ReadyAc(); CaptureData prior = side == 0 ? h._voltageCapture : h._currentCapture;
                var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim(); CancellationToken seen = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { seen = token; entered.Set(); Wait(release,"AC A6 load release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task task = null, load = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeAcAsync(); Wait(entered,"AC A6 worker did not start");
                    if (mode == 0)
                    {
                        Microsoft.Win32.OpenFileDialog.NextResult = false;
                        load = h.LoadCaptureAsync(side == 0);
                    }
                    else if (side == 0) load = h.LoadVoltageTask(mode == 1 ? corrupt : valid);
                    else load = h.LoadCurrentTask(mode == 1 ? corrupt : valid);
                    canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task,load);
                CaptureData now = side == 0 ? h._voltageCapture : h._currentCapture;
                string label = (side == 0 ? "V " : "I ") + (mode == 0 ? "dialog cancel" : mode == 1 ? "bad file" : "new file");
                string expected = mode == 0 ? "Load canceled" : mode == 1 ? "Cannot load" : side == 0 ? "V loaded" : "I file loaded";
                Check(canceled && h._metrics == null && h.PValue.Text == "—" && Has(h.StatusText.Text,expected),
                    "A6 " + label + " retires old work and suppresses its result");
                Check(mode == 2 ? !object.ReferenceEquals(prior,now) && h.AssumeAlignedCheck.IsChecked == false : object.ReferenceEquals(prior,now),
                    "A6 " + label + " preserves/replaces inputs and acknowledgement correctly");
            }
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim(); CancellationToken seen = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { seen = token; entered.Set(); Wait(release,"AC A6 close release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task task = null; string status = null; bool canceled = false;
                try
                {
                    task = h.AnalyzeAcAsync(); Wait(entered,"AC A6 close worker did not start");
                    status = h.StatusText.Text; h.OnPowerAnalyzerClosed(null,EventArgs.Empty); canceled = seen.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(canceled && h._switchingClosed && h._analysisJob == null, "A6 close retires and cancels the AC job");
                Check(h._metrics == null && h.StatusText.Text == status, "A6 late AC completion touches no control after close");
                h.AnalyzeAcAsync().GetAwaiter().GetResult(); h.OnCancelAnalysis(null,null);
                Check(h.StatusText.Text == status, "A6 post-close AC start or cancel does not touch synthetic controls");
            }
        }
        private static void Maximum(ref int maximum, int value)
        {
            int old;
            do { old = maximum; if (old >= value) return; }
            while (Interlocked.CompareExchange(ref maximum,value,old) != old);
        }
        public static void Ac7(PumpContext pump)
        {
            // An active AC and a queued switching job must share a gate.
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                var switchWait = new ManualResetEventSlim(); var switchEntered = new ManualResetEventSlim();
                int active = 0, maximum = 0, switchingEntered = 0;
                CancellationToken acToken = CancellationToken.None;
                h._beforeSwitchingWait = delegate(CancellationToken token) { switchWait.Set(); };
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                {
                    acToken = token; int count = Interlocked.Increment(ref active); Maximum(ref maximum,count); entered.Set();
                    try { Wait(release,"AC A7 first release"); return AcCompute(v,i,shunt,aligned,maxOrder); }
                    finally { Interlocked.Decrement(ref active); }
                };
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                {
                    Interlocked.Increment(ref switchingEntered); int count = Interlocked.Increment(ref active); Maximum(ref maximum,count);
                    switchEntered.Set();
                    try { return Compute(v,i,shunt,aligned,on,off,frequency); }
                    finally { Interlocked.Decrement(ref active); }
                };
                Task ac = null, sw = null; bool queued = false;
                try
                {
                    ac = h.AnalyzeAcAsync(); Wait(entered,"AC A7 AC worker did not start");
                    sw = h.AnalyzeSwitchingAsync(); Wait(switchWait,"AC A7 switching job did not wait");
                    // A bounded synthetic observation window gives a wrongly
                    // separate gate an opportunity to enter before release;
                    // it is not a production latency guarantee.
                    bool enteredEarly = switchEntered.Wait(TimeSpan.FromMilliseconds(200));
                    queued = !enteredEarly && switchingEntered == 0 && active == 1 && !acToken.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(ac,sw);
                Check(queued && maximum == 1 && switchingEntered == 1 && active == 0, "A7 AC and switching workers never overlap in one window");
                Check(h._metrics != null && Has(h.SwitchingResultText.Text,"CONDITIONAL"), "A7 both independent current results may publish after serialized work");
                Check(h._analysisJob == null && h._switchingJob == null, "A7 both job identities clean up");
            }
            // Canceling AC while switching waits must not retire switching.
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                var switchingWait = new ManualResetEventSlim(); CancellationToken switchToken = CancellationToken.None;
                h._beforeSwitchingWait = delegate(CancellationToken token) { switchToken = token; switchingWait.Set(); };
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { entered.Set(); Wait(release,"AC A7 cancel release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                Task ac = null, sw = null; bool switchingStillCurrent = false; string canceled = null;
                try
                {
                    ac = h.AnalyzeAcAsync(); Wait(entered,"AC A7 cancel worker did not start");
                    sw = h.AnalyzeSwitchingAsync(); Wait(switchingWait,"AC A7 second switching job did not wait");
                    h.OnCancelAnalysis(null,null); canceled = h.StatusText.Text;
                    switchingStillCurrent = h._switchingJob != null && !switchToken.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(ac,sw);
                Check(switchingStillCurrent && Has(h.SwitchingResultText.Text,"CONDITIONAL"), "A7 canceling AC does not cancel queued switching");
                Check(h._metrics == null && h.StatusText.Text == canceled && Has(canceled,"canceled"), "A7 late canceled AC cannot overwrite its status");
            }
            // Starting AC deliberately retires a previous switching job, as
            // the original ClearResult behavior already did.
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                var acWait = new ManualResetEventSlim(); CancellationToken swToken = CancellationToken.None;
                h._beforeAcWait = delegate(CancellationToken token) { acWait.Set(); };
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                { swToken = token; entered.Set(); Wait(release,"AC A7 old switching release"); return Compute(v,i,shunt,aligned,on,off,frequency); };
                Task sw = null, ac = null; bool retired = false;
                try
                {
                    sw = h.AnalyzeSwitchingAsync(); Wait(entered,"AC A7 old switching did not start");
                    ac = h.AnalyzeAcAsync(); Wait(acWait,"AC A7 AC did not wait"); retired = swToken.IsCancellationRequested;
                }
                finally { release.Set(); }
                pump.Finish(sw,ac);
                Check(retired && Has(h.SwitchingResultText.Text,"No current"), "A7 starting AC retires the prior switching result/job");
                Check(h._metrics != null && Has(h.StatusText.Text,"CONDITIONAL"), "A7 newest AC result publishes after retired switching worker settles");
            }
            // Cancel an AC waiter while an intentionally uncooperative
            // switching worker still holds the shared gate. The waiter must
            // settle without waiting for the holder's eventual release.
            {
                var h = ReadyAc(); var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                var acWait = new ManualResetEventSlim(); CancellationToken acToken = CancellationToken.None;
                h._beforeAcWait = delegate(CancellationToken token) { acToken = token; acWait.Set(); };
                h._switchingWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double frequency, CancellationToken token)
                {
                    entered.Set();
                    if (!release.Wait(TimeSpan.FromSeconds(45))) throw new TimeoutException("AC A7 canceled waiter holder release");
                    return Compute(v,i,shunt,aligned,on,off,frequency);
                };
                Task sw = null, ac = null; bool settledBeforeRelease = false, signaled = false;
                try
                {
                    sw = h.AnalyzeSwitchingAsync(); Wait(entered,"AC A7 waiter holder did not start");
                    ac = h.AnalyzeAcAsync(); Wait(acWait,"AC A7 waiter did not reach gate");
                    h.OnCancelAnalysis(null,null); signaled = acToken.IsCancellationRequested;
                    try { pump.Finish(ac); settledBeforeRelease = true; }
                    catch (TimeoutException) { }
                }
                finally { release.Set(); }
                pump.Finish(sw,ac);
                Check(signaled && settledBeforeRelease, "A7 canceled AC gate waiter settles while the old holder is still running");
                Check(h._metrics == null && Has(h.StatusText.Text,"canceled") && Has(h.SwitchingResultText.Text,"No current"),
                    "A7 canceled waiter and retired holder never publish stale output");
            }
            // The gate is per window, not a process-wide RAM or concurrency
            // budget: independent windows may run work concurrently.
            {
                var first = ReadyAc(); var second = ReadyAc();
                var both = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                int active = 0, maximum = 0;
                AcWorkerOverride work = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                {
                    int count = Interlocked.Increment(ref active); Maximum(ref maximum,count);
                    if (count == 2) both.Set();
                    try { Wait(release,"AC A7 independent windows release"); return AcCompute(v,i,shunt,aligned,maxOrder); }
                    finally { Interlocked.Decrement(ref active); }
                };
                first._acWorkerOverride = work; second._acWorkerOverride = work;
                Task one = null, two = null; bool overlapped = false;
                try
                {
                    one = first.AnalyzeAcAsync(); two = second.AnalyzeAcAsync();
                    overlapped = both.Wait(TimeSpan.FromSeconds(5));
                }
                finally { release.Set(); }
                pump.Finish(one,two);
                Check(overlapped && maximum == 2 && first._metrics != null && second._metrics != null,
                    "A7 separate window instances can run concurrently; the gate is not global");
            }
            // A drawing error in the current AC continuation must not cancel
            // a separately queued switching result.
            {
                var h = ReadyAc(); h.drawThrows = true;
                var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim(); var swWait = new ManualResetEventSlim();
                CancellationToken swToken = CancellationToken.None;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                { entered.Set(); Wait(release,"AC A7 render release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                h._beforeSwitchingWait = delegate(CancellationToken token) { swToken = token; swWait.Set(); };
                Task ac = null, sw = null;
                try { ac = h.AnalyzeAcAsync(); Wait(entered,"AC A7 render AC did not start"); sw = h.AnalyzeSwitchingAsync(); Wait(swWait,"AC A7 render switching did not wait"); }
                finally { release.Set(); }
                pump.Finish(ac,sw);
                Check(!swToken.IsCancellationRequested && Has(h.SwitchingResultText.Text,"CONDITIONAL"), "A7 AC presentation failure does not retire switching");
                Check(h._metrics == null && Has(h.StatusText.Text,"INVALID"), "A7 AC presentation failure clears only AC result");
            }
        }
        public static void Ac8(PumpContext pump)
        {
            {
                var h = ReadyAc(); var firstEntered = new ManualResetEventSlim(); var firstRelease = new ManualResetEventSlim();
                var secondEntered = new ManualResetEventSlim(); var secondRelease = new ManualResetEventSlim(); int number = 0;
                h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                {
                    if (Interlocked.Increment(ref number) == 1)
                    { firstEntered.Set(); Wait(firstRelease,"AC A8 first release"); throw new InvalidOperationException("OLD AC ERROR"); }
                    secondEntered.Set(); Wait(secondRelease,"AC A8 second release"); return AcCompute(v,i,shunt,aligned,maxOrder);
                };
                Task old = null, newer = null;
                try
                {
                    old = h.AnalyzeAcAsync(); Wait(firstEntered,"AC A8 old worker did not start");
                    h.ShuntBox.Text = "2"; newer = h.AnalyzeAcAsync();
                    firstRelease.Set(); Wait(secondEntered,"AC A8 new worker did not start"); pump.WaitForCount(1);
                    secondRelease.Set(); pump.WaitForCount(2);
                    Check(pump.RunOne(true), "A8 newer AC callback dispatched first");
                    Check(h._metrics != null && Near(h._metrics.ActiveW,0.25), "A8 newer AC result has its own shunt snapshot");
                    Check(pump.RunOne(false), "A8 stale AC error dispatched second");
                    Check(h._metrics != null && Near(h._metrics.ActiveW,0.25) && !Has(h.StatusText.Text,"OLD AC ERROR"),
                        "A8 stale AC error cannot overwrite a newer result");
                }
                finally { firstRelease.Set(); secondRelease.Set(); }
                pump.Finish(old,newer);
                Check(h._analysisJob == null, "A8 both AC jobs settle without a retained identity");
            }
            int successes = 0, errors = 0, canceled = 0;
            for (int n = 0; n < 48; n++)
            {
                var h = ReadyAc();
                if (n % 3 == 0)
                {
                    Task task = h.AnalyzeAcAsync(); pump.Finish(task);
                    if (h._metrics != null && Near(h._metrics.ActiveW,0.5) && h._analysisJob == null) successes++;
                }
                else if (n % 3 == 1)
                {
                    h.ShuntBox.Text = "bad"; Task task = h.AnalyzeAcAsync(); pump.Finish(task);
                    if (h._metrics == null && Has(h.StatusText.Text,"INVALID") && h._analysisJob == null) errors++;
                }
                else
                {
                    var entered = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
                    h._acWorkerOverride = delegate(CaptureData v, CaptureData i, string shunt, bool aligned, int maxOrder, CancellationToken token)
                    { entered.Set(); Wait(release,"AC A8 stress release"); return AcCompute(v,i,shunt,aligned,maxOrder); };
                    Task task = null;
                    try { task = h.AnalyzeAcAsync(); Wait(entered,"AC A8 stress worker did not start"); h.OnCancelAnalysis(null,null); }
                    finally { release.Set(); }
                    pump.Finish(task);
                    if (h._metrics == null && Has(h.StatusText.Text,"canceled") && h._analysisJob == null) canceled++;
                }
            }
            Check(successes == 16, "A8 repeated successful AC runs settle");
            Check(errors == 16, "A8 repeated current AC errors settle");
            Check(canceled == 16, "A8 repeated uncooperative AC cancellations never publish");
        }
    }
    internal static int RunAcAsync(int group, string scratch, out int failures)
    {
        passed = failed = 0;
        SynchronizationContext previous = SynchronizationContext.Current;
        using (var pump = new PumpContext())
        {
            FakeUiThread.Owner = Thread.CurrentThread.ManagedThreadId; FakeUiThread.Enforce = true;
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                switch (group)
                {
                    case 3: Harness.Ac3(pump); break;
                    case 4: Harness.Ac4(pump); break;
                    case 5: Harness.Ac5(pump); break;
                    case 6: Harness.Ac6(pump,scratch); break;
                    case 7: Harness.Ac7(pump); break;
                    case 8: Harness.Ac8(pump); break;
                    default: throw new ArgumentOutOfRangeException("group");
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); FakeUiThread.Enforce = false; }
        }
        failures = failed; return passed;
    }
}
