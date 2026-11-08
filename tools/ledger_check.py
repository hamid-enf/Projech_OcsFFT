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
"""

import os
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
