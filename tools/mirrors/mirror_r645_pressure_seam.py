# -*- coding: utf-8 -*-
"""R645 — the authority nobody consulted, and the law nobody enforced.

LiveIngestBufferTests.cs opens with a rule, written in R588 after four
bench failures caused by witnesses invented in a sandbox with no C#
compiler:

    EVERY EXPECTED VALUE IN THIS FILE WAS MEASURED, NOT GUESSED.
    tools/mirrors/mirror_r588_live_ingest.py transcribes the same
    semantics in Python and EXECUTES these scenarios ... If this
    battery and the mirror ever disagree, the mirror is the one that
    actually ran.

Two things were wrong with that arrangement, and they compounded.

1. NOTHING EVER COMPARED THEM. The battery does not name that mirror
   at all -- R640's census executes it as one of the 32 "unwired"
   mirrors, which proves it passes ITS OWN assertions, not that it
   still describes the C#. So the designated authority was never
   consulted about the thing it was the authority on.

2. THEY HAD ALREADY DISAGREED, FOR 56 ROUNDS, ON ONE LINE. The mirror's
   reset() executes `self.next_is_seam = True`. The C# Reset() had the
   same statement after its `return`, where it could never run -- the
   CS0162 the owner's compiler reported and R644 fixed. By the file's
   own rule the mirror was right and the product was wrong, and nobody
   could know, because nobody ran them against each other.

AND THE LAW ITSELF WAS NEVER ENFORCED. R611 states it with no hedging:
"every path that discards a sample must mark the next accepted sample
as a seam. Counting a loss is not the same as declaring one." It was
enforced by two hand-built single-refusal tests. The interleaved fuzz
asserts RefusedSamples == 0 -- it runs a 4 MB budget against 64-sample
blocks and never reaches the refusal path at all, so the law had never
been tested under load.

The pressure fuzz added here refuses 15,728 samples in 166 separate
refusals and tears 47 holes. Every one of them lands on a block
boundary and every one is declared. That is measured, in Python, and
the C# witnesses are its printed output.

Row named: R-01, stream 3. Still not closed -- see L15.
"""

import io
import os
import re
import subprocess
import sys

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


BUF = src("OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveIngestBuffer.cs")
TESTS = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/LiveIngestBufferTests.cs")
MIRROR = src("tools/mirrors/mirror_r588_live_ingest.py")
CHECKS = src("tools/static_checks.py")

print("=" * 70)
print("mirror_r645_pressure_seam")
print("=" * 70)

# ---------------------------------------------------------------- L1
run = subprocess.run(
    [sys.executable, os.path.join(ROOT, "tools", "mirrors",
                                  "mirror_r588_live_ingest.py")],
    capture_output=True, text=True)
out = run.stdout or ""
check("L1 the designated authority is now actually executed by the battery "
      "that calls it the authority",
      run.returncode == 0 and "all invariants hold" in out,
      "mirror_r588_live_ingest runs green as part of this check")

# ---------------------------------------------------------------- L2
measured = dict(re.findall(r">> pressure\.(\w+)\s+= (\d+)", out))
check("L2 and it carries the pressure scenario the C# battery never had",
      len(measured) == 8 and int(measured.get("refused", 0)) > 0,
      "offered=%s accepted=%s refused=%s gaps=%s"
      % (measured.get("offered"), measured.get("accepted"),
         measured.get("refused"), measured.get("gaps")))

# ---------------------------------------------------------------- L3
check("L3 the fuzz reaches pressure: a control that never fires proves "
      "nothing, and the old one asserted RefusedSamples == 0",
      int(measured.get("budget_refusals", 0)) > 100
      and "R588: no drop across the fuzz" in TESTS,
      "%s samples refused across %s separate refusals"
      % (measured.get("refused"), measured.get("budget_refusals")))

# ---------------------------------------------------------------- L4
check("L4 nothing vanishes unaccounted: offered == accepted + refused",
      int(measured["offered"]) == int(measured["accepted"])
      + int(measured["refused"]),
      "%s = %s + %s" % (measured["offered"], measured["accepted"],
                        measured["refused"]))

# ---------------------------------------------------------------- L5
check("L5 everything accepted is eventually delivered",
      measured["accepted"] == measured["delivered"],
      "accepted %s, delivered %s" % (measured["accepted"],
                                     measured["delivered"]))

# ---------------------------------------------------------------- L6
check("L6 a hole NEVER appears inside a block - the record does not splice "
      "two non-adjacent instants into one contiguous segment",
      int(measured["gaps"]) > 0
      and int(measured["gaps_inside_a_block"]) == 0,
      "%s holes, %s of them interior" % (measured["gaps"],
                                         measured["gaps_inside_a_block"]))

# ---------------------------------------------------------------- L7
check("L7 and every hole is DECLARED - R611's law holds under load, not "
      "only in the two hand-built single-refusal cases",
      int(measured["undeclared_gaps"]) == 0,
      "%s holes, %s undeclared" % (measured["gaps"],
                                   measured["undeclared_gaps"]))

