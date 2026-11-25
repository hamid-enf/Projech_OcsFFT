#!/usr/bin/env python3
"""Run DeepRecorder byte/hash/checkpoint oracle against an actual compiled Core DLL.
Compile Core first with tools/net472_compile_probe.py. No WPF or hardware.
"""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, required=True, type=Path)
    a = p.parse_args()
    rt, core, out = a.runtime_dir.resolve(), a.core_dir.resolve(), a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('out must be outside the checkout')
    if not rt.name.startswith('3.1.') or not (core / 'Enf.OcsFFT.Core.dll').is_file():
        p.error('need a .NET Core 3.1 runtime and a freshly compiled Core DLL')
    if out.exists(): p.error('out must not already exist')
    out.mkdir(parents=True)
    dll = out / 'DeepRecorderProbe.dll'
    refs = ['-r:' + str(path) for path in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll),
                    '-r:' + str(core / 'Enf.OcsFFT.Core.dll'), str(ROOT / 'tools/DeepRecorderProbe/Program.cs')] + refs,
                   cwd=ROOT, check=True)
    (out / 'DeepRecorderProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    # Resolve the product assembly from a local copy, not any old workspace binary.
    import shutil
    shutil.copyfile(core / 'Enf.OcsFFT.Core.dll', out / 'Enf.OcsFFT.Core.dll')
    subprocess.run([str(a.dotnet), str(dll), str(out / 'data')], cwd=ROOT, check=True)


if __name__ == '__main__':
    main()
