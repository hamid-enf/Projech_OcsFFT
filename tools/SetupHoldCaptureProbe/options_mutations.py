#!/usr/bin/env python3
"""Check live-option/armed-channel assertions against compiled isolated mutations."""
import argparse
import subprocess
import sys
from pathlib import Path
from segmented_probe import block
ROOT = Path(__file__).resolve().parents[2]
CASES = [
    ('glitch rule does not enable explicit polarity', 'private static WaveformRule GlitchRule(',
     'GlitchPolarityEnabled = true,', 'GlitchPolarityEnabled = false,',
     'live_options_probe.py', 'Glitch Positive/Negative/Either options reach'),
    ('old glitch presets silently change behavior', 'private static int RestoreGlitchPolarityIndex(',
     'if (config == null || CfgDouble(config, "trig.glitchdir.active", 0) != 1) return 2;',
     'if (config == null) return 2;',
     'live_options_probe.py', 'old ignored Glitch setting migrates to Either'),
    ('Nth Both empty diagnostic counts only rising', 'private string SearchEmptyWhy(',
     'if (edge == 2) crossings += CountDirectedCrossings(view, level, false);', '',
     'live_options_probe.py', 'Nth Both zero-fire diagnostic counts and names both directions'),
    ('unsynchronized publication', 'private bool TryReadTriggerOptions(',
     'lock (_triggerOptionsGate)', 'if (_triggerOptionsGate != null)',
     'live_options_probe.py', 'concurrent reader observes whole accepted trigger settings only'),
    ('premature channel publication', 'private bool TryReadTriggerOptions(',
     'next_trigChannel = newChannel;', 'next_trigChannel = newChannel; _trigChannel = newChannel;',
     'live_options_probe.py', 'invalid setup/hold pair preserves every prior field'),
    ('premature family publication', 'private bool TryReadTriggerOptions(',
     'next_trigType = Math.Max(0, TrigTypeCombo.SelectedIndex);',
     'next_trigType = Math.Max(0, TrigTypeCombo.SelectedIndex); _trigType = next_trigType;',
     'live_options_probe.py', 'invalid setup/hold pair preserves every prior field'),
    ('setup hold duration copied from setup', 'private bool TryReadTriggerOptions(',
     '_shHold = next_shHold;', '_shHold = next_shSetup;',
     'live_options_probe.py', 'valid setup/hold publishes new settings'),
    ('segmented source follows live channel', 'private bool RunSegmentedCapture(',
     '_sources[segmentTriggerChannel].Generate(ChunkSize)', '_sources[_trigChannel].Generate(ChunkSize)',
     'segmented_probe.py', 'segmented collector freezes clock, pair and history identity'),
    ('segmented history follows live type/channel', 'private bool RunSegmentedCapture(',
     'PushSegmentHistory(collector, queues, pushed, generation, producer, segmentTriggerChannel, segmentTriggerType);',
     'PushSegmentHistory(collector, queues, pushed, generation, producer, _trigChannel, _trigType);',
     'segmented_probe.py', 'segmented collector freezes clock, pair and history identity'),
    ('normal history rate follows live channel', 'private void PushCaptureHistory(',
     'double fs = _sources[triggerChannel].SampleRateHz;', 'double fs = _sources[_trigChannel].SampleRateHz;',
     'history_probe.py', 'normal history uses armed channel rate and family'),
    ('segmented history label follows live family', 'private void PushSegmentHistory(',
     'TriggerFamilyName(triggerType)', 'TriggerFamilyName(_trigType)',
     'history_probe.py', 'actual segmented history uses the frozen channel'),
]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for x in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--' + x, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    out.mkdir(parents=True)
    original = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    for i, (name, signature, before, after, runner, assertion) in enumerate(CASES):
        method = block(original, original.index(signature))
        count = 2 if name == 'segmented history follows live type/channel' else 1
        if method.count(before) != count: raise RuntimeError(name + ': mutation anchor changed')
        # Both segmented paths publish history; mutate both to cover either
        # complete or stopped-prefix segment without changing other code.
        changed = method.replace(before, after)
        if name == 'unsynchronized publication':
            anchor = '_trigChannel = next_trigChannel;'
            if changed.count(anchor) != 1: raise RuntimeError('unsynchronized scheduling anchor changed')
            # Test-only scheduling point widens the race; the shipped code has
            # no sleeps, and the same reader lock is used in both fixtures.
            changed = changed.replace(anchor, anchor + ' System.Threading.Thread.Sleep(1);', 1)
        target = out / ('source-%d.cs' % i); target.write_text(original.replace(method, changed, 1))
        proc = subprocess.run([sys.executable, str(Path(__file__).with_name(runner)), '--dotnet', str(a.dotnet),
            '--csc', str(a.csc), '--refs', str(a.refs), '--core-dir', str(a.core_dir), '--scope-source', str(target),
            '--out', str(out / ('run-%d' % i))], capture_output=True, text=True, cwd=ROOT)
        if proc.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in proc.stdout.splitlines()):
            raise RuntimeError(name + ': named assertion did not catch compiled mutation:\n' + proc.stdout + proc.stderr)
        print('CAUGHT:', name, flush=True)
    print('OPTIONS/SNAPSHOT MUTATIONS: %d/%d caught; checkout untouched' % (len(CASES), len(CASES)))
if __name__ == '__main__': main()
