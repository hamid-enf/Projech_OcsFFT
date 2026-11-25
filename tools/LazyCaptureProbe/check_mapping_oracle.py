#!/usr/bin/env python3
"""Independently check synthetic retained-file seam mapping (not WPF/hardware)."""
from pathlib import Path
import argparse
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help="dotnet host executable")
    parser.add_argument("--assembly", type=Path, help="prebuilt compatible runner DLL; otherwise use dotnet run")
    args = parser.parse_args()
    if args.assembly:
        cmd = [args.dotnet, str(args.assembly.resolve()), "--emit-maps"]
    else:
        cmd = [args.dotnet, "run", "--project", str(ROOT / "tools/LazyCaptureProbe"), "-c", "Debug", "--", "--emit-maps"]
    result = subprocess.run(cmd, cwd=ROOT, text=True, capture_output=True)
    if result.returncode:
        print(result.stdout, result.stderr, file=sys.stderr)
        return result.returncode
    lines = result.stdout.splitlines()
    if not lines or lines[0] != "D26-MAP-V1":
        raise ValueError("unexpected mapper stream header")
    comparisons = 0
    for ordinal, line in enumerate(lines[1:]):
        case, count, start, length, gap_text, actual_text = line.split("|")
        case, count, start, length = map(int, (case, count, start, length))
        if case != ordinal or not (0 <= start <= count and 0 <= length <= count - start):
            raise ValueError("invalid fixture at case %d" % case)
        gaps = [] if not gap_text else [tuple(map(int, pair.split(":"))) for pair in gap_text.split(",")]
        if any(index < 0 or index > count or missing <= 0 for index, missing in gaps):
            raise ValueError("invalid source gap at case %d" % case)
        if any(gaps[i][0] > gaps[i + 1][0] for i in range(len(gaps) - 1)):
            raise ValueError("unordered source gaps at case %d" % case)
        expected = sorted({index - start for index, _ in gaps if start < index < start + length})
        actual = [] if not actual_text else [int(item) for item in actual_text.split(",")]
        if actual != expected:
            raise AssertionError("case %d: expected %r, got %r; %s" % (case, expected, actual, line))
        comparisons += 1
    if comparisons != 2000:
        raise AssertionError("expected 2000 cases, got %d" % comparisons)
    print("D26 independent mapping oracle: %d/%d synthetic cases passed." % (comparisons, comparisons))
    print("It checks retained indices only, not physical continuity or real rendering.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
