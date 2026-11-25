#!/usr/bin/env python3
"""Test optional observed-prefix STOP/MAXPERF integration; fake hardware only."""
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
HERE = ROOT / 'tools/AdcStopDrainProbe'
SOURCES = ('enf_crc.c', 'enf_config.c', 'enf_pack.c', 'enf_stream.c', 'enf_ctl.c',
           'enf_device.c', 'enf_fft.c', 'enf_dac.c', 'enf_pwm.c', 'enf_logic.c')


def hashes():
    files = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    files += list((FW / 'tests/stubs').rglob('*.c')) + list((FW / 'tests/stubs').rglob('*.h'))
    files += list((ROOT / 'libs/FFT_lib/include').rglob('*.h'))
    files += [HERE / 'stop_test.c', HERE / 'port_integration.c', HERE / 'run_linux.py',
              ROOT / 'tools/AdcWireProbe/firmware_wire.c']
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)}


def command(cc, root, exe, combined=False, sanitized=False):
    f = root / 'firmware/enf'
    flags = ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitized else ['-O2']
    cmd = [cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + flags + ['-I' + str(f)]
    if combined:
        cmd += ['-ffunction-sections', '-fdata-sections', '-I' + str(f / 'tests/stubs'),
                '-I' + str(ROOT / 'libs/FFT_lib/include')]
    cmd += [str(f / name) for name in SOURCES]
    if combined:
        cmd += [str(root / 'tools/AdcStopDrainProbe/port_integration.c'),
                str(f / 'tests/stubs/stub_impl.c'), '-Wl,--wrap=HAL_ADC_Stop_DMA', '-Wl,--gc-sections']
    else:
        cmd += [str(root / 'tools/AdcStopDrainProbe/stop_test.c'), '-Wl,--wrap=ENF_RawAdcPack', '-lm']
    return cmd + ['-o', str(exe)]


def run(cmd, cwd):
    return subprocess.run([str(x) for x in cmd], cwd=str(cwd), stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, timeout=90)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--cc', default='gcc')
    args = parser.parse_args(); out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        parser.error('out must be NEW and outside checkout')
    before = hashes(); out.mkdir(parents=True)
    for combined, name, summary in [(False, 'portable', 'STOP OBSERVED DRAIN: 107 passed / 0 failed'),
                                    (True, 'port-and-control', 'STOP PORT+CONTROL: 41 passed / 0 failed')]:
        for sanitized in (False, True):
            label = name + ('-asan-ubsan' if sanitized else '-normal')
            exe = out / label; built = run(command(args.cc, ROOT, exe, combined, sanitized), ROOT)
            (out / (label + '-build.log')).write_text(built.stdout)
            if built.returncode or not exe.is_file(): raise RuntimeError(label + ': compile failure, not a pass')
            tested = run([exe], ROOT); (out / (label + '.log')).write_text(tested.stdout)
            if tested.returncode or summary not in tested.stdout:
                raise RuntimeError(label + ': failed; see log\n' + tested.stdout)
            print(label + ': ' + tested.stdout.strip(), flush=True)

    mutations = [
        ('ignore-freeze-hook', 'enf_ctl.c', 'dev->port->engine_freeze64 != NULL) {',
         'dev->port->engine_freeze64 != NULL && 0u) {', 'freeze precedes sample reads and runs once', False),
        ('flush-before-freeze', 'enf_ctl.c', '        if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost)',
         '        flush_session_tail(dev);\n        if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost)',
         'held live tail is read only after freeze from the pack cursor', False),
        ('wrong-read-position', 'enf_ctl.c', 'engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost)',
         'engine_freeze64(dev->port->ctx, dev->produced, &w, &lost)',
         'held live tail is read only after freeze from the pack cursor', False),
        ('discard-frozen-cursor', 'enf_ctl.c', '        dev->produced = w;\n        if (lost != 0u)',
         '        dev->produced = dev->produced;\n        if (lost != 0u)', 'observed RAW tail retained exactly', False),
        ('do-not-clamp-loss', 'enf_ctl.c', 'if (lost > common) lost = common;',
         '(void)common;', 'loss clamps to the observed common prefix', False),
        ('omit-lost-samples', 'enf_ctl.c', '            dev->dropped += lost;',
         '            dev->dropped += 0u;', 'loss and K alignment drop only the observed partial grid', False),
        ('omit-dma-overruns', 'enf_ctl.c', '            dev->dma_overruns += lost;',
         '            dev->dma_overruns += 0u;', 'loss and K alignment drop only the observed partial grid', False),
        ('omit-k-realignment', 'enf_ctl.c', 'if (k > 1u && dev->pack_pos < dev->produced)',
         'if (0u && k > 1u && dev->pack_pos < dev->produced)',
         'K windows start at the original grid origin', False),
        ('omit-incomplete-window', 'enf_ctl.c', 'dev->dropped += dev->produced - dev->pack_pos;',
         'dev->dropped += 0u;', 'incomplete last K window is accounted without padding', False),
        ('omit-overflow-event', 'enf_ctl.c', '            (void)ENF_EmitOverflowEvent(dev);',
         '            (void)0;', 'overflow event names the frozen prefix and K-aligned drop', False),
        ('ignore-freeze-failure', 'enf_ctl.c',
         'if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost) != 0 ||\n            w < dev->produced)',
         'if (dev->port->engine_freeze64(dev->port->ctx, dev->pack_pos, &w, &lost) == 123)',
         'freeze failure refuses STOP without sample reads or success EOS', False),
        ('accept-stale-cursor', 'enf_ctl.c', '            w < dev->produced) {',
         '            0u) {', 'stale frozen cursor refuses instead of trusting an old buffer', False),
        ('no-sticky-fault', 'enf_ctl.c', '            dev->engine_freeze_fault = 1u;',
         '            dev->engine_freeze_fault = 0u;', 'unresolved freeze failure remains sticky on another STOP', False),
        ('allow-start-after-failure', 'enf_ctl.c',
         '        if (!dev->has_config) {\n            return ENF_ST_ORDER;                 /* the config-first law */\n        }\n        if (dev->engine_freeze_fault || dev->output_quiesce_fault || dev->logic.maxperf != 0u)\n            return ENF_ST_BUSY;',
         '        if (!dev->has_config) {\n            return ENF_ST_ORDER;                 /* the config-first law */\n        }\n        if ((0u && dev->engine_freeze_fault) || dev->output_quiesce_fault || dev->logic.maxperf != 0u)\n            return ENF_ST_BUSY;',
         'unresolved freeze failure blocks a fresh START', False),
        ('allow-maxperf-after-failure', 'enf_ctl.c',
         '    if (dev->engine_freeze_fault || dev->output_quiesce_fault) return ENF_ST_BUSY;\n    if (dev->logic_armed != 0u)',
         '    if ((0u && dev->engine_freeze_fault) || dev->output_quiesce_fault) return ENF_ST_BUSY;\n    if (dev->logic_armed != 0u)',
         'unresolved freeze failure blocks MAXPERF', False),
        ('retain-stale-eos-on-failure', 'enf_ctl.c',
         '            dev->eos_pending = 0u;\n            dev->cache_valid = 0u;',
         '            dev->eos_pending = 1u;\n            dev->cache_valid = 0u;',
         'freeze failure refuses STOP without sample reads or success EOS', False),
        ('no-maxperf-eos', 'enf_ctl.c',
         'if ((cmd == ENF_CMD_STOP || cmd == ENF_CMD_LOGIC_MAXPERF ||\n         cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending)',
         'if ((cmd == ENF_CMD_STOP || cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending)',
         'legacy MAXPERF emits EOS after its response', False),
        ('inline-maxperf-bypass', 'enf_logic.c',
         'if (dev->engine_freeze_fault && next.maxperf != 0u) return ENF_ST_BUSY;',
         'if (0u && dev->engine_freeze_fault && next.maxperf != 0u) return ENF_ST_BUSY;',
         'freeze failure blocks inline SET_LOGIC MAXPERF', False),
        ('finite-maxperf-bypass', 'enf_logic.c',
         '    dev->logic_refusal = 0;      /* R171.2: no stale diagnosis from a dead arm */\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         '    dev->logic_refusal = 0;      /* R171.2: no stale diagnosis from a dead arm */\n    if (0u && dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         'freeze failure blocks stale MAXPERF finite LA arm', False),
        ('live-maxperf-bypass', 'enf_logic.c',
         '    dev->logic_refusal = 0;\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         '    dev->logic_refusal = 0;\n    if (0u && dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         'freeze failure blocks stale MAXPERF live LA arm', False),
        ('block-ordinary-finite-la', 'enf_logic.c',
         '    dev->logic_refusal = 0;      /* R171.2: no stale diagnosis from a dead arm */\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         '    dev->logic_refusal = 0;      /* R171.2: no stale diagnosis from a dead arm */\n    if (dev->engine_freeze_fault) return ENF_ST_BUSY;',
         'ordinary finite LA can still arm after fault', False),
        ('block-ordinary-live-la', 'enf_logic.c',
         '    dev->logic_refusal = 0;\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;',
         '    dev->logic_refusal = 0;\n    if (dev->engine_freeze_fault) return ENF_ST_BUSY;',
         'ordinary live LA can still arm after fault', False),
        ('stm32-freeze-not-wired', 'enf_stm32_port.c',
         '    port_engine_sample64,\n    port_engine_freeze64\n};',
         '    port_engine_sample64,\n    NULL\n};',
         'STM32 vtable exposes the optional freeze contract', True),
    ]
    with tempfile.TemporaryDirectory(prefix='stop-drain-mutants-', dir=str(out)) as td:
        base = Path(td)
        for i, (name, file, old, new, witness, combined) in enumerate(mutations):
            root = base / str(i)
            shutil.copytree(FW, root / 'firmware/enf', ignore=shutil.ignore_patterns('build', '__pycache__'))
            (root / 'tools/AdcWireProbe').mkdir(parents=True)
            shutil.copy2(ROOT / 'tools/AdcWireProbe/firmware_wire.c', root / 'tools/AdcWireProbe/firmware_wire.c')
            shutil.copytree(HERE, root / 'tools/AdcStopDrainProbe', ignore=shutil.ignore_patterns('__pycache__'))
            source = root / 'firmware/enf' / file; text = source.read_text()
            if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous mutation anchor')
            source.write_text(text.replace(old, new, 1))
            if name == 'inline-maxperf-bypass':
                # R525 adds a second, independent check in the shared transition;
                # bypass BOTH guards to exercise the original unsafe behavior.
                ctl = root / 'firmware/enf/enf_ctl.c'
                guarded = '    if (dev->engine_freeze_fault || dev->output_quiesce_fault) return ENF_ST_BUSY;\n    if (dev->logic_armed != 0u)'
                ctext = ctl.read_text()
                if ctext.count(guarded) != 1: raise RuntimeError(name + ': transition guard anchor')
                ctl.write_text(ctext.replace(guarded, guarded.replace('if (dev->engine_freeze_fault || dev->output_quiesce_fault)',
                                                                      'if ((0u && dev->engine_freeze_fault) || dev->output_quiesce_fault)'), 1))
            exe = out / ('mutant-' + name); built = run(command(args.cc, root, exe, combined), root)
            (out / ('mutant-' + name + '-build.log')).write_text(built.stdout)
            if built.returncode or not exe.is_file():
                raise RuntimeError(name + ': compile error is NOT a caught mutant\n' + built.stdout)
            tested = run([exe], root); (out / ('mutant-' + name + '.log')).write_text(tested.stdout)
            if tested.returncode != 1 or 'FAIL ' + witness not in tested.stdout:
                raise RuntimeError(name + ': named behavioral failure absent\n' + tested.stdout)
            print('CAUGHT:', name, '->', witness, flush=True)
    if before != hashes(): raise RuntimeError('source changed during test')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('STOP DRAIN MUTANTS: %d/%d compilable and caught; no hardware proof' % (len(mutations), len(mutations)))
    return 0


if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr); sys.exit(2)
