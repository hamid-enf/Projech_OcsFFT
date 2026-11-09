# -*- coding: utf-8 -*-
"""Fail if the 162-row table does not match the book it claims to summarise.

WHAT THIS USED TO DO, AND WHY THE TABLE NEVER MOVED. The old version was
23 lines and asserted three things: that the three stream counts in
docs/ledger.json add to 162, that baseline_done + len(closed) equals
done, and that two markdown files contain the summary numbers as
literal strings. Every one of those reads the ledger against itself.
The file that actually holds all 162 statuses --
docs/DEBUGS_V011_REFERENCE_2026-11-02.md -- was opened only to grep it
for the total it was supposed to produce.

A check like that can only ever be satisfied, never advanced: doing
nothing is the state of maximum compliance, and the only way to make it
red is to edit one number and forget the other. It printed
"problems: none" for 56 rounds while the ledger and the book drifted
nine rows apart and while the ledger's own definition of done counted a
WITNESS as a ROW.

WHAT IT DOES NOW. tools/ledger_rows.py parses the book's 162 rows and
this check fails unless:
  - the book still carries exactly 162 tracked rows,
  - row ids are unique within their stream,
  - every stream's done/open/queued equals the book's own status cells,
  - every row the ledger calls closed is either confirmed by the book or
    itemised in `disputed` with a reason,
  - the two documents that publish the table show the derived numbers.

So the only way to move the table is to move a row in the book.

R652 -- THE VINTAGE IS DERIVED TOO. The owner asked why this table was
not updated. The COUNTS were: they moved 31/98/33 to 40/89/33 across
R643..R651, re-derived from the book on every run. What had not moved
was the LABEL. The PROGRESS_TABLE heading still read "pas az R603" --
forty-nine rounds stale -- and docs/ledger.json still called itself
R282.643, nine rounds stale. A table that misreports its own vintage
misleads the reader about how fresh it is EVEN WHEN EVERY NUMBER UNDER
IT IS RIGHT, which is the same defect as a check pinned to code that
has since moved: the number is true and the frame around it lies.

So the vintage is now derived from the newest round recorded in
`rounds` and must be published in both places -- ledger.json's own
`commit` stamp and the heading above the counts. Drift either way is a
failure here, including the forward direction: recording a new round
without publishing it is caught too.
"""

import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import ledger_rows  # noqa: E402

ROOT = ledger_rows.ROOT
# The book's path comes from the register, so this file carries no
# literal of its own -- not a count, not even a filename to drift from.
PUBLISHED = (os.path.join("docs", "PROGRESS_TABLE.md"), ledger_rows.BOOK)


def run():
    problems = list(ledger_rows.problems())
    rows = ledger_rows.parse_rows()
    counts = ledger_rows.tally(rows)
    done = sum(c[ledger_rows.DONE] for c in counts.values())
    open_ = sum(c[ledger_rows.OPEN] for c in counts.values())
    queued = sum(c[ledger_rows.QUEUED] for c in counts.values())

    # R652: the vintage is derived too -- see the module docstring.
    # No literal here: the round comes out of `rounds`.
    led = ledger_rows.ledger()
    rounds = [r.get("round", "") for r in led.get("rounds", [])]
    numbers = [int(re.sub(r"\D", "", r)) for r in rounds if re.search(r"\d", r)]
    if not numbers:
        problems.append("ledger.json records no round, so the table has no "
                        "vintage to publish")
    else:
        latest = max(numbers)
        stamp = "R282.%d" % latest
        if led.get("commit") != stamp:
            problems.append("ledger.json calls itself %r but its newest round "
                            "is R%d (expected %r) -- the register must not "
                            "misreport its own vintage"
                            % (led.get("commit"), latest, stamp))
        caption = "پس از R%d" % latest
        progress = ledger_rows._text(PUBLISHED[0])
        if caption not in progress:
            stale = re.search(r"پس از R(\d+)", progress)
            problems.append("%s publishes the vintage %s but the newest round "
                            "in ledger.json is R%d -- update the heading with "
                            "the counts"
                            % (PUBLISHED[0],
                               ("R" + stale.group(1)) if stale else "(none)",
                               latest))

    for name in PUBLISHED:
        text = ledger_rows._text(name)
        for value, label in ((done, "done"), (open_, "open"),
                             (queued, "queued")):
            if "**%d**" % value not in text:
                problems.append("%s does not publish the derived %s count "
                                "%d" % (name, label, value))
    print("ledger:", done, open_, queued, "| rows:", len(rows),
          "| witnesses:", len(ledger_rows.ledger().get("closed", [])),
          "| disputed:", len(ledger_rows.ledger().get("disputed", [])))
    print("problems:", problems if problems else "none")
    return problems


if __name__ == "__main__":
    sys.exit(1 if run() else 0)
