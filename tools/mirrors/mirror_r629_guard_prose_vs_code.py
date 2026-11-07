#!/usr/bin/env python3
# =====================================================================
# R629 - tools/mirror_integrity.py must read CODE, not PROSE.
#
# WHAT HAPPENED. mirror_integrity.py is the guard R594/R596 built to
# make sure no mirror contains a check that CANNOT FAIL. It is the
# guard that protects every other guard, because mirror-first is the
# project's entire evidence rule. R629 ran it and it went red:
#
#   mirror_r606_decode_transport.py:687  [or-1]
#       `X or 1` is always truthy, so the check cannot fail
#       "a lane can only be 0 or 1, so anything outside cannot be data"
#
# Nothing is wrong with mirror_r606. The words "0 or 1, " live inside a
# CLAIM STRING -- the human-readable sentence every check() carries --
# and the scanner was matching its regexes against raw line text,
# exempting only comments and whole-line docstrings.
#
# WHY THAT IS WORSE THAN A MISS. This guard's verdict is read as a gate.
# A gate that goes red over a SENTENCE trains everyone to wave the red
# away, and the day it goes red over a REAL fabricated pass -- the
# `if False` that hid FNV-1a(01 02 03) = 0xcbf29ce484222296 when the true
# digest is 0xd0aa6218672cf5ab -- it gets waved away too. A false alarm
# in a guard is not noise; it is a slow repeal.
#
# THE FIX, AND WHAT IT MUST NOT COST. Not a loosened rule, not an
# exemption list that would need a new entry every time someone writes
# the word "or" in English. Python's own tokenizer knows precisely which
# spans of a file are STRING and COMMENT, so code_only_lines() blanks
# those spans and the rules match what REMAINS. The danger in that fix
# is obvious and is the whole point of this mirror: a scanner that now
# ignores most of the file could just as easily ignore the violations.
#
# So every law below PLANTS a known violation and demands it is still
# caught, in the exact places the new blanking could have swallowed it:
# after a multi-line string, beside prose on the same line, inside an
# f-string's executable braces. The old false positive is planted too,
# and demanded ABSENT. A guard is only trustworthy if its silence and
# its noise are both tested.
# =====================================================================
import io
import os
import shutil
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
GUARD = os.path.join(ROOT, "tools", "mirror_integrity.py")

sys.path.insert(0, os.path.join(ROOT, "tools"))
import mirror_integrity as MI          # noqa: E402

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


def scan_text(text, name="planted.py"):
    """Run the real guard over one synthetic mirror; return its violations."""
    box = tempfile.mkdtemp(prefix="r629guard_")
    try:
        path = os.path.join(box, name)
        io.open(path, "w", encoding="utf-8", newline="\n").write(text)
        scanned, violations = MI.scan(box)
        assert scanned == 1, scanned
        return violations
    finally:
        shutil.rmtree(box, ignore_errors=True)


def rules_hit(violations):
    return sorted(set(v[2] for v in violations))


Q = chr(34)
TQ = Q * 3

print("=" * 70)
print("R629 - the integrity guard reads code, not prose")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the false positive that started it: prose is not code
# ---------------------------------------------------------------------
print("\n-- 1. the real mirror_r606 line, in isolation --")
r606 = (
    "def check(a, b, c):\n"
    "    return b\n"
    "\n"
    "CHART = " + Q + "(1.0 + SeamTickOvershoot) * ampY" + Q + "\n"
    "check(" + Q + "L65 it is drawn OUTSIDE the legal 0/1 range on purpose" + Q + ",\n"
    "      " + Q + "(1.0 + SeamTickOvershoot) * ampY" + Q + " in CHART,\n"
    "      " + Q + "a lane can only be 0 or 1, so anything outside cannot be data"
    + Q + ")\n"
)
v = scan_text(r606)
check("L1 a claim string saying 'a lane can only be 0 or 1' is NOT a "
      "fabricated pass",
      v == [],
      "violations reported: %r" % (rules_hit(v),))

# the guard would have flagged it before the fix -- prove the rule itself
# still matches that text when it is genuinely code, so L1 is the
# tokenizer at work and not a rule that quietly stopped existing.
hits = [name for name, pat, why in MI.RULES
        if pat.search("x = probe() or 1, ")]
check("L2 ... and that is the TOKENIZER's doing, not a deleted rule: the "
      "or-1 pattern still matches the same words as CODE",
      "or-1" in hits,
      "rules matching `probe() or 1,` as code: %r" % (hits,))

# ---------------------------------------------------------------------
# 2. every rule still catches a real, planted violation
# ---------------------------------------------------------------------
print("\n-- 2. each rule still bites on planted code --")
planted = [
    ("or-True", "ok = measured() or True\n"),
    ("or-1", "check(claim, measured() or 1, ev)\n"),
    ("and-True-tail", "check(claim, measured() and True, ev)\n"),
    ("comprehension-if-False",
     "ok = all(x > 0 for x in probes if False)\n"),
    ("empty-iterable-all", "ok = all(x > 0 for x in [])\n"),
    ("dead-ternary", "want = 448 if False else tail[3]\n"),
    ("assert-True", "assert True\n"),
]
for rule, line in planted:
    v = scan_text("probes = []\ntail = [1, 2, 3, 4]\n"
                  "claim = " + Q + "c" + Q + "\nev = " + Q + "e" + Q + "\n"
                  "def check(a, b, c):\n    return b\n"
                  "def measured():\n    return 1\n" + line)
    check("L3." + rule + " still caught after the tokenizer rewrite",
          rule in rules_hit(v),
          "reported: %r" % (rules_hit(v),))

