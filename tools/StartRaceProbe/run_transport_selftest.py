#!/usr/bin/env python3
"""Run one existing section + fake-board transport self-test, not Windows/board."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--section', default='Power & machines')
    a = p.parse_args()
    out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('--out must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    exe = out / 'ScopeTransportSelfTest.exe'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3',
           '-target:exe', '-out:' + str(exe)]
    cmd += ['-r:' + str(a.refs / (r + '.dll')) for r in ('mscorlib', 'System', 'System.Core')]
    cmd += ['-r:' + str(out / ('Enf.OcsFFT.' + r + '.dll')) for r in ('Core', 'Transport')]
    cmd += [str(ROOT / 'tools/StartRaceProbe/TransportSelfTestRunner.cs')]
    subprocess.run(cmd, check=True, cwd=ROOT)
    (out / 'ScopeTransportSelfTest.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    return subprocess.run([str(a.dotnet), str(exe), a.section], cwd=ROOT).returncode


if __name__ == '__main__':
    sys.exit(main())
