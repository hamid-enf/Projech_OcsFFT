// Scope/Zoom portion of the integrated round. Real Core and extracted
// window methods with fake charts/controls: not WPF or hardware.
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using LazyCaptureProbe;

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string label)
    {
        if (ok) passed++; else { failed++; Console.WriteLine("  FAIL " + label); }
    }
    private static MathScopeHarness Scope(int start, int length, int gap)
    {
        var data = new CaptureData { Samples = new double[20], SampleRateHz = 10 };
        for (int i = 0; i < data.Samples.Length; i++) data.Samples[i] = i + 1;
        if (gap >= 0) { data.Gaps = new[] { new CaptureGap(gap, 3) }; data.GapsTotalMissing = 3; }
        var scope = new MathScopeHarness { _loadedCapture = data, _deepWindowFileSamples = data.Samples,
            _deepWindowFileStart = start, _deepWindowFileRate = 10, _activeSampleRate = 10, _deepWindowFullRate = true };
        scope._deepWindow[0] = new double[length];
        Array.Copy(data.Samples, start, scope._deepWindow[0], 0, length);
        return scope;
    }
    private static void MathCases()
    {
        var inside = Scope(4, 8, 8); inside.Draw();
        Check(inside.ScopeChart.Draws == 0 && inside.ScopeChart.Clears > 0 && inside._mathTraceNote.Contains("declared gap"), "interior seam clears and warns");
        string durable = inside.CaptureTraceHint.Text; inside.ConfigHint.Text = "temporary progress"; inside.RefreshNotice();
        Check(inside.CaptureTraceHint.Text == durable && inside.CaptureTraceHint.Text.Contains("MATH unavailable"), "warning survives unrelated status changes");
        foreach (int gap in new[] { 1, 4, 12, 15 })
        {
            var edge = Scope(4, 8, gap); edge.Draw();
            Check(edge.ScopeChart.Draws == 1 && edge.ScopeChart.Last[0] == 10 && edge._mathTraceNote.Contains("unverified"), "outside/edge seam " + gap);
        }
        var bad = Scope(4, 8, -1); bad._loadedCapture.GapsTruncated = true; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("truncated"), "truncated ledger rejected");
        bad = Scope(4, 8, -1); bad._loadedCapture.Recovered = true; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("checksum"), "recovered ledger rejected");
        bad = Scope(4, 8, -1); bad._loadedCapture.Gaps = new[] { new CaptureGap(10, 1), new CaptureGap(5, 1) }; bad._loadedCapture.GapsTotalMissing = 2; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("ordered"), "unsorted ledger rejected");
        bad = Scope(4, 8, 8); bad._loadedCapture.GapsTotalMissing = 4; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("total"), "mismatched ledger total rejected");
        bad = Scope(4, 8, -1); bad._deepWindowFullRate = false; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("window changed"), "non-full-rate file window refused");
        bad = Scope(4, 8, -1); bad._loadedCapture.Samples = new double[20]; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("window changed"), "source replacement before evaluation refused");
        bad = Scope(4, 8, -1); bad._activeSampleRate = 11; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("window changed"), "sample-rate mismatch refused");
        bad = Scope(4, 8, -1); bad.AfterEvaluation = delegate { bad._loadedCapture = new CaptureData { Samples = new double[20], SampleRateHz = 10 }; }; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("window changed"), "owner replacement during evaluation refused");
        bad = Scope(4, 8, -1); bad.AfterEvaluation = delegate { bad._loadedCapture.Gaps = new[] { new CaptureGap(8, 1) }; bad._loadedCapture.GapsTotalMissing = 1; }; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("declared gap"), "new seam after evaluation refused");
        bad = Scope(4, 8, -1); bad._mathFormula = "CH1 / 0"; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("non-finite"), "non-finite math output refused: " + bad._mathTraceNote);
        bad = Scope(4, 8, -1); bad._deepWindow[0][1] = double.NaN; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("finite"), "non-finite file input is not silently held");
        bad = Scope(4, 8, -1); bad._deepWindow[1] = new double[8]; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("one finite"), "unowned extra file channel is refused");
        bad = Scope(4, 8, -1); bad.FakeMathVdiv = double.Epsilon; bad.Draw();
        Check(bad.ScopeChart.Draws == 0 && bad._mathTraceNote.Contains("non-finite"), "non-finite display conversion refused");
        var live = Scope(4, 8, 8); live._running = true; live._triggerMode = true; live.Draw();
        Check(live.ScopeChart.Draws == 1, "existing live triggered path is not treated as file Math");
        var lazy = Scope(4, 8, 8); lazy._loadedCapture.Samples = null; lazy._deepWindowFileSamples = null;
        lazy._loadedBigPath = "synthetic"; lazy._loadedBigCount = 20; lazy.Draw();
        Check(lazy.ScopeChart.Draws == 0 && lazy._mathTraceNote.Contains("declared gap"), "lazy full-rate window observes typed gap");
    }
    private static FakeScope ZoomScope()
    {
        var values = new double[2000000];
        var scope = new FakeScope();
        scope._loadedCapture = new CaptureData { Samples = values, SampleRateHz = 1000 };
        scope._deepWindow[0] = values; scope._deepWindowFileSamples = values;
        scope._deepWindowFileRate = scope._activeSampleRate = 1000;
        scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0;
        scope._zoomOn = true; scope._enable[0].IsChecked = true;
        scope.CursorsVerticalCheck.IsChecked = true; scope._cursorTimeA = 0; scope._cursorTimeB = 1999.999;
        return scope;
    }
    private static void ScratchCases()
    {
        var scope = ZoomScope();
        scope.Zoom();
        Check(scope._zoomScratch != null && scope._zoomScratch.LongLength == 2000000, "direct file Zoom allocates the expected 16 MB scratch payload");
        scope.ToggleZoom();
        Check(scope._zoomScratch == null, "hiding Zoom retires the direct scratch reference");
        scope.ToggleZoom(); scope.Zoom(); scope.Clear();
        Check(scope._zoomScratch == null, "Clear retires the direct scratch reference");
        scope.ClosePyramidPreview();

        scope = ZoomScope(); scope.Zoom(); scope.Retire();
        Check(scope._zoomScratch == null, "file owner/job retirement clears scratch");
        scope.ClosePyramidPreview();

        scope = ZoomScope(); scope.Zoom();
        scope._loadedCapture.GapsTotalMissing = 1; scope.Zoom();
        Check(scope._zoomScratch == null && scope._zoomTraceNote.Contains("unavailable"), "invalid ledger refuses and releases scratch");
        scope.ClosePyramidPreview();

        scope = ZoomScope(); scope.Zoom(); scope.SetPyramidPreview(true);
        scope.Dispatcher.Take()();
        Check(scope.ScopeZoomChart.SparseDraws > 0 && scope._zoomScratch == null, "ready pyramid releases direct fallback scratch");
        scope.ClosePyramidPreview();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static WeakReference[] BuildRetire(int iteration)
    {
        var capture = new CaptureData { Samples = new double[2000000], SampleRateHz = 1000 };
        for (int i = 0; i < capture.Samples.Length; i += 512) capture.Samples[i] = i + iteration;
        var owner = new WeakReference(capture); var samples = new WeakReference(capture.Samples);
        WeakReference view;
        using (var done = new AutoResetEvent(false))
        using (var slot = new CapturePyramidSlot())
        {
            string detail;
            if (slot.Request(capture, delegate { done.Set(); }, out detail) != CapturePyramidSlotState.Building)
                throw new InvalidOperationException("pyramid did not start: " + detail);
            if (!done.WaitOne(15000)) throw new TimeoutException("pyramid worker");
            CapturePyramidSlot.Lease lease;
            if (!slot.TryAcquire(capture, out lease)) throw new InvalidOperationException("missing pyramid lease");
            var holder = typeof(CapturePyramidSlot).GetField("_ready", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(slot);
            object snapshot = holder.GetType().GetField("_view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(holder);
            view = new WeakReference(snapshot);
            using (lease) { if (lease.IsRetired) throw new InvalidOperationException("premature retirement"); }
            slot.Retire();
        }
        return new[] { owner, samples, view };
    }
    internal static bool CollectEventually(WeakReference[] refs)
    {
        // The completion callback can run just before its worker returns.
        // Allow that bounded retirement to finish instead of racing one GC.
        for (int attempt = 0; attempt < 100; attempt++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            if (!refs[0].IsAlive && !refs[1].IsAlive && !refs[2].IsAlive) return true;
            Thread.Sleep(10);
        }
        return false;
    }
    private static void LifecycleCases()
    {
        for (int i = 0; i < 3; i++)
        {
            WeakReference[] refs = BuildRetire(i);
            Check(CollectEventually(refs), "owner, source and pyramid become collectible after retire " + i);
        }
    }
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--benchmark") return ZoomBenchmarks.Run();
        if (args.Length == 2 && args[0] == "--emit-ui-fixtures") return UiFixtures.Emit(args[1]);
        if (args.Length != 0) { Console.Error.WriteLine("Usage: ScopeProbe [--benchmark | --emit-ui-fixtures DIRECTORY]"); return 2; }
        try { MathCases(); ScratchCases(); LifecycleCases(); }
        catch (Exception ex) { failed++; Console.WriteLine("  ERROR " + ex); }
        Console.WriteLine("SCOPE/ZOOM {0} passed / {1} failed; synthetic fake chart, not WPF or peak-RAM acceptance.", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
