#!/usr/bin/env python3
"""Exercise actual stream rate handling with a synchronous fake device.

This does not exercise transport, WPF, physical sampling, or a real board.
"""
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
    p.add_argument('--index-overflow-diagnostic', action='store_true',
                   help='known negative diagnostic: fail on wrapped sample index or gap count')
    a = p.parse_args()
    out = a.out.resolve(); rt = a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('out must be new and outside the checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('compile Core and provide runtime')
    out.mkdir(parents=True)
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    dll = out / 'StreamRateIntegrityProbe.dll'
    entry = ['-main:IndexOverflowDiagnostic'] if a.index_overflow_diagnostic else []
    sources = [str(HERE / 'Program.cs')] + ([str(HERE / 'IndexOverflowDiagnostic.cs')] if a.index_overflow_diagnostic else [])
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-optimize+', '-warnaserror+', '-target:exe',
                    '-out:' + str(dll), '-r:' + str(core)] + entry + refs + sources,
                   cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'StreamRateIntegrityProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=240).returncode


if __name__ == '__main__':
    raise SystemExit(main())
