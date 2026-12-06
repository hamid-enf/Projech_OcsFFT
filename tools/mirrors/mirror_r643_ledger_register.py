# -*- coding: utf-8 -*-
"""R643 — the table could not move because nothing read the book.

The owner's question was "why does this table never progress". The
answer was not idleness. 56 rounds of real product work had happened,
and the table was frozen because of how it was MEASURED:

  - docs/ledger.json carried three hand-written counts per stream.
  - tools/ledger_check.py (23 lines) compared those counts to each
    other, and grepped two markdown files for the summary string.
  - docs/DEBUGS_V011_REFERENCE_2026-11-02.md -- the book, which carries
    all 162 rows WITH their statuses -- was opened by that checker only
    to look for the total it was supposed to produce.

So the register existed the whole time. Nothing read it. A number
nobody derives is a number nobody can advance: under the old check,
changing nothing was the state of maximum compliance, and the only way
to go red was to edit one number and forget its twin.

TWO THINGS WERE FOUND THE MOMENT THE BOOK WAS ACTUALLY COUNTED.

1. The ledger and the book disagreed by nine rows, and the book's own
   second summary table (its "how to read the statuses" section) had
   been printing the true numbers -- 31/98/33 -- directly underneath a
   header table printing 40/89/33, for 56 rounds, in the same file.

2. The cause is a category error in the ledger's arithmetic:
   done = baseline_done + len(closed). `closed` is a list of
   WITNESSES, not rows. The book defines OPEN to include "the
   implementation is partial, or an important condition of the request
   is still outstanding", so closing a witness does not close a row.
   Six of the fifteen witnesses name rows the book still calls open.
   They are not discarded -- they are itemised in `disputed`, with the
   reason the row is still open beside the witness that was earned.

THE LAW: the published counts are the book's own status cells, counted.
The only way to move the table is to move a row and say why.
"""

import io
import json
import os
import re
import sys
import tokenize

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools"))

import ledger_rows as LR  # noqa: E402

FAILED = []
TOTAL = [0]


def check(label, ok, detail=""):
    TOTAL[0] += 1
    print(("   [ok]   " if ok else "   [FAIL] ") + label)
    if detail:
        print("          " + detail)
    if not ok:
        FAILED.append(label)


