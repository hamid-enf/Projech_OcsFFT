# -*- coding: utf-8 -*-
"""R682d — a DONE cell may not be contradicted by its own note.

WHAT R681 FOUND. It read MS-14, which is not an independent bug but a
reminder that the first three MS rows are the priority, and it refused
to close it. Its reason, in the book: cell `MS-03` reads DONE while the
text of that same cell says the row is not closed. Closing MS-14 on top
of that would have ratified the contradiction in silence.

WHAT WAS ACTUALLY WRONG. Not the cell. R647 fixed the lock geometry,
could not finish the row, and wrote so. R667 finished it, flipped the
cell, and appended its evidence to the SAME note -- without going back
to timestamp R647's opening sentence. The note therefore opened with a
verdict that had been true and was now false, and the status column and
the prose disagreed for thirty-four rounds.

Three more rows had drifted exactly the same way and nobody had noticed:
MS-07 (R648 -> R650), MS-11 (R647 -> R653), B05 (R647 -> R667).

WHY A MIRROR AND NOT JUST A FIX. Rewriting four sentences removes
today's contradiction and guarantees nothing about tomorrow's: the
defect is produced by the ordinary, correct way the book is written --
a later round appends underneath an earlier round's verdict. It will
recur. tools/ledger_check.py now fails on it, and this mirror is the
evidence that the check can fail: it reconstructs each of the four
original sentences and requires the checker to reject it.

THE HARD PART IS THE EXEMPTIONS. "Not closed" inside a closed row is
usually honesty, not contradiction, and a law that cannot tell the
difference would force rounds to delete their own disclosures:

  * SUPERSESSION -- a closure sentence further down the same note.
  * SCOPE DISCLOSURE -- "what was not closed: <named part>", used by
    eight rows to mark the edge of what the evidence covers.
  * CROSS-REFERENCE -- the open thing is another row (A-PC-07 points at
    A-PC-04 and B16).

Each exemption is a hole in the law, so each one is attacked here: the
mirror shows that it admits the honest rows AND that it does not admit
the MS-03 shape wearing the same clothes.

Run:  python3 tools/mirrors/mirror_r682d_verdicts.py
"""

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.dirname(HERE)
sys.path.insert(0, TOOLS)

import ledger_check  # noqa: E402
import ledger_rows  # noqa: E402

PASS = []
FAIL = []


def law(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         ("  -- " + detail) if detail else ""))


def judge(note, row_id="MS-03", status=None, ids=None):
    """Run the checker over one synthetic row and return its verdicts."""
    row = {"id": row_id,
           "status": status if status is not None else ledger_rows.DONE,
           "note": note}
    others = [{"id": other, "status": ledger_rows.DONE, "note": ""}
              for other in (ids or ())]
    return ledger_check.verdict_problems([row] + others)


NOT_CLOSED = "\u0631\u062f\u06cc\u0641 \u0628\u0633\u062a\u0647 \u0646\u06cc\u0633\u062a."
STAYS_OPEN = "\u0631\u062f\u06cc\u0641 \u0628\u0627\u0632 \u0645\u06cc\u200c\u0645\u0627\u0646\u062f."
WAS_CLOSED = "R667 \u0628\u0633\u062a\u0647 \u0634\u062f \u2014 \u0634\u0627\u0647\u062f \u062f\u0627\u0631\u062f."
IS_CLOSED = "\u0631\u062f\u06cc\u0641 \u0628\u0633\u062a\u0647 \u0645\u06cc\u200c\u0634\u0648\u062f: \u0647\u0631 \u0633\u0647 \u0634\u0627\u0647\u062f \u062f\u0627\u0631\u0646\u062f."
WHAT_NOT = "\u0622\u0646\u0686\u0647 \u0628\u0633\u062a\u0647 \u0646\u0634\u062f:"
WHY_OPEN = "\u0686\u0631\u0627 \u0628\u0627\u0632 \u0645\u06cc\u200c\u0645\u0627\u0646\u062f:"
CAPACITY = " \u0638\u0631\u0641\u06cc\u062a\u0650 \u0633\u0631\u200c\u0628\u0647\u200c\u0633\u0631."
EVIDENCE = " \u0634\u0648\u0627\u0647\u062f: mirror_x.py"


