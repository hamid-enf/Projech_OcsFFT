#!/usr/bin/env python3
"""Compile actual native edge code; compare a distance-only baseline and named mutants."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT=Path(__file__).resolve().parents[2]
NATIVE=ROOT/'OcsFFT_Solution/src/OcsFFT.Charting.Native'
EDGE=NATIVE/'NativeDigitalEdges.cs'; TRACE=NATIVE/'NativeTrace.cs'
HERE=ROOT/'tools/NativeEdgeCoverageProbe'; TEST=HERE/'Program.cs'
MUTATIONS=[
 ('accept-seams', 'left + 1 < trace.Count && !trace.BreakBefore(left + 1)',
  'left + 1 < trace.Count', 'seam blocks a near edge on the other side'),
 ('accept-nonfinite-intervals',
  '&& NativeTrace.IsFinite(trace.YAt(left)) && NativeTrace.IsFinite(trace.YAt(left + 1));',
  ';', 'missing samples block an edge on the far side'),
 ('accept-target-in-gap', 'if (!KnownSegment(trace, left)) return false;',
  'if (trace.Count == 0 && !KnownSegment(trace, left)) return false;', 'target inside interrupted interval cannot snap'),
 ('ignore-left-coverage',
  'time - trace.XAt(left) <= maxDistance && KnownSegment(trace, left - 1)',
  'time - trace.XAt(left) <= maxDistance', 'seam blocks a near edge on the other side'),
 ('ignore-right-coverage',
  'trace.XAt(right) - time <= maxDistance && KnownSegment(trace, right)',
  'trace.XAt(right) - time <= maxDistance', 'right-hand seam blocks a later edge'),
 ('unclip-left-component', 'double coveredMin = Math.Max(visibleMin, trace.XAt(left));',
  'double coveredMin = visibleMin;', 'seam blocks a near edge on the other side'),
 ('unclip-right-component', 'double coveredMax = Math.Min(visibleMax, trace.XAt(right));',
  'double coveredMax = visibleMax;', 'right-hand seam blocks a later edge'),
 ('cursor-outside-viewport', '|| time < visibleMin || time > visibleMax || time < trace.XAt(0)',
  '|| time < trace.XAt(0)', 'cursor outside viewport is refused'),
]

def hashes():
    return {str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in [TRACE,EDGE,TEST,Path(__file__).resolve()]}

def run(cmd):
    return subprocess.run([str(x) for x in cmd],cwd=ROOT,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=90)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet',required=True);p.add_argument('--csc',required=True);p.add_argument('--runtime-dir',required=True,type=Path);p.add_argument('--out',required=True,type=Path)
    a=p.parse_args();rt=a.runtime_dir.resolve();out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be a new path outside checkout')
    if not rt.name.startswith('3.1.') or not (rt/'System.Private.CoreLib.dll').is_file(): p.error('runtime-dir must be .NET Core 3.1')
    out.mkdir(parents=True);before=hashes();refs=['-r:'+str(f) for f in sorted(rt.glob('*.dll'))]
    base=[a.dotnet,a.csc,'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+','-target:exe']+refs
    def execute(name,edge_source,baseline=False):
        dll=out/(name+'.dll');config=out/(name+'.runtimeconfig.json')
        config.write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
        args=base+(['-define:BASELINE_ADAPTER'] if baseline else [])+['-out:'+str(dll),str(TRACE),str(edge_source),str(TEST)]
        built=run(args);(out/(name+'-build.log')).write_text(built.stdout)
        if built.returncode or not dll.is_file(): raise RuntimeError(name+': compiler failure is not a pass/kill\n'+built.stdout)
        tested=run([a.dotnet,dll]);(out/(name+'.log')).write_text(tested.stdout)
        return tested
    control=execute('current',EDGE)
    if control.returncode or not re.search(r'NATIVE EDGE COVERAGE: \d+ passed / 0 failed',control.stdout):
        raise RuntimeError('current failed\n'+control.stdout)
    print('current: '+control.stdout.strip(),flush=True)
    baseline=execute('baseline-distance-only',EDGE,True)
    if baseline.returncode!=1 or 'FAIL seam blocks a near edge on the other side' not in baseline.stdout:
        raise RuntimeError('baseline adapter did not exhibit expected behavior\n'+baseline.stdout)
    print('baseline: '+baseline.stdout.strip().splitlines()[-1],flush=True)
    with tempfile.TemporaryDirectory(prefix='edge-coverage-mutants-',dir=out) as tmp:
        source=EDGE.read_text(encoding='utf-8-sig')
        for i,(name,old,new,witness) in enumerate(MUTATIONS):
            if source.count(old)!=1: raise RuntimeError(name+': missing/ambiguous anchor')
            f=Path(tmp)/('Mutant'+str(i)+'.cs');f.write_text(source.replace(old,new,1),encoding='utf-8')
            tested=execute('mutant-'+name,f)
            if tested.returncode!=1 or 'FAIL '+witness not in tested.stdout:
                raise RuntimeError(name+': named behavioral failure absent\n'+tested.stdout)
            print('CAUGHT '+name+' -> '+witness,flush=True)
    if before!=hashes(): raise RuntimeError('sources changed during test')
    (out/'source-sha256.json').write_text(json.dumps(before,indent=2,sort_keys=True)+'\n')
    print('NATIVE EDGE COVERAGE MUTANTS: %d/%d compiled and caught; display only' % (len(MUTATIONS),len(MUTATIONS)))

if __name__=='__main__':
    try: main()
    except (OSError,RuntimeError,subprocess.TimeoutExpired) as e: print('SETUP/TEST ERROR: '+str(e),file=sys.stderr);sys.exit(2)
