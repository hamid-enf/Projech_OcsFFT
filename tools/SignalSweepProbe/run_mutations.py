#!/usr/bin/env python3
"""Compile isolated generator/recipe mutants and require the named failure."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
CORE = ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
SWEEP = CORE/'Signals/SweepGenerator.cs'
LIST = CORE/'Signals/ListSweepGenerator.cs'
RECIPE = CORE/'Signals/SignalRecipe.cs'
CASES = (
    ('sweep-fraction', SWEEP, 'if (_position >= _periodSamples) _position %= _periodSamples;',
     'if (_position >= _periodSamples) _position = 0;', 'fractional linear sweep carries remainder across loop'),
    ('sweep-exact-boundary', SWEEP, 'if (_position >= _periodSamples) _position %= _periodSamples;',
     'if (_position > _periodSamples) _position %= _periodSamples;', 'integer-period legacy waveform stays bit-identical for 40k points'),
    ('list-fraction', LIST, 'if (_position >= _loopSamples) _position %= _loopSamples;',
     'if (_position >= _loopSamples) _position = 0;', 'fractional list dwell carries remainder across full list'),
    ('sweep-zero-wave', SWEEP, 'if (_zeroPhase) chunk[i] = _dcOffset + a * Math.Sin(_phase);',
     'if (_zeroPhase) chunk[i] = _dcOffset;', 'phase-zero sweep and list follow the independent carrier recurrence'),
    ('list-zero-wave', LIST, 'if (_zeroPhase) chunk[i] = _dcOffset + a * Math.Sin(_phase);',
     'if (_zeroPhase) chunk[i] = _dcOffset;', 'phase-zero sweep and list follow the independent carrier recurrence'),
    ('legacy-default', SWEEP, 'mode, amplitudeEnd, bidirectional, false)',
     'mode, amplitudeEnd, bidirectional, true)', 'legacy constructors retain the advance-first phase'),
    ('omit-recipe-key', RECIPE, '            if (SweepZeroPhase) dict["sweep_zero_phase"] = true;\n', '',
     'sweep phase option survives recipe round-trip'),
    ('old-recipe-default', RECIPE, 'Dicts.AsBool(dict, "sweep_zero_phase", false)',
     'Dicts.AsBool(dict, "sweep_zero_phase", true)', 'old recipes without phase key retain legacy origin'),
    ('factory-list-phase', RECIPE, 'recipe.SweepListHz, null,\n                                                      recipe.SweepDwellSec, recipe.SweepAmplitudeStart,\n                                                      recipe.DcOffset, recipe.SweepZeroPhase);',
     'recipe.SweepListHz, null,\n                                                      recipe.SweepDwellSec, recipe.SweepAmplitudeStart,\n                                                      recipe.DcOffset, false);', 'factory passes phase option to linear exponential list and step'),
    ('overflowing-ratio', SWEEP,
     'f = double.IsInfinity(ratio) || ratio == 0.0\n                        ? Math.Exp(Math.Log(_startHz) + (Math.Log(_endHz) - Math.Log(_startHz)) * frac)\n                        : _startHz * Math.Pow(ratio, frac);',
     'f = _startHz * Math.Pow(ratio, frac);', 'finite exponential endpoints do not overflow their frequency ratio'),
    ('list-nan-frequency', LIST, 'if (!(frequenciesHz[i] > 0) || frequenciesHz[i] >= nyquist)',
     'if (frequenciesHz[i] <= 0 || frequenciesHz[i] >= nyquist)', 'list constructor rejects nonfinite dwell and frequency'),
    ('sweep-grid-unchecked', SWEEP, 'if (!(_periodSamples > 0) || _periodSamples > 9007199254740992.0)',
     'if (_periodSamples < 0)', 'sweep constructors refuse nonfinite periods and underflowed grids'),
    ('list-grid-unchecked', LIST, 'if (!(_dwellSamples > 0) || !(_loopSamples > 0) || _loopSamples > 9007199254740992.0)',
     'if (_loopSamples < 0)', 'unrepresentable double sample grids are refused before generation'),
    ('recipe-list-nan', RECIPE, 'if (!(f > 0) || f >= nyquist)',
     'if (f <= 0 || f >= nyquist)', 'recipe rejects nonfinite sweep timing and list frequency'),
    ('recipe-grid-unchecked', RECIPE,
     'return dwellSamples > 0 && loopSamples > 0 && loopSamples <= 9007199254740992.0;',
     'return dwellSamples > 0 && loopSamples > 0;', 'unrepresentable double sample grids are refused before generation'),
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
    print('SWEEP MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
    return 0

if __name__=='__main__': raise SystemExit(main())
