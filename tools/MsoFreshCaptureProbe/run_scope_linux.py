#!/usr/bin/env python3
"""Run selected real Scope producer methods + real hub with synthetic surroundings.

Uses a current Core and .NET Core 3.1. Not a WPF, Windows or hardware test.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
from check_scope_producer import generated_source
ROOT = Path(__file__).resolve().parents[2]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file(): p.error('compile current Core first')
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('requires .NET Core 3.1 runtime')
    out.mkdir(parents=True); src = out / 'ScopeProducer.cs'; src.write_text(generated_source(), encoding='utf-8')
    exe = out / 'ScopeProducer.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-define:SCOPE_PRODUCER_STANDALONE', '-warnaserror+', '-nowarn:0414', '-target:exe', '-out:' + str(exe),
        '-r:' + str(core)] + refs + [str(src), str(ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ScopeProducer.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
    subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)
if __name__ == '__main__': main()
