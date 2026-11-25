#!/usr/bin/env python3
"""Compile real DeepMeasure mutants and demand named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
SOURCE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs'
CASES=(
 ('missing-period','cycle.RefinedPeriodSeconds = seconds;','/* missing period */','20.5-sample period and 35% duty, relative thresholds'),
 ('missing-frequency','cycle.RefinedFrequencyHz = frequency;','/* missing frequency */','20.5-sample period and 35% duty, relative thresholds'),
 ('missing-duty','cycle.RefinedDuty = duty;','cycle.RefinedDuty = 0.0;','20.5-sample period and 35% duty, relative thresholds'),
 ('integer-period','double periodSamples = end - start;','double periodSamples = (double)(rnext - r);','20.5-sample period and 35% duty, relative thresholds'),
 ('integer-duty','double duty = (falling - start) / periodSamples;','double duty = (double)(f - r) / periodSamples;','20.5-sample period and 35% duty, relative thresholds'),
 ('fake-missing-fall','if (f < 0 || !TryMidpoint(samples, f, r, mid, false, out falling)) return;',
  'if (f < 0) { cycle.RefinedDuty = .5; return; } if (!TryMidpoint(samples, f, r, mid, false, out falling)) return;',
  'frequency can refine when no falling crossing supports duty'),
 ('borrow-before-seam','sampleRateHz, Math.Max(prevFalling, epochStartR65));','sampleRateHz, prevFalling);','born-high epoch seam never lends an unobserved crossing'),
 ('ignore-bound','if (stamp <= lowerBound) return false;','if (stamp <= 0) return false; lowerBound = 0;','born-high epoch seam never lends an unobserved crossing'),
 ('overflow-division','denominator == 0.0 || double.IsInfinity(denominator) || double.IsNaN(denominator)',
  'denominator == 0.0 || double.IsNaN(denominator)','overflowing midpoint interpolation declines refined metrics'),
 ('skip-custom-thresholds','''                AttachRefinedMidpoints(cycle, samples, r, f, rnext, mid,
                    sampleRateHz, Math.Max(prevFalling, 0));''','/* omit custom threshold refinement */',
  '47.3-sample fractional period, absolute midpoint'),
)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not rsp.is_file() or not dll.is_file():p.error('compile current Core and keep response file')
 response=rsp.read_text();text=SOURCE.read_text(encoding='utf-8-sig');out.mkdir(parents=True)
 def run(case):
  name,old,new,expected=case
  if text.count(old)!=1:raise RuntimeError(name+': missing/ambiguous mutation anchor')
  sub=out/name;sub.mkdir();src=sub/SOURCE.name;src.write_text(text.replace(old,new,1),encoding='utf-8-sig')
  anchor='"'+str(SOURCE)+'"';dst='"'+str(dll)+'"';target=sub/dll.name
  if response.count(anchor)!=1 or response.count(dst)!=1:raise RuntimeError(name+': stale response')
  (sub/'core.rsp').write_text(response.replace(anchor,'"'+str(src)+'"',1).replace(dst,'"'+str(target)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(sub/'core.rsp')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not target.is_file():raise RuntimeError(name+': compile failed, not a caught mutant')
  test=subprocess.run([sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
                       '--runtime-dir',str(a.runtime_dir),'--core-dir',str(sub),'--out',str(sub/'test')],
                      cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(test.stdout+test.stderr)
  if test.returncode!=1 or '[FAIL] '+expected not in test.stdout:raise RuntimeError(name+': expected assertion not observed')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT: '+name)
 print('DEEP MEASURE MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
