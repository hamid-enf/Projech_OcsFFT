#!/usr/bin/env python3
"""Run the real portable FFTA test and a behaviorally checked START-epoch mutant.

Host execution with the portable FFTA backend only; this is not an ARM/Cube
build, a hardware FFT comparison, a timing test or a board acquisition.
"""
import argparse
import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
LIB = ROOT / 'libs/FFT_lib'
FFTA = ('fft_analyzer', 'ffta_fft_ref_f32', 'ffta_window', 'ffta_metrics',
        'ffta_peak', 'ffta_interpolation', 'ffta_harmonic', 'ffta_noise',
        'ffta_preprocess', 'ffta_spectrum', 'ffta_math', 'ffta_memory',
        'ffta_profiler', 'ffta_config', 'ffta_ifft', 'ffta_mask')
PORTABLE = ('enf_crc', 'enf_config', 'enf_pack', 'enf_stream', 'enf_ctl',
            'enf_device', 'enf_fft', 'enf_fft_engine', 'enf_dac', 'enf_pwm', 'enf_logic')

def hashes():
    paths = [FW / (name + '.c') for name in PORTABLE]
    paths += list(FW.glob('*.h')) + [FW / 'tests/test_ffta_parity.c', Path(__file__).resolve()]
    paths += [LIB / 'src' / (name + '.c') for name in FFTA]
    paths += list((LIB / 'include').rglob('*.h'))
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted(set(paths))}

def invoke(command, log):
    result = subprocess.run([str(x) for x in command], cwd=ROOT, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log.write_text(result.stdout, encoding='utf-8')
    return result

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--out', type=Path, required=True, help='new scratch directory outside checkout')
    p.add_argument('--cc', default='gcc'); a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('--out must be a NEW directory outside checkout')
    before = hashes(); out.mkdir(parents=True)
    source = (FW / 'enf_ctl.c').read_text(encoding='utf-8')
    anchor = 'dev->fft_last_cursor = 0;          /* START epoch, even when SID repeats */'
    if source.count(anchor) != 1: raise RuntimeError('mutation anchor is not unique')
    mutated = out / 'enf_ctl_mutant.c'
    mutated.write_text(source.replace(anchor, '(void)dev->fft_last_cursor; /* intentionally fails to reset */', 1),
                       encoding='utf-8')
    for label in ('control', 'mutant'):
        exe = out / label
        src = [LIB / 'src' / (name + '.c') for name in FFTA]
        src += [mutated if label == 'mutant' and name == 'enf_ctl' else FW / (name + '.c')
                for name in PORTABLE]
        cmd = [a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror', '-O2', '-I' + str(FW),
               '-I' + str(FW / 'tests'), '-I' + str(LIB / 'include')]
        build = invoke(cmd + src + [FW / 'tests/test_ffta_parity.c', '-o', exe, '-lm'],
                       out / (label + '-build.log'))
        if build.returncode or not exe.is_file():
            raise RuntimeError(label + ': build failure does not count as a mutation catch')
        run = invoke([exe], out / (label + '-result.log'))
        match = re.search(r'firmware/enf FFTA parity tests: (\d+)/(\d+)', run.stdout)
        if not match: raise RuntimeError(label + ': missing battery summary')
        if label == 'control':
            if run.returncode or match.group(1) != match.group(2) or int(match.group(2)) < 34:
                raise RuntimeError('control did not pass its complete battery')
            print('FFT epoch control: ' + match.group(0), flush=True)
        else:
            wanted = '[FAIL] fft-wide: repeated SID emits first new-epoch window without waiting'
            if run.returncode != 1 or wanted not in run.stdout:
                raise RuntimeError('mutant must compile and trip the named behavioral assertion')
            print('FFT epoch mutation: 1/1 caught by named repeated-SID assertion', flush=True)
    if hashes() != before: raise RuntimeError('source changed during epoch test')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    return 0

if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, ValueError) as e:
        print('SETUP/TEST ERROR: ' + str(e), file=sys.stderr)
        raise SystemExit(2)
