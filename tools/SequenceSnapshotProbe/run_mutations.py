#!/usr/bin/env python3
"""Compile Core mutants and require the specified snapshot/validation witness."""
import argparse, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
S = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/SequenceSource.cs'
R = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs'
CASES = [
 ('copy-aliases-original', S, 'captured[i] = step;', 'captured[i] = original;', 'kind remains the validated waveform'),
 ('list-read-twice', S, 'captured[i] = step;', 'captured[i] = steps[i];', 'validate and use the same single captured list item'),
 ('copy-wrong-kind', S, 'Kind = original.Kind, Source = original.Source', 'Kind = original.Kind == SequenceStep.StepKind.Waveform ? SequenceStep.StepKind.Wait : original.Kind, Source = original.Source', 'kind remains the validated waveform'),
 ('copy-no-source', S, 'Source = original.Source, Samples = original.Samples', 'Source = null, Samples = original.Samples', 'waveform source reference is snapshotted'),
 ('copy-short-budget', S, 'Samples = original.Samples,', 'Samples = original.Samples == 3 ? 1 : original.Samples,', 'waveform duration remains the validated value'),
 ('copy-one-repeat', S, 'Repeats = original.Repeats,', 'Repeats = 1,', 'waveform repeat count remains the validated value'),
 ('copy-zero-idle', S, 'IdleLevel = original.IdleLevel,', 'IdleLevel = 0.0,', 'wait idle level remains the validated value'),
 ('copy-jump-target', S, 'TargetIndex = original.TargetIndex,', 'TargetIndex = original.TargetIndex == 0 ? 2 : original.TargetIndex,', 'jump target remains the validated value'),
 ('copy-zero-jump-count', S, 'JumpTimes = original.JumpTimes,', 'JumpTimes = 0,', 'jump count remains the validated value'),
 ('copy-no-sync', S, 'SyncFlag = original.SyncFlag,', 'SyncFlag = false,', 'sync flag remains the validated value'),
 ('copy-no-marker', S, 'MarkerFlag = original.MarkerFlag', 'MarkerFlag = false', 'marker flag remains the validated value'),
 ('accept-unknown-kind', S, 'else if (step.Kind == SequenceStep.StepKind.Jump)', 'else if (step.Kind != SequenceStep.StepKind.Wait && step.Kind != SequenceStep.StepKind.Waveform)', 'unknown step kind is refused'),
 ('accept-unknown-advance', S, 'if (advanceMode != SequenceAdvanceMode.Auto && advanceMode != SequenceAdvanceMode.Trigger)', 'if (advanceMode == (SequenceAdvanceMode)int.MinValue)', 'unknown advance mode is refused'),
 ('accept-wait-nan', S, 'double.IsNaN(step.IdleLevel) || double.IsInfinity(step.IdleLevel)', 'double.IsInfinity(step.IdleLevel)', 'wait NaN is refused'),
 ('accept-wait-infinity', S, 'double.IsNaN(step.IdleLevel) || double.IsInfinity(step.IdleLevel)', 'double.IsNaN(step.IdleLevel)', 'wait positive infinity is refused'),
 ('accept-recipe-advance', R, 'if (SeqAdvanceMode != SequenceAdvanceMode.Auto && SeqAdvanceMode != SequenceAdvanceMode.Trigger)', 'if (SeqAdvanceMode == (SequenceAdvanceMode)int.MinValue)', 'unknown recipe advance mode is diagnosed before factory'),
 ('accept-recipe-idle-nan', R, 'double.IsNaN(BurstIdleLevel) || double.IsInfinity(BurstIdleLevel)', 'double.IsInfinity(BurstIdleLevel)', 'burst NaN idle is refused at engine and recipe boundary'),
 ('accept-recipe-idle-infinity', R, 'double.IsNaN(BurstIdleLevel) || double.IsInfinity(BurstIdleLevel)', 'double.IsNaN(BurstIdleLevel)', 'burst positive infinity idle is refused at engine and recipe boundary'),
]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve(); rsp = core / 'OcsFFT.Core.rsp'; dll = core / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file(): p.error('fresh compiled Core and response file required')
    response = rsp.read_text(); texts = {path: path.read_text(encoding='utf-8-sig') for path in (S, R)}; out.mkdir(parents=True)
    def run(case):
        name, path, old, new, witness = case; text = texts[path]
        if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous anchor')
        sub = out / name; sub.mkdir(); src = sub / path.name; src.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        anchor = '"' + str(path) + '"'; dst = '"' + str(dll) + '"'; target = sub / dll.name
        if response.count(anchor) != 1 or response.count(dst) != 1: raise RuntimeError(name + ': stale response')
        (sub / 'core.rsp').write_text(response.replace(anchor, '"' + str(src) + '"', 1).replace(dst, '"' + str(target) + '"', 1))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(sub / 'core.rsp')], cwd=ROOT, capture_output=True, text=True, timeout=150)
        (sub / 'build.log').write_text(build.stdout + build.stderr)
        if build.returncode or not target.is_file(): raise RuntimeError(name + ': compile failed; not a behavioral catch\n' + build.stdout + build.stderr)
        test = subprocess.run([sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
            '--runtime-dir', str(a.runtime_dir), '--core-dir', str(sub), '--out', str(sub / 'test')], cwd=ROOT, capture_output=True, text=True, timeout=90)
        (sub / 'result.log').write_text(test.stdout + test.stderr)
        if test.returncode != 1 or '[FAIL] ' + witness not in test.stdout:
            raise RuntimeError(name + ': named failure not observed\n' + test.stdout + test.stderr)
        print('CAUGHT ' + name, flush=True); return name
    with ThreadPoolExecutor(max_workers=2) as pool: found = list(pool.map(run, CASES))
    print('SEQUENCE SNAPSHOT MUTANTS: %d/%d compiled and caught by named behavioral assertions; synthetic only' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
