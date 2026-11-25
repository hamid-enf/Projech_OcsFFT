#!/usr/bin/env python3
"""Negative controls for START failure evidence, not an ARM/board test.

Compile the real C controller and STM32 adapter against their separate host
fixtures. Each mutant is created only in a new output directory outside the
checkout. A compile/setup error is NOT counted as a detected mutation.
"""
import argparse
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
FFT = ROOT / 'libs/FFT_lib/src'

PORT_COMMON = [FW / (n + '.c') for n in (
    'enf_fft', 'enf_fft_engine', 'enf_crc', 'enf_config', 'enf_pack',
    'enf_stream', 'enf_logic')] + [FFT / (n + '.c') for n in (
    'fft_analyzer', 'ffta_fft_ref_f32', 'ffta_window', 'ffta_metrics',
    'ffta_peak', 'ffta_interpolation', 'ffta_harmonic', 'ffta_noise',
    'ffta_preprocess', 'ffta_spectrum', 'ffta_math', 'ffta_memory',
    'ffta_profiler', 'ffta_config', 'ffta_ifft', 'ffta_mask')] + [
        FW / 'tests/stubs/stub_impl.c', FW / 'tests/stubs/test_port_stub.c']
CTL_COMMON = [FW / (n + '.c') for n in (
    'enf_crc', 'enf_config', 'enf_pack', 'enf_stream', 'enf_device',
    'enf_fft', 'enf_dac', 'enf_pwm', 'enf_logic')] + [FW / 'tests/test_host.c']

PORT_MUTANTS = (
    ('wrong-stage', 'return adc_start_fail(ENF_ADC_START_RES_READBACK, i, resolution,',
     'return adc_start_fail(ENF_ADC_START_DMA_INIT, i, resolution,',
     'START diag: corrupt Rev-V 8-bit readback reports actual and expected bits'),
    ('zero-revision', 'adc_start_fault.revision = HAL_GetREVID();',
     'adc_start_fault.revision = 0u;',
     'START diag: invalid rate reports rate stage, revision and no engine'),
    ('hide-hal-status', 'return adc_start_fail(ENF_ADC_START_ADC_INIT, i, resolution, (uint8_t)hal,',
     'return adc_start_fail(ENF_ADC_START_ADC_INIT, i, resolution, 0xFFu,',
     'START diag: HAL stage 6 reports ADC2 and BUSY'),
    ('stale-fault', '    adc_start_fault_valid = 0u;\n    /* the window is real silicon',
     '    (void)adc_start_fault_valid;\n    /* the window is real silicon',
     'START diag: successful next START cannot replay an old fault'),
    ('skip-cleanup', '            while (--i >= 0) {\n                engine_disarm(i);',
     '            while (--i >= 0 && 0) {\n                engine_disarm(i);',
     'START diag: ADC2 DMA HAL failure records status and disarms ADC1'),
)
CTL_MUTANTS = (
    ('bad-version', "b[0] = 'A'; b[1] = 'S'; b[2] = 1u;",
     "b[0] = 'A'; b[1] = 'S'; b[2] = 2u;",
     'START diag: optional v1 evidence is byte-exact on PARAM'),
    ('wrong-revision-bytes', '(void)wr32b(b + 8, fault.revision);',
     '(void)wr32b(b + 8, fault.actual_res);',
     'START diag: optional v1 evidence is byte-exact on PARAM'),
    ('lose-optional-body', 'dev->port->engine_start_fault(dev->port->ctx, &fault) == 1)',
     'dev->port->engine_start_fault(dev->port->ctx, &fault) == 0)',
     'START diag: optional v1 evidence is byte-exact on PARAM'),
)


def run(cmd, cwd, log):
    result = subprocess.run(cmd, cwd=cwd, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, text=True)
    log.write_text(result.stdout, encoding='utf-8')
    return result


def suite(name, source, common, mutants, directory, cc, flags):
    directory.mkdir()
    text = source.read_text(encoding='utf-8')
    for label, old, _, _ in mutants:
        if text.count(old) != 1:
            raise RuntimeError('non-unique mutation anchor: ' + label)
    result = run([cc] + flags + ['-c'] + [str(p) for p in common],
                 directory, directory / 'common-build.log')
    if result.returncode:
        raise RuntimeError(name + ' common objects did not compile')
    objs = [str(directory / (p.stem + '.o')) for p in common]
    if len(set(objs)) != len(objs) or not all(Path(p).is_file() for p in objs):
        raise RuntimeError(name + ' common objects missing or ambiguous')
    detected = 0
    for label, old, new, expected in [('control', '', '', '')] + list(mutants):
        mutated = directory / (label + '.c')
        mutated.write_text(text if label == 'control' else text.replace(old, new, 1),
                           encoding='utf-8')
        exe = directory / label
        result = run([cc] + flags + [str(mutated)] + objs + ['-o', str(exe), '-lm'],
                     directory, directory / (label + '-build.log'))
        if result.returncode:
            raise RuntimeError(name + '/' + label + ' did not compile')
        result = run([str(exe)], directory, directory / (label + '-run.log'))
        if label == 'control':
            match = re.search(r'firmware/enf (?:port stub|host) tests: (\d+)/(\d+)', result.stdout)
            ok = result.returncode == 0 and match is not None and match.group(1) == match.group(2)
        else:
            ok = result.returncode == 1 and '[FAIL] ' + expected in result.stdout
            detected += int(ok)
        print(('PASS' if ok else 'FAIL') + ': ' + name + '/' + label, flush=True)
        if not ok:
            raise RuntimeError(name + '/' + label + ' had unexpected output')
    return detected


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--cc', default='gcc')
    args = parser.parse_args()
    out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        parser.error('--out must be a new directory outside the checkout')
    out.mkdir(parents=True)
    flags = ['-std=c99', '-Wall', '-Wextra', '-Werror', '-O2',
             '-I' + str(FW / 'tests'), '-I' + str(FW),
             '-I' + str(FW / 'tests/stubs'), '-I' + str(ROOT / 'libs/FFT_lib/include')]
    try:
        a = suite('port', FW / 'enf_stm32_port.c', PORT_COMMON, PORT_MUTANTS,
                  out / 'port', args.cc, flags)
        b = suite('controller', FW / 'enf_ctl.c', CTL_COMMON, CTL_MUTANTS,
                  out / 'controller', args.cc, flags)
    except (OSError, RuntimeError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        return 2
    print('START DIAGNOSTIC MUTATIONS: {}/{} detected; both controls passed'.format(
        a + b, len(PORT_MUTANTS) + len(CTL_MUTANTS)))
    return 0


if __name__ == '__main__':
    sys.exit(main())
