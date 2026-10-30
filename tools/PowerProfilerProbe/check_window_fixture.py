#!/usr/bin/env python3
"""Generate/verify production profiler handlers in synthetic controls (not WPF)."""
import importlib.util
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
SIGNATURES = (
    "private async void OnLoad(", "private async Task LoadProfileCaptureAsync(",
    "private static CaptureData ReadProfilerCapture(", "private async void OnAnalyze(",
    "private async Task AnalyzeProfileAsync(", "private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(",
    "private void OnCancelWork(", "private void RetireLoadJob(", "private void RetireAnalysisJob(",
    "private void OnProfilerClosed(", "private void OnProfileInputsChanged(", "private void ClearResult(",
    "private void OnBattery(", "private void OnBatteryInputChanged(",
    "private void OnToleranceChanged(", "private void OnSetBaseline(",
    "private void OnCompare(", "private void RenderProfile(",
    "private bool TryParseBands(", "private static bool TryParseAmps(",
    "private static bool TryParseNumber(", "private static bool HasNonZeroMantissa(",
    "private static bool TryParseEngineering(",
    "private static string FormatValue(", "private static string FormatPercent(",
    "private void SetStatus(", "private sealed class StateRow",
)


def generated_source():
    spec = importlib.util.spec_from_file_location(
        "profiler_window_extractor", ROOT / "tools/CaptureGapProbe/check_scope_stub.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/PowerProfilerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    methods = "\n".join(module.extract_method(source, signature) for signature in SIGNATURES)
    # Hooks exist only in this generated fake-window fixture. Product gate,
    # cancellation, context and identity logic remain the extracted bodies.
    def inject(signature, wait_hook, worker_anchor, worker_hook):
        nonlocal methods
        body = module.extract_method(methods, signature)
        wait_anchor = "                    _profilerWorkGate.Wait(token);"
        if body.count(wait_anchor) != 1 or body.count(worker_anchor) != 1:
            raise ValueError("profiler worker injection anchor changed: " + signature)
        changed = body.replace(wait_anchor, wait_hook + wait_anchor, 1)
        changed = changed.replace(worker_anchor, worker_hook + worker_anchor, 1)
        if methods.count(body) != 1: raise ValueError("ambiguous profiler handler: " + signature)
        methods = methods.replace(body, changed, 1)
    inject("private async Task LoadProfileCaptureAsync(",
           """                    Action<CancellationToken> before = _beforeLoadWait;
                    if (before != null) before(token);
""",
           "                        return ReadProfilerCapture(path, token);",
           """                        LoadOverride probe = _loadOverride;
                        if (probe != null) return probe(path, token);
""")
    inject("private async Task AnalyzeProfileAsync(",
           """                    Action<CancellationToken> before = _beforeAnalysisWait;
                    if (before != null) before(token);
""",
           "                        return ComputeProfilerResult(capture, bands, volts, shuntText, token);",
           """                        AnalysisOverride probe = _analysisOverride;
                        if (probe != null) return probe(capture, bands, volts, shuntText, token);
""")
    # Test-only probes placed immediately around the real Core calls let the
    # runner cancel at the call boundary and verify token propagation.
    def surround(signature, call, before, after):
        nonlocal methods
        body = module.extract_method(methods, signature)
        if body.count(call) != 1 or methods.count(body) != 1:
            raise ValueError("profiler Core-call seam changed: " + signature)
        changed = body.replace(call, before + call + after, 1)
        methods = methods.replace(body, changed, 1)
    surround("private static CaptureData ReadProfilerCapture(",
             "            CaptureData capture = CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token);\n",
             "            if (_beforeReadCore != null) _beforeReadCore(token);\n",
             "            if (_afterReadCore != null) _afterReadCore(token);\n")
    surround("private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(",
             "            double[] amps = shunt == 0.0 ? capture.Samples : PowerProfiler.FromShunt(capture.Samples, shunt, token);\n",
             "            if (_beforeShuntCore != null) _beforeShuntCore(token);\n",
             "            if (_afterShuntCore != null) _afterShuntCore(token);\n")
    surround("private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(",
             "            PowerProfile result = PowerProfiler.Analyze(amps, capture.SampleRateHz, bands, volts, token);\n",
             "            if (_beforeProfileCore != null) _beforeProfileCore(token);\n",
             "            if (_afterProfileCore != null) _afterProfileCore(token);\n")
    surround("private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(",
             "            PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(amps, ChartPointBudget, token);\n",
             "            if (_beforeTraceCore != null) _beforeTraceCore(token);\n",
             "            if (_afterTraceCore != null) _afterTraceCore(token);\n")
    template = (HERE / "WindowCases.template").read_text(encoding="utf-8")
    if template.count("%METHODS%") != 1:
        raise ValueError("expected exactly one methods placeholder")
    return "// Generated by check_window_fixture.py; do not edit.\n" + template.replace("%METHODS%", methods)


def main():
    output = HERE / "WindowChecks.generated.cs"
    source = generated_source()
    if sys.argv[1:] == ["--verify"]:
        if not output.is_file() or output.read_text(encoding="utf-8") != source:
            print("Profiler fake-window fixture is out of date.")
            return 1
        print("Profiler fake-window fixture matches production handlers and template.")
        return 0
    if sys.argv[1:]:
        print("Usage: python check_window_fixture.py [--verify]", file=sys.stderr)
        return 2
    output.write_text(source, encoding="utf-8", newline="\n")
    print("Regenerated", output)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
