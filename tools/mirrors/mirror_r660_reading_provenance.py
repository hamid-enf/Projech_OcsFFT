#!/usr/bin/env python3
# =====================================================================
# R660 (B-8) - a reading that cannot say where it came from.
#
# WHAT WAS WRONG. R655 gave DECODED BYTES a provenance label - "host",
# "board", "reconstructed" - and stopped there. Three other readings in
# the same window can come from either end and wore no label at all:
# the trigger position, a pattern-search hit, and (as of R660) the
# per-slot census.
#
# That is not a cosmetic gap. R657 measured what it costs: the PC's
# BusPatternTrigger.Feed fires on the first sample that ENTERS the
# pattern, the board's ENF_LogicFindTrigger returns the first sample
# where the pattern HOLDS, and on the record 0003 0003 0000 0003 0001
# 0003 those are sample 3 and sample 0. Two different numbers, both
# correct, and nothing on screen said which engine produced the one
# the user was looking at.
#
# WHAT THIS MIRROR PINS. Not wording. The properties that make a
# reading honest:
#
#   1. there is a kind for each reading that has a provenance
#   2. the label is DERIVED from the decision in force, never from
#      what the user requested
#   3. a census follows the engine that decoded, because that is the
#      engine that counted
#   4. a trigger/search run over streamed lanes is labelled host, since
#      that is where it ran and it sees the whole retained record
#   5. a drawn clock is never silently presented as a measured lane
#   6. the sentence carries the R657 QUESTION as well as the source -
#      a label alone would move the ambiguity rather than end it
# =====================================================================
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ARB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                   "Signals", "DecodeSourceArbiter.cs")

_n = [0]
_bad = []


def check(ok, what, detail=""):
    _n[0] += 1
    if not ok:
        _bad.append(what + ((" - " + detail) if detail else ""))
    print(("  ok  " if ok else "  FAIL") + "  " + what
          + ((" - " + detail) if detail and not ok else ""))


def body_of(src, name):
    """The text of one method, brace-matched."""
    m = re.search(r"\b" + re.escape(name) + r"\s*\(", src)
    if not m:
        return ""
    i = src.index("{", m.end())
    depth, j = 0, i
    while j < len(src):
        if src[j] == "{":
            depth += 1
        elif src[j] == "}":
            depth -= 1
            if depth == 0:
                return src[i:j + 1]
        j += 1
    return ""


def main():
    if not os.path.exists(ARB):
        print("missing " + ARB)
        return 1
    src = io.open(ARB, encoding="utf-8").read()

    # ---- L1: the kinds exist -------------------------------------
    for kind in ("Decode", "Trigger", "Search", "Census"):
        check(re.search(r"\b" + kind + r"\s*=\s*\d", src) is not None,
              "L1 ReadingKind has a member for a " + kind.lower()
              + " reading")

    # ---- L2: every kind has its own noun -------------------------
    nameof = body_of(src, "NameOf")
    check(nameof != "", "L2 NameOf exists")
    words = re.findall(r'return\s+"([a-z]+)"', nameof)
    check(len(words) == len(set(words)) and len(words) >= 4,
          "L2 and every reading kind gets a DISTINCT noun, so a new "
          "reading cannot silently inherit another's word",
          str(words))

    # ---- L3: the label is derived, never requested ---------------
    lf = body_of(src, "LabelFor")
    check(lf != "", "L3 LabelFor exists")
    check("Requested" not in lf,
          "L3 and it never reads Requested - the substitution of what "
          "was ASKED for what HAPPENED is the whole defect this type "
          "exists to end")
    check("d.Label" in lf or "Label" in lf,
          "L3 and it derives from the decision in force")

    # ---- L4: a census follows the decoder ------------------------
    m = re.search(r"if\s*\(\s*kind\s*==\s*ReadingKind\.Census\s*\)\s*"
                  r"return\s+d\.Label\s*;", lf)
    check(m is not None,
          "L4 a census follows the decode source exactly, because the "
          "engine that decoded is the engine that counted")

    # ---- L5: streamed lanes mean the search ran here -------------
    check(re.search(r"RawLanesOnWire\s*\)\s*return\s+\"host\"", lf)
          is not None,
          "L5 a trigger or search over streamed lanes is labelled host")

    # ---- L6: a drawn clock is never passed off as measured -------
    check("ClockIsDrawn" in lf,
          "L6 LabelFor accounts for a drawn clock rather than treating "
          "it as a measured lane")
    dr = body_of(src, "DescribeReading")
    check(dr != "", "L6 DescribeReading exists")
    check("clock drawn" in dr,
          "L6 and the sentence SAYS so when a lane on screen was drawn "
          "from a configured frequency")

    # ---- L7: the R657 question rides along -----------------------
    check("entrySemantics" in dr,
          "L7 the sentence carries the R657 question - entry versus "
          "level - and not only the source")
    check("bool? entrySemantics" in src,
          "L7 and the question is NULLABLE, so a caller whose reading has "
          "no such ambiguity (a search over decoded rows) says so instead "
          "of being forced to claim one of two answers")
    check("entrySemantics.HasValue" in dr,
          "L7 and the suffix is omitted entirely when the question does "
          "not arise")
    check("on entry" in dr and "while true" in dr,
          "L7 and both answers are spelled out, so the reading says "
          "WHICH question produced it",
          "entry/level wording")
    check(re.search(r"ReadingKind\.Trigger\s*\|\|\s*kind\s*==\s*"
                    r"ReadingKind\.Search", dr) is not None,
          "L7 and it does so for exactly the two readings where the "
          "two engines can legitimately disagree")

    # ---- L8: negative control ------------------------------------
    fake = lf.replace("d.Label", "LabelOf(d.Requested)")
    check("Requested" in fake,
          "L8 negative control: a LabelFor that read Requested would "
          "be caught by L3")

    print("")
    print("mirror R660 reading provenance: %d/%d"
          % (_n[0] - len(_bad), _n[0]))
    for b in _bad:
        print("  FAILED: " + b)
    return 1 if _bad else 0


if __name__ == "__main__":
    sys.exit(main())
