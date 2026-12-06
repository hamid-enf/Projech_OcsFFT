# -*- coding: utf-8 -*-
"""The register behind the 163-row table.

The owner's book is docs/DEBUGS_V011_REFERENCE_2026-11-02.md: three
session sections, one table row per tracked item, each with an id, a
type, and a status cell. That book has always been the register. What
was missing was anything that READ it -- docs/ledger.json carried three
hand-maintained counts per stream, and tools/ledger_check.py compared
those counts against themselves and against a summary string in the
docs. The one file that contains all tracked statuses was opened only to
grep it for the total it was supposed to produce.

So the table could not move. A number nobody derives is a number nobody
can advance: the state of maximum compliance with the old check is to
change nothing at all.

This module derives the counts instead. It also reconciles the ledger's
`closed` list against the book, which is where the two artifacts were
found to disagree by nine rows.

Usage:
    python3 tools/ledger_rows.py            # summary + reconciliation
    python3 tools/ledger_rows.py --open     # name every open row
    python3 tools/ledger_rows.py --open 3   # ... in one stream
    python3 tools/ledger_rows.py --json     # machine-readable dump
"""

import io
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BOOK = os.path.join("docs", "DEBUGS_V011_REFERENCE_2026-11-02.md")
LEDGER = os.path.join("docs", "ledger.json")

DONE, OPEN, QUEUED = "انجام\u200cشده", "باز", "در صف"
STATUSES = (DONE, OPEN, QUEUED)

# The three session headings, in book order, and the stream each one is.
SESSION_RE = re.compile(r"^## سشن ([۱۲۳])")
ID_RE = re.compile(r">\s*([A-Za-z][A-Za-z0-9]{0,3}(?:-[A-Za-z0-9]{1,3}){0,2})\s*<")
RULE_RE = re.compile(r"^[\s:|-]+$")


