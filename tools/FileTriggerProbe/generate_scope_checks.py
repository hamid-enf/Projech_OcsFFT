#!/usr/bin/env python3
"""Generate/verify selected real Scope handlers around synthetic controls (not WPF)."""
from pathlib import Path
import argparse
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method

METHODS = {
    "%HOLES%": "private static string RecordingHolesSentence(",
    "%OPEN%": "private void OnOpenCapture(",
    "%FILE_WINDOW%": "private void SetFileMeasurementWindow(",
    "%FILE_TRACE%": "private void DrawFileWindowTrace(",
    "%TRACE_NOTICES%": "private void UpdateTraceNotices()",
    "%DISPLAY%": "private void DisplayLoadedCapture()",
    "%SEARCH_INVALIDATE%": "private void InvalidateSearchForNewWindow()",
    "%SEARCH_REFUSE%": "private void RefuseTriggerSearch(",
    "%SEARCH_CLEAR%": "private void OnSearchClearMarks(",
    "%SEARCH%": "private void OnSearchMarkAll(",
    "%LAZY_DISPLAY%": "private void DisplayLazyCapture()",
    "%LAZY_NOTE%": "private string LazyScanNote(",
    "%LAZY_STATUS%": "private string alignedStatus(",
    "%RETIRE_JOBS%": "private void RetireFileViewJobs()",
    "%RETIRE_SCAN%": "private void RetireLazyScan()",
    "%START_LAZY%": "private void StartLazyTriggerScan(",
    "%LAZY_PROGRESS%": "private string LazyScanProgressLine(",
    "%APPLY_WINDOW%": "private bool ApplyLazyTriggerWindow(",
    "%GO%": "private void OnGoSample(",
    "%RETIRE_REFERENCE%": "private void RetireReferenceRead()",
    "%OPEN_REFERENCE%": "private void OnReferenceFile(",
    "%DRAW_REFERENCE%": "private void DrawReference()",
    "%CLEAR%": "private void OnClear(object sender, RoutedEventArgs e)",
}


def generate(source=None, allow_absent_refusal=False):
    if source is None:
        source = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
    scope = Path(source).read_text(encoding="utf-8-sig")
    text = (HERE / "ScopeChecks.template").read_text(encoding="utf-8")
    for marker, signature in METHODS.items():
        if text.count(marker) != 1:
            raise ValueError("expected exactly one marker: " + marker)
        if marker == "%SEARCH_REFUSE%" and allow_absent_refusal and signature not in scope:
            method = "// Baseline predates the refusal helper."
        else:
            method = extract_method(scope, signature)
        text = text.replace(marker, method)
    return "// GENERATED: run generate_scope_checks.py --write; synthetic, NOT WPF.\n" + text


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    output = HERE / "ScopeChecks.generated.cs"
    result = generate()
    if args.write:
        output.write_text(result, encoding="utf-8", newline="\n")
        print("Wrote", output.relative_to(ROOT))
    elif not output.is_file() or output.read_text(encoding="utf-8") != result:
        print("Scope fixture is stale; run generate_scope_checks.py --write", file=sys.stderr)
        return 1
    else:
        print("Scope synthetic fixture matches the source and template")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
