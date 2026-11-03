#!/usr/bin/env python3
"""Compile mutated tap/stage rings; require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
TAP=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'
STAGE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
CASES=[
 ('no-pre-rebase',STAGE,'RebaseLocalIndicesIfNeeded(StreamDrain.SlicePointsPerPull);','/* pre-rebase removed */','staging rebase preserves empty rings of various capacities'),
 ('nonmodular-shift',STAGE,'long shift = (_drained / _staging.Length) * (long)_staging.Length;','long shift = _drained;','staging rebase preserves pending samples and gap boundary'),
 ('no-boundary-rebase',STAGE,'_segLocal.Enqueue(_segLocal.Dequeue() - shift);','_segLocal.Enqueue(_segLocal.Dequeue());','staging rebase preserves pending samples and gap boundary'),
 ('no-cursor-rebase',STAGE,'if (_emitWireArmed) _wireCursorLocal -= shift;','if (_emitWireArmed) _wireCursorLocal -= 0;','staging rebase preserves pending samples and gap boundary'),
 ('moving-total-wrap',STAGE,'            _appended += n;\n            AddAccounting(ref _totalAppended, n);','            _appended += n;\n            _totalAppended += n;','staging moved count saturates without losing buffered data'),
 ('no-saturation-flag',STAGE,'_accountingSaturated = true;','_accountingSaturated = false;','staging moved count saturates without losing buffered data'),
]
for path,label in ((TAP,'tap'),(STAGE,'stage')):
 for mode,head in ((0,'if (n <= 0) return new double[0];'),(1,'if (n <= 0) return 0;\n                EnsureEmissionFits(n);\n                int capacity = _'),(2,'if (n <= 0) return 0;\n                EnsureEmissionFits(n);\n                wireStartIndex = _emitWire;')):
  old=head+'\n                EnsureEmissionFits(n);' if mode==0 else head
  new=old.replace('EnsureEmissionFits(n);','/* boundary guard removed */')
  CASES.append((label+'-guard-'+str(mode),path,old,new,label+' refuses overflow before consuming for API '+str(mode)))
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not rsp.is_file() or not dll.is_file():p.error('compile Core and retain response file')
 response=rsp.read_text();texts={f:f.read_text(encoding='utf-8-sig') for f in (TAP,STAGE)};out.mkdir(parents=True)
 def run(case):
  name,source,old,new,expected=case;text=texts[source]
  if text.count(old)!=1:raise RuntimeError(name+': mutation anchor missing/ambiguous')
  sub=out/name;sub.mkdir();src=sub/source.name;src.write_text(text.replace(old,new,1),encoding='utf-8-sig')
  anchor='"'+str(source)+'"';target='"'+str(dll)+'"';mutant=sub/dll.name
  if response.count(anchor)!=1 or response.count(target)!=1:raise RuntimeError(name+': stale response')
  (sub/'core.rsp').write_text(response.replace(anchor,'"'+str(src)+'"',1).replace(target,'"'+str(mutant)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(sub/'core.rsp')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not mutant.is_file():raise RuntimeError(name+': compilation failed, not a caught mutation')
  proc=subprocess.run([sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
     '--runtime-dir',str(a.runtime_dir),'--core-dir',str(sub),'--out',str(sub/'test')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(proc.stdout+proc.stderr)
  if proc.returncode!=1 or '[FAIL] '+expected not in proc.stdout:raise RuntimeError(name+': expected assertion not observed')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT: '+name)
 print('STREAM RING MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
