#!/usr/bin/env python3
"""Run Scope's actual SCPI Measure adapter against Core RunningMeasurements.

This exercises empty and nonempty channels with the Core formatter, not a
live WPF dispatcher, TCP socket, ADC, or concurrently updating worker.
"""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    source = APP.read_text(encoding='utf-8-sig')
    method = 'public ScpiMeasurement Measure(int channel)' + source.split(
        'public ScpiMeasurement Measure(int channel)', 1)[1].split('        }\n\n        // R70:', 1)[0]
    program = r'''
using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Automation;
public class Pane
{
    public RunningMeasurements[] _measurements = { new RunningMeasurements(), new RunningMeasurements() };
    public double MeasurementRateHz() { return 1000; }
}
public class ScopeAdapter
{
    private readonly Pane _owner;
    public ScopeAdapter(Pane owner) { _owner = owner; }
    /* METHOD */
}
class Program
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    public static void Main()
    {
        var owner = new Pane();
        var adapter = new ScopeAdapter(owner);
        var noSamples = adapter.Measure(2);
        Check(noSamples.Count == 0 && ScpiEngine.FormatNumber(noSamples.Mean) == "9.91E+307"
            && ScpiEngine.FormatNumber(noSamples.Vpp) == "9.91E+307"
            && ScpiEngine.FormatNumber(noSamples.FrequencyHz) == "9.91E+307",
            "empty CH2 says not measurable instead of falsely claiming zero volts/Hz");
        owner._measurements[0].Add(new double[] { 0, 0, 0 });
        var realZero = adapter.Measure(1);
        Check(realZero.Count == 3 && realZero.Mean == 0 && realZero.Vpp == 0
            && ScpiEngine.FormatNumber(realZero.Mean) == "0",
            "real sampled zero volts remains a valid zero measurement");
        owner._measurements[1].Add(new double[] { 1, 2, 3 });
        var actual = adapter.Measure(2);
        Check(actual.Count == 3 && actual.Mean == 2 && actual.Vpp == 2
            && ScpiEngine.FormatNumber(actual.Mean) == "2",
            "CH2 resumes normal values when a fresh sample window arrives");
        owner._measurements[1].Reset();
        var cleared = adapter.Measure(2);
        Check(cleared.Count == 0 && ScpiEngine.FormatNumber(cleared.Mean) == "9.91E+307",
            "retired CH2 no longer impersonates a measured zero");
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-scpi-empty-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        core = a.core.resolve()
        shutil.copyfile(core, out / core.name)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll'), '-r:' + str(core)]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
