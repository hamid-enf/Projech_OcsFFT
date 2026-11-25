#!/usr/bin/env python3
"""Exercise extracted real Measurement reference logic and real hub on synthetic feeds."""
import argparse, json, shutil, subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
def block(text, signature):
    start=text.index(signature); opening=text.index('{', start); depth=0
    for i in range(opening,len(text)):
        if text[i]=='{': depth+=1
        elif text[i]=='}':
            depth-=1
            if depth==0:return text[start:i+1]
    raise ValueError('unclosed '+signature)
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+arg,type=Path,required=True)
    p.add_argument('--source',type=Path)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve(); core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
    if out==ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file(): p.error('compile Core first')
    source=(a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
    method='\n'.join(block(source, signature) for signature in (
        'private double[] ResolveReferenceWave()', 'private bool TryCaptureFromScopeTap('))
    template=(Path(__file__).parent/'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_PRODUCT_METHOD')!=1:raise ValueError('bad insertion point')
    out.mkdir(parents=True); src=out/'ActualReference.cs'; src.write_text(template.replace('// INSERT_PRODUCT_METHOD',method))
    dll=out/'MeasurementReference.dll'; refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3',
        '-warnaserror+','-target:exe','-out:'+str(dll),'-r:'+str(core)]+refs+[
        str(src),str(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs')],cwd=ROOT,check=True)
    shutil.copyfile(core,out/core.name)
    (out/'MeasurementReference.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=ROOT).returncode
if __name__=='__main__':raise SystemExit(main())
