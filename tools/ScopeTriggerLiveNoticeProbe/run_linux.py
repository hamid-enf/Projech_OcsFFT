#!/usr/bin/env python3
"""Run the actual Scope live-notice handlers with stub controls, not WPF."""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        parser.add_argument('--' + flag, type=Path, required=True)
    parser.add_argument('--source', type=Path, help='isolated App copy for mutation testing')
    args = parser.parse_args()
    out = args.out.resolve()
    rt = args.runtime_dir.resolve()
    core = args.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        parser.error('out must be new and outside the source tree')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        parser.error('compile Core and provide the runtime')
    product = args.source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
    source = product.read_text(encoding='utf-8-sig')
    template = (HERE / 'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_METHODS') != 1:
        raise ValueError('expected one harness insertion point')
    methods = '\n'.join(extract_method(source, signature) for signature in (
        'private void OnChannelConfigChanged(', 'private void ApplyTriggerOptionsLive('))
    out.mkdir(parents=True)
    harness = out / 'ActualNotices.cs'
    harness.write_text(template.replace('// INSERT_METHODS', methods), encoding='utf-8')
    dll = out / 'ScopeTriggerLiveNotice.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs + [str(harness)],
                   cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ScopeTriggerLiveNotice.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(args.dotnet), str(dll)], cwd=out, timeout=60).returncode


if __name__ == '__main__':
    raise SystemExit(main())
