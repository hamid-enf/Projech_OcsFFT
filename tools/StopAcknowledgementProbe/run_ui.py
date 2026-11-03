#!/usr/bin/env python3
"""Run actual Scope run-identity guard with fake fields; not WPF."""
import argparse,json,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
    a=p.parse_args();out=a.out.resolve();rt=a.runtime_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    source=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    method=extract_method(source,'private bool CanApplyTeardownHint(')
    template=(HERE/'UiHarness.cs').read_text();assert template.count('// INSERT_METHOD')==1
    out.mkdir(parents=True);src=out/'ActualGuard.cs';src.write_text(template.replace('// INSERT_METHOD',method));exe=out/'StopUi.dll'
    refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+',
                    '-out:'+str(exe)]+refs+[str(src)],cwd=ROOT,check=True)
    (out/'StopUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(exe)],cwd=out,timeout=30).returncode
if __name__=='__main__':raise SystemExit(main())
