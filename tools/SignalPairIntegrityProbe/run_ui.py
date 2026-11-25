#!/usr/bin/env python3
"""Extract actual Signal Lab handlers and exercise them with fake UI types."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'

def method(text,name):
    marker='        private void '+name+'('
    pos=text.find(marker)
    if pos<0: return None
    op=text.find('{',pos); depth=0
    for i in range(op,len(text)):
        if text[i]=='{': depth+=1
        elif text[i]=='}':
            depth-=1
            if depth==0: return text[pos:i+1]
    raise RuntimeError('unterminated '+name)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+key,type=Path,required=True)
    p.add_argument('--ui-source',type=Path,default=UI)
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll';rt=a.runtime_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('missing Core/runtime')
    text=a.ui_source.read_text(encoding='utf-8-sig'); names=['OnXyToggle','RenderRetainedPlayedFrame','OnChartViewModeChanged']
    parts=[method(text,n) for n in names]
    if any(x is None for x in parts): raise RuntimeError('required UI handler missing')
    old=method(text,'EnsureRetainedChannelBSynthesized')
    if old: parts.append(old)
    out.mkdir(parents=True);src=out/'ProductHandlers.cs';dll=out/'PairUi.dll'
    src.write_text('using System; using Enf.OcsFFT.Core.Signals;\nnamespace Enf.OcsFFT.App.Views { public partial class SignalLabWindow {\n'+'\n'.join(parts)+'\n}}\n')
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+', '-out:'+str(dll),'-r:'+str(core)]
    cmd+=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]+[str(HERE/'UiStub.cs'),str(HERE/'UiProgram.cs'),str(src)]
    subprocess.run(cmd,cwd=ROOT,check=True);shutil.copyfile(core,out/core.name)
    (out/'PairUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out).returncode
if __name__=='__main__':raise SystemExit(main())
