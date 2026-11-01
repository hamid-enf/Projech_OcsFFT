#!/usr/bin/env python3
"""Run report SPI vectors and independent checks against the compiled product Core.

The test is synthetic; it does not exercise WPF, real firmware, or a board.
The four supplied vectors are internal round-trips, not standards certification.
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
    a = p.parse_args(); out = a.out.resolve(); runtime = a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('out must be a new directory outside the checkout')
    if not core.is_file() or not (runtime / 'System.Private.CoreLib.dll').is_file():
        p.error('compile Core first and supply a runtime directory')
    out.mkdir(parents=True)
    dll = out / 'SpiAuditProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll),
                    '-r:' + str(core)] + refs + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'SpiAuditProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll), str(HERE / 'report_vectors.json')], cwd=ROOT).returncode


if __name__ == '__main__':
    raise SystemExit(main())
