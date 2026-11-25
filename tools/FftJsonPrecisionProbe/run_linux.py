#!/usr/bin/env python3
"""Run product FFT export against strict JSON + a Framework-number model."""
import argparse, json, shutil, subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+f,type=Path,required=True)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve(); core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
    if out==ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file(): p.error('compile current Core first')
    out.mkdir(parents=True); dll=out/'FftJsonPrecision.dll'
    refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+',
        '-target:exe','-out:'+str(dll),'-r:'+str(core)]+refs+[str(Path(__file__).with_name('Program.cs'))],cwd=ROOT,check=True)
    shutil.copyfile(core,out/core.name)
    (out/'FftJsonPrecision.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=ROOT).returncode
if __name__=='__main__': raise SystemExit(main())
