#!/usr/bin/env python3
"""Probe real Core DLL with independent periodic and window oracles."""
import argparse,json,shutil,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for k in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+k,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
 if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside checkout')
 if not core.is_file():p.error('compile Core first')
 out.mkdir(parents=True); exe=out/'ArbLoopIntegrityProbe.dll'
 refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
 subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(core),str(Path(__file__).parent/'Program.cs')]+refs,check=True,cwd=ROOT)
 shutil.copyfile(core,out/core.name)
 (out/'ArbLoopIntegrityProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}})+'\n')
 return subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT).returncode
if __name__=='__main__':raise SystemExit(main())
