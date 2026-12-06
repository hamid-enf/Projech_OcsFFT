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

WHAT IT DOES NOW. tools/ledger_rows.py parses every tracked row in the
book and this check fails unless:
  - the book still carries exactly ledger_rows.TRACKED_ROWS tracked rows,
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

R682d -- A CELL AND ITS OWN NOTE MAY NOT DISAGREE. R681 found MS-03
marked DONE while the first sentence of that same cell read "the row is
not closed", and refused to close MS-14 on top of the contradiction.
It was right to refuse, and the contradiction was real, but the CELL
was not the part that was wrong: R647 wrote that verdict, R667 closed
the row and appended its evidence to the same note without going back
to timestamp the opening sentence. Three more rows had drifted the same
way, unnoticed: MS-07, MS-11 and B05.

That is a defect this file could see and did not look for. Every check
above reads the STATUS cells; none of them read what the row SAYS about
itself. A reader does not read the status column -- they read the note,
and the note was telling four of them the opposite of the truth.

So: a DONE row may not carry a standing open-verdict. Three things make
an open-verdict phrase legitimate inside a closed row, and all three are
honesty rather than contradiction:

  - SUPERSESSION: a closure phrase appears LATER in the same note. This
    is the ordinary shape of the book -- a round reports what it could
    not finish, a later round finishes it and says so underneath. Order
    inside the cell is the chronology.
  - SCOPE DISCLOSURE: the idiom "what was not closed [and is not
    claimed either]", which names the part of the row the evidence does
    NOT cover. Eight rows rely on it. Banning it would punish exactly
    the honesty the book is for and teach rounds to close rows silently.
  - CROSS-REFERENCE: the thing left open is named as ANOTHER row
    (A-PC-07 says the frame-time question belongs to A-PC-04 and B16
    and stays open there). Pointing at someone else's open row is not a
    claim about your own.

What is left over after those three is the MS-03 shape, and it fails.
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


# ---- R682d: a DONE cell may not be contradicted by its own note -------
# Phrases that assert something is NOT closed. Written out rather than
# pattern-matched: a regex over Persian prose invents matches, and this
# check is allowed to miss a novel phrasing but never to invent one.
OPEN_VERDICT = (
    "\u0628\u0633\u062a\u0647 \u0646\u06cc\u0633\u062a",          # "is not closed"
    "\u0628\u0633\u062a\u0647 \u0646\u0634\u062f",                  # "was not closed"
    "\u0628\u0633\u062a\u0647 \u0646\u0634\u062f\u0647",            # "has not been closed"
    "\u0628\u0627\u0632 \u0645\u06cc\u200c\u0645\u0627\u0646\u062f",  # "stays open"
)
# Phrases that assert the row IS closed. A closure LATER in the note
# supersedes an earlier open-verdict -- that ordering is the chronology.
CLOSURE = (
    "\u0628\u0633\u062a\u0647 \u0634\u062f",                        # "was closed"
    "\u0628\u0633\u062a\u0647 \u0645\u06cc\u200c\u0634\u0648\u062f",  # "is closed"
)
# The honest scope-disclosure idiom. These INTRODUCE the phrase -- the
# test is what sits immediately before it, because "what was not closed:
# end-to-end capacity" scopes the admission to a named part, while a bare
# "it was not closed" is a verdict on the whole row.
DISCLOSURE_LEAD = (
    "\u0622\u0646\u0686\u0647 ",   # "what ..."
    "\u0686\u0631\u0627 ",          # "why ..."
)


def sentence_around(note, at):
    """The clause containing offset `at`, bounded by sentence enders.

    A clause is the unit a verdict is written in, so it is the unit the
    exemptions are judged in. Using it instead of a character window
    also keeps this file free of a width to drift.
    """
    enders = ".\u061b\u06d4\u003f\u061f\n"
    start = 0
    for ch in enders:
        cut = note.rfind(ch, 0, at)
        if cut + 1 > start:
            start = cut + 1
    stop = len(note)
    for ch in enders:
        cut = note.find(ch, at)
        if cut != -1 and cut < stop:
            stop = cut
    return note[start:stop]


