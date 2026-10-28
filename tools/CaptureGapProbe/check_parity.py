#!/usr/bin/env python3
"""Deterministic independent v1-header oracle vs. C# and Python readers.

Default: python tools/CaptureGapProbe/check_parity.py
For a precompiled probe: python .../check_parity.py -- <dotnet> <probe.dll>
Fixtures live only in a fresh temporary directory and are removed afterwards.
"""
from pathlib import Path
import json
import random
import struct
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "sdk" / "python"))
import enf  # noqa: E402

MAX = 2 ** 63 - 1


def scalar_int(value, allow_string=False):
    if allow_string and isinstance(value, str):
        text = value.strip()
        digits = text[1:] if text.startswith(("-", "+")) else text
        if not digits or any(c not in "0123456789" for c in digits):
            raise ValueError("bad integer string")
        value = int(text)
    if isinstance(value, bool):
        raise ValueError("boolean integer")
    if isinstance(value, int):
        if -(2 ** 63) <= value <= MAX:
            return value
    raise ValueError("bad integer")


def flag_value(value):
    if isinstance(value, bool):
        return value
    if isinstance(value, str):
        value = value.strip().lower()
        if value in ("true", "1"):
            return True
        if value in ("false", "0"):
            return False
    elif isinstance(value, int):
        if value == 0:
            return False
        if value == 1:
            return True
    raise ValueError("bad flag")


def oracle(header):
    try:
        source = header.get("source_params")
        if source is None:
            source = {}
        if not isinstance(source, dict):
            raise ValueError("source must be an object")
        interrupted = flag_value(header["interrupted"]) if "interrupted" in header else False
        has_total = "gaps_total_missing" in source
        total = scalar_int(source["gaps_total_missing"], True) if has_total else 0
        if total < 0:
            raise ValueError("negative total")
        truncated = flag_value(source["gaps_truncated"]) if "gaps_truncated" in source else False
        if truncated and not has_total:
            raise ValueError("truncation requires total")
        raw = source.get("gaps")
        if raw is None:
            if total != 0 or truncated:
                raise ValueError("orphan metadata")
            return ("ok", 0, False, interrupted, ())
        if not isinstance(raw, list):
            raise ValueError("not a list")
        last, subtotal, pairs = -1, 0, []
        for pair in raw:
            if not isinstance(pair, list) or len(pair) != 2:
                raise ValueError("bad pair")
            index, missing = scalar_int(pair[0]), scalar_int(pair[1])
            if not (last <= index <= 8 and index >= 0 and missing > 0):
                raise ValueError("bad grid")
            subtotal += missing
            if subtotal > MAX:
                raise ValueError("overflow")
            last = index
            pairs.append((index, missing))
        if (not truncated and total != subtotal) or (truncated and total < subtotal):
            raise ValueError("bad total")
        return ("ok", total, truncated, interrupted, tuple(pairs))
    except (ValueError, OverflowError):
        return ("invalid",)


def fnv(data):
    value = 0xCBF29CE484222325
    for byte in data:
        value = ((value ^ byte) * 0x100000001B3) & (2 ** 64 - 1)
    return "%016X" % value


def make_case(rng, mode):
    false = [False, "false", "FALSE", " 0 ", 0]
    true = [True, "true", "TRUE", " 1 ", 1]
    pairs = [[i, rng.randint(1, 5)] for i in sorted(rng.choices(range(9), k=rng.randrange(5)))]
    total = sum(p[1] for p in pairs)
    if mode == 0:
        source = rng.choice([{}, None, {"gaps": None, "gaps_total_missing": 0, "gaps_truncated": False}])
    elif mode == 1:
        source = {"gaps": pairs, "gaps_total_missing": str(total) if rng.randrange(2) else total,
                  "gaps_truncated": rng.choice(false)}
    elif mode == 2:
        source = {"gaps": pairs, "gaps_total_missing": total + rng.randrange(6),
                  "gaps_truncated": rng.choice(true)}
    elif mode == 3:
        source = {"gaps_total_missing": rng.randint(1, 9)}
    elif mode == 4:
        source = {"gaps": None, "gaps_total_missing": 0, "gaps_truncated": rng.choice(true)}
    elif mode == 5:
        source = {"gaps": [], "gaps_truncated": rng.choice([None, "maybe", 2, ""])}
    elif mode == 6:
        source = rng.choice([[], [1], "source", 0])
    elif mode == 7:
        source = {"gaps": rng.choice([{}, "ledger", 123])}
    elif mode == 8:
        source = {"gaps": [[1.5, 1]], "gaps_total_missing": 1}
    elif mode == 9:
        source = {"gaps": [[1, 1.5]], "gaps_total_missing": 1}
    elif mode == 10:
        source = {"gaps": [[rng.choice([-1, 9]), 1]], "gaps_total_missing": 1}
    elif mode == 11:
        source = {"gaps": [[5, 1], [2, 1]], "gaps_total_missing": 2}
    elif mode == 12:
        source = {"gaps": [], "gaps_total_missing": rng.choice([False, True])}
    elif mode == 13:
        source = {"gaps_total_missing": -1}
    elif mode == 14:
        source = {"gaps": [[2, 1]], "gaps_total_missing": 2}
    elif mode == 15:
        source = {"gaps": [[1, MAX], [1, MAX], [2, 2]], "gaps_total_missing": 0}
    elif mode == 16:
        source = {"gaps": [[2, 1]]}
    elif mode == 17:
        source = {"gaps": [[2, float(2 ** 53)]], "gaps_total_missing": float(2 ** 53)}
    elif mode == 18:
        source = {"gaps": rng.choice([[[1]], [[1, 1, 1]], ["pair"], [None]]), "gaps_total_missing": 0}
    elif mode == 19:
        source = {"gaps": [[2, MAX]], "gaps_total_missing": MAX}
    elif mode == 21:
        source = {"gaps": [[1.0, 1]], "gaps_total_missing": 1}
    elif mode == 22:
        source = {"gaps": [[1, 1]], "gaps_total_missing": 1.0}
    elif mode == 23:
        source = {"gaps": [], "gaps_truncated": 0.0}
    else:
        source = {}
    header = {"schema_version": 1, "sample_rate": 1000, "sample_count": 8,
              "created_utc": "2026-10-28T00:00:00Z", "source_type": "parity",
              "source_params": source, "checksum_fn": "fnv1a64"}
    if mode == 20:
        header["interrupted"] = rng.choice([None, "maybe", 2, []])
    elif rng.randrange(2):
        header["interrupted"] = rng.choice(false + true)
    return header


