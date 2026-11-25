#!/usr/bin/env python3
"""Compile isolated Core mutants and require the specific failing assertion."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
CASES=(
 ('clock-confusion', CORE/'Signals/SpiLoopbackAdvice.cs', 'double words = plan.Clock.Fout;',
  'double words = plan.ActualBitRateHz;', '250 kHz SPI plan suggests 8 and 10 MS/s'),
 ('wrong-target', CORE/'Signals/SpiLoopbackAdvice.cs', 'Math.Ceiling(words * 10.0)',
  'Math.Ceiling(words * 2.0)', '250 kHz SPI plan suggests 8 and 10 MS/s'),
 ('missing-alias-warning', CORE/'Signals/Decoders/SpiDecoder.cs', 'if (samplesPerClock <= 0.0)',
  'if (samplesPerClock < 0.0)', 'too few observed clocks warns of unobservable phase-coherent aliasing'),
 ('unknown-as-zero', CORE/'Signals/SpiLoopbackAdvice.cs', 'return string.Empty;',
  'return "SPI=0";', 'no plan gives no invented clock or recommendation'),
)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for x in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+x,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if not rsp.is_file() or not dll.is_file():p.error('current Core DLL and response file required')
 response=rsp.read_text();out.mkdir(parents=True)
 def run(case):
  name,src,old,new,expected=case;text=src.read_text(encoding='utf-8-sig')
  if text.count(old)!=1:raise RuntimeError(name+': missing or ambiguous anchor')
  sub=out/name;sub.mkdir();mutant=sub/src.name;mutant.write_text(text.replace(old,new,1),encoding='utf-8-sig')
  oldsrc='"'+str(src)+'"';oldout='"'+str(dll)+'"';target=sub/dll.name
  if response.count(oldsrc)!=1 or response.count(oldout)!=1:raise RuntimeError(name+': stale response paths')
  newrsp=sub/'core.rsp';newrsp.write_text(response.replace(oldsrc,'"'+str(mutant)+'"',1).replace(oldout,'"'+str(target)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(newrsp)],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not target.exists():raise RuntimeError(name+': mutant failed to compile, not caught')
  cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
       '--runtime-dir',str(a.runtime_dir),'--core-dir',str(sub),'--out',str(sub/'test')]
  result=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(result.stdout+result.stderr)
  if result.returncode!=1 or '[FAIL] '+expected not in result.stdout:raise RuntimeError(name+': required assertion not caught')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool: found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT: '+name)
 print('SPI ADVICE MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
 return 0
if __name__=='__main__':raise SystemExit(main())
