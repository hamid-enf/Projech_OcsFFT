#!/usr/bin/env python3
"""Compile product IqSignal mutants and require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
SOURCE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/IqSignal.cs'
CASES=(
 ('lost-i-view','_iViewSeen = true;','/* I view untracked */','I-first count mismatch refuses without advancing and correct retry pairs'),
 ('lost-q-view','_qViewSeen = true;','/* Q view untracked */','I-first count mismatch refuses without advancing and correct retry pairs'),
 ('skip-paired-guard','if (_engine._iViewSeen && _engine._qViewSeen)','if (_engine._iViewSeen && _engine._qViewSeen && _engine.SampleRateHz < 0)',
  'I-first count mismatch refuses without advancing and correct retry pairs'),
 ('same-side-replay','if (_engine._pendingSide != twin)','if (_engine._pendingSide != twin && _engine.SampleRateHz < 0)',
  'repeated I read cannot overwrite unconsumed Q'),
 ('length-check','''                            if (_engine._lastI == null || _engine._lastQ == null
                                || _engine._lastI.Length != count || _engine._lastQ.Length != count)''',
  '''                            if (_engine._lastI == null || _engine._lastQ == null)''',
  'I-first count mismatch refuses without advancing and correct retry pairs'),
 ('late-history','if (mineCount + count != otherCount)','if (mineCount + count != otherCount && _engine.SampleRateHz < 0)',
  'late Q after multiple solo I chunks requires reset'),
 ('solo-compat','if (_engine._iViewSeen && _engine._qViewSeen)','if (_engine._iViewSeen || _engine._qViewSeen)',
  'standalone I retains independent historical stream'),
 ('counter-wrap','if (mineCount > long.MaxValue - count)','if (mineCount > long.MaxValue - count && _engine.SampleRateHz < 0)',
  'I sample counter exhaustion refuses without wrapping'),
 ('reset-pending','''            _pendingSide = NonePending;
            _lastI = null;''','''            _lastI = null;''',
  'reset from either view replays seed and clears the pending pair'),
 ('reset-seed','_lcg = _initialSeed;\n            _symbol = NextSymbol();','_symbol = NextSymbol();',
  'reset from either view replays seed and clears the pending pair'),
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
 print('IQ VIEW MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