# ---------------------------------------------------------------------
# 3. the blanking must not swallow what follows it
# ---------------------------------------------------------------------
print("\n-- 3. a violation AFTER a multi-line string is still found --")
doc = (
    "banner = " + TQ + "\n"
    "this mirror explains that a lane can only be 0 or 1,\n"
    "and that an older check used `or True` which could not fail.\n"
    + TQ + "\n"
    "ok = measured() or True\n"
)
planted_text = "def measured():\n    return 1\n" + doc
v = scan_text(planted_text)
# compute the expected line from the planted text itself rather than
# hard-coding it -- a hand-counted constant is exactly the kind of
# unfalsifiable witness this corpus exists to forbid.
want_line = planted_text.split("\n").index("ok = measured() or True") + 1
check("L4 prose inside a multi-line string is ignored, and the REAL "
      "`or True` three lines later is still caught",
      rules_hit(v) == ["or-True"],
      "reported: %r" % (rules_hit(v),))

line_no = [x[1] for x in v if x[2] == "or-True"]
check("L5 ... and it is reported at its OWN line number, so the blanking "
      "preserved the line grid",
      line_no == [want_line],
      "or-True reported at line(s) %r, the planted line is %d"
      % (line_no, want_line))

excerpt = [x[4] for x in v if x[2] == "or-True"]
check("L6 ... and the quoted excerpt is the REAL source text, not the "
      "blanked version the scanner matched on",
      excerpt == ["ok = measured() or True"],
      "excerpt: %r" % (excerpt,))

# ---------------------------------------------------------------------
# 4. prose and code on the SAME line
# ---------------------------------------------------------------------
print("\n-- 4. prose and a violation sharing one line --")
same = ("check(" + Q + "a lane can only be 0 or 1" + Q + ", probe() or True, "
        + Q + "ev" + Q + ")\n")
v = scan_text("def check(a, b, c):\n    return b\n"
              "def probe():\n    return 1\n" + same)
check("L7 one line carrying BOTH a prose 'or 1' and a real `or True` "
      "reports exactly the real one",
      rules_hit(v) == ["or-True"],
      "reported: %r" % (rules_hit(v),))

# ---------------------------------------------------------------------
# 5. a file that cannot be tokenized is reported, never silently skipped
# ---------------------------------------------------------------------
print("\n-- 5. an untokenizable mirror is reported, not waved through --")
broken = "def f(:\n    ok = measured() or True\n"
v = scan_text(broken)
check("L8 a mirror with a syntax error is REPORTED as untokenizable "
      "rather than quietly passing",
      "untokenizable" in rules_hit(v),
      "reported: %r" % (rules_hit(v),))
check("L9 ... and it still falls back to the line scan, so the planted "
      "`or True` inside it is caught anyway",
      "or-True" in rules_hit(v),
      "reported: %r" % (rules_hit(v),))

# ---------------------------------------------------------------------
# 6. an f-string hides prose but not its executable braces
# ---------------------------------------------------------------------
print("\n-- 6. f-strings --")
fstr = "n = 3\nmsg = f" + Q + "a lane can only be 0 or 1, saw {n}" + Q + "\n"
v = scan_text(fstr)
check("L10 prose inside an f-string is not a violation either",
      v == [],
      "reported: %r" % (rules_hit(v),))

# ---------------------------------------------------------------------
# 7. the live corpus is clean, and that is a MEASUREMENT
# ---------------------------------------------------------------------
print("\n-- 7. the real corpus --")
scanned, live = MI.scan()
check("L11 the whole mirror corpus is free of fabricated-pass constructs",
      live == [],
      "%d mirrors scanned, %d violations: %r"
      % (scanned, len(live), [(x[0], x[1], x[2]) for x in live[:5]]))
check("L12 ... across a corpus that is actually large (the guard did not "
      "go quiet by scanning nothing)",
      scanned >= 300,
      "%d mirrors scanned" % scanned)

# ---------------------------------------------------------------------
# 8. the fix is pinned in the guard's own source
# ---------------------------------------------------------------------
print("\n-- 8. the mechanism is pinned, not just the outcome --")
src = io.open(GUARD, encoding="utf-8-sig").read()
check("L13 the guard tokenizes rather than regexing raw text",
      "import tokenize" in src and "def code_only_lines(" in src,
      "")
check("L14 STRING and COMMENT are the spans it blanks",
      "tokenize.STRING" in src and "tokenize.COMMENT" in src,
      "")
check("L15 scan() takes a directory, so this mirror can plant files "
      "outside tools/mirrors/ and still exercise the real guard",
      "def scan(directory=None):" in src,
      "")
check("L16 an untokenizable file is recorded as a violation, never "
      "skipped",
      "untokenizable" in src,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r629_guard_prose_vs_code: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r629_guard_prose_vs_code: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
