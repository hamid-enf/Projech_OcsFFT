#!/usr/bin/env python3
"""Run synthetic SetupHold data-integrity checks against product Core."""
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
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    out.mkdir(parents=True); dll = out / 'SetupHoldIntegrity.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'SetupHoldIntegrity.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    cmd = [str(a.dotnet), str(dll)]
    return subprocess.run(cmd, cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
