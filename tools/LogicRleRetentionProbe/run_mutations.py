#!/usr/bin/env python3
"""Each targeted queue mutant must compile and fail a named behavioral check."""
import argparse
from pathlib import Path
import shutil
import subprocess
import sys
ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = Path(__file__).resolve().parent
MUTATIONS = [
    ('discard-prefix', '        la_rle_note_drop(dropped == 0u ? 1u : dropped);',
     '        la_q_tail = la_q_head;\n        la_rle_note_drop(dropped == 0u ? 1u : dropped);',
     'raw overrun preserves pre-gap queued data'),
    ('evict-oldest', '''        if ((la_q_head - la_q_tail) >= LA_RLE_Q_CAP) {
            /* Preserve already queued data. Bounded memory cannot preserve
             * a new transition indefinitely; report it after that prefix. */
            la_rle_note_drop(1u);
            continue;
        }''', '''        if ((la_q_head - la_q_tail) >= LA_RLE_Q_CAP) {
            la_q_tail++; /* intentionally evict one old run */
        }''', 'full queue keeps its oldest queued sample'),
    ('cross-gap', '        if (run == 0u) break;\n        if (pairs > 0u',
     '        if (run == 0u) continue;\n        if (pairs > 0u', 'raw overrun preserves pre-gap queued data'),
    ('merge-marker', 'if (la_rle_run[last] != 0u && la_rle_word[last] == w',
     'if (la_rle_word[last] == w', 'oversize commit cannot consume across a later gap'),
    ('loss-wrap', '        la_q_dropped = 0xFFFFFFFFu;',
     '        la_q_dropped += count;', 'unrepresentable combined loss saturates'),
    ('forget-gap-commit', '        la_q_tail += 2u;\n    while (samples > 0u',
     '        la_q_tail += 0u;\n    while (samples > 0u', 'successful commit clears that gap once'),
    ('skip-pending-gap', '        if (la_q_dropped != 0u) {\n            la_rle_flush_gap();',
     '        if (0u) {\n            la_rle_flush_gap();', 'four unqueued samples form a gap'),
]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--out',type=Path,required=True);p.add_argument('--cc',default='gcc')
    a=p.parse_args();out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    for name,old,new,witness in MUTATIONS:
        case=out/name; source=case/'source'; dest=source/'firmware/enf'
        shutil.copytree(FW,dest,ignore=shutil.ignore_patterns('build','__pycache__'))
        (source/'tools').mkdir(parents=True)
        shutil.copytree(HERE,source/'tools/LogicRleRetentionProbe',ignore=shutil.ignore_patterns('__pycache__'))
        port=dest/'enf_stm32_port.c';text=port.read_text(encoding='utf-8')
        if text.count(old)!=1:raise RuntimeError(name+': mutation anchor missing/ambiguous')
        port.write_text(text.replace(old,new,1),encoding='utf-8')
        exe=case/'probe'
        cmd=[a.cc,'-std=c99','-Wall','-Wextra','-Werror','-O2','-ffunction-sections','-fdata-sections',
             '-I'+str(dest),'-I'+str(dest/'tests/stubs'),'-I'+str(ROOT/'libs/FFT_lib/include'),
             str(source/'tools/LogicRleRetentionProbe/port_rle_probe.c'),str(dest/'tests/stubs/stub_impl.c'),
             '-Wl,--gc-sections','-o',str(exe)]
        build=subprocess.run(cmd,capture_output=True,text=True,cwd=source)
        (case/'build.log').write_text(build.stdout+build.stderr)
        if build.returncode:raise RuntimeError(name+': compile failure is not a killed mutant')
        run=subprocess.run([str(exe)],capture_output=True,text=True,cwd=source,timeout=60)
        (case/'result.log').write_text(run.stdout+run.stderr)
        if run.returncode!=1 or 'FAIL '+witness not in run.stdout:
            raise RuntimeError(name+': no named failing assertion (exit '+str(run.returncode)+')')
        print('MUTANT caught: '+name+' -> '+witness,flush=True)
    print('RLE retention mutants: %d/%d caught (compiled with named failures)' % (len(MUTATIONS),len(MUTATIONS)))
    return 0
if __name__=='__main__':
    try:sys.exit(main())
    except (OSError,RuntimeError,subprocess.TimeoutExpired) as exc:
        print('ERROR:',exc,file=sys.stderr);sys.exit(2)
