#!/usr/bin/env python3
"""Compile real editor handlers with fake controls and fresh product Core."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def extract(src,signature):
 start=src.index(signature);begin=src.index('{',start);depth=0
 for i in range(begin,len(src)):
  if src[i]=='{':depth+=1
  elif src[i]=='}':
   depth-=1
   if depth==0:return src[start:i+1]
 raise ValueError('unclosed '+signature)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for k in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+k,type=Path,required=True)
 p.add_argument('--source',type=Path)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
 if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside checkout')
 if not core.is_file():p.error('compile current Core first')
 src=(a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs').read_text(encoding='utf-8-sig')
 signatures=('private PointInterpolation SelectedInterpolation(', 'private void OnBuildFromPoints(', 'private void OnHardwarePlan(', 'private int ReadDacBits(', 'private static string BuildPinVoltsNote(', 'private static string BuildAuthoredRangeNote(', 'private ushort[] EncodeForPin(')
 template=(Path(__file__).parent/'UiHarness.cs').read_text();out.mkdir(parents=True)
 gen=out/'Handlers.cs';gen.write_text(template.replace('// INSERT_REAL_HANDLERS','\n'.join(extract(src,n) for n in signatures)))
 exe=out/'ArbPointPlanProbe.dll';refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
 subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(core),str(gen)]+refs,check=True,cwd=ROOT)
 shutil.copyfile(core,out/core.name);(out/'ArbPointPlanProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}})+'\n')
 return subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT).returncode
if __name__=='__main__':raise SystemExit(main())
