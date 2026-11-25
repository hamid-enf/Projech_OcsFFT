#!/usr/bin/env python3
"""Execute the actual chart cursor read method with fake mirror fields on Linux.

This extracts TryGetDrawnValueAtLocked verbatim into a tiny C# shell: the
WPF/chart lifecycle is NOT exercised. All binaries stay in a temporary dir.
"""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core-dll'):
        parser.add_argument('--' + name, type=Path, required=True)
    args = parser.parse_args()
    chart = CHART.read_text(encoding='utf-8-sig')
    start = chart.index('private bool TryGetDrawnValueAtLocked(int line, double t, out double value)')
    end = chart.index('/// <summary>\n        /// The drawn window', start)
    method = chart[start:end].strip()
    shell = r'''
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
public sealed class CursorChartStub
{
    private readonly bool[] _gridUniform = { true };
    private readonly long[] _gridTotal = new long[1];
    private readonly double[] _gridDx = { 1.0 };
    private readonly int[] _gridFifoCap = new int[1];
    private readonly long[] _mirrorStart = new long[1];
    private sealed class MirrorEpoch { public long Start; public double X0; public double Dx; }
    private readonly List<MirrorEpoch>[] _mirrorEpochs = new List<MirrorEpoch>[1];
    private readonly int[] _lineSincFactor = new int[1];
    private double[] _cursorSincWindow;
    private double[] _samples;
    public CursorChartStub(double[] samples, int sinc = 1)
    {
        _samples = samples;
        _gridTotal[0] = samples.Length;
        _lineSincFactor[0] = sinc;
        _mirrorEpochs[0] = new List<MirrorEpoch> {
            new MirrorEpoch { Start = 0, X0 = 0, Dx = 1 }
        };
    }
    private void CheckLine(int line) { if (line != 0) throw new ArgumentOutOfRangeException("line"); }
    private long EpochEnd(int line, int epoch) { return _gridTotal[line]; }
    private bool TryGetSample(int line, long index, out double y)
    {
        y = 0;
        if (line != 0 || index < 0 || index >= _samples.Length) return false;
        y = _samples[index];
        return true;
    }
    public bool Read(double t, out double y) { return TryGetDrawnValueAtLocked(0, t, out y); }
    /* INSERT_METHOD */
}
internal static class Program
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
    public static void Main()
    {
        double v;
        var gap = new CursorChartStub(new[] { 1.0, double.NaN, 3.0, double.PositiveInfinity });
        Check(gap.Read(0, out v) && v == 1, "finite endpoint before gap");
        Check(!gap.Read(0.5, out v) && !gap.Read(1, out v)
            && !gap.Read(1.5, out v), "no interpolation through NaN or NaN sample");
        Check(gap.Read(2, out v) && v == 3 && !gap.Read(2.5, out v)
            && !gap.Read(3, out v), "finite endpoint before Infinity; Infinity refused");
        Check(!gap.Read(double.NaN, out v) && !gap.Read(double.PositiveInfinity, out v),
            "invalid coordinate refused before cast");
        var sinc = new double[50];
        sinc[8] = double.NaN;
        var sincChart = new CursorChartStub(sinc, 4);
        Check(!sincChart.Read(10.5, out v), "sinc kernel refuses hidden NaN neighbor");
        sinc[8] = 0;
        Check(sincChart.Read(10.5, out v) && v == 0, "finite sinc neighborhood still reads");
    }
}
'''.replace('/* INSERT_METHOD */', method)
    runtime = args.runtime_dir.resolve()
    core = args.core_dll.resolve()
    with tempfile.TemporaryDirectory(prefix='scope-cursor-chart-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(shell)
        refs = ['-r:' + str(p) for p in sorted(runtime.glob('*.dll'))]
        subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-nostdlib+',
                        '-langversion:7.3', '-target:exe', '-out:' + str(out / 'Probe.dll'),
                        '-r:' + str(core)] + refs + [str(out / 'Program.cs')],
                       cwd=out, check=True)
        shutil.copyfile(core, out / core.name)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {
                'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(args.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
