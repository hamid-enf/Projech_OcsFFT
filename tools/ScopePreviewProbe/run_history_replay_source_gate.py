#!/usr/bin/env python3
"""Compile the real DisplayTriggered missing-channel predicate with fake sources.

Exercises source gating only, not chart/WPF or complete history loading.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def predicate(text):
    body = text.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
    anchor = 'if (window == null || window.Length == 0 || '
    i = body.index(anchor) + len('if (')
    depth = 1
    j = i
    while depth:
        c = body[j]
        depth += (c == '(') - (c == ')')
        j += 1
    return body[i:j-1].strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        parser.add_argument('--' + name, type=Path, required=True)
    a = parser.parse_args()
    text = SOURCE.read_text(encoding='utf-8-sig')
    condition = predicate(text)
    show_method = 'private void ShowHistoryChannels(double[][] windows)' + text.split(
        'private void ShowHistoryChannels(double[][] windows)', 1)[1].split(
        'private void LoadHistoryEntry(HistoryEntry entry)', 1)[0]
    program = r'''
using System;
class FakeChart
{
    public bool[] Visible = { true, false };
    public void SetLineVisible(int ch, bool shown) { Visible[ch] = shown; }
}
class Pane
{
    private object[] _sources = { new object(), null };
    private bool[] _chanVisible = { true, false };
    private FakeChart ScopeChart = new FakeChart();
    public bool Visible(int ch) { return _chanVisible[ch] && ScopeChart.Visible[ch]; }
    public void Show(double[][] windows) { ShowHistoryChannels(windows); }
    public bool Retires(double[] window, int ch, bool requireRunning)
    {
        return /* PREDICATE */;
    }
    public void ReconnectSecond() { _sources[1] = new object(); }
    /* SHOW METHOD */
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
        var pane = new Pane();
        Check(!pane.Retires(new double[] { 5, 6, 7 }, 1, false),
            "history CH2 exists even when the current live CH2 source is absent");
        Check(pane.Retires(new double[] { 5, 6, 7 }, 1, true),
            "live capture still retires a channel without a source");
        Check(pane.Retires(null, 1, false) && pane.Retires(new double[0], 1, false),
            "replayed absent or empty saved CH2 is still retired");
        pane.Show(new[] { (double[])null, new double[] { 5, 6, 7 } });
        Check(pane.Visible(1) && !pane.Visible(0),
            "history replay restores chart visibility from saved channels, not last live run");
        pane.ReconnectSecond();
        Check(!pane.Retires(new double[] { 5, 6, 7 }, 1, true),
            "live CH2 with a source remains visible");
    }
}
'''.replace('/* PREDICATE */', condition).replace('/* SHOW METHOD */', show_method)
    with tempfile.TemporaryDirectory(prefix='scope-history-source-') as tmp:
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
