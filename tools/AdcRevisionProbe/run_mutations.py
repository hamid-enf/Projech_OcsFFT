#!/usr/bin/env python3
"""Mutation-check the H743 ADC revision readback against the port/HAL stub.

Uses the actual adapter and test sources, copying only mutated adapter text
into a NEW scratch directory outside the checkout. Test failures are evidence;
a compiler or runner failure is a setup error, not a killed mutant. This is
not an ARM build, a physical ADC test, or proof of the user's board revision.
"""

import argparse
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
FFT = ROOT / 'libs/FFT_lib/src'

BASE = [
    FW / (name + '.c') for name in (
        'enf_fft', 'enf_fft_engine', 'enf_crc', 'enf_config', 'enf_pack',
        'enf_stream', 'enf_logic')
] + [
    FFT / (name + '.c') for name in (
        'fft_analyzer', 'ffta_fft_ref_f32', 'ffta_window', 'ffta_metrics',
        'ffta_peak', 'ffta_interpolation', 'ffta_harmonic', 'ffta_noise',
        'ffta_preprocess', 'ffta_spectrum', 'ffta_math', 'ffta_memory',
        'ffta_profiler', 'ffta_config', 'ffta_ifft', 'ffta_mask')
] + [FW / 'tests/stubs/stub_impl.c', FW / 'tests/stubs/test_port_stub.c']

MUTATIONS = (
    ('no-revision-map',
     'field |= ADC_CFGR_RES_1 | ADC_CFGR_RES_0;', '(void)field;',
     'engine: HAL Rev-V 8-bit arms with exact RES readback'),
    ('ignore-revision',
     'if (bits == 8u && HAL_GetREVID() > REV_ID_Y) {', 'if (bits == 8u) {',
     'engine: HAL Rev-Y 8-bit arms with exact RES readback'),
    ('partial-field',
     'field |= ADC_CFGR_RES_1 | ADC_CFGR_RES_0;', 'field |= ADC_CFGR_RES_1;',
     'engine: HAL Rev-V 8-bit arms with exact RES readback'),
    ('disabled-readback',
     'if ((e->hadc.Instance->CFGR & ADC_CFGR_RES)\n'
     '        != port_adc_expected_res_field(resolution)) {',
     'if (((e->hadc.Instance->CFGR & ADC_CFGR_RES)\n'
     '        != port_adc_expected_res_field(resolution)) && 0) {',
     'engine: HAL Rev-Y rejects corrupted 8-bit readback'),
)


def run(cmd, cwd, log):
    result = subprocess.run(cmd, cwd=cwd, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, text=True)
    log.write_text(result.stdout, encoding='utf-8')
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--out', required=True, type=Path)
    ap.add_argument('--cc', default='gcc')
    args = ap.parse_args()
    out = args.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('--out must be a new directory outside the checkout')
    source = (FW / 'enf_stm32_port.c').read_text(encoding='utf-8')
    for name, old, _, _ in MUTATIONS:
        if source.count(old) != 1:
            print('SETUP ERROR: expected unique mutation anchor: ' + name, file=sys.stderr)
            return 2
    out.mkdir(parents=True)
    flags = ['-std=c99', '-Wall', '-Wextra', '-Werror', '-O2',
             '-I' + str(FW / 'tests'), '-I' + str(FW),
             '-I' + str(FW / 'tests/stubs'), '-I' + str(ROOT / 'libs/FFT_lib/include')]
    try:
        built = run([args.cc] + flags + ['-c'] + [str(p) for p in BASE],
                    out, out / 'compile-common.log')
        if built.returncode:
            print('SETUP ERROR: common compilation failed; see compile-common.log', file=sys.stderr)
            return 2
        objs = [str(out / (p.stem + '.o')) for p in BASE]
        if len(set(objs)) != len(objs) or not all(Path(p).is_file() for p in objs):
            print('SETUP ERROR: missing or ambiguous common objects', file=sys.stderr)
            return 2
        total = 0
        for name, old, new, expected in [('control', '', '', '')] + list(MUTATIONS):
            path = out / (name + '.c')
            path.write_text(source if name == 'control' else source.replace(old, new, 1),
                            encoding='utf-8')
            exe = out / name
            built = run([args.cc] + flags + [str(path)] + objs + ['-o', str(exe), '-lm'],
                        out, out / (name + '-build.log'))
            if built.returncode:
                print('SETUP ERROR: ' + name + ' did not compile; see build log', file=sys.stderr)
                return 2
            result = run([str(exe)], out, out / (name + '-run.log'))
            if name == 'control':
                match = re.search(r'firmware/enf port stub tests: (\d+)/(\d+)', result.stdout)
                ok = (result.returncode == 0 and match is not None
                      and int(match.group(1)) == int(match.group(2)) >= 199
                      and '[FAIL]' not in result.stdout)
            else:
                ok = result.returncode == 1 and '[FAIL] ' + expected in result.stdout
                total += int(ok)
            print(('PASS' if ok else 'FAIL') + ': ' + name)
            if not ok:
                print('unexpected exit/output: see ' + name + '-run.log', file=sys.stderr)
                return 1
        print('ADC REVISION MUTATIONS: {}/{} detected; control passed'.format(total, len(MUTATIONS)))
        return 0
    except OSError as exc:
        print('SETUP ERROR: ' + str(exc), file=sys.stderr)
        return 2


if __name__ == '__main__':
    sys.exit(main())
