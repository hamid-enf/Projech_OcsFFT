#!/usr/bin/env python3
"""Independently audit the selected RMS bound with exact Decimal arithmetic.

This is a synthetic numeric check, not evidence of WPF, a board, timing or
continuity. It checks selected counts rather than every possible count.
"""

from decimal import Decimal, localcontext
import math
import random
import sys


def main():
    rng = random.Random(20261028)
    counts = [1, 2, 16, 32, 1024, 49152, 524288, 4000000, 2147483647]
    counts.extend(rng.randrange(1, 4000001) for _ in range(10000))
    maximum = Decimal.from_float(sys.float_info.max)
    worst = Decimal(0)
    with localcontext() as context:
        context.prec = 100
        for count in counts:
            bound = 0.5 * math.sqrt(sys.float_info.max / count)
            exact_bound = Decimal.from_float(bound)
            square_ratio = Decimal(count) * exact_bound * exact_bound / maximum
            if not math.isfinite(bound) or square_ratio >= Decimal("0.251"):
                raise ArithmeticError("RMS bound is not within margin at count %d" % count)
            if Decimal(count) * exact_bound >= maximum:
                raise ArithmeticError("edge-voltage sum exceeds finite range at count %d" % count)
            worst = max(worst, square_ratio)
    print("Decimal RMS bound: %d/%d passed; max n*bound^2/max = %s; seed 20261028"
          % (len(counts), len(counts), worst))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
