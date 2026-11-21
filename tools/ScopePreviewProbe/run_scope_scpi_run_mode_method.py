#!/usr/bin/env python3
"""Exercise real SCPI Run and UI Run handler using a fake scope and mode dial.

No WPF, device, TCP socket or full acquisition task is exercised.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def method(source, begin, end):
    return begin + source.split(begin, 1)[1].split(end, 1)[0]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    source = APP.read_text(encoding='utf-8-sig')
    adapter = method(source, 'public void Run()\n            {', 'public void Stop()')
    ui = method(source, 'private void OnRunStop(object sender, RoutedEventArgs e)',
                '// The LA\'s hold-down is a START gate')
    program = r'''
using System;
public class RoutedEventArgs : EventArgs { }
public class Combo { public int SelectedIndex; }
class OscilloscopeWindow
{
    public bool _running, _autoPausedByMaxPerf, _singleRollingPending, Held;
    public int _logPreviewGeneration;
    public readonly Combo ModeCombo = new Combo();
    public string Started = "";
    public int PreviewRetirements;
    private bool RefuseNewRunWhileHeld() { return Held; }
    private void RetireLazyScan() { PreviewRetirements++; }
    private void StartRolling() { Started = "rolling"; _running = true; }
    private void StartTriggered(bool single) { Started = single ? "single" : "triggered"; _running = true; }
    private void Stop(string reason) { Started = "stopped"; _running = false; }
    /* UI */
    private sealed class ScopeScpiInstrument
    {
        private readonly OscilloscopeWindow _owner;
        public ScopeScpiInstrument(OscilloscopeWindow owner) { _owner = owner; }
        /* ADAPTER */
    }
    public void ScpiRun() { new ScopeScpiInstrument(this).Run(); }
    public void UiRun() { OnRunStop(null, null); }
}
class Program
{
    static void Check(bool value, string name)
    {
        if (!value) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
    static void Main()
    {
        bool sameModes = true, sameOwnership = true;
        foreach (int mode in new[] { 0, 1, 2 })
        {
            var ui = new OscilloscopeWindow(); ui.ModeCombo.SelectedIndex = mode;
            ui.UiRun();
            var remote = new OscilloscopeWindow(); remote.ModeCombo.SelectedIndex = mode;
            remote._singleRollingPending = true;
            remote.ScpiRun();
            Console.WriteLine("MODE " + mode + ": UI=" + ui.Started + " remote=" + remote.Started
                + " preview=" + remote.PreviewRetirements + " pending=" + remote._singleRollingPending);
            sameModes &= remote.Started == ui.Started;
            sameOwnership &= remote.PreviewRetirements == ui.PreviewRetirements && !remote._singleRollingPending;
        }
        Check(sameModes, "SCPI Run follows the selected rolling, triggered and AUTO modes");
        Check(sameOwnership, "SCPI Run retires the prior preview and pending Single intent");
        var already = new OscilloscopeWindow(); already._running = true;
        already.ScpiRun();
        Check(already.Started == "" && already._running,
            "SCPI Run while already running never toggles Stop");
        var held = new OscilloscopeWindow(); held.Held = true;
        held.ScpiRun();
        Check(held.Started == "" && held.PreviewRetirements == 0,
            "hold-down refuses remote start without retiring the preview");
    }
}
'''.replace('/* UI */', ui).replace('/* ADAPTER */', adapter)
    with tempfile.TemporaryDirectory(prefix='scope-scpi-run-mode-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
