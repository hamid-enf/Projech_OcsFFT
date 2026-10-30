using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

internal static partial class PowerWindowChecks
{
    private sealed class AutoPump : SynchronizationContext, IDisposable
    {
        private sealed class Item { public SendOrPostCallback Callback; public object State; }
        private readonly List<Item> _pending = new List<Item>();
        private readonly AutoResetEvent _ready = new AutoResetEvent(false);
        public override void Post(SendOrPostCallback cb, object state)
        { lock (_pending) _pending.Add(new Item { Callback = cb, State = state }); _ready.Set(); }
        public bool One()
        {
            Item item;
            lock (_pending) { if (_pending.Count == 0) return false; item = _pending[0]; _pending.RemoveAt(0); }
            item.Callback(item.State); return true;
        }
        public void Until(Func<bool> done)
        {
            var watch = Stopwatch.StartNew();
            while (!done())
            {
                if (!One()) _ready.WaitOne(50);
                if (watch.ElapsedMilliseconds > 15000) throw new TimeoutException("synthetic UI continuation");
            }
        }
        public void Finish(params Task[] tasks)
        {
            Until(delegate { foreach (Task t in tasks) if (!t.IsCompleted) return false; return true; });
            foreach (Task t in tasks) t.GetAwaiter().GetResult();
        }
        public void Dispose() { _ready.Dispose(); }
    }
    private sealed partial class Harness
    {
        private static Harness ReadyAuto()
        {
            double[] v, i; Program.Signals(out v, out i);
            var h = new Harness(); h._voltageCapture = Program.Capture(v); h._currentCapture = Program.Capture(i);
            h.AssumeAlignedCheck.IsChecked = true;
            h.SwitchOnFirstBox.Text = "12"; h.SwitchOnLastBox.Text = "16";
            h.SwitchOffFirstBox.Text = "2"; h.SwitchOffLastBox.Text = "6";
            h.AutoOnFirstBox.Text = "10"; h.AutoOnLastBox.Text = "17";
            h.AutoOffFirstBox.Text = "0"; h.AutoOffLastBox.Text = "7";
            h.AutoVoltageThresholdBox.Text = "5"; h.AutoCurrentThresholdBox.Text = "1.5";
            h.SwitchFrequencyBox.Text = "100"; h.SwitchDeskewBox.Text = "0";
            return h;
        }
        private static void Wait(ManualResetEventSlim ev, string label)
        { if (!ev.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException(label); }
        private static SwitchingDetectedPair Compute(CaptureData v, CaptureData i, string shunt, bool aligned,
            SwitchingSampleWindow on, SwitchingSampleWindow off, double vt, double it, int offset, double frequency)
        {
            return SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(v, i, shunt, aligned, on, off,
                vt, it, offset, frequency == 0 ? (double?)null : frequency, CancellationToken.None);
        }
        internal static void AutoCases(AutoPump pump)
        {
            var h = ReadyAuto(); Task job = h.AnalyzeAutoSwitchingAsync(); pump.Finish(job);
            Check(Has(h.SwitchingResultText.Text, "CONDITIONAL AUTO") && Has(h.SwitchingResultText.Text, "ON window [12..16]")
                && Has(h.SwitchingResultText.Text, "OFF window [2..6]"), "auto boundaries rendered");
            Check(Has(h.SwitchingResultText.Text, "5.85 J") && Has(h.SwitchingResultText.Text, "5.55 J")
                && Has(h.SwitchingResultText.Text, "1140 W"), "auto energies and estimate rendered");
            Check(Has(h.SwitchingResultText.Text, "not verified") && Has(h.SwitchingResultText.Text, "No interpolation"), "automatic safety disclaimer rendered");
            Check(h.SwitchOnFirstBox.Text == "12" && h.SwitchOnLastBox.Text == "16"
                && h.SwitchOffFirstBox.Text == "2" && h.SwitchOffLastBox.Text == "6", "automatic detection preserves manual selections");
            h.AutoCurrentThresholdBox.Text = "NaN"; pump.Finish(h.AnalyzeAutoSwitchingAsync());
            Check(Has(h.SwitchingResultText.Text, "INVALID") && !Has(h.SwitchingResultText.Text, "CONDITIONAL"), "invalid threshold clears old result");
            h.AutoCurrentThresholdBox.Text = "1.5"; h.SwitchDeskewBox.Text = "1.5";
            pump.Finish(h.AnalyzeAutoSwitchingAsync());
            Check(Has(h.SwitchingResultText.Text, "INVALID") && Has(h.SwitchingResultText.Text, "whole number"), "fractional offset refused");
            h.SwitchDeskewBox.Text = "100"; pump.Finish(h.AnalyzeSwitchingAsync());
            Check(Has(h.SwitchingResultText.Text, "INVALID") && !Has(h.SwitchingResultText.Text, "CONDITIONAL"), "manual out-of-range offset refused");
            double[] v, aligned; Program.Signals(out v, out aligned); var raw = new double[20];
            for (int k = 0; k < 18; k++) raw[k + 2] = aligned[k];
            h._currentCapture = Program.Capture(raw); h.SwitchDeskewBox.Text = "+2";
            pump.Finish(h.AnalyzeSwitchingAsync());
            Check(Has(h.SwitchingResultText.Text, "11.4 J") && Has(h.SwitchingResultText.Text, "offset 2 samples"), "manual path applies displayed offset");

            for (int which = 0; which < 7; which++)
            {
                h = ReadyAuto(); var entered = new ManualResetEventSlim(false); var release = new ManualResetEventSlim(false);
                CancellationToken captured = CancellationToken.None;
                h._autoSwitchingWorkerOverride = delegate(CaptureData cv, CaptureData ci, string shunt, bool alignedFlag,
                    SwitchingSampleWindow on, SwitchingSampleWindow off, double vt, double it, int offset, double freq, CancellationToken token)
                { captured = token; entered.Set(); Wait(release, "auto stale release"); return Compute(cv, ci, shunt, alignedFlag, on, off, vt, it, offset, freq); };
                Task task = h.AnalyzeAutoSwitchingAsync();
                try
                {
                    Wait(entered, "auto stale worker");
                    switch (which)
                    {
                        case 0: h.AutoOnFirstBox.Text = "11"; break;
                        case 1: h.AutoOnLastBox.Text = "18"; break;
                        case 2: h.AutoOffFirstBox.Text = "1"; break;
                        case 3: h.AutoOffLastBox.Text = "8"; break;
                        case 4: h.AutoVoltageThresholdBox.Text = "4"; break;
                        case 5: h.AutoCurrentThresholdBox.Text = "1"; break;
                        default: h.SwitchDeskewBox.Text = "1"; break;
                    }
                    Check(captured.IsCancellationRequested, "new input cancels auto job " + which);
                }
                finally { release.Set(); }
                pump.Finish(task);
                Check(Has(h.SwitchingResultText.Text, "No current") && !Has(h.SwitchingResultText.Text, "CONDITIONAL"),
                    "uncooperative stale success suppressed " + which);
                entered.Dispose(); release.Dispose();
            }
            // An old auto worker ignores cancellation. Manual work must wait
            // for the same gate and only the latest job can publish.
            h = ReadyAuto(); var oldEntered = new ManualResetEventSlim(false); var oldRelease = new ManualResetEventSlim(false);
            h._autoSwitchingWorkerOverride = delegate(CaptureData cv, CaptureData ci, string shunt, bool alignedFlag,
                SwitchingSampleWindow on, SwitchingSampleWindow off, double vt, double it, int offset, double freq, CancellationToken token)
            { oldEntered.Set(); Wait(oldRelease, "auto to manual release"); return Compute(cv, ci, shunt, alignedFlag, on, off, vt, it, offset, freq); };
            Task oldTask = h.AnalyzeAutoSwitchingAsync(); Task manual = null;
            try
            {
                Wait(oldEntered, "auto to manual worker");
                manual = h.AnalyzeSwitchingAsync();
                Check(!manual.IsCompleted, "manual and auto share one work gate");
            }
            finally { oldRelease.Set(); }
            pump.Finish(oldTask, manual);
            Check(Has(h.SwitchingResultText.Text, "CONDITIONAL") && !Has(h.SwitchingResultText.Text, "AUTO")
                && Has(h.SwitchingResultText.Text, "11.4 J"), "manual result wins over retired auto result");
            oldEntered.Dispose(); oldRelease.Dispose();
        }
    }
    internal static int RunAuto(out int failures)
    {
        passed = failed = 0;
        SynchronizationContext previous = SynchronizationContext.Current;
        using (var pump = new AutoPump())
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(pump);
                FakeUiThread.Owner = Thread.CurrentThread.ManagedThreadId; FakeUiThread.Enforce = true;
                Harness.AutoCases(pump);
            }
            finally { FakeUiThread.Enforce = false; SynchronizationContext.SetSynchronizationContext(previous); }
        }
        failures = failed; return passed;
    }
}
