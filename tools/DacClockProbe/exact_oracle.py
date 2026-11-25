#!/usr/bin/env python3
"""Compare compiled Core plans with an independent exact-rational factor oracle.

This compares IEEE-754 input values as exact fractions, then enumerates each
first register factor and adjacent second factors with integer arithmetic.
It does not use the product's d-scan, factor cache, or floating error metric.
It is a numerical test, not a firmware or physical board test.
"""
import argparse
import subprocess
from fractions import Fraction
from pathlib import Path


def best_divider(clock, target, length, cycles):
    cnum, cden = clock.as_integer_ratio()
    tnum, tden = target.as_integer_ratio()
    numerator = cnum * cycles * tden
    scale = cden * length * tnum
    best_d, best_num = 0, None
    for a in range(1, 65537):
        max_b = min(65536, (2**31 - 1) // a)
        if not max_b:
            break
        lower = max(1, min(max_b, numerator // (scale * a)))
        for b in range(lower, min(max_b, lower + 1) + 1):
            d = a * b
            err_num = abs(numerator - scale * d)
            if best_num is None or err_num * best_d < best_num * d:
                best_d, best_num = d, err_num
    return best_d, best_num, numerator, scale


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet', required=True, type=Path)
    p.add_argument('--probe', required=True, type=Path, help='compiled DacClock.dll from run_linux.py')
    a = p.parse_args()
    result = subprocess.run([str(a.dotnet), str(a.probe), '--emit-oracle'],
                            capture_output=True, text=True, check=True)
    rows = [line.split('|') for line in result.stdout.splitlines() if line.startswith('DACORACLE|')]
    if len(rows) != 160:
        raise RuntimeError('expected 160 independent input cases, got %d' % len(rows))
    failures = []
    for i, row in enumerate(rows):
        if len(row) != 6:
            raise RuntimeError('malformed oracle record %r' % row)
        clk, target, length, cycles, actual = float(row[1]), float(row[2]), int(row[3]), int(row[4]), int(row[5])
        d, best_err, numerator, scale = best_divider(clk, target, length, cycles)
        if actual < 1 or abs(numerator - scale * actual) * d > best_err * actual:
            actual_err = 'refused' if actual < 1 else str(Fraction(abs(numerator - scale * actual), actual))
            failures.append((i, actual, d, actual_err, str(Fraction(best_err, d))))
    if failures:
        for failure in failures[:8]:
            print('[FAIL] case=%d actual=%s expected=%s actual_err=%s oracle_err=%s' % failure)
    print('DAC EXACT RATIONAL ORACLE: %d/%d register-product optima; numerical inputs, not hardware'
          % (len(rows) - len(failures), len(rows)))
    return 1 if failures else 0


if __name__ == '__main__':
    raise SystemExit(main())
