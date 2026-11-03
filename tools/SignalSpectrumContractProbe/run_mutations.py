#!/usr/bin/env python3
"""Compile isolated spectrum mutants and require the named failure."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
CORE = ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
SPEC = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SpectrumSynthesizer.cs'
CASES = (
    ('frequency-nan', SPEC, 'double.IsNaN(freqsHz[k]) || ', '', 'NaN frequency refused'),
    ('amplitude-nan', SPEC, 'double.IsNaN(amps[k]) || ', '', 'NaN amplitude refused'),
    ('amplitude-inf', SPEC, 'double.IsInfinity(amps[k]) || ', '', 'positive infinite amplitude refused'),
    ('phase-nan', SPEC, 'double.IsNaN(phasesDeg[k]) || ', '', 'NaN phase refused'),
    ('phase-inf', SPEC, ' || double.IsInfinity(phasesDeg[k])', '', 'infinite phase refused'),
    ('sum-bound', SPEC, 'if (double.IsInfinity(amplitudeBound))', 'if (amplitudeBound < 0)', 'finite amplitude sum overflow refused'),
    ('rate-overflow', SPEC, 'twoPi * (freqsHz[k] / sampleRateHz)', 'twoPi * freqsHz[k] / sampleRateHz', 'very large finite rate and phase do not overflow intermediates'),
    ('phase-overflow', SPEC, '(phasesDeg[k] % 360.0) * Math.PI / 180.0', 'phasesDeg[k] * Math.PI / 180.0', 'very large finite rate and phase do not overflow intermediates'),
)

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','core-dir','out'):
        p.add_argument('--'+flag, type=Path, required=True)
    a=p.parse_args(); out=a.out.resolve(); core=a.core_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    rsp=core/'OcsFFT.Core.rsp'; dll=core/'Enf.OcsFFT.Core.dll'
    if not rsp.is_file() or not dll.is_file(): p.error('current Core DLL and response file required')
    response=rsp.read_text(); out.mkdir(parents=True)
    def run(case):
        name,src,old,new,expected=case; text=src.read_text(encoding='utf-8-sig')
        if text.count(old)!=1: raise RuntimeError(name+': missing or ambiguous anchor')
        sub=out/name; sub.mkdir(); mutant=sub/src.name
        mutant.write_text(text.replace(old,new,1),encoding='utf-8-sig')
        oldsrc='"'+str(src)+'"'; oldout='"'+str(dll)+'"'; target=sub/dll.name
        if response.count(oldsrc)!=1 or response.count(oldout)!=1: raise RuntimeError(name+': stale response paths')
        newrsp=sub/'core.rsp'; newrsp.write_text(response.replace(oldsrc,'"'+str(mutant)+'"',1).replace(oldout,'"'+str(target)+'"',1))
        build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(newrsp)],cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'build.log').write_text(build.stdout+build.stderr)
        if build.returncode or not target.exists(): raise RuntimeError(name+': mutant failed to compile, not caught')
        cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
             '--runtime-dir',str(a.runtime_dir),'--core-dir',str(sub),'--out',str(sub/'test')]
        result=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'result.log').write_text(result.stdout+result.stderr)
        if result.returncode!=1 or '[FAIL] '+expected not in result.stdout:
            raise RuntimeError(name+': required assertion not caught')
        return name
    with ThreadPoolExecutor(max_workers=2) as pool: found=list(pool.map(run,CASES))
    for name in found: print('CAUGHT: '+name)
    print('SPECTRUM MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
    return 0

if __name__=='__main__': raise SystemExit(main())
