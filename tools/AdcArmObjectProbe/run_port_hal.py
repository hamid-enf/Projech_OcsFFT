#!/usr/bin/env python3
"""Compile STM32 port objects with the user's Cube H743 HAL headers.

The archive lacks the complete lwIP middleware: test-only lwIP and libc
headers are used. Also exercises optional CRC behavior with a separate fake
HAL and named mutants. Neither is a Cube/GCC link, MCU execution, hardware
CRC/throughput test, WPF build, or proof that the device's RAM map fits.
"""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import shutil
import stat
import subprocess
import sys
import zipfile

from run_linux import verify_arm

ROOT = Path(__file__).resolve().parents[2]
FW = ROOT / 'firmware/enf'
HERE = ROOT / 'tools/AdcArmObjectProbe'
CUBE_HASH = '032fb4d30ab2ee83a96dfc8261b0c5d2b7abf81a79ce462af6c1fb098c01bc87'
ZIP_ROOT = 'projeh_ocs_fft_v0.21/'
INCLUDES = (ZIP_ROOT + 'Core/Inc/', ZIP_ROOT + 'Drivers/STM32H7xx_HAL_Driver/Inc/',
            ZIP_ROOT + 'Drivers/CMSIS/Device/ST/STM32H7xx/Include/',
            ZIP_ROOT + 'Drivers/CMSIS/Include/')
