#!/usr/bin/env python3
"""Test the App's replay reset choice against the real Core edge meter.

A synthetic previous live sine precedes a saved flat window. This executes
RunningMeasurements, not WPF, SCPI TCP or hardware acquisition.
"""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
MODEL = ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core'):
        p.add_argument('--' + name, type=Path, required=True)
    p.add_argument('--source', type=Path, default=APP)
    a = p.parse_args()
    text = a.source.read_text(encoding='utf-8-sig')
    display = text.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
    reset = 'if (requireRunning) _measurements[ch].ResetRecord();\n                else _measurements[ch].Reset();'
    if reset not in display:
        reset = '_measurements[ch].ResetRecord();'
        assert reset in display
    program = r'''
using System;
using Enf.OcsFFT.Core.Signals;
class Pane
{
    private readonly RunningMeasurements[] _measurements = { new RunningMeasurements() };
    public void Live(double[] samples)
    {
        _measurements[0].Reset();
        _measurements[0].Add(samples);
    }
    public void Replay(double[] window, bool requireRunning)
    {
        int ch = 0;
        /* RESET */
        _measurements[ch].Add(window); // history with no recorded trigger
    }
    public double Frequency { get { return _measurements[0].FrequencyHz(1000); } }
    public long Count { get { return _measurements[0].Count; } }
}
class Program
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    static void Main()
    {
        var p = new Pane();
        var sine = new double[1000];
        for (int i = 0; i < sine.Length; i++) sine[i] = Math.Sin(2 * Math.PI * i / 100.0);
        p.Live(sine);
        Check(p.Frequency > 9 && p.Frequency < 11, "previous live run has a measured ten-hertz edge history");
        p.Replay(new double[] { 3, 3, 3, 3, 3, 3, 3, 3 }, false);
        Console.WriteLine("REPLAY: count=" + p.Count + " frequency=" + p.Frequency);
        Check(p.Count == 8 && p.Frequency == 0,
            "saved flat window cannot inherit the previous run's frequency");
    }
}
'''.replace('/* RESET */', reset)
    with tempfile.TemporaryDirectory(prefix='history-meter-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        core = a.core.resolve()
        shutil.copyfile(core, out / core.name)
        runtime = a.runtime_dir.resolve()
        refs = ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:library', '-out:' + str(out / 'System.Web.Extensions.dll')]
                       + refs + [str(MODEL)], cwd=out, check=True)
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll'), '-r:' + str(core)]
                       + refs + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
