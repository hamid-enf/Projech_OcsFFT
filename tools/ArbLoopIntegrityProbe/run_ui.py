#!/usr/bin/env python3
"""Run actual Arb Editor resample/smooth handlers with synthetic controls."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def extract(text,name):
 start=text.index('private void '+name+'(');openbrace=text.index('{',start);depth=0
 for i in range(openbrace,len(text)):
  if text[i]=='{':depth+=1
  elif text[i]=='}':
   depth-=1
   if not depth:return text[start:i+1]
 raise ValueError('unclosed '+name)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for k in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+k,type=Path,required=True)
 p.add_argument('--source',type=Path)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
 if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside checkout')
 if not core.is_file():p.error('compile Core first')
 src=(a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs').read_text(encoding='utf-8-sig')
 template=(Path(__file__).parent/'UiHarness.cs').read_text();out.mkdir(parents=True)
 text=template.replace('// INSERT_REAL_HANDLERS','\n'.join(extract(src,n) for n in ('OnOpResample','OnSmooth')))
 gen=out/'ActualHandlers.cs';gen.write_text(text);exe=out/'ArbLoopUiProbe.dll'
 refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
 subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(core),str(gen)]+refs,check=True,cwd=ROOT)
 shutil.copyfile(core,out/core.name);(out/'ArbLoopUiProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}})+'\n')
 return subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT).returncode
if __name__=='__main__':raise SystemExit(main())
