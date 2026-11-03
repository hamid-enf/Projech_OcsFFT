#!/usr/bin/env python3
"""Compile the actual single-source error handler against fake UI controls."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
def method(text):
 marker='        private bool TryGenerateSingleChunk('
 pos=text.find(marker)
 if pos<0:raise RuntimeError('actual single-source handler missing')
 op=text.find('{',pos);depth=0
 for i in range(op,len(text)):
  if text[i]=='{':depth+=1
  elif text[i]=='}':
   depth-=1
   if depth==0:return text[pos:i+1]
 raise RuntimeError('unterminated handler')
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
 p.add_argument('--ui-source',type=Path,default=UI);a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll';rt=a.runtime_dir.resolve()
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('Core/runtime missing')
 part=method(a.ui_source.read_text(encoding='utf-8-sig'));out.mkdir(parents=True);src=out/'ProductHandler.cs';dll=out/'SequenceUi.dll'
 src.write_text('using System; using Enf.OcsFFT.Core.Signals;\nnamespace Enf.OcsFFT.App.Views { public partial class SignalLabWindow {\n'+part+'\n}}\n')
 cmd=[str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+', '-out:'+str(dll),'-r:'+str(core)]
 cmd+=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]+[str(HERE/'UiFixture.cs'),str(src)]
 subprocess.run(cmd,cwd=ROOT,check=True);shutil.copyfile(core,out/core.name)
 (out/'SequenceUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
 return subprocess.run([str(a.dotnet),str(dll)],cwd=out).returncode
if __name__=='__main__':raise SystemExit(main())
