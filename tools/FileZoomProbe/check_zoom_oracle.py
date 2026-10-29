#!/usr/bin/env python3
"""Independent exact-rational oracle for CAP-D70/D71; no WPF is exercised.

Each generated coordinate is dyadic, so its exact mathematical value is
representable as a double. The expected result is calculated with Fraction,
not with the C# selector or its rounding/clamping implementation.
"""
import argparse
from fractions import Fraction
import math
import random
import struct
import subprocess
import sys


def bits(value):
    return '%016x' % struct.unpack('>Q', struct.pack('>d', value))[0]


def direct(n, fs, origin, enabled, a, b):
    if n < 2 or not math.isfinite(fs) or fs <= 0 or not math.isfinite(origin):
        return None
    rate = Fraction.from_float(fs)
    zero = Fraction.from_float(origin)
    last = zero + Fraction(n - 1, 1) / rate
    # The deterministic cases below never straddle floating overflow or
    # midpoint-rounding ambiguity; extreme invalids are tested separately.
    if not enabled:
        length = min(n, max(32, n // 8))
        return ((n - length) // 2, length)
    if not math.isfinite(a) or not math.isfinite(b):
        return None
    low, high = sorted((Fraction.from_float(a), Fraction.from_float(b)))
    if low == high or high < zero or low > last:
        return None
    low, high = max(zero, low), min(last, high)
    def nearest_nonnegative(x):
        return (2 * x.numerator + x.denominator) // (2 * x.denominator)
    start = nearest_nonnegative((low - zero) * rate)
    end = nearest_nonnegative((high - zero) * rate)
    start = max(0, min(n - 1, start))
    end = max(0, min(n - 1, end))
    if end <= start:
        return None
    return (start, end - start + 1)


def generate(seed, count):
    rng = random.Random(seed)
    invalids = [
        (0, 10., 0., False, 0., 0.), (1, 10., 0., False, 0., 0.),
        (-1, 10., 0., False, 0., 0.), (10, 0., 0., False, 0., 0.),
        (10, -1., 0., False, 0., 0.), (10, float('nan'), 0., False, 0., 0.),
        (10, float('inf'), 0., False, 0., 0.), (10, 10., float('nan'), False, 0., 0.),
        (10, 10., float('inf'), False, 0., 0.), (10, 10., 0., True, float('nan'), 1.),
        (10, 10., 0., True, 0., float('-inf')),
    ]
    for values in invalids:
        yield values, None
    # Subnormal rate makes even the span itself overflow double before an
    # addition; the endpoint check must refuse, not allocate or cast.
    yield (10, float.fromhex('0x0.0000000000001p-1022'), 0., True, 0., 1.), None
    for _ in range(count):
        n = rng.choice([2, 3, 4, 31, 32, 33, 64, 1000, rng.randrange(2, 50_000_001)])
        fs = math.ldexp(1.0, rng.randrange(-20, 31))
        # Each time is an integer number of quarter samples on a dyadic grid.
        base = rng.randrange(-1_000_000, 1_000_001)
        origin = base / fs
        def coordinate():
            q = rng.choice([rng.randrange(-4000, 1), rng.randrange(0, 4 * n),
                            4 * n + rng.randrange(0, 4000)])
            return origin + (q / 4.0) / fs
        a, b = coordinate(), coordinate()
        if rng.randrange(12) == 0:
            b = a
        enabled = rng.randrange(4) != 0
        values = (n, fs, origin, enabled, a, b)
        yield values, direct(*values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', required=True, help='dotnet host executable')
    parser.add_argument('--assembly', required=True, help='built FileZoomProbe.dll')
    parser.add_argument('--cases', type=int, default=12000)
    parser.add_argument('--seed', type=int, default=772024)
    args = parser.parse_args()
    if args.cases < 1:
        parser.error('--cases must be positive')
    cases = list(generate(args.seed, args.cases))
    lines = []
    for (n, fs, origin, enabled, a, b), _ in cases:
        lines.append('%d|%s|%s|%d|%s|%s' %
                     (n, bits(fs), bits(origin), enabled, bits(a), bits(b)))
    process = subprocess.run([args.dotnet, args.assembly, '--oracle'], input='\n'.join(lines) + '\n',
                             text=True, capture_output=True, check=False, timeout=60)
    if process.returncode:
        print('Oracle adapter failed:', process.stderr, file=sys.stderr)
        return 1
    results = process.stdout.splitlines()
    if len(results) != len(cases):
        print('Wrong result count:', len(results), 'expected', len(cases), file=sys.stderr)
        return 1
    for index, (result, (values, expected)) in enumerate(zip(results, cases)):
        want = 'REFUSE' if expected is None else 'OK|%d|%d' % expected
        if result != want:
            print('MISMATCH case %d: %r expected %s got %s' % (index, values, want, result), file=sys.stderr)
            return 1
    print('FILE ZOOM RATIONAL ORACLE PASS: %d/%d (dyadic grid + invalid geometry)' % (len(cases), len(cases)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
