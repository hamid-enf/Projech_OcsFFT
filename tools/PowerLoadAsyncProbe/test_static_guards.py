#!/usr/bin/env python3
"""In-memory mutations of load structural guards; not runtime tests."""
from check_contract import read_sources, check, extract


def mutate(source, key, old, new, method=None):
    data = dict(source)
    text = data[key]
    target = extract(text, method) if method else text
    count = target.count(old)
    if count != 1:
        raise ValueError("missing/ambiguous anchor %s / %r (%d)" % (key, old, count))
    changed = target.replace(old, new, 1)
    data[key] = text.replace(target, changed, 1) if method else changed
    return data


def main():
    source = read_sources()
    errors = check(source)
    if errors:
        print("Baseline contract failed:", errors)
        return 1
    body = "private async Task LoadCaptureAsync("
    read = "private static CaptureData ReadPowerCapture("
    retired = "private void RetireLoadJob("
    cancel = "private void OnCancelLoad("
    close = "private void OnPowerAnalyzerClosed("
    ac = "private async Task AnalyzeAcAsync("
    switching = "private async Task AnalyzeSwitchingAsync("
    bounded = "public static CaptureData LoadBounded(string path, long maxSamples, CancellationToken token)"
    cases = [
        ("gate capacity", "ui", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(2, 2)", None),
        ("V event", "ui", "await LoadCaptureAsync(true);", "LoadCaptureAsync(false);", "private async void OnLoadVoltage("),
        ("I event", "ui", "await LoadCaptureAsync(false);", "LoadCaptureAsync(true);", "private async void OnLoadCurrent("),
        ("closed check", "ui", "if (_switchingClosed) return;", "if (false) return;", body),
        ("retire prior load", "ui", "RetireLoadJob();\n            ClearResult();", "IgnoreRetire();\n            ClearResult();", body),
        ("retire prior analyses", "ui", "RetireLoadJob();\n            ClearResult();", "RetireLoadJob();\n            IgnoreClear();", body),
        ("job identity", "ui", "_loadJob = job;", "_loadJob = null;", body),
        ("modal identity", "ui", "bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);\n                if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;", "bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);\n                if (_switchingClosed) return;", body),
        ("selected path", "ui", "string path = dialog.FileName;", "string path = null;", body),
        ("job token", "ui", "CancellationToken token = job.Token;", "CancellationToken token = CancellationToken.None;", body),
        ("background dispatch", "ui", "await Task.Run(delegate", "await RunOnUi(delegate", body),
        ("cancelable gate", "ui", "_powerWorkGate.Wait(token);", "_powerWorkGate.Wait();", body),
        ("worker token", "ui", "return ReadPowerCapture(path, token);", "return ReadPowerCapture(path, CancellationToken.None);", body),
        ("worker UI access", "ui", "_powerWorkGate.Wait(token);", "var unsafeRead = ShuntBox.Text; _powerWorkGate.Wait(token);", body),
        ("gate release", "ui", "_powerWorkGate.Release();", "IgnoreRelease();", body),
        ("UI continuation", "ui", "}, token);", "}, token).ConfigureAwait(false);", body),
        ("stale success", "ui", "}, token);\n                if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;", "}, token);\n                if (_switchingClosed) return;", body),
        ("acknowledgement", "ui", "AssumeAlignedCheck.IsChecked = false;", "AssumeAlignedCheck.IsChecked = true;", body),
        ("voltage assignment", "ui", "_voltageCapture = capture;", "_voltageCapture = null;", body),
        ("current assignment", "ui", "_currentCapture = capture;", "_currentCapture = null;", body),
        ("conditional warning", "ui", "Capture alignment and units are not verified.", "Capture alignment and units are verified.", body),
        ("cancellation identity", "ui", "if (!_switchingClosed && job != null && object.ReferenceEquals(_loadJob, job))", "if (!_switchingClosed)", body),
        ("error identity", "ui", "if (_switchingClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;", "if (_switchingClosed) return;", body),
        ("owner cleanup", "ui", "if (object.ReferenceEquals(_loadJob, job)) _loadJob = null;", "_loadJob = null;", body),
        ("owner disposal", "ui", "job.Dispose();", "IgnoreDispose();", body),
        ("bounded parsing", "ui", "CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token)", "CaptureFile.Load(path)", read),
        ("checkpoint after read", "ui", "token.ThrowIfCancellationRequested();\n            PowerCaptureGuard.ValidateCapture(capture, token);", "IgnoreCancel();\n            PowerCaptureGuard.ValidateCapture(capture, token);", read),
        ("metadata validation", "ui", "PowerCaptureGuard.ValidateCapture(capture, token);", "IgnoreValidation(capture);", read),
        ("checkpoint after validation", "ui", "PowerCaptureGuard.ValidateCapture(capture, token);\n            token.ThrowIfCancellationRequested();", "PowerCaptureGuard.ValidateCapture(capture, token);\n            IgnoreCancel();", read),
        ("no recovery", "capture", "LoadCore(path, false, maxSamples, null, token)", "LoadCore(path, true, maxSamples, null, token)", bounded),
        ("identity cleared", "ui", "_loadJob = null;", "_loadJob = retired;", retired),
        ("retirement signal", "ui", "retired.Cancel();", "IgnoreCancel();", retired),
        ("premature disposal", "ui", "if (retired != null) retired.Cancel();", "if (retired != null) { retired.Cancel(); retired.Dispose(); }", retired),
        ("cancel action", "ui", "RetireLoadJob();", "IgnoreRetire();", cancel),
        ("close retirement", "ui", "RetireLoadJob();", "IgnoreRetire();", close),
        ("AC blocking", "ui", "if (_loadJob != null)", "if (false)", ac),
        ("SW blocking", "ui", "if (_loadJob != null)", "if (false)", switching),
        ("cancel XAML", "xaml", 'Click="OnCancelLoad"', 'Click="Missing"', None),
        ("fixture consistency", "fixture", "_powerWorkGate.Wait(token);", "_powerWorkGate.Wait();", body),
        ("runner minima", "runner", "int[] minimum = { 12, 12, 8, 16, 12, 18, 10, 30 }", "int[] minimum = { 0, 0, 0, 0, 0, 0, 0, 0 }", None),
        ("runner total", "runner", "total >= 118", "true", None),
        ("runner self-test", "runner", "failures += power.Failed;", "failures += 0;", None),
        ("synthetic UI affinity", "windowtests", "FakeUiThread.Enforce = true", "FakeUiThread.Enforce = false", None),
        ("stale callback ordering", "windowtests", "pump.RunOne(true)", "pump.RunOne(false)", None),
        ("same-window gate pin", "windowtests", "same-window loads serialize", "missing pin", None),
        ("separate windows pin", "windowtests", "separate windows may load concurrently", "missing pin", None),
        ("Core read cancel pin", "coretests", "cooperative cancellation is observed after a synthetic payload read", "missing pin", None),
        ("project fake dispatcher", "project", "../SwitchingAsyncProbe/WindowCases.cs", "../Missing.cs", None),
    ]
    killed = invalid = 0
    for name, key, old, new, method in cases:
        try:
            if check(mutate(source, key, old, new, method)): killed += 1
            else: print("SURVIVED:", name)
        except Exception as ex:
            invalid += 1
            print("INVALID:", name, repr(ex))
    ok = killed == len(cases) and invalid == 0
    print("POWER LOAD STATIC GUARD %s: %d/%d (%d invalid)" % ("PASS" if ok else "FAIL", killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
