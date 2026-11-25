#!/usr/bin/env python3
"""Run real Core sideband scans against independent full-rate synthetic tones.

The reference spectra are full-rate direct DFTs; no hardware or WPF is used.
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
    group = p.add_mutually_exclusive_group()
    group.add_argument('--benchmark', action='store_true', help='synthetic maximum-depth host timing only')
    group.add_argument('--long-fallback', action='store_true', help='also test a record above the FFT memory cap')
    a = p.parse_args()
    out = a.out.resolve(); rt = a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('out must be new and outside the checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('compile Core and provide runtime')
    out.mkdir(parents=True)
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    dll = out / 'MsoSidebandIntegrityProbe.dll'
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-optimize+', '-warnaserror+', '-target:exe',
                    '-out:' + str(dll), '-r:' + str(core)] + refs + [str(HERE / 'Program.cs')],
                   cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MsoSidebandIntegrityProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    option = ['--benchmark'] if a.benchmark else (['--long-fallback'] if a.long_fallback else [])
    return subprocess.run([str(a.dotnet), str(dll)] + option, cwd=out, timeout=240).returncode


if __name__ == '__main__':
    raise SystemExit(main())
