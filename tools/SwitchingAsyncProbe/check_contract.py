#!/usr/bin/env python3
"""Heuristic static guards for switching cancellation and fake-test wiring.

These checks are deliberately narrower than an actual WPF, scheduler or
hardware test. Mutable captures still need to remain stable while a job runs.
"""
import importlib.util
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


extract = load(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "async_contract_extract").extract_method


def read_sources():
    files = {
        "core": "OcsFFT_Solution/src/OcsFFT.Core/Power/SwitchingPowerAnalysis.cs",
        "ui": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs",
        "xaml": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml",
        "selftest": "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SwitchingPowerTests.cs",
        "runner": "tools/SwitchingAsyncProbe/Program.cs",
        "coretests": "tools/SwitchingAsyncProbe/CoreCases.cs",
        "windowtests": "tools/SwitchingAsyncProbe/WindowCases.cs",
        "fixture": "tools/PowerCaptureProbe/WindowChecks.generated.cs",
        "fixturegen": "tools/PowerCaptureProbe/check_window_fixture.py",
        "instrumented": "tools/SwitchingAsyncProbe/InstrumentedCore.generated.cs",
        "instrumentgen": "tools/SwitchingAsyncProbe/generate_instrumented.py",
        "project": "tools/SwitchingAsyncProbe/SwitchingAsyncProbe.csproj",
    }
    source = {key: (ROOT / value).read_text(encoding="utf-8-sig") for key, value in files.items()}
    source["fixture_expected"] = load(ROOT / "tools/PowerCaptureProbe/check_window_fixture.py", "async_fixture_gen").generated_source()
    source["instrumented_expected"] = load(HERE / "generate_instrumented.py", "async_instrumented_gen").generated_source()
    return source


def ordered(body, *parts):
    position = 0
    for part in parts:
        found = body.find(part, position)
        if found < 0:
            return False
        position = found + len(part)
    return True