def verdict_problems(rows):
    """R682d: find DONE rows whose own note still says they are not closed.

    Returns one message per offending row. The three exemptions are
    documented in the module docstring; each is checked against the LAST
    open-verdict in the note, because an earlier one that a later round
    answered is history, not a claim.
    """
    found = []
    ids = set(r.get("id") for r in rows if r.get("id"))
    for row in rows:
        if row.get("status") != ledger_rows.DONE:
            continue
        note = row.get("note") or ""
        hits = [note.rfind(p) for p in OPEN_VERDICT if p in note]
        if not hits:
            continue
        last = max(hits)
        # 1. superseded by a closure further down the same note?
        closes = [note.rfind(p) for p in CLOSURE if p in note]
        if closes and max(closes) > last:
            continue
        # 2. the honest "what was not closed" disclosure? The idiom has
        #    to INTRODUCE this phrase, so the test is what sits
        #    immediately before it -- the same idiom elsewhere in a long
        #    note must not launder a verdict at the end of it.
        # The trailing space is part of the idiom and is NOT stripped:
        # stripping it made "...the phrase \u00ab\u0622\u0646\u0686\u0647 ...\u00bb"
        # stop matching, which is how this law first read its own
        # round-note as a contradiction.
        if any(note[:last].endswith(d) for d in DISCLOSURE_LEAD):
            continue
        # 3. is the thing left open named as ANOTHER row? Read from the
        #    SENTENCE the phrase lives in, not a window of characters:
        #    a window has to pick a width, and a width is a number this
        #    file has no business holding. Matched against the ids the
        #    book itself declares, never a guessed pattern -- "looks
        #    like a row id" would exempt a row for naming a part number.
        clause = sentence_around(note, last)
        if any(other != row.get("id") and other in clause for other in ids):
            continue
        found.append(
            "%s is marked DONE but its own note still reads as not closed "
            "(no later closure, no scope disclosure, no other row named): "
            "%s" % (row.get("id"), clause.strip()))
    return found


def run():
    problems = list(ledger_rows.problems())
    rows = ledger_rows.parse_rows()
    problems.extend(verdict_problems(rows))   # R682d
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

    # R682d -- THE PER-STREAM ROWS ARE DERIVED TOO. The bold total under
    # the table has been checked against the book since R652; the rows
    # ABOVE it were not, and one of them had been wrong for long enough
    # that the table, the register and the book each gave a different
    # answer for the same stream. A total can be right while every line
    # that adds up to it is wrong, and the reader reads the lines.
    # No figure appears here: both sides are read, then compared.
    progress_text = ledger_rows._text(PUBLISHED[0])
    for stream in led.get("streams", []):
        sid = stream.get("id")
        book = counts.get(sid)
        if book is None:
            problems.append("ledger.json declares stream %r but the book has "
                            "no rows on that front" % (sid,))
            continue
        want = (book[ledger_rows.DONE], book[ledger_rows.OPEN],
                book[ledger_rows.QUEUED])
        row = re.search(r"^\|\s*%s\s*\|[^|]*\|\s*(?P<done>\d+)\s*"
                        r"\|\s*(?P<open>\d+)\s*\|\s*(?P<queued>\d+)\s*"
                        r"\|\s*(?P<total>\d+)\s*\|\s*$"
                        % re.escape(str(sid)),
                        progress_text, re.M)
        if row is None:
            problems.append("%s publishes no row for stream %s"
                            % (PUBLISHED[0], sid))
            continue
        shown = (int(row.group("done")), int(row.group("open")),
                 int(row.group("queued")))
        if shown != want or int(row.group("total")) != sum(want):
            problems.append(
                "%s publishes stream %s as %s/%s/%s over %s but the book's "
                "own cells say %s/%s/%s over %s"
                % ((PUBLISHED[0], sid) + shown + (row.group("total"),)
                   + want + (sum(want),)))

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
