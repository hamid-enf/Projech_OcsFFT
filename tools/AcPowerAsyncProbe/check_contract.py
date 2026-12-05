#!/usr/bin/env python3
"""Heuristic AC background/cancellation guards, not WPF or timing proof."""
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


extract = load(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "ac_async_extract").extract_method


def read_sources():
    paths = {
        "power": "OcsFFT_Solution/src/OcsFFT.Core/Power/PowerAnalysis.cs",
        "guard": "OcsFFT_Solution/src/OcsFFT.Core/Power/PowerCaptureGuard.cs",
        "shunt": "OcsFFT_Solution/src/OcsFFT.Core/Power/PowerProfiler.cs",
        "ui": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs",
        "xaml": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml",
        "selftest": "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AcPowerCancellationTests.cs",
        "registry": "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs",
        "runner": "tools/AcPowerAsyncProbe/Program.cs",
        "coretests": "tools/AcPowerAsyncProbe/CoreCases.cs",
        "windowtests": "tools/AcPowerAsyncProbe/WindowCases.cs",
        "dispatcher": "tools/SwitchingAsyncProbe/WindowCases.cs",
        "fixture": "tools/PowerCaptureProbe/WindowChecks.generated.cs",
        "instrumented": "tools/AcPowerAsyncProbe/InstrumentedPower.generated.cs",
        "project": "tools/AcPowerAsyncProbe/AcPowerAsyncProbe.csproj",
    }
    source = {key: (ROOT / path).read_text(encoding="utf-8-sig") for key, path in paths.items()}
    source["fixture_expected"] = load(ROOT / "tools/PowerCaptureProbe/check_window_fixture.py", "ac_window_gen").generated_source()
    source["instrumented_expected"] = load(HERE / "generate_instrumented.py", "ac_instrumented_gen").generated_source()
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
        power, guard, shunt, ui = source["power"], source["guard"], source["shunt"], source["ui"]
        old_ac = extract(power, "public static PowerMetrics Analyze(")
        old_guard = extract(guard, "public static PowerMetrics AnalyzeAssumingAligned(")
        old_shunt = extract(shunt, "public static double[] FromShunt(")
        need(all("CancellationToken.None" in body for body in (old_ac, old_guard, old_shunt)),
             "the three old APIs must retain non-canceling forwarding")
        ac = extract(power, """public static PowerMetrics Analyze(double[] volts, double[] amps,
            double sampleRateHz, int maxOrder, CancellationToken cancellationToken)""")
        need(ordered(ac, "cancellationToken.ThrowIfCancellationRequested()", "if (volts == null", "bool hasNonZeroVoltage",
                     "if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()",
                     "double vsq = 0.0", "if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()",
                     "cancellationToken.ThrowIfCancellationRequested();", "SpectrumResult vs = SpectrumAnalyzer.Analyze", "cancellationToken.ThrowIfCancellationRequested()",
                     "SpectrumResult @is = SpectrumAnalyzer.Analyze", "cancellationToken.ThrowIfCancellationRequested()",
                     "ValidateSpectrumForPower(vs, cancellationToken)", "ValidateSpectrumForPower(@is, cancellationToken)",
                     "if ((order & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()",
                     "ValidateFiniteMetrics(metrics, cancellationToken)", "cancellationToken.ThrowIfCancellationRequested()", "return metrics;"),
             "AC must poll during input/accumulation/rows and around both noninterruptible spectra before publication")
        spectrum = extract(power, "private static void ValidateSpectrumForPower(")
        need(spectrum.count("if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()") == 2
             and ordered(spectrum, "cancellationToken.ThrowIfCancellationRequested()", "spectrum.Re.Length",
                         "if ((k & 4095) == 0)", "spectrum.Amplitudes.Length", "if ((k & 4095) == 0)"),
             "both spectrum validation scans must observe cancellation")
        metrics = extract(power, "private static void ValidateFiniteMetrics(")
        need(ordered(metrics, "cancellationToken.ThrowIfCancellationRequested()", "foreach (PowerHarmonicRow row",
                     "if ((checkedRows++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()"),
             "metric-row validation must observe cancellation")
        conversion = extract(shunt, "public static double[] FromShunt(double[] volts, double shuntOhms, CancellationToken cancellationToken)")
        need(ordered(conversion, "cancellationToken.ThrowIfCancellationRequested()", "if (volts == null", "new double[volts.Length]",
                     "if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested()",
                     "amps[i] = value;", "cancellationToken.ThrowIfCancellationRequested()", "return amps;"),
             "shunt conversion needs entry, periodic and pre-publication checkpoints")
        pair = extract(guard, """public static PowerMetrics AnalyzeAssumingAligned(CaptureData voltage, CaptureData current,
            string shuntText, bool alignmentAssumed, int maxOrder, CancellationToken cancellationToken)""")
        need(ordered(pair, "cancellationToken.ThrowIfCancellationRequested()", "if (!alignmentAssumed)", "ValidateCapture(voltage, cancellationToken);",
                     "cancellationToken.ThrowIfCancellationRequested()", "ValidateCapture(current, cancellationToken);", "cancellationToken.ThrowIfCancellationRequested()",
                     "ParseOptionalPositive(shuntText", "PowerProfiler.FromShunt(current.Samples, shunt, cancellationToken)",
                     "cancellationToken.ThrowIfCancellationRequested()", "PowerAnalysis.Analyze(voltage.Samples, amps, voltage.SampleRateHz, maxOrder, cancellationToken)"),
             "file boundary must check between ledger validations and pass the same token to shunt/AC")

        need("private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)" in ui,
             "one shared per-window power semaphore must exist")
        wrapper = extract(ui, "private async void OnAnalyze(")
        need("await AnalyzeAcAsync();" in wrapper, "AC button handler must await the operation")
        analyze = extract(ui, "private async Task AnalyzeAcAsync(")
        need(ordered(analyze, "if (_switchingClosed) return;", "ClearResult();", "CaptureData voltage = _voltageCapture, current = _currentCapture;",
                     "double thdLimit = ThdLimit();", "int limitIndex = LimitCombo.SelectedIndex;", "string shuntText = ShuntBox.Text;",
                     "bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;", "_analysisJob = job;",
                     "CancellationToken cancellationToken = job.Token;", "await Task.Run(delegate"),
             "AC input/limit values and job identity must be captured before scheduling")
        _, sep, after = analyze.partition("await Task.Run(delegate")
        worker, ending, continuation = after.partition("}, cancellationToken);")
        need(bool(sep and ending) and ordered(worker, "_powerWorkGate.Wait(cancellationToken);", "try",
                     "cancellationToken.ThrowIfCancellationRequested();", "PowerCaptureGuard.AnalyzeAssumingAligned(voltage, current,",
                     "shuntText, alignmentAssumed, MaxOrder, cancellationToken)", "finally { _powerWorkGate.Release(); }"),
             "AC worker must wait cancellably, use captured arguments and release the shared gate")
        need(not any(t in worker for t in ("ShuntBox", "ThdLimitBox", "LimitCombo", "AssumeAlignedCheck", "_voltageCapture", "_currentCapture", "StatusText")),
             "AC worker must not access controls or live capture fields")
        switch = extract(ui, "private async Task AnalyzeSwitchingAsync(")
        need("_powerWorkGate.Wait(cancellationToken);" in switch and "_powerWorkGate.Release();" in switch,
             "switching and AC must share the same per-window gate")
        need("ConfigureAwait(false)" not in analyze and ordered(continuation,
             "if (_switchingClosed || !object.ReferenceEquals(_analysisJob, job)) return;",
             "RenderMetrics(result, limitIndex, thdLimit);", "_metrics = result;", "CONDITIONAL", "not verified"),
             "success must resume on UI context, reject stale identity and render captured limits")
        errors = analyze[analyze.find("catch (Exception ex)"):]
        need(ordered(errors, "if (_switchingClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;",
                     "ClearAnalysisResult();", 'SetStatus("INVALID', "finally",
                     "if (object.ReferenceEquals(_analysisJob, job)) _analysisJob = null;", "job.Dispose();"),
             "stale failures must be suppressed and each source disposed by its continuation")
        cancel = extract(ui, "private void OnCancelAnalysis(")
        need(ordered(cancel, "if (_analysisJob == null) return;", "ClearAnalysisResult();", 'SetStatus("AC analysis canceled')
             and "ClearResult();" not in cancel and "ClearSwitchingResult();" not in cancel,
             "AC Cancel must retire AC without canceling a separate switching job")
        retired = extract(ui, "private void RetireAnalysisJob(")
        need(ordered(retired, "CancellationTokenSource retired = _analysisJob;", "_analysisJob = null;", "retired.Cancel();")
             and "Dispose(" not in retired, "AC retirement must invalidate then signal, not dispose running work")
        close = extract(ui, "private void OnPowerAnalyzerClosed(")
        need(ordered(close, "_switchingClosed = true;", "RetireAnalysisJob();", "RetireSwitchingJob();"),
             "window close must retire both types of work")
        clear = extract(ui, "private void ClearResult(")
        need(ordered(clear, "ClearSwitchingResult();", "ClearAnalysisResult();"), "shared setting/load changes must retire both results")
        clear_ac = extract(ui, "private void ClearAnalysisResult(")
        need(ordered(clear_ac, "RetireAnalysisJob();", "_metrics = null;", "PhasorCanvas.Children.Clear();", "HarmonicsList.Items.Clear();")
             and "RetireSwitchingJob" not in clear_ac, "AC-only clearing must retire AC and clear its presentation")
        changed = extract(ui, "private void OnAnalysisInputChanged(")
        need("ClearResult();" in changed, "shared settings must retire both results")
        for signature, argument in (("private async void OnLoadVoltage(", "true"), ("private async void OnLoadCurrent(", "false")):
            need("await LoadCaptureAsync(" + argument + ");" in extract(ui, signature), "load event must await its operation: " + signature)
        load_capture = extract(ui, "private async Task LoadCaptureAsync(")
        need(ordered(load_capture, "ClearResult();", "Window owner = Window.GetWindow(this);",
                     "bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);"),
             "load must retire old work before opening an owned modal file dialog")
        render = extract(ui, "private void RenderMetrics(")
        fill = extract(ui, "private void FillHarmonics(")
        need("FillHarmonics(m, limitIndex, thdLimit);" in render and "LimitCombo.SelectedIndex" not in fill and "ThdLimit()" not in fill,
             "presentation must use captured comparison settings")
        elements = list(ET.fromstring(source["xaml"]).iter())
        need(any(e.get("Click") == "OnAnalyze" for e in elements) and any(e.get("Click") == "OnCancelAnalysis" for e in elements),
             "XAML must wire AC Analyze and Cancel")

        need(source["fixture"] == source["fixture_expected"], "fake-window extraction must be current")
        need(source["instrumented"] == source["instrumented_expected"], "instrumented AC extraction must be current")
        for token in ("AcWorkerOverride probe = _acWorkerOverride", "_beforeAcWait", "Synthetic control accessed"):
            need(token in source["fixture"], "synthetic fake context seam missing: " + token)
        for token in ("ProbeHooks.Shunt(i)", "ProbeHooks.Finite(i)", "ProbeHooks.Accumulate(i)", "ProbeHooks.AfterVoltageSpectrum()",
                      "ProbeHooks.SpectrumAmplitude(k)", "ProbeHooks.MetricRow(checkedRows)", "ProbeHooks.BeforePublish()"):
            need(token in source["instrumented"], "instrumented checkpoint seam missing: " + token)
        for token in ("CoreApi(out errors)", "Checkpoints(out errors)", "PowerWindowChecks.RunAcAsync(group, scratch, out errors)",
                      "int[] minima = { 0, 13, 24, 10, 7, 9, 15, 12, 8 }", "seen != 0x1FE", "total < 98", "self.Failed != 0", "self.Passed < 132", "AC-A1..A8 PASS"):
            need(token in source["runner"], "focused runner gate missing: " + token)
        for token in ("new double[16384]", "last == 4096", "OnAfterVoltageValidation", "OnAfterVoltageSpectrum", "OnBeforePublish"):
            need(token in source["coretests"], "deterministic Core cancellation pin missing: " + token)
        for token in ("FakeUiThread.Enforce = true", "SynchronizationContext.SetSynchronizationContext(pump)", "pump.RunOne(true)",
                      "maximum == 1", "overlapped && maximum == 2", "settledBeforeRelease", "alive && disposed", "n < 48"):
            need(token in source["windowtests"], "fake UI cancellation/race pin missing: " + token)
        need("SynchronizationContext" in source["dispatcher"] and "Synthetic UI operation did not settle" in source["dispatcher"],
             "fake UI dispatcher must be compiled")
        need("AcPowerCancellationTests.Run" in source["registry"] and "pre-canceled file-pair boundary" in source["selftest"],
             "Core cancellation self-test pins must be registered")
        for token in ("../PowerCaptureProbe/GuardChecks.cs", "../PowerCaptureProbe/WindowChecks.generated.cs", "../SwitchingAsyncProbe/WindowCases.cs"):
            need(token in source["project"], "focused project dependency missing: " + token)
    except Exception as ex:
        problems.append("AC background contract extraction failed: %r" % ex)
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems: print("[FAIL] " + problem)
        return 1
    print("AC background static contract PASS (structural checks only).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