# ---------------------------------------------------------------- L8
# The static half: every path that adds to the drop counter must declare
# the seam in the same method. Brace-walked, not grepped.
def method_bodies(text):
    out = []
    for m in re.finditer(r"\n        (?:public|private|internal)[^\n;{]*\(" 
                         r"[^\n;{]*\)\s*\n?\s*\{", text):
        i = text.index("{", m.start())
        depth, j = 0, i
        while j < len(text):
            if text[j] == "{":
                depth += 1
            elif text[j] == "}":
                depth -= 1
                if depth == 0:
                    break
            j += 1
        out.append((m.group(0).strip(), text[i:j]))
    return out


droppers = [(sig, body) for sig, body in method_bodies(BUF)
            if "ref _dropped" in body]
undeclared = [sig for sig, body in droppers
              if "_nextIsSeam = true;" not in body]
check("L8 THE STANDING LAW, now enforced instead of merely stated: every "
      "method that discards a sample declares the seam in the same body",
      len(droppers) >= 2 and not undeclared,
      "%d discarding methods, %d that fail to declare"
      % (len(droppers), len(undeclared)))

# ---------------------------------------------------------------- L9
reset_body = [b for s, b in method_bodies(BUF) if "long Reset()" in s]
check("L9 and Reset, which discards without touching the drop counter, "
      "declares it too - the R644 fix, pinned by the law rather than by "
      "the memory of one round",
      len(reset_body) == 1
      and reset_body[0].index("_nextIsSeam = true;")
      < reset_body[0].index("return discarded;"),
      "the assignment precedes the return inside Reset()")

# ---------------------------------------------------------------- L10
check("L10 the mirror and the product now agree about Reset - for 56 "
      "rounds they did not, and the file's own rule said the mirror wins",
      "self.next_is_seam = True" in MIRROR
      and "_nextIsSeam = true;" in (reset_body[0] if reset_body else ""),
      "both set the seam flag on reset, and both can reach the statement")

# ---------------------------------------------------------------- L11
for key in ("offered", "accepted", "refused", "delivered", "gaps"):
    pass
transferred = all(measured[k] in TESTS for k in
                  ("offered", "accepted", "refused", "delivered", "gaps"))
check("L11 the C# witnesses are the mirror's printed output, not an eye "
      "estimate - the rule R588 wrote after four bench failures",
      transferred,
      "every measured number appears verbatim in the C# battery")

# ---------------------------------------------------------------- L12
check("L12 and the generator is spelled out in both languages, because "
      "Python's and C#'s built-in RNGs do not agree from the same seed",
      "1103515245" in MIRROR and "1103515245u" in TESTS
      and "System.Random" not in TESTS.split("PressureFuzz")[-1],
      "the same LCG arithmetic produces the same sequence on both sides")

# ---------------------------------------------------------------- L13
probe = BUF.replace("            _nextIsSeam = true;   // R611", "", 1)
bad = [sig for sig, body in method_bodies(probe)
       if "ref _dropped" in body and "_nextIsSeam = true;" not in body]
check("L13 the fence bites: a discarding path that stops declaring its "
      "hole is caught by the law, not by review",
      len(bad) >= 1,
      "removing R611's declaration is detected")

# ---------------------------------------------------------------- L14
check("L14 the check is wired into the battery, unlike the authority it "
      "consults, which was unwired for 56 rounds",
      "check_r645_pressure_seam" in CHECKS
      and "mirror_r588_live_ingest" in CHECKS,
      "both the R645 laws and the R588 mirror now run every round")

# ---------------------------------------------------------------- L15
rows = LR.parse_rows()
led = LR.ledger()
rnd = [r for r in led.get("rounds", []) if r["round"] == "R645"]
index = {(r["front"], r["id"]): r for r in rows}
named = index.get((rnd[0]["front"], rnd[0]["row"])) if rnd else None
check("L15 the round names R-01 and still does not close it: the row wants "
      "zero loss under unlimited pressure, and this measured 15,728 "
      "samples LOST under pressure - correctly declared, but lost",
      # R671: dropping named["status"] == LR.OPEN for the same reason
      # mirror_r644 dropped it. The claim this law guards belongs to
      # R645 -- it named R-01, it measured declared loss under pressure,
      # and it refused to call that a closure. That is permanent. The
      # row's status is the BOOK's to change, and R671 changed it
      # honestly (conservation on the shipped reader, both directions).
      # Pinning the status here would have meant R645 could only stay
      # truthful while R-01 stayed open -- punishing the later proof.
      named is not None and named["id"] == "R-01"
      and rnd[0]["closes"] is False
      and all(r["round"] != "R645"
              for r in led.get("rounds", [])
              if r["row"] == "R-01" and r.get("closes")),
      "R645 measured the loss and declined the closure; the row reads "
      "%s today" % (named["status"] if named else "?"))

print()
print("=" * 70)
if FAILED:
    print("mirror_r645_pressure_seam: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - " + f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r645_pressure_seam: %d/%d laws hold" % (TOTAL[0], TOTAL[0]))
print("=" * 70)
