#!/usr/bin/env python3
"""Independent direct-scan oracle for synthetic file-trigger seams and zones."""
from pathlib import Path
import argparse
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def numbers(text):
    return [] if not text else [int(value) for value in text.split(",")]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help="dotnet host executable")
    parser.add_argument("--assembly", type=Path, help="prebuilt compatible runner DLL; otherwise use dotnet run")
    args = parser.parse_args()
    if args.assembly:
        command = [args.dotnet, str(args.assembly.resolve()), "--emit-oracle"]
    else:
        command = [args.dotnet, "run", "--project", str(ROOT / "tools/FileTriggerProbe"), "-c", "Debug", "--", "--emit-oracle"]
    result = subprocess.run(command, cwd=ROOT, text=True, capture_output=True)
    if result.returncode:
        print(result.stdout, result.stderr, file=sys.stderr)
        return result.returncode
    lines = result.stdout.splitlines()
    if not lines or lines[0] != "D31-TRIGGER-ORACLE-V1":
        raise ValueError("unexpected trigger oracle stream")
    cases = 0
    edge_comparisons = 0
    zone_comparisons = 0
    for expected_id, line in enumerate(lines[1:]):
        (case, bits, start, length, gap_text, seam_text, mark_text, first,
         point, start_half, end_half, actual_zone, actual_lo, actual_hi) = line.split("|")
        case, start, length, first, point, start_half, end_half, actual_zone, actual_lo, actual_hi = map(
            int, (case, start, length, first, point, start_half, end_half, actual_zone, actual_lo, actual_hi))
        if case != expected_id or any(c not in "01" for c in bits):
            raise ValueError("invalid fixture identity or samples: " + line)
        gaps, seams, marks = numbers(gap_text), numbers(seam_text), numbers(mark_text)
        if not (0 <= start <= len(bits) and 0 <= length <= len(bits) - start):
            raise ValueError("invalid fixture window: " + line)
        if gaps != sorted(gaps) or any(index < 0 or index > len(bits) for index in gaps):
            raise ValueError("invalid fixture ledger: " + line)
        expected_seams = sorted({index - start for index in gaps if start < index < start + length})
        if seams != expected_seams:
            raise AssertionError("case %d seam map: %r != %r" % (case, seams, expected_seams))
        view = bits[start:start + length]
        expected_marks = [i for i in range(1, length)
                          if i not in expected_seams and view[i - 1] == "0" and view[i] == "1"]
        expected_first = expected_marks[0] if expected_marks else -1
        if marks != expected_marks or first != expected_first:
            raise AssertionError("case %d: marks=%r first=%d; expected %r first=%d" %
                                 (case, marks, first, expected_marks, expected_first))
        edge_comparisons += length
        if length:
            if not (0 <= point < length and start_half < end_half):
                raise ValueError("invalid zone fixture: " + line)
            lo = max([0] + [i for i in expected_seams if i <= point])
            hi = min([length] + [i for i in expected_seams if i > point]) - 1
            # All generated offsets are half-sample multiples, so compare
            # exact integers rather than reproducing the C# floating logic.
            allowed = not ((lo > 0 and 2 * point + start_half < 2 * lo)
                           or (hi < length - 1 and 2 * point + end_half > 2 * hi))
            if (actual_lo, actual_hi, actual_zone) != (lo, hi, int(allowed)):
                raise AssertionError("case %d zone: got %r, expected %r" %
                                     (case, (actual_lo, actual_hi, actual_zone), (lo, hi, int(allowed))))
            zone_comparisons += 1
        elif (point, actual_zone, actual_lo, actual_hi) != (-1, -1, -1, -1):
            raise AssertionError("case %d: empty window produced a zone" % case)
        cases += 1
    if cases != 5000:
        raise AssertionError("expected 5000 synthetic cases, got %d" % cases)
    print("Independent file-trigger oracle: %d/%d cases passed; %d retained samples, %d zones." %
          (cases, cases, edge_comparisons, zone_comparisons))
    print("Only declared seams and retained-sample indices are checked; no physical continuity is established.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
