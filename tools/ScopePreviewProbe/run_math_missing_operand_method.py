#!/usr/bin/env python3
"""Execute the actual rolling Math operand-mask/alignment methods with fake run fields.

CoreCLR + actual MathEngine, not WPF, hardware, drain scheduling or chart render.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet', 'csc', 'runtime-dir', 'core-dir'):
        parser.add_argument('--' + arg, type=Path, required=True)
    a = parser.parse_args()
    src = SOURCE.read_text(encoding='utf-8-sig')
    uses = 'private bool[] MathUsesChannels()' + src.split('private bool[] MathUsesChannels()', 1)[1].split('private void MathTickAdd(', 1)[0]
    evaluate = 'private double[] EvaluateMathAligned(double mathRate, out long baseIndex)' + src.split('private double[] EvaluateMathAligned(double mathRate, out long baseIndex)', 1)[1].split('private void OnAcquisitionConfigChanged(', 1)[0]
    program = r'''
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Core = Enf.OcsFFT.Core;
public class Pane
{
    private const int MathWarmupCapSamples = 262144;
    private static readonly double[] NoMathSamples = new double[0];
    private object[] _sources = new object[2];
    private string _mathFormula = "CH1+CH2", _mathUsesFormula, _mathWarmFormula;
    private bool[] _mathUsesChannel;
    private bool _mathUsesExplicitChannel;
    private double _mathWarmRate;
    private int _mathWarmWant;
    private double[][] _mathTickBuf = new double[2][], _mathPendBuf = new double[2][], _mathWarmBuf = new double[2][];
    private int[] _mathTickLen = new int[2], _mathPendLen = new int[2], _mathWarmLen = new int[2];
    private long[] _mathPendStart = new long[2];
    private string[] _mathTickNames = { "CH1", "CH2" };
    public Pane() { _mathPendBuf[0] = new double[] { 1, 2 }; _mathPendLen[0] = 2; }
    public bool[] QueueMask() { return MathUsesChannels(); }
    public int Pending(int ch) { return _mathPendLen[ch]; }
    public void AddCh2() { _mathPendBuf[1] = new double[] { 10, 20 }; _mathPendLen[1] = 2; }
    public void StaleCh2() { _mathPendStart[0] = 10; _mathPendBuf[1] = new double[] { 3, 4 }; _mathPendLen[1] = 2; }
    public void AddCh2At(int start) { AddCh2(); _mathPendStart[1] = start; }
    public void Constant() { _mathFormula = "1"; _mathPendLen[1] = 0; }
    public void Ch1OnlyWithOldCh2() {
        _mathFormula = "CH1"; _mathPendBuf[1] = new double[] { 100, 200 };
        _mathPendStart[1] = 100; _mathPendLen[1] = 2;
    }
    public double[] Eval() { long start; return EvaluateMathAligned(1000, out start); }
    /* USES */
    /* EVALUATE */
}
class Program
{
    static void Check(bool b, string label)
    {
        if (!b) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    public static void Main()
    {
        var p = new Pane();
        bool waiting = true;
        for (int tick = 0; tick < 300; tick++)
            waiting &= p.Eval().Length == 0 && p.Pending(0) == 2;
        Check(waiting,
            "CH1+CH2 waits 300 ticks for CH2 without throwing, consuming CH1 or tripping the 240-failure budget");
        p.AddCh2();
        var sum = p.Eval();
        Check(sum.Length == 2 && sum[0] == 11 && sum[1] == 22
            && p.Pending(0) == 0 && p.Pending(1) == 0,
            "the queued CH1 tail pairs on its original grid when CH2 arrives");
        var stale = new Pane();
        stale.StaleCh2();
        Check(stale.Eval().Length == 0 && stale.Pending(0) == 2 && stale.Pending(1) == 0,
            "a named CH2 tail entirely before CH1 is retired, not evaluated as CH1 alone");
        stale.AddCh2At(10);
        var recovered = stale.Eval();
        Check(recovered.Length == 2 && recovered[0] == 11 && recovered[1] == 22,
            "the replacement CH2 tail pairs at CH1's later absolute anchor");
        var constant = new Pane();
        constant.Constant();
        var x = constant.Eval();
        Check(x.Length == 2 && x[0] == 1 && x[1] == 1,
            "a constant formula still evaluates from the available stream");
        var changed = new Pane();
        changed.Ch1OnlyWithOldCh2();
        var solo = changed.Eval();
        Check(solo.Length == 2 && solo[0] == 1 && solo[1] == 2 && changed.Pending(1) == 0,
            "after CH1+CH2 becomes CH1, a silent CH2's old tail cannot hold CH1 back");
    }
}
'''.replace('/* USES */', uses).replace('/* EVALUATE */', evaluate)
    with tempfile.TemporaryDirectory(prefix='scope-math-operand-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll'), '-r:' + str(core)] +
                       ['-r:' + str(p) for p in sorted(runtime.glob('*.dll'))] +
                       [str(out / 'Program.cs')], cwd=out, check=True)
        (out / core.name).write_bytes(core.read_bytes())
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
