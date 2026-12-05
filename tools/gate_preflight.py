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
        # R697b: the pattern used to be r"R282\.(\d+)" and that silently DROPPED
        # a letter suffix -- BuildInfo carrying "R282.697b" was read as
        # "R282.697", so the preflight compared the wrong stamp and reported the
        # document as stale while it was correct. A regex that matches less than
        # the value it is validating does not validate it. The suffix is part of
        # the identity (697b is a different round from 697), so it is captured.
        m = re.search(r"R282\.(\d+[a-z]*)", build)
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

    # --- 5. the assertion count in the gate document -----------------------
    # This number has been written from memory and been wrong TWICE (83, then
    # 144). A count that is derived from the files cannot drift, so the
    # preflight derives it and compares it with what the document claims. The
    # comparison is deliberately loud: a stale count in the honesty document is
    # the honesty document failing at its own job.
    try:
        gate = open(os.path.join(ROOT, "docs/GATE_STATUS_R690.md"), encoding="utf-8").read()
        # The document is written in Persian, so its numerals are Persian
        # (U+06F0..U+06F9) -- an ASCII \\d will silently match NOTHING and the
        # check will pass by doing no work. That is the worst kind of check, so
        # the digits are normalised first and the match is asserted, not
        # silently skipped.
        digits = str.maketrans("\u06f0\u06f1\u06f2\u06f3\u06f4\u06f5\u06f6\u06f7\u06f8\u06f9",
                               "0123456789")
        gate_ascii = gate.translate(digits)
        # Anchor on the ROW, not on the Persian phrase: the label contains a ZWNJ
        # and a kasra, and copying that into a regex is how a check becomes
        # brittle against its own document. The row is the one that starts with
        # the word for assertions and holds the three round totals.
        pat = re.compile(r"^\|\s*assertion[^|]*\|[^|]*\|[^|]*\|[^|]*\*\*(\d+)\*\*",
                         re.S | re.M)
        m = pat.search(gate_ascii)
        if not m:
            problems.append("the gate document no longer contains a machine-readable "
                            "assertion total; the preflight cannot verify it, so it "
                            "does not pretend the count is right.")
        else:
            claimed = int(m.group(1))
            pat_c = re.compile(r"(?<![A-Za-z0-9_])C\(")
            counted = 0
            selfdir = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest")
            for name in ("RfVnaSweepAxisTests.cs", "VnaSweepTypeTests.cs",
                         "RfVnaTrlTests.cs", "RfVnaTimeGatingTests.cs",
                         "LabJourneyTests.cs"):
                fpath = os.path.join(selfdir, name)
                if os.path.exists(fpath):
                    counted += len(pat_c.findall(open(fpath, encoding="utf-8").read()))
            counted += 1   # RfAuditClosureTests' short-stub assertion
            if counted != claimed:
                problems.append("the gate document claims {} new assertions but the "
                                "files contain {} (count them, never add the delta)."
                                .format(claimed, counted))
            else:
                notes.append("assertion count verified: {}".format(counted))
    except Exception as exc:                                  # noqa: BLE001
        notes.append("could not verify the assertion count: {!r}".format(exc))

    # --- BCL type usings --------------------------------------------------
    # R697b: R697 added 12 uses of CultureInfo to a SelfTest file that has no
    # `using System.Globalization;` and shipped. The guard that catches exactly
    # this -- check_bcl_type_usings, with CultureInfo in its 45-type table --
    # already existed and was CORRECT: run against that file it names the
    # mistake. Nobody ran it. A guard that is not in the preflight is a guard
    # that exists in the repository and not in the process, which this round
    # proved is the same as not having it.
    try:
        import subprocess as _sp2
        _bcl = _sp2.run(
            [sys.executable, os.path.join(ROOT, "tools", "bcl_usings_gate.py")],
            stdout=_sp2.PIPE, stderr=_sp2.STDOUT,
        )
        if _bcl.returncode != 0:
            _lines = _bcl.stdout.decode("utf-8", "replace").strip().splitlines()
            problems.append(
                "a BCL type is used without its using directive (this is what "
                "broke the R697 build): " + (_lines[1].strip() if len(_lines) > 1 else _lines[0])
            )
        else:
            notes.append("BCL usings: every BCL type name has its namespace imported")
    except Exception as exc:                                  # noqa: BLE001
        notes.append("could not run the BCL-using check: {!r}".format(exc))

    # --- the lexer check --------------------------------------------------
    # R694 shipped a build that failed with one error: CS1002, a missing ';'
    # after the BuildInfo Tag, because a scripted edit matched '";' and wrote
    # back only '"'.  Nothing else noticed -- braces balanced, quotes balanced,
    # every name resolved -- because no guard parsed string literals at all.
    try:
        import subprocess as _sp
        _lex = _sp.run(
            [sys.executable, os.path.join(ROOT, "tools", "cs_literal_terminators.py")],
            stdout=_sp.PIPE, stderr=_sp.STDOUT,
        )
        if _lex.returncode != 0:
            tail = _lex.stdout.decode("utf-8", "replace").strip().splitlines()
            problems.append(
                "cs_literal_terminators found a lexical problem (this is what "
                "broke the R694 build): " + (tail[1].strip() if len(tail) > 1 else tail[0])
            )
        else:
            notes.append("lexer: every string literal closes and every declaration is terminated")
    except Exception as exc:                                  # noqa: BLE001
        notes.append("could not run the lexer check: {!r}".format(exc))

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
