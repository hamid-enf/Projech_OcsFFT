#!/usr/bin/env python3
"""Run actual App export selection and Core CSV writer against a short sibling.

Not the SaveFileDialog, WPF, board, or physical clock alignment of live ADCs.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeExport.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    args = p.parse_args()
    source = APP.read_text(encoding='utf-8-sig')
    method = 'private double[][] CollectExportChannels(out string[] names, out double fs,' + source.split(
        'private double[][] CollectExportChannels(out string[] names, out double fs,', 1)[1].split(
        'private void OnExportData(object sender, RoutedEventArgs e)', 1)[0]
    program = r'''
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Core
{
    public static class NumericGuard
    {
        public static void PositiveFinite(double n, string name)
        {
            if (!(n > 0) || double.IsInfinity(n)) throw new ArgumentException(name);
        }
    }
    public static class Json
    {
        internal static string FormatDouble(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }
    }
}
public class CaptureData { public double[] Samples; public double SampleRateHz; public bool Interrupted; }
public class Ring
{
    public double[] Values = new double[0];
    public int Count { get { return Values.Length; } }
    public double[] ToArray() { return (double[])Values.Clone(); }
}
public class Pane
{
    private double _activeSampleRate = 1000, _lastWindowT0 = -.001;
    private bool _running, _stopHoldRefreshPending, _triggerMode = true, _deepWindowFullRate;
    private CaptureData _loadedCapture;
    private string _loadedFileName = "fixture.enfcap";
    private long _loadedBigCount, _deepWindowFileStart;
    private double[][] _deepWindow = new double[2][];
    private int[] _frozenPre = { 1, 1 }, _frozenDrawnStart = { 0, 0 };
    private Ring[] _deepBuffer = { new Ring(), new Ring() };
    private bool IsLazyFileCapture { get { return false; } }
    private string FileExportRefusal(long count, long start, int length) { return null; }
    public void SetTriggered(double[] a, double[] b) { _deepWindow[0] = a; _deepWindow[1] = b; }
    public void SetSecondOrigin(int pre, int start) { _frozenPre[1] = pre; _frozenDrawnStart[1] = start; }
    public void SetRolling(double[] a, double[] b)
    {
        _triggerMode = false;
        _deepBuffer[0].Values = a; _deepBuffer[1].Values = b;
    }
    public void SetFile(double[] samples) { _loadedCapture = new CaptureData { Samples = samples, SampleRateHz = 1000 }; }
    public void SetPending() { _stopHoldRefreshPending = true; }
    public double[][] Collect(out string[] names, out double t0, out string source, out string refusal)
    {
        double fs;
        return CollectExportChannels(out names, out fs, out t0, out source, out refusal);
    }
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
        // The Core writer end-aligns: for a short post-trigger CH2 it
        // labels CH1's +1 ms sample with the -1 ms origin of CH2[0].
        string bad = ScopeExport.ToCsv(new[] { new double[] { 10, 11, 12, 13 },
            new double[] { 20, 21 } }, new[] { "CH1", "CH2" }, 1000, -.001);
        Check(bad.Contains("-0.001,12,20"), "fixture proves Core end-alignment re-labels a short triggered sibling");
        string[] names; double t0; string source, refusal;
        var pane = new Pane(); pane.SetTriggered(new double[] { 10, 11, 12, 13 }, new double[] { 20, 21 });
        double[][] selected = pane.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 0 && names.Length == 0 && refusal != null
            && refusal.Contains("different lengths"), "unequal triggered channels refuse falsely aligned multi-format export");
        var paired = new Pane(); paired.SetTriggered(new double[] { 10, 11 }, new double[] { 20, 21 });
        selected = paired.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 2 && names[0] == "CH1" && names[1] == "CH2"
            && t0 == -.001 && refusal == null, "complete paired window retains trigger origin");
        paired.SetSecondOrigin(2, 0);
        selected = paired.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 0 && refusal.Contains("trigger origins"),
            "equal lengths with different sliced trigger origins cannot share a time column");
        var mono = new Pane(); mono.SetTriggered(new double[] { 10, 11 }, null);
        selected = mono.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 1 && names[0] == "CH1" && refusal == null,
            "empty sibling does not block a single present channel");
        var rolling = new Pane(); rolling.SetRolling(new double[] { 1, 2, 3 }, new double[] { 8, 9 });
        selected = rolling.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 2 && refusal == null && source.Contains("rolling buffer"),
            "rolling's documented end-alignment policy is unchanged");
        var file = new Pane(); file.SetFile(new double[] { 3, 4 });
        selected = file.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 1 && names[0] == "CH1" && source.Contains("file") && refusal == null,
            "single-channel file export still works");
        var pending = new Pane(); pending.SetPending();
        selected = pending.Collect(out names, out t0, out source, out refusal);
        Check(selected.Length == 0 && refusal.Contains("after the redraw"),
            "stopped HOLD pending gate remains ahead of export selection");
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-trigger-export-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = args.runtime_dir.resolve()
        subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(CORE), str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(args.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
