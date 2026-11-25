#!/usr/bin/env python3
"""Exercise actual MSO render/correlation/native-preview methods with fake controls.

Core is real; widgets, preview windows and board are fake. This is not WPF,
SciChart, Windows or a hardware test. Outputs must stay outside the checkout.
"""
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
    p.add_argument('--source', type=Path, help='alternate window source for mutation probes')
    p.add_argument('--native-source', type=Path, help='alternate native preview source for mutation probes')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    app = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
    source = (a.source or app / 'MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
    native = (a.native_source or app / 'MixedSignalWindow.NativeTime.cs').read_text(encoding='utf-8-sig')
    methods = [
        extract_method(source, 'private int ActiveDigitalLaneLimit('),
        extract_method(source, 'private void UpdateCorrelationBar('),
        extract_method(source, 'private void Render('),
        extract_method(native, 'private void OnNativeMsoAnalogPreview('),
        extract_method(native, 'private void OnNativeMsoDigitalPreview('),
        extract_method(native, 'private static string ShortSourceNote('),
    ]
    template = (HERE / 'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_METHODS') != 1: raise ValueError('missing harness insertion marker')
    out.mkdir(parents=True); harness = out / 'Program.cs'; harness.write_text(template.replace('// INSERT_METHODS', '\n'.join(methods)), encoding='utf-8')
    dll = out / 'MsoRenderOriginProbe.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(harness)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MsoRenderOriginProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
