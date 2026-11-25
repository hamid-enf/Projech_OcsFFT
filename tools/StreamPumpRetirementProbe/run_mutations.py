#!/usr/bin/env python3
"""Compile targeted Core/Scope mutants and demand named behavior failures.

A compile error, timeout or unrelated assertion is NOT a caught mutant.
Uses fresh external scratch, fake threads/devices; no Windows or board verdict.
"""
import argparse
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CASES = [
 ('join-cleared-registration', CORE, 'thread = _worker;', 'thread = _thread;',
  'cleared registration alone is not a real worker exit'),
 ('lying-running', CORE, 'get { lock (_gate) { return _worker != null && _worker.IsAlive; } }',
  'get { lock (_gate) { return _thread != null; } }',
  'cleared registration alone is not a real worker exit'),
 ('ignored-join-timeout', CORE, 'try { return thread.Join(millisecondsTimeout); }',
  'try { thread.Join(millisecondsTimeout); return true; }',
  'timeout is not reported as worker exit'),
 ('allow-live-restart', CORE,
  'if (_worker != null && _worker.IsAlive)\n                {\n                    throw new InvalidOperationException(\n                        "The pump is already running or still stopping.");',
  'if (_worker != null && _worker.IsAlive && _stop && !_stop)\n                {\n                    throw new InvalidOperationException(\n                        "The pump is already running or still stopping.");',
  'restart is refused while the old worker is alive'),
 ('allow-live-stage-add', CORE,
  'if (_worker != null && _worker.IsAlive)\n                {\n                    throw new InvalidOperationException(\n                        "Stages are added before Start.");',
  'if (_worker != null && _worker.IsAlive && _stop && !_stop)\n                {\n                    throw new InvalidOperationException(\n                        "Stages are added before Start.");',
  'stage list cannot change while worker is alive'),
 ('self-join', CORE, 'if (ReferenceEquals(thread, Thread.CurrentThread)) return false;',
  'if (thread.Name == null && ReferenceEquals(thread, Thread.CurrentThread)) return false;',
  'worker callback can request its own stop without self-join delay'),
 ('wait-exception-is-exit', SCOPE,
  'Log.Error("Stream pump exit could not be verified.", ex);\n                return false;',
  'Log.Error("Stream pump exit could not be verified.", ex);\n                return true;',
  'invalid timeout is safely refused by the new Scope policy'),
 ('lost-staging-drop', SCOPE,
  'stagingDropped = AddIndexAccounting(stagingDropped, stage.OverflowDroppedSamples, ref accountingSaturated);',
  'stagingDropped = 0;', 'background account combines stage and tap loss without dropping either'),
 ('unchecked-accounting', SCOPE,
  'if (total > long.MaxValue - amount) { atLeast = true; return long.MaxValue; }',
  'if (total < 0 && total > long.MaxValue - amount) { atLeast = true; return long.MaxValue; }',
  'overflowing combined account saturates and names its lower bound'),
 ('lost-estimated-saturation', SCOPE,
  'estimatedIndexAtLeast |= tap.EstimatedIndexFramesSaturated;', 'estimatedIndexAtLeast |= false;',
  'individual saturation flags survive the background handoff'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve()
    rsp_path = core / 'OcsFFT.Core.rsp'; dll = core / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not dll.is_file(): p.error('fresh Core and response file required')
    response = rsp_path.read_text(); texts = {f: f.read_text(encoding='utf-8-sig') for f in (CORE, SCOPE)}
    out.mkdir(parents=True)
    def run(case):
        name, source, old, new, witness = case; text = texts[source]
        if text.count(old) != 1: raise RuntimeError(name + ': mutation anchor missing or ambiguous')
        sub = out / name; sub.mkdir(); mutant = sub / source.name
        mutant.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        core_dir = core; scope_src = SCOPE
        if source == CORE:
            token = '"' + str(source) + '"'; target = '"' + str(dll) + '"'
            if response.count(token) != 1 or response.count(target) != 1: raise RuntimeError(name + ': stale response')
            mut_dll = sub / dll.name
            (sub / 'core.rsp').write_text(response.replace(token, '"' + str(mutant) + '"', 1).replace(target, '"' + str(mut_dll) + '"', 1))
            built = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(sub / 'core.rsp')], cwd=ROOT, capture_output=True, text=True, timeout=180)
            (sub / 'build.log').write_text(built.stdout + built.stderr)
            if built.returncode or not mut_dll.is_file(): raise RuntimeError(name + ': compilation failed, not a caught mutant')
            core_dir = sub
        else:
            scope_src = mutant
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(a.runtime_dir), '--core-dir', str(core_dir), '--scope-source', str(scope_src), '--out', str(sub / 'test')]
        proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, timeout=100)
        (sub / 'result.log').write_text(proc.stdout + proc.stderr)
        if proc.returncode != 1 or 'FAIL ' + witness not in proc.stdout:
            raise RuntimeError(name + ': named behavioral failure not observed (exit %s)\n%s%s' % (proc.returncode, proc.stdout, proc.stderr))
        print('CAUGHT ' + name, flush=True)
        return name
    with ThreadPoolExecutor(max_workers=2) as pool:
        found = list(pool.map(run, CASES))
    print('PUMP RETIREMENT MUTATIONS: %d/%d compiled mutants caught by named failures; synthetic only' % (len(found), len(CASES)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
