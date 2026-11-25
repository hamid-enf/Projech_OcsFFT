#!/usr/bin/env python3
"""Compare extracted Scope trigger factories with displayed-domain references."""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

METHODS = ['private double RawLevel(', 'private double RawTrigLevel(',
           'private static WaveformRule PulseWidthRule(', 'private static WaveformRule GlitchRule(',
           'private static WaveformRule TimeoutRule(', 'private static WaveformRule RuntRule(',
           'private static WaveformRule NthEdgeRule(', 'private static WaveformRule RiseFallTimeRule(',
           'private static WaveformRule EdgeRule(', 'private IStreamTrigger BuildAdvancedTrigger(',
           'private double OrientedLevel(', 'private IStreamTrigger OrientTrigger(', 'private IStreamTrigger BuildEdgeStream(']

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--source', type=Path)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve(); core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    source=(a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    template=(HERE/'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_METHODS')!=1: raise ValueError('missing method marker')
    methods='\n'.join(extract_method(source, signature) for signature in METHODS)
    out.mkdir(parents=True); harness=out/'Harness.cs'; harness.write_text(template.replace('// INSERT_METHODS',methods))
    dll=out/'ScopeInvert.dll'; refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3',
        '-target:exe','-warnaserror+','-out:'+str(dll),'-r:'+str(core)]+refs+[str(harness)],cwd=ROOT,check=True)
    shutil.copyfile(core,out/core.name)
    (out/'ScopeInvert.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=180).returncode
if __name__=='__main__': raise SystemExit(main())
