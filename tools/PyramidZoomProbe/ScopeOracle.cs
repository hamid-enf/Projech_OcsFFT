// Source-extracted Scope and chart methods behind fake controls/series.
// These checks do not execute WPF, real SciChart, Windows or a board.
using System;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using LazyCaptureProbe;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Data.Numerics;

internal static class ScopeOracle
{
    private static int _l7, _l8, _failed;
    private static void Check(bool condition, string tag, string message)
    {
        Console.WriteLine((condition ? "  [PASS] " : "  [FAIL] ") + tag + ": " + message);
        if (!condition) _failed++; else if (tag == "PYR-L7") _l7++; else _l8++;
    }
    private static CaptureData Data(double first, bool interrupted = false)
    {
        return new CaptureData { Samples = new[] { first, 2.0, -10, 4, 5, 20, 7, 8 }, SampleRateHz = 10,
            Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1, Interrupted = interrupted };
    }
    private static FakeScope Scope(CaptureData data)
    {
        var scope = new FakeScope();
        scope._loadedCapture = data; scope._deepWindow[0] = data.Samples;
        scope._deepWindowFileSamples = data.Samples; scope._deepWindowFileRate = data.SampleRateHz;
        scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0;
        scope._activeSampleRate = data.SampleRateHz; scope._zoomOn = true;
        scope._enable[0].IsChecked = true;
        return scope;
    }
    private static bool NoBridge(double[] x, double[] y, double cut)
    {
        if (x == null || y == null || x.Length != y.Length) return false;
        bool have = false, sawBreak = false; double previous = 0;
        for (int i = 0; i < x.Length; i++)
        {
            if (double.IsNaN(y[i])) { have = false; sawBreak = true; continue; }
            if (double.IsInfinity(y[i]) || double.IsNaN(x[i]) || double.IsInfinity(x[i])) return false;
            if (have && previous < cut && x[i] >= cut) return false;
            previous = x[i]; have = true;
        }
        return sawBreak;
    }
    private static CapturePyramidSlot Controlled(Func<CaptureData, long, CancellationToken, CapturePyramidView> build)
    {
        var signature = new[] { typeof(Func<CaptureData, long, CancellationToken, CapturePyramidView>) };
        var ctor = typeof(CapturePyramidSlot).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, signature, null);
        if (ctor == null) throw new InvalidOperationException("Missing synthetic builder constructor.");
        return (CapturePyramidSlot)ctor.Invoke(new object[] { build });
    }
    internal static void Run(out int l7, out int l8, out int failed)
    {
        _l7 = _l8 = _failed = 0;
        PreviewAndChart();
        LatestOwner();
        OldCallbacksAndFallback();
        MultipleScopesAndFailure();
        l7 = _l7; l8 = _l8; failed = _failed;
    }
    private static void PreviewAndChart()
    {
        var data = Data(1, true); var scope = Scope(data);
        scope.ScopeZoomChart.SparseBudgetCap = 32;
        try
        {
            scope.Zoom();
            Check(scope.ScopeZoomChart.GapAwareDraws == 1 && scope.ScopeZoomChart.SparseDraws == 0,
                "PYR-L7", "default-off Zoom stays on its previous gap-aware direct path");
            scope.FakeVdiv = 2; scope.FakePosition = 1;
            scope.SetPyramidPreview(true);
            Check(scope._zoomTraceNote.Contains("building") && scope.ScopeZoomChart.SparseDraws == 0,
                "PYR-L7", "while building, the current direct view remains visible and is named");
            scope.Dispatcher.Take()();
            double[] x = scope.ScopeZoomChart.LastX, y = scope.ScopeZoomChart.LastY;
            Check(scope.ScopeZoomChart.SparseDraws == 1 && x != null && x.Length <= 32,
                "PYR-L7", "completion installs a point-capped optional preview");
            Check(NoBridge(x, y, .4) && double.IsNaN(y[16]) && x[16] == .4 && x[17] == .4,
                "PYR-L7", "the declared seam survives at its retained source coordinate");
            Check(y[0] == 0 && y[4] == .5 && y[8] == -5.5 && y[20] == 9.5,
                "PYR-L7", "the preview uses the current offset and volts-per-division transform");
            Check(scope._zoomTraceNote.Contains("display only") && scope._zoomTraceNote.Contains("interrupted prefix")
                && scope._zoomTraceNote.Contains("only declared gaps"),
                "PYR-L7", "the warning names display-only, interruption and limited gap knowledge");
            Check(object.ReferenceEquals(scope._deepWindow[0], data.Samples) && data.Samples[2] == -10,
                "PYR-L7", "the preview does not replace or mutate the measurement window");

            var chart = new FileSeamRenderProbe.FakeChart();
            FileSeamRenderProbe.FakeChart.Budget(32);
            try
            {
                chart.SetCaptureSparseData(0, x, y);
                var series = chart.Series(0);
                Check(series.X.Length == x.Length && series.Y.Length == y.Length && NoBridge(series.X, series.Y, .4),
                    "PYR-L7", "the source-extracted chart handoff preserves the gap without refolding");
                Check(chart.InGapMode(0) && !chart.HasUniformMirror(0) && chart.Line(0).ResamplingMode == ResamplingMode.None
                    && chart.Line(0).DrawNaNAs == LineDrawMode.Gaps,
                    "PYR-L7", "the extracted chart disables resampling and the uniform mirror");
                chart.SetLineData(0, new[] { 1.0, 2, 3 }, 10, 0, 100);
                Check(!chart.InGapMode(0) && chart.HasUniformMirror(0),
                    "PYR-L7", "returning to an ordinary line restores the chart mode");
            }
            finally { FileSeamRenderProbe.FakeChart.Budget(0); }

            scope.CursorsVerticalCheck.IsChecked = true; scope._cursorTimeA = .2; scope._cursorTimeB = .5;
            scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == 2 && scope.ScopeZoomChart.LastX[0] == 0
                && NoBridge(scope.ScopeZoomChart.LastX, scope.ScopeZoomChart.LastY, .2),
                "PYR-L7", "cursor changes reuse the owner and set a new selected-window time origin");
            scope.CursorsVerticalCheck.IsChecked = false;
            scope._deepWindow[0] = new[] { -10.0, 4, 5, 20, 7, 8 };
            scope._deepWindowFileStart = 2; scope._lastWindowT0 = -2;
            scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == 3 && scope.ScopeZoomChart.LastX[0] == 0
                && scope.ScopeZoomChart.LastY[0] == -5.5 && NoBridge(scope.ScopeZoomChart.LastX, scope.ScopeZoomChart.LastY, .2),
                "PYR-L7", "a Go/trigger window maps its retained-file start, not the full-file start");
            scope.SetPyramidPreview(false); CapturePyramidSlot.Lease disabledLease;
            Check(scope.ScopeZoomChart.GapAwareDraws > 1 && !scope._zoomTraceNote.Contains("pyramid preview")
                && !scope._fileZoomPyramid.TryAcquire(data, out disabledLease),
                "PYR-L7", "disabling the option retires the index and restores the direct view");
        }
        finally { scope.ClosePyramidPreview(); }
    }

    private static void LatestOwner()
    {
        var entered = new ManualResetEvent(false); var release = new ManualResetEvent(false);
        int builds = 0; var oldOwner = Data(1); var newOwner = Data(99); var scope = Scope(oldOwner);
        scope._fileZoomPyramid.Dispose();
        scope._fileZoomPyramid = Controlled(delegate(CaptureData data, long budget, CancellationToken token) {
            if (Interlocked.Increment(ref builds) == 1) { entered.Set(); if (!release.WaitOne(10000)) throw new TimeoutException("old build barrier"); }
            return CapturePyramidView.BuildOwned(data, budget, token);
        });
        try
        {
            scope.SetPyramidPreview(true);
            if (!entered.WaitOne(10000)) throw new TimeoutException("old build did not start");
            scope.Retire();
            scope._loadedCapture = newOwner; scope._deepWindow[0] = newOwner.Samples;
            scope._deepWindowFileSamples = newOwner.Samples; scope._deepWindowFileRate = newOwner.SampleRateHz;
            scope._deepWindowFileStart = 0; scope._deepWindowFullRate = true;
            scope.Zoom();
            Check(scope._zoomTraceNote.Contains("retiring") && scope.ScopeZoomChart.SparseDraws == 0
                && scope.ScopeZoomChart.LastLine[0] == 99,
                "PYR-L8", "a replacement owner shows its direct data while the old worker retires");
            release.Set();
            Action oldCompletion = scope.Dispatcher.Take(); oldCompletion();
            Check(scope.ScopeZoomChart.SparseDraws == 0 && scope.ScopeZoomChart.LastLine[0] == 99,
                "PYR-L8", "an old completion can request only a redraw of the current owner");
            scope.Dispatcher.Take()();
            Check(scope.ScopeZoomChart.SparseDraws == 1 && scope.ScopeZoomChart.LastY[0] == 99 && builds == 2,
                "PYR-L8", "the replacement snapshot, not the old one, supplies the preview");
        }
        finally { release.Set(); scope.ClosePyramidPreview(); entered.Dispose(); release.Dispose(); }
    }

    private static void OldCallbacksAndFallback()
    {
        var scope = Scope(Data(1));
        try
        {
            scope.SetPyramidPreview(true); Action queued = scope.Dispatcher.Take();
            scope.Clear(); int oldDraws = scope.ScopeZoomChart.SparseDraws, oldClears = scope.ScopeZoomChart.Clears;
            queued();
            Check(scope._loadedCapture == null && scope.ScopeZoomChart.SparseDraws == oldDraws
                && scope.ScopeZoomChart.Clears == oldClears && scope.ScopeZoomChart.LastX == null && scope._zoomTraceNote == null,
                "PYR-L8", "Clear rejects an already-queued preview completion");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1));
        try
        {
            scope.SetPyramidPreview(true); Action queued = scope.Dispatcher.Take();
            scope.SetPyramidPreview(false); int before = scope.ScopeZoomChart.SparseDraws;
            int directBefore = scope.ScopeZoomChart.GapAwareDraws + scope.ScopeZoomChart.LineDraws; queued();
            Check(scope.ScopeZoomChart.SparseDraws == before
                && scope.ScopeZoomChart.GapAwareDraws + scope.ScopeZoomChart.LineDraws == directBefore
                && !scope._zoomTraceNote.Contains("pyramid preview"),
                "PYR-L8", "switching the option off prevents a queued preview from repainting");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1));
        try
        {
            scope.SetPyramidPreview(true); Action queued = scope.Dispatcher.Take();
            scope.ToggleZoom(); int before = scope.ScopeZoomChart.SparseDraws, clears = scope.ScopeZoomChart.Clears;
            int direct = scope.ScopeZoomChart.GapAwareDraws + scope.ScopeZoomChart.LineDraws; queued();
            Check(!scope._zoomOn && scope.ScopeZoomChart.SparseDraws == before && scope.ScopeZoomChart.Clears == clears
                && scope.ScopeZoomChart.GapAwareDraws + scope.ScopeZoomChart.LineDraws == direct,
                "PYR-L8", "closing Zoom ignores an already-queued completion");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1));
        try
        {
            scope.SetPyramidPreview(true); Action queued = scope.Dispatcher.Take();
            scope.BeginLive(); int before = scope.ScopeZoomChart.SparseDraws, clears = scope.ScopeZoomChart.Clears; queued();
            Check(scope._loadedCapture == null && scope.ScopeZoomChart.SparseDraws == before
                && scope.ScopeZoomChart.Clears == clears && scope.ScopeZoomChart.LastX == null,
                "PYR-L8", "live ownership rejects a queued file preview");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1));
        scope.SetPyramidPreview(true); Action closed = scope.Dispatcher.Take();
        scope.ClosePyramidPreview(); int prior = scope.ScopeZoomChart.SparseDraws;
        int priorDirect = scope.ScopeZoomChart.LineDraws + scope.ScopeZoomChart.GapAwareDraws; closed();
        Check(scope.ScopeZoomChart.SparseDraws == prior
            && scope.ScopeZoomChart.LineDraws + scope.ScopeZoomChart.GapAwareDraws == priorDirect,
            "PYR-L8", "a closed window ignores queued completion");

        scope = Scope(Data(1));
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            scope.SetEnabled(0, false); CapturePyramidSlot.Lease lease;
            Check(scope._zoomTraceNote.Contains("Enable CH1") && !scope._fileZoomPyramid.TryAcquire(scope._loadedCapture, out lease),
                "PYR-L8", "an unavailable Zoom clears its plot and retires the reservation");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = new FakeScope();
        try
        {
            scope._loadedBigPath = "synthetic-lazy"; scope._loadedBigCount = 8;
            scope._loadedCapture = new CaptureData { SampleRateHz = 10, Samples = null,
                Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1 };
            scope._deepWindow[0] = Data(1).Samples; scope._deepWindowFullRate = true;
            scope._deepWindowFileRate = scope._loadedCapture.SampleRateHz;
            scope._deepWindowFileStart = 0; scope._zoomOn = true; scope._enable[0].IsChecked = true;
            scope.SetPyramidPreview(true);
            Check(scope.ScopeZoomChart.GapAwareDraws == 1 && scope.ScopeZoomChart.SparseDraws == 0
                && scope._zoomTraceNote.Contains("fully loaded file"),
                "PYR-L8", "lazy windows keep the existing path without building a whole-file index");
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1)); scope.ScopeZoomChart.SparseBudgetCap = 2;
        try
        {
            scope.SetPyramidPreview(true);
            string detail;
            var other = new CapturePyramidSlot(); var done = new ManualResetEvent(false);
            try
            {
                bool admitted = other.Request(Data(2), delegate { done.Set(); }, out detail) == CapturePyramidSlotState.Building;
                bool directRefused = false; var chart = new FileSeamRenderProbe.FakeChart();
                FileSeamRenderProbe.FakeChart.Budget(2);
                try { chart.SetCaptureTraceData(0, Data(1).Samples, 10, 0, 4096, new[] { 4 }); }
                catch (ArgumentException) { directRefused = true; }
                finally { FileSeamRenderProbe.FakeChart.Budget(0); }
                Check(scope.ScopeZoomChart.SparseDraws == 0 && scope.ScopeZoomChart.GapAwareDraws == 0
                    && scope.ScopeZoomChart.Clears > 0 && scope._zoomTraceNote.Contains("File Zoom unavailable")
                    && admitted && directRefused,
                    "PYR-L8", "an impossible cap cannot build; both fake Scope and extracted chart refuse the direct gap view");
                if (admitted && !done.WaitOne(10000)) throw new TimeoutException("cap admission");
            }
            finally { other.Dispose(); done.Dispose(); }
        }
        finally { scope.ClosePyramidPreview(); }

        scope = Scope(Data(1)); scope.ScopeZoomChart.RejectSparse = true;
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()(); CapturePyramidSlot.Lease failedLease;
            Check(scope.ScopeZoomChart.SparseDraws == 0 && scope.ScopeZoomChart.GapAwareDraws >= 2
                && scope._zoomTraceNote.Contains("fake sparse chart refusal")
                && !scope._fileZoomPyramid.TryAcquire(scope._loadedCapture, out failedLease),
                "PYR-L8", "chart refusal retires the index, keeps the direct view and names the reason");
        }
        finally { scope.ClosePyramidPreview(); }
    }

    private static void MultipleScopesAndFailure()
    {
        var first = Scope(Data(1)); var second = Scope(Data(99));
        try
        {
            first.SetPyramidPreview(true); first.Dispatcher.Take()();
            int corePins = 0;
            SelfTestResult duringPreview = SelfTest.RunAll(delegate(string line) {
                if (line.StartsWith("  [PASS] PYR-L", StringComparison.Ordinal)) corePins++;
            }, "Capture & session");
            CapturePyramidSlot.Lease current;
            bool retained = first._fileZoomPyramid.TryAcquire(first._loadedCapture, out current);
            if (retained) current.Dispose();
            Check(duringPreview.Failed == 0 && corePins == 29 && retained,
                "PYR-L8", "the real Core self-test uses isolated reservations without disturbing an active preview");
            second.SetPyramidPreview(true);
            Check(second.ScopeZoomChart.SparseDraws == 0 && second.ScopeZoomChart.LastLine[0] == 99
                && second._zoomTraceNote.Contains("shared preview budget"),
                "PYR-L8", "a second scope keeps its direct view while the shared reservation is held");
            first.ClosePyramidPreview();
            // Waiting across separate scopes is not an implicit queue. An
            // explicit interaction is required after the other slot releases.
            second.Zoom();
            Check(second._zoomTraceNote.Contains("building"), "PYR-L8", "a later interaction retries admission");
            second.Dispatcher.Take()();
            Check(second.ScopeZoomChart.SparseDraws == 1 && second.ScopeZoomChart.LastY[0] == 99,
                "PYR-L8", "the waiting scope builds its own snapshot after release");
        }
        finally { first.ClosePyramidPreview(); second.ClosePyramidPreview(); }

        var failing = Scope(Data(1)); int attempts = 0;
        failing._fileZoomPyramid.Dispose();
        failing._fileZoomPyramid = Controlled(delegate(CaptureData data, long budget, CancellationToken token) {
            Interlocked.Increment(ref attempts); throw new System.IO.InvalidDataException("synthetic build refusal");
        });
        try
        {
            failing.SetPyramidPreview(true); failing.Dispatcher.Take()();
            failing.Zoom();
            Check(failing.ScopeZoomChart.SparseDraws == 0 && attempts == 1
                && failing._zoomTraceNote.Contains("synthetic build refusal"),
                "PYR-L8", "a failed builder keeps the direct view and does not retry on every redraw");
            var other = Scope(Data(7));
            try
            {
                other.SetPyramidPreview(true); other.Dispatcher.Take()();
                Check(other.ScopeZoomChart.SparseDraws == 1 && other.ScopeZoomChart.LastY[0] == 7,
                    "PYR-L8", "a failed builder releases the shared reservation for another scope");
            }
            finally { other.ClosePyramidPreview(); }
        }
        finally { failing.ClosePyramidPreview(); }
    }
}
