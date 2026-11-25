#!/usr/bin/env python3
"""Build actual STM32 RLE queue against fake HAL, normally and ASan/UBSan."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = Path(__file__).resolve().parent

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--out', type=Path, required=True)
    p.add_argument('--cc', default='gcc')
    a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    inputs = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    inputs += list((FW/'tests/stubs').rglob('*.c')) + list((FW/'tests/stubs').rglob('*.h'))
    inputs += list((ROOT/'libs/FFT_lib/include').rglob('*.h'))
    inputs += [HERE/'port_rle_probe.c', HERE/'wire_probe.c', HERE/'run_linux.py']
    def manifest():
        return {str(x.relative_to(ROOT)): hashlib.sha256(x.read_bytes()).hexdigest() for x in sorted(inputs)}
    before = manifest()
    for mode in ('queue', 'wire'):
        for sanitized in (False, True):
            label = mode + ('-asan-ubsan' if sanitized else '-normal')
            exe = out / label
            flags = ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitized else ['-O2']
            sources = [HERE/('wire_probe.c' if mode == 'wire' else 'port_rle_probe.c'), FW/'tests/stubs/stub_impl.c']
            if mode == 'wire': sources += [FW/'enf_logic.c', FW/'enf_stream.c']
            cmd = [a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror', '-ffunction-sections', '-fdata-sections'] + flags + [
                '-I'+str(FW), '-I'+str(FW/'tests/stubs'), '-I'+str(ROOT/'libs/FFT_lib/include')
            ] + [str(x) for x in sources] + ['-Wl,--gc-sections', '-o', str(exe)]
            built = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True)
            (out / (label+'-build.log')).write_text(built.stdout+built.stderr)
            if built.returncode: raise RuntimeError(label+' build failed; see '+str(out))
            run = subprocess.run([str(exe)], cwd=ROOT, capture_output=True, text=True, timeout=60)
            (out / (label+'.log')).write_text(run.stdout+run.stderr)
            print(label+'\n'+run.stdout, flush=True)
            if run.returncode: return run.returncode
    if before != manifest(): raise RuntimeError('source changed during the test')
    (out/'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True)+'\n')
    return 0
if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP ERROR:', exc, file=sys.stderr); sys.exit(2)
