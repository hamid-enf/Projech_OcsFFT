#!/usr/bin/env python3
"""Exercise actual chart marker-group methods with synthetic annotations.

No WPF, SciChart rendering, real XAML or device behavior is exercised. Generated
sources and executable are written only to a new caller-supplied scratch path.
"""
import argparse
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--chart-source', type=Path, help='isolated chart source, e.g. a mutation')
    a = p.parse_args()
    out, runtime = a.out.resolve(), a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('out must be a new directory outside checkout')
    if not (runtime / 'System.Private.CoreLib.dll').is_file():
        p.error('runtime-dir must contain the runtime reference assemblies')
    path = a.chart_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs'
    source = path.read_text(encoding='utf-8-sig')
    signatures = (
        'private void RemoveAnnotationGroup(',
        'public void SetPointMarkers(double[] times, string[] labels)',
        'public void SetPointMarkers(string owner, double[] times, string[] labels)',
        'private void SetPointMarkersCore(',
        'public void ClearPointMarkers()',
        'public void ClearPointMarkers(string owner)',
        'public void SetRegionMarkers(',
        'public void ClearRegionMarkers()',
        'public void ClearMarkers()',
    )
    methods = '\n'.join(extract_method(source, signature) for signature in signatures)
    template = (HERE / 'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_MARKER_METHODS') != 1:
        raise ValueError('bad template marker')
    out.mkdir(parents=True)
    src = out / 'ActualMarkers.cs'
    src.write_text(template.replace('// INSERT_MARKER_METHODS', methods), encoding='utf-8')
    dll = out / 'ScopeMarkerProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:' + str(dll),
                    str(src)] + refs, cwd=ROOT, check=True)
    (out / 'ScopeMarkerProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=ROOT).returncode


if __name__ == '__main__':
    raise SystemExit(main())
