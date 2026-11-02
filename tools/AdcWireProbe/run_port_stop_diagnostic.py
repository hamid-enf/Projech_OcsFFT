#!/usr/bin/env python3
"""Reproduce the real port's open freeze/NDTR gap with a fake HAL.

Normal and ASan/UBSan executables MUST report the named known failures and
exit 1. This runner exits 0 only when that diagnostic is faithfully reproduced;
a compile error, sanitizer error or unexpectedly fixed behavior is not a pass.
No real MCU, DMA, cache, timer, conversion, network or board is exercised.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = ROOT / 'tools/AdcWireProbe'


def hashes():
    files = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    files += list((FW / 'tests/stubs').rglob('*.c')) + list((FW / 'tests/stubs').rglob('*.h'))
    files += list((ROOT / 'libs/FFT_lib/include').rglob('*.h'))
    files += [HERE / 'port_stop_diagnostic.c', HERE / 'run_port_stop_diagnostic.py']
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--out', type=Path, required=True)
    ap.add_argument('--cc', default='gcc')
    a = ap.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be NEW and outside checkout')
    before = hashes(); out.mkdir(parents=True)
    for name, opt in [('normal', ['-O2']), ('asan-ubsan',
            ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'])]:
        exe = out / name
        cmd = [a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + opt + [
            '-ffunction-sections', '-fdata-sections', '-I' + str(FW),
            '-I' + str(FW / 'tests/stubs'), '-I' + str(ROOT / 'libs/FFT_lib/include'),
            str(HERE / 'port_stop_diagnostic.c'), str(FW / 'tests/stubs/stub_impl.c'),
            '-Wl,--gc-sections', '-o', str(exe)]
        build = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (out / (name + '-build.log')).write_text(build.stdout)
        if build.returncode or not exe.is_file():
            raise RuntimeError(name + ': compile error is not a diagnostic')
        run = subprocess.run([str(exe)], cwd=ROOT, text=True, stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, timeout=30)
        (out / (name + '.log')).write_text(run.stdout)
        if (run.returncode != 1
                or run.stdout.count('FAIL STOP must preserve the latest simulated NDTR cursor') != 8
                or run.stdout.count('FAIL STOP must copy the simulated tail into staging') != 4
                or run.stdout.count('KNOWN PORT STOP GAP:') != 8
                or 'Port STOP diagnostic: 40 passed / 12 failed' not in run.stdout):
            raise RuntimeError(name + ': expected known-gap diagnostic missing; see log')
        print(name + ': 40 controls, 12 expected failures; NOT a fix', flush=True)
    if before != hashes():
        raise RuntimeError('sources changed during diagnostic')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('Fake-HAL reproduction only. A pre-stop live poll is not a hardware freeze contract.')
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr)
        sys.exit(2)
