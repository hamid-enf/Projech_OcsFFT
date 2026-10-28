#!/usr/bin/env python3
"""Compare C# S11 vectors to an independent high-precision complex quotient."""
import csv
import math
import sys
from decimal import Decimal, localcontext
from pathlib import Path


def main(path):
    count = 0
    worst_scaled = 0.0
    worst_imag_relative = 0.0
    with localcontext() as ctx, Path(path).open(newline="", encoding="utf-8") as stream:
        ctx.prec = 100
        for row in csv.DictReader(stream):
            re, im, z0, got_re, got_im = [float(row[key]) for key in
                ("re_ohm", "im_ohm", "z0_ohm", "s11_re", "s11_im")]
            # Decimal inputs are the EXACT binary64 values read from the C#
            # output. Unlike the implementation this directly squares the
            # unscaled denominator, at much wider precision and exponent range.
            r, x, z = map(Decimal.from_float, (re, im, z0))
            denominator = (r + z) ** 2 + x ** 2
            exp_re = float(((r - z) * (r + z) + x ** 2) / denominator)
            exp_im = float((2 * z * x) / denominator)
            if not all(math.isfinite(v) for v in (got_re, got_im, exp_re, exp_im)):
                raise AssertionError("non-finite vector at row {}".format(count + 1))
            scaled = max(abs(got_re - exp_re), abs(got_im - exp_im)) / max(1.0, abs(exp_re), abs(exp_im))
            worst_scaled = max(worst_scaled, scaled)
            if scaled > 3e-14:
                raise AssertionError("complex quotient mismatch at row {}: {}".format(count + 1, row))
            # A combined absolute bound would hide a vanished tiny phase when
            # Re(S11) is close to 1. Enforce componentwise relative accuracy.
            if abs(exp_im) >= 1e-280:
                relative = abs((got_im - exp_im) / exp_im)
                worst_imag_relative = max(worst_imag_relative, relative)
                if relative > 3e-13:
                    raise AssertionError("imaginary component mismatch at row {}: {}".format(count + 1, row))
            count += 1
    if count != 100000:
        raise AssertionError("expected 100000 vectors, found {}".format(count))
    print("decimal quotient: {0}/{0}; worst scaled {1:.3g}; worst significant imaginary relative {2:.3g}".format(
        count, worst_scaled, worst_imag_relative))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: compare_decimal.py <vectors.csv>")
    main(sys.argv[1])
