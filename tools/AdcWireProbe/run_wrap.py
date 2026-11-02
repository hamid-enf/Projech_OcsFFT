#!/usr/bin/env python3
"""Portable + fake-HAL cross-wrap regression and targeted mutations.

Fresh scratch output outside checkout; GCC/ASan, never MCU, Windows or board.
Each mutant must build and fail a named assertion, not merely fail to compile.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = ROOT / 'tools/AdcWireProbe'
SRC = ('enf_crc.c', 'enf_config.c', 'enf_pack.c', 'enf_stream.c', 'enf_ctl.c',
       'enf_device.c', 'enf_fft.c', 'enf_dac.c', 'enf_pwm.c', 'enf_logic.c')


def manifest():
    files = list(FW.glob('*.c')) + list(FW.glob('*.h'))
    files += list((FW / 'tests/stubs').rglob('*.c')) + list((FW / 'tests/stubs').rglob('*.h'))
    files += list((ROOT / 'libs/FFT_lib/include').rglob('*.h'))
    files += [HERE / 'wrap_diagnostic.c', HERE / 'port_wrap_probe.c', HERE / 'firmware_wire.c', HERE / 'run_wrap.py']
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)}


def command(cc, source_root, exe, which, sanitize=False):
    f = source_root / 'firmware/enf'; here = source_root / 'tools/AdcWireProbe'
    flags = ['-std=c99', '-Wall', '-Wextra', '-Werror']
    flags += ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitize else ['-O2']
    if which == 'wire':
        return [cc] + flags + ['-I' + str(f)] + [str(f / n) for n in SRC] + [str(here / 'wrap_diagnostic.c'),
                '-Wl,--wrap=ENF_RawAdcPack', '-o', str(exe)]
    return [cc] + flags + ['-ffunction-sections', '-fdata-sections', '-I' + str(f),
            '-I' + str(f / 'tests/stubs'), '-I' + str(ROOT / 'libs/FFT_lib/include'),
            str(here / 'port_wrap_probe.c'), str(f / 'tests/stubs/stub_impl.c'),
            '-Wl,--gc-sections', '-o', str(exe)]


def run(cmd, cwd, timeout=60):
    return subprocess.run([str(x) for x in cmd], cwd=cwd, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, timeout=timeout)


def copy_inputs(dst):
    shutil.copytree(FW, dst / 'firmware/enf', ignore=shutil.ignore_patterns('build', '__pycache__'))
    (dst / 'tools').mkdir(parents=True)
    shutil.copytree(HERE, dst / 'tools/AdcWireProbe', ignore=shutil.ignore_patterns('__pycache__'))


def replace_exact(path, before, after, count=1):
    data = path.read_text()
    if data.count(before) < count:
        raise ValueError('mutation anchor missing: ' + str(path) + ' / ' + repr(before))
    path.write_text(data.replace(before, after, count))


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--out', type=Path, required=True)
    ap.add_argument('--cc', default='gcc')
    args = ap.parse_args(); out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be NEW and outside checkout')
    before = manifest(); out.mkdir(parents=True)
    for which in ('wire', 'port'):
        for sanitized in (False, True):
            label = which + ('-asan-ubsan' if sanitized else '-normal')
            exe = out / label
            build = run(command(args.cc, ROOT, exe, which, sanitized), ROOT)
            (out / (label + '-build.log')).write_text(build.stdout)
            if build.returncode: raise RuntimeError(label + ' failed to compile')
            result = run([exe], ROOT)
            (out / (label + '.log')).write_text(result.stdout)
            if result.returncode: raise RuntimeError(label + ' failed: ' + result.stdout)
            print(label + ': ' + result.stdout.strip(), flush=True)

    # Each entry targets one independent contract. Only named behavioral
    # failure after successful compilation counts as a killed mutation.
    mutations = [
        ('wide-engine-counter', 'port', 'firmware/enf/enf_stm32_port.c',
         'uint64_t w;                            /* absolute grid samples since START; poll-owned */',
         'uint32_t w;                            /* intentionally broken */', 'slowest wide channel'),
        ('wide-channel-order', 'port', 'firmware/enf/enf_stm32_port.c',
         'uint64_t w, oldest;', 'uint32_t w, oldest;', 'slowest wide channel'),
        ('packed-batch-index', 'wire', 'firmware/enf/enf_stream.c',
         'uint64_t n = n_from, end;', 'uint32_t n = (uint32_t)n_from, end;', 'wide RAW/packed exact sample'),
        ('timestamp-product', 'wire', 'firmware/enf/enf_stream.c',
         '    seconds = n / rate;\n    fraction = ((n % rate) * 1000000ull) / rate;\n'
         '    if (seconds > (UINT64_MAX - t0) / 1000000ull) return UINT64_MAX;\n'
         '    base = t0 + seconds * 1000000ull;\n'
         '    return fraction > UINT64_MAX - base ? UINT64_MAX : base + fraction;',
         '    seconds = n; fraction = rate; base = t0;\n'
         '    return base + (seconds * 1000000ull) / fraction;', 'wide RAW/packed exact sample'),
        ('k-alignment-low-word', 'wire', 'firmware/enf/enf_device.c',
         'uint32_t rem = (uint32_t)(dev->pack_pos % k);',
         'uint32_t rem = (uint32_t)dev->pack_pos % k;', 'K=7 loss/alignment/tail'),
        ('loss-clamp', 'wire', 'firmware/enf/enf_device.c',
         'if (lost > common) lost = common;', 'if (lost > common) lost = 0u;',
         'fast ring lap clamped'),
        ('wide-sample-hook', 'wire', 'firmware/enf/enf_internal.h',
         'if (dev->port->engine_status64 != NULL && dev->port->engine_sample64 != NULL)',
         'if (0 && dev->port->engine_status64 != NULL && dev->port->engine_sample64 != NULL)',
         'wide RAW/packed exact sample'),
        ('start-cursor-reset', 'wire', 'firmware/enf/enf_ctl.c',
         'dev->pack_pos = 0;                 /* R245a:',
         'dev->pack_pos = 123u;              /* R245a:', 'new START resets all wide counters'),
        ('stats-low-word', 'wire', 'firmware/enf/enf_stream.c',
         'wr32(dev->dg + h + 3, (uint32_t)dev->produced);',
         'wr32(dev->dg + h + 3, 0u);', 'legacy STATS encodes low words'),
    ]
    killed = 0
    for name, which, rel, old, new, witness in mutations:
        case = out / ('mutant-' + name); case.mkdir()
        source = case / 'source'; copy_inputs(source)
        replace_exact(source / rel, old, new)
        exe = case / 'probe'; build = run(command(args.cc, source, exe, which), source)
        (case / 'build.log').write_text(build.stdout)
        if build.returncode: raise RuntimeError(name + ': compile failure is NOT a killed mutant\n' + build.stdout)
        result = run([exe], source)
        (case / 'result.log').write_text(result.stdout)
        if result.returncode != 1 or ('FAIL ' + witness) not in result.stdout:
            raise RuntimeError(name + ': expected named behavioral failure/exit 1 was not observed\n' + result.stdout)
        killed += 1; print('MUTANT caught: ' + name + ' -> ' + witness, flush=True)
    if manifest() != before: raise RuntimeError('source changed during cross-wrap run')
    (out / 'source-sha256.json').write_text(json.dumps(before, sort_keys=True, indent=2) + '\n')
    print('cross-wrap mutants: %d/%d caught; source unchanged' % (killed, len(mutations)))
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR:', exc, file=sys.stderr)
        sys.exit(2)
