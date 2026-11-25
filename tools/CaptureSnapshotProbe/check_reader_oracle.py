#!/usr/bin/env python3
"""Independent Python byte-level oracle against the real Core lazy readers.

Uses synthetic schema-v1 files and deterministic random values. No WPF,
physical continuity, authenticated headers or target-runtime guarantee.
Run with --dotnet HOST --assembly BUILT_CAPTURE_SNAPSHOT_PROBE.
"""
import argparse
import json
import math
import random
import struct
import subprocess
import tempfile
from pathlib import Path

MASK = (1 << 64) - 1
FNV_OFFSET = 0xCBF29CE484222325
FNV_PRIME = 0x100000001B3


def fnv(data):
    value = FNV_OFFSET
    for byte in data:
        value = ((value ^ byte) * FNV_PRIME) & MASK
    return value


def bits(value):
    return "%016X" % struct.unpack("<Q", struct.pack("<d", value))[0]


def make_file(path, values):
    payload = b"".join(struct.pack("<d", value) for value in values)
    header = json.dumps({"schema_version": 1, "sample_count": len(values), "sample_rate": 10,
                         "source_type": "python-oracle", "checksum_fn": "fnv1a64",
                         "payload_checksum": "%016X" % fnv(payload)}, separators=(",", ":")).encode("utf-8")
    path.write_bytes(b"ENFCAP1" + struct.pack("<i", len(header)) + header + payload)


def expected(values, budget, start, count):
    n = len(values)
    stride = max(1, (n + budget - 1) // budget)
    span = values[start:min(n, start + count)] if start < n else []
    sparse = values[::stride]
    extremes, indices = [], []
    for begin in range(0, n, stride):
        best = begin
        for i in range(begin + 1, min(begin + stride, n)):
            if abs(values[i]) > abs(values[best]):
                best = i
        extremes.append(values[best])
        indices.append(best)
    encode = lambda seq: ",".join(bits(x) for x in seq)
    return "\t".join((str(stride), str(stride), encode(span), encode(sparse), encode(extremes),
                      ",".join(str(i) for i in indices), str(n)))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", required=True)
    parser.add_argument("--assembly", required=True)
    parser.add_argument("--cases", type=int, default=3000)
    args = parser.parse_args()
    if args.cases < 1:
        parser.error("--cases must be positive")
    rng = random.Random(0xD4653)
    special = [0.0, -0.0, 1.0, -1.0, 1e308, -1e308, math.inf, -math.inf, math.nan]
    with tempfile.TemporaryDirectory(prefix="enf-snapshot-oracle-") as directory:
        requests, answers = [], []
        for case in range(args.cases):
            n = rng.randrange(0, 130)
            values = [rng.choice(special) if rng.random() < 0.2 else rng.randint(-1000000, 1000000) / 32
                      for _ in range(n)]
            # Exact ties and NaN-first buckets are deliberately frequent.
            if n >= 4 and case % 4 == 0:
                values[0:4] = [math.nan, 1.0, -1.0, 1.0]
            budget = rng.choice([1, 2, 3, 7, 32, n + 1, rng.randrange(1, 180)])
            start = rng.randrange(0, n + 5)
            count = rng.randrange(0, n + 10)
            path = Path(directory, "%05d.enfcap" % case)
            make_file(path, values)
            requests.append("%s\t%d\t%d\t%d" % (path, budget, start, count))
            answers.append(expected(values, budget, start, count))
        result = subprocess.run([args.dotnet, args.assembly, "--oracle"], input="\n".join(requests) + "\n",
                                text=True, capture_output=True, timeout=180)
        if result.returncode:
            print("ORACLE runner failed:", result.stderr)
            return 1
        got = result.stdout.splitlines()
        if len(got) != len(answers):
            print("ORACLE line count mismatch:", len(got), "vs", len(answers), result.stderr)
            return 1
        for i, (actual, wanted) in enumerate(zip(got, answers)):
            if actual != wanted:
                print("ORACLE mismatch at case", i, "\nexpected:", wanted, "\nactual:  ", actual)
                return 1
    print("CAP-D46..D50 READER ORACLE PASS: %d/%d independent bit-exact cases." % (len(answers), len(answers)))
    print("Synthetic only: no WPF, device, header authentication or physical continuity claim.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
