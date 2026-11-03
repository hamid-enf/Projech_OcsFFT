#!/usr/bin/env python3
"""Run ModulatedSignal/SignalRecipe stream regressions against compiled Core."""
import argparse, json, shutil, subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compiled Core and runtime required')
    out.mkdir(parents=True); dll = out / 'SignalModulationStream.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+',
                    '-target:exe', '-out:' + str(dll), '-r:' + str(core)] + refs + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'SignalModulationStream.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1',
        'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=60).returncode

if __name__ == '__main__': raise SystemExit(main())
