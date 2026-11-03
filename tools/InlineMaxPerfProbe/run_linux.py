#!/usr/bin/env python3
"""Behavioral and mutation tests for inline MAXPERF; synthetic ports, no board."""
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
SOURCES = ('enf_crc.c', 'enf_config.c', 'enf_pack.c', 'enf_stream.c', 'enf_ctl.c',
           'enf_device.c', 'enf_fft.c', 'enf_dac.c', 'enf_pwm.c', 'enf_logic.c')
PROBES = ('tools/AdcWireProbe/firmware_wire.c', 'tools/AdcStopDrainProbe/stop_test.c',
          'tools/InlineMaxPerfProbe/inline_test.c', 'tools/InlineMaxPerfProbe/run_linux.py')


def hashes():
    paths = list(FW.glob('*.c')) + list(FW.glob('*.h')) + [ROOT / p for p in PROBES]
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}


def run(args, cwd):
    return subprocess.run([str(a) for a in args], cwd=cwd, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, timeout=90)


def compile_cmd(cc, root, exe, sanitized=False):
    fw = root / 'firmware/enf'
    flags = ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitized else ['-O2']
    return [cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + flags + ['-I' + str(fw)] + \
           [str(fw / f) for f in SOURCES] + [str(root / PROBES[2]),
           '-Wl,--wrap=ENF_RawAdcPack', '-lm', '-o', str(exe)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--cc', default='gcc')
    args = parser.parse_args(); out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        parser.error('out must be NEW and outside the checkout')
    before = hashes(); out.mkdir(parents=True)
    for sanitized in (False, True):
        label = 'asan-ubsan' if sanitized else 'normal'
        exe = out / label
        built = run(compile_cmd(args.cc, ROOT, exe, sanitized), ROOT)
        (out / (label + '-build.log')).write_text(built.stdout)
        if built.returncode or not exe.is_file(): raise RuntimeError(label + ': build failure, not a pass\n' + built.stdout)
        tested = run([exe], ROOT); (out / (label + '.log')).write_text(tested.stdout)
        if tested.returncode or 'INLINE MAXPERF: 23 passed / 0 failed' not in tested.stdout:
            raise RuntimeError(label + ': behavioral failure\n' + tested.stdout)
        print(label + ': ' + tested.stdout.strip(), flush=True)
    mutations = [
        ('skip-inline-transition', 'enf_ctl.c',
         'lg_st = logic_maxperf_transition(dev, next.maxperf);', 'lg_st = ENF_ST_OK;',
         'inline ON freezes observed ADC prefix before config'),
        ('no-adc-stop', 'enf_ctl.c',
         '        uint8_t c, m;\n        if (dev->streaming) {',
         '        uint8_t c, m;\n        if (0u && dev->streaming) {',
         'inline ON freezes observed ADC prefix before config'),
        ('no-dac-stop', 'enf_ctl.c',
         'if (dev->port != NULL && dev->port->dac_stop != NULL) {',
         'if (0u && dev->port != NULL && dev->port->dac_stop != NULL) {',
         'inline ON quiesces DAC PWM and armed LA'),
        ('no-pwm-stop', 'enf_ctl.c',
         'if (dev->port != NULL && dev->port->pwm_pattern_stop != NULL) {',
         'if (0u && dev->port != NULL && dev->port->pwm_pattern_stop != NULL) {',
         'inline ON quiesces DAC PWM and armed LA'),
        ('no-logic-stop', 'enf_ctl.c', '(void)ENF_LogicStop(dev);', '(void)dev;',
         'inline ON quiesces DAC PWM and armed LA'),
        ('wrong-enable-callback', 'enf_ctl.c',
         'dev->port->logic_maxperf(dev->port->ctx, 1u);',
         'dev->port->logic_maxperf(dev->port->ctx, 0u);',
         'inline ON quiesces DAC PWM and armed LA'),
        ('no-disable-callback', 'enf_ctl.c',
         'dev->port->logic_maxperf(dev->port->ctx, 0u);', '(void)dev;',
         'inline OFF calls the same hardware release path'),
        ('premature-transition', 'enf_ctl.c',
         '            ENF_LogicConfig next;\n            lg_st = ENF_LogicPrepare',
         '            ENF_LogicConfig next;\n            (void)logic_maxperf_transition(dev, 1u);\n            lg_st = ENF_LogicPrepare',
         'invalid inline ON is refused before any hardware change'),
        ('ignore-freeze-failure', 'enf_ctl.c',
         '        uint8_t c, m;\n        if (dev->streaming) {\n            uint8_t stop_st = stop_session(dev);\n            if (stop_st != ENF_ST_OK) return stop_st;',
         '        uint8_t c, m;\n        if (dev->streaming) {\n            uint8_t stop_st = stop_session(dev);\n            if (0u && stop_st != ENF_ST_OK) return stop_st;',
         'inline freeze failure returns BUSY without config or output changes'),
        ('no-inline-eos', 'enf_ctl.c',
         'if ((cmd == ENF_CMD_STOP || cmd == ENF_CMD_LOGIC_MAXPERF ||\n         cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending)',
         'if ((cmd == ENF_CMD_STOP || cmd == ENF_CMD_LOGIC_MAXPERF) && dev->eos_pending)',
         'inline ON submits EOS for ended SID after response'),
        ('reenter-same-mode', 'enf_ctl.c',
         'if (next.maxperf != dev->logic.maxperf) {', 'if (1u) {',
         'same-mode lane update preserves the active LA stream'),
        ('direct-api-bypass', 'enf_logic.c',
         'if (next.maxperf != dev->logic.maxperf) return ENF_ST_ORDER;',
         'if (0u && next.maxperf != dev->logic.maxperf) return ENF_ST_ORDER;',
         'direct config API cannot bypass MAXPERF transition'),
        ('allow-faulted-off', 'enf_ctl.c',
         '    if (dev->engine_freeze_fault) return ENF_ST_BUSY;\n    if (dev->logic_armed != 0u)',
         '    if (en != 0u && dev->engine_freeze_fault) return ENF_ST_BUSY;\n    if (dev->logic_armed != 0u)',
         'explicit OFF refuses a faulted active mode without callback'),
        ('keep-held-pwm', 'enf_ctl.c',
         '            dev->pwm.pat[m].hold_start = 0u;',
         '            dev->pwm.pat[m].hold_start = dev->pwm.pat[m].hold_start;',
         'inline ON quiesces DAC PWM and armed LA'),
        ('repeat-retry', 'enf_ctl.c',
         'if (dev->cache_valid && dev->cache_cmd == cmd && dev->cache_seq == seq)',
         'if (0u && dev->cache_valid && dev->cache_cmd == cmd && dev->cache_seq == seq)',
         'inline ON retry neither repeats hardware actions nor EOS'),
        ('ignore-last-mode-tag', 'enf_logic.c', '            next.maxperf = v[0];',
         '            if (i == 0) next.maxperf = v[0];',
         'legacy duplicate TLV final value uses one safe transition'),
    ]
    with tempfile.TemporaryDirectory(prefix='inline-mutants-', dir=out) as tmp:
        for i, (name, file, old, new, witness) in enumerate(mutations):
            root = Path(tmp) / str(i)
            shutil.copytree(FW, root / 'firmware/enf', ignore=shutil.ignore_patterns('build', '__pycache__'))
            for rel in PROBES[:3]:
                dst = root / rel; dst.parent.mkdir(parents=True, exist_ok=True); shutil.copy2(ROOT / rel, dst)
            path = root / 'firmware/enf' / file; text = path.read_text()
            if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous mutation anchor')
            path.write_text(text.replace(old, new, 1)); exe = out / ('mutant-' + name)
            built = run(compile_cmd(args.cc, root, exe), root)
            (out / ('mutant-' + name + '-build.log')).write_text(built.stdout)
            if built.returncode or not exe.is_file(): raise RuntimeError(name + ': compile error is NOT a caught mutant\n' + built.stdout)
            tested = run([exe], root); (out / ('mutant-' + name + '.log')).write_text(tested.stdout)
            if tested.returncode != 1 or 'FAIL ' + witness not in tested.stdout:
                raise RuntimeError(name + ': named behavioral failure absent\n' + tested.stdout)
            print('CAUGHT:', name, '->', witness, flush=True)
    if before != hashes(): raise RuntimeError('source changed during test')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('INLINE MAXPERF MUTANTS: %d/%d compilable and caught; synthetic only' % (len(mutations), len(mutations)))
    return 0


if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr); sys.exit(2)
