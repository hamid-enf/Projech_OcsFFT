#!/usr/bin/env python3
"""Extract the actual level handler and test it with fake fields, not WPF."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'

def method(text):
    marker='        private void UpdateOutputLevelText('
    pos=text.find(marker)
    if pos<0: raise RuntimeError('required product handler missing')
    opening=text.find('{',pos); depth=0
    for i in range(opening,len(text)):
        if text[i]=='{': depth+=1
        elif text[i]=='}':
            depth-=1
            if depth==0: return text[pos:i+1]
    raise RuntimeError('unterminated product handler')

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+f,type=Path,required=True)
    p.add_argument('--ui-source',type=Path,default=UI)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve(); core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('compiled Core and runtime required')
    body=method(a.ui_source.read_text(encoding='utf-8-sig')); out.mkdir(parents=True)
    src=out/'ActualHandler.cs'; dll=out/'SignalLevelUi.dll'
    src.write_text('using System; using System.Globalization; using Enf.OcsFFT.Core.Signals; using Enf.OcsFFT.Core.Units;\n'
        +'namespace Enf.OcsFFT.App.Views { public partial class SignalLabWindow {\n'+body+'\n}}\n')
    refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+',
        '-target:exe','-out:'+str(dll),'-r:'+str(core)]+refs+[str(HERE/'UiStub.cs'),str(HERE/'UiProgram.cs'),str(src)],cwd=ROOT,check=True)
    shutil.copyfile(core,out/core.name)
    (out/'SignalLevelUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=60).returncode
if __name__=='__main__': raise SystemExit(main())
