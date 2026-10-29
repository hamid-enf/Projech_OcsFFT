#!/usr/bin/env python3
"""Compare actual Core zone APIs with an independent finite-sample oracle.

The reference asks whether each sample index is inside the zone; it does not
cast or clamp index bounds and does not use prefix counts. IEEE-754 operations
on the finite inputs deliberately match the documented double timebase, and
the explicit gate check retains the historic strict gate-edge convention.
Synthetic arrays and a zero-hysteresis edge rule; not a hardware test.
"""
import argparse
import math
import random
import subprocess
import sys


def inside_zone(samples, fs, zone, candidate, i0, i1):
    start, end, low, high = zone
    first = candidate + start * fs
    last = candidate + end * fs
    # Keep the pre-existing gate-edge rule: a zone wholly outside the gate
    # is empty before applying the 1e-9 tolerance to internal boundaries.
    if first > i1 or last < i0:
        return False
    return any(first - 1e-9 <= k <= last + 1e-9 and low <= samples[k] <= high
               for k in range(i0, i1 + 1))


def qualifies(samples, fs, zones, condition, candidate, i0, i1):
    memberships = [inside_zone(samples, fs, z, candidate, i0, i1) for z in zones]
    return all(memberships) if condition == "E" else not any(memberships)


def rising_edges(samples, i0, i1):
    # Independent specification of the zero-hysteresis edge candidate rule.
    high = samples[i0] >= 0
    for k in range(i0 + 1, i1 + 1):
        if not high and samples[k] >= 0:
            high = True
            yield k
        elif high and samples[k] <= 0:
            high = False


def expected(samples, fs, zones, condition, candidate, i0, i1):
    direct = qualifies(samples, fs, zones, condition, candidate, i0, i1)
    first = next((k for k in rising_edges(samples, i0, i1)
                  if qualifies(samples, fs, zones, condition, k, i0, i1)), -1)
    return ("1" if direct else "0") + "|" + str(first)


def num(v):
    return format(v, ".17g")


def encode(samples, fs, zones, condition, candidate, i0, i1):
    ss = ",".join(num(v) for v in samples)
    zs = ";".join(",".join(num(v) for v in zone) for zone in zones)
    return "|".join((num(fs), str(i0), str(i1), str(candidate), condition, ss, zs))


def cases():
    # Independently fixed answers first: both-sided, partial and entirely
    # out-of-gate overflow. They must fail the original shared-sign bug.
    x = [-1.0, 1.0, 1.0, -1.0, 1.0]
    fixed = [
        ((-1e308, 1e308, 0.5, 1.5), ("1|1", "0|-1")),
        ((-1e308, 0.0, 0.5, 1.5), ("1|1", "0|-1")),
        ((0.0, 1e308, 0.5, 1.5), ("1|1", "0|-1")),
        ((-1e308, -1e307, 0.5, 1.5), ("0|-1", "1|1")),
        ((1e307, 1e308, 0.5, 1.5), ("0|-1", "1|1")),
    ]
    for zone, answers in fixed:
        for cond, answer in zip(("E", "N"), answers):
            case = (x, 10.0, [zone], cond, 1, 0, 4)
            if expected(*case) != answer:
                raise AssertionError("reference disagrees with fixed golden " + repr(case))
            yield case

    rng = random.Random(68249017)
    times = [-1.7976931348623157e308, -1e308, -1e200, -1e6, -1.0, -0.5,
             -1e-9, -1e-20, 0.0, 1e-20, 1e-9, 0.5, 1.0, 1e6,
             1e200, 1e308, 1.7976931348623157e308]
    rates = [1e-300, 1e-100, 1e-8, 0.5, 1.0, 10.0, 1e8, 1e100, 1e300]
    levels = [-2.0, -1.0, -0.5, 0.5, 1.0, 2.0]
    for _ in range(12000):
        n = rng.randint(2, 35)
        samples = [rng.choice((-1.0, 1.0)) for _ in range(n)]
        i0 = rng.randrange(n)
        i1 = rng.randrange(i0, n)
        candidate = rng.randint(i0, i1)
        fs = rng.choice(rates)
        zones = []
        for _ in range(rng.randint(1, 4)):
            start, end = sorted(rng.sample(times, 2))
            low, high = sorted((rng.choice(levels), rng.choice(levels)))
            zones.append((start, end, low, high))
        yield samples, fs, zones, rng.choice(("E", "N")), candidate, i0, i1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", required=True, help="dotnet host executable")
    parser.add_argument("--assembly", required=True, help="compiled ZoneTriggerProbe DLL")
    args = parser.parse_args()
    rows, answers = [], []
    overflow, negative, positive, zero_candidates = 0, 0, 0, 0
    for case in cases():
        samples, fs, zones, _, candidate, i0, i1 = case
        rows.append(encode(*case))
        answers.append(expected(*case))
        endpoints = [candidate + t * fs for z in zones for t in z[:2]]
        overflow += any(math.isinf(v) for v in endpoints)
        negative += any(v == -math.inf for v in endpoints)
        positive += any(v == math.inf for v in endpoints)
        zero_candidates += not any(rising_edges(samples, i0, i1))
    run = subprocess.run([args.dotnet, args.assembly, "--oracle-stdin"],
                         input="\n".join(rows) + "\n", text=True,
                         capture_output=True, timeout=90)
    if run.returncode:
        print("ZONE_ORACLE FAIL: probe exited", run.returncode, file=sys.stderr)
        print(run.stderr, file=sys.stderr)
        return 1
    actual = run.stdout.splitlines()
    if len(actual) != len(answers):
        print("ZONE_ORACLE FAIL: row count", len(actual), "expected", len(answers), file=sys.stderr)
        return 1
    for i, (want, got) in enumerate(zip(answers, actual)):
        if got != want:
            print("ZONE_ORACLE FAIL: row", i, "expected", want, "got", got, file=sys.stderr)
            print("input:", rows[i], file=sys.stderr)
            return 1
    print("ZONE_ORACLE PASS: {} actual direct + {} indexed results; overflow {}, "
          "negative {}, positive {}, no candidates {}".format(
              len(rows), len(rows), overflow, negative, positive, zero_candidates))
    return 0


if __name__ == "__main__":
    sys.exit(main())
