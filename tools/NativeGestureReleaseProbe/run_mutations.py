#!/usr/bin/env python3
"""Run compilable Native handler mutants and require named behavioral failures."""
import argparse, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native'
NAMES = ['NativeTrace.cs', 'NativeViewport.cs', 'NativeGestureMath.cs', 'NativeAxisTicks.cs',
         'NativeTimeTicks.cs', 'NativeFrequencyTicks.cs', 'NativeHeatmap.cs', 'NativeHeatmapSurface.cs',
         'NativeHeatmapSliceSurface.cs', 'NativeMesh3D.cs', 'NativeMeshSurface.cs']
CASES = []
for prefix, filename, pt in [('heat', 'NativeHeatmapSurface.cs', 'p'), ('slice', 'NativeHeatmapSliceSurface.cs', 'p'), ('mesh', 'NativeMeshSurface.cs', 'point')]:
    cmp = 'if (%s.X != _lastGestureX || %s.Y != _lastGestureY)' % (pt, pt)
    CASES += [
      (prefix + '-ignore-release', filename, '                ApplyGesturePosition(%s);' % pt,
       '                /* final position deliberately ignored */', prefix + ' release-only left pan uses both final coordinates'),
      (prefix + '-require-two-axis-change', filename, cmp,
       'if (%s.X != _lastGestureX && %s.Y != _lastGestureY)' % (pt, pt), prefix + ' final single-axis movement is applied'),
      (prefix + '-duplicate-release', filename, cmp, 'if (true)', prefix + ' equal move and release publish navigation only once'),
      (prefix + '-cancel-replacement', filename, 'if (!_pressed || generation != _gestureGeneration)',
       'if (!_pressed || (generation == ulong.MaxValue && _gestureGeneration == 0UL))', prefix + ' final callback replacement does not cancel new gesture'),
      (prefix + '-overwrite-replacement-last', filename, 'if (_pressed && generation == _gestureGeneration)',
       'if (_pressed && (generation == _gestureGeneration || generation != _gestureGeneration))',
       prefix + ' move callback does not overwrite the new gesture position'),
      (prefix + '-raise-drag-threshold', filename, 'if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3)',
       'if (Math.Abs(dx) > 30 || Math.Abs(dy) > 30)', prefix + ' four-pixel release is a drag' + (', not a click' if prefix == 'heat' else '')),
    ]
CASES += [
 ('heat-no-vertical-pan', 'NativeHeatmapSurface.cs', 'dy / _pressPlot.Height * _pressView.YSpan, out next)',
  '0.0, out next)', 'heat release-only left pan uses both final coordinates'),
 ('slice-no-vertical-pan', 'NativeHeatmapSliceSurface.cs', 'dy / _pressPlot.Height * _pressView.YSpan, out next)',
  '0.0, out next)', 'slice release-only left pan uses both final coordinates'),
 ('mesh-no-vertical-pan', 'NativeMeshSurface.cs', 'dx / _pressPlot.Width, dy / _pressPlot.Height, out next)',
  'dx / _pressPlot.Width, 0.0, out next)', 'mesh release-only left pan uses both final coordinates'),
 ('heat-stale-click', 'NativeHeatmapSurface.cs', 'completed != _gestureGeneration || !ReferenceEquals(data, _data)',
  '(completed == 0UL && _gestureGeneration == 1UL) || !ReferenceEquals(data, _data)', 'heat lost-capture callback fit prevents stale click'),
 ('mesh-stale-pick', 'NativeMeshSurface.cs', 'completed != _gestureGeneration || !ReferenceEquals(mesh, _mesh)',
  '(completed == 0UL && _gestureGeneration == 1UL) || !ReferenceEquals(mesh, _mesh)', 'mesh lost-capture drag-mode change prevents stale pick'),
 ('mesh-hidden-pick', 'NativeMeshSurface.cs', 'showVertices != _showVertices || showAxes != _showAxes',
  '(showVertices != _showVertices && showVertices && !showVertices) || showAxes != _showAxes', 'mesh hiding vertices during release prevents stale pick'),
 ('mesh-axes-pick', 'NativeMeshSurface.cs', 'showVertices != _showVertices || showAxes != _showAxes',
  'showVertices != _showVertices || (showAxes != _showAxes && showAxes && !showAxes)', 'mesh changing axes during release prevents stale pick'),
]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    def run(case):
        name, filename, old, new, witness = case
        folder = out / name; sources = folder / 'source'; sources.mkdir(parents=True)
        for n in NAMES: shutil.copyfile(NATIVE / n, sources / n)
        target = sources / filename; original = target.read_text(encoding='utf-8-sig')
        if original.count(old) != 1: raise RuntimeError(name + ': missing or ambiguous anchor')
        target.write_text(original.replace(old, new, 1), encoding='utf-8-sig')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(a.runtime_dir), '--source-dir', str(sources), '--out', str(folder / 'test')]
        result = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, timeout=100)
        (folder / 'result.log').write_text(result.stdout + result.stderr)
        if result.returncode != 1 or '[FAIL] ' + witness not in result.stdout:
            raise RuntimeError(name + ': named behavioral failure not observed; compiler failures do not count\n' + result.stdout + result.stderr)
        print('CAUGHT ' + name, flush=True); return name
    with ThreadPoolExecutor(max_workers=2) as pool: found = list(pool.map(run, CASES))
    print('NATIVE RELEASE MUTANTS: %d/%d compiled and caught by named assertions; fake WPF' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
