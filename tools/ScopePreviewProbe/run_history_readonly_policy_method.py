#!/usr/bin/env python3
"""Exercise App's actual replay metric updates and mask action dispatch.

Extracts the two DisplayTriggered event hooks and DrawMask's action tail;
uses stub meters/verdict/UI, not the full WPF chart or mask evaluator.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
POLICY = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MaskActions.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    source = APP.read_text(encoding='utf-8-sig')
    display = source.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
    stats = display.split('// trend point means.', 1)[1].split('\n            }\n\n            int preForRange', 1)[0]
    assert '_acqStats[ch].Add(_measurements[ch].Vpp);' in stats
    assert '_trendRing[ch].Add(_measurements[ch].Vpp);' in stats
    mask_call = display.split('if (display == 0) DrawMask(', 1)[1].split(';', 1)[0]
    mask_call = 'if (display == 0) DrawMask(' + mask_call + ';'
    mask_method = source.split('private void DrawMask(', 1)[1].split(
        'private MaskActionSettings CurrentMaskActionSettings()', 1)[0]
    signature = 'private void DrawMask(' + mask_method.split('{', 1)[0] + '{'
    tail = mask_method.split('if (verdict != null)', 1)[1].split('\n        }\n', 1)[0]
    tail = 'if (verdict != null)' + tail
    assert 'FeedMaskVerdict(ch, verdict);' in tail
    program = r'''
using System;
using Enf.OcsFFT.Core.Signals;
class Meter { public double Vpp = 2; }
class Accumulator
{
    public int Count;
    public void Add(double number) { Count++; }
}
class Label { public string Text = "PASS"; }
class Pane
{
    private readonly Meter[] _measurements = { new Meter() };
    private readonly Accumulator[] _acqStats = { new Accumulator() };
    private readonly Accumulator[] _trendRing = { new Accumulator() };
    private readonly Label MaskStatusText = new Label();
    private readonly MaskActionPolicy _policy = new MaskActionPolicy();
    private bool _displayHold, _running;
    public int Stats { get { return _acqStats[0].Count; } }
    public int Trend { get { return _trendRing[0].Count; } }
    public int Verdicts { get { return _policy.TotalVerdicts; } }
    public string MaskLabel { get { return MaskStatusText.Text; } }
    public int Actions;
    public void Hold() { _displayHold = true; }
    public void Publish(bool requireRunning)
    {
        _running = requireRunning;
        int ch = 0, display = 0;
        /* STATS */
        /* MASK CALL */
    }
    private void FeedMaskVerdict(int ch, object result)
    {
        var fire = _policy.Feed(false, new MaskActionSettings { SaveCapture = true, LogEvent = true });
        if ((fire & MaskActionKind.SaveCapture) != 0) Actions++; // fake disk side effect
    }
    /* MASK SIGNATURE */
        int ch = 0;
        object verdict = new object(); // the evaluator returned a valid FAIL verdict
        /* MASK TAIL */
    }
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
        pane.Publish(false);
        Console.WriteLine("FIRST REPLAY: stats=" + pane.Stats + " trend=" + pane.Trend
            + " mask verdicts=" + pane.Verdicts + " save actions=" + pane.Actions);
        Check(pane.Stats == 0 && pane.Trend == 0,
            "replaying a saved capture never fabricates an acquisition/trend point");
        Check(pane.Actions == 0 && pane.Verdicts == 0,
            "a replayed FAIL verdict does not feed mask policy or request an on-fail save");
        pane.Publish(true);
        Check(pane.Stats == 1 && pane.Trend == 1 && pane.Actions == 1 && pane.Verdicts == 1,
            "a real triggered capture still advances acquisition stats and mask policy");
        pane.Publish(false);
        Check(pane.Stats == 1 && pane.Trend == 1 && pane.Actions == 1 && pane.Verdicts == 1,
            "reselecting history remains read-only even after a live capture");
        var held = new Pane(); held.Hold(); held.Publish(true);
        Check(held.Actions == 1 && held.Verdicts == 1 && held.MaskLabel.StartsWith("LIVE behind HOLD"),
            "a live FAIL behind HOLD still reaches the policy and keeps its verdict label");
    }
}
'''.replace('/* STATS */', stats).replace('/* MASK CALL */', mask_call).replace(
        '/* MASK SIGNATURE */', signature).replace('/* MASK TAIL */', tail)
    with tempfile.TemporaryDirectory(prefix='history-readonly-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(POLICY), str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
