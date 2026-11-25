#!/usr/bin/env python3
"""Generate/verify fake controls around actual Scope handlers; not WPF.

--write refreshes the checked-in synthetic fixture. --verify fails if the
fixture no longer corresponds to the source methods and template.
"""
from pathlib import Path
import argparse
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method  # shared balanced C# extractor

METHODS = {
    "%HOLES%": "private static string RecordingHolesSentence(",
    "%FILE_WINDOW%": "private void SetFileMeasurementWindow(double[] view, long retainedStart)",
    "%VALIDATE_FILE_WINDOW%": "private void ValidateFileMathWindow(",
    "%SEARCH_INVALIDATE%": "private void InvalidateSearchForNewWindow()",
    "%FILE_TRACE%": "private void DrawFileWindowTrace(",
    "%TRACE_NOTICES%": "private void UpdateTraceNotices()",
    "%DISPLAY_LOADED%": "private void DisplayLoadedCapture()",
    "%ZOOM_TOGGLE%": "private void OnZoomToggle(",
    "%DRAW_ZOOM%": "private void DrawZoom()",
    "%METER_TAIL_CONTINUOUS%": "private bool MeterTailIsContinuous(",
    "%FIRST_ENABLED%": "private int FirstEnabledChannel()",
    "%DRAW_FILE_ZOOM%": "private void DrawFileZoom(",
    "%PYRAMID_TOGGLE%": "private void OnPyramidZoomPreviewChanged(",
    "%PYRAMID_NOTIFY%": "private void QueuePyramidZoomRefresh()",
    "%PYRAMID_DRAW%": "private bool TryDrawFileZoomPyramid(",
    "%REFUSE_FILE_ZOOM%": "private void RefuseFileZoom(",
    "%REFRESH_FILE_ZOOM%": "private void RefreshFileZoom()",
    "%ENABLE_TOGGLED%": "private void OnEnableToggled(",
    "%SYNC_CHANNEL_VISIBILITY%": "private void SyncChannelVisibility()",
    "%CURSORS_CHANGED%": "private void OnCursorsChanged(",
    "%PLACE_CURSORS%": "private void PlaceCursorsInDefaultPositions()",
    "%APPLY_CURSORS%": "private void ApplyCursors()",
    "%CHART_CURSOR_MOVED%": "private void OnChartCursorMoved(",
    "%AUTO_SET%": "private void OnAutoSet(object sender, RoutedEventArgs e)",
    "%OPEN%": "private void OnOpenCapture(object sender, RoutedEventArgs e)",
    "%RETIRE_SCAN%": "private void RetireLazyScan()",
    "%RETIRE_FILE%": "private void RetireFileViewJobs()",
    "%BEGIN_LIVE%": "private void BeginLiveView()",
    "%START_ENVELOPE%": "private void StartDeepEnvelope(double fs, long count)",
    "%DISPLAY_LAZY%": "private void DisplayLazyCapture()",
    "%FILE_EXPORT_REFUSAL%": "private string FileExportRefusal(long fileCount, long start, int length)",
    "%TRY_SNAPSHOT_DEEP%": "private bool TrySnapshotDeep(",
    "%AUTO_EXPORT_PAIR%": "internal static bool AutoExportPairIsUnverified(",
    "%TRIGGER_EXPORT_PAIR%": "internal static bool TriggeredExportPairNeedsIndexProof(",
    "%ROLLING_EXPORT_PAIR%": "internal static bool RollingExportPairNeedsIndexProof(",
    "%RETAINED_GRID_RATE%": "internal static double RetainedTriggeredGridRate(",
    "%COLLECT_EXPORT%": "private double[][] CollectExportChannels(out string[] names, out double fs,",
    "%DEEP_MEASURE%": "private void OnDeepMeasure(object sender, RoutedEventArgs e)",
    "%GO_SAMPLE%": "private void OnGoSample(object sender, RoutedEventArgs e)",
    "%APPLY_TRIGGER_WINDOW%": "private bool ApplyLazyTriggerWindow(long t, double fs, long count)",
    "%DRAW_REFERENCE%": "private void DrawReference()",
    "%RETIRE_REFERENCE%": "private void RetireReferenceRead()",
    "%OPEN_REFERENCE%": "private void OnReferenceFile(object sender, RoutedEventArgs e)",
    "%CLEAR%": "private void OnClear(object sender, RoutedEventArgs e)",
}


