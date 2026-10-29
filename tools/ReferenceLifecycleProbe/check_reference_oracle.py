#!/usr/bin/env python3
"""Independent byte-level checked full-reader oracle, synthetic files only.

Requires a built ReferenceLifecycleProbe and a compatible runtime host.
Does not establish WPF, Windows, authenticity, or physical continuity.
"""
import argparse
import json
import random
import struct
import subprocess
import tempfile
from pathlib import Path

MASK = (1 << 64) - 1


def fnv(data):
    value = 0xCBF29CE484222325
    for byte in data:
        value = ((value ^ byte) * 0x100000001B3) & MASK
    return value


def make_file(path, words, rate, corrupt):
    payload = b"".join(struct.pack("<Q", w) for w in words)
    header = json.dumps({"schema_version": 1, "sample_count": len(words), "sample_rate": rate,
                         "source_type": "independent-reference-oracle", "checksum_fn": "fnv1a64",
                         "payload_checksum": "%016X" % fnv(payload)}, separators=(",", ":")).encode("utf-8")
    if corrupt and payload:
        payload = payload[:-1] + bytes([payload[-1] ^ 1])
    path.write_bytes(b"ENFCAP1" + struct.pack("<i", len(header)) + header + payload)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", required=True)
    parser.add_argument("--assembly", required=True)
    parser.add_argument("--cases", type=int, default=3000)
    args = parser.parse_args()
    if args.cases < 1:
        parser.error("--cases must be positive")
    rng = random.Random(0xD5461)
    special = [0, 1 << 63, 0x3FF0000000000000, 0xBFF0000000000000,
               0x7FF0000000000000, 0xFFF0000000000000, 0x7FF8000000001234]
    rates = [1.0, 10.0, 44100.0, 1000000000.0]
    with tempfile.TemporaryDirectory(prefix="enf-reference-oracle-") as directory:
        requests, answers = [], []
        for case in range(args.cases):
            count = rng.randrange(0, 170)
            words = [rng.choice(special) if rng.random() < .25 else rng.getrandbits(64) for _ in range(count)]
            rate = rng.choice(rates)
            max_samples = rng.randrange(0, count + 5)
            corrupt = bool(words) and case % 7 == 0
            path = Path(directory, "%05d.enfcap" % case)
            make_file(path, words, rate, corrupt)
            requests.append("%s\t%d" % (path, max_samples))
            if max_samples < count or corrupt:
                answers.append("ERROR\tInvalidDataException")
            else:
                rate_bits = struct.unpack("<Q", struct.pack("<d", rate))[0]
                answers.append("OK\t%016X\t%s" % (rate_bits, ",".join("%016X" % w for w in words)))
        result = subprocess.run([args.dotnet, args.assembly, "--oracle"], input="\n".join(requests) + "\n",
                                text=True, capture_output=True, timeout=180)
        if result.returncode:
            print("ORACLE runner failed:", result.stderr)
            return 1
        got = result.stdout.splitlines()
        if len(got) != len(answers):
            print("ORACLE line count mismatch:", len(got), "vs", len(answers), result.stderr)
            return 1
        for i, (actual, expected) in enumerate(zip(got, answers)):
            if actual != expected:
                print("ORACLE mismatch at case", i, "\nexpected:", expected, "\nactual:  ", actual)
                return 1
    print("CAP-D54..D56 REFERENCE ORACLE PASS: %d/%d independent bit-exact cases." % (len(answers), len(answers)))
    print("Synthetic only: no WPF, device, header authentication or physical continuity claim.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
