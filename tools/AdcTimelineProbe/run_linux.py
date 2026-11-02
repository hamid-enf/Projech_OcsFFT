#!/usr/bin/env python3
"""Build actual portable C sender and EnfDevice; run synthetic timeline checks.

Normal and ASan/UBSan firmware fixtures must match. The supplied .NET 3.1
host and net472 references are compiler/test scaffolding, NOT a Windows build,
WPF test, STM32 HAL execution, physical board, or UDP network test. Output must
be a new scratch directory outside the checkout.
"""
import argparse
import hashlib
import json
import os
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE.parent / 'AdcWireProbe'))
from run_firmware import FW, NAMES, hashes as product_hashes


def hashes():
    paths = [HERE / x for x in ('firmware_fixture.c', 'Program.cs', 'Diagnostic.cs',
                                  'run_linux.py', 'run_mutations.py', 'run_diagnostic.py', 'test_scope_warning.py')]
    paths += [ROOT / 'tools/AdcHandshakeProbe/Board.cs']
    result = product_hashes()
    result.update({str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in paths})
    return result


def run(cmd, log, env=None):
    result = subprocess.run([str(c) for c in cmd], cwd=ROOT, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env)
    log.write_text(result.stdout)
    if result.returncode:
        raise RuntimeError('exit %d; see %s' % (result.returncode, log))
    return result.stdout


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--' + key, type=Path, required=True)
    p.add_argument('--cc', default='gcc')
    a = p.parse_args()
    out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be NEW and outside the checkout')
    before = hashes()
    out.mkdir(parents=True)
    for name, flags in (('normal', ['-O2']), ('asan-ubsan', ['-O1', '-g', '-fsanitize=address,undefined'])):
        exe = out / ('fixture-' + name)
        fixture = out / (name + '.bin')
        compile_cmd = [a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror'] + flags
        compile_cmd += ['-I' + str(FW)] + [FW / n for n in NAMES] + [HERE / 'firmware_fixture.c', '-o', exe]
        run(compile_cmd, out / (name + '-build.log'))
        env = os.environ.copy()
        env['ASAN_OPTIONS'] = 'detect_leaks=0:halt_on_error=1'
        env['UBSAN_OPTIONS'] = 'halt_on_error=1:print_stacktrace=1'
        run([exe, fixture], out / (name + '-fixture.log'), env)
    fixture = out / 'normal.bin'
    if fixture.read_bytes() != (out / 'asan-ubsan.bin').read_bytes():
        raise RuntimeError('normal and sanitized firmware datagrams differ')
    product = out / 'product'
    print('Compiling same-checkout non-WPF product...', flush=True)
    run([sys.executable, ROOT/'tools/net472_compile_probe.py', '--dotnet', a.dotnet,
         '--csc', a.csc, '--refs', a.refs, '--out', product], out/'product-build.log')
    exe = product / 'AdcTimelineProbe.exe'
    refs = ['-r:' + str(a.refs / (r + '.dll')) for r in ('mscorlib', 'System', 'System.Core')]
    refs += ['-r:' + str(product / ('Enf.OcsFFT.' + r + '.dll')) for r in ('Core', 'Transport')]
    run([a.dotnet, a.csc, '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe',
         '-out:' + str(exe)] + refs + [HERE/'Program.cs', ROOT/'tools/AdcHandshakeProbe/Board.cs'],
        out/'probe-build.log')
    (product/'AdcTimelineProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1', 'framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}) + '\n')
    output = run([a.dotnet, exe, fixture], out/'result.log')
    print(output, end='')
    if before != hashes():
        raise RuntimeError('source changed during the control')
    (out/'source-sha256.json').write_text(json.dumps(before, sort_keys=True, indent=2) + '\n')
    (out/'fixture.sha256').write_text(hashlib.sha256(fixture.read_bytes()).hexdigest() + '\n')
    print('Identical normal/sanitized C datagrams; same-source hashes verified.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, RuntimeError, subprocess.SubprocessError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        sys.exit(2)
