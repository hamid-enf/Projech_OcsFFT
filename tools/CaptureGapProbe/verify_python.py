#!/usr/bin/env python3
"""Verify the actual C#-generated v1 fixtures with the Python SDK (stdlib only)."""

from pathlib import Path
import json
import struct
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "sdk" / "python"))
import enf  # noqa: E402
from enf.reader import _fnv1a64_hex  # noqa: E402


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def checked(path, gaps, total, truncated, interrupted, samples):
    cap = enf.read_capture(path)
    uni = enf.read_unified(path)
    require(cap.samples == samples, path.name + ": samples differ")
    require(cap.gaps == gaps and cap.gaps_total_missing == total
            and cap.gaps_truncated is truncated and cap.interrupted is interrupted,
            path.name + ": v1 metadata differs")
    require(uni.v1_gaps == gaps and uni.v1_gaps_total_missing == total
            and uni.v1_gaps_truncated is truncated and uni.interrupted is interrupted,
            path.name + ": unified v1 metadata differs")
    require(uni.source_params == cap.source_params, path.name + ": raw metadata differs")


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python verify_python.py <probe-output-directory>")
    root = Path(sys.argv[1])
    samples = [i / 16.0 for i in range(16)]
    checked(root / "typed.enfcap", ((0, 2), (6, 3), (16, 1)), 6, False, True, samples)
    checked(root / "empty-truncated.enfcap", (), 5, True, False, samples)
    checked(root / "recorder-checkpoint.enfcap", ((6, 3),), 3, False, True, samples)
    checked(root / "recorder-closed.enfcap", ((6, 3),), 3, False, False, samples)
    checked(root / "recorder-capped.enfcap", ((4, 1),) * 256, 260, True, False, samples[:4])
    checked(root / "recorder-overflow.enfcap", ((1, 2 ** 63 - 2),), 2 ** 63 - 2,
            False, True, samples[:1])

    invalid = root / "orphan-invalid.enfcap"
    raw = invalid.read_bytes()
    size = struct.unpack_from("<i", raw, 7)[0]
    header = json.loads(raw[11:11 + size])
    require(_fnv1a64_hex(raw[11 + size:]) == header["payload_checksum"].upper(),
            "orphan fixture must have a valid payload checksum")
    for reader in (enf.read_capture, enf.read_unified):
        try:
            reader(invalid)
        except enf.EnfFormatError:
            pass
        else:
            raise AssertionError(reader.__name__ + " accepted an orphan loss total")
    print("Python SDK gap probe: 7/7 C# fixtures passed (both v1 APIs).")
    print("A valid payload checksum does not cover the header or prove uninterrupted acquisition.")


if __name__ == "__main__":
    main()
