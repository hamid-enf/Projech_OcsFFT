#!/usr/bin/env python3
"""Mutate the actual adapter in scratch; does not model lwIP/DMA hardware."""
from pathlib import Path
import tempfile,subprocess
here=Path(__file__).resolve().parent;fw=here.parent
original=(fw/'enf_frame_v2_lwip.c').read_text()
mutations={
 'copy sample payloads':('tcp_write(a->pcb,bytes,take,0u)', 'tcp_write(a->pcb,bytes,take,1u)'),
 'release before DMA proof':('if(!a->hooks.can_release(a->ctx,owner,d->header))break;', 'if(0)break;'),
 'ignore held buffers in queue cap':('(unsigned)a->count+(unsigned)a->session.tx.count>=ENF_V2_TX_SLOTS','(unsigned)a->session.tx.count>=ENF_V2_TX_SLOTS'),
 'allow unproven global quiescence':('quiesced!=1u','quiesced>1u'),
 'ignore capability decision':('!a->hooks.accept(a->ctx,&a->session.request,&stream,&seq,&first,&epoch)', '0'),
}
with tempfile.TemporaryDirectory(prefix='v2-lwip-mutants-') as d:
 tmp=Path(d)
 for name,change in [('control',None)]+list(mutations.items()):
  code=original
  if change:
   old,new=change
   if code.count(old)!=1:raise RuntimeError('non-unique anchor: '+name)
   code=code.replace(old,new,1)
  path=tmp/'adapter.c';path.write_text(code);binary=tmp/'test'
  cmd=['cc','-std=c99','-Wall','-Wextra','-Werror','-O2','-I'+str(here/'v2_lwip_stubs'),'-I'+str(fw)]
  cmd += [str(fw/n) for n in ('enf_frame_v2.c','enf_frame_v2_tx.c','enf_frame_v2_negotiation.c','enf_frame_v2_session.c')]
  cmd += [str(path),str(here/'test_frame_v2_lwip.c'),'-o',str(binary)]
  subprocess.run(cmd,check=True)
  result=subprocess.run([str(binary)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=15)
  if (result.returncode==0)!=(change is None):raise RuntimeError(name+' not detected\n'+result.stdout)
  print('PASS '+name+(' (control)' if change is None else ' (mutant rejected)'))
