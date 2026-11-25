#!/usr/bin/env python3
"""Compare an experimental streaming C SPI reference with actual Core C#.

Synthetic samples only. The C reference is not shipped/negotiated by firmware,
its schema is not a wire protocol, and this does not establish throughput,
physical edge timing, raw conservation in a device, or standard compliance.
"""
import argparse
import json
import os
import random
import shutil
import subprocess
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def wave(cpol, cpha, lsb, bits, active, av, bv):
    words, edges = [], []
    def emit(clock, a, b, cs, length):
        words.extend([clock | (a << 1) | (b << 2) | (cs << 3)] * length)
    emit(cpol, 0, 0, 1 - active, 5)
    assertion = len(words)
    emit(cpol, 0, 0, active, 5)
    a = b = 0
    for word_index, (a_value, b_value) in enumerate(zip(av, bv)):
        for bit in (range(bits) if lsb else range(bits - 1, -1, -1)):
            a, b = (a_value >> bit) & 1, (b_value >> bit) & 1
            n = 2 + ((word_index + bit) % 2)
            if cpha == 0:
                emit(cpol, a, b, active, n)
                edges.append(len(words))
                emit(1 - cpol, a, b, active, n + 1)
                emit(cpol, a, b, active, 2)
            else:
                emit(1 - cpol, a, b, active, n)
                edges.append(len(words))
                emit(cpol, a, b, active, n + 2)
    emit(cpol, a, b, active, 3)
    emit(cpol, a, b, 1 - active, 5)
    return words, edges, assertion


def oracle(av, bv, edges, bits, assertion, flags=0, offset=0):
    result = []
    for lane, values in ((1, av), (2, bv)):
        for i, v in enumerate(values):
            result.append((lane, edges[i * bits] + offset, edges[(i + 1) * bits - 1] + offset,
                           assertion + offset if assertion >= 0 else -1, v, flags | (0 if bits == 8 else 4)))
    return sorted(result)