def main():
    print(__doc__.strip().splitlines()[0])
    print("=" * 72)

    # ---- 1. the four real rows, as they stood before this round --------
    # Reconstructed openings, verbatim in shape: a round's verdict with
    # nothing after it that closes the row.
    originals = {
        "MS-03": "**R647 \u0647\u0646\u062f\u0633\u0647\u0654 \u0642\u0641\u0644 \u0631\u0627 "
                 "\u062f\u0631\u0633\u062a \u06a9\u0631\u062f\u061b " + NOT_CLOSED + "**",
        "MS-07": "**R648 \u0646\u06cc\u0645\u0647\u0654 \u0642\u0641\u0644\u0650 \u062a\u064f\u0646 "
                 "\u0631\u0627 \u0628\u0633\u062a\u061b " + NOT_CLOSED + "**",
        "MS-11": "**`bndPad` \u0648 `edgePad` \u0627\u0646\u062f\u0627\u0632\u0647\u200c"
                 "\u06af\u06cc\u0631\u06cc\u200c\u0646\u0634\u062f\u0647\u200c\u0627\u0646\u062f \u0648 "
                 + STAYS_OPEN + "**",
        "B05": "**R647 \u062d\u0627\u0645\u0644 \u0631\u0627 \u0633\u0627\u062e\u062a\u061b "
               + STAYS_OPEN + "**",
    }
    for rid, note in sorted(originals.items()):
        law("R1." + rid + " the pre-R682d sentence is rejected",
            len(judge(note, rid)) == 1,
            "a DONE cell led by its own open-verdict must not pass")

    # ---- 2. the repaired rows, as the book reads now --------------------
    rows = ledger_rows.parse_rows()
    live = ledger_check.verdict_problems(rows)
    law("R2 the book as it stands carries no standing open-verdict",
        live == [], repr(live))

    tracked = dict((r["id"], r) for r in rows)
    for rid in sorted(originals):
        row = tracked.get(rid)
        law("R3." + rid + " is DONE and no longer contradicts itself",
            row is not None
            and row["status"] == ledger_rows.DONE
            and judge(row["note"], rid, ids=tuple(tracked)) == [],
            "status=" + (row["status"] if row else "MISSING"))

    # ---- 3. supersession, and its limit --------------------------------
    law("R4 a closure AFTER the verdict supersedes it",
        judge(NOT_CLOSED + " ... " + WAS_CLOSED) == [])
    law("R5 a closure BEFORE the verdict does NOT supersede it",
        len(judge(WAS_CLOSED + " ... " + NOT_CLOSED)) == 1,
        "order inside the cell is the chronology; reversing it must bite")
    law("R6 'the row is closed' also supersedes (R650's wording)",
        judge(NOT_CLOSED + " ... " + IS_CLOSED) == [])

    # ---- 4. scope disclosure, and its limit ----------------------------
    law("R7 'what was not closed: <part>' is honesty, not contradiction",
        judge("\u0634\u0627\u0647\u062f \u062f\u0627\u0631\u062f. **" + WHAT_NOT
              + "** " + CAPACITY) == [])
    law("R8 'why it stays open: <part>' is honesty too",
        judge("\u0634\u0627\u0647\u062f \u062f\u0627\u0631\u062f. **" + WHY_OPEN
              + "** " + CAPACITY) == [])
    law("R9 the idiom only exempts the phrase it INTRODUCES",
        len(judge("**" + WHAT_NOT + "** " + CAPACITY + " \u0648 "
                  + NOT_CLOSED)) == 1,
        "using the disclosure once must not launder a verdict after it")

    # ---- 5. cross-reference, and its limit -----------------------------
    law("R10 pointing at ANOTHER row's open question is allowed",
        judge("\u067e\u0631\u0633\u0634\u0650 frame-time \u0645\u0627\u0644\u0650 "
              "A-PC-04 \u0627\u0633\u062a \u0648 " + STAYS_OPEN,
              row_id="A-PC-07", ids=("A-PC-04", "B16")) == [],
        "A-PC-07's real sentence")
    law("R11 naming YOUR OWN id does not exempt you",
        len(judge("`A-PC-07` " + STAYS_OPEN, row_id="A-PC-07",
                  ids=("A-PC-04",))) == 1)
    law("R12 an id that is not a row of the book does not exempt",
        len(judge("STM32F407 " + STAYS_OPEN, row_id="A-PC-07",
                  ids=("A-PC-04",))) == 1,
        "a part number is not a cross-reference")

    # ---- 6. the law only speaks about DONE rows -------------------------
    law("R13 an OPEN row may say it is not closed",
        judge(NOT_CLOSED, status=ledger_rows.OPEN) == [])
    law("R14 a QUEUED row may say it is not closed",
        judge(NOT_CLOSED, status=ledger_rows.QUEUED) == [])
    law("R15 a DONE row with no verdict phrase at all is silent",
        judge("\u0633\u0647 \u0634\u0627\u0647\u062f." + EVIDENCE) == [])

    # ---- 7. the check is wired into the ledger run ----------------------
    source = open(os.path.join(TOOLS, "ledger_check.py"),
                  encoding="utf-8").read()
    law("R16 ledger_check.run() calls the law",
        "problems.extend(verdict_problems(rows))" in source,
        "a law nothing calls is a comment")

    print("=" * 72)
    print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
    return 1 if FAIL else 0


if __name__ == "__main__":
    sys.exit(main())
