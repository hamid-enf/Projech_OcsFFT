#!/usr/bin/env python3
"""Compare C# divider estimates with Python's complex division, not a board."""
import cmath
import csv
import math
import sys


def main(path):
    count = 0
    worst = 0.0
    with open(path, newline="", encoding="utf-8") as stream:
        for row in csv.DictReader(stream):
            gain_db = float(row["gain_db"])
            phase_deg = float(row["phase_deg"])
            reference = float(row["r_ref_ohm"])
            observed = complex(float(row["z_re_ohm"]), float(row["z_im_ohm"]))
            h = 10.0 ** (gain_db / 20.0) * cmath.exp(1j * math.radians(phase_deg))
            if abs(1.0 - h) ** 2 < 1e-9:
                raise AssertionError("random corpus unexpectedly entered the refusal zone")
            expected = reference * h / (1.0 - h)
            error = abs(observed - expected) / max(1.0, abs(expected))
            if not math.isfinite(error) or error > 1e-11:
                raise AssertionError("vector %d: %r != %r (error %r)" % (count, observed, expected, error))
            worst = max(worst, error)
            count += 1
    if count != 100000:
        raise AssertionError("expected 100000 vectors, got %d" % count)
    print("RESULT: %d complex-division comparisons passed; worst normalized error %.3g" % (count, worst))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: compare_complex.py <vectors.csv>")
    main(sys.argv[1])