def _text(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig").read()


def parse_rows():
    """Every tracked row in the book, in book order.

    A row is a table line inside a session section whose first cell
    carries an id and whose third cell is one of the three statuses.
    Nothing is hardcoded: the ids, the fronts and the counts all come
    out of the document.
    """
    lines = _text(BOOK).splitlines()
    marks = [(i, m.group(1)) for i, l in enumerate(lines)
             for m in [SESSION_RE.match(l)] if m]
    if len(marks) != 3:
        raise SystemExit("the book must have exactly 3 session headings, "
                         "found %d" % len(marks))
    bounds = [m[0] for m in marks] + [len(lines)]
    digits = {"۱": 1, "۲": 2, "۳": 3}
    rows = []
    for k in range(3):
        front = digits[marks[k][1]]
        for n in range(bounds[k], bounds[k + 1]):
            line = lines[n]
            if not line.startswith("|"):
                continue
            cells = [c.strip() for c in line.strip("|").split("|")]
            if len(cells) < 3 or RULE_RE.match(cells[0]):
                continue
            status = cells[2].strip("*").strip()
            if status not in STATUSES:
                continue
            m = ID_RE.search(cells[0])
            ident = m.group(1) if m else cells[0]
            rows.append({"id": ident, "front": front, "line": n + 1,
                         "type": cells[1], "status": status,
                         "note": cells[3] if len(cells) > 3 else ""})
    return rows


def ledger():
    return json.loads(_text(LEDGER))


def tally(rows):
    out = {}
    for r in rows:
        f = out.setdefault(r["front"], {DONE: 0, OPEN: 0, QUEUED: 0})
        f[r["status"]] += 1
    return out


def reconcile(rows, led):
    """Which rows does ledger.json call closed that the book does not?

    The book's own vocabulary (its 'how to read the statuses' table)
    defines OPEN as including 'the implementation is partial, or an
    important condition of the request is still outstanding'. So closing
    a WITNESS is not the same as closing a ROW, and `closed` is a list of
    witnesses. Where the two disagree the book wins: it is the owner's
    document and it states, per row, what is still missing.
    """
    # Ids are unique only WITHIN a front -- streams 1 and 3 each run their
    # own B-numbered family, and B10..B14 exist in both. Keying on the id
    # alone made this function answer about whichever row the book listed
    # first, so closing stream 3's B13 was reported against stream 1's
    # B13 and looked like a dispute. Every closed entry carries `front`,
    # and the rounds loop below has always keyed on the pair; this is the
    # other half of that same repair.
    by_key = {(r["front"], r["id"]): r for r in rows}
    by_id = {}
    for r in rows:
        by_id.setdefault(r["id"], r)
    disputed, missing, agreed = [], [], []
    for entry in led.get("closed", []):
        rid = entry["row"]
        row = by_key.get((entry.get("front"), rid))
        if row is None and entry.get("front") is None:
            row = by_id.get(rid)
        if row is None:
            missing.append(entry)
        elif row["status"] == DONE:
            agreed.append(entry)
        else:
            disputed.append((entry, row))
    return agreed, disputed, missing


# R673: the tracked-row floor lives HERE and nowhere else.
#
# It used to be written twice -- once in this function and once inside
# mirror_r643_ledger_register's L1/L2 -- so the round that legitimately
# ADDED a row (SL-33, the build break) turned the battery red in a
# mirror that was not wrong about anything except its own copy of a
# number. Same family as R671, where two mirrors pinned another row's
# STATUS and punished the round that closed it honestly: a law may pin
# an invariant, never a snapshot someone else is allowed to move.
# Bumping this is a deliberate act and should appear in a round's diff.
TRACKED_ROWS = 163


def problems():
    """Every way the ledger and the book can disagree. Empty == aligned."""
    out = []
    rows = parse_rows()
    led = ledger()
    if len(rows) != TRACKED_ROWS:
        out.append("the book must carry %d tracked rows, parsed %d"
                   % (TRACKED_ROWS, len(rows)))
    # Ids are unique WITHIN a front, not globally: sessions 1 and 3 each
    # run their own B-numbered family. Keying globally was this tool's
    # own first bug.
    seen = {}
    for r in rows:
        key = (r["front"], r["id"])
        if key in seen:
            out.append("duplicate row id %s in stream %d at lines %d and %d"
                       % (r["id"], r["front"], seen[key], r["line"]))
        seen[key] = r["line"]
    counts = tally(rows)
    for stream in led["streams"]:
        f = stream["id"]
        got = counts.get(f)
        if got is None:
            out.append("stream %d has no rows in the book" % f)
            continue
        want = (stream["done"], stream["open"], stream["queued"])
        have = (got[DONE], got[OPEN], got[QUEUED])
        if want != have:
            out.append("stream %d (%s): ledger says %d/%d/%d, the book's "
                       "rows say %d/%d/%d"
                       % ((f, stream["name"]) + want + have))
    agreed, disputed, missing = reconcile(rows, led)
    for entry, row in disputed:
        if row["id"] not in [d["row"] for d in led.get("disputed", [])]:
            out.append("ledger calls %s closed (witness: %s) but the book "
                       "line %d still says %s, and it is not recorded as "
                       "disputed" % (row["id"], entry.get("witness", "-"),
                                     row["line"], row["status"]))
    for entry in missing:
        if entry["row"] not in [d["row"] for d in led.get("disputed", [])]:
            out.append("ledger calls %s closed but the book has no such row"
                       % entry["row"])

    out.extend(round_reference_problems(rows, led))
    return out


def round_reference_problems(rows, led):
    """Reconcile round references with the owner book.

    The round log can also record scoped work that is not one of the
    owner's tracked requirements. Such entries remain visible, but they
    must be explicitly listed in ``off_book_rounds`` with the same
    round/row/front identity and a reason; absence from the book is never
    silently waived. Stale waivers and mismatched identities are errors.
    """
    out = []
    index = {(r["front"], r["id"]): r for r in rows}
    rounds = led.get("rounds", [])
    rounds_by_key = {}
    rounds_by_id = {}
    for rnd in rounds:
        rid = rnd.get("round")
        if not rid:
            out.append("a ledger round is missing its round id")
            continue
        key = (rid, rnd.get("front"), rnd.get("row"))
        if key in rounds_by_key:
            out.append("round record %s/%s/%s is duplicated in ledger.json"
                       % key)
        rounds_by_key[key] = rnd
        rounds_by_id.setdefault(rid, []).append(rnd)

    off_book = led.get("off_book_rounds", [])
    off_book_by_key = {}
    off_book_by_id = {}
    for entry in off_book:
        if not isinstance(entry, dict):
            out.append("off_book_rounds entries must be objects")
            continue
        rid = entry.get("round")
        if not rid:
            out.append("an off-book round entry is missing its round id")
            continue
        key = (rid, entry.get("front"), entry.get("row"))
        if key in off_book_by_key:
            out.append("off-book round record %s/%s/%s is duplicated"
                       % key)
        off_book_by_key[key] = entry
        off_book_by_id.setdefault(rid, []).append(entry)
        reason = entry.get("reason", "")
        if not isinstance(reason, str) or len(reason.strip()) < 60:
            out.append("off-book round %s needs a reason of at least 60 "
                       "characters" % rid)

    for rnd in rounds:
        rid = rnd.get("round")
        if not rid:
            continue
        row_id = rnd.get("row")
        front = rnd.get("front")
        key = (rid, front, row_id)
        row = index.get((front, row_id))
        waiver = off_book_by_key.get(key)
        if row is None:
            if waiver is None:
                if off_book_by_id.get(rid):
                    out.append("off-book round %s does not match its recorded "
                               "row/front identity" % rid)
                else:
                    out.append("round %s names row %s in stream %s, which the book "
                               "does not have" % (rid, row_id, front))
            continue
        if off_book_by_id.get(rid):
            out.append("off-book round %s now matches a book row; remove the "
                       "stale or mismatched waiver" % rid)
            continue
        if rnd.get("closes") and row["status"] != DONE:
            out.append("round %s claims to close %s, but the book still says "
                       "%s - a round may not promote its own row"
                       % (rid, row["id"], row["status"]))
        if not rnd.get("closes") and len(rnd.get("why_not_closed", "")) < 40:
            out.append("round %s names %s without closing it and must say "
                       "why in why_not_closed" % (rid, row_id))

    for key in off_book_by_key:
        if key not in rounds_by_key:
            out.append("off-book round record %s/%s/%s is not present in rounds"
                       % key)
    return out


def main():
    args = sys.argv[1:]
    rows = parse_rows()
    led = ledger()
    if "--json" in args:
        print(json.dumps({"rows": rows, "counts": {
            str(f): {k: v for k, v in c.items()}
            for f, c in tally(rows).items()}}, ensure_ascii=False, indent=1))
        return 0
    if "--open" in args:
        want = None
        i = args.index("--open")
        if i + 1 < len(args) and args[i + 1].isdigit():
            want = int(args[i + 1])
        shown = 0
        for r in rows:
            if r["status"] != OPEN or (want and r["front"] != want):
                continue
            shown += 1
            print("%-9s front %d  line %-4d  %-12s %s"
                  % (r["id"], r["front"], r["line"], r["type"],
                     r["note"][:84]))
        print("\n%d open rows%s" % (shown, "" if want is None
                                    else " in stream %d" % want))
        return 0

    counts = tally(rows)
    names = {s["id"]: s["name"] for s in led["streams"]}
    print("register: %d rows parsed from %s" % (len(rows), BOOK))
    print()
    print("  %-34s %6s %6s %6s %6s" % ("stream", "done", "open", "queue",
                                       "total"))
    tot = [0, 0, 0]
    for f in sorted(counts):
        c = counts[f]
        tot = [tot[0] + c[DONE], tot[1] + c[OPEN], tot[2] + c[QUEUED]]
        print("  %-34s %6d %6d %6d %6d"
              % (names.get(f, "?")[:34], c[DONE], c[OPEN], c[QUEUED],
                 sum(c.values())))
    print("  %-34s %6d %6d %6d %6d" % ("TOTAL", tot[0], tot[1], tot[2],
                                       sum(tot)))
    agreed, disputed, missing = reconcile(rows, led)
    print()
    print("reconciliation against ledger.json 'closed' (%d witnesses):"
          % len(led.get("closed", [])))
    print("  %d confirmed by the book" % len(agreed))
    for entry, row in disputed:
        print("  DISPUTED %-7s book line %-4d says %-8s | witness: %s"
              % (row["id"], row["line"], row["status"],
                 entry.get("witness", "-")))
    for entry in missing:
        print("  ABSENT   %-7s not a row in the book | witness: %s"
              % (entry["row"], entry.get("witness", "-")))
    probs = problems()
    print()
    print("problems:", probs if probs else "none")
    return 1 if probs else 0


if __name__ == "__main__":
    sys.exit(main())
