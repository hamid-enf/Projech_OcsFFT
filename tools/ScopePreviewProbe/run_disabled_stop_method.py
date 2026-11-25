#!/usr/bin/env python3
"""Execute the real OnRunStop handler with fake arbitration and run state.

Tests the ordering of STOP vs a held-down START, not WPF/board teardown.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        parser.add_argument('--' + name, type=Path, required=True)
    args = parser.parse_args()
    source = SOURCE.read_text(encoding='utf-8-sig')
    method = 'private void OnRunStop(object sender, RoutedEventArgs e)' + source.split(
        'private void OnRunStop(object sender, RoutedEventArgs e)', 1)[1].split(
        'private static void SingleStep(string stage)', 1)[0].split('        // R153', 1)[0]
    single_method = 'private void OnSingleCore(object sender, RoutedEventArgs e)' + source.split(
        'private void OnSingleCore(object sender, RoutedEventArgs e)', 1)[1].split(
        'private void RestartAfterTeardown(bool single)', 1)[0].split('        /// <summary>R282l:', 1)[0]
    program = r'''
using System;
public class RoutedEventArgs : EventArgs {}
public class FakeText { public string Text; }
public class FakeCombo { public int SelectedIndex; }
public static class WorkbenchInstruments { public const string Oscilloscope = "scope"; }
public class FakeWorkbench
{
    public string Reason;
    public string DisabledReason(string id) { return Reason; }
}
public static class Workbench { public static FakeWorkbench Current = new FakeWorkbench(); }
public class Pane
{
    private bool _running, _autoPausedByMaxPerf, _singleRollingPending, _idleZeroChannelRun;
    private int _logPreviewGeneration;
    public FakeText ConfigHint = new FakeText();
    public FakeCombo ModeCombo = new FakeCombo();
    public int Stops, RollingStarts, TriggerStarts, Retires, RestartRequests;
    public bool Running { get { return _running; } set { _running = value; } }
    public void Click() { OnRunStop(this, new RoutedEventArgs()); }
    public void Single() { OnSingleCore(this, new RoutedEventArgs()); }
    private static void SingleStep(string message) {}
    private int CountEnabledChannels() { return 1; }
    private void Stop(string reason) { Stops++; _running = false; ConfigHint.Text = reason; }
    private void RetireLazyScan() { Retires++; }
    private void StartRolling() { RollingStarts++; }
    private void StartTriggered(bool single) { TriggerStarts++; }
    private void RestartAfterTeardown(bool single) { RestartRequests++; }
    /* METHOD */
    /* SINGLE METHOD */
}
class Program
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }
    public static void Main()
    {
        Workbench.Current.Reason = "LA max performance";
        var heldRunning = new Pane { Running = true };
        heldRunning.Click();
        Check(heldRunning.Stops == 1 && !heldRunning.Running && heldRunning.RollingStarts == 0
            && heldRunning.TriggerStarts == 0, "held-down scope still stops; never starts");
        var heldIdle = new Pane();
        heldIdle.Click();
        Check(heldIdle.Stops == 0 && heldIdle.RollingStarts == 0 && heldIdle.TriggerStarts == 0
            && heldIdle.ConfigHint.Text.Contains("LA max performance"), "held-down idle scope refuses a new run");
        Workbench.Current.Reason = null;
        var freeRunning = new Pane { Running = true };
        freeRunning.Click();
        Check(freeRunning.Stops == 1 && !freeRunning.Running, "free running scope still stops");
        var rolling = new Pane();
        rolling.Click();
        Check(rolling.RollingStarts == 1 && rolling.Retires == 1, "free idle scope starts rolling");
        var triggered = new Pane();
        triggered.ModeCombo.SelectedIndex = 2;
        triggered.Click();
        Check(triggered.TriggerStarts == 1 && triggered.Retires == 1, "free idle scope starts triggered");
        Workbench.Current.Reason = "LA max performance";
        var idleSingle = new Pane();
        idleSingle.Single();
        Check(idleSingle.RollingStarts == 0 && idleSingle.Retires == 0
            && idleSingle.ConfigHint.Text.Contains("LA max performance"),
            "held-down rolling Single cannot arm or retire a file scan");
        var triggerSingle = new Pane();
        triggerSingle.ModeCombo.SelectedIndex = 2;
        triggerSingle.Single();
        Check(triggerSingle.RestartRequests == 0 && triggerSingle.Retires == 0,
            "held-down triggered Single cannot queue a start");
        var runningSingle = new Pane { Running = true };
        runningSingle.ModeCombo.SelectedIndex = 2;
        runningSingle.Single();
        Check(runningSingle.Stops == 1 && runningSingle.RestartRequests == 0
            && runningSingle.ConfigHint.Text.Contains("LA max performance"),
            "held-down triggered Single may stop, but may not re-arm");
        var rollingSingle = new Pane { Running = true };
        rollingSingle.Single();
        Check(rollingSingle.Stops == 1 && rollingSingle.RollingStarts == 0,
            "held-down rolling Single is still a Stop");
        Workbench.Current.Reason = null;
        var freeSingle = new Pane();
        freeSingle.ModeCombo.SelectedIndex = 2;
        freeSingle.Single();
        Check(freeSingle.RestartRequests == 1, "free triggered Single still queues its capture");
    }
}
'''.replace('/* METHOD */', method).replace('/* SINGLE METHOD */', single_method)
    with tempfile.TemporaryDirectory(prefix='scope-disabled-stop-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = args.runtime_dir.resolve()
        subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(args.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
