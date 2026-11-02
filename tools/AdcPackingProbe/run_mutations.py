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
from source_manifest import ROOT, HERE as SRC, source_hashes

FW = ROOT/'firmware/enf'
PRODUCT_DECODER = ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfPackedAdc.cs'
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
PRODUCT_CS_MUTANTS = (
    CS_MUTANTS[0],
    ('accept-bad-padding', 'if (used != 0 && (payload[offset + length - 1] >> used) != 0)',
     'if (used != 0 && (payload[offset + length - 1] >> used) != 0 && bits == 17)',
     'accepted nonzero padding'),
    ('accept-extra-byte', 'if (byteLength != length)',
     'if (byteLength > length)', 'accepted excess byte'),
)
PRODUCT_ONLY_CS_MUTANTS = (
    ('bad-accumulator-shift', 'accumulator >>= bits;',
     'accumulator >>= (bits - 1);', 'value mismatch'),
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
    fixture = control/'vectors.bin'
    if (manifest != source_hashes() or not fixture.is_file() or
            (control/'vectors.sha256').read_text().strip() != hashlib.sha256(fixture.read_bytes()).hexdigest()):
        raise RuntimeError('control is not a successful same-source run or vectors changed')
    out.mkdir(parents=True)
    captured = 0
    c_sources = [('reference', SRC/'adc_pack.c', []),
                 ('firmware', FW/'enf_pack.c',
                  ['-Dadc_pack_size=ENF_RawAdcPackSize', '-Dadc_pack_encode=ENF_RawAdcPack'])]
    for group, source, defines in c_sources:
        for label, old, new, expected_fail in C_MUTANTS:
            name = group + '-' + label
            original = source.read_text()
            if original.count(old) != 1:
                raise RuntimeError('non-unique C anchor: ' + name)
            code, exe = out/(name+'.c'), out/name
            code.write_text(original.replace(old, new, 1))
            r = run([a.cc, '-std=c99', '-Wall', '-Wextra', '-Werror', '-O2',
                     '-I'+str(SRC), '-I'+str(FW)] + defines + [code, SRC/'test_c.c', '-o', exe],
                    out, out/(name+'-build.log'))
            if r.returncode:
                raise RuntimeError(name + ' did not compile')
            r = run([exe], out, out/(name+'-run.log'))
            if r.returncode != 1 or expected_fail not in r.stdout:
                raise RuntimeError(name + ' did not produce its expected test failure')
            captured += 1
            print('PASS: ' + name, flush=True)
    cs_sources = [('reference', SRC/'PackedDecoder.cs', [], CS_MUTANTS),
                  ('transport', PRODUCT_DECODER, [SRC/'ProductAdapter.cs'], PRODUCT_CS_MUTANTS + PRODUCT_ONLY_CS_MUTANTS)]
    for group, source, adapters, mutants in cs_sources:
        for label, old, new, expected_fail in mutants:
            name = group + '-' + label
            original = source.read_text()
            if original.count(old) != 1:
                raise RuntimeError('non-unique C# anchor: ' + name)
            code, exe = out/(name+'.cs'), out/(name+'.exe')
            code.write_text(original.replace(old, new, 1))
            refs = ['mscorlib', 'System', 'System.Core']
            r = run([a.dotnet, a.csc, '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe',
                     '-out:'+str(exe)] + ['-r:'+str(a.refs/(x+'.dll')) for x in refs]
                    + [code] + adapters + [SRC/'Program.cs'], out, out/(name+'-build.log'))
            if r.returncode:
                raise RuntimeError(name + ' did not compile')
            (out/(name+'.runtimeconfig.json')).write_text(json.dumps({'runtimeOptions': {
                'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
            r = run([a.dotnet, exe, fixture], out, out/(name+'-run.log'))
            if r.returncode != 1 or '[FAIL]' not in r.stdout or expected_fail not in r.stdout:
                raise RuntimeError(name + ' did not produce its expected test failure')
            captured += 1
            print('PASS: ' + name, flush=True)
    print('ADC PACKING MUTATIONS: {}/{} detected (codec helpers, not product wire)'.format(
        captured, 2 * len(C_MUTANTS) + 2 * len(CS_MUTANTS) + len(PRODUCT_ONLY_CS_MUTANTS)))
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, RuntimeError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        sys.exit(2)
