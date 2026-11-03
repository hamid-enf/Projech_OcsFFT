#!/usr/bin/env python3
"""Exercise the actual UDP pump via loopback and EnfDevice with a fake board."""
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
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); product = a.core_dir.resolve()
    dlls = [product / ('Enf.OcsFFT.' + n + '.dll') for n in ('Core', 'Transport')]
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not all(x.is_file() for x in dlls) or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core/Transport and supply runtime first')
    out.mkdir(parents=True); dll = out / 'UdpFault.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))] + ['-r:' + str(x) for x in dlls]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll)] + refs
                   + [str(HERE / 'Program.cs'), str(ROOT / 'tools/AdcHandshakeProbe/Board.cs')], cwd=ROOT, check=True)
    for x in dlls: shutil.copyfile(x, out / x.name)
    (out / 'UdpFault.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=30).returncode

if __name__ == '__main__':
    raise SystemExit(main())
