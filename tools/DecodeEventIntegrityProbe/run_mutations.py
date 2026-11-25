#!/usr/bin/env python3
"""Compile adapter mutants and require named search/retention failures."""
import argparse, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodeEvents.cs'
CASES = [
 ('end-nan-accepted', 'double.IsNaN(row.EndSeconds) || double.IsInfinity(row.EndSeconds)',
  'double.IsInfinity(row.EndSeconds)', 'NaN end is visible but not searchable, scoped'),
 ('end-infinity-accepted', 'double.IsNaN(row.EndSeconds) || double.IsInfinity(row.EndSeconds)',
  'double.IsNaN(row.EndSeconds)', '+Infinity end is visible but not searchable, scoped'),
 ('reversed-end-accepted', '|| row.EndSeconds < row.StartSeconds;', '|| row.EndSeconds < -double.MaxValue;',
  'reversed end is visible but not searchable, scoped'),
 ('label-loses-end-uncertainty', 'Label = label,', 'Label = row.Text,',
  'NaN end is visible but not searchable, scoped'),
 ('unrecognized-end-tag', '[uncertain: decoder end=', '[ignored: decoder end=',
  'NaN end is visible but not searchable, scoped'),
 ('frame-nan-accepted', 'double.IsNaN(frameStart.Value)\n                    || double.IsInfinity(frameStart.Value)',
  'double.IsInfinity(frameStart.Value)', 'NaN frame time cannot certify a match or join'),
 ('frame-infinity-accepted', 'double.IsNaN(frameStart.Value)\n                    || double.IsInfinity(frameStart.Value) || frameStart.Value < 0.0\n                    || frameStart.Value > row.StartSeconds',
  'double.IsNaN(frameStart.Value) || frameStart.Value < 0.0\n                    || (frameStart.Value > row.StartSeconds && !double.IsInfinity(frameStart.Value))', '+Infinity frame time cannot certify a match or join'),
 ('frame-negative-accepted', '|| double.IsInfinity(frameStart.Value) || frameStart.Value < 0.0',
  '|| double.IsInfinity(frameStart.Value)', 'negative frame time cannot certify a match or join'),
 ('frame-after-row-accepted', '|| frameStart.Value > row.StartSeconds);', '|| frameStart.Value > double.MaxValue);',
  'after row frame time cannot certify a match or join'),
 ('invalid-frame-still-scoped', 'FrameGroup = frameStart.HasValue && !invalidFrame', 'FrameGroup = frameStart.HasValue',
  'NaN frame time cannot certify a match or join'),
 ('unrecognized-frame-tag', '[uncertain: decoder frame start=', '[ignored: decoder frame start=',
  'NaN frame time cannot certify a match or join'),
 ('open-end-flattened', 'if (row.EndSeconds > row.StartSeconds)',
  'if (row.EndSeconds > row.StartSeconds && !double.IsInfinity(row.EndSeconds))',
  '+Infinity end is visible but not searchable, scoped'),
]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve(); rsp = core / 'OcsFFT.Core.rsp'; dll = core / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file(): p.error('fresh compiled Core and response file required')
    response = rsp.read_text(); text = SOURCE.read_text(encoding='utf-8-sig'); out.mkdir(parents=True)
    def run(case):
        name, old, new, witness = case
        if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous anchor')
        sub = out / name; sub.mkdir(); src = sub / SOURCE.name; src.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        anchor = '"' + str(SOURCE) + '"'; dst = '"' + str(dll) + '"'; target = sub / dll.name
        if response.count(anchor) != 1 or response.count(dst) != 1: raise RuntimeError(name + ': stale response')
        (sub / 'core.rsp').write_text(response.replace(anchor, '"' + str(src) + '"', 1).replace(dst, '"' + str(target) + '"', 1))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(sub / 'core.rsp')], cwd=ROOT, capture_output=True, text=True, timeout=150)
        (sub / 'build.log').write_text(build.stdout + build.stderr)
        if build.returncode or not target.is_file(): raise RuntimeError(name + ': compile failed; not a catch\n' + build.stdout + build.stderr)
        test = subprocess.run([sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
            '--runtime-dir', str(a.runtime_dir), '--core-dir', str(sub), '--out', str(sub / 'test')], cwd=ROOT, capture_output=True, text=True, timeout=100)
        (sub / 'result.log').write_text(test.stdout + test.stderr)
        if test.returncode != 1 or '[FAIL] ' + witness not in test.stdout:
            raise RuntimeError(name + ': named failure not observed\n' + test.stdout + test.stderr)
        print('CAUGHT ' + name, flush=True); return name
    with ThreadPoolExecutor(max_workers=2) as pool: found = list(pool.map(run, CASES))
    print('DECODE EVENT MUTANTS: %d/%d compiled and caught by named assertions; synthetic only' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
