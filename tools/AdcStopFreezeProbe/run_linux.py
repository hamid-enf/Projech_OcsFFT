#!/usr/bin/env python3
"""Test STOP's observed STM32 prefix with fake HAL and compilable mutants.

Never a board, an in-flight ADC conversion guarantee, or a complete STOP drain.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = ROOT / 'tools/AdcStopFreezeProbe'


def hashes():
    paths = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    paths += list((FW / 'tests/stubs').rglob('*.c')) + list((FW / 'tests/stubs').rglob('*.h'))
    paths += list((ROOT / 'libs/FFT_lib/include').rglob('*.h'))
    paths += [HERE / 'port_test.c', HERE / 'run_linux.py']
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}


def command(cc, root, exe, sanitized=False):
    f = root / 'firmware/enf'
    options = ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitized else ['-O2']
    return [cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + options + [
        '-ffunction-sections', '-fdata-sections', '-I' + str(f), '-I' + str(f / 'tests/stubs'),
        '-I' + str(ROOT / 'libs/FFT_lib/include'), str(root / 'tools/AdcStopFreezeProbe/port_test.c'),
        str(f / 'tests/stubs/stub_impl.c'), '-Wl,--wrap=SCB_InvalidateDCache_by_Addr',
        '-Wl,--wrap=HAL_ADC_Stop_DMA', '-Wl,--wrap=HAL_TIM_Base_Stop', '-Wl,--gc-sections', '-o', str(exe)]


def run(args, cwd):
    return subprocess.run([str(x) for x in args], cwd=str(cwd), stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, timeout=90)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--out', required=True, type=Path)
    p.add_argument('--cc', default='gcc')
    a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be NEW and outside checkout')
    before = hashes(); out.mkdir(parents=True)
    for label, sanitize in [('normal', False), ('asan-ubsan', True)]:
        exe = out / label
        build = run(command(a.cc, ROOT, exe, sanitize), ROOT)
        (out / (label + '-build.log')).write_text(build.stdout)
        if build.returncode or not exe.is_file():
            raise RuntimeError(label + ': compile failure, not a passing test')
        result = run([exe], ROOT); (out / (label + '.log')).write_text(result.stdout)
        if result.returncode or 'STOP FREEZE PREFIX: 57 passed / 0 failed' not in result.stdout:
            raise RuntimeError(label + ': behavioral test failed; see log')
        print(label + ': ' + result.stdout.strip(), flush=True)

    mutations = [
        ('skip-observation', 'frozen = port_engine_status64(ctx, read_pos, &observed_lost);',
         'frozen = 0u; (void)ctx; (void)read_pos;', 'stop snapshots the full observed common 64-bit prefix'),
        ('drop-loss-report', 'if (lost != NULL) *lost = observed_lost;',
         'if (lost != NULL) *lost = 0u;', 'stop reports already-observed overwritten prefix'),
        ('truncate-frozen-cursor', 'frozen = port_engine_status64(ctx, read_pos, &observed_lost);',
         'frozen = (uint32_t)port_engine_status64(ctx, read_pos, &observed_lost);',
         'stop snapshots the full observed common 64-bit prefix'),
        ('no-staging', 'adc_stage_copy_span(i, (uint32_t)e->w, delta);',
         'adc_stage_copy_span(i, (uint32_t)e->w, 0u);', 'each channel retains the exact sampled prefix'),
        ('wrong-sample-slot', 'return port_engine_sample(ch, (uint32_t)n, resolution);',
         'return port_engine_sample(ch, (uint32_t)n + 1u, resolution);', 'each channel retains the exact sampled prefix'),
        ('skip-some-timers', 'if ((adc_shared_tim6 == 0u || i == 0) &&',
         'if (i == 0 &&', 'all relevant timers stop before cache invalidation'),
        ('no-dma-abort', 'if (HAL_ADC_Stop_DMA(&enf_eng[i].hadc) != HAL_OK)',
         'if (((void)enf_eng[i].hadc, 0))', 'all three DMA abort calls are made'),
        ('keep-running', '        enf_eng[i].running = 0;\n        if (HAL_ADC_Stop_DMA',
         '        enf_eng[i].running = 1;\n        if (HAL_ADC_Stop_DMA', 'all three ADC DMA engines are stopped'),
        ('snapshot-before-halt',
         '    for (i = 0; i < 3; i++) {\n        if ((adc_shared_tim6 == 0u || i == 0) &&\n            HAL_TIM_Base_Stop(&enf_eng[i].htim) != HAL_OK)\n            result = -1;\n    }\n    frozen = port_engine_status64(ctx, read_pos, &observed_lost);',
         '    frozen = port_engine_status64(ctx, read_pos, &observed_lost);\n    for (i = 0; i < 3; i++) {\n        if ((adc_shared_tim6 == 0u || i == 0) &&\n            HAL_TIM_Base_Stop(&enf_eng[i].htim) != HAL_OK)\n            result = -1;\n    }',
         'all relevant timers stop before cache invalidation'),
        ('ignore-timer-error', 'HAL_TIM_Base_Stop(&enf_eng[i].htim) != HAL_OK)\n            result = -1;',
         'HAL_TIM_Base_Stop(&enf_eng[i].htim) != HAL_OK)\n            result = 0;',
         'timer HAL failure is reported without publishing a cursor'),
        ('ignore-adc-error', 'HAL_ADC_Stop_DMA(&enf_eng[i].hadc) != HAL_OK)\n            result = -1;',
         'HAL_ADC_Stop_DMA(&enf_eng[i].hadc) != HAL_OK)\n            result = 0;',
         'ADC HAL failure is reported without publishing a cursor'),
        ('publish-on-error', '    if (result == 0) {\n        if (observed_w != NULL)',
         '    if (1) {\n        if (observed_w != NULL)', 'timer HAL failure is reported without publishing a cursor'),
    ]
    with tempfile.TemporaryDirectory(prefix='stop-freeze-mutants-', dir=str(out)) as temp:
        base = Path(temp)
        for index, (name, old, new, witness) in enumerate(mutations):
            root = base / str(index)
            shutil.copytree(FW, root / 'firmware/enf', ignore=shutil.ignore_patterns('build', '__pycache__'))
            (root / 'tools').mkdir(parents=True)
            shutil.copytree(HERE, root / 'tools/AdcStopFreezeProbe', ignore=shutil.ignore_patterns('__pycache__'))
            source = root / 'firmware/enf/enf_stm32_port.c'
            text = source.read_text()
            if text.count(old) != 1: raise RuntimeError(name + ': mutation anchor is absent/ambiguous')
            source.write_text(text.replace(old, new, 1))
            exe = out / ('mutant-' + name)
            build = run(command(a.cc, root, exe), root)
            (out / ('mutant-' + name + '-build.log')).write_text(build.stdout)
            if build.returncode or not exe.is_file():
                raise RuntimeError(name + ': compile failure is not a killed mutant\n' + build.stdout)
            result = run([exe], root); (out / ('mutant-' + name + '.log')).write_text(result.stdout)
            if result.returncode != 1 or 'FAIL ' + witness not in result.stdout:
                raise RuntimeError(name + ': named behavioral failure not observed\n' + result.stdout)
            print('CAUGHT:', name, '->', witness, flush=True)
    if before != hashes(): raise RuntimeError('source changed during the test')
    (out / 'source-sha256.json').write_text(json.dumps(before, sort_keys=True, indent=2) + '\n')
    print('STOP FREEZE MUTANTS: %d/%d compilable and caught; fake HAL only' % (len(mutations), len(mutations)))
    return 0


if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr); sys.exit(2)
