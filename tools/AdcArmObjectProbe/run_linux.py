#!/usr/bin/env python3
"""Compile portable ENF C to Cortex-M7 objects and measure the ADC scratch ABI.

This is a cross-object probe, NOT a Cube/GCC firmware link, a libc/HAL/lwIP
build, board execution, stack/map measurement, or performance test. The
standalone string.h below provides declarations only, not implementations.
"""
import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
LEGACY = '4965fd1'
PRE_INTERLOCK = 'ee12b34'
NAMES = ('enf_crc', 'enf_config', 'enf_pack', 'enf_stream', 'enf_ctl',
         'enf_device', 'enf_fft', 'enf_dac', 'enf_pwm', 'enf_logic')
HEADER = '''#ifndef PROBE_ONLY_STRING_DECLS_H
#define PROBE_ONLY_STRING_DECLS_H
#include <stddef.h>
void *memcpy(void *, const void *, size_t);
void *memmove(void *, const void *, size_t);
void *memset(void *, int, size_t);
int memcmp(const void *, const void *, size_t);
size_t strlen(const char *);
int strcmp(const char *, const char *);
char *strncpy(char *, const char *, size_t);
#endif
'''


def sha(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda: f.read(1024 * 1024), b''):
            h.update(block)
    return h.hexdigest()


def source_hashes():
    paths = [FW / (n + '.c') for n in NAMES]
    paths += [FW / 'enf.h', FW / 'enf_internal.h', Path(__file__).resolve()]
    return {str(p.relative_to(ROOT)): sha(p) for p in paths}


