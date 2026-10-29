#!/usr/bin/env python3
"""Independent exact-rational synthetic profiler oracle (not a metrology source).

Example: python tools/PowerProfilerProbe/oracle.py -- dotnet run --project
         tools/PowerProfilerProbe -c Debug --
The script appends --oracle to the supplied command and feeds its line protocol.
"""
import math
import random
import subprocess
import sys
from fractions import Fraction


def classify(value):
    if Fraction(-2) <= value <= Fraction(-1, 2):
        return "negative"
    if Fraction(0) <= value <= Fraction(2, 5):
        return "low"
    if Fraction(1, 2) <= value <= Fraction(2):
        return "high"
    return None


def expected(values, fs, voltage):
    states, segments, unclassified = {}, [], []
    active = None
    for i, value in enumerate(values):
        name = classify(value)
        if name is None:
            unclassified.append(value)
            active = None
            continue
        if name not in states:
            states[name] = {"values": [], "segments": 0}
        states[name]["values"].append(value)
        if active is None or active["name"] != name:
            active = {"name": name, "start": i, "end": i, "values": []}
            segments.append(active)
            states[name]["segments"] += 1
        active["end"] = i
        active["values"].append(value)
    charge = sum(values, Fraction(0)) / fs
    return {
        "duration": Fraction(len(values), fs),
        "mean": sum(values, Fraction(0)) / len(values),
        "charge": charge,
        "energy": charge * voltage,
        "has_energy": voltage > 0,
        "unclassified": unclassified,
        "states": states,
        "segments": segments,
    }