def python_result(path):
    try:
        cap = enf.read_capture(path)
        unified = enf.read_unified(path)
        result = ("ok", cap.gaps_total_missing, cap.gaps_truncated, cap.interrupted, cap.gaps)
        if (unified.v1_gaps_total_missing, unified.v1_gaps_truncated,
                unified.interrupted, unified.v1_gaps) != result[1:]:
            return ("error", "unified v1 metadata differs")
        return result
    except enf.EnfFormatError:
        try:
            enf.read_unified(path)
        except enf.EnfFormatError:
            return ("invalid",)
        return ("error", "unified accepted invalid input")


def parse_scan(line):
    parts = line.rstrip("\n").split("\t")
    name, status = parts[:2]
    if status == "invalid":
        return name, ("invalid",)
    if status != "ok" or len(parts) != 6:
        return name, ("error", line.rstrip())
    gaps = tuple(tuple(int(x) for x in pair.split(":")) for pair in parts[5].split(";") if pair)
    return name, ("ok", int(parts[2]), parts[3] == "1", parts[4] == "1", gaps)


def main():
    if len(sys.argv) > 1:
        if sys.argv[1] != "--" or len(sys.argv) < 3:
            raise SystemExit("Usage: check_parity.py [-- <dotnet> <probe.dll>]")
        command = sys.argv[2:]
    else:
        command = ["dotnet", "run", "--project", str(ROOT / "tools" / "CaptureGapProbe"),
                   "-p:EnableNet10=true", "--"]
    rng = random.Random(20261028)
    payload = struct.pack("<8d", *([0.0] * 8))
    expected = {}
    with tempfile.TemporaryDirectory(prefix="enf-gap-parity-") as temp:
        folder = Path(temp)
        for i in range(24 * 60):
            header = make_case(rng, i % 24)
            header["payload_checksum"] = fnv(payload)
            blob = json.dumps(header, ensure_ascii=True).encode("utf-8")
            name = "%04d.enfcap" % i
            (folder / name).write_bytes(b"ENFCAP1" + struct.pack("<i", len(blob)) + blob + payload)
            expected[name] = oracle(header)
        run = subprocess.run(command + ["--scan", str(folder)], cwd=str(ROOT),
                             text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        if run.returncode:
            raise SystemExit("C# scanner failed:\n" + run.stdout + "\n" + run.stderr)
        actual = {}
        for line in run.stdout.splitlines():
            if "\t" not in line or line.split("\t", 1)[0] not in expected:
                continue  # dotnet build diagnostics are not fixture results
            name, result = parse_scan(line)
            if name in actual:
                raise SystemExit("C# scanner returned a duplicate result: " + name)
            actual[name] = result
        if set(actual) != set(expected):
            raise SystemExit("Scanner result names differ: expected %d, got %d" % (len(expected), len(actual)))
        mismatches = []
        for name, want in expected.items():
            py = python_result(folder / name)
            cs = actual[name]
            if py != want or cs != want:
                mismatches.append((name, want, py, cs))
        if mismatches:
            for mismatch in mismatches[:15]:
                print("MISMATCH", mismatch)
            raise SystemExit("%d fixture(s) disagreed" % len(mismatches))
        valid = sum(v[0] == "ok" for v in expected.values())
        print("Gap parity oracle: %d/%d C# + Python fixtures agree (%d valid, %d rejected)."
              % (len(expected), len(expected), valid, len(expected) - valid))
        print("All payload hashes are valid; this checks header semantics, not physical capture loss.")


if __name__ == "__main__":
    main()
