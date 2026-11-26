#!/usr/bin/env python3
"""Negative controls for the real-port fake-MDMA harness; never edits sources.
Linux/ELF, cc and low non-PIE static addresses required. Not a board test.
"""
from pathlib import Path
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
PORT = HERE.parent / 'enf_stm32_port.c'
HARNESS = HERE / 'test_mdma_host.c'
MUTATIONS = {
    'premature publication': ('    job->busy = 1u;\n    __DMB();',
                              '    job->busy = 1u;\n    enf_eng[ch].w = new_w;\n    __DMB();'),
    'drop second segment': ('} else if (job->next_segment < job->segment_count) {',
                            '} else if (0u && job->next_segment < job->segment_count) {'),
    'skip TC validity guard': ('uint8_t tc_changed = (tc_after != job->tc_snapshot);',
                               'uint8_t tc_changed = (tc_after != job->tc_snapshot) && 0u;'),
    'skip margin validity guard': ('uint8_t late = ((uint64_t)source_elapsed * 2ull >= job->source_margin_cycles);',
                                   'uint8_t late = ((uint64_t)source_elapsed * 2ull >= job->source_margin_cycles) && 0u;'),
    'accept invalid MDMA config': ('return adc_stage_mdma_config_errors(h) == 0u;',
                                   'return adc_stage_mdma_config_errors(h) == 0u || 1;'),
    'publish failed span as valid': ('        e->stage_valid_from = job->end_w;\n        e->w = job->end_w;',
                                     '        e->w = job->end_w;'),
    'no recovery on later START': ('if (adc_stage_mdma_ready == 0u && adc_stage_mdma_guard_rearm != 0u) {',
                                   'if (0u && adc_stage_mdma_ready == 0u && adc_stage_mdma_guard_rearm != 0u) {'),
    'rearm after hardware error': ('if (failed != 0u) adc_stage_mdma_guard_rearm = 0u;',
                                    'if (failed != 0u) adc_stage_mdma_guard_rearm = 1u;'),
    'ignore HAL abort failure': ('if (HAL_MDMA_Abort(h) != HAL_OK) return -1;',
                                 'if (HAL_MDMA_Abort(h) != HAL_OK) { /* mutant */ }'),
    'keep guard rearm after failed abort': ('        adc_stage_mdma_guard_rearm = 0u;\n        if (h == NULL || h->Instance == NULL || h->Instance == MDMA_Channel0) return -1;',
                                            '        if (h == NULL || h->Instance == NULL || h->Instance == MDMA_Channel0) return -1;'),
    'allow reserved Channel0 binding': ('    if (h->Instance == MDMA_Channel0) return 16384u;', '    if (0) return 16384u;'),
    'allow alias binding': ('            errors |= 32768u;', '            errors |= 0u;'),
}


def main():
    port = PORT.read_text(); test = HARNESS.read_text()
    with tempfile.TemporaryDirectory(prefix='enf-mdma-mutants-') as d:
        temp = Path(d)
        for name, mutation in [('control', None)] + list(MUTATIONS.items()):
            code = port
            if mutation:
                old, new = mutation
                if code.count(old) != 1:
                    raise RuntimeError('mutation anchor is not unique: ' + name)
                code = code.replace(old, new, 1)
            p = temp / 'mutant.c'; p.write_text(code)
            t = temp / 'test.c'
            t.write_text(test.replace('#include "../enf_stm32_port.c"', '#include "' + str(p) + '"'))
            exe = temp / 'probe'
            cmd = ['cc', '-std=c99', '-Wall', '-Wextra', '-Werror', '-O2', '-fno-pie', '-no-pie',
                   '-ffunction-sections', '-fdata-sections', '-Wl,--gc-sections', '-DENF_ADC_STAGE_USE_MDMA',
                   '-DENF_TEST_DWT_AUTO', '-DENF_ADC_MDMA_HANDLE_CH1=fake_stage_handle1',
                   '-DENF_ADC_MDMA_HANDLE_CH2=fake_stage_handle2', '-DENF_ADC_MDMA_HANDLE_CH3=fake_stage_handle3',
                   '-I'+str(HERE), '-I'+str(HERE/'stubs'), '-I'+str(HERE.parent),
                   '-I'+str(ROOT/'libs/FFT_lib/include'), str(t), str(HERE/'stubs/stub_impl.c'),
                   str(HERE.parent/'enf_prof.c'), '-lm', '-o', str(exe)]
            subprocess.run(cmd, check=True)
            result = subprocess.run([str(exe)], text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=30)
            if (result.returncode == 0) != (mutation is None):
                raise RuntimeError(name + ' was not detected as expected:\n' + result.stdout)
            print('PASS ' + name + (' (real source)' if mutation is None else ' (mutant rejected)'))
    print('Fake HAL only; mutant detection does not prove physical losslessness.')


if __name__ == '__main__':
    main()
