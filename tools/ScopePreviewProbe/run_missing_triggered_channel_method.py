#!/usr/bin/env python3
"""Execute actual missing-channel retirement with fake view/record/meter fields.

This is not the full WPF DisplayTriggered or hardware acquisition path.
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
    for flag in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args()
    text = SOURCE.read_text(encoding='utf-8-sig')
    method = 'private void RetireMissingTriggeredChannel(int ch)' + text.split(
        'private void RetireMissingTriggeredChannel(int ch)', 1)[1].split(
        'private void DisplayTriggered(', 1)[0]
    program = r'''
using System;
class Meter { public int Resets; public void Reset() { Resets++; } }
class Pane
{
    private double[][] _deepWindow = { new double[]{ 1, 2 }, new double[]{ 3, 4 } };
    private double[][] _frozenRecord = { new double[]{ 1, 2 }, new double[]{ 3, 4 } };
    private int[] _frozenPre = { 1, 1 }, _frozenDrawnStart = { 5, 6 };
    private Meter[] _measurements = { new Meter(), new Meter() };
    public bool HasView(int ch) { return _deepWindow[ch] != null; }
    public bool HasRecord(int ch) { return _frozenRecord[ch] != null; }
    public int Pre(int ch) { return _frozenPre[ch]; }
    public int Start(int ch) { return _frozenDrawnStart[ch]; }
    public int Resets(int ch) { return _measurements[ch].Resets; }
    public void Missing(int ch) { RetireMissingTriggeredChannel(ch); }
    /* METHOD */
}
class Program
{
    static void Check(bool value, string what)
    {
        if (!value) throw new Exception("FAIL: " + what);
        Console.WriteLine("PASS: " + what);
    }
    static void Main()
    {
        var p = new Pane();
        p.Missing(1);
        Check(!p.HasView(1) && !p.HasRecord(1) && p.Pre(1) == 0
            && p.Start(1) == 0 && p.Resets(1) == 1,
            "missing CH2 retires its previous window, record anchors and meter");
        Check(p.HasView(0) && p.HasRecord(0) && p.Resets(0) == 0,
            "present CH1 retains its current capture and meter");
        p.Missing(0);
        Check(!p.HasView(0) && !p.HasRecord(0) && p.Resets(0) == 1,
            "a wholly empty next capture owns neither old channel");
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-missing-triggered-') as tmp:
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
