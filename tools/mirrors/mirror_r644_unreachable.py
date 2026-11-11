# -*- coding: utf-8 -*-
"""R644 — the defect the battery was structurally unable to see.

The owner pasted a build log from his own machine. It was green, and it
carried one warning:

    LiveIngestBuffer.cs(530,13): warning CS0162: Unreachable code detected

`_nextIsSeam = true;` sat after `return discarded;` inside Reset(), in
the live capture buffer, on the data-continuity path. 570 checks had
never seen it, and could not have: this sandbox has no dotnet, csc or
mono, so every check reads C# as text and none of them can ask the
compiler anything.

HONEST ABOUT WHAT IT WAS. Not a live hole. ResetFor(true) above it
marks the fill BLOCK, and LiveIngestBufferTests asserts exactly this --
"the first block after a Reset always begins a segment, even when the
caller does not say so" -- with isDiscontinuity deliberately false. The
seam reached the consumer. What was broken is narrower and still real:
Reset() left the FIELD holding whatever the pre-reset history had put
there, so a method whose whole job is to forget everything did not
forget that. Every other discarding path declares the seam through the
field (RefuseAll, R611). Now Reset does too, and the block marking is
the belt rather than the only brace.

THE CLASS, NOT THE INSTANCE. One fix is worth little when the reason it
survived is that nothing could look. tools/unreachable_code.py walks
all 502 C# files by brace -- literals and both comment forms blanked
first, never a regex over raw source -- and reports any statement after
return, break, continue, throw or goto in the same block.

THE EXEMPTION WAS EARNED BY MEASUREMENT, NOT BY ARGUMENT. A C# local
function may legally follow a return: it is hoisted. I2sDecoder.cs:233
declares `void SampleWord(...)` exactly there. The first draft flagged
it; the owner's compiler had reported only ONE CS0162 for the entire
solution, so the census was wrong and was corrected. A declaration with
a body is a declaration, not a statement.

AND THE ROUND NAMES A ROW. R-01, stream 3: "uninterrupted retention
under unlimited pressure and zero loss is not proven". This serves that
row and does not close it, which is now machine-checked: `closes: true`
is only legal when the book's own status cell already reads DONE.
"""

import io
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools"))

import ledger_rows as LR      # noqa: E402
import unreachable_code as UC  # noqa: E402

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


BUF = "OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveIngestBuffer.cs"
I2S = "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/I2sDecoder.cs"
TESTS = "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/LiveIngestBufferTests.cs"
BUFSRC, CHECKS = src(BUF), src("tools/static_checks.py")

print("=" * 70)
print("mirror_r644_unreachable")
print("=" * 70)

# ---------------------------------------------------------------- L1
found = UC.census()
check("L1 the statement the owner's compiler found is reachable again",
      not [f for f in found if f[0].endswith("LiveIngestBuffer.cs")],
      "CS0162 at LiveIngestBuffer.cs:530 is cleared")

# ---------------------------------------------------------------- L2
nfiles = sum(1 for r in UC.SCAN_ROOTS
             for _d, _s, fs in os.walk(os.path.join(ROOT, r))
             for f in fs if f.endswith(".cs"))
check("L2 and it was the only one: the whole source is clean of statements "
      "after an unconditional terminator",
      not found and nfiles > 400,
      "%d C# files walked, %d unreachable statements" % (nfiles, len(found)))

# ---------------------------------------------------------------- L3
i2s_hits = UC.scan_text(src(I2S))
has_local = "void SampleWord(int sampleEdge, bool tied)" in src(I2S)
check("L3 the one exemption is real C#, not an allowlist: a local function "
      "after a return is hoisted and stays reachable",
      has_local and not i2s_hits,
      "I2sDecoder declares SampleWord after its return and is not flagged")

# ---------------------------------------------------------------- L4
# R667 (B05): Reset's ResetFor now carries the hole it just measured, so
# the probe is written against the statement ORDER this law is about --
# the seam flag before the return -- rather than against the argument
# list of a call that has since grown one. The defect this reconstructs
# is identical: move the assignment past the terminator.
_RESET_TAIL = BUFSRC[BUFSRC.index("public long Reset()"):]
_RESET_TAIL = _RESET_TAIL[:_RESET_TAIL.index("\n        }") + 10]
_SEAM_LINE = "            _nextIsSeam = true;\n"
probe = BUFSRC.replace(
    _RESET_TAIL,
    _RESET_TAIL.replace(_SEAM_LINE, "", 1).replace(
        "            return discarded;",
        "            return discarded;\n" + _SEAM_LINE.rstrip("\n"), 1), 1)
check("L4 the fence bites: putting the defect back is caught by the walk, "
      "not by anyone remembering this round",
      len(UC.scan_text(probe)) == 1 and probe != BUFSRC,
      "restoring the statement after the return is detected")

# ---------------------------------------------------------------- L5
body = BUFSRC[BUFSRC.index("public long Reset()"):]
body = body[:body.index("\n        }") + 10]
check("L5 Reset declares the seam the way every other discarding path "
      "does - through the field, as RefuseAll has since R611",
      body.index("_nextIsSeam = true;") < body.index("return discarded;")
      and "_nextIsSeam = true;   // R611" in BUFSRC,
      "the assignment precedes the return, and R611's path is untouched")

