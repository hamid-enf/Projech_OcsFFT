#!/usr/bin/env python3
"""Heuristic load/identity guards; not a WPF, filesystem, or scheduler proof."""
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


extract = load(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "load_contract_extract").extract_method


def read_sources():
    files = {
        "ui": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs",
        "xaml": "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml",
        "capture": "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs",
        "fixture": "tools/PowerCaptureProbe/WindowChecks.generated.cs",
        "fixturegen": "tools/PowerCaptureProbe/check_window_fixture.py",
        "runner": "tools/PowerLoadAsyncProbe/Program.cs",
        "coretests": "tools/PowerLoadAsyncProbe/CoreCases.cs",
        "windowtests": "tools/PowerLoadAsyncProbe/WindowCases.cs",
        "project": "tools/PowerLoadAsyncProbe/PowerLoadAsyncProbe.csproj",
    }
    source = {key: (ROOT / value).read_text(encoding="utf-8-sig") for key, value in files.items()}
    source["fixture_expected"] = load(ROOT / "tools/PowerCaptureProbe/check_window_fixture.py", "load_fixture_gen").generated_source()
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
    def need(condition, reason):
        if not condition: problems.append(reason)
    try:
        ui, xaml = source["ui"], source["xaml"]
        need("private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1)" in ui,
             "the semaphore must be one-worker and per window")
        for signature, value in (("private async void OnLoadVoltage(", "true"), ("private async void OnLoadCurrent(", "false")):
            need("await LoadCaptureAsync(" + value + ");" in extract(ui, signature), "each UI event must await the right load")
        body = extract(ui, "private async Task LoadCaptureAsync(")
        pre, sep, remaining = body.partition("await Task.Run(delegate")
        worker, ending, continuation = remaining.partition("}, token);")
        need(bool(sep and ending) and ordered(pre, "if (_switchingClosed) return;", "RetireLoadJob();", "ClearResult();",
                     "job = new CancellationTokenSource();", "_loadJob = job;", "Window owner = Window.GetWindow(this);",
                     "bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);",
                     "if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;", "if (accepted != true)",
                     "string path = dialog.FileName;", "CancellationToken token = job.Token;"),
             "dialog must run on UI after retirement with identity checked even during modal reentrancy")
        need(ordered(worker, "_powerWorkGate.Wait(token);", "try", "token.ThrowIfCancellationRequested();",
                     "return ReadPowerCapture(path, token);", "finally { _powerWorkGate.Release(); }")
             and not any(control in worker for control in ("ShuntBox", "StatusText", "AssumeAlignedCheck", "_voltageCapture", "_currentCapture", "dialog.")),
             "captured path and token must run off UI behind a cancellable shared gate")
        need("ConfigureAwait(false)" not in body and ordered(continuation,
                     "if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;", "ClearResult();",
                     "AssumeAlignedCheck.IsChecked = false;", "_voltageCapture = capture;", "_currentCapture = capture;",
                     "not verified") and continuation.count("not verified") == 2,
             "only current successful result may replace an input and revoke acknowledgement")
        canceled = body[body.find("catch (OperationCanceledException)"):body.find("catch (Exception ex)")]
        need(ordered(canceled, "if (!_switchingClosed && job != null && object.ReferenceEquals(_loadJob, job))",
                     "ClearResult();", "Load canceled"), "stale cancellation must not replace current UI")
        error = body[body.find("catch (Exception ex)"):]
        need(ordered(error, "if (_switchingClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;",
                     "ClearResult();", "Cannot load", "finally", "if (object.ReferenceEquals(_loadJob, job)) _loadJob = null;", "job.Dispose();"),
             "stale failure is suppressed; the owning continuation disposes its source")
        read = extract(ui, "private static CaptureData ReadPowerCapture(")
        need(ordered(read, "token.ThrowIfCancellationRequested();", "CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token)",
                     "token.ThrowIfCancellationRequested();", "PowerCaptureGuard.ValidateCapture(capture, token);", "token.ThrowIfCancellationRequested();", "return capture;"),
             "bounded checksum-verifying load and metadata validation must be surrounded by cancellation checkpoints")
        bounded = extract(source["capture"], "public static CaptureData LoadBounded(string path, long maxSamples, CancellationToken token)")
        need("LoadCore(path, false, maxSamples, null, token)" in bounded, "bounded load must use full non-recovery parser")
        retired = extract(ui, "private void RetireLoadJob(")
        need(ordered(retired, "CancellationTokenSource retired = _loadJob;", "_loadJob = null;", "retired.Cancel();")
             and "Dispose(" not in retired, "retire invalidates then signals without premature disposal")
        cancel = extract(ui, "private void OnCancelLoad(")
        need(ordered(cancel, "if (_switchingClosed || _loadJob == null) return;", "RetireLoadJob();", "ClearResult();", "Load canceled"),
             "cancel action must retire and describe retained input")
        close = extract(ui, "private void OnPowerAnalyzerClosed(")
        need(ordered(close, "_switchingClosed = true;", "RetireLoadJob();", "RetireAnalysisJob();", "RetireSwitchingJob();"),
             "closing retires all three worker types")
        for signature, clear in (("private async Task AnalyzeAcAsync(", "ClearResult();"),
                                 ("private async Task AnalyzeSwitchingAsync(", "ClearSwitchingResult();")):
            analyze = extract(ui, signature)
            need(ordered(analyze, "if (_switchingClosed) return;", "if (_loadJob != null)", "return;", clear),
                 "analysis must not start while a load is current: " + signature)
        need(any(e.get("Click") == "OnCancelLoad" for e in ET.fromstring(xaml).iter()), "XAML must expose Cancel load")
        need(source["fixture"] == source["fixture_expected"], "synthetic window extraction must be current")
        for pin in ("LoadWorkerOverride loadProbe = _loadWorkerOverride", "_beforeLoadWait", "FakeUiThread.Check()"):
            need(pin in source["fixture"], "fake test seam missing: " + pin)
        for pin in ("int[] minimum = { 12, 12, 8, 16, 12, 18, 10, 30 }", "total >= 118", "power.Passed < 132", "failures += power.Failed;", "LOAD-A1..A8 PASS"):
            need(pin in source["runner"], "runner minimum or failure gate missing: " + pin)
        for pin in ("cooperative cancellation is observed after a synthetic payload read", "payload corruption", "a reported gap remains refused"):
            need(pin in source["coretests"], "real Core test pin missing: " + pin)
        for pin in ("FakeUiThread.Enforce = true", "pump.RunOne(true)", "close in modal dialog", "canceled load waiter finishes",
                    "same-window loads serialize", "separate windows may load concurrently", "AC analysis cannot start", "switching cannot start"):
            need(pin in source["windowtests"], "fake UI lifecycle test pin missing: " + pin)
        for pin in ("../PowerCaptureProbe/WindowChecks.generated.cs", "../SwitchingAsyncProbe/WindowCases.cs", "../AcPowerAsyncProbe/WindowCases.cs"):
            need(pin in source["project"], "probe project link missing: " + pin)
    except Exception as ex:
        problems.append("power load contract extraction failed: %r" % ex)
    return problems


def main():
    problems = check(read_sources())
    for problem in problems: print("[FAIL]", problem)
    if problems: return 1
    print("Power load async static contract PASS (structural checks only).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
