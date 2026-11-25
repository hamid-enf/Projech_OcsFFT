#!/usr/bin/env python3
"""Independent rational time-domain AC oracle for the cancellable API.

Run: python tools/AcPowerAsyncProbe/oracle.py -- <built-runner-command>
The runner receives --oracle. This validates selected synthetic RMS/P/S/PF
numbers only, not FFT harmonics, physical sync, calibration or WPF.
"""
import math
import random
import subprocess
import sys
from fractions import Fraction


def run(command):
    randomizer = random.Random(20261030)
    cases = []
    for _ in range(1200):
        n = randomizer.choice((32, 64, 128, 256))
        voltage = [randomizer.randrange(-25, 26) for _ in range(n)]
        current = [randomizer.randrange(-25, 26) for _ in range(n)]
        voltage[0] = 25
        current[0] = -25
        shunt = randomizer.choice((None, 1, 2, 5, 10))
        cases.append((n, voltage, current, shunt))
    lines = []
    for n, voltage, current, shunt in cases:
        lines.append("{}|{}|{}|{}".format(
            n * 10, "-" if shunt is None else shunt,
            ",".join("{:.1f}".format(x / 10) for x in voltage),
            ",".join("{:.1f}".format(x / 10) for x in current)))
    process = subprocess.run(command + ["--oracle"], input="\n".join(lines) + "\n",
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)
    if process.returncode:
        raise RuntimeError("emitter failed (exit {}): {}".format(process.returncode, process.stderr))
    rows = process.stdout.splitlines()
    if len(rows) != len(cases):
        raise AssertionError("expected {} rows, received {}".format(len(cases), len(rows)))
    checks = 0
    max_scaled = 0.0
    for case, ((n, volts, signal, shunt), row) in enumerate(zip(cases, rows)):
        v = [Fraction(x, 10) for x in volts]
        a = [Fraction(x, 10 * (shunt if shunt is not None else 1)) for x in signal]
        vrms = math.sqrt(float(sum((x * x for x in v), Fraction(0)) / n))
        irms = math.sqrt(float(sum((x * x for x in a), Fraction(0)) / n))
        active = float(sum((x * y for x, y in zip(v, a)), Fraction(0)) / n)
        apparent = vrms * irms
        expected = (vrms, irms, active, apparent, active / apparent)
        values = row.split("|")
        if len(values) != len(expected):
            raise AssertionError("malformed output for case {}".format(case))
        for index, (text, target) in enumerate(zip(values, expected)):
            actual = float(text)
            if not math.isfinite(actual):
                raise AssertionError("nonfinite case {} field {}".format(case, index))
            scaled = abs(actual - target) / max(1.0, abs(target))
            checks += 1
            max_scaled = max(max_scaled, scaled)
            if scaled > 8e-13:
                raise AssertionError("case {} field {}: {} != {} (scaled error {})".format(case, index, actual, target, scaled))
    print("AC rational oracle: {}/{} pairs; {} numeric comparisons; max scaled error {:.3g}.".format(
        len(cases), len(cases), checks, max_scaled))
    print("Synthetic time-domain values only; no WPF, harmonics, sync, calibration or board claim.")


def main():
    if len(sys.argv) < 3 or sys.argv[1] != "--":
        print("Usage: oracle.py -- <runner command ...>", file=sys.stderr)
        return 2
    try:
        run(sys.argv[2:])
    except (RuntimeError, AssertionError, subprocess.TimeoutExpired, ValueError) as exc:
        print("AC rational oracle FAIL:", exc, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