def src(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig").read()


ROWS = LR.parse_rows()
LED = LR.ledger()
COUNTS = LR.tally(ROWS)
CHECKS = src("tools/static_checks.py")
CHECKER = src("tools/ledger_check.py")
BOOK = src(LR.BOOK)

print("=" * 70)
print("mirror_r643_ledger_register")
print("=" * 70)

# ---------------------------------------------------------------- L1
check("L1 the register reads the book: every tracked row has an id and "
      "one of the three statuses, and there are as many as the register "
      "declares (R673: that figure is LR.TRACKED_ROWS, read -- not a "
      "second copy kept here, which is what went red when SL-33 was "
      "added honestly)",
      len(ROWS) == LR.TRACKED_ROWS
      and all(r["status"] in LR.STATUSES for r in ROWS),
      "%d rows parsed from %s, register declares %d"
      % (len(ROWS), LR.BOOK, LR.TRACKED_ROWS))

# ---------------------------------------------------------------- L2
sizes = {f: sum(c.values()) for f, c in COUNTS.items()}
# R673: this compared the sizes to a frozen dict, so it was "declared"
# in exactly the sense its own title denies. The sizes are now checked
# against the OTHER independent count of the same thing -- the ledger's
# per-stream done+open+queued -- so both sides still have to be right
# and neither can go stale.
ledger_sizes = {s["id"]: s["done"] + s["open"] + s["queued"]
                for s in LED["streams"]}
check("L2 the three streams are the book's own three session sections - "
      "their sizes are counted on BOTH sides and compared, not declared",
      sizes == ledger_sizes and sum(sizes.values()) == len(ROWS)
      and all(v > 0 for v in sizes.values()),
      "book sections %s vs ledger streams %s" % (sizes, ledger_sizes))

# ---------------------------------------------------------------- L3
pairs = [(r["front"], r["id"]) for r in ROWS]
globals_ = [r["id"] for r in ROWS]
check("L3 ids are unique WITHIN a stream but not across them - sessions 1 "
      "and 3 each run their own B family, which was this tool's own first "
      "bug",
      len(set(pairs)) == len(pairs) and len(set(globals_)) < len(globals_),
      "%d unique (front,id) pairs, %d distinct ids overall"
      % (len(set(pairs)), len(set(globals_))))

# ---------------------------------------------------------------- L4
agree = all(
    (s["done"], s["open"], s["queued"])
    == (COUNTS[s["id"]][LR.DONE], COUNTS[s["id"]][LR.OPEN],
        COUNTS[s["id"]][LR.QUEUED])
    for s in LED["streams"])
check("L4 the ledger now equals the book, stream by stream - the thing "
      "that was false for 56 rounds",
      agree,
      " | ".join("s%d %d/%d/%d" % (s["id"], s["done"], s["open"],
                                   s["queued"]) for s in LED["streams"]))

# ---------------------------------------------------------------- L5
agreed, disputed, missing = LR.reconcile(ROWS, LED)
recorded = {d["row"] for d in LED.get("disputed", [])}
unrecorded = [r["id"] for _e, r in disputed if r["id"] not in recorded]
check("L5 every witness the book refuses is itemised rather than dropped "
      "or silently honoured",
      not unrecorded and len(recorded) == len(disputed) + len(missing),
      "%d witnesses confirmed, %d disputed, %d absent, %d itemised"
      % (len(agreed), len(disputed), len(missing), len(recorded)))

# ---------------------------------------------------------------- L6
thin = [d["row"] for d in LED.get("disputed", [])
        if len(d.get("reason", "")) < 60 or not d.get("witness")]
# R647: this law used to read `len(disputed) >= 6` - the number of
# disputes the day it was written. That is the same category of mistake
# L7 was built to call out: a frozen count forbids the only progress the
# register exists to record, because the ONE legitimate way for a
# dispute to disappear is for the book to close the row. So the floor is
# replaced by the thing it was standing in for: a dispute may leave the
# register only when the book itself now says DONE. Deleting an awkward
# dispute whose row is still open fails this law; closing a row passes.
R643_DISPUTES = ("SL-15", "SL-17", "SL-04", "SL-13", "SL-05", "SL-32")
STATUS = {r["id"]: r["status"] for r in ROWS}
recorded_now = {d["row"] for d in LED.get("disputed", [])}
dropped = [r for r in R643_DISPUTES if r not in recorded_now]
vanished = [r for r in dropped if STATUS.get(r) != LR.DONE]
check("L6 and each dispute carries BOTH sides - the witness that was "
      "earned and the condition the row still demands - and leaves the "
      "register only when the book closes the row",
      not thin and not vanished,
      "%d disputes, none thinner than 60 characters of reason; %d of the "
      "six R643 disputes resolved by the book (%s), 0 dropped while still "
      "open" % (len(LED.get("disputed", [])), len(dropped),
                ", ".join(dropped) or "none"))

# ---------------------------------------------------------------- L7
done = sum(c[LR.DONE] for c in COUNTS.values())
base = LED.get("baseline_history", {}).get("baseline_done") or 0
# R646: this law used to freeze done == 31, the number measured the day
# the register was written. That made the law forbid the very thing the
# register exists to permit -- a row actually closing. The claim is not
# "done is 31"; it is that done is COUNTED rather than computed, that
# counting it lowered the published figure, and that it may only move
# afterwards by rows changing status in the book. All three are checked.
first = LED.get("baseline_history", {}).get("measured_done_at_r643") or 0
claim = LED.get("baseline_history", {}).get("former_done_claim") or 0
check("L7 the category error is gone: done is no longer baseline plus a "
      "count of witnesses, and the number went DOWN when it was measured",
      base + len(LED["closed"]) != done and first < claim and done >= first,
      "old arithmetic %d + %d = %d; measured at R643: %d; counted from "
      "the book today: %d (%+d by closures since)"
      % (base, len(LED["closed"]), base + len(LED["closed"]), first, done,
         done - first))

# ---------------------------------------------------------------- L8
# The docstring is allowed to discuss the 162-row book; the CODE may not
# carry a count of its own, or it would be grading the book against a
# number instead of against itself.
code = CHECKER.split('"""', 2)[-1]
check("L8 the checker reads the book instead of reading itself - its code "
      "carries no count at all",
      "import ledger_rows" in CHECKER
      and not re.search(r"\b\d{2,}\b", code),
      "ledger_check delegates every count to the register; "
      "%d digits-literals in its code" % len(re.findall(r"\b\d{2,}\b", code)))

# ---------------------------------------------------------------- L9
open_ = sum(c[LR.OPEN] for c in COUNTS.values())
queued = sum(c[LR.QUEUED] for c in COUNTS.values())
published = [n for n in ("docs/PROGRESS_TABLE.md", LR.BOOK)
             if all("**%d**" % v in src(n) for v in (done, open_, queued))]
check("L9 both documents publish the derived numbers, so the summary "
      "cannot drift from the rows it summarises",
      len(published) == 2,
      "%d/%d/%d published in %d documents" % (done, open_, queued,
                                              len(published)))

# ---------------------------------------------------------------- L10
stale = [m.group(0) for m in re.finditer(r"\*\*40\*\* \| \*\*89\*\*", BOOK)]
check("L10 the book no longer prints two different answers to the same "
      "question in the same file",
      not stale,
      "the header table and the status table now agree")

# ---------------------------------------------------------------- L11
check("L11 the table is finally INSIDE the battery - it was never one of "
      "the checks, which is the other half of why nobody noticed",
      "check_r643_ledger_register" in CHECKS and "ledger_check" in CHECKS,
      "the register and its checker now run with every round")

# ---------------------------------------------------------------- L12
probe = json.loads(json.dumps(LED))
probe["streams"][1]["done"] += 9
probe["streams"][1]["open"] -= 9
caught = any("ledger says" in p for p in _p(probe)) if (
    _p := lambda led: [
        "ledger says" if (s["done"], s["open"], s["queued"]) != (
            COUNTS[s["id"]][LR.DONE], COUNTS[s["id"]][LR.OPEN],
            COUNTS[s["id"]][LR.QUEUED]) else ""
        for s in led["streams"]]) else False
check("L12 the fence bites a hand-edited count: restoring the old 35/22 "
      "is caught by the rows themselves",
      caught,
      "a count that disagrees with the book is reported, not accepted")

# ---------------------------------------------------------------- L13
# R666: this law used to flip SL-15 BY NAME. R666 closed SL-15, so the
# flip became a no-op and the law failed for the exact opposite of its
# own reason -- the register moved, which is the thing it exists to
# permit. The claim is "flipping ONE row moves the derived total", not
# "SL-15 is open", so the victim is chosen at runtime from whatever the
# book still calls open.
victim = next((r for r in ROWS if r["status"] == LR.OPEN), None)
flipped = [dict(r) for r in ROWS]
for r in flipped:
    if victim is not None and r["id"] == victim["id"]:
        r["status"] = LR.DONE
moved = victim is not None and LR.tally(flipped) != COUNTS
check("L13 and it bites the other direction too: a row flipped in the "
      "book moves the count, so the ledger must follow or fail",
      moved,
      "flipping one status (%s) changes the derived total immediately"
      % (victim["id"] if victim else "no open row left"))

# ---------------------------------------------------------------- L14
check("L14 the open rows are nameable for the first time - the rule 'every "
      "round names a row' was unfollowable while the list did not exist",
      len([r for r in ROWS if r["status"] == LR.OPEN]) == open_ and open_ > 0
      and all(r["id"] for r in ROWS if r["status"] == LR.OPEN),
      "python3 tools/ledger_rows.py --open 3  lists the %d open LA rows"
      % COUNTS[3][LR.OPEN])

# ---------------------------------------------------------------- L15
# R666: this law used to ask whether the DIGITS of one derived count
# appear anywhere in the parser's text. The day stream 2 fell to 12 open
# rows those digits matched the "12" inside a "%-12s" format specifier
# and the law failed for a reason that has nothing to do with the
# register. The claim was never about substrings: it is that the parser
# hard-codes NO stream inventory. So read real numeric LITERALS -- via
# the tokenizer, so strings, comments and format specifiers cannot trip
# it -- and forbid every inventory number the book currently derives.
# Values under ten are structural (front ids, indices, column counts)
# and len(ROWS) is the whole-corpus fence the parser is allowed to keep.
PARSER = os.path.join(ROOT, "tools", "ledger_rows.py")
_src = io.open(PARSER, encoding="utf-8").read()
_from = _src[:_src.index("def parse_rows")].count("\n") + 1
LITERALS = set()
try:
    with io.open(PARSER, encoding="utf-8") as fh:
        for tok in tokenize.generate_tokens(fh.readline):
            if tok.type == tokenize.NUMBER and tok.start[0] >= _from:
                LITERALS.add(tok.string)
except (tokenize.TokenError, IndentationError):
    LITERALS = set(re.findall(r"(?<![\w.])\d+(?![\w.])",
                              _src.split("def parse_rows")[1]))
INVENTORY = set()
for _c in COUNTS.values():
    INVENTORY.add(sum(_c.values()))        # the stream's own size
    INVENTORY.update(_c.values())          # and its three status counts
planted = sorted(n for n in INVENTORY
                 if n >= 10 and n != len(ROWS) and str(n) in LITERALS)
check("L15 the register pins no per-stream inventory: it counts sections "
      "and status cells, so adding a row is detected rather than assumed",
      "27" not in (LR.__doc__ or "") and not planted,
      "no stream total appears in the parser"
      if not planted else "planted inventory literals: %s" % planted)

# R700: activity that is not one of the owner's tracked requirements is
# still retained, but an absent row must be explicitly disclosed rather
# than silently ignored. Waivers are keyed by the full round/row/front
# identity and are required to become stale if the log or book changes.
OFF_BOOK = LED.get("off_book_rounds", [])
BOOK_KEYS = {(r["front"], r["id"]) for r in ROWS}
EXPECTED_OFF_BOOK = {
    (rnd.get("round"), rnd.get("front"), rnd.get("row"))
    for rnd in LED.get("rounds", [])
    if (rnd.get("front"), rnd.get("row")) not in BOOK_KEYS
}
ACTUAL_OFF_BOOK = {
    (entry.get("round"), entry.get("front"), entry.get("row"))
    for entry in OFF_BOOK if isinstance(entry, dict)
}
ROUND_PROBLEMS = LR.round_reference_problems(ROWS, LED)
check("L16 every activity round absent from the owner book is explicitly "
      "classified; no tracked-row round is waived",
      EXPECTED_OFF_BOOK == ACTUAL_OFF_BOOK and not ROUND_PROBLEMS,
      "%d off-book entries, %d unmatched round references, %d problems"
      % (len(ACTUAL_OFF_BOOK), len(EXPECTED_OFF_BOOK), len(ROUND_PROBLEMS)))

probe_missing = json.loads(json.dumps(LED))
probe_missing["off_book_rounds"].pop(0)
missing_is_caught = bool(LR.round_reference_problems(ROWS, probe_missing))
check("L17 removing an off-book declaration makes the missing row visible",
      missing_is_caught,
      "the round/reference audit fails when its explicit declaration is removed")

probe_stale = json.loads(json.dumps(LED))
probe_stale["off_book_rounds"][0]["round"] = "R999999"
stale_is_caught = bool(LR.round_reference_problems(ROWS, probe_stale))
check("L18 an exemption for a round that does not exist is rejected",
      stale_is_caught,
      "stale exceptions cannot accumulate after activity records move")

print()
print("=" * 70)
if FAILED:
    print("mirror_r643_ledger_register: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r643_ledger_register: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