def invoke(cmd, log=None):
    run = subprocess.run([str(x) for x in cmd], cwd=ROOT, text=True,
                         stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if log is not None:
        log.write_text(run.stdout, encoding='utf-8')
    if run.returncode:
        raise RuntimeError('command failed ({}): {}\n{}'.format(
            run.returncode, ' '.join(str(x) for x in cmd), run.stdout[-3000:]))
    return run.stdout


def verify_arm(obj):
    header = invoke(['readelf', '-h', obj])
    attrs = invoke(['readelf', '-A', obj])
    for token in ('ELF32', 'ARM', 'EABI', 'hard-float ABI'):
        if token not in header:
            raise RuntimeError(obj.name + ': unexpected ELF header: missing ' + token)
    for token in ('cortex-m7', 'v7E-M', 'Microcontroller', 'Thumb-2', 'VFP registers'):
        if token not in attrs:
            raise RuntimeError(obj.name + ': unexpected ARM ABI: missing ' + token)


def symbol_size(obj, name):
    symbols = invoke(['readelf', '-sW', obj])
    rows = [line.split() for line in symbols.splitlines() if line.split() and line.split()[-1] == name]
    if len(rows) != 1 or len(rows[0]) < 8 or rows[0][3] != 'OBJECT':
        raise RuntimeError(obj.name + ': expected one OBJECT symbol ' + name)
    return int(rows[0][2])


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--zig', type=Path, required=True, help='path to Zig 0.13.0 executable')
    p.add_argument('--out', type=Path, required=True, help='new scratch directory outside checkout')
    a = p.parse_args(); zig = a.zig.resolve(); out = a.out.resolve()
    if not zig.is_file(): p.error('Zig executable not found')
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be a new directory outside checkout')
    version = invoke([zig, 'version']).strip()
    if version != '0.13.0': p.error('this control requires Zig 0.13.0, got ' + version)
    before = source_hashes(); compiler_before = sha(zig); out.mkdir(parents=True)
    include = out / 'include'; include.mkdir(); (include / 'string.h').write_text(HEADER)
    flags = [zig, 'cc', '-target', 'thumb-freestanding-eabihf', '-mcpu=cortex_m7',
             '-std=gnu11', '-ffreestanding', '-Wall', '-Wextra', '-Werror', '-O2']
    for name in NAMES:
        obj = out / (name + '.o')
        invoke(flags + ['-I' + str(include), '-I' + str(FW), '-c', FW / (name + '.c'), '-o', obj],
               out / (name + '.log'))
        verify_arm(obj)
        print('PASS Cortex-M7 object ' + name, flush=True)

    legacy = invoke(['git', 'show', LEGACY + ':firmware/enf/enf.h'])
    previous = invoke(['git', 'show', PRE_INTERLOCK + ':firmware/enf/enf.h'])
    for label, text in (('old', legacy), ('pre_interlock', previous),
                        ('current', (FW / 'enf.h').read_text(encoding='utf-8'))):
        folder = out / label; folder.mkdir(); (folder / 'enf.h').write_text(text, encoding='utf-8')
    size_source = out / 'device-size.c'
    size_source.write_text('#include "enf.h"\nconst unsigned char device_size[sizeof(ENF_Device)] = {0};\n')
    sizes = {}
    for label in ('old', 'pre_interlock', 'current'):
        obj = out / (label + '-size.o')
        invoke(flags + ['-I' + str(out / label), '-c', size_source, '-o', obj])
        verify_arm(obj); sizes[label] = symbol_size(obj, 'device_size')
    port_source = out / 'port-size.c'
    port_source.write_text('#include "enf.h"\nconst unsigned char port_size[sizeof(ENF_Port)] = {0};\n')
    for label in ('old', 'pre_interlock', 'current'):
        obj = out / (label + '-port-size.o')
        invoke(flags + ['-I' + str(out / label), '-c', port_source, '-o', obj])
        verify_arm(obj); sizes[label + '_port'] = symbol_size(obj, 'port_size')
    sizes['port_delta'] = sizes['current_port'] - sizes['old_port']
    scratch_source = out / 'scratch-size.c'
    scratch_source.write_text('#include "enf.h"\nconst unsigned char scratch_size[sizeof(((ENF_Device *)0)->adc_packed_scratch)] = {0};\n')
    scratch_obj = out / 'scratch-size.o'
    invoke(flags + ['-I' + str(out / 'current'), '-c', scratch_source, '-o', scratch_obj])
    verify_arm(scratch_obj); sizes['scratch'] = symbol_size(scratch_obj, 'scratch_size')
    sizes['delta'] = sizes['current'] - sizes['old']
    sizes['interlock_delta'] = sizes['current'] - sizes['pre_interlock']
    sizes['interlock_port_delta'] = sizes['current_port'] - sizes['pre_interlock_port']
    if (sizes['scratch'] != 1472 or sizes['delta'] != 1536 or sizes['port_delta'] != 12
            or sizes['interlock_delta'] != 32 or sizes['interlock_port_delta'] != 0):
        raise RuntimeError('unexpected ARM scratch/structure delta: ' + repr(sizes))
    if before != source_hashes(): raise RuntimeError('source changed during cross-object probe')
    if compiler_before != sha(zig): raise RuntimeError('compiler changed during cross-object probe')
    metadata = {'legacy_git_revision': LEGACY, 'legacy_header_sha256': sha(out / 'old/enf.h'),
                'pre_interlock_git_revision': PRE_INTERLOCK, 'pre_interlock_header_sha256': sha(out / 'pre_interlock/enf.h'),
                'zig_version': version, 'zig_executable_sha256': compiler_before,
                'target': 'thumb-freestanding-eabihf / cortex_m7 / gnu11 / O2',
                'source_sha256': before, 'device_sizes_bytes': sizes,
                'limits': 'unlinked Cortex-M7 objects, stub string declarations; no HAL/lwIP, Cube link, execution or throughput'}
    (out / 'manifest.json').write_text(json.dumps(metadata, indent=2, sort_keys=True) + '\n')
    print('ARM ABI sizeof(ENF_Device): old {old}, current {current}, delta {delta}; scratch {scratch} bytes'.format(**sizes))
    print('ARM ABI sizeof(ENF_Port): old {old_port}, current {current_port}, delta {port_delta} bytes'.format(**sizes))
    print('ARM ABI R526 -> R527: device {pre_interlock} -> {current} (+{interlock_delta}); port {pre_interlock_port} -> {current_port} (+{interlock_port_delta})'.format(**sizes))
    print('ARM CROSS-OBJECT PROBE: {0}/{0} objects + ABI check passed; NOT a firmware build or board test'.format(len(NAMES)))
    return 0


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, ValueError, RuntimeError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        raise SystemExit(2)
