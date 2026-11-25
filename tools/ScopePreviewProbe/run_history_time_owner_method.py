#!/usr/bin/env python3
"""Probe capture-owned time origin across replay and stopped redraw.

Executes the App's actual group-centre method and its exact origin formulas
with a simulated current/previous run. Does not execute WPF/chart or hardware.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
GEOMETRY = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/DecimationGeometry.cs'


def statement(source, prefix):
    return prefix + source.split(prefix, 1)[1].split(';', 1)[0] + ';'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + key, type=Path, required=True)
    a = p.parse_args()
    text = APP.read_text(encoding='utf-8-sig')
    helper = 'private double TriggeredGroupCentreSeconds()' + text.split(
        'private double TriggeredGroupCentreSeconds()', 1)[1].split(
        'private void RetireMissingTriggeredChannel(', 1)[0]
    helper = helper.replace('Core.Signals.DecimationGeometry', 'Enf.OcsFFT.Core.Signals.DecimationGeometry')
    display = text.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
    live_assign = 'if (requireRunning) _displayGroupCenterSeconds = TriggeredGroupCentreSeconds();'
    live_assign = live_assign if live_assign in display else ''
    capture = statement(display, 'double rangeStart = -preForRange / _activeSampleRate')
    vertical = statement(text.split('private void RedrawTriggeredVertical()', 1)[1],
                         'double t0 = -pre / _activeSampleRate + XPosSeconds(ch)')
    frozen = statement(text.split('private void RedrawFrozenRecord()', 1)[1],
                       't0 = -preOut / _activeSampleRate')
    program = r'''
using System;
class Pane
{
    private int _decimFactor = 1;
    private double _activeSampleRate = 100;
    private double _displayGroupCenterSeconds;
    private double XPosSeconds(int ch) { return 0; }
    /* HELPER */
    public double CurrentLiveCentre(int factor)
    {
        _decimFactor = factor;
        return TriggeredGroupCentreSeconds();
    }
    public double DisplayOrigin(int preForRange, bool requireRunning)
    {
        /* LIVE ASSIGN */
        /* CAPTURE */
        return rangeStart;
    }
    public double VerticalOrigin(int pre)
    {
        int ch = 0;
        /* VERTICAL */
        return t0;
    }
    public double FrozenOrigin(int preOut)
    {
        double t0 = 0;
        /* FROZEN */
        return t0;
    }
    public void Replay(double savedCentre) { _displayGroupCenterSeconds = savedCentre; }
}
class Program
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
    static void Main()
    {
        var pane = new Pane();
        double saved = pane.CurrentLiveCentre(37);
        double original = pane.DisplayOrigin(10, true);
        Check(saved > 0.004 && saved < 0.005, "low-rate group has a nonzero centre offset");
        pane.CurrentLiveCentre(1); // a subsequent high-rate run replaces the live decimation factor
        pane.Replay(saved);
        Check(Math.Abs(pane.DisplayOrigin(10, false) - original) < 1e-12,
            "replay uses the capture's saved group centre, not the newest run");
        Check(Math.Abs(pane.VerticalOrigin(10) - original) < 1e-12,
            "vertical redraw preserves the replayed capture time origin");
        Check(Math.Abs(pane.FrozenOrigin(10) - original) < 1e-12,
            "stopped horizontal redraw preserves the replayed capture time origin");
        pane.Replay(0); // legacy session: no provenance was recorded
        Check(Math.Abs(pane.DisplayOrigin(10, false) + 0.1) < 1e-12,
            "legacy sessions use a neutral zero offset, not last run's centre");
    }
}
'''.replace('/* HELPER */', helper).replace('/* LIVE ASSIGN */', live_assign).replace(
        '/* CAPTURE */', capture).replace('/* VERTICAL */', vertical).replace('/* FROZEN */', frozen)
    with tempfile.TemporaryDirectory(prefix='history-time-owner-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(GEOMETRY), str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