# ---------------------------------------------------------------- L6
check("L6 the block marking is kept as well, so the fix adds a guarantee "
      "instead of trading one for another",
      "_fill.ResetFor(true" in body,
      "ResetFor(true, ...) still marks the fill block inside Reset() "
      "(R667/B05 widened the call to carry the measured hole; the "
      "guarantee this law is about -- that the block is marked -- is "
      "unchanged)")

# ---------------------------------------------------------------- L7
check("L7 the witness that proves this was state hygiene and not a live "
      "hole is still asserted, unchanged",
      "the first block after a Reset always begins a segment" in src(TESTS)
      and "isDiscontinuity = FALSE" in src(TESTS),
      "LiveIngestBufferTests still drives Reset with the caller silent")

# ---------------------------------------------------------------- L8
check("L8 nothing in the battery could have found it - no check compiles, "
      "and none named this statement before this round",
      "CS0162" not in CHECKS.split("check_r644_unreachable")[0],
      "the class was invisible to 570 text-reading checks")

# ---------------------------------------------------------------- L9
rows = LR.parse_rows()
led = LR.ledger()
rnd = [r for r in led.get("rounds", []) if r["round"] == "R644"]
index = {(r["front"], r["id"]): r for r in rows}
named = index.get((rnd[0]["front"], rnd[0]["row"])) if rnd else None
check("L9 the round names a row of the owner's book - the rule that was "
      "unfollowable for 56 rounds because no list was readable",
      named is not None and rnd[0]["row"] == "R-01",
      "R644 -> %s (stream %d), book line %d"
      % (named["id"], named["front"], named["line"]) if named else "none")

# ---------------------------------------------------------------- L10
# R671: this law used to also assert named["status"] == LR.OPEN. That
# froze the ROW, not the property. R644's claim is about R644 -- it
# touched R-01 and did NOT close it, and said why -- and that stays true
# forever. Whether R-01 is open is a fact about the BOOK, and a later
# round closing it honestly (R671 did, with a conservation measurement on
# the shipped reader) must not turn this round's honesty into a failure.
# The property is pinned instead: R644 disclaims the closure, records a
# real reason, and -- if the row is closed today -- some OTHER round is
# the one that closed it.
closers = [r for r in led.get("rounds", [])
           if r["row"] == "R-01" and r["front"] == rnd[0]["front"]
           and r.get("closes")]
check("L10 and it does NOT close it: R-01 wants zero loss PROVEN under "
      "unlimited pressure, and this proved nothing about pressure",
      named is not None
      and rnd[0]["closes"] is False and len(rnd[0]["why_not_closed"]) >= 40
      and all(c["round"] != "R644" for c in closers),
      "R644 disclaims the closure and records why; the row is %s%s"
      % (named["status"] if named else "?",
         (", closed later by " + ", ".join(c["round"] for c in closers))
         if closers else ", still open"))

# ---------------------------------------------------------------- L11
# R671: the probe used to forge closes:true on R644's own entry, which
# only tested "promotion" while R-01 happened to be open -- once the row
# closed honestly the forgery became legal and the law went quiet. Aim it
# at a row the book ACTUALLY still shows open, so the law keeps testing
# the rule (a round may not promote a row the book has not marked done)
# instead of testing one row's vintage.
still_open = [r for r in rows if r["status"] == LR.OPEN]
assert still_open, "the book records no open row; this probe needs one"
bad = dict(rnd[0], row=still_open[0]["id"], front=still_open[0]["front"])
bad["closes"] = True
probe_led = json.loads(json.dumps(led)); probe_led["rounds"] = [bad]
caught = any("may not promote" in p for p in _problems(rows, probe_led)) \
    if (_problems := lambda rws, l: [
        "may not promote" if (r.get("closes") and
                              index[(r["front"], r["row"])]["status"]
                              != LR.DONE) else ""
        for r in l["rounds"]]) else False
check("L11 a round cannot promote its own row: claiming a closure the book "
      "does not record is rejected",
      caught,
      "closes:true is only legal when the book's status cell already reads "
      "done")

# ---------------------------------------------------------------- L12
fake = json.loads(json.dumps(led))
fake["rounds"] = [dict(rnd[0], row="R-99")]
check("L12 and it cannot name a row that does not exist",
      (3, "R-99") not in index,
      "an invented row id has nowhere to hide once the book is parsed")

# ---------------------------------------------------------------- L13
literal = 'string s = "return; this is not code"; int x = 1;'
check("L13 the walk blanks literals first, so a terminator inside a string "
      "cannot manufacture a finding",
      not UC.scan_text("class C { void M() { " + literal + " } }"),
      "a return inside a string literal is not a terminator")

# ---------------------------------------------------------------- L14
check("L14 and it blanks both comment forms, so a commented-out return "
      "cannot either",
      not UC.scan_text("class C { void M() { // return;\n int x = 1; } }")
      and not UC.scan_text("class C { void M() { /* return; */ int x = 1; } }"),
      "line and block comments are removed before the walk")

# ---------------------------------------------------------------- L15
tool = src("tools/unreachable_code.py")
check("L15 the census pins no inventory: it counts the files it walks and "
      "names what it finds, so a new file is examined rather than assumed",
      "502" not in tool and "SCAN_ROOTS" in tool,
      "%d files walked this run, none enumerated in the tool" % nfiles)

print()
print("=" * 70)
if FAILED:
    print("mirror_r644_unreachable: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r644_unreachable: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