STRING_H = '''#ifndef PROBE_ONLY_STRING_DECLS_H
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
    return hashlib.sha256(path.read_bytes()).hexdigest()


def source_hashes():
    files = list(FW.glob('*.h')) + [FW / 'enf_stm32_port.c', FW / 'enf_crc.c']
    files += list((FW / 'tests/stubs').glob('*.h')) + list((FW / 'tests/stubs').glob('*.c'))
    files += list((FW / 'tests/stubs/lwip').rglob('*.h'))
    files += list((ROOT / 'libs/FFT_lib/include').glob('*.h'))
    files += [HERE / 'crc_fake_probe.c', HERE / 'run_port_hal.py', HERE / 'run_linux.py']
    return {str(p.relative_to(ROOT)): sha(p) for p in sorted(set(files))}


def invoke(cmd, log, cwd=ROOT):
    result = subprocess.run([str(x) for x in cmd], cwd=cwd, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log.write_text(result.stdout, encoding='utf-8')
    return result


def extract_headers(archive, target):
    count = 0
    with zipfile.ZipFile(archive) as z:
        for info in z.infolist():
            name = info.filename
            if not name.startswith(INCLUDES) or info.is_dir(): continue
            parts = PurePosixPath(name).parts
            if not parts or any(x in ('', '.', '..') for x in parts) or name.startswith('/'):
                raise RuntimeError('unsafe archive path')
            if stat.S_ISLNK(info.external_attr >> 16): raise RuntimeError('symlink in header archive')
            dst = target.joinpath(*parts)
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(z.read(info)); count += 1
    if count < 20: raise RuntimeError('Cube archive lacks the expected HAL/CMSIS headers')
    return count


def fake_command(cc, source, exe, sanitize=False):
    fw = source / 'firmware/enf'; probe = source / 'tools/AdcArmObjectProbe/crc_fake_probe.c'
    flags = ['-std=c99', '-Wall', '-Wextra', '-Werror']
    flags += ['-O1', '-g', '-fsanitize=address,undefined', '-fno-pie', '-no-pie'] if sanitize else ['-O2']
    return [cc] + flags + ['-ffunction-sections', '-fdata-sections', '-I' + str(fw),
            '-I' + str(fw / 'tests/stubs'), '-I' + str(ROOT / 'libs/FFT_lib/include'),
            probe, fw / 'tests/stubs/stub_impl.c', fw / 'enf_crc.c', '-Wl,--gc-sections', '-o', exe]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--zig', type=Path, required=True)
    p.add_argument('--out', type=Path, required=True)
    p.add_argument('--cube-zip', type=Path, default=ROOT / 'projeh_ocs_fft_v0.21.zip')
    p.add_argument('--cc', default='gcc'); a = p.parse_args()
    zig = a.zig.resolve(); out = a.out.resolve(); archive = a.cube_zip.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be NEW and outside checkout')
    if not zig.is_file() or not archive.is_file(): p.error('compiler or Cube archive is missing')
    if sha(archive) != CUBE_HASH: p.error('unexpected Cube archive SHA-256')
    version = subprocess.check_output([str(zig), 'version'], text=True).strip()
    if version != '0.13.0': p.error('this probe requires Zig 0.13.0')
    before = source_hashes(); compiler_hash = sha(zig); out.mkdir(parents=True)
    count = extract_headers(archive, out / 'cube'); cube = out / 'cube' / ZIP_ROOT.rstrip('/')
    include = out / 'include'; include.mkdir()
    (include / 'stdio.h').write_text('#ifndef _STDIO_H\n#define _STDIO_H\nint printf(const char *, ...);\n#endif\n')
    (include / 'math.h').write_text('#ifndef _MATH_H\n#define _MATH_H\n#endif\n')
    (include / 'string.h').write_text(STRING_H)
    incs = [include, FW, cube / 'Core/Inc', cube / 'Drivers/STM32H7xx_HAL_Driver/Inc',
            cube / 'Drivers/CMSIS/Device/ST/STM32H7xx/Include', cube / 'Drivers/CMSIS/Include',
            FW / 'tests/stubs', ROOT / 'libs/FFT_lib/include']
    flags = [zig, 'cc', '-target', 'thumb-freestanding-eabihf', '-mcpu=cortex_m7',
             '-std=gnu11', '-ffreestanding', '-Wall', '-Wextra', '-Werror', '-O2',
             '-DSTM32H743xx', '-DUSE_HAL_DRIVER', '-DUSE_PWR_LDO_SUPPLY', '-H']
    flags += ['-I' + str(x) for x in incs]
    for mode in ('software', 'hardware-crc'):
        obj = out / (mode + '.o')
        result = invoke(flags + (['-DENF_CRC_HW'] if mode == 'hardware-crc' else [])
                        + ['-c', FW / 'enf_stm32_port.c', '-o', obj], out / (mode + '-build.log'))
        if result.returncode or not obj.is_file():
            raise RuntimeError(mode + ' cross-object compile failed:\n' + result.stdout[-3000:])
        provenance = [cube / 'Drivers/STM32H7xx_HAL_Driver/Inc/stm32h7xx_hal.h',
                      cube / 'Drivers/CMSIS/Device/ST/STM32H7xx/Include/stm32h743xx.h',
                      cube / 'Core/Inc/usart.h', FW / 'tests/stubs/lwip.h']
        for header in provenance:
            if str(header) not in result.stdout:
                raise RuntimeError(mode + ': missing include provenance for ' + str(header))
        verify_arm(obj)
        symbols = subprocess.check_output(['readelf', '-sW', str(obj)], text=True)
        if 'port_engine_status64' not in symbols or 'ENF_DeviceInstance' not in symbols:
            raise RuntimeError(mode + ': required actual port symbols missing')
        if mode == 'hardware-crc' and 'ENF_Crc16' not in symbols:
            raise RuntimeError('optional CRC override not compiled')
        print('PASS real H743 HAL/CMSIS + fake lwIP cross-object: ' + mode, flush=True)

    for san in (False, True):
        label = 'crc-sanitized' if san else 'crc-normal'; exe = out / label
        build = invoke(fake_command(a.cc, ROOT, exe, san), out / (label + '-build.log'))
        if build.returncode or not exe.is_file(): raise RuntimeError(label + ': fake build failure')
        result = invoke([exe], out / (label + '-result.log'))
        if result.returncode or 'STM32 CRC fake-HAL guard: 12/12 passed' not in result.stdout:
            raise RuntimeError(label + ': behavioral control failed\n' + result.stdout)
        print(label + ': 12/12 passed', flush=True)

    mutations = (
        ('polynomial-default-flag', 'hwcrc.Init.DefaultPolynomialUse    = DEFAULT_POLYNOMIAL_DISABLE;',
         'hwcrc.Init.DefaultPolynomialUse    = DISABLE;', 'real-HAL field values arm hardware only after both CRC vectors'),
        ('init-default-flag', 'hwcrc.Init.DefaultInitValueUse     = DEFAULT_INIT_VALUE_DISABLE;',
         'hwcrc.Init.DefaultInitValueUse     = DISABLE;', 'real-HAL field values arm hardware only after both CRC vectors'),
        ('wrong-polynomial', 'hwcrc.Init.GeneratingPolynomial    = 0x8005u;',
         'hwcrc.Init.GeneratingPolynomial    = 0x1021u;', 'real-HAL field values arm hardware only after both CRC vectors'),
        ('first-vector-ignored', 'hwcrc_ok = hwcrc_ok && ((uint16_t)(got & 0xFFFFu) == 0xFDA9u);',
         'hwcrc_ok = ((uint16_t)(got & 0xFFFFu) == 0xFDA9u);', 'first boot vector mismatch keeps the software fallback'),
        ('fallback-bypassed', 'if (hwcrc_ok && n > 0u)', 'if (n > 0u)', 'HAL init failure keeps the software fallback'),
    )
    for name, old, new, expected in mutations:
        folder = out / ('mutant-' + name); source = folder / 'source'; folder.mkdir()
        shutil.copytree(FW, source / 'firmware/enf', ignore=shutil.ignore_patterns('build', '__pycache__'))
        target = source / 'tools/AdcArmObjectProbe'; target.mkdir(parents=True)
        shutil.copy2(HERE / 'crc_fake_probe.c', target / 'crc_fake_probe.c')
        changed = source / 'firmware/enf/enf_stm32_port.c'; text = changed.read_text()
        if text.count(old) != 1: raise RuntimeError(name + ': mutation anchor not unique')
        changed.write_text(text.replace(old, new, 1)); exe = folder / 'probe'
        build = invoke(fake_command(a.cc, source, exe), folder / 'build.log', source)
        if build.returncode or not exe.is_file(): raise RuntimeError(name + ': compile failure is not a catch')
        result = invoke([exe], folder / 'result.log', source)
        if result.returncode != 1 or 'FAIL ' + expected not in result.stdout:
            raise RuntimeError(name + ': expected named behavioral failure/exit 1 was not observed')
        print('CAUGHT CRC mutant: ' + name, flush=True)
    if source_hashes() != before or sha(zig) != compiler_hash or sha(archive) != CUBE_HASH:
        raise RuntimeError('source/compiler/archive changed during probe')
    metadata = {'cube_zip_sha256': CUBE_HASH, 'cube_headers_extracted': count,
                'zig_version': version, 'zig_sha256': compiler_hash, 'source_sha256': before,
                'limits': 'H743 HAL headers and target object only; fake lwIP/libc, fake CRC, no link or board'}
    (out / 'manifest.json').write_text(json.dumps(metadata, indent=2, sort_keys=True) + '\n')
    print('CRC fake-HAL mutations: 5/5 caught; no Cube link or hardware claim')
    return 0


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, ValueError, subprocess.CalledProcessError, zipfile.BadZipFile) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        raise SystemExit(2)
