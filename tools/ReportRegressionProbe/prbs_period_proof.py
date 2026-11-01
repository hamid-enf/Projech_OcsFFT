#!/usr/bin/env python3
"""Prove the period of the production Galois masks, without iterating 2^32 steps.

For the source's right-shift linear transition over GF(2), start at state 1.
If T^L(1)=1 and T^(L/p)(1)!=1 for every distinct prime p dividing
L=2^n-1, the orbit has exactly L nonzero states. Factorization by trial
 division is complete for n <= 32. This checks maximal period, not external
BERT standard orientation, interoperability, or hardware output.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/PrbsGenerator.cs'


def prime_factors(value):
    result = []
    candidate = 2
    while candidate * candidate <= value:
        if value % candidate == 0:
            result.append(candidate)
            while value % candidate == 0:
                value //= candidate
        candidate += 1
    if value > 1:
        result.append(value)
    return result


def apply(columns, state):
    result = 0
    while state:
        bit = state & -state
        result ^= columns[bit.bit_length() - 1]
        state -= bit
    return result


def advance(order, mask, state, steps):
    columns = [((1 << bit) >> 1) ^ (mask if bit == 0 else 0)
               for bit in range(order)]
    while steps:
        if steps & 1:
            state = apply(columns, state)
        columns = [apply(columns, col) for col in columns]
        steps >>= 1
    return state


def maximal(order, mask):
    limit = (1 << order) - 1
    if not (mask & (1 << (order - 1))) or mask > limit:
        return False
    return advance(order, mask, 1, limit) == 1 and all(
        advance(order, mask, 1, limit // prime) != 1
        for prime in prime_factors(limit))


def brute_period(order, mask):
    state = 1
    for count in range(1, (1 << order)):
        state = (state >> 1) ^ (mask if state & 1 else 0)
        if state == 1:
            return count
    return None


def source_masks():
    text = SOURCE.read_text(encoding='utf-8-sig')
    found = re.search(r'Taps\s*=\s*new\s+uint\[33\]\s*\{(.*?)\};', text, re.S)
    if not found:
        raise ValueError('production Taps initializer not found')
    body = re.sub(r'//[^\n]*', '', found.group(1))
    masks = [int(token.strip(), 0) for token in body.split(',') if token.strip()]
    if len(masks) != 33:
        raise ValueError('expected exactly 33 entries, got %d' % len(masks))
    return masks


def main():
    masks = source_masks()
    checks = []

    def check(name, ok):
        checks.append(bool(ok))
        print('[%s] %s' % ('PASS' if ok else 'FAIL', name))

    check('unsupported orders 26 and 27 remain explicitly unavailable',
          masks[26] == masks[27] == 0)
    for order in list(range(3, 26)) + list(range(28, 33)):
        check('production PN%d has maximal period' % order, maximal(order, masks[order]))
    for order in range(3, 13):
        check('small PN%d proof agrees with independent state enumeration' % order,
              brute_period(order, masks[order]) == (1 << order) - 1)
    for order, old in ((23, 0x404000), (25, 0x1080000), (30, 0x20800003)):
        check('negative control rejects former PN%d mask' % order, not maximal(order, old))
    for order in (3, 7, 23, 32):
        check('negative control rejects zero PN%d mask' % order, not maximal(order, 0))
    print('PRBS period proof: %d/%d' % (sum(checks), len(checks)))
    return 0 if all(checks) else 1


if __name__ == '__main__':
    sys.exit(main())
