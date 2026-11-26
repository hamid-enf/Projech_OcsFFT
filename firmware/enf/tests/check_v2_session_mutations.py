#!/usr/bin/env python3
"""Negative controls for portable negotiated sender; no board or lwIP."""
from pathlib import Path
import subprocess,tempfile
here=Path(__file__).resolve().parent
fw=here.parent
original=(fw/'enf_frame_v2_session.c').read_text()
mutations={
 'accept trailing request':('length>ENF_V2_REQUEST_SIZE-s->request_count','0'),
 'allow data before response':('s->state!=ENF_V2_SESSION_STREAM)return ENF_V2_TX_INVALID;', '(s->state!=ENF_V2_SESSION_STREAM && s->state!=ENF_V2_SESSION_RESPONSE))return ENF_V2_TX_INVALID;'),
 'ignore negotiated max':('s->request.max_frame_bytes,owner','(size_t)4096u,owner'),
 'accept excess acknowledgement':('bytes>pending && bytes-pending>s->tx.outstanding','0'),
 'release before transport quiescence':('quiesced!=1u','quiesced>1u'),
}
with tempfile.TemporaryDirectory(prefix='enf-v2-session-mutants-') as d:
 temp=Path(d)
 for name,change in [('control',None)]+list(mutations.items()):
  code=original
  if change:
   old,new=change
   if code.count(old)!=1:raise RuntimeError('non-unique anchor: '+name)
   code=code.replace(old,new,1)
  path=temp/'session.c';path.write_text(code);binary=temp/'test'
  subprocess.run(['cc','-std=c99','-Wall','-Wextra','-Werror','-O2','-I'+str(fw),str(fw/'enf_frame_v2.c'),
   str(fw/'enf_frame_v2_tx.c'),str(fw/'enf_frame_v2_negotiation.c'),str(path),str(here/'test_frame_v2_session.c'),'-o',str(binary)],check=True)
  result=subprocess.run([str(binary)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=15)
  if (result.returncode==0)!=(change is None):raise RuntimeError(name+' not detected\n'+result.stdout)
  print('PASS '+name+(' (real code)' if change is None else ' (mutant rejected)'))
