#!/usr/bin/env python3
"""Independent, deterministic four-point oracle versus the actual Core assembly.

Reference uses direct integer/half arithmetic; no production implementation is
imported. Generated fixtures are synthetic and do not establish ASTM compliance.
"""
import argparse
import random
import subprocess
from pathlib import Path


def reference(wave):
    distinct = []
    for value in wave:
        if not distinct or distinct[-1] != value:
            distinct.append(value)
    rev = [distinct[0]]
    for a, b, c in zip(distinct, distinct[1:], distinct[2:]):
        if (a < b > c) or (a > b < c):
            rev.append(b)
    rev.append(distinct[-1])
    stack, cycles = [], []
    for value in rev:
        stack.append(value)
        while len(stack) >= 4:
            p, q, r, s = stack[-4:]
            if abs(r - q) > min(abs(q - p), abs(s - r)):
                break
            cycles.append((abs(r - q), (q + r) / 2, 1))
            stack[-3:-1] = []
    for left, right in zip(stack, stack[1:]):
        cycles.append((abs(right - left), (left + right) / 2, 0.5))
    full = sum(x[2] == 1 for x in cycles)
    half = len(cycles) - full
    return len(rev), full, half, max((x[0] for x in cycles), default=0), cycles


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet', type=Path, required=True)
    p.add_argument('--assembly', type=Path, required=True)
    p.add_argument('--cases', type=int, default=5000)
    a = p.parse_args()
    rng = random.Random(453)
    cases = []
    cases.append(([99, -2, 1, -3, 5, -1, 3, -4, 4, -2, 99], 1, 9))
    for _ in range(a.cases):
        n = rng.randrange(3, 150); wave = [rng.randrange(-25, 26)]
        for _ in range(n - 1):
            wave.append(wave[-1] if rng.randrange(4) == 0 else rng.randrange(-25, 26))
        start = rng.randrange(0, n - 2); count = rng.randrange(3, n - start + 1)
        cases.append((wave, start, count))
    lines, expected = [], []
    for wave, start, count in cases:
        r = reference(wave[start:start + count]); cap = max(2, r[0] - (rng.randrange(4) == 0))
        lines.append('%d|%d|%d|%s' % (start, count, cap, ','.join(map(str, wave))))
        expected.append(None if r[0] > cap else r)
    proc = subprocess.run([str(a.dotnet), str(a.assembly), '--oracle'], input='\n'.join(lines) + '\n',
                          text=True, capture_output=True, check=True, timeout=180)
    output = proc.stdout.splitlines()
    if len(output) != len(expected):
        raise AssertionError('result line count %d != %d; stderr %s' % (len(output), len(expected), proc.stderr))
    for i, (line, want) in enumerate(zip(output, expected)):
        if want is None:
            if line != 'REFUSED': raise AssertionError('case %d expected refusal: %s' % (i, line))
            continue
        bits = line.split('|'); cycles = []
        if len(bits) != 5: raise AssertionError('malformed case %d: %s' % (i, line))
        if bits[4]:
            for c in bits[4].split(';'): cycles.append(tuple(map(float, c.split(','))))
        actual = (int(bits[0]), int(bits[1]), int(bits[2]), float(bits[3]), cycles)
        if actual != want: raise AssertionError('case %d: %s != %s' % (i, actual, want))
    print('RAINFLOW INDEPENDENT ORACLE: %d/%d windows; exact cycle sequences and caps; synthetic only' % (len(cases), len(cases)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
