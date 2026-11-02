#!/usr/bin/env python3
"""Run DAC clock boundary and register-factor oracle against a fresh Core DLL."""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    modes = p.add_mutually_exclusive_group()
    modes.add_argument('--benchmark', action='store_true', help='synthetic selector timing')
    modes.add_argument('--emit-oracle', action='store_true', help='emit candidates for independent exact-rational oracle')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide a runtime first')
    out.mkdir(parents=True); dll = out / 'DacClock.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'DacClock.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    mode = ['--benchmark'] if a.benchmark else (['--emit-oracle'] if a.emit_oracle else [])
    return subprocess.run([str(a.dotnet), str(dll)] + mode, cwd=out).returncode


if __name__ == '__main__':
    raise SystemExit(main())