def generate():
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    text = (HERE / "ScopeChecks.template").read_text(encoding="utf-8")
    for marker, signature in METHODS.items():
        if text.count(marker) != 1:
            raise ValueError("expected one template marker: " + marker)
        method = extract_method(source, signature)
        if marker == "%DRAW_FILE_ZOOM%":
            # A one-shot re-entrancy model after real ledger validation and
            # before the actual preview call; product source stays unchanged.
            anchor = "                string pyramidNote;"
            if method.count(anchor) != 1:
                raise ValueError("expected one pyramid attempt boundary")
            method = method.replace(anchor, "                Action beforeAttempt = BeforePyramidAttempt; BeforePyramidAttempt = null;\n"
                "                if (beforeAttempt != null) beforeAttempt();\n" + anchor, 1)
        if marker == "%PYRAMID_DRAW%":
            # One-shot hook just before the real final owner/rate/lease gate;
            # it does not change the product source or its public API.
            anchor = "                if (lease.IsRetired || !object.ReferenceEquals(_loadedCapture, owner)"
            if method.count(anchor) != 1:
                raise ValueError("expected one pyramid publication gate")
            method = method.replace(anchor, "                Action beforePublish = BeforePyramidPublish; BeforePyramidPublish = null;\n"
                "                if (beforePublish != null) beforePublish();\n" + anchor, 1)
        if marker == "%DISPLAY_LAZY%":
            method = method.replace("private void DisplayLazyCapture()", "private void ActualDisplayLazyCapture()", 1)
        if marker == "%OPEN%":
            # Test-only one-shot hook after the real header read models a
            # replacement before the same extracted handler's full load.
            old = "CaptureFile.ReadHeader(dialog.FileName)"
            if method.count(old) != 1:
                raise ValueError("expected one open-header call for the deterministic race hook")
            method = method.replace(old, "ReadHeaderForTest(dialog.FileName)", 1)
        if marker == "%OPEN_REFERENCE%":
            # Test-only barriers: after the real first header, before payload
            # reading, and inside the product's CTS-disposal gate. Never
            # inserted into the product or its public API.
            expected = "CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(refPath);"
            replacement = "CaptureFile.CaptureHeaderInfo header = ReadHeaderForReferenceTest(refPath);\n" \
                "                    if (BeforeReferenceRead != null) BeforeReferenceRead();"
            if method.count(expected) != 1: raise ValueError("reference header hook anchor changed")
            method = method.replace(expected, replacement)
            expected = "                        cts.Dispose();"
            replacement = "                        if (BeforeReferenceDispose != null) BeforeReferenceDispose();\n" + expected
            if method.count(expected) != 1: raise ValueError("reference dispose hook anchor changed")
            method = method.replace(expected, replacement)
        if marker == "%RETIRE_REFERENCE%":
            expected = "            lock (_refReadCtsGate)"
            replacement = "            if (BeforeReferenceCancelLock != null) BeforeReferenceCancelLock();\n" + expected
            if method.count(expected) != 1: raise ValueError("reference cancellation hook anchor changed")
            method = method.replace(expected, replacement)
        if marker in ("%START_ENVELOPE%", "%RETIRE_FILE%"):
            # Test-only hooks let the race test pause *inside* the actual
            # source's lock, without replacing the locking/owner logic.
            old = "_deepEnvCts.Cancel();"
            if method.count(old) != 1:
                raise ValueError("expected one envelope cancellation call")
            method = method.replace(old, "CancelEnvelopeTokenForTest(_deepEnvCts);", 1)
            if marker == "%START_ENVELOPE%":
                old = "cts.Dispose();"
                if method.count(old) != 1:
                    raise ValueError("expected one envelope disposal call")
                method = method.replace(old, "DisposeEnvelopeTokenForTest(cts);", 1)
        text = text.replace(marker, method)
    return "// GENERATED: run generate_scope_checks.py --write; synthetic, NOT WPF.\n" + text


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    if args.write == args.verify:
        parser.error("choose exactly one of --write or --verify")
    output = HERE / "ScopeChecks.generated.cs"
    generated = generate()
    if args.write:
        output.write_text(generated, encoding="utf-8", newline="\n")
        print("Wrote", output.relative_to(ROOT))
        return 0
    if not output.is_file() or output.read_text(encoding="utf-8") != generated:
        print("Scope synthetic fixture is stale; run generate_scope_checks.py --write", file=sys.stderr)
        return 1
    print("Scope synthetic fixture matches source and template")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
