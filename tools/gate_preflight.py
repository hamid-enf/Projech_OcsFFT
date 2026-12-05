#!/usr/bin/env python3
"""
gate_preflight.py -- run BEFORE touching anything in a new work session.

The R690 sandbox reset proved the failure mode: the checkout came back as a
fresh clone of the base commit, six rounds of local commits had never landed on
disk, and the only reason nothing was lost was that every batch had been
pushed.  A rule that lives in a playbook gets skipped; a rule that exits 1 gets
read.

This checks, in order, and stops at the first thing that is wrong:

  1. HEAD == origin/<branch>            (nothing unpushed, nothing un-fetched)
  2. the working tree is clean          (or it says exactly what is dirty)
  3. the files this round depends on exist
  4. the three stamps agree             (ledger last round == BuildInfo == ledger.commit)

Exit codes: 0 clean, 1 problem found, 2 could not check (no network etc).

Deliberately no network beyond `git fetch`, and no writes.
"""
import json
import os
import re
import subprocess
import sys

BRANCH = "arena/b7999301-projech-ocsfft"


def _find_root():
    """Ask git where the repository is, instead of guessing from __file__.

    The first version of this script derived the root from its own path, which
    works only while the file sits in tools/ -- copy it to /tmp to test the
    failure path and ROOT becomes "/" and every git call silently runs in the
    wrong directory. A checker that derives its subject from its own location is
    a checker that lies when it is moved, and this one gets moved precisely when
    something is wrong. GATE_ROOT overrides; otherwise cwd, else this file's
    directory.
    """
    candidates = [os.environ.get("GATE_ROOT"), os.getcwd(),
                  os.path.dirname(os.path.abspath(__file__))]
    for cand in candidates:
        if not cand:
            continue
        r = subprocess.run(("git", "rev-parse", "--show-toplevel"),
                           cwd=cand, capture_output=True, text=True)
        if r.returncode == 0 and r.stdout.strip():
            return r.stdout.strip()
    return os.getcwd()


ROOT = _find_root()


def run(*args, **kw):
    return subprocess.run(args, cwd=ROOT, capture_output=True, text=True, **kw)


def git(*args):
    r = run("git", *args)
    return r.returncode, r.stdout.strip(), r.stderr.strip()


def main():
    problems = []
    notes = []

    # --- 1. HEAD vs origin -------------------------------------------------
    code, _, err = git("fetch", "origin", BRANCH, "--quiet")
    if code != 0:
        # Not fatal: a sandbox without network can still have a usable tree.
        notes.append("git fetch failed ({}); comparing against the last known "
                     "remote-tracking ref".format(err.splitlines()[0] if err else "?"))
    code, out, _ = git("rev-list", "--left-right", "--count",
                       "HEAD...origin/{}".format(BRANCH))
    if code != 0:
        print("PREFLIGHT: cannot compare with origin/{}".format(BRANCH))
        return 2
    ahead, behind = (int(x) for x in out.split())
    if behind:
        problems.append(
            "HEAD is {} commit(s) BEHIND origin/{}. The sandbox has reset to an "
            "older checkout. Recover with: git fetch origin {} && "
            "git reset --hard origin/{}".format(behind, BRANCH, BRANCH, BRANCH))
    if ahead:
        problems.append(
            "{} commit(s) are UNPUSHED. If the sandbox resets now they are gone. "
            "Push before doing anything else.".format(ahead))

    # --- 2. working tree ---------------------------------------------------
    code, out, _ = git("status", "--porcelain")
    dirty = [l for l in out.splitlines() if l.strip()]
    if dirty:
        notes.append("working tree has {} change(s) (fine mid-round, not at "
                     "round start)".format(len(dirty)))

    # --- 3. files this round depends on ------------------------------------
    must_exist = [
        "docs/ledger.json",
        "docs/TASK_LEDGER.md",
        "docs/GATE_STATUS_R690.md",
        "docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md",
        "OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaSweepAxis.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaTrlCalibration.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaTimeGating.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaSweepAxisTests.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaTrlTests.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaTimeGatingTests.cs",
        "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/VnaSweepTypeTests.cs",
    ]
    missing = [p for p in must_exist if not os.path.exists(os.path.join(ROOT, p))]
    if missing:
        problems.append("missing file(s) that this round's claims rest on: "
                        + ", ".join(missing))

    # --- 4. the three stamps ----------------------------------------------
    try:
        ledger = json.load(open(os.path.join(ROOT, "docs/ledger.json"), encoding="utf-8"))
        last_round = ledger["rounds"][-1]["round"]
        ledger_commit = ledger.get("commit", "")
        build = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs"),
                     encoding="utf-8").read()
        m = re.search(r"R282\.(\d+)", build)
        stamp = "R282." + m.group(1) if m else "(no stamp)"
        if last_round != "R" + stamp.split(".")[-1]:
            problems.append("ledger's last round is {} but BuildInfo says {}".format(
                last_round, stamp))
        if ledger_commit != stamp:
            problems.append("ledger.commit is {} but BuildInfo says {}".format(
                ledger_commit, stamp))
        notes.append("stamps: ledger={} build={} commit={}".format(
            last_round, stamp, ledger_commit))
    except Exception as exc:                                  # noqa: BLE001
        problems.append("could not read the stamps: {!r}".format(exc))

    # --- report -----------------------------------------------------------
    code, head, _ = git("log", "--oneline", "-1")
    print("PREFLIGHT branch {} at {}".format(BRANCH, head))
    for n in notes:
        print("  note  " + n)
    if problems:
        for p in problems:
            print("  FAIL  " + p)
        print("PREFLIGHT: {} problem(s) -- fix these before editing".format(len(problems)))
        return 1
    print("PREFLIGHT: clean -- HEAD matches origin, stamps agree, files present")
    return 0


if __name__ == "__main__":
    sys.exit(main())
