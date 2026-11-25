#!/usr/bin/env python3
"""Check --oracle output with a separate Python implementation; not WPF.

Example: dotnet run --project tools/FileSparseProbe -c Debug -- --oracle | python tools/FileSparseProbe/check_sparse_oracle.py
The producer's return code must also be checked (e.g. shell pipefail).
"""
import math
import sys


def floats(text):
    return [] if not text else [float(value) for value in text.split(',')]


def ints(text):
    return [] if not text else [int(value) for value in text.split(',')]


def same(a, b):
    return len(a) == len(b) and all(x == y or (math.isnan(x) and math.isnan(y)) for x, y in zip(a, b))


def direct(source, seams, budget):
    step = (len(source) + budget - 1) // budget if source else 1
    cuts = {i for i in seams if 0 < i < len(source)}
    ys, xs, hidden, edges = [], [], 0, 0
    for first in range(0, len(source), step):
        end = min(first + step, len(source))
        contents = source[first:end]
        inside = any(first < seam < end for seam in cuts)
        if inside or not all(math.isfinite(v) for v in contents):
            xs.append(first); ys.append(float('nan')); hidden += 1
            continue
        if first in cuts:
            xs.append(first); ys.append(float('nan')); edges += 1
        best = max(range(first, end), key=lambda i: (abs(source[i]), -i))
        xs.append(best); ys.append(source[best])
    return step, xs, ys, hidden, edges


def main():
    count = 0
    for line in sys.stdin:
        fields = line.strip().split('|')
        if len(fields) != 9:
            raise ValueError('expected 9 oracle fields, got: ' + line[:200])
        ident, budget, source, seams, step, xs, ys, hidden, edges = fields
        assert int(ident) == count, 'case numbering changed'
        source, seams = floats(source), ints(seams)
        actual = (int(step), ints(xs), floats(ys), int(hidden), int(edges))
        want = direct(source, seams, int(budget))
        if (actual[0] != want[0] or actual[1] != want[1] or not same(actual[2], want[2])
                or actual[3:] != want[3:]):
            raise AssertionError('sparse reader disagrees with independent Python oracle at case ' + ident)
        for seam in set(seams):
            if not 0 < seam < len(source):
                continue
            previous = None
            for i, value in zip(actual[1], actual[2]):
                if math.isnan(value):
                    previous = None
                else:
                    if not math.isfinite(value) or (previous is not None and previous < seam <= i):
                        raise AssertionError('declared seam bridged at case ' + ident)
                    previous = i
        count += 1
    if count < 3000:
        raise AssertionError('expected at least 3000 complete oracle cases, got ' + str(count))
    print('PYTHON SPARSE ORACLE PASS: %d/%d' % (count, count))


if __name__ == '__main__':
    main()
