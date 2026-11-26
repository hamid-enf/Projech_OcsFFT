#!/usr/bin/env python3
"""Exercise real EnfDevice profile decoding with a synthetic board, not Windows/MCU."""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + name, required=True, type=Path)
    a = p.parse_args()
    out, rt, product = a.out.resolve(), a.runtime_dir.resolve(), a.core_dir.resolve()
    dlls = [product / ('Enf.OcsFFT.' + n + '.dll') for n in ('Core', 'Transport')]
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not all(f.is_file() for f in dlls) or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('current product DLLs and runtime required')
    out.mkdir(parents=True)
    refs = ['-r:' + str(f) for f in sorted(rt.glob('*.dll'))] + ['-r:' + str(f) for f in dlls]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(out / 'ProfileProbe.dll')] + refs
                   + [str(HERE / 'Program.cs'), str(ROOT / 'tools/AdcHandshakeProbe/Board.cs')], cwd=ROOT, check=True)
    for f in dlls: shutil.copyfile(f, out / f.name)
    (out / 'ProfileProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(out / 'ProfileProbe.dll'), str(out / 'log')], cwd=ROOT, timeout=30).returncode


if __name__ == '__main__':
    raise SystemExit(main())