def check(source):
    problems = []
    def need(ok, reason):
        if not ok: problems.append(reason)
    try:
        core, ui, xaml = source["core"], source["ui"], source["xaml"]
        single = extract(core, "public static SwitchingWindowResult IntegrateWindow(double[] volts, double[] amps,\n            double sampleRateHz, SwitchingSampleWindow window, CancellationToken cancellationToken)")
        old_single = extract(core, "public static SwitchingWindowResult IntegrateWindow(")
        need("CancellationToken.None" in old_single and "return IntegrateWindow(" in old_single, "old single-window API must forward without cancellation")
        need(ordered(single, "cancellationToken.ThrowIfCancellationRequested()", "ValidatePair(", "ValidateWindow(", "IntegrateChecked(") and "window, 0.0, cancellationToken" in single,
             "cancellable single-window API must check and forward token")
        old_pair = extract(core, "public static SwitchingPairResult Analyze(")
        need("CancellationToken.None" in old_pair and "return Analyze(" in old_pair, "old pair API must forward without cancellation")
        captures = extract(core, """public static SwitchingPairResult AnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText,
            bool alignmentAssumed, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz, CancellationToken cancellationToken)""")
        pre, sep, post = captures.partition("PowerCaptureGuard.ValidateAlignedSet(alignmentAssumed, cancellationToken, voltage, current)")
        need(bool(sep) and "cancellationToken.ThrowIfCancellationRequested()" in pre
             and ordered(post, "cancellationToken.ThrowIfCancellationRequested()", "PowerCaptureGuard.ParseOptionalPositive(", "AnalyzeChecked(", "cancellationToken)"),
             "capture token must surround whole-ledger validation and reach integration")
        pair = extract(core, "internal static SwitchingPairResult AnalyzeChecked(")
        need(pair.count("cancellationToken.ThrowIfCancellationRequested()") >= 4
             and ordered(pair, "ValidateWindow(onWindow", "IntegrateChecked(volts, current, sampleRateHz, onWindow, shunt, cancellationToken, currentOffsetSamples)",
                         "IntegrateChecked(volts, current, sampleRateHz, offWindow, shunt, cancellationToken, currentOffsetSamples)", "return new SwitchingPairResult"),
             "pair must propagate cancellation across both windows and before publication")
        loop = extract(core, "private static SwitchingWindowResult IntegrateChecked(")
        need(ordered(loop, "cancellationToken.ThrowIfCancellationRequested()", "for (int i = window.FirstIndex; i <= window.LastIndex; i++)",
                     "if (((i - window.FirstIndex) & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()",
                     "double voltage = volts[i], amps = current[(int)((long)i + currentOffsetSamples)]", "cancellationToken.ThrowIfCancellationRequested()", "return new SwitchingWindowResult"),
             "single window requires entry, periodic and completion cancellation checkpoints")

        need("private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)" in ui,
             "one semaphore must bound actual work per window")
        loaded = extract(ui, "private void OnPowerAnalyzerLoaded(")
        host_close = extract(ui, "private void OnPowerAnalyzerHostClosed(")
        need("_hostWindow.Closed += OnPowerAnalyzerHostClosed;" in loaded
             and "OnPowerAnalyzerClosed(sender, e);" in host_close,
             "the parent Window close must retire the hosted UserControl work")
        wrapper = extract(ui, "private async void OnSwitchingAnalyze(")
        need("await AnalyzeSwitchingAsync();" in wrapper, "event must await the async operation")
        analyze = extract(ui, "private async Task AnalyzeSwitchingAsync(")
        need(ordered(analyze, "if (_switchingClosed) return;", "ClearSwitchingResult();", "CaptureData voltage = _voltageCapture, current = _currentCapture;",
                     "ParseSampleIndex(SwitchOnFirstBox.Text", "ParseOptionalPositive(SwitchFrequencyBox.Text",
                     "string shuntText = ShuntBox.Text;", "bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;",
                     "_switchingJob = job;", "CancellationToken cancellationToken = job.Token;", "await Task.Run(delegate"),
             "UI must capture input values, publish job identity and schedule the worker")
        before, sep, after = analyze.partition("await Task.Run(delegate")
        worker, ending, continuation = after.partition("}, cancellationToken);")
        need(bool(sep and ending) and ordered(worker, "_powerWorkGate.Wait(cancellationToken);", "try", "cancellationToken.ThrowIfCancellationRequested();",
                      "SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(", "voltage, current, shuntText, alignmentAssumed, on, off,",
                      "cancellationToken)", "finally { _powerWorkGate.Release(); }"),
             "cancellable worker must use captured arguments and release its semaphore")
        need(not any(token in worker for token in ("ShuntBox", "AssumeAlignedCheck", "SwitchingResultText", "SwitchOnFirstBox", "_voltageCapture", "_currentCapture")),
             "worker must not access UI controls or current capture fields")
        need("ConfigureAwait(false)" not in analyze and ordered(continuation,
             "if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;", "var text =", "SwitchingResultText.Text = text.ToString();"),
             "completion must resume on captured UI context and reject stale success")
        error = analyze[analyze.find("catch (Exception ex)"):]
        need(ordered(error, "if (_switchingClosed || (job != null && !object.ReferenceEquals(_switchingJob, job))) return;",
                     'SwitchingResultText.Text = "INVALID', "finally", "if (object.ReferenceEquals(_switchingJob, job)) _switchingJob = null;", "job.Dispose();"),
             "stale errors must be suppressed and each source disposed by its own continuation")
        retired = extract(ui, "private void RetireSwitchingJob(")
        need(ordered(retired, "CancellationTokenSource retired = _switchingJob;", "_switchingJob = null;", "retired.Cancel();") and "Dispose(" not in retired,
             "retirement must invalidate identity then cancel without disposing an active source")
        close = extract(ui, "private void OnPowerAnalyzerClosed(")
        need(ordered(close, "_switchingClosed = true;", "RetireSwitchingJob();"), "closing must retire work")
        cancel = extract(ui, "private void OnCancelSwitching(")
        need(ordered(cancel, "if (_switchingJob == null) return;", "ClearSwitchingResult();", '"Canceled'), "cancel action must retire and describe cancellation")
        clear = extract(ui, "private void ClearSwitchingResult(")
        need(ordered(clear, "RetireSwitchingJob();", "SwitchingResultText.Text"), "clearing switching result must retire work")
        changed = extract(ui, "private void OnSwitchingInputChanged(")
        need("ClearSwitchingResult();" in changed and "ClearSwitchingResult();" in extract(ui, "private void ClearResult("),
             "both switching and shared input edits must retire work")
        for handler, argument in (("private async void OnLoadVoltage(", "true"), ("private async void OnLoadCurrent(", "false")):
            need("await LoadCaptureAsync(" + argument + ");" in extract(ui, handler), "load event must await its operation: " + handler)
        load_capture = extract(ui, "private async Task LoadCaptureAsync(")
        need(ordered(load_capture, "ClearResult();", "Window owner = Window.GetWindow(this);",
                     "bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);"),
             "load must retire work before opening an owned modal file dialog")
        elements = list(ET.fromstring(xaml).iter())
        need(any(e.get("Click") == "OnSwitchingAnalyze" for e in elements)
             and any(e.get("Click") == "OnCancelSwitching" for e in elements), "XAML must wire integrate and cancel")

        need(source["fixture"] == source["fixture_expected"], "fake-window extraction must be current")
        need(source["instrumented"] == source["instrumented_expected"], "instrumented Core extraction must be current")
        for token in ("SwitchingWorkerOverride probe = _switchingWorkerOverride", "_beforeSwitchingWait", "Synthetic UI"):
            need(token in source["fixture"] or token in source["windowtests"], "fake-context seam missing: " + token)
        for token in ("ProbeHooks.AtSample(i)", "ProbeHooks.AfterOn()", "ProbeHooks.BeforePairReturn()", "ProbeHooks.OnAfterValidation"):
            need(token in source["instrumented"], "instrumented cancellation seam missing: " + token)
        for token in ("CoreApi(out errors)", "Checkpoints(out errors)", "PowerWindowChecks.RunAsync(group, scratch, out errors)",
                      "int[] minima = { 0, 13, 15, 8, 9, 8, 9, 4, 8 }", "failed != 0", "seen != 0x1FE", "total < 74", "self.Failed != 0", "self.Passed < 127", "SW-A1..A8 PASS"):
            need(token in source["runner"], "focused runner gate missing: " + token)
        for token in ("CancellationToken.None", "pre-canceled single", "lastVisited == 4096", "OnAfterValidation", "OnBeforePairReturn"):
            need(token in source["coretests"], "Core cancellation pin missing: " + token)
        for token in ("pump.WaitForCount(2)", "pump.RunOne(true)", "maximum == 1", "aliveUntilDone && disposedAfterDone", "round < 48"):
            need(token in source["windowtests"], "fake window race pin missing: " + token)
        fake_dispatch = extract(source["windowtests"], "internal static int RunAsync(")
        need("FakeUiThread.Enforce = true" in fake_dispatch and "SynchronizationContext.SetSynchronizationContext(pump)" in fake_dispatch,
             "race groups must use the synthetic dispatcher and enforce control affinity")
        need("SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(null, null" in source["selftest"]
             and "pre-canceled single-window" in source["selftest"], "Core self-test cancellation pins missing")
        need('../PowerCaptureProbe/WindowChecks.generated.cs' in source["project"] and '../PowerCaptureProbe/GuardChecks.cs' in source["project"],
             "focused project must compile the extracted handlers and guard fixtures")
    except Exception as ex:
        problems.append("switching async contract extraction failed: %r" % ex)
    return problems


def main():
    errors = check(read_sources())
    if errors:
        for error in errors: print("[FAIL] " + error)
        return 1
    print("Switching async static contract PASS (structural checks only).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
