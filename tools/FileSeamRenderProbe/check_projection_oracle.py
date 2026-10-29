#!/usr/bin/env python3
"""Independent direct-scan projection and seam-crossing oracle; synthetic only."""
import argparse
import math
import os
import random
import struct
import subprocess
import sys


def bits(value):
    return f"{struct.unpack('>Q', struct.pack('>d', value))[0]:016X}"


def number(text):
    return struct.unpack('>d', struct.pack('>Q', int(text, 16)))[0]


def direct(values, seams, rate, origin, budget):
    if not values:
        return [], [], 0, 0
    width = (len(values) + budget - 1) // budget
    xs, ys, hidden, edge = [], [], 0, 0
    for start in range(0, len(values), width):
        stop = min(len(values), start + width)
        local = [i for i in seams if start <= i < stop]
        unsafe = any(i != start for i in local) or any(not math.isfinite(v) for v in values[start:stop])
        t_first, t_last = origin + start / rate, origin + (stop - 1) / rate
        if unsafe:
            xs += [t_first, t_first, t_last, t_last]
            ys += [math.nan] * 4
            hidden += 1
            continue
        indices = range(start, stop)
        min_at = min(indices, key=lambda i: values[i])
        max_at = max(indices, key=lambda i: values[i])
        earliest, latest = sorted((min_at, max_at))
        xs += [t_first, origin + earliest / rate, origin + latest / rate, t_last]
        ys += [math.nan if local else values[start], values[earliest], values[latest], values[stop - 1]]
        edge += bool(local)
    return xs, ys, hidden, edge


def same(a, b):
    return (math.isnan(a) and math.isnan(b)) or a == b


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', required=True, help='host executable')
    parser.add_argument('--assembly', required=True, help='built FileSeamRenderProbe assembly')
    parser.add_argument('--cases', type=int, default=4000)
    args = parser.parse_args()
    rng = random.Random(20261029069)
    cases = []
    for case in range(args.cases):
        n = rng.choice([0, 1, 2, 3, 7, 8, 15, 16, 17, 63, 64, 65, 129, rng.randrange(0, 401)])
        values = []
        for _ in range(n):
            choice = rng.randrange(24)
            if choice == 0: v = float('nan')
            elif choice == 1: v = float('inf')
            elif choice == 2: v = -float('inf')
            elif choice == 3: v = -0.0
            else: v = rng.randrange(-10000, 10001) / 16.0
            values.append(v)
        if case % 4 == 0:  # clean signals exercise extrema and edge markers
            values = [rng.randrange(-1000, 1001) / 8.0 for _ in range(n)]
        seams = sorted(rng.sample(range(1, n), rng.randrange(min(15, max(0, n - 1)) + 1))) if n > 1 else []
        budget = rng.randrange(1, 65)
        rate = rng.choice([0.25, 0.5, 1.0, 2.0, 4.0, 8.0, 16.0])
        origin = rng.randrange(-20, 21) / 2.0
        cases.append((values, seams, rate, origin, budget))
    lines = []
    for values, seams, rate, origin, budget in cases:
        lines.append('|'.join((str(budget), bits(rate), bits(origin),
                              ','.join(map(bits, values)) or '-', ','.join(map(str, seams)) or '-')))
    env = os.environ.copy()
    env.setdefault('DOTNET_SYSTEM_GLOBALIZATION_INVARIANT', '1')
    run = subprocess.run([args.dotnet, args.assembly, '--oracle'], input='\n'.join(lines) + '\n',
                         capture_output=True, text=True, env=env, timeout=180)
    if run.returncode:
        print(run.stderr, file=sys.stderr)
        return 1
    output = run.stdout.splitlines()
    if len(output) != len(cases):
        print('wrong oracle response count', len(output), len(cases), file=sys.stderr)
        return 1
    points_checked = finite_pairs = 0
    for case_no, (case, answer) in enumerate(zip(cases, output)):
        values, seams, rate, origin, budget = case
        fields = answer.split('|')
        if len(fields) != 4:
            print('malformed response', case_no, file=sys.stderr); return 1
        hidden, edges = int(fields[0]), int(fields[1])
        xs = [] if fields[2] == '-' else [number(s) for s in fields[2].split(',')]
        ys = [] if fields[3] == '-' else [number(s) for s in fields[3].split(',')]
        ex, ey, eh, ee = direct(*case)
        if (hidden != eh or edges != ee or len(xs) != len(ex) or len(ys) != len(ey)
                or any(not same(a, b) for a, b in zip(xs, ex))
                or any(not same(a, b) for a, b in zip(ys, ey))):
            print('direct oracle mismatch', case_no, case, answer, file=sys.stderr); return 1
        if len(xs) > 4 * budget or any(not math.isfinite(x) for x in xs):
            print('invalid cap or time axis', case_no, file=sys.stderr); return 1
        if any(xs[i] > xs[i + 1] for i in range(len(xs) - 1)):
            print('non-monotone output', case_no, file=sys.stderr); return 1
        previous = None
        for x, y in zip(xs, ys):
            if math.isnan(y):
                previous = None
                continue
            if not math.isfinite(y):
                print('non-finite value escaped', case_no, file=sys.stderr); return 1
            if previous is not None:
                finite_pairs += 1
                if any(previous < origin + s / rate <= x for s in seams):
                    print('declared seam bridged', case_no, previous, x, seams, file=sys.stderr); return 1
            previous = x
        points_checked += len(xs)
    print(f'PROJECTION ORACLE PASS: {len(cases)}/{len(cases)} cases, {points_checked} points, {finite_pairs} finite pairs')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
