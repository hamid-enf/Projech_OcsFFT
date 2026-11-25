#!/usr/bin/env python3
"""Actual firmware C sender -> actual Transport parser, synthetic/mock only.

Builds C normally and under ASan/UBSan, requires identical firmware-produced
fixtures, then compiles fresh non-WPF product DLLs and parses those frames.
Output must be a NEW directory outside the checkout. Not ARM/Windows/board.
"""
import argparse, hashlib, json, subprocess, sys
from pathlib import Path
from run_linux import ROOT, source_hashes as cs_hashes
FW = ROOT/'firmware/enf'; HERE = ROOT/'tools/AdcWireProbe'
NAMES = ('enf_crc.c','enf_config.c','enf_pack.c','enf_stream.c','enf_ctl.c',
         'enf_device.c','enf_fft.c','enf_dac.c','enf_pwm.c','enf_logic.c')
def hashes():
    files = list(FW.glob('*.c')) + list(FW.glob('*.h')) + [HERE/'firmware_wire.c', HERE/'run_firmware.py', HERE/'run_firmware_mutations.py']
    result = cs_hashes()
    result.update({str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in files})
    return result
def checked(cmd):
    subprocess.run([str(x) for x in cmd], cwd=ROOT, check=True)
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','refs','out'): p.add_argument('--'+flag,type=Path,required=True)
    p.add_argument('--cc',default='gcc'); a=p.parse_args(); out=a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be NEW and outside checkout')
    before=hashes(); out.mkdir(parents=True)
    for mode, flags in [('normal',['-O2']),('asan-ubsan',['-O1','-g','-fsanitize=address,undefined'])]:
        exe=out/('firmware-'+mode); fixture=out/(mode+'.bin')
        checked([a.cc,'-std=c99','-Wall','-Wextra','-Werror'] + flags + ['-I'+str(FW)]
                + [FW/n for n in NAMES] + [HERE/'firmware_wire.c','-Wl,--wrap=ENF_RawAdcPack','-o',exe])
        print('Actual firmware sender: '+mode,flush=True); checked([exe,fixture])
    if (out/'normal.bin').read_bytes() != (out/'asan-ubsan.bin').read_bytes():
        raise RuntimeError('normal and sanitized firmware fixtures differ')
    checked([sys.executable,HERE/'run_linux.py','--dotnet',a.dotnet,'--csc',a.csc,
             '--refs',a.refs,'--out',out/'product','--fixture',out/'normal.bin'])
    if before != hashes(): raise RuntimeError('source changed during integrated probe')
    (out/'source-sha256.json').write_text(json.dumps(before,indent=2,sort_keys=True)+'\n')
    (out/'fixture.sha256').write_text(hashlib.sha256((out/'normal.bin').read_bytes()).hexdigest()+'\n')
    print('Identical normal/sanitized wire frames and same-source hashes recorded')
    return 0
if __name__=='__main__':
    try: sys.exit(main())
    except (OSError,ValueError,RuntimeError,subprocess.CalledProcessError) as exc:
        print('SETUP/TEST ERROR: '+str(exc),file=sys.stderr); sys.exit(2)
