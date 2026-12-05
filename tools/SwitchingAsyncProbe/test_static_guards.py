#!/usr/bin/env python3
"""In-memory sensitivity probes for the async structural guard, not runtime tests."""
from check_contract import read_sources, check, extract


def mutate(source, key, old, new, method=None, all_matches=False):
    data = dict(source)
    text = data[key]
    target = extract(text, method) if method else text
    count = target.count(old)
    if count < 1 or (not all_matches and count != 1):
        raise ValueError("missing/ambiguous anchor %s / %r (%d)" % (key, old, count))
    changed = target.replace(old, new) if all_matches else target.replace(old, new, 1)
    data[key] = text.replace(target, changed, 1) if method else changed
    return data


def main():
    source = read_sources()
    errors = check(source)
    if errors:
        print("Baseline contract failed:", errors)
        return 1
    analyze = "private async Task AnalyzeSwitchingAsync("
    retire = "private void RetireSwitchingJob("
    close = "private void OnPowerAnalyzerClosed("
    loop = "private static SwitchingWindowResult IntegrateChecked("
    pair = "internal static SwitchingPairResult AnalyzeChecked("
    capture = """public static SwitchingPairResult AnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText,
            bool alignmentAssumed, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz, CancellationToken cancellationToken)"""
    cases = [
        ("old API forwards none", "core", "CancellationToken.None", "CancellationToken.Default", "public static SwitchingWindowResult IntegrateWindow(", False),
        ("whole capture validation", "core", "PowerCaptureGuard.ValidateAlignedSet(alignmentAssumed, cancellationToken, voltage, current)", "SkipGuard()", capture, False),
        ("after validation checkpoint", "core", "cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", capture, True),
        ("capture token propagation", "core", "voltage.Provenance == null || current.Provenance == null, cancellationToken)", "voltage.Provenance == null || current.Provenance == null, CancellationToken.None)", capture, False),
        ("paired token propagation", "core", "onWindow, shunt, cancellationToken, currentOffsetSamples)", "onWindow, shunt, CancellationToken.None, currentOffsetSamples)", pair, False),
        ("paired checkpoints", "core", "cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", pair, True),
        ("periodic checkpoint", "core", "((i - window.FirstIndex) & 4095) == 0", "false", loop, False),
        ("entry and final checkpoints", "core", "cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", loop, True),
        ("per-window semaphore", "ui", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(2, 2)", None, False),
        ("close event wiring", "ui", "_hostWindow.Closed += OnPowerAnalyzerHostClosed;", "_hostWindow.Closed += Other;", None, False),
        ("handler actually awaits", "ui", "await AnalyzeSwitchingAsync();", "AnalyzeSwitchingAsync();", "private async void OnSwitchingAnalyze(", False),
        ("closed before touching controls", "ui", "if (_switchingClosed) return;", "if (false) return;", analyze, False),
        ("capture references snapshot", "ui", "CaptureData voltage = _voltageCapture, current = _currentCapture;", "CaptureData voltage = null, current = null;", analyze, False),
        ("shunt snapshot", "ui", "string shuntText = ShuntBox.Text;", "string shuntText = null;", analyze, False),
        ("alignment snapshot", "ui", "bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;", "bool alignmentAssumed = true;", analyze, False),
        ("job identity", "ui", "_switchingJob = job;", "_switchingJob = null;", analyze, False),
        ("threadpool scheduling", "ui", "await Task.Run(delegate", "await RunOnUi(delegate", analyze, False),
        ("cancelable wait", "ui", "_powerWorkGate.Wait(cancellationToken);", "_powerWorkGate.Wait();", analyze, False),
        ("worker capture use", "ui", "voltage, current, shuntText, alignmentAssumed, on, off,", "_voltageCapture, current, shuntText, alignmentAssumed, on, off,", analyze, False),
        ("worker control access", "ui", "_powerWorkGate.Wait(cancellationToken);", "var unsafeRead = ShuntBox.Text; _powerWorkGate.Wait(cancellationToken);", analyze, False),
        ("semaphore release", "ui", "_powerWorkGate.Release();", "NoRelease();", analyze, False),
        ("success identity", "ui", "if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;", "if (_switchingClosed) return;", analyze, False),
        ("error identity", "ui", "if (_switchingClosed || (job != null && !object.ReferenceEquals(_switchingJob, job))) return;", "if (_switchingClosed) return;", analyze, False),
        ("context capture", "ui", "}, cancellationToken);", "}, cancellationToken).ConfigureAwait(false);", analyze, False),
        ("continuation cleanup", "ui", "job.Dispose();", "NoDispose();", analyze, False),
        ("retire identity", "ui", "_switchingJob = null;", "_switchingJob = retired;", retire, False),
        ("retire signal", "ui", "retired.Cancel();", "IgnoreCancel();", retire, False),
        ("premature dispose", "ui", "retired.Cancel();", "retired.Cancel(); retired.Dispose();", retire, False),
        ("close retirement", "ui", "RetireSwitchingJob();", "IgnoreRetirement();", close, False),
        ("input retirement", "ui", "ClearSwitchingResult();", "IgnoreClear();", "private void OnSwitchingInputChanged(", False),
        ("load retirement", "ui", "RetireLoadJob();\n            ClearResult();", "RetireLoadJob();\n            IgnoreClear();", "private async Task LoadCaptureAsync(", False),
        ("cancel button", "xaml", 'Click="OnCancelSwitching"', 'Click="Missing"', None, False),
        ("runner minimum", "runner", "int[] minima = { 0, 13, 15, 8, 9, 8, 9, 4, 8 }", "int[] minima = { 0, 0, 0, 0, 0, 0, 0, 0, 0 }", None, False),
        ("runner core dispatch", "runner", "Checkpoints(out errors)", "Missing(out errors)", None, False),
        ("runner missing group gate", "runner", "seen != 0x1FE", "false", None, False),
        ("runner total gate", "runner", "total < 74", "false", None, False),
        ("runner selftest gate", "runner", "self.Failed != 0", "false", None, False),
        ("fake thread affinity", "windowtests", "FakeUiThread.Enforce = true", "FakeUiThread.Enforce = false", "internal static int RunAsync(", False),
        ("fake reversed completion", "windowtests", "pump.RunOne(true)", "pump.RunOne(false)", None, False),
        ("fake serial assertion", "windowtests", "maximum == 1", "maximum >= 1", None, False),
        ("fixture consistency", "fixture", "_powerWorkGate.Wait(cancellationToken);", "_powerWorkGate.Wait();", analyze, False),
        ("instrumented consistency", "instrumented", "ProbeHooks.AfterOn()", "ProbeHooks.Missing()", None, False),
        ("project fixture link", "project", "../PowerCaptureProbe/GuardChecks.cs", "../Missing.cs", None, False),
    ]
    killed = invalid = 0
    for name, key, old, new, method, all_matches in cases:
        try:
            if check(mutate(source, key, old, new, method, all_matches)): killed += 1
            else: print("SURVIVED:", name)
        except Exception as exc:
            invalid += 1
            print("INVALID:", name, repr(exc))
    ok = killed == len(cases) and invalid == 0
    print("SWITCHING ASYNC STATIC GUARD %s: %d/%d (%d invalid)" % ("PASS" if ok else "FAIL", killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
