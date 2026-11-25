#!/usr/bin/env python3
"""Compile the actual MSO math engine and independent calculus oracle on Linux."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
    p.add_argument('--core-source',type=Path)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    core=a.core_source or ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs'
    refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    dll=out/'MsoPhysicalMath.dll'
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+', '-langversion:7.3',
                    '-warnaserror+', '-target:exe','-out:'+str(dll)] + refs + [str(core),str(HERE/'Program.cs')],cwd=ROOT,check=True)
    (out/'MsoPhysicalMath.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=90).returncode


if __name__=='__main__': sys.exit(main())
