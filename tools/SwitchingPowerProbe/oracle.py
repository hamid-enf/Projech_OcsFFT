#!/usr/bin/env python3
"""Independent exact-rational oracle for synthetic selected-window power.

Example: python tools/SwitchingPowerProbe/oracle.py -- <built-runner-command>
The runner is invoked with --oracle. This is not a physical measurement.
"""
import math
import random
import subprocess
import sys
from fractions import Fraction


def event(volts, amps, sample_rate, first, last):
    powers = [volts[k] * amps[k] for k in range(first, last + 1)]
    weighted = powers[0] / 2 + sum(powers[1:-1], Fraction(0)) + powers[-1] / 2
    absolute_weighted = abs(powers[0]) / 2 + sum((abs(x) for x in powers[1:-1]), Fraction(0)) + abs(powers[-1]) / 2
    return ((Fraction(last - first, sample_rate), weighted / sample_rate,
             min(powers), max(powers), any(x < 0 for x in powers)),
            absolute_weighted / sample_rate)


def run(command):
    rng = random.Random(20261029)
    # Each sample is encoded as exact decimal tenths in the model. C# parses
    # binary doubles, so comparisons include rounding in those inputs.
    cases = []
    for _ in range(2000):
        n = rng.randint(3, 85)
        v = [rng.randint(-25, 25) for _ in range(n)]
        i = [rng.randint(-25, 25) for _ in range(n)]
        a = rng.randint(0, n - 3)
        b = rng.randint(a + 1, n - 2)
        c = rng.randint(b, n - 2)
        d = rng.randint(c + 1, n - 1)
        on, off = ((a, b), (c, d)) if rng.randrange(2) else ((c, d), (a, b))
        fs = rng.choice((1, 2, 3, 5, 10, 100, 1000, 1000000))
        freq = rng.choice((None, 1, 10, 333, 1000))
        cases.append((v, i, fs, freq, on, off))
    lines = []
    for volts, amps, fs, frequency, on, off in cases:
        lines.append("{}|{}|{}|{}|{}|{}|{}|{}".format(
            fs, "-" if frequency is None else frequency,
            on[0], on[1], off[0], off[1],
            ",".join(str(v / 10) for v in volts),
            ",".join(str(v / 10) for v in amps)))
    process = subprocess.run(command + ["--oracle"], input="\n".join(lines) + "\n",
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)
    if process.returncode:
        raise RuntimeError("emitter failed (exit {}): {}".format(process.returncode, process.stderr))
    output = process.stdout.splitlines()
    if len(output) != len(cases):
        raise AssertionError("expected {} lines, got {}".format(len(cases), len(output)))
    checks = 0
    max_scaled_error = 0.0

    def near(actual, target, scale, context):
        nonlocal checks, max_scaled_error
        checks += 1
        actual, target, scale = float(actual), float(target), float(scale)
        if not math.isfinite(actual):
            raise AssertionError(context + ": nonfinite result")
        error = abs(actual - target)
        scaled = error / max(1.0, abs(scale), abs(target))
        max_scaled_error = max(max_scaled_error, scaled)
        if scaled > 8e-13:
            raise AssertionError("{}: {} != {} (scaled error {})".format(context, actual, target, scaled))

    for index, ((v, i, fs, freq, on, off), line) in enumerate(zip(cases, output)):
        volts = [Fraction(x, 10) for x in v]
        amps = [Fraction(x, 10) for x in i]
        first, first_scale = event(volts, amps, fs, *on)
        second, second_scale = event(volts, amps, fs, *off)
        fields = line.split("|")
        if len(fields) != 4:
            raise AssertionError("case {} malformed line".format(index))
        for label, values, model, scale in (("on", fields[0], first, first_scale), ("off", fields[1], second, second_scale)):
            numbers = values.split(",")
            if len(numbers) != 5:
                raise AssertionError("case {} malformed {}".format(index, label))
            for position in (0, 2, 3):
                near(numbers[position], model[position], model[position], "case {} {} field {}".format(index, label, position))
            near(numbers[1], model[1], scale, "case {} {} energy".format(index, label))
            if (numbers[4] == "1") != model[4]:
                raise AssertionError("case {} {} negative-power flag".format(index, label))
        total = first[1] + second[1]
        total_scale = first_scale + second_scale
        near(fields[2], total, total_scale, "case {} total".format(index))
        if freq is None:
            if fields[3] != "-":
                raise AssertionError("case {} fabricated frequency estimate".format(index))
        else:
            near(fields[3], total * freq, total_scale * freq, "case {} repeated estimate".format(index))
    print("Switching rational oracle: {}/{} cases, {} numeric comparisons, max scaled error {:.3g}.".format(
        len(cases), len(cases), checks, max_scaled_error))
    print("Synthetic selected windows only; no timing, deskew, calibration or board claim.")


def main():
    if len(sys.argv) < 3 or sys.argv[1] != "--":
        print("Usage: oracle.py -- <runner command ...>", file=sys.stderr)
        return 2
    try:
        run(sys.argv[2:])
    except (RuntimeError, AssertionError, subprocess.TimeoutExpired, ValueError) as exc:
        print("Switching rational oracle FAIL:", exc, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
