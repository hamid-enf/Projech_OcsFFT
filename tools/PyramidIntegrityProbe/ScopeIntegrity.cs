// Actual Scope handlers extracted into fake controls; the chart and dispatcher are NOT WPF.
using System;
using Enf.OcsFFT.Core.Capture;
using LazyCaptureProbe;

internal static class ScopeIntegrity
{
    private static int _i7, _i8, _failed;
    private static void Check(bool ok, int group, string message)
    {
        Console.WriteLine((ok ? "  [PASS] " : "  [FAIL] ") + "PYR-I" + group + ": " + message);
        if (!ok) _failed++; else if (group == 7) _i7++; else _i8++;
    }
    private static CaptureData Data(bool interrupted = false)
    {
        return new CaptureData { Samples = new[] { 1.0, 2, 3, 4, 5, 6, 7, 8 }, SampleRateHz = 10,
            Gaps = new[] { new CaptureGap(4, 1) }, GapsTotalMissing = 1, Interrupted = interrupted };
    }
    private static double[] NewSamples() { return new[] { 101.0, 102, 103, 104, 105, 106, 107, 108 }; }
    private static FakeScope Scope(CaptureData data)
    {
        var scope = new FakeScope(); scope._loadedCapture = data; scope._deepWindow[0] = data.Samples;
        scope._deepWindowFileSamples = data.Samples; scope._deepWindowFileRate = data.SampleRateHz;
        scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0; scope._activeSampleRate = data.SampleRateHz;
        scope._zoomOn = true; scope._enable[0].IsChecked = true; scope.ScopeZoomChart.SparseBudgetCap = 32;
        return scope;
    }
    private static bool NoBridge(double[] x, double[] y, double cut)
    {
        if (x == null || y == null || x.Length != y.Length) return false;
        bool have = false, broke = false; double previous = 0;
        for (int i = 0; i < x.Length; i++)
        {
            if (double.IsNaN(y[i])) { have = false; broke = true; continue; }
            if (double.IsInfinity(y[i]) || double.IsNaN(x[i]) || double.IsInfinity(x[i])) return false;
            if (have && previous < cut && x[i] >= cut) return false;
            previous = x[i]; have = true;
        }
        return broke;
    }
    internal static void Run(out int i7, out int i8, out int failed)
    {
        _i7 = _i8 = _failed = 0;
        ChangedSeams(); OutsideAndInvalid(); InterruptedAndProvenance(); PublicationRaces(); AttemptRaces();
        i7 = _i7; i8 = _i8; failed = _failed;
    }
    private static void ChangedSeams()
    {
        var data = Data(); var scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            Check(scope.ScopeZoomChart.SparseDraws == 1 && NoBridge(scope.ScopeZoomChart.LastX, scope.ScopeZoomChart.LastY, .4),
                7, "a matching snapshot draws the original declared seam");
            data.Gaps[0] = new CaptureGap(6, 1); scope.Zoom(); CapturePyramidSlot.Lease stale;
            Check(scope.ScopeZoomChart.SparseDraws == 1 && scope.ScopeZoomChart.LastGapSeams.Length == 1
                && scope.ScopeZoomChart.LastGapSeams[0] == 6 && NoBridge(scope.ScopeZoomChart.LastGapX, scope.ScopeZoomChart.LastGapY, .6),
                7, "a moved seam falls back to the current gap-aware view without bridging");
            Check(scope._zoomTraceNote.Contains("seams changed") && !scope._fileZoomPyramid.TryAcquire(data, out stale),
                7, "a stale seam snapshot is retired and the fallback is named");
            scope.Zoom(); scope.Dispatcher.Take()();
            Check(scope.ScopeZoomChart.SparseDraws == 2 && NoBridge(scope.ScopeZoomChart.LastX, scope.ScopeZoomChart.LastY, .6),
                7, "a later build adopts the current seam");
            data.Gaps = new CaptureGap[0]; data.GapsTotalMissing = 0; int lines = scope.ScopeZoomChart.LineDraws;
            scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == 2 && scope.ScopeZoomChart.LineDraws == lines + 1
                && scope.ScopeZoomChart.LastLine[0] == 1 && scope._zoomTraceNote.Contains("seams changed"),
                7, "removing a seam also rejects the old unnecessary break");
        }
        finally { scope.ClosePyramidPreview(); }
    }
    private static void OutsideAndInvalid()
    {
        var data = Data(); var scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            scope.CursorsVerticalCheck.IsChecked = true; scope._cursorTimeA = 0; scope._cursorTimeB = .2;
            data.Gaps[0] = new CaptureGap(6, 1); int draws = scope.ScopeZoomChart.SparseDraws; scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws + 1 && scope._zoomTraceNote.Contains("pyramid preview"),
                7, "a valid changed seam outside this viewport does not discard a matching snapshot");
            data.Gaps = new[] { new CaptureGap(4, 1), new CaptureGap(4, 1) }; data.GapsTotalMissing = 2;
            scope.CursorsVerticalCheck.IsChecked = false; draws = scope.ScopeZoomChart.SparseDraws; scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws + 1 && NoBridge(scope.ScopeZoomChart.LastX, scope.ScopeZoomChart.LastY, .4),
                7, "duplicate current entries for the same seam still match");
            scope.CursorsVerticalCheck.IsChecked = true; scope._cursorTimeA = 0; scope._cursorTimeB = .2;
            data.GapsTotalMissing = 1; draws = scope.ScopeZoomChart.SparseDraws; scope.Zoom(); CapturePyramidSlot.Lease old;
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("disagrees") && !scope._fileZoomPyramid.TryAcquire(data, out old),
                7, "an invalid total is refused even when the bad ledger is outside the viewport");
            data.GapsTotalMissing = 2; data.GapsTruncated = true; scope.Zoom();
            Check(scope.ScopeZoomChart.LastX == null && scope._zoomTraceNote.Contains("truncated"),
                7, "a truncated current ledger cannot use the snapshot");
            data.GapsTruncated = false; data.Recovered = true; scope.Zoom();
            Check(scope.ScopeZoomChart.LastX == null && scope._zoomTraceNote.Contains("checksum-unverified"),
                7, "a recovered current owner cannot use the snapshot");
        }
        finally { scope.ClosePyramidPreview(); }
    }
    private static void InterruptedAndProvenance()
    {
        var data = Data(true); var scope = Scope(data);
        try
        {
            scope.Zoom();
            Check(scope._zoomTraceNote.Contains("Interrupted prefix") && scope.ScopeZoomChart.GapAwareDraws == 1,
                8, "the direct file view names an interrupted prefix too");
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            data.Interrupted = false; scope.Zoom();
            Check(scope._zoomTraceNote.Contains("interrupted prefix"),
                8, "a snapshot's original interruption warning cannot be erased by a later flag change");
        }
        finally { scope.ClosePyramidPreview(); }
        data = Data(); scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            data.Interrupted = true; scope.Zoom();
            Check(scope._zoomTraceNote.Contains("interrupted prefix"),
                8, "a newly marked interruption is not hidden behind old snapshot metadata");
            data.Gaps[0] = new CaptureGap(6, 1); scope.Zoom();
            Check(scope._zoomTraceNote.Contains("Interrupted prefix") && scope._zoomTraceNote.Contains("seams changed"),
                8, "the direct fallback keeps the current interruption warning");
        }
        finally { scope.ClosePyramidPreview(); }
        data = Data(); scope = Scope(data);
        try
        {
            scope.Zoom(); data.Samples = NewSamples(); scope.Zoom();
            Check(scope.ScopeZoomChart.LastLine == null && scope._zoomTraceNote.Contains("source or rate changed"),
                8, "even with the option off a replaced array makes the old measurement window refuse");
            scope.DisplayFull();
            Check(scope.ScopeZoomChart.LastLine != null && scope.ScopeZoomChart.LastLine[0] == 101,
                8, "reselecting the window adopts replacement samples");
            data.SampleRateHz = 20; scope.Zoom();
            Check(scope.ScopeZoomChart.LastLine == null && scope._zoomTraceNote.Contains("source or rate changed"),
                8, "a rate change cannot silently reinterpret an existing file window");
            scope.DisplayFull();
            Check(scope.ScopeZoomChart.LastLine != null && scope.ScopeZoomChart.LastLineFs == 20,
                8, "a reselected window uses the new rate");
            scope.BeginLive();
            Check(scope._deepWindowFileSamples == null && scope._deepWindowFileRate == 0,
                8, "leaving file mode releases the source identity and rate");
        }
        finally { scope.ClosePyramidPreview(); }
    }
    private static void PublicationRaces()
    {
        var data = Data(); var scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()(); int draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidPublish = delegate { data.Samples = NewSamples(); };
            scope.Zoom(); CapturePyramidSlot.Lease old;
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed") && !scope._fileZoomPyramid.TryAcquire(data, out old),
                8, "a source replacement immediately before publication clears rather than falling back to stale data");
            scope.DisplayFull(); scope.Dispatcher.Take()();
            Check(scope.ScopeZoomChart.LastY != null && scope.ScopeZoomChart.LastY[0] == 101,
                8, "reselection and a fresh snapshot recover after that race");
            draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidPublish = delegate { data.SampleRateHz = 20; }; scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a rate replacement at the publication gate is refused");
            scope.DisplayFull(); scope.Dispatcher.Take()(); draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidPublish = delegate { scope._deepWindowFileStart++; }; scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a changed window origin at the publication gate is refused");
        }
        finally { scope.ClosePyramidPreview(); }
    }
    private static void AttemptRaces()
    {
        var data = Data(); var scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()(); int draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidAttempt = delegate {
                scope._deepWindow[0] = new[] { 2.0, 3, 4, 5, 6, 7, 8 }; scope._deepWindowFileStart = 1;
            };
            scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a replaced window after ledger validation cannot receive the earlier selected snapshot");
        }
        finally { scope.ClosePyramidPreview(); }
        data = Data(); scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()(); int draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidAttempt = delegate { data.SampleRateHz = 20; scope._deepWindowFileRate = 20; };
            scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a reselected rate after validation cannot publish points using the earlier rate");
        }
        finally { scope.ClosePyramidPreview(); }
        data = Data(); scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()();
            scope.BeforePyramidAttempt = delegate { data.Samples = NewSamples(); scope._deepWindowFileSamples = data.Samples; };
            scope.Zoom();
            // A broken implementation may have started a worker; wait for it
            // before disposing so the next isolated fake scope can take the pool.
            if ((scope._zoomTraceNote ?? "").Contains("building")) scope.Dispatcher.Take();
            Check(scope.ScopeZoomChart.LastLine == null && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a new source and provenance after validation cannot fall back to the old window");
        }
        finally { scope.ClosePyramidPreview(); }
        data = Data(); scope = Scope(data);
        try
        {
            scope.SetPyramidPreview(true); scope.Dispatcher.Take()(); int draws = scope.ScopeZoomChart.SparseDraws;
            scope.BeforePyramidAttempt = delegate { scope._deepWindowFullRate = false; }; scope.Zoom();
            Check(scope.ScopeZoomChart.SparseDraws == draws && scope.ScopeZoomChart.LastX == null
                && scope._zoomTraceNote.Contains("window changed"),
                8, "a window made sparse after validation cannot receive a full-rate preview");
        }
        finally { scope.ClosePyramidPreview(); }
    }

}
