#!/usr/bin/env python3
"""Extract chart methods into fake series; this is not WPF or SciChart."""
from pathlib import Path
import argparse
import sys
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method

METHODS = {
    "%APPEND_CAP%": "private static void AppendCapped(",
    "%DISTRIBUTION%": "private static void ApplyStreamDistributionLaw(",
    "%SET_STATIC%": "public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)",
    "%SET_CAPTURE%": "public int SetCaptureTraceData(",
    "%SPARSE_BUDGET%": "public int CaptureSparseBucketBudget(",
    "%SET_SPARSE%": "public void SetCaptureSparseData(",
    "%ARM%": "private void ArmCaptureTraceMode(",
    "%RESTORE%": "private void RestoreCaptureTraceMode(",
    "%SET_PARAMETRIC%": "public void SetParametricData(",
    "%STREAM_BEGIN%": "public void BeginStream(int fifoCapacity, int renderFifoCapacity)",
    "%STREAM_ENSURE%": "private XyDataSeries<double, double> EnsureStreamSeries(",
    "%STREAM_RESTART%": "public void RestartStreamKeepingSeries(",
    "%CLEAR_ONE%": "public void ClearLine(",
    "%CLEAR_ALL%": "public void ClearAll()",
}


def generate():
    text = (HERE / "ChartChecks.template").read_text(encoding="utf-8")
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs").read_text(encoding="utf-8-sig")
    for marker, signature in METHODS.items():
        if text.count(marker) != 1:
            raise ValueError("expected exactly one marker: " + marker)
        text = text.replace(marker, extract_method(source, signature))
    return "// GENERATED from chart source; fake types, NOT WPF or SciChart.\n" + text


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--write", action="store_true")
    group.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    output = HERE / "ChartChecks.generated.cs"
    data = generate()
    if args.write:
        output.write_text(data, encoding="utf-8", newline="\n")
        print("Wrote", output.relative_to(ROOT))
    elif not output.is_file() or output.read_text(encoding="utf-8") != data:
        print("Fake chart fixture is stale", file=sys.stderr)
        return 1
    else:
        print("Fake chart fixture matches chart source and template")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
