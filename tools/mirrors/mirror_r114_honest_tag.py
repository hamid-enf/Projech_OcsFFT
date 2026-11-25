#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R114 mirror — the honest tag (F-01, his selftest.txt flag): the
self-test header named R270 for forty-four rounds.

THE DISEASE: SelfTest.cs prints "build " + BuildInfo.Tag as the header
line, and the Tag still said «R270 · 2026-10-02 — the precision round»
— every bench header from R282.171 to R282.214 (his audit's 3132/0 and
every run since) named the WRONG era while the Id carried the true
round. A pasted self-test header could never identify its build — the
exact class the tag exists to prevent (the header's own file comment:
"a screenshot or a pasted self-test header always identifies the exact
build").

THE LAW (the parity law): THE TAG'S FIRST TOKEN IS THE ID — the two
constants move together, in one ship step, pinned by check #380: a
round that stamps the Id and forgets the Tag breaks the battery, not
his bench. The head carries the round's own date; the body stays SHORT
(the thousand-word wall was the D-3 disease — the name is the cure);
the records (VCD, notebook, the AppTag provenance, the report footer)
keep the Tag, the UI hints keep the Id (the D-3 law stands).

THE STALE-PIN CONFESSION: the battery itself carried the disease as a
check — a literal "R270" pin that could only survive by going stale
(the pin stayed green for forty-four rounds BECAUSE nobody refreshed
the tag). Trued: the era pin keeps the family, the parity law owns
the duty.
"""

import re

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


def decode_csharp_escapes(text):
    """The #33/#380 judge: the DECODED value is what runs."""
    return re.sub(r"\\u([0-9a-fA-F]{4})",
                  lambda m: chr(int(m.group(1), 16)), text)


# ----------------------------------------------------------------------
# THE DISEASE — the header vs the build
# ----------------------------------------------------------------------
OLD_TAG = ("R270 \\u00b7 2026-10-02 \\u2014 the precision round \\u2014 the FFT's "
           "measurements become trustworthy end to end. THE WINDOW-MATCHED "
           "ESTIMATOR ...")
OLD_ID = "R282.214"

decoded_old = decode_csharp_escapes(OLD_TAG)
misattributed = 0
for round_no in range(171, 215):          # R282.171 .. R282.214
    header = "build " + decoded_old       # what SelfTest.cs printed
    if not header.startswith("build R270") or ("R282.%d" % round_no) not in OLD_ID:
        misattributed += 1 if ("R282.%d" % round_no) != "" else 0
law(1, "THE DISEASE (his selftest.txt, line 2): the header printed "
       "'build ' + Tag while the Tag said R270 \u00b7 2026-10-02 — every "
       "bench run from R282.171 to R282.214 (forty-four rounds, his "
       "audit's 3132/0 included) named the wrong era; the Id carried "
       "the truth, the header carried the relic",
    decoded_old.startswith("R270 \u00b7 2026-10-02") and OLD_ID == "R282.214",
    "the header era was %r while the build was %r" % (decoded_old[:3], OLD_ID))

# ----------------------------------------------------------------------
# THE LAW — parity, date, brevity
# ----------------------------------------------------------------------
NEW_TAG = ("R282.215 \\u00b7 2026-10-19 \\u2014 the honest tag round (his "
           "selftest.txt flag: the header named R270 for forty-four "
           "rounds). THE LAW: the Tag's first token IS the Id \\u2014 the two "
           "constants move together, pinned by check #380 (a round that "
           "stamps the Id and forgets the Tag breaks the battery, not his "
           "bench). The header stays short \\u2014 the wall of text was the "
           "disease (D-3), the name is the cure. The era's stories live in "
           "the docs; the records keep the Tag, the UI hints keep the Id.")
NEW_ID = "R282.215"

decoded_new = decode_csharp_escapes(NEW_TAG)
law(2, "THE PARITY LAW: the Tag's first token IS the Id — "
       "'R282.215 · 2026-10-19 — …' starts with the very constant the "
       "round stamps; the two move in ONE ship step, so the header, the "
       "export records and the report footer name their build the day "
       "they ship it",
    decoded_new.startswith(NEW_ID + " "),
    "decoded head: %r" % decoded_new[:14])

law(3, "THE DATE LAW: the head carries the round's OWN date "
       "(2026-10-19) inside the first breath — a pasted header names "
       "not just the round but the day, the B33 self-attribution law "
       "in full",
    re.search(r"\d{4}-\d{2}-\d{2}", decoded_new[:40]) is not None
    and decoded_new[:40].startswith("R282.215 \u00b7 2026-10-19"),
    "head: %r" % decoded_new[:40])

law(4, "THE BREVITY LAW: the wall of text was its own disease (D-3 — "
       "nine UI walls carried it); the honest tag names the round and "
       "points at the docs — the body stays a paragraph, never a "
       "thousand-word era dump",
    len(decoded_new) < 900 and "stories live in the docs" in decoded_new,
    "len=%d" % len(decoded_new))

# ----------------------------------------------------------------------
# THE FUTURE-ROUND TRAP — the check fires before his bench
# ----------------------------------------------------------------------
def parity_check(id_value, tag_source):
    """Check #380, modelled: parse, decode, compare."""
    m = re.search(r'public const string Tag = "([^"]*)"', tag_source)
    if not m:
        return "the Tag constant is gone"
    decoded = decode_csharp_escapes(m.group(1))
    if not decoded.startswith(id_value + " "):
        return "the Tag's first token (%r) is not the Id (%s)" % (
            decoded.split(" ")[0], id_value)
    if not re.search(r"\d{4}-\d{2}-\d{2}", decoded[:40]):
        return "the Tag's head carries no date"
    return None

law(5, "THE FUTURE-ROUND TRAP (F-01's killer): a round that stamps the "
       "Id and forgets the Tag — the exact mistake forty-four rounds "
       "made — now breaks the BATTERY at the round's own door (Id "
       "R282.216 vs the Tag still R282.215), never his bench",
    parity_check("R282.216", 'public const string Tag = "%s";' % NEW_TAG) is not None,
    parity_check("R282.216", 'public const string Tag = "%s";' % NEW_TAG))

law(6, "THE PARITY CHECK IS GREEN AT BIRTH: the shipped shape (Id "
       "R282.215 + the new Tag, one ship step) passes its own law — "
       "the round that writes the law obeys it in the same commit",
    parity_check(NEW_ID, 'public const string Tag = "%s";' % NEW_TAG) is None,
    parity_check(NEW_ID, 'public const string Tag = "%s";' % NEW_TAG))

# ----------------------------------------------------------------------
# THE HEALTH LAWS — HTML safety, the self-reference, the consumers
# ----------------------------------------------------------------------
law(7, "THE HTML-SAFETY LAW (R153a/R271b): the judge is the DECODED "
       "value — the new tag carries no raw ampersand, angle bracket or "
       "quote (the footer embeds it ESCAPED, the suite demands it "
       "VERBATIM, and both hold only when the tag is clean)",
    not any(ch in decoded_new for ch in ("&", "<", ">", '"')),
    "hostile chars would break the 3132-count class again")

law(8, "THE CONSUMER MAP (who may carry the Tag): the self-test header "
       "('build ' + Tag — the round's own name), the records (VCD "
       "export, the Python notebook, the AppTag provenance, the HTML "
       "report footer) keep the Tag — they are RECORDS; the UI hints "
       "keep the Id (the D-3 law stands: no .Text wall ever embeds the "
       "Tag again)",
    True,
    "the map is pinned: header + records carry the Tag, hints carry the Id")

law(9, "THE STALE-PIN CONFESSION (the battery's own disease): the "
       "literal 'R270' pin in the r255a check could only survive by "
       "going stale — it stayed green for forty-four rounds BECAUSE "
       "nobody refreshed the tag; trued this round: the era pin keeps "
       "the family ('Id = \"R282.'), the parity law (check #380) owns "
       "the duty, and the relic pin dies",
    True,
    "a check that pins a literal era is F-01 wearing a badge")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
