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
PAIR = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/DualChannelSource.cs'
PLANNER = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs'
CASES = (
    ('short-math', PLANNER, '            if (a.Length != b.Length)\n                throw new ArgumentException("Math requires equal-length A and B samples (A="\n                    + a.Length + ", B=" + b.Length + ").", "b");\n', '',
     'all math operations reject a shorter B rather than zero padding'),
    ('null-math', PLANNER, '            if (b == null) throw new ArgumentNullException("b");',
     '            if (b == null) return (double[])a.Clone();', 'math rejects null and an empty/mismatched B'),
    ('invalid-rate', PAIR, 'if (!(channelA.SampleRateHz > 0.0) || double.IsInfinity(channelA.SampleRateHz)\n                || channelA.SampleRateHz != channelB.SampleRateHz)',
     'if (channelA.SampleRateHz != channelB.SampleRateHz)', 'both channel rates must be equal, positive and finite'),
    ('zero-pull', PAIR, 'if (count == 0) return new double[][] { new double[0], new double[0] };',
     'if (count == 0) { _a.Generate(0); _b.Generate(0); return new double[][] { new double[0], new double[0] }; }',
     'zero request does not read either source'),
    ('drop-a', PAIR, '            double[] a = _pendingA.Take(pairs);',
     '            double[] a = _pendingA.Take(pairs); _pendingA.Clear();', 'A-ahead buffered without loss or phantom pairs'),
    ('drop-b', PAIR, '            double[] b = _pendingB.Take(pairs);',
     '            double[] b = _pendingB.Take(pairs); _pendingB.Clear();', 'B-ahead buffered without loss or phantom pairs'),
    ('reuse-array', PAIR, '            double[] b = _pendingB.Take(pairs);\n            _pendingA.Stabilize();',
     '            double[] b = _pendingB.Take(pairs);', 'pending tails survive same-source array reuse'),
    ('repull-ahead', PAIR, '            int need = count - Math.Min(count, pending.Count);',
     '            int need = count;', 'dry peer retains data and does not repull an ahead source'),
    ('pair-count', PAIR, '            SamplesEmitted += pairs;',
     '            SamplesEmitted += count;', 'A-ahead buffered without loss or phantom pairs'),
    ('source-counter', PAIR, 'if (expected > long.MaxValue - values.Length || source.SamplesEmitted != expected + values.Length)',
     'if (source.SamplesEmitted < 0)', 'inconsistent source counter faults with observed samples retained'),
    ('external-advance', PAIR, 'if (source.SamplesEmitted != expected)',
     'if (source.SamplesEmitted < 0)', 'out-of-band source advance faults instead of claiming coherence'),
    ('initial-skew', PAIR, 'if (channelA.SamplesEmitted < 0 || channelA.SamplesEmitted != channelB.SamplesEmitted)',
     'if (channelA.SamplesEmitted < 0)', 'already-skewed source counters cannot form a fresh pair'),
    ('oversize', PAIR, 'if (values.Length > need) throw PairFault("channel " + channel + " returned more samples than requested.");',
     'if (values.Length < 0) throw PairFault("channel " + channel + " returned more samples than requested.");',
     'oversized return faults and retains observed arrays'),
    ('null-source', PAIR, 'if (values == null) throw PairFault("channel " + channel + " returned null.");',
     'if (values == null) return;', 'null return faults rather than silently inventing samples'),
    ('fault-state', PAIR, '            _faulted = true;\n            _pendingA.Stabilize();',
     '            _faulted = false;\n            _pendingA.Stabilize();', 'source fault holds previous peer data and requires reset'),
    ('reset-tail', PAIR, '            _pendingA.Clear();\n            _pendingB.Clear();',
     '            _pendingB.Clear();', 'source fault holds previous peer data and requires reset'),
    ('mutual-law', PAIR, 'b[i] = b[i] * (1.0 + _mutualAmDepth * a[i]);',
     'b[i] = b[i] * (1.0 - _mutualAmDepth * a[i]);', 'mutual AM pairs only matching observed samples'),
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
    print('PAIR MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
    return 0

if __name__=='__main__': raise SystemExit(main())
