#!/usr/bin/env python3
"""Run native digital cursor snap oracle and a non-gating synthetic microbenchmark."""
import argparse
import json
import subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
    p.add_argument('--source-dir',type=Path,help='isolated mutated Native chart sources')
    a=p.parse_args();out=a.out.resolve();rt=a.runtime_dir.resolve()
    if out==ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not (rt/'System.Private.CoreLib.dll').is_file():p.error('runtime directory is missing')
    out.mkdir(parents=True);dll=out/'NativeEdgeSearch.dll'
    refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    chart=a.source_dir.resolve() if a.source_dir else ROOT/'OcsFFT_Solution/src/OcsFFT.Charting.Native'
    src=[HERE/'Program.cs',chart/'NativeTrace.cs',chart/'NativeDigitalEdges.cs']
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+',
        '-out:'+str(dll)]+refs+list(map(str,src)),cwd=ROOT,check=True)
    (out/'NativeEdgeSearch.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=180).returncode
if __name__=='__main__': raise SystemExit(main())