def run(command):
    rng = random.Random(20261029)
    cases = [([0, 0, 0], 1, 0), ([1, 1, 25, 1, 1], 10, 33),
             ([-20, -5, -4, 0, 4, 5, 20], 3, 10)]
    for _ in range(747):
        values = [rng.randint(-25, 25) for _ in range(rng.randint(1, 80))]
        cases.append((values, rng.choice([1, 2, 3, 10, 100, 1000, 10000]), rng.choice([0, 1, 10, 33])))
    lines = ["{}|{}|{}".format(fs, voltage / 10, ",".join(str(v / 10) for v in values))
             for values, fs, voltage in cases]
    proc = subprocess.run(command + ["--oracle"], input="\n".join(lines) + "\n",
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)
    if proc.returncode:
        raise RuntimeError("emitter failed (exit {}): {}".format(proc.returncode, proc.stderr))
    outputs = proc.stdout.splitlines()
    if len(outputs) != len(cases):
        raise AssertionError("expected {} result lines, got {}".format(len(cases), len(outputs)))
    numeric_checks = 0
    max_error = 0.0

    def near(actual, wanted, context):
        nonlocal numeric_checks, max_error
        numeric_checks += 1
        actual = float(actual)
        target = float(wanted)
        if not math.isfinite(actual):
            raise AssertionError("{}: nonfinite {}".format(context, actual))
        # Inputs are exact decimal tenths in the oracle but binary doubles in
        # Core; this tolerance includes their rounding and accumulation order.
        absolute_error = abs(actual - target)
        error = absolute_error / max(abs(target), 1e-5)
        max_error = max(max_error, error)
        # Around exact zero, different valid summation orders can retain a
        # binary rounding residue; do not use an arbitrary relative tolerance.
        if absolute_error > 5e-15 + 1e-10 * abs(target):
            raise AssertionError("{}: {} != {} (absolute error {})".format(context, actual, target, absolute_error))

    for index, ((ints, fs, voltage), output) in enumerate(zip(cases, outputs)):
        values = [Fraction(v, 10) for v in ints]
        model = expected(values, fs, Fraction(voltage, 10))
        fields = output.split("|")
        if len(fields) != 9:
            raise AssertionError("case {}: wrong field count {}".format(index, fields))
        for position, key in enumerate(("duration", "mean", "charge", "energy")):
            near(fields[position], model[key], "case {} {}".format(index, key))
        assert (fields[4] == "1") == model["has_energy"], (index, "energy availability")
        assert int(fields[5]) == len(model["unclassified"]), (index, "unclassified count")
        near(fields[6], sum(model["unclassified"], Fraction(0)) / fs, "case {} unclassified charge".format(index))
        rows = {}
        if fields[7]:
            for item in fields[7].split(","):
                parts = item.split(":")
                if len(parts) != 6 or parts[0] in rows:
                    raise AssertionError("case {} duplicate/malformed state".format(index))
                rows[parts[0]] = parts
        assert set(rows) == set(model["states"]), (index, "state names", rows, model["states"])
        for name, state in model["states"].items():
            row, samples = rows[name], state["values"]
            assert int(row[1]) == len(samples) and int(row[5]) == state["segments"], (index, name, "counts")
            near(row[2], Fraction(len(samples), fs), "case {} {} duration".format(index, name))
            near(row[3], sum(samples, Fraction(0)) / len(samples), "case {} {} mean".format(index, name))
            near(row[4], sum(samples, Fraction(0)) / fs, "case {} {} charge".format(index, name))
        segs = fields[8].split(",") if fields[8] else []
        assert len(segs) == len(model["segments"]), (index, "segment count")
        for actual, segment in zip(segs, model["segments"]):
            parts, samples = actual.split(":"), segment["values"]
            assert len(parts) == 6 and parts[0] == segment["name"] and int(parts[1]) == segment["start"] and int(parts[2]) == segment["end"], (index, "segment identity")
            near(parts[3], Fraction(len(samples), fs), "case {} segment duration".format(index))
            near(parts[4], sum(samples, Fraction(0)) / len(samples), "case {} segment mean".format(index))
            near(parts[5], sum(samples, Fraction(0)) / fs, "case {} segment charge".format(index))
    print("Profiler rational oracle: {}/{} cases, {} numeric checks, max scaled error {:.3g}.".format(
        len(cases), len(cases), numeric_checks, max_error))

    # A separate exact-rational battery model exercises the event term and
    # capacity conversion independently of the C# double implementation.
    battery = []
    for _ in range(500):
        sleep_micro = rng.randint(1, 5000)
        events = rng.randint(0, 1000)
        charge_micro = rng.randint(0, 20000)
        capacity_tenths = rng.randint(1, 20000)
        battery.append((sleep_micro, events, charge_micro, capacity_tenths))
    lines = ["B|{}|{}|{}|{}".format(
        format(sleep / 1e6, ".6f"), events, format(charge / 1e6, ".6f"), format(capacity / 10, ".1f"))
        for sleep, events, charge, capacity in battery]
    proc = subprocess.run(command + ["--oracle"], input="\n".join(lines) + "\n",
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)
    if proc.returncode:
        raise RuntimeError("battery emitter failed (exit {}): {}".format(proc.returncode, proc.stderr))
    outputs = proc.stdout.splitlines()
    if len(outputs) != len(battery):
        raise AssertionError("expected {} battery lines, got {}".format(len(battery), len(outputs)))
    numeric_checks = 0
    max_error = 0.0
    for index, ((sleep, events, charge, capacity), output) in enumerate(zip(battery, outputs)):
        parts = output.split("|")
        if len(parts) != 3 or parts[0] != "B":
            raise AssertionError("case {}: malformed battery line".format(index))
        average = Fraction(sleep, 1000000) + Fraction(events * charge, 1000000 * 86400)
        days = Fraction(capacity, 10) * Fraction(18, 5) / (average * 86400)
        near(parts[1], average, "battery {} average".format(index))
        near(parts[2], days, "battery {} days".format(index))
    print("Battery rational oracle: {}/{} cases, {} numeric checks, max scaled error {:.3g}.".format(
        len(battery), len(battery), numeric_checks, max_error))
    print("Synthetic inputs only; no physical calibration or real capture claim.")


def main():
    if len(sys.argv) < 3 or sys.argv[1] != "--":
        print("Usage: oracle.py -- <runner command ...>", file=sys.stderr)
        return 2
    try:
        run(sys.argv[2:])
    except (RuntimeError, AssertionError, subprocess.TimeoutExpired, ValueError) as exc:
        print("Profiler oracle FAIL:", exc, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