def rows(output):
    return sorted(tuple(int(v) for v in line.split()) for line in output.splitlines() if line.strip())


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--cc', default=os.environ.get('CC', 'gcc'))
    args = p.parse_args(); out = args.out.resolve(); rt = args.runtime_dir.resolve()
    core = args.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    out.mkdir(parents=True)
    common = [args.cc, '-std=c99', '-Wall', '-Wextra', '-Werror', '-I', str(HERE)]
    source = str(HERE / 'spi_reference.c')
    cdriver = out / 'driver'; cdriver_san = out / 'driver_san'; api = out / 'api'; api_san = out / 'api_san'
    subprocess.run(common + ['-O2', source, str(HERE / 'driver.c'), '-o', str(cdriver)], check=True, cwd=ROOT)
    subprocess.run(common + ['-O2', source, str(HERE / 'api_tests.c'), '-o', str(api)], check=True, cwd=ROOT)
    subprocess.run([str(api)], check=True, cwd=out)
    san = ['-O1', '-g', '-fsanitize=address,undefined', '-fno-omit-frame-pointer']
    subprocess.run(common + san + [source, str(HERE / 'api_tests.c'), '-o', str(api_san)], check=True, cwd=ROOT)
    subprocess.run(common + san + [source, str(HERE / 'driver.c'), '-o', str(cdriver_san)], check=True, cwd=ROOT)
    subprocess.run([str(api_san)], check=True, cwd=out)
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    dll = out / 'ProductDriver.dll'
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(HERE / 'ProductDriver.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ProductDriver.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    rng = random.Random(477476)
    cases = 0; sanitized_cases = 0
    def compare(name, values, cpol, cpha, lsb, bits, active, cs=1, mosi=1, miso=1, seam=0,
                chunk=17, capacity=2, expected=None):
        nonlocal cases, sanitized_cases
        path = out / 'samples.bin'; path.write_bytes(bytes(values))
        options = [str(cpol), str(cpha), str(lsb), str(bits), str(active), str(cs), str(mosi), str(miso), str(seam)]
        started = time.monotonic()
        c = subprocess.run([str(cdriver), str(path)] + options + [str(chunk), str(capacity)],
                           text=True, capture_output=True, cwd=out, timeout=45, check=True)
        elapsed = time.monotonic() - started
        if name in ('long transaction', 'gap in active frame', 'clock and data coincide',
                    'random sampled transitions 0', 'random sampled transitions 99'):
            checked = subprocess.run([str(cdriver_san), str(path)] + options + [str(chunk), str(capacity)],
                                     text=True, capture_output=True, cwd=out, timeout=45, check=True)
            if rows(checked.stdout) != rows(c.stdout):
                raise AssertionError(name + ': sanitized and ordinary C results differ')
            sanitized_cases += 1
        if name == 'long transaction':
            print('C HOST TIMING: {} input samples in {:.1f} ms including process/IO; not board capacity'
                  .format(len(values), elapsed * 1000), flush=True)
        host = subprocess.run([str(args.dotnet), str(dll), str(path)] + options,
                              text=True, capture_output=True, cwd=out, timeout=45, check=True)
        c_rows, host_rows = rows(c.stdout), rows(host.stdout)
        if c_rows != host_rows:
            raise AssertionError('{} C/host disagreement: C={} host={}'.format(name, c_rows[:8], host_rows[:8]))
        if expected is not None and c_rows != expected:
            raise AssertionError('{} disagrees with independently constructed edges/words: C={} oracle={}'
                                 .format(name, c_rows[:8], expected[:8]))
        cases += 1
        return c_rows

    matrix = 0
    for bits in (1, 4, 7, 8, 12, 24, 32):
        mask = (1 << bits) - 1
        av = [0xA5B36C9D & mask, 0x39420FE7 & mask, mask]
        bv = [0x69D25A3C & mask, 0xC2E9137B & mask, 0]
        for cpol in (0, 1):
            for cpha in (0, 1):
                for lsb in (0, 1):
                    for active in (0, 1):
                        values, edges, assertion = wave(cpol, cpha, lsb, bits, active, av, bv)
                        compare('mode/width/order/CS', values, cpol, cpha, lsb, bits, active,
                                chunk=(1, 3, 17, 97)[matrix % 4], capacity=(2, 4)[matrix % 2],
                                expected=oracle(av, bv, edges, bits, assertion))
                        matrix += 1
    print('MODE MATRIX: {}/{} synthetic C/host/oracle cases passed'.format(matrix, 112), flush=True)

    a = [(i * 37 + 3) & 255 for i in range(3072)]
    b = [(i * 17 + 9) & 255 for i in range(3072)]
    values, edges, assertion = wave(0, 0, 0, 8, 0, a, b)
    compare('long transaction', values, 0, 0, 0, 8, 0, chunk=701, capacity=2,
            expected=oracle(a, b, edges, 8, assertion))
    print('CONTINUATION: 3072 words/lane; bounded output with retries, synthetic only', flush=True)

    a, b = [0xA5, 0x39], [0x5A, 0xC2]
    values, edges, assertion = wave(0, 0, 0, 8, 0, a, b)
    cut = assertion + 1
    sliced = values[cut:]
    compare('initial active CS', sliced, 0, 0, 0, 8, 0,
            expected=oracle(a, b, [x-cut for x in edges], 8, -1, flags=2))
    compare('no CS', values, 0, 0, 0, 8, 0, cs=0,
            expected=oracle(a, b, edges, 8, -1, flags=2))
    single_expected = [r for r in oracle(a, b, edges, 8, assertion) if r[0] == 2]
    compare('MISO only', values, 0, 0, 0, 8, 0, mosi=0, expected=single_expected)
    changed = values[:]; changed[edges[0] - 1] ^= 2
    expected = oracle(a, b, edges, 8, assertion)
    expected = sorted((lane, first, last, frame, value, flags | (1 if lane == 1 and first == edges[0] else 0))
                      for lane, first, last, frame, value, flags in expected)
    compare('clock and data coincide', changed, 0, 0, 0, 8, 0, expected=expected)
    coincident = values[:]
    for i in range(assertion, edges[0]): coincident[i] |= 8
    compare('CS and clock coincide', coincident, 0, 0, 0, 8, 0,
            expected=oracle(a, b, edges, 8, edges[0], flags=2))
    joined = values + values
    seam = edges[3] + 1
    compare('gap in active frame', joined, 0, 0, 0, 8, 0, seam=seam, chunk=19,
            expected=oracle(a, b, edges, 8, assertion, offset=len(values)))
    compare('gap without CS', joined, 0, 0, 0, 8, 0, cs=0, seam=seam, expected=[])

    for n in range(120):
        cpol, cpha, lsb, active = [rng.randrange(2) for _ in range(4)]
        bits = rng.choice((1, 4, 7, 8, 12, 24, 32))
        has_cs = rng.randrange(2)
        samples = []; word = rng.randrange(16)
        for i in range(800):
            if rng.randrange(5) == 0: word ^= 1 << rng.randrange(4)
            samples.append(word)
        gap = rng.randrange(1, len(samples)) if n % 3 == 0 else 0
        compare('random sampled transitions {}'.format(n), samples, cpol, cpha, lsb, bits, active,
                cs=has_cs, seam=gap, chunk=rng.choice((1, 5, 31, 1000)), capacity=rng.choice((2, 4, 8)))
    print('SPI REFERENCE: {} C/host cases matched, including {} independent matrix cases and 120 random streams'.format(cases, matrix))
    if sanitized_cases != 5: raise AssertionError('expected five sanitized stream cases')
    print('ASan/UBSan: API plus {} representative streams passed'.format(sanitized_cases))
    print('No bit-guide parity, wire negotiation, firmware integration, physical timing or board throughput is claimed.')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
