#!/usr/bin/env python3
"""Exercise the actual DeepMeasure retirement method with fake UI fields.

This is a C# owner-state probe, NOT a WPF Dispatcher or acquisition test.
The source method is extracted verbatim; binaries stay outside the checkout.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        parser.add_argument('--' + name, type=Path, required=True)
    args = parser.parse_args()
    source = SCOPE.read_text(encoding='utf-8-sig')
    start = source.index('private void RetireDeepMeasureForNewOwner()')
    end = source.index('private sealed class DeepRow', start)
    method = source[start:end].strip()
    program = r'''
using System;
public sealed class FakeText { public string Text = ""; }
public sealed class FakeList { public object ItemsSource; }
public sealed class Pane
{
    private int _deepGeneration;
    private bool _deepResultOwned;
    public FakeText DeepMeasureSummary = new FakeText();
    public FakeList DeepMeasureList = new FakeList();
    public int Begin()
    {
        _deepGeneration++;
        _deepResultOwned = true;
        DeepMeasureSummary.Text = "analysing";
        DeepMeasureList.ItemsSource = null;
        return _deepGeneration;
    }
    public bool Deliver(int generation)
    {
        if (generation != _deepGeneration) return false;
        DeepMeasureList.ItemsSource = "result";
        DeepMeasureSummary.Text = "completed";
        return true;
    }
    public void Retire() { RetireDeepMeasureForNewOwner(); }
    /* METHOD */
}
internal static class Program
{
    static void Check(bool b, string what)
    {
        if (!b) throw new Exception("FAIL: " + what);
        Console.WriteLine("PASS: " + what);
    }
    public static void Main()
    {
        var pane = new Pane();
        int old = pane.Begin();
        pane.Retire();
        Check(!pane.Deliver(old) && pane.DeepMeasureList.ItemsSource == null
            && pane.DeepMeasureSummary.Text.Contains("view changed"),
            "new owner retires pending worker before delivery");
        int next = pane.Begin();
        Check(!pane.Deliver(old) && pane.Deliver(next), "next owner's worker alone can deliver");
        pane.Retire();
        Check(pane.DeepMeasureList.ItemsSource == null
            && pane.DeepMeasureSummary.Text.Contains("view changed"),
            "new owner clears even an already completed old result");
    }
}
'''.replace('/* METHOD */', method)
    runtime = args.runtime_dir.resolve()
    with tempfile.TemporaryDirectory(prefix='scope-deep-owner-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')] +
                       ['-r:' + str(p) for p in sorted(runtime.glob('*.dll'))] +
                       [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {
                'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(args.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
