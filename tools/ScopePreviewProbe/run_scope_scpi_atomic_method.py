#!/usr/bin/env python3
"""Execute actual scope SCPI adapter against deterministic interleaving meter.

A fake meter switches captures between separate property reads; its Snapshot
returns one state atomically. This is not WPF/TCP or timing-based race proof.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    src = APP.read_text(encoding='utf-8-sig')
    method = 'public ScpiMeasurement Measure(int channel)' + src.split(
        'public ScpiMeasurement Measure(int channel)', 1)[1].split('        }\n\n        // R70:', 1)[0]
    program = r'''
using System;
public struct ScpiMeasurement
{
    public long Count;
    public double Mean, Min, Max, Vpp, Rms, FrequencyHz;
}
public struct RunningMeasurementSnapshot
{
    public long Count;
    public double Mean, Min, Max, Vpp, Rms, FrequencyHz;
}
public class RunningMeasurements
{
    private int _state; // 0 = three ones; 1 = four nines
    public int PropertyReads, SnapshotReads;
    public long Count { get { PropertyReads++; return _state == 0 ? 3 : 4; } }
    public double Mean { get { PropertyReads++; _state = 1; return 9; } }
    public double Min { get { PropertyReads++; return _state == 0 ? 1 : 9; } }
    public double Max { get { PropertyReads++; return _state == 0 ? 1 : 9; } }
    public double Vpp { get { PropertyReads++; return 0; } }
    public double Rms { get { PropertyReads++; return _state == 0 ? 1 : 9; } }
    public double FrequencyHz(double fs) { PropertyReads++; return 0; }
    public RunningMeasurementSnapshot Snapshot(double fs)
    {
        SnapshotReads++;
        if (_state == 0) return new RunningMeasurementSnapshot { Count = 3, Mean = 1, Min = 1, Max = 1, Rms = 1 };
        return new RunningMeasurementSnapshot { Count = 4, Mean = 9, Min = 9, Max = 9, Rms = 9 };
    }
}
public class Pane
{
    public RunningMeasurements[] _measurements = { new RunningMeasurements() };
    public double MeasurementRateHz() { return 1000; }
}
public class Adapter
{
    private Pane _owner;
    public Adapter(Pane owner) { _owner = owner; }
    /* METHOD */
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
        var pane = new Pane(); var adapter = new Adapter(pane);
        ScpiMeasurement m = adapter.Measure(1);
        Check(m.Count == 3 && m.Mean == 1 && m.Min == 1 && m.Max == 1 && m.Rms == 1
            && pane._measurements[0].SnapshotReads == 1 && pane._measurements[0].PropertyReads == 0,
            "one SCPI reply owns one meter snapshot despite a possible capture transition");
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-scpi-atomic-') as tmp:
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
