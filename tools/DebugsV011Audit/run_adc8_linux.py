#!/usr/bin/env python3
"""Run the synthetic 8-bit DeviceFrame scale diagnostic against product DLLs.

Compile the current source first with tools/net472_compile_probe.py. Returns
1 for a synthetic-fixture mismatch, 2 for a setup/build error, or 0 when all controls
and comparisons pass. This is not a Windows, board or firmware test.
"""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        ap.add_argument('--' + name, required=True, type=Path)
    args = ap.parse_args()
    out = args.out.resolve()
    core = args.core_dir.resolve()
    refs = args.refs.resolve()
    dotnet, csc = args.dotnet.resolve(), args.csc.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    if not dotnet.is_file() or not csc.is_file():
        ap.error('dotnet and csc must exist')
    dlls = ['Enf.OcsFFT.Core.dll', 'Enf.OcsFFT.Transport.dll']
    if not all((core / name).is_file() for name in dlls):
        ap.error('core-dir must contain freshly compiled Core and Transport DLLs')
    if not all((refs / (name + '.dll')).is_file() for name in ('mscorlib', 'System', 'System.Core')):
        ap.error('refs must be the .NET Framework 4.7.2 reference directory')
    out.mkdir(parents=True)
    for name in dlls:
        shutil.copy2(core / name, out / name)
    exe = out / 'Adc8BitDiagnostic.exe'
    cmd = [str(dotnet), str(csc), '-nologo', '-noconfig',
           '-nostdlib+', '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(exe)]
    cmd += ['-r:' + str(refs / (name + '.dll')) for name in ('mscorlib', 'System', 'System.Core')]
    cmd += ['-r:' + str(out / name) for name in dlls]
    cmd += [str(HERE / 'Adc8BitDiagnostic.cs')]
    try:
        result = subprocess.run(cmd, cwd=ROOT)
        if result.returncode or not exe.is_file():
            return 2
        (out / 'Adc8BitDiagnostic.runtimeconfig.json').write_text(json.dumps({
            'runtimeOptions': {'tfm': 'netcoreapp3.1',
                               'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}
        }) + '\n', encoding='utf-8')
        result = subprocess.run([str(dotnet), str(exe)], cwd=ROOT, text=True,
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    except OSError as exc:
        print('DIAGNOSTIC SETUP FAILED: ' + str(exc), file=sys.stderr)
        return 2
    sys.stdout.write(result.stdout)
    sys.stderr.write(result.stderr)
    marker = 'Real EnfDevice + synthetic fake board/frames; no physical device or firmware run.'
    if result.returncode in (0, 1) and marker in result.stdout:
        return result.returncode
    if result.returncode != 2:
        print('DIAGNOSTIC SETUP FAILED: runtime exited without the diagnostic marker', file=sys.stderr)
    return 2


if __name__ == '__main__':
    sys.exit(main())
