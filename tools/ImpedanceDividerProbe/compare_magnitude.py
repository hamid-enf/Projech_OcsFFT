#!/usr/bin/env python3
"""Compare C# impedance magnitudes with Python's independent scaled hypot."""
import csv
import math
import sys


def main(path):
    count = 0
    worst = 0.0
    with open(path, newline="", encoding="utf-8") as stream:
        for row in csv.DictReader(stream):
            re = float(row["re_ohm"])
            im = float(row["im_ohm"])
            observed = float(row["magnitude_ohm"])
            expected = math.hypot(re, im)
            error = abs(observed - expected) / expected if expected else abs(observed)
            if not math.isfinite(error) or error > 1e-14:
                raise AssertionError("vector %d: %r != %r (error %r)" % (count, observed, expected, error))
            worst = max(worst, error)
            count += 1
    if count != 100000:
        raise AssertionError("expected 100000 vectors, got %d" % count)
    print("RESULT: %d magnitude-hypot comparisons passed; worst relative error %.3g" % (count, worst))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: compare_magnitude.py <vectors.csv>")
    main(sys.argv[1])
