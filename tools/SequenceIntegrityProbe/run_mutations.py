#!/usr/bin/env python3
"""Compile real SequenceSource mutants and require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
SOURCE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SequenceSource.cs'
CASES=(
 ('fault-bypass','if (_faulted)\n','if (_faulted && SampleRateHz < 0)\n','source exception faults until explicit reset'),
 ('no-fault-on-error','''                _faulted = true;
                throw;''','''                _faulted = false;
                throw;''','partial failed call returns nothing and blocks until reset'),
 ('failed-reset-clears-fault','''            _faulted = true;
            _advanceArmed = false;''','''            _faulted = false;
            _advanceArmed = false;''','failed source reset cannot clear the sequence fault'),
 ('counter-wrap','if (SamplesEmitted > long.MaxValue - count)','if (SamplesEmitted > long.MaxValue - count && SampleRateHz < 0)','sample counter exhaustion refuses before reading the source'),
 ('dry-counted-as-progress','''                if (got > 0)
                {
                    _holdLevel = chunk[filled + got - 1];   // R222: the hold level
                    _passEmitted = true; // a dry source is not progress
                }''','''                if (got > 0) _holdLevel = chunk[filled + got - 1];
                _passEmitted = true;''','permanently dry automatic source refuses instead of looping'),
 ('null-diagnostic','if (sub == null || sub.Length > take)','if (sub != null && sub.Length > take)','null source result faults until explicit reset'),
 ('oversize-diagnostic','if (sub == null || sub.Length > take)','if (sub == null)','oversized source result faults until explicit reset'),
 ('hold-not-counted','SamplesEmitted += count; // held values were emitted too','/* lost trigger-held count */','trigger-held samples count including a partially filled call'),
 ('entry-does-not-reset','_steps[index].Source.Reset();','if (SampleRateHz < 0) _steps[index].Source.Reset();','loop entry resets its waveform source'),
 ('repeat-forces-reset','''                else if (_sampleInRepeat >= step.Samples)
                {
                    _repeatIndex++;
                    if (_repeatIndex >= step.Repeats)
                    {
                        Advance();
                    }
                    else
                    {
                        _sampleInRepeat = 0;''','''                else if (_sampleInRepeat >= step.Samples)
                {
                    _repeatIndex++;
                    if (_repeatIndex >= step.Repeats)
                    {
                        Advance();
                    }
                    else
                    {
                        _steps[_index].Source.Reset();
                        _sampleInRepeat = 0;''','waveform repeats are phase-continuous within a step'),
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
 print('SEQUENCE MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
