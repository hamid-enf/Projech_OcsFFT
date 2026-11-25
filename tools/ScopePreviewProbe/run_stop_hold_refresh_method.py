#!/usr/bin/env python3
"""Execute actual stopped-HOLD refresh with fake owner/renderer fields.

Not WPF Dispatcher scheduling, board teardown, chart rendering or STOP timing.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    source = SOURCE.read_text(encoding='utf-8-sig')
    method = 'private void RefreshStoppedHoldView(int stopGeneration, bool stoppedTriggerMode)' + source.split(
        'private void RefreshStoppedHoldView(int stopGeneration, bool stoppedTriggerMode)', 1)[1].split(
        'private void Stop(string reason)', 1)[0]
    program = r'''
using System;
public class FakeText { public string Text; public object Foreground; }
public class FakeCheck { public bool IsChecked = true; }
public static class Brushes { public static readonly object Gray = new object(); }
public class FakeChart { public int Clears; public void ClearPointMarkers(string name) { if (name == "scope.mask-fail") Clears++; } }
public class Pane
{
    private int _triggerGeneration = 3;
    private bool _running, _displayHold, _viewLocked, IsChartRenderMuted, _triggerMode = true;
    private bool _stopHoldRefreshPending = true;
    public bool Pending { get { return _stopHoldRefreshPending; } }
    private object _loadedCapture;
    public int DisplayMode, redraws;
    public FakeText ConfigHint = new FakeText { Text = "Stopped." }, MaskStatusText = new FakeText();
    public FakeCheck MaskCheck = new FakeCheck();
    public FakeChart ScopeChart = new FakeChart();
    private void RedrawFrozenRecord() { redraws++; ConfigHint.Text = "Frozen record redrawn"; }
    public void Refresh(int generation) { RefreshStoppedHoldView(generation, true); }
    public void ChangeHint(string hint) { ConfigHint.Text = hint; }
    public void Resume() { _running = true; }
    public void ChangeMode() { _triggerMode = false; }
    public void StopAgain() { _triggerGeneration++; }
    public void LockView() { _viewLocked = true; }
    /* METHOD */
}
class Program
{
    static void Check(bool b, string what)
    {
        if (!b) throw new Exception("FAIL: " + what);
        Console.WriteLine("PASS: " + what);
    }
    public static void Main()
    {
        var pane = new Pane();
        pane.Refresh(2);
        Check(pane.redraws == 0 && pane.Pending, "older stop cannot retire a newer owner's pending gate");
        pane.ChangeHint("newer user hint"); pane.Refresh(3);
        Check(pane.redraws == 1 && !pane.Pending && pane.ConfigHint.Text == "newer user hint",
            "a newer hint is preserved while the held glass still reconciles");
        var ready = new Pane();
        ready.Refresh(3);
        Check(ready.redraws == 1 && !ready.Pending && ready.ScopeChart.Clears == 1
            && ready.MaskStatusText.Text.Contains("old failure marks cleared")
            && ready.ConfigHint.Text == "Stopped.",
            "matching stopped owner redraws, clears stale mask marks and preserves the stop reason");
        ready.StopAgain(); ready.Refresh(3);
        Check(ready.redraws == 1, "a second stop retires the earlier queued refresh");
        var locked = new Pane(); locked.LockView(); locked.Refresh(3);
        Check(locked.redraws == 0, "an inspected zoom is not overwritten by stop refresh");
        var running = new Pane(); running.Resume(); running.Refresh(3);
        Check(running.redraws == 0, "a new run is not overwritten by old stop refresh");
        var mode = new Pane(); mode.ChangeMode(); mode.Refresh(3);
        Check(mode.redraws == 0, "a changed stopped mode cannot reinterpret the old record");
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-stop-hold-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')] +
                       ['-r:' + str(f) for f in sorted(runtime.glob('*.dll'))] +
                       [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
