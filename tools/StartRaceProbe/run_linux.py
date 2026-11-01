#!/usr/bin/env python3
"""Run a synthetic START interleaving against real Framework-compiled product DLLs.

First compile with tools/net472_compile_probe.py or tools/EncoderSafetyProbe/run_linux.py.
Use --expect-known-race to record the current defect; the default conservation
assertion is deliberately RED until the production transport is fixed.
No Windows or hardware execution is implied.
"""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--'+flag, type=Path, required=True)
    p.add_argument('--expect-known-race', action='store_true')
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('--out must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    exe = out/'StartRaceProbe.exe'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe', '-out:'+str(exe)]
    cmd += ['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib','System','System.Core')]
    cmd += ['-r:'+str(out/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core','Transport')]
    cmd.append(str(ROOT/'tools/StartRaceProbe/Program.cs'))
    subprocess.run(cmd, check=True, cwd=ROOT)
    (out/'StartRaceProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    return subprocess.run([str(a.dotnet), str(exe)] + (['--expect-known-race'] if a.expect_known_race else []), cwd=ROOT).returncode

if __name__ == '__main__': sys.exit(main())
