#!/usr/bin/env python3
"""Execute actual MaxPerf toggle handlers using fake UI/board controls."""
import argparse
import json
from pathlib import Path
import subprocess
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'

def method(text, marker):
    at=text.find(marker)
    if at<0: raise RuntimeError('missing method: '+marker)
    op=text.index('{',at); depth=0
    for i in range(op,len(text)):
        if text[i]=='{': depth+=1
        elif text[i]=='}':
            depth-=1
            if depth==0:return text[at:i+1]
    raise RuntimeError('unclosed method: '+marker)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
    p.add_argument('--ui-source',type=Path,default=UI); a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    source=a.ui_source.read_text(encoding='utf-8-sig')
    markers=['        private bool TryApplyHardwareMaxPerf(', '        private void OnMaxPerfChecked(', '        private void OnMaxPerfUnchecked(']
    if '        private static void HoldMaxPerfInstruments(' in source:markers.append('        private static void HoldMaxPerfInstruments(')
    if '        private bool MayReleaseMaxPerfOnClose(' in source:markers.append('        private bool MayReleaseMaxPerfOnClose(')
    extracted='\n'.join(method(source,m) for m in markers)
    if '        private bool MayReleaseMaxPerfOnClose(' not in source:
        # R523's close handler did exactly this inline, with unconditional
        # release afterwards. Verify its source before using the old wrapper.
        close=method(source,'        private void OnAnalyzerClosed(')
        if ('TryApplyHardwareMaxPerf(false, out hwNote);' not in close
                or 'ReleaseAllHeld();' not in close):
            raise RuntimeError('old close-handler baseline not recognized')
        extracted += '''\n        private bool MayReleaseMaxPerfOnClose(Enf.OcsFFT.Transport.EnfDevice closingDev)
        { if (IsMaxPerfActive() || (closingDev != null && closingDev.IsLogicMaxPerfActive))
          { string hwNote; TryApplyHardwareMaxPerf(false, out hwNote); } return true; }'''
        print('baseline close wrapper models the checked original inline close behavior',flush=True)
    out.mkdir(parents=True); generated=out/'ProductHandlers.cs'; exe=out/'MaxPerfUi.dll'
    generated.write_text('using System; using System.Globalization;\nnamespace Enf.OcsFFT.App.Views { public partial class LogicAnalyzerWindow {\n'+extracted+'\n}}\n')
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+', '-target:exe','-out:'+str(exe)]
    cmd+=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]+[str(HERE/'UiFixture.cs'),str(generated)]
    subprocess.run(cmd,cwd=ROOT,check=True)
    (out/'MaxPerfUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(exe)],cwd=out,timeout=30).returncode
if __name__=='__main__':raise SystemExit(main())
