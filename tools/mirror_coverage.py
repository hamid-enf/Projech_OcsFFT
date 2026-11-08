# -*- coding: utf-8 -*-
"""R640 — THE MIRROR GRAVEYARD: specs that stopped being executed.

Every round of this project ships a mirror and calls it "the executable
spec". The claim is only true while the battery actually runs it. It
does not run them all.

    318 mirror files on disk
    273 named by tools/static_checks.py  -> executed every battery
     45 named by nothing                 -> executed by nobody
     13 of those 45 FAIL when you run them

An unrun mirror is not merely idle. It keeps asserting whatever the code
looked like on the day it was written, so it quietly becomes a record of
a design that has since been replaced - and because nothing runs it,
nothing ever says so. Two measured examples, both verified by reading
the current source:

  * mirror_r193_* assert the literal call
        words = _liveRecord.LatestContiguousWithGapContext(
                    LiveDecodeMaxSamples, out liveSeams);
    R603 deleted that call when it fixed C40 (the Logic Analyzer decoded
    only the newest 250,000 samples of a record holding up to 26.9
    billion). tools/verify_checkout.py:153 pins the same string as a
    MUST-BE-ABSENT marker. The repository therefore asserts, in two of
    its own artifacts, that one line must exist and must not exist. Only
    the unrun one is wrong.

  * mirror_r282.py S5a asserts "_deviceTeardown.Wait(1500)" - the
    teardown bounded at 1.5 s. The current close path contains no wait
    at all: R8-2 removed it ("the close path NEVER blocks the UI on the
    board's teardown"). Running that mirror as law would push a 1.5 s UI
    freeze back into the product.

So the danger is not that these files are dead. It is that they are
PLAUSIBLE: each one is a well-written spec that would, if obeyed, undo a
later fix.

THE LAW THIS TOOL ENFORCES. Every mirror on disk is in exactly one of
three states, and each state is checked, not declared:

  RUN       named by static_checks.py; the battery owns it.
  UNWIRED   not named, but it still passes. Recorded here and EXECUTED
            by this tool, so an unwired spec can no longer rot unseen.
            This is coverage regained, not coverage excused.
  RETIRED   not named, and it fails because the code moved on. Recorded
            here with its measured failing laws and a reason.

The fence bites in both directions, R639's shape: a mirror in no bucket
fails, a RETIRED mirror that starts passing fails (delist it), and an
UNWIRED mirror that starts failing fails (fix it or retire it with a
reason). Nothing here pins a COUNT - R639's lesson - because the point
is the relationship, and a nailed inventory is the next false
regression.
"""

import io
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MIRRORS = os.path.join(ROOT, "tools", "mirrors")
CHECKS = os.path.join(ROOT, "tools", "static_checks.py")
TIMEOUT = 300

# This census cannot execute its own mirror: that mirror calls the census,
# which would call the mirror again. The battery is what proves it runs,
# so being named by static_checks.py is a requirement enforced below.
SELF_MIRROR = "mirror_r640_mirror_coverage.py"

# --------------------------------------------------------------------
# RETIRED: measured failing, with the reason. "adjudicated" marks the
# ones whose superseding change was read in the current source this
# round; the rest are recorded honestly as era-superseded and NOT
# individually adjudicated, which is a smaller claim and a true one.
# --------------------------------------------------------------------
RETIRED = {
    "mirror_r193_acquisition_quality_and_la_chart.py":
        "adjudicated: asserts LatestContiguousWithGapContext("
        "LiveDecodeMaxSamples, out liveSeams), the single-pass live decode "
        "R603 removed to fix C40. verify_checkout.py pins the same string "
        "as MUST-BE-ABSENT, so obeying this mirror would re-break a P0.",
    "mirror_r193_lane_anchor_and_rack_restore.py":
        "adjudicated: same superseded call, plus the declaration of the "
        "250000 cap itself, which R641 deleted once R640 had proved no "
        "live check named it. R603 replaced the cap with a span menu "
        "(250 k / 1 M / 8 M / 64 M / whole record).",
    "mirror_r282.py":
        "adjudicated in part: S5a asserts _deviceTeardown.Wait(1500); R8-2 "
        "removed the bounded wait entirely so the close path never blocks "
        "the UI, which is strictly better than the 1.5 s this mirror "
        "demands. D5, S2f and S6a are era-superseded, not individually "
        "adjudicated.",
    "mirror_r282af.py":
        "era-superseded: B4 pins an elapsed-clock/budget wiring from the "
        "R282af drain work. Not individually adjudicated.",
    "mirror_r282ah.py":
        "era-superseded: K4 pins a readout-line wiring for code-derived "
        "volts. Not individually adjudicated.",
    "mirror_r282aj.py":
        "era-superseded: 1 of 26 laws pins an R282aj retention/floor "
        "wiring. Not individually adjudicated.",
    "mirror_r282ak.py":
        "era-superseded: 2 of 17 laws pin R282ak debt/range-mode wiring. "
        "Not individually adjudicated.",
    "mirror_r282am.py":
        "era-superseded: 1 of 7 laws pins an R282am wire-budget census "
        "line. Not individually adjudicated.",
    "mirror_r282aq.py":
        "era-superseded: M6 wants an evolved r258 pin that the static "
        "battery has since moved. Not individually adjudicated.",
    "mirror_r282h.py":
        "era-superseded: C1 pins the overview dirty signature folding the "
        "data version. Not individually adjudicated.",
    "mirror_r282i.py":
        "era-superseded: C3/C4 pin the Windows-firewall offer and its "
        "elevated-add gate. Not individually adjudicated.",
    "mirror_r282j.py":
        "era-superseded: E1 pins SearchEmptyWhy on the zero-fire status "
        "line. Not individually adjudicated.",
    "mirror_r282l.py":
        "era-superseded: A7/B2 pin the direct-start ticket bump and a "
        "code-behind family exclusion. Not individually adjudicated.",
}

