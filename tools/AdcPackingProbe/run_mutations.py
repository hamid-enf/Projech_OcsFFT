#!/usr/bin/env python3
"""Demonstrate independent packing tests catch selected real-code mutations.

--control is a SUCCESSFUL, same-source run.py output; the manifest is checked
before its vectors are used. Mutated source/executables live outside checkout.
Compile/setup errors are not counted as caught mutations.
"""
import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SRC = Path(__file__).resolve().parent
C_MUTANTS = (
    ('wrong-offset-binary', '^ 0x8000u', '^ 0u', 'FAIL: bits='),
    ('truncate-unaligned', 'if (((uint16_t)samples[i] & mask) != 0u) return -1;',
     'if (((uint16_t)samples[i] & mask) != 0u && bits == 17u) return -1;',
     'FAIL: unaligned sample was truncated'),
    ('lose-tail', 'if (have != 0u) out[pos++] = (uint8_t)accumulator;',
     'if (have != 0u && bits == 17u) out[pos++] = (uint8_t)accumulator;',
     'FAIL: bits='),
)
CS_MUTANTS = (
    ('decode-no-offset', '(int)(code << (16 - bits)) - 32768',
     '(int)(code << (16 - bits))', 'value mismatch'),
    ('accept-bad-padding', 'if (used != 0 && (payload[payload.Length - 1] >> used) != 0)',
     'if (used != 0 && (payload[payload.Length - 1] >> used) != 0 && bits == 17)',
     'accepted nonzero padding'),
    ('accept-extra-byte', 'if (byteLength != payload.Length)',
     'if (byteLength > payload.Length)', 'accepted excess byte'),
)


def run(cmd, cwd, log):
    r = subprocess.run([str(x) for x in cmd], cwd=cwd, stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, text=True)
    log.write_text(r.stdout, encoding='utf-8')
    return r


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out', 'control'):
        ap.add_argument('--' + flag, type=Path, required=True)
    ap.add_argument('--cc', default='gcc')
    a = ap.parse_args()
    out, control = a.out.resolve(), a.control.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('--out must be a new directory outside the checkout')
    manifest = json.loads((control/'source-sha256.json').read_text())
    names = ('adc_pack.h', 'adc_pack.c', 'test_c.c', 'PackedDecoder.cs', 'Program.cs', 'run.py')
    expected = {n: hashlib.sha256((SRC/n).read_bytes()).hexdigest() for n in names}
    fixture = control/'vectors.bin'
    if (manifest != expected or not fixture.is_file() or
            (control/'vectors.sha256').read_text().strip() != hashlib.sha256(fixture.read_bytes()).hexdigest()):
        raise RuntimeError('control is not a successful same-source run or vectors changed')
    out.mkdir(parents=True)
    captured = 0
    for label, old, new, expected_fail in C_MUTANTS:
        original = (SRC/'adc_pack.c').read_text()
        if original.count(old) != 1:
            raise RuntimeError('non-unique C anchor: ' + label)
        code, exe = out/(label+'.c'), out/label
        code.write_text(original.replace(old, new, 1))
        r = run([a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror', '-O2',
                 '-I'+str(SRC), code, SRC/'test_c.c', '-o', exe], out, out/(label+'-build.log'))
        if r.returncode:
            raise RuntimeError(label + ' did not compile')
        r = run([exe], out, out/(label+'-run.log'))
        if r.returncode != 1 or expected_fail not in r.stdout:
            raise RuntimeError(label + ' did not produce its expected test failure')
        captured += 1
        print('PASS: ' + label, flush=True)
    for label, old, new, expected_fail in CS_MUTANTS:
        original = (SRC/'PackedDecoder.cs').read_text()
        if original.count(old) != 1:
            raise RuntimeError('non-unique C# anchor: ' + label)
        code, exe = out/(label+'.cs'), out/(label+'.exe')
        code.write_text(original.replace(old, new, 1))
        refs = ['mscorlib', 'System', 'System.Core']
        r = run([a.dotnet, a.csc, '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe',
                 '-out:'+str(exe)] + ['-r:'+str(a.refs/(x+'.dll')) for x in refs]
                + [code, SRC/'Program.cs'], out, out/(label+'-build.log'))
        if r.returncode:
            raise RuntimeError(label + ' did not compile')
        (out/(label+'.runtimeconfig.json')).write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
        r = run([a.dotnet, exe, control/'vectors.bin'], out, out/(label+'-run.log'))
        if r.returncode != 1 or '[FAIL]' not in r.stdout or expected_fail not in r.stdout:
            raise RuntimeError(label + ' did not produce its expected test failure')
        captured += 1
        print('PASS: ' + label, flush=True)
    print('ADC PACKING MUTATIONS: {}/{} detected (prototype only)'.format(
        captured, len(C_MUTANTS) + len(CS_MUTANTS)))
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, RuntimeError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        sys.exit(2)
