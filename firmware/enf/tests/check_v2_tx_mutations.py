#!/usr/bin/env python3
"""Negative controls for portable ENF2 sender (no board or actual lwIP)."""
from pathlib import Path
import subprocess
import tempfile

here=Path(__file__).resolve().parent
fw=here.parent
original=(fw/'enf_frame_v2_tx.c').read_text()
mutations={
    'accept unreported source gap': ('h->first_sample!=tx->next_sample','0'),
    'accept mismatched negotiated first rate': ('tx->first_must_match_rate && (h->rate_epoch!=tx->rate_epoch || h->rate_num!=tx->rate_num || h->rate_den!=tx->rate_den)', '0'),
    'release frame after partial ack': ('if(s->acknowledged==s->total)', 'if(s->acknowledged>0u)'),
    'cancel before transport quiescence': ('transport_quiesced!=1u', 'transport_quiesced>1u'),
    'continue after transport error': ('if(write(ctx,pointer,length,&accepted)!=0 || accepted>length || tx->outstanding>UINT64_MAX-accepted) {\n                tx->faulted=1u;', 'if(write(ctx,pointer,length,&accepted)!=0 || accepted>length || tx->outstanding>UINT64_MAX-accepted) {\n                tx->faulted=0u;'),
    'continue after cancellation': ('tx->outstanding=0u; tx->faulted=1u;', 'tx->outstanding=0u; tx->faulted=0u;'),
}
with tempfile.TemporaryDirectory(prefix='enf-v2-tx-mutants-') as d:
    tmp=Path(d)
    for name, change in [('control',None)] + list(mutations.items()):
        code=original
        if change:
            old,new=change
            if code.count(old)!=1: raise RuntimeError('non-unique anchor: '+name)
            code=code.replace(old,new,1)
        mutated=tmp/'tx.c'; mutated.write_text(code)
        binary=tmp/'test'
        subprocess.run(['cc','-std=c99','-Wall','-Wextra','-Werror','-O2','-I'+str(fw),
            str(fw/'enf_frame_v2.c'),str(mutated),str(here/'test_frame_v2_tx.c'),'-o',str(binary)],check=True)
        run=subprocess.run([str(binary)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=15)
        if (run.returncode==0) != (change is None): raise RuntimeError(name+' not detected\n'+run.stdout)
        print('PASS '+name+(' (real code)' if change is None else ' (mutant rejected)'))
