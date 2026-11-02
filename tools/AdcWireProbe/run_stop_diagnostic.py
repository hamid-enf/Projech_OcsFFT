#!/usr/bin/env python3
"""Reproduce the open STOP-tail gap in fake hardware, normally and sanitized.

The diagnostic executables MUST return 1 with the four named failures; the
runner returns 0 only when that known problem is faithfully reproduced. A
setup/compiler/sanitizer error, or an unexpectedly fixed result, is not a pass.
"""
import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = ROOT / 'tools/AdcWireProbe'
SRC = ('enf_crc.c', 'enf_config.c', 'enf_pack.c', 'enf_stream.c', 'enf_ctl.c',
       'enf_device.c', 'enf_fft.c', 'enf_dac.c', 'enf_pwm.c', 'enf_logic.c')


def source_hashes():
    paths = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    paths += [HERE / n for n in ('stop_tail_diagnostic.c', 'firmware_wire.c',
                                 'run_stop_diagnostic.py')]
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--out', required=True, type=Path)
    ap.add_argument('--cc', default='gcc')
    args = ap.parse_args(); out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be NEW and outside the checkout')
    before = source_hashes(); out.mkdir(parents=True)
    for label, flags in (('normal', ['-O2']),
                         ('asan-ubsan', ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'])):
        exe = out / label
        cmd = [args.cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + flags + ['-I' + str(FW)]
        cmd += [str(FW / name) for name in SRC]
        cmd += [str(HERE / 'stop_tail_diagnostic.c'), '-Wl,--wrap=ENF_RawAdcPack', '-o', str(exe)]
        build = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (out / (label + '-build.log')).write_text(build.stdout)
        if build.returncode or not exe.is_file(): raise RuntimeError(label + ': compile error, not a diagnostic')
        run = subprocess.run([str(exe)], cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=30)
        (out / (label + '.log')).write_text(run.stdout)
        witness = 'FAIL STOP must observe or report conversions since its last live poll'
        if run.returncode != 1 or run.stdout.count(witness) != 4 \
                or run.stdout.count('unobserved=23') != 4 \
                or 'STOP-tail diagnostic: 12 passed / 4 failed' not in run.stdout:
            raise RuntimeError(label + ': expected diagnostic missing; see log (not a pass)')
        print(label + ': expected diagnostic reproduced, 12 controls / 4 known failures; NOT a fix', flush=True)
    if before != source_hashes(): raise RuntimeError('source changed during diagnostic')
    (out / 'source-sha256.json').write_text(json.dumps(before, sort_keys=True, indent=2) + '\n')
    print('Known-gap reproduction only; no board or lossless-STOP claim')


if __name__ == '__main__':
    try: main()
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as e:
        print('SETUP/TEST ERROR:', e, file=sys.stderr); sys.exit(2)
