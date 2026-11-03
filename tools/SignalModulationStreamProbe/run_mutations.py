#!/usr/bin/env python3
"""Compile Core mutants and require named modulation stream failures."""
import argparse, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
S = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ModulatedSignal.cs'
R = S
CASES = [
 ('child-finite', S, 'if (!IsFinite(sample))', 'if (sample == 42e200)', 'reject nonfinite child and latch Fsk'),
 ('child-null', S, 'm == null || m.Length > count', 'm != null && m.Length > count', 'fault on child null'),
 ('child-overlong', S, 'm == null || m.Length > count', 'm == null', 'fault on child oversized'),
 ('exception-no-latch', S, 'catch\n            {\n                _faulted = true;', 'catch\n            {\n                _faulted = false;', 'fault on child exception'),
 ('fault-reuse', S, 'if (_faulted) throw new InvalidOperationException', 'if (_faulted && count < 0) throw new InvalidOperationException', 'reject nonfinite child and latch Fsk'),
 ('reset-no-latch', S, '_faulted = true;\n            _modulator.Reset();', '_faulted = false;\n            _modulator.Reset();', 'failed child reset keeps generator faulted'),
 ('count-overflow', S, 'SamplesEmitted > long.MaxValue - m.Length', 'SamplesEmitted < 0', 'sample count overflow faults before wrap'),
 ('fm-positive-nyquist', S, 'Math.Abs(frequency) >= SampleRateHz / 2.0', 'Math.Abs(frequency) > SampleRateHz / 2.0', 'FM rejects positive Nyquist'),
 ('fm-negative-nyquist', S, 'Math.Abs(frequency) >= SampleRateHz / 2.0', 'frequency >= SampleRateHz / 2.0', 'FM rejects negative Nyquist'),
 ('pm-positive-nyquist', S, 'Math.Abs(cycles) >= 0.5', 'Math.Abs(cycles) > 0.5', 'PM rejects exact Nyquist phase step'),
 ('pm-negative-band', S, 'Math.Abs(cycles) >= 0.5', 'cycles >= 0.5', 'PM rejects negative out-of-band phase step'),
 ('pm-skip', S, 'if (hasOffset)', 'if (hasOffset && _mode == ModulationMode.Frequency)', 'PM rejects out-of-band step within chunk'),
 ('pm-no-history', S, '_previousPhaseOffset = previousOffset; _hasPhaseOffset = hasOffset;', '_previousPhaseOffset = previousOffset; _hasPhaseOffset = false;', 'PM rejects out-of-band step across chunks'),
 ('pm-fictitious-prior', S, '_hasPhaseOffset = false;\n            SamplesEmitted = 0;', '_hasPhaseOffset = true;\n            SamplesEmitted = 0;', 'PM first sample has no invented previous phase'),
 ('pm-wrong-prev', S, 'previousOffset = offset; hasOffset = true;', 'previousOffset = 0; hasOffset = true;', 'PM first sample has no invented previous phase'),
 ('nonfinite-output', S, 'if (!IsFinite(value))', 'if (value == 42e200)', 'AM nonfinite output faults without publishing chunk'),
 ('high-bucket', S, 'if (sample >= 1.0) return count - 1;', 'if (sample >= 1.0) return 0;', 'QPSK clamps large positive input to last quadrant'),
 ('phase-overflow', S, 'return double.IsInfinity(step) ? (frequency / rate) * twoPi : step;', 'return step;', 'huge finite rate keeps phase increment finite'),
 ('silent-amp-overflow', S, '_amplitude == 0.0 ? 0.0 : _amplitude *', '_amplitude *', 'silent AM and zero PM offset survive finite large controls'),
 ('pm-scaling-overflow', S, '(_depthOrDeviation * (Math.PI / 180.0)) * sample', '_depthOrDeviation * Math.PI / 180.0 * sample', 'silent AM and zero PM offset survive finite large controls'),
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
    print('MODULATION STREAM MUTANTS: %d/%d compiled and caught by named behavioral assertions; synthetic only' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
