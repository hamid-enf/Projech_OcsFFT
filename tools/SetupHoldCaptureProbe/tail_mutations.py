#!/usr/bin/env python3
"""Verify actual normal-worker/tail assertions reject isolated App mutations."""
import argparse
import subprocess
import sys
from pathlib import Path
from segmented_probe import block

ROOT = Path(__file__).resolve().parents[2]
CASES = [
    ('stale tail stops successor', 'private void TriggerLoopTail(',
     'if (generation != _triggerGeneration) return;', 'if (generation < 0) return;',
     'queued stale tail cannot stop or alter the successor run'),
    ('single success masks a fault', 'private void TriggerLoopTail(',
     'if (_singleShot && !faulted && _captureCount > 0)', 'if (_singleShot && _captureCount > 0)',
     'acquisition fault stops device and is not overwritten by success text'),
    ('stale fault replaces successor hint', 'private bool CollectTriggeredWindows(',
     'if (generation == _triggerGeneration) ConfigHint.Text = "Triggered acquisition failed: " + message;',
     'if (generation >= 0) ConfigHint.Text = "Triggered acquisition failed: " + message;',
     'queued stale fault hint and tail leave successor untouched'),
    ('acquisition exception not propagated to tail', 'private bool CollectTriggeredWindows(',
     '                    faulted = true;\n                    string message = ex.Message;',
     '                    faulted = false;\n                    string message = ex.Message;',
     'acquisition fault stops device and is not overwritten by success text'),
]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for x in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--' + x, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    out.mkdir(parents=True)
    original = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    for index, (name, signature, before, after, assertion) in enumerate(CASES):
        method = block(original, original.index(signature))
        if method.count(before) != 1: raise RuntimeError(name + ': mutation anchor changed')
        target = out / ('source-%d.cs' % index); target.write_text(original.replace(method, method.replace(before, after, 1), 1))
        result = subprocess.run([sys.executable, str(Path(__file__).with_name('tail_probe.py')),
            '--dotnet', str(a.dotnet), '--csc', str(a.csc), '--refs', str(a.refs), '--core-dir', str(a.core_dir),
            '--scope-source', str(target), '--out', str(out / ('run-%d' % index))], capture_output=True, text=True, cwd=ROOT)
        if result.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in result.stdout.splitlines()):
            raise RuntimeError(name + ': named behavioral assertion did not catch compiled mutation:\n' + result.stdout + result.stderr)
        print('CAUGHT:', name, flush=True)
    print('TAIL MUTATIONS: %d/%d compiled mutants caught; checkout untouched' % (len(CASES), len(CASES)))
if __name__ == '__main__': main()
