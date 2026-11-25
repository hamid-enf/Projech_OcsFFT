#!/usr/bin/env python3
"""Exercise actual Native heatmap, slice and STFT-mesh handlers with fake WPF."""
import argparse, json, subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native'
NAMES = ['NativeTrace.cs', 'NativeViewport.cs', 'NativeGestureMath.cs', 'NativeAxisTicks.cs',
         'NativeTimeTicks.cs', 'NativeFrequencyTicks.cs', 'NativeHeatmap.cs', 'NativeHeatmapSurface.cs',
         'NativeHeatmapSliceSurface.cs', 'NativeMesh3D.cs', 'NativeMeshSurface.cs']

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--source-dir', type=Path, default=NATIVE, help='optional copied Native sources for baseline/mutants')
    a = p.parse_args(); rt = a.runtime_dir.resolve(); out = a.out.resolve(); source = a.source_dir.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not (rt / 'System.Private.CoreLib.dll').is_file() or not all((source / n).is_file() for n in NAMES): p.error('runtime and all Native sources required')
    out.mkdir(parents=True); dll = out / 'NativeGestureRelease.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    files = [str(source / n) for n in NAMES] + [str(ROOT / 'tools/NativeChartWpfStubProbe/FakeWpf.cs'), str(HERE / 'Program.cs')]
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:' + str(dll)] + refs + files
    subprocess.run(cmd, cwd=ROOT, check=True)
    (out / 'NativeGestureRelease.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=90).returncode

if __name__ == '__main__': raise SystemExit(main())
