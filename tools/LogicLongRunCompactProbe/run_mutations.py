#!/usr/bin/env python3
"""Compile firmware/host mutants, requiring each named behavioral failure."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
FW=ROOT/'firmware/enf/enf_logic.c';CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicBlock.cs'
CASES=(
 ('fw-wrap','fw','pairs >= cap_pairs || i > 65535u','pairs >= cap_pairs',
  'transition at 65536 cuts after the last representable offset'),
 ('fw-off-by-one','fw','pairs >= cap_pairs || i > 65535u','pairs >= cap_pairs || i >= 65535u',
  'transition at 65536 cuts after the last representable offset'),
 ('fw-skip-first','fw','            *out_count = i;\n            return pairs;',
  '            *out_count = i + 1u;\n            return pairs;',
  'transition at 65536 cuts after the last representable offset'),
 ('fw-no-coverage','fw','if (compacted != NULL) *compacted = 0u;\n                return 0u;',
  'if (compacted != NULL) *compacted = 1u;\n                return pairs;',
  'unreportable prefix cut fails instead of returning a misleading pair count'),
 ('fw-null-input','fw','if (out_count != NULL) {\n        *out_count = 0u;\n    }',
  'if (out_count != NULL) {\n        *out_count = count;\n    }','null input covers zero samples'),
 ('fw-lane-mask','fw','words[i] & eff_mask','words[i] & (uint16_t)(eff_mask | 0x1000u)',
  'long quiet masked span remains representable'),
 ('host-wrap','host','if (i > ushort.MaxValue || pairs.Count >= maxPairs)',
  'if (i < 0 || pairs.Count >= maxPairs)','prefix compaction preserves every masked word'),
 ('host-skip-first','host','                    covered = i;\n                    return pairs;',
  '                    covered = i + 1;\n                    return pairs;','prefix compaction preserves every masked word'),
 ('host-whole-refusal','host','if (covered != words.Length)','if (covered > words.Length)',
  'legacy whole-block compaction refuses unrepresentable late transitions'),
 ('host-zero-cap','host','if (count < 0 || count > words.Length - start) throw new ArgumentOutOfRangeException("count");\n            if (maxPairs < 1)',
  'if (count < 0 || count > words.Length - start) throw new ArgumentOutOfRangeException("count");\n            if (maxPairs < 0)',
  'prefix API rejects zero pair capacity'),
 ('host-bounds','host','count > words.Length - start','count > words.Length',
  'prefix validates slice bounds'),
 ('host-mask','host','words[start + i] & mask','words[start + i] & (mask | 0x1000)',
  'long masked quiet block remains supported'),
 ('host-cap','host','pairs.Count >= maxPairs','pairs.Count > maxPairs',
  '160 seeded host long-run streams match an independent sample oracle'),
)
p=argparse.ArgumentParser(description=__doc__)
for x in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+x,type=Path,required=True)
a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();dll=core/'Enf.OcsFFT.Core.dll';rsp=core/'OcsFFT.Core.rsp'
if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
if not dll.is_file() or not rsp.is_file():p.error('fresh product DLL and response file required')
out.mkdir(parents=True);response=rsp.read_text()
def run(item):
 name,kind,old,new,witness=item;source=FW if kind=='fw' else CORE;text=source.read_text(encoding='utf-8-sig')
 if text.count(old)!=1:raise RuntimeError(name+': missing or ambiguous anchor')
 sub=out/name;sub.mkdir();mutant=sub/source.name;mutant.write_text(text.replace(old,new,1),encoding='utf-8-sig')
 chosen=core;args=[]
 if kind=='fw':args=['--fw-source',str(mutant)]
 else:
  target=sub/dll.name;rs=sub/'core.rsp';oldsrc='"'+str(source)+'"';oldout='"'+str(dll)+'"'
  if response.count(oldsrc)!=1 or response.count(oldout)!=1:raise RuntimeError(name+': stale response file')
  rs.write_text(response.replace(oldsrc,'"'+str(mutant)+'"',1).replace(oldout,'"'+str(target)+'"',1))
  b=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(rs)],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(b.stdout+b.stderr)
  if b.returncode or not target.is_file():raise RuntimeError(name+': mutant failed to compile, not counted')
  chosen=sub
 cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
      '--runtime-dir',str(a.runtime_dir),'--core-dir',str(chosen),'--out',str(sub/'test')]+args
 r=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=180)
 (sub/'result.log').write_text(r.stdout+r.stderr)
 if r.returncode!=1 or '[FAIL] '+witness not in r.stdout:raise RuntimeError(name+': named behavioral witness missing\n'+r.stdout[-3000:]+r.stderr)
 return name
with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
for name in found:print('CAUGHT: '+name)
print('LONG-RUN COMPACTION MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
