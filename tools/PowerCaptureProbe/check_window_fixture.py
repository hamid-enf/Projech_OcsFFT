#!/usr/bin/env python3
"""Generate/verify Power window test methods with fake controls and dialogs.

The extracted handlers and limit formatting are production code, but the
controls, dialog and phasor are fakes; this is not a WPF or hardware test.
"""
import importlib.util
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
SIGNATURES = (
    "private async void OnLoadVoltage(", "private async void OnLoadCurrent(",
    "private async Task LoadCaptureAsync(", "private static CaptureData ReadPowerCapture(",
    "private void OnCancelLoad(", "private void RetireLoadJob(", "private async void OnAnalyze(",
    "private async Task AnalyzeAcAsync(", "private void OnCancelAnalysis(",
    "private void RetireAnalysisJob(", "private void OnAnalysisInputChanged(", "private async void OnSwitchingAnalyze(",
    "private async Task AnalyzeSwitchingAsync(", "private async void OnAutoSwitchingAnalyze(",
    "private async Task AnalyzeAutoSwitchingAsync(", "private void OnCancelSwitching(",
    "private void OnPowerAnalyzerClosed(", "private void RetireSwitchingJob(",
    "private static int ParseSampleIndex(", "private static int ParseSampleOffset(",
    "private static double ParseFiniteThreshold(", "private static string FormatSwitchingValue(",
    "private void OnSwitchingInputChanged(", "private void ClearSwitchingResult(",
    "private void ClearResult(", "private void ClearAnalysisResult(",
    "private void RenderMetrics(", "private void FillHarmonics(",
    "private double ThdLimit(", "private static string FormatValue(",
    "private void SetStatus(", "private sealed class HarmonicRow",
)


def generated_source():
    helper = ROOT / "tools/CaptureGapProbe/check_scope_stub.py"
    spec = importlib.util.spec_from_file_location("power_window_extractor", str(helper))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    window = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs").read_text(encoding="utf-8-sig")
    methods = "\n".join(mod.extract_method(window, signature) for signature in SIGNATURES)
    # Test-only controlled worker seams live ONLY in this extracted fixture.
    # The production semaphore still surrounds each injected callback.
    def inject(signature, wait_anchor, wait_hook, core_anchor, core_hook):
        nonlocal methods
        body = mod.extract_method(methods, signature)
        if body.count(wait_anchor) != 1 or body.count(core_anchor) != 1:
            raise ValueError("worker injection point changed: " + signature)
        mutated = body.replace(wait_anchor, wait_hook + wait_anchor, 1)
        mutated = mutated.replace(core_anchor, core_hook + core_anchor, 1)
        if methods.count(body) != 1:
            raise ValueError("worker method extraction ambiguous: " + signature)
        methods = methods.replace(body, mutated, 1)
    inject("private async Task AnalyzeSwitchingAsync(",
           "                    _powerWorkGate.Wait(cancellationToken);",
           """                    Action<CancellationToken> beforeWait = _beforeSwitchingWait;
                    if (beforeWait != null) beforeWait(cancellationToken);
""",
           """                        cancellationToken.ThrowIfCancellationRequested();
                        return SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(""",
           """                        SwitchingWorkerOverride probe = _switchingWorkerOverride;
                        if (probe != null) return probe(voltage, current, shuntText, alignmentAssumed,
                            on, off, frequency, cancellationToken);
""")
    inject("private async Task AnalyzeAutoSwitchingAsync(",
           "                    _powerWorkGate.Wait(token);",
           """                    Action<CancellationToken> beforeAutoWait = _beforeAutoWait;
                    if (beforeAutoWait != null) beforeAutoWait(token);
""",
           """                        token.ThrowIfCancellationRequested();
                        return SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(""",
           """                        AutoSwitchingWorkerOverride autoProbe = _autoSwitchingWorkerOverride;
                        if (autoProbe != null) return autoProbe(voltage, current, shuntText, alignmentAssumed,
                            onSearch, offSearch, vThreshold, iThreshold, currentOffset, frequency, token);
""")
    inject("private async Task AnalyzeAcAsync(",
           "                    _powerWorkGate.Wait(cancellationToken);",
           """                    Action<CancellationToken> beforeWait = _beforeAcWait;
                    if (beforeWait != null) beforeWait(cancellationToken);
""",
           """                        cancellationToken.ThrowIfCancellationRequested();
                        return PowerCaptureGuard.AnalyzeAssumingAligned(voltage, current,""",
           """                        AcWorkerOverride probe = _acWorkerOverride;
                        if (probe != null) return probe(voltage, current, shuntText, alignmentAssumed,
                            MaxOrder, cancellationToken);
""")
    inject("private async Task LoadCaptureAsync(",
           "                    _powerWorkGate.Wait(token);",
           """                    Action<CancellationToken> beforeLoadWait = _beforeLoadWait;
                    if (beforeLoadWait != null) beforeLoadWait(token);
""",
           """                        token.ThrowIfCancellationRequested();
                        return ReadPowerCapture(path, token);""",
           """                        LoadWorkerOverride loadProbe = _loadWorkerOverride;
                        if (loadProbe != null) return loadProbe(path, token);
""")
    template = (HERE / "WindowCases.template").read_text(encoding="utf-8")
    if template.count("%METHODS%") != 1:
        raise ValueError("expected one methods placeholder")
    return "// Generated by check_window_fixture.py; do not edit.\n" + template.replace("%METHODS%", methods)


def main():
    output = HERE / "WindowChecks.generated.cs"
    source = generated_source()
    if sys.argv[1:] == ["--verify"]:
        if output.read_text(encoding="utf-8") != source:
            print("Power fake-window fixture is out of date.")
            return 1
        print("Power fake-window fixture matches production handlers and template.")
        return 0
    if sys.argv[1:]:
        print("Usage: python check_window_fixture.py [--verify]", file=sys.stderr)
        return 2
    output.write_text(source, encoding="utf-8", newline="\n")
    print("Regenerated", output)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
