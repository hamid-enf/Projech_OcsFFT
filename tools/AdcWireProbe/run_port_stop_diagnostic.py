#!/usr/bin/env python3
"""Check the sampled STOP prefix against the real STM32 port and fake HAL.

Both builds must pass all cases. In-flight conversions after the snapshot,
whole unseen DMA laps, actual cache coherence and board STOP remain unproven.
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
        if (run.returncode != 0 or 'FAIL ' in run.stdout
                or run.stdout.count('OBSERVED PORT STOP PREFIX:') != 8
                or 'Port STOP observed-prefix probe: 52 passed / 0 failed' not in run.stdout):
            raise RuntimeError(name + ': sampled-prefix regression failed; see log')
        print(name + ': 52/0 observed-prefix controls (fake HAL, not a board)', flush=True)
    if before != hashes():
        raise RuntimeError('sources changed during diagnostic')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('Fake HAL only. A sampled NDTR prefix is not a complete physical freeze contract.')
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr)
        sys.exit(2)
