#!/usr/bin/env python3
"""Independent SciPy oracle for the C# ERES boxcar and run mapping."""
import json
import math
import sys

import numpy as np
from scipy import signal


def main(path):
    with open(path, "r", encoding="utf-8") as stream:
        rows = [json.loads(line) for line in stream if line.strip()]
    samples = np.asarray(rows[0]["samples"], dtype=np.float64)
    cases = rows[1:]
    if len(cases) != 12:
        raise AssertionError("expected twelve vectors, got %d" % len(cases))
    for case in cases:
        factor = case["factor"]
        boundaries = [0] + case["boundaries"] + [len(samples)]
        expected = []
        runs = []
        short = discarded = 0
        coeff = np.full(factor, 1.0 / factor)
        for index, (start, end) in enumerate(zip(boundaries, boundaries[1:]), 1):
            # SciPy FIR filtering is independent of the C# block loop. The
            # output at K-1, 2K-1, ... uses complete blocks only.
            values = signal.lfilter(coeff, [1.0], samples[start:end])[factor - 1 :: factor]
            tail = (end - start) % factor
            discarded += tail
            if len(values) == 0:
                short += 1
            else:
                runs.append([index, start, end, len(expected), len(values), tail])
                expected.extend(values)
        actual = np.asarray(case["values"])
        np.testing.assert_allclose(actual, expected, rtol=1e-12, atol=1e-12)
        if case["runs"] != runs:
            raise AssertionError(case["name"] + ": run map differs from SciPy segmentation")
        if (case["input_runs"] != len(boundaries) - 1
                or case["short_runs"] != short or case["discarded"] != discarded):
            raise AssertionError(case["name"] + ": run/tail counts differ")
        np.testing.assert_allclose(case["output_fs"], case["fs"] / factor, rtol=0, atol=0)
        np.testing.assert_allclose(case["delay"], (factor - 1) / 2, rtol=0, atol=0)
        np.testing.assert_allclose(case["ideal_bits"], math.log2(factor) / 2, rtol=1e-14, atol=1e-14)
        # Digital frequency pi/K is Nyquist on the decimated grid.
        _, response = signal.freqz(coeff, worN=np.asarray([math.pi / factor]))
        np.testing.assert_allclose(case["nyquist_gain"], abs(response[0]), rtol=1e-13, atol=1e-13)
        print("PASS %s: %d blocks, %d used runs, %d short, %d discarded" %
              (case["name"], len(actual), len(runs), short, discarded))
    print("RESULT: %d independent SciPy comparisons passed" % len(cases))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: compare_scipy.py <vectors.jsonl>")
    main(sys.argv[1])
