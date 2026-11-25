#!/usr/bin/env python3
"""Run actual Scope auto-trim event handler with fake surrounding UI and real Core."""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--source', type=Path, help='isolated mutated Scope source')
    p.add_argument('--isolate-device-identity', action='store_true',
                   help='mutation control: stub preconditions to test the handler identity guard in isolation')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    source = (a.source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    signatures = ['private void OnAutoTrimPa4FromCh1(']
    if not a.isolate_device_identity and 'private bool TryAutoTrimPa4Preconditions(' in source:
        signatures.insert(0, 'private bool TryAutoTrimPa4Preconditions(')
    method = '\n'.join(extract_method(source, signature) for signature in signatures)
    if a.isolate_device_identity:
        method = 'private bool TryAutoTrimPa4Preconditions(out string reason) { reason = null; return true; }\n' + method
    template = (HERE / 'Harness.cs').read_text(encoding='utf8')
    if template.count('// INSERT_METHOD') != 1: raise ValueError('missing insertion marker')
    out.mkdir(parents=True); harness = out / 'ScopeAutoTrim.cs'; harness.write_text(template.replace('// INSERT_METHOD', method))
    dll = out / 'ScopeAutoTrim.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(harness)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ScopeAutoTrim.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    option = ['--isolate-device-identity'] if a.isolate_device_identity else []
    return subprocess.run([str(a.dotnet), str(dll)] + option, cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
