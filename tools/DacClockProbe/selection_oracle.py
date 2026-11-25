#!/usr/bin/env python3
"""Independent exact-rational selector oracle for six synthetic sweeps.

Enumerates every allowed point count, pruning only when the optimum over ALL
integer dividers cannot beat the best representable factor pair already found.
For competitive point counts it calls the separate exhaustive register-pair
oracle. This checks the product's pruning and choice, not physical DAC output.
"""
import argparse
import math
import subprocess
from fractions import Fraction
from pathlib import Path
from exact_oracle import best_divider


def optimum(target, cap):
    clock = 240000000.0
    cn, cd = clock.as_integer_ratio()
    tn, td = target.as_integer_ratio()
    numerator = cn * td
    winner = None
    tested = 0
    # Inputs deliberately keep the 64-point sine quality floor reachable.
    for n in range(64, cap + 1):
        if tn * n > 1000000 * td:
            continue
        scale = cd * n * tn
        if numerator < scale or numerator > (2**31 - 9) * scale:
            continue
        q = numerator // scale
        candidates = (max(1, q), min(2**31 - 9, q + 1))
        lower = min(Fraction(abs(numerator - scale * d), cd * n * d * td) for d in candidates)
        if winner is not None and lower >= winner[0]:
            continue
        d, err_num, _num, _scale = best_divider(clock, target, n, 1)
        if clock / d > 1000000:
            continue
        score = Fraction(err_num, cd * n * d * td)
        tested += 1
        if winner is None or score < winner[0]:
            winner = (score, n, d)
            if score == 0:
                break
    return winner, tested


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet', required=True, type=Path)
    p.add_argument('--probe', required=True, type=Path)
    a = p.parse_args()
    result = subprocess.run([str(a.dotnet), str(a.probe), '--emit-selection'],
                            capture_output=True, text=True, check=True)
    rows = [line.split('|') for line in result.stdout.splitlines() if line.startswith('DACSELECT|')]
    if len(rows) != 6:
        raise RuntimeError('expected six selector cases, got %d' % len(rows))
    failures = []
    for row in rows:
        if len(row) != 6:
            raise RuntimeError('malformed selection record %r' % row)
        target, cap, ok, n, d = float(row[1]), int(row[2]), row[3] == 'True', int(row[4]), int(row[5])
        winner, tested = optimum(target, cap)
        if not ok or winner is None:
            failures.append((target, 'unexpected refusal'))
            continue
        actual = abs(Fraction(240000000, n * d) - Fraction.from_float(target))
        # The product ranks rounded double results; compare within two input
        # ULPs to distinguish real error from unavoidable rounding of the sum.
        tolerance = Fraction.from_float(math.ulp(target) * 2)
        valid = 64 <= n <= cap and actual <= winner[0] + tolerance
        print(('[PASS] ' if valid else '[FAIL] ') +
              'target=%s N=%d divider=%d oracle_N=%d oracle_divider=%d competitive_sweeps=%d' %
              (target, n, d, winner[1], winner[2], tested))
        if not valid:
            failures.append((target, float(actual), float(winner[0])))
    if failures:
        print('Failures:', failures)
    print('DAC SELECTION ORACLE: %d/%d exhaustive point-count sweeps; 2 ULP tolerance, numerical only'
          % (len(rows) - len(failures), len(rows)))
    return 1 if failures else 0


if __name__ == '__main__':
    raise SystemExit(main())
