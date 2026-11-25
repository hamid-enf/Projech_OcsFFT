#!/usr/bin/env python3
"""Compare product C# SPI with the report's unmodified x86 C proposal.

Synthetic sample streams only: this neither builds product firmware nor runs a
board. Expected incompatibilities are explicit test assertions, not offload
support. The two required report source files are extracted into --out from
the user-supplied ZIP; no report implementation is copied into the project.
"""
import argparse
import hashlib
import io
import json
import os
import shutil
import subprocess
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
INNER = 'Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip'
INNER_SHA256 = 'ad6af4ebf86609350f52688cff758db35054356ebe5c4b4282015ccc3f8c8676'
PREFIX = 'OcsFFT_Debug_Package/twin/'


def make_wave(cpol, cpha, mosi, miso, lsb=False):
    words, sample_edges = [], []
    def emit(clock, a, b, cs, n):
        words.extend([clock | (a << 1) | (b << 2) | (cs << 3)] * n)
    emit(cpol, 0, 0, 1, 5)
    assertion = len(words)
    emit(cpol, 0, 0, 0, 5)
    a = b = 0
    for ma, mb in zip(mosi, miso):
        for bit in (range(8) if lsb else range(7, -1, -1)):
            a, b = (ma >> bit) & 1, (mb >> bit) & 1
            if cpha == 0:
                emit(cpol, a, b, 0, 3)
                sample_edges.append(len(words))
                emit(1 - cpol, a, b, 0, 3)
                emit(cpol, a, b, 0, 2)
            else:
                emit(1 - cpol, a, b, 0, 3)
                sample_edges.append(len(words))
                emit(cpol, a, b, 0, 5)
    deassertion = len(words)
    emit(cpol, a, b, 1, 5)
    return words, sample_edges, assertion, deassertion


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args()
    out, runtime = a.out.resolve(), a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('--out must be a new directory outside the checkout')
    if not core.is_file() or not (runtime / 'System.Private.CoreLib.dll').is_file():
        p.error('compile Core first and provide the .NET Core runtime directory')
    out.mkdir(parents=True)
    with zipfile.ZipFile(ROOT / 'Debugs_v0.1.zip') as outer:
        blob = outer.read(INNER)
    if hashlib.sha256(blob).hexdigest() != INNER_SHA256:
        raise ValueError('session-3 archive checksum mismatch')
    with zipfile.ZipFile(io.BytesIO(blob)) as archive:
        for name in ('enf_dec.h', 'enf_dec_spi.c'):
            (out / name).write_bytes(archive.read(PREFIX + name))
    twin = out / 'twin_spi'
    subprocess.run(['gcc', '-std=c99', '-O2', '-g', '-Wall', '-Wextra', '-Werror',
                    '-fsanitize=address,undefined', '-fno-sanitize-recover=all',
                    '-I' + str(out), str(HERE / 'twin_driver.c'), str(out / 'enf_dec_spi.c'),
                    '-o', str(twin)], check=True)
    dll = out / 'ProductDriver.dll'
    refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll),
                    '-r:' + str(core)] + refs + [str(HERE / 'ProductDriver.cs')], check=True, cwd=ROOT)
    shutil.copyfile(core, out / core.name)
    (out / 'ProductDriver.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}) + '\n')
    checks = failures = 0

    def check(name, ok, detail=''):
        nonlocal checks, failures
        checks += 1
        if not ok: failures += 1
        print('[{}] {} {}'.format('PASS' if ok else 'FAIL', name, detail), flush=True)

    def run(name, samples, cpol=0, cpha=0, order='msb', cs=3, seam=0):
        path = out / (name + '.samples')
        path.write_bytes(bytes(samples))
        env = dict(os.environ, ASAN_OPTIONS='detect_leaks=0')
        crun = subprocess.run([str(twin), str(path), str(cpol), str(cpha), str(cs)],
                              capture_output=True, text=True, env=env, check=True)
        net = subprocess.run([str(a.dotnet), str(dll), str(path), str(cpol), str(cpha),
                              order, str(cs), str(seam)], capture_output=True, text=True, check=True)
        records, rows = [], []
        for line in crun.stdout.splitlines():
            cells = line.split()
            if not cells or cells[0] != 'REC': raise ValueError('unexpected C output: ' + line)
            nums = list(map(int, cells[1:])); flags, start, end, count = nums[:4]
            if len(nums) != 4 + 2 * count: raise ValueError('invalid C record length')
            records.append((flags, start, end, nums[4:4 + count], nums[4 + count:]))
        for line in net.stdout.splitlines():
            cells = line.split()
            if len(cells) != 6 or cells[0] != 'ROW': raise ValueError('unexpected C# output: ' + line)
            rows.append(tuple(map(int, cells[1:])))
        return records, rows

    ma, mb = [0x96, 0x3a], [0x53, 0xc1]
    for cpol in (0, 1):
        for cpha in (0, 1):
            words, edges, start, end = make_wave(cpol, cpha, ma, mb)
            records, rows = run('mode{}{}'.format(cpol, cpha), words, cpol, cpha)
            expected_rows = [(lane, edges[i * 8], edges[i * 8 + 7], value, 0)
                             for lane, vals in ((1, ma), (2, mb)) for i, value in enumerate(vals)]
            ok = records == [(0, start, end, ma, mb)] and rows == expected_rows
            check('mode {}{}: C transaction and C# byte/lane/edge values agree'.format(cpol, cpha), ok,
                  'C spans CS; C# spans sampling edges')

    words, edges, _, _ = make_wave(0, 0, ma, mb, lsb=True)
    records, rows = run('lsb', words, order='lsb')
    reverse = lambda x: int(format(x, '08b')[::-1], 2)
    check('LSB-first incompatibility is exposed, not advertised as parity',
          len(records) == 1 and records[0][0] == 0
          and records[0][3] == list(map(reverse, ma)) and [r[3] for r in rows if r[0] == 1] == ma)

    words, edges, start, _ = make_wave(0, 0, ma, mb)
    for i in range(start, edges[0]): words[i] |= 8
    records, rows = run('cs_clock_coincident', words)
    check('simultaneous CS/clock: C# marks alignment; proposed C emits unflagged',
          len(records) == 1 and records[0][0] == 0 and len(rows) == 4 and all(r[4] == 1 for r in rows))

    words, edges, _, _ = make_wave(0, 0, ma, mb)
    words[edges[0] - 1] ^= 2
    records, rows = run('data_clock_coincident', words)
    check('data/clock coincidence is flagged by both at their different granularities',
          len(records) == 1 and records[0][0] & 0x10
          and len(rows) == 4 and rows[0][4] == 1 and rows[2][4] == 0)

    words, _, start, _ = make_wave(0, 0, ma, mb)
    records, rows = run('initial_cs_active', words[start + 2:])
    check('capture starting under CS: C# marks alignment; proposed C waits for a CS edge',
          not records and len(rows) == 4 and all(r[4] == 1 for r in rows))

    words, _, _, _ = make_wave(0, 0, ma, mb)
    records, rows = run('no_cs', words, cs=255)
    check('CS-less capture: C# marks alignment; proposed C has no active frame',
          not records and len(rows) == 4 and all(r[4] == 1 for r in rows))

    words, edges, _, _ = make_wave(0, 0, ma, mb)
    seam = edges[3] + 1
    records, rows = run('gap_without_adapter_reset', words, seam=seam)
    check('seam guard required: C# drops crossing frame; unreset C twin stitches it',
          not rows and len(records) == 1 and records[0][0] == 0 and records[0][3] == ma,
          'C driver intentionally provides no gap/reset event')

    long_m = [(i * 37 + 3) & 255 for i in range(65)]
    long_s = [(i * 17 + 9) & 255 for i in range(65)]
    words, _, _, _ = make_wave(0, 0, long_m, long_s)
    records, rows = run('long_cs_transaction', words)
    check('65-byte CS frame: product preserves all; proposed C flags 64-word cap',
          len(records) == 1 and records[0][0] & 0x08 and records[0][3] == long_m[:64]
          and records[0][4] == long_s[:64] and len(rows) == 130
          and [r[3] for r in rows if r[0] == 1] == long_m
          and [r[3] for r in rows if r[0] == 2] == long_s)
    print('SPI TWIN COMPARISON: {}/{} checks passed; known mismatches remain offload blockers'.format(checks - failures, checks))
    print('Synthetic C proposal vs product C# only; no product firmware, device, physical timing or standard certification.')
    return 1 if failures else 0


if __name__ == '__main__':
    raise SystemExit(main())
