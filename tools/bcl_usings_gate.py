#!/usr/bin/env python3
"""bcl_usings_gate.py -- the preflight's doorway to check_bcl_type_usings.

R697 shipped a build that failed with twelve errors, all the same one:

    NextGenAnalogEngineTests.cs(1146,54): error CS0103:
    The name 'CultureInfo' does not exist in the current context

The file used CultureInfo fourteen times and never imported
System.Globalization. The guard that catches this exactly -- check_bcl_type_usings
in tools/static_checks.py, with CultureInfo in its 45-type table -- had existed
for hundreds of rounds and was CORRECT. Pointed at that file, it names the
mistake in one line. It was simply not part of anything anybody ran before a
build.

That is the whole lesson of this round, and it is worth stating where the code
can carry it: a guard that is not in the preflight is a guard that exists in the
repository and not in the process. The two are not the same, and this round is
the receipt.

This wrapper exists for two reasons:
  1. static_checks.py imports slowly and pulls a large module; the preflight
     should pay that cost in a child process it can kill, not in its own;
  2. the preflight needs a stable exit code and a first line naming the problem,
     not a 48-second import with a traceback in the middle.

Exit 0 clean, 1 problems found, 2 could not run.

A guard that scans zero files must FAIL, not pass -- the same rule the R693
mirrors learned. If the tree walk returns nothing, this exits 1 and says so.
"""
import os
import sys

ROOT = os.environ.get("GATE_ROOT") or os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def main():
    sys.path.insert(0, ROOT)
    try:
        import tools.static_checks as checks
    except Exception as exc:                                   # noqa: BLE001
        print("bcl_usings_gate: could not import static_checks: {!r}".format(exc))
        return 2

    fn = getattr(checks, "check_bcl_type_usings", None)
    if fn is None:
        print("bcl_usings_gate: check_bcl_type_usings is GONE from static_checks.")
        print("  A check that was renamed or deleted must not read as 'clean'.")
        return 2

    # Prove the scan actually walked the tree before trusting a clean result.
    try:
        walked = 0
        for _ in checks.iter_files("OcsFFT_Solution", {".cs"}):
            walked += 1
    except Exception:                                          # noqa: BLE001
        walked = 0
    if walked == 0:
        print("bcl_usings_gate: the file walk found no .cs files under OcsFFT_Solution.")
        print("  A guard that scans nothing must fail, not pass.")
        return 1

    try:
        problems = fn()
    except Exception as exc:                                   # noqa: BLE001
        print("bcl_usings_gate: the check raised: {!r}".format(exc))
        return 2

    if problems:
        print("bcl_usings_gate: {} BCL type(s) used without their namespace".format(len(problems)))
        for p in problems:
            print("  " + p)
        return 1

    print("bcl_usings_gate: {} file(s) checked, every BCL type name has its using".format(walked))
    return 0


if __name__ == "__main__":
    sys.exit(main())
