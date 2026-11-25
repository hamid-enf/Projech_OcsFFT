#!/usr/bin/env python3
"""In-memory mutation sensitivity of AC structural guards, not runtime tests."""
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
    ac = """public static PowerMetrics Analyze(double[] volts, double[] amps,
            double sampleRateHz, int maxOrder, CancellationToken cancellationToken)"""
    pair = """public static PowerMetrics AnalyzeAssumingAligned(CaptureData voltage, CaptureData current,
            string shuntText, bool alignmentAssumed, int maxOrder, CancellationToken cancellationToken)"""
    shunt = "public static double[] FromShunt(double[] volts, double shuntOhms, CancellationToken cancellationToken)"
    analyze = "private async Task AnalyzeAcAsync("
    switch = "private async Task AnalyzeSwitchingAsync("
    retired = "private void RetireAnalysisJob("
    cases = [
        ("old AC API", "power", "CancellationToken.None", "CancellationToken.Default", "public static PowerMetrics Analyze(", False),
        ("old capture API", "guard", "CancellationToken.None", "CancellationToken.Default", "public static PowerMetrics AnalyzeAssumingAligned(", False),
        ("old shunt API", "shunt", "CancellationToken.None", "CancellationToken.Default", "public static double[] FromShunt(", False),
        ("shunt checkpoints", "shunt", "cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", shunt, True),
        ("shunt periodic", "shunt", "(i & 4095) == 0", "false", shunt, False),
        ("finite and accumulation checkpoints", "power", "if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", ac, True),
        ("before voltage spectrum", "power", "cancellationToken.ThrowIfCancellationRequested();\n            SpectrumResult vs", "SkipCancel();\n            SpectrumResult vs", ac, False),
        ("between spectra", "power", "InterpolationMethod.WindowMatched, true, false, false);\n            cancellationToken.ThrowIfCancellationRequested();\n            SpectrumResult @is", "InterpolationMethod.WindowMatched, true, false, false);\n            SkipCancel();\n            SpectrumResult @is", ac, False),
        ("after current spectrum", "power", "InterpolationMethod.WindowMatched, true, false, false);\n            cancellationToken.ThrowIfCancellationRequested();\n            ValidateSpectrumForPower", "InterpolationMethod.WindowMatched, true, false, false);\n            SkipCancel();\n            ValidateSpectrumForPower", ac, False),
        ("spectrum scan checkpoints", "power", "if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", "private static void ValidateSpectrumForPower(", True),
        ("harmonic checkpoint", "power", "if ((order & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", ac, False),
        ("metric checkpoint", "power", "if ((checkedRows++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()", "SkipCancel()", "private static void ValidateFiniteMetrics(", False),
        ("before result publication", "power", "ValidateFiniteMetrics(metrics, cancellationToken);\n            cancellationToken.ThrowIfCancellationRequested();", "ValidateFiniteMetrics(metrics, cancellationToken);\n            SkipCancel();", ac, False),
        ("after voltage validation", "guard", "ValidateCapture(voltage, cancellationToken);\n            cancellationToken.ThrowIfCancellationRequested();", "ValidateCapture(voltage, cancellationToken);\n            SkipCancel();", pair, False),
        ("after current validation", "guard", "ValidateCapture(current, cancellationToken);\n            cancellationToken.ThrowIfCancellationRequested();", "ValidateCapture(current, cancellationToken);\n            SkipCancel();", pair, False),
        ("capture shunt token", "guard", "PowerProfiler.FromShunt(current.Samples, shunt, cancellationToken)", "PowerProfiler.FromShunt(current.Samples, shunt, CancellationToken.None)", pair, False),
        ("capture AC token", "guard", "voltage.SampleRateHz, maxOrder, cancellationToken)", "voltage.SampleRateHz, maxOrder, CancellationToken.None)", pair, False),
        ("shared gate size", "ui", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)", "private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(2, 2)", None, False),
        ("AC event awaits", "ui", "await AnalyzeAcAsync();", "AnalyzeAcAsync();", "private async void OnAnalyze(", False),
        ("closed before AC controls", "ui", "if (_switchingClosed) return;", "if (false) return;", analyze, False),
        ("capture snapshots", "ui", "CaptureData voltage = _voltageCapture, current = _currentCapture;", "CaptureData voltage = null, current = null;", analyze, False),
        ("THD snapshot", "ui", "double thdLimit = ThdLimit();", "double thdLimit = 0;", analyze, False),
        ("limit snapshot", "ui", "int limitIndex = LimitCombo.SelectedIndex;", "int limitIndex = 0;", analyze, False),
        ("shunt snapshot", "ui", "string shuntText = ShuntBox.Text;", "string shuntText = null;", analyze, False),
        ("alignment snapshot", "ui", "bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;", "bool alignmentAssumed = true;", analyze, False),
        ("AC job identity", "ui", "_analysisJob = job;", "_analysisJob = null;", analyze, False),
        ("thread pool", "ui", "await Task.Run(delegate", "await RunOnUi(delegate", analyze, False),
        ("cancelable gate", "ui", "_powerWorkGate.Wait(cancellationToken);", "_powerWorkGate.Wait();", analyze, False),
        ("AC token reaches worker", "ui", "shuntText, alignmentAssumed, MaxOrder, cancellationToken)", "shuntText, alignmentAssumed, MaxOrder, CancellationToken.None)", analyze, False),
        ("AC worker control affinity", "ui", "_powerWorkGate.Wait(cancellationToken);", "GC.KeepAlive(ShuntBox.Text); _powerWorkGate.Wait(cancellationToken);", analyze, False),
        ("gate release", "ui", "_powerWorkGate.Release();", "SkipRelease();", analyze, False),
        ("switching shares gate", "ui", "_powerWorkGate.Wait(cancellationToken);", "_otherGate.Wait(cancellationToken);", switch, False),
        ("captured UI context", "ui", "}, cancellationToken);", "}, cancellationToken).ConfigureAwait(false);", analyze, False),
        ("success identity", "ui", "if (_switchingClosed || !object.ReferenceEquals(_analysisJob, job)) return;", "if (_switchingClosed) return;", analyze, False),
        ("error identity", "ui", "if (_switchingClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;", "if (_switchingClosed) return;", analyze, False),
        ("snapshot used at render", "ui", "RenderMetrics(result, limitIndex, thdLimit);", "RenderMetrics(result, 0, 0);", analyze, False),
        ("job disposed on continuation", "ui", "job.Dispose();", "SkipDispose();", analyze, False),
        ("retire identity", "ui", "_analysisJob = null;", "_analysisJob = retired;", retired, False),
        ("retire token", "ui", "retired.Cancel();", "SkipCancel();", retired, False),
        ("premature dispose", "ui", "retired.Cancel();", "retired.Cancel(); retired.Dispose();", retired, False),
        ("close retires AC", "ui", "RetireAnalysisJob();", "SkipRetire();", "private void OnPowerAnalyzerClosed(", False),
        ("cancel leaves switching alone", "ui", "ClearAnalysisResult();", "ClearResult();", "private void OnCancelAnalysis(", False),
        ("shared inputs clear AC", "ui", "ClearAnalysisResult();", "SkipAcClear();", "private void ClearResult(", False),
        ("AC clearing retires", "ui", "RetireAnalysisJob();", "SkipRetire();", "private void ClearAnalysisResult(", False),
        ("settings clear", "ui", "ClearResult();", "SkipClear();", "private void OnAnalysisInputChanged(", False),
        ("load clear", "ui", "RetireLoadJob();\n            ClearResult();", "RetireLoadJob();\n            SkipClear();", "private async Task LoadCaptureAsync(", False),
        ("render uses captured settings", "ui", "FillHarmonics(m, limitIndex, thdLimit);", "FillHarmonics(m, 0, 0);", "private void RenderMetrics(", False),
        ("cancel XAML", "xaml", 'Click="OnCancelAnalysis"', 'Click="Missing"', None, False),
        ("fixture consistency", "fixture", "_powerWorkGate.Wait(cancellationToken);", "_powerWorkGate.Wait();", analyze, False),
        ("instrumented consistency", "instrumented", "ProbeHooks.AfterVoltageSpectrum()", "ProbeHooks.Missing()", None, False),
        ("runner minima", "runner", "int[] minima = { 0, 13, 24, 10, 7, 9, 15, 12, 8 }", "int[] minima = { 0, 0, 0, 0, 0, 0, 0, 0, 0 }", None, False),
        ("runner mask", "runner", "seen != 0x1FE", "false", None, False),
        ("runner total", "runner", "total < 98", "false", None, False),
        ("runner self-test", "runner", "self.Failed != 0", "false", None, False),
        ("fake UI affinity", "windowtests", "FakeUiThread.Enforce = true", "FakeUiThread.Enforce = false", "internal static int RunAcAsync(", False),
        ("reversed callback pin", "windowtests", "pump.RunOne(true)", "pump.RunOne(false)", None, False),
        ("per-window concurrency pin", "windowtests", "overlapped && maximum == 2", "false", None, False),
        ("canceled waiter pin", "windowtests", "settledBeforeRelease", "uncheckedWaiter", None, True),
        ("self-test registry", "registry", "AcPowerCancellationTests.Run", "Missing.Run", None, False),
        ("project fake dispatcher", "project", "../SwitchingAsyncProbe/WindowCases.cs", "../Missing.cs", None, False),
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
    print("AC ASYNC STATIC GUARD %s: %d/%d (%d invalid)" % ("PASS" if ok else "FAIL", killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
