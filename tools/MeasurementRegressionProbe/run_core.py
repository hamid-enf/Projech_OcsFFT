#!/usr/bin/env python3
"""Run the analytical pulse-state fixtures on a freshly compiled Core DLL."""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser(description=__doc__)
for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
    p.add_argument('--' + flag, type=Path, required=True)
a = p.parse_args()
out = a.out.resolve()
if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
if not core.is_file(): p.error('compile Core first')
out.mkdir(parents=True)
exe = out / 'MeasurementCoreFixtures.exe'
refs = ['-r:' + str(a.refs / (name + '.dll')) for name in ('mscorlib', 'System', 'System.Core')]
subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
    '-warnaserror+', '-target:exe', '-out:' + str(exe), '-r:' + str(core),
    str(ROOT / 'tools/MeasurementRegressionProbe/CoreFixtures.cs')] + refs, cwd=ROOT, check=True)
shutil.copyfile(core, out / core.name)
(out / 'MeasurementCoreFixtures.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
    'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}) + '\n')
subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)
