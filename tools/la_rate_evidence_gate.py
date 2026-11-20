#!/usr/bin/env python3
"""Fail-closed review of externally measured LA rate evidence.

Not a benchmark or hardware approval: numbers in a JSON file are claims until
validated against the instrument/firmware logs. No input => no approval.
Usage: python3 tools/la_rate_evidence_gate.py path/to/board-measurement.json

Schema: board_id, firmware_revision, reference_instrument, timer_divisor,
scenarios: a list with names 'quiet', 'dense', 'interference', each containing
lane_count, actual_rate_hz, duration_s, expected_samples, received_samples,
expected_edges, received_edges, dropped_samples, dma_errors,
max_reader_latency_us and measured_wire_bytes_per_second. One lane width per
report; repeat the entire run for every width to be claimed supported.
"""
import json
import sys
from pathlib import Path

TIMER_HZ = 240_000_000
MAX_PAYLOAD_BPS = 10_000_000  # conservative existing DigitalWireBudget, not line rate
SAFE_RING_SAMPLES = 65_504     # existing 65,760 sample ring less 256-word guard
REQUIRED = {"quiet", "dense", "interference"}


def validate(report):
    failures = []
    for key in ("board_id", "firmware_revision", "reference_instrument"):
        if not isinstance(report.get(key), str) or not report[key].strip():
            failures.append("missing instrument traceability: " + key)
    divisor = report.get("timer_divisor")
    if type(divisor) is not int or divisor not in (10, 9, 8, 6, 5, 4):
        failures.append("timer_divisor must be 10, 9, 8, 6, 5 or 4 (24, 26.667, 30, 40, 48, 60 MS/s; /7 retired)")
        return failures
    target = TIMER_HZ / divisor
    scenarios = report.get("scenarios")
    if not isinstance(scenarios, list):
        return failures + ["missing scenarios: quiet, dense, interference"]
    names = [row.get("name") for row in scenarios if isinstance(row, dict)]
    if len(scenarios) != 3 or sorted(str(name) for name in names) != sorted(REQUIRED):
        failures.append("exactly one quiet, dense and interference scenario required")
    widths = set()
    for row in scenarios:
        if not isinstance(row, dict):
            failures.append("scenario must be an object")
            continue
        name = str(row.get("name", "unnamed"))
        keys = ("lane_count", "actual_rate_hz", "duration_s", "expected_samples",
                "received_samples", "expected_edges", "received_edges",
                "dropped_samples", "dma_errors", "max_reader_latency_us",
                "measured_wire_bytes_per_second")
        if any(type(row.get(key)) not in (int, float) or
               not (0 <= row[key] < float("inf")) for key in keys):
            failures.append(name + ": missing/nonfinite/negative measurement")
            continue
        width = row["lane_count"]
        if type(width) is not int or width < 1 or width > 7:
            failures.append(name + ": invalid lane count")
        widths.add(width)
        if row["duration_s"] <= 0 or row["expected_samples"] < SAFE_RING_SAMPLES * 2:
            failures.append(name + ": record must exceed two safe ring laps")
        if (row["duration_s"] > 0 and
                abs(row["expected_samples"] - row["duration_s"] * row["actual_rate_hz"])
                > max(1, row["expected_samples"] * .01)):
            failures.append(name + ": sample count disagrees with reference duration/rate")
        if row["measured_wire_bytes_per_second"] <= 0:
            failures.append(name + ": missing measured wire rate")
        if name == "dense" and row["expected_edges"] < row["expected_samples"] / 16:
            failures.append(name + ": dense workload has too few measured edges")
        if abs(row["actual_rate_hz"] - target) > target * .01:
            failures.append(name + ": reference rate differs from nominal TIM4 by >1%")
        # Never accept matching totals alone: dropped and edge counts can disagree.
        for key in ("dropped_samples", "dma_errors"):
            if row[key] != 0:
                failures.append(name + ": " + key + " is nonzero")
        if row["expected_samples"] != row["received_samples"]:
            failures.append(name + ": source and received sample totals differ")
        if row["expected_edges"] != row["received_edges"]:
            failures.append(name + ": source and received edge totals differ")
        if row["max_reader_latency_us"] >= SAFE_RING_SAMPLES * 1e6 / target:
            failures.append(name + ": reader latency exceeds one guarded ring lap")
        if row["measured_wire_bytes_per_second"] > MAX_PAYLOAD_BPS:
            failures.append(name + ": wire demand exceeds conservative payload budget")
    if len(widths) > 1:
        failures.append("compare one lane width per report; do not mix widths")
    return failures


def main(argv):
    if len(argv) != 2:
        print("NO APPROVAL: supply measured board JSON; timer arithmetic alone is insufficient.")
        return 2
    try:
        report = json.loads(Path(argv[1]).read_text(encoding="utf-8"))
        if not isinstance(report, dict):
            raise ValueError("root must be an object")
        failures = validate(report)
    except (OSError, UnicodeError, ValueError) as exc:
        print("NO APPROVAL: " + str(exc))
        return 2
    if failures:
        for issue in failures:
            print("NO APPROVAL: " + issue)
        return 1
    print("CONDITIONAL REVIEW ONLY: submitted measurements meet numeric gates. "
          "Instrument logs, DMA/DMAMUX counters, firmware revision, simultaneous "
          "resource behaviour and Windows build must still be verified; "
          "do NOT certify experimental 24/30/40/48/60 board capture from this script alone.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