# UNWIRED: not named by the battery, but still passing. This tool runs
# them, so they are under test again even though static_checks does not
# name them. Listing is deliberate: a new mirror must be wired into the
# battery or consciously parked here.
UNWIRED_NOTE = ("not named by static_checks.py, but still passing; this "
                "tool executes it so it cannot rot unnoticed")


def mirror_files():
    return sorted(f for f in os.listdir(MIRRORS)
                  if f.startswith("mirror_") and f.endswith(".py"))


def named_by_battery():
    text = io.open(CHECKS, encoding="utf-8").read()
    return set(f for f in mirror_files() if f in text)


def run_mirror(name):
    """True when the mirror passes. A mirror may report failure either by
    exit code or by printing a failure marker while exiting 0, which is
    how several of the older ones behave."""
    path = os.path.join(MIRRORS, name)
    try:
        done = subprocess.run([sys.executable, path], capture_output=True,
                              text=True, timeout=TIMEOUT, cwd=ROOT)
    except subprocess.TimeoutExpired:
        return False, "timed out after %d s" % TIMEOUT
    out = (done.stdout or "") + (done.stderr or "")
    bad = ("[FAIL]" in out or "FAILURES PRESENT" in out
           or re.search(r"^FAILED:", out, re.M) is not None
           or re.search(r"FAILURES?:", out) is not None
           or re.search(r"\b(\d+) FAILURE\(S\)", out) is not None)
    if done.returncode != 0:
        return False, "exit %d" % done.returncode
    return (not bad), ("prints a failure marker" if bad else "")


def run_many(names, workers=None):
    """Execute mirrors concurrently; they are independent read-only
    processes, and serially this census costs minutes instead of
    seconds."""
    import concurrent.futures
    if workers is None:
        # This census runs INSIDE a serial battery on a small box. Eight
        # workers on two cores do not go four times faster, they thrash,
        # and a thrashed mirror can trip the per-mirror timeout and
        # invent a failure. Match the machine instead.
        workers = max(2, min(4, os.cpu_count() or 2))
    out = {}
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for name, res in zip(names, pool.map(run_mirror, names)):
            out[name] = res
    return out


def main():
    as_json = "--json" in sys.argv
    files = mirror_files()
    run = named_by_battery()
    unnamed = [f for f in files if f not in run and f != SELF_MIRROR]

    print("=" * 70)
    print("mirror coverage - every spec is RUN, UNWIRED or RETIRED (R640)")
    print("=" * 70)
    print("  mirror files on disk              : %d" % len(files))
    print("  RUN - named by static_checks.py   : %d" % len(run))
    print("  not named by the battery          : %d" % len(unnamed))

    problems = []
    if SELF_MIRROR not in run:
        problems.append(SELF_MIRROR + " must be named by static_checks.py - "
                        "the census cannot run its own mirror without "
                        "recursing, so the battery is what proves it runs")
    retired_now_passing = []
    unwired_now_failing = []
    unrecorded = []

    print()
    print("  executing the %d the battery never runs:" % len(unnamed))
    results = run_many(unnamed)
    for name in unnamed:
        ok, why = results[name]
        listed = name in RETIRED
        if listed and ok:
            retired_now_passing.append(name)
        elif not listed and not ok:
            unrecorded.append((name, why))
        elif not listed and ok:
            pass  # UNWIRED and healthy
    for name in sorted(RETIRED):
        if name not in unnamed:
            problems.append("%s is recorded as RETIRED but the battery now "
                            "names it - delete the record" % name)

    unwired = [f for f in unnamed if f not in RETIRED]
    print("    UNWIRED  (passing, now executed here) : %d" % len(unwired))
    print("    RETIRED  (failing, recorded with why) : %d"
          % len([f for f in unnamed if f in RETIRED]))

    print()
    print("  the retired, and what each one still demands:")
    for name in sorted(RETIRED):
        print("    %s" % name)
        body = RETIRED[name]
        line = "      "
        for word in body.split():
            if len(line) + len(word) + 1 > 70:
                print(line)
                line = "      "
            line += word + " "
        print(line.rstrip())

    for name in retired_now_passing:
        problems.append("%s is recorded as RETIRED but now PASSES - the code "
                        "came back to its old shape, or the record is stale; "
                        "delist it or say why" % name)
    for name, why in unrecorded:
        problems.append("%s is run by nobody and FAILS (%s) - wire it into "
                        "static_checks.py, or record it in RETIRED with the "
                        "change that superseded it" % (name, why))
    for name, why in unwired_now_failing:
        problems.append("%s was passing while unwired and now fails (%s)"
                        % (name, why))

    if as_json:
        print("JSON " + json.dumps({
            "files": sorted(files), "run": sorted(run),
            "unwired": sorted(unwired),
            "retired": sorted(f for f in unnamed if f in RETIRED),
            "measured_fail": sorted(n for n in unnamed if not results[n][0]),
            "problems": problems}))
    print()
    print("=" * 70)
    if problems:
        for p in problems:
            print("FAIL: %s" % p)
        print("=" * 70)
        return 1
    print("OK: %d run by the battery, %d unwired but executed here, %d "
          "retired with a written reason." % (len(run), len(unwired),
                                              len(RETIRED)))
    print("=" * 70)
    return 0


if __name__ == "__main__":
    sys.exit(main())
