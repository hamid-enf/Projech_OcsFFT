#!/usr/bin/env python3
"""Compile real-hub/Scope-policy mutants and require named failing assertions."""
import argparse
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
HUB = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CASES = [
 ('blocking-channel', HUB, 'if (!Monitor.TryEnter(_gate)) return false;', 'Monitor.Enter(_gate);',
  'stop returns while an unrelated reader owns channel gate'),
 ('ignore-run-id', HUB, 'if (_msoRingRunId != runId) { stale = true; return true; }',
  'if (_msoRingRunId != runId && runId == long.MinValue) { stale = true; return true; }',
  'newer channel clear cannot be reported as old-run statistics'),
 ('sync-log', HUB, 'bool queued = ThreadPool.QueueUserWorkItem(delegate',
  'Enf.OcsFFT.Core.Log.Info("forced synchronous log");\n                bool queued = ThreadPool.QueueUserWorkItem(delegate',
  'stop does not wait for the shared logging gate'),
 ('deferred-live-report', HUB, 'ScopeTapLockReport r = reports[ch];',
  'Enf.OcsFFT.Core.Log.Info("wait before reread");\n                            ScopeTapLockReport r = _channels[ch].LockReport();',
  'delayed old report keeps its own run id and immutable count'),
 ('unbounded-report-queue', HUB, 'MaxPendingStopReports = 8;', 'MaxPendingStopReports = 20;',
  'diagnostic backlog is bounded and named'),
 ('skip-misrepresented-as-loss', HUB, '; this is not a count of lost samples.', '; this is a count of lost samples.',
  'diagnostic skips are not called sample loss'),
 ('skip-counter-wraps', HUB, 'if (old == int.MaxValue) return;', 'if (old < 0) return;',
  'diagnostic skip counter saturates under concurrent increments'),
 ('hide-busy-report', HUB, 'unavailable[ch] = 1;', 'unavailable[ch] = 0;',
  'busy diagnostic is named for its actual run'),
 ('lose-pump-bundle', SCOPE, 'liveDevice || pump != null || stageCount > 0 || tapCount > 0',
  'liveDevice || stageCount > 0 || tapCount > 0', 'device-less old pump also gates a successor'),
 ('lose-stage-bundle', SCOPE, 'liveDevice || pump != null || stageCount > 0 || tapCount > 0',
  'liveDevice || pump != null || tapCount > 0', 'device-less old stage also gates a successor'),
 ('lose-tap-bundle', SCOPE, 'liveDevice || pump != null || stageCount > 0 || tapCount > 0',
  'liveDevice || pump != null || stageCount > 0', 'device-less old tap also gates a successor'),
 ('overwrite-stop-reason', SCOPE, 'return string.IsNullOrEmpty(current) ? account : current + " " + account;',
  'return account;', 'delayed account preserves existing fault reason'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not (a.core_dir / 'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core required')
    texts = {x: x.read_text(encoding='utf-8-sig') for x in (HUB, SCOPE)}
    out.mkdir(parents=True)
    def run(case):
        name, source, old, new, witness = case; text = texts[source]
        if text.count(old) != 1: raise RuntimeError(name + ': ambiguous or missing mutation anchor')
        sub = out / name; sub.mkdir(); mutant = sub / source.name
        mutant.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(a.runtime_dir), '--core-dir', str(a.core_dir), '--out', str(sub / 'test'),
               '--hub-source', str(mutant if source == HUB else HUB), '--scope-source', str(mutant if source == SCOPE else SCOPE)]
        proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, timeout=110)
        (sub / 'result.log').write_text(proc.stdout + proc.stderr)
        if proc.returncode != 1 or 'FAIL ' + witness not in proc.stdout:
            raise RuntimeError(name + ': expected behavioral failure absent (compile/timeout is not a catch)\n' + proc.stdout + proc.stderr)
        print('CAUGHT ' + name, flush=True)
        return name
    with ThreadPoolExecutor(max_workers=2) as pool:
        found = list(pool.map(run, CASES))
    print('SCOPE HUB MUTANTS: %d/%d compiled and caught by named failures; synthetic only' % (len(found), len(CASES)))
    return 0


if __name__ == '__main__': raise SystemExit(main())
