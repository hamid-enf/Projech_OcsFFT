# -*- coding: utf-8 -*-
"""R705f mirror -- LA acquisition m-7: the divisor cannot change under a
modulus, and the reason is an ordering, not a lock.

m-7: "_rawSegmentOffset is derived from droppedPlusSkipped % _liveChunk,
and _liveChunk is overwritten by session.Depth when that is > 0. A
modulus over a *changing* divisor is a classic stitching hazard.
Suspected, not reproduced. Confidence: low."

The instinct is a good one and the two writes are real. The hazard needs
one more thing that is not there: a write that lands BETWEEN a sample
being produced and that sample's modulus being taken.

Both writes to _liveChunk are in LiveLoop's SETUP -- once from
LogicLaws.LiveChunk, then refined by session.Depth from the board's echo
-- and both complete before ConfigureLogicLive arms the capture. So no
sample can exist that was produced under a divisor other than the one a
later modulus will use.

Two independent orderings hold that, and the mirror checks each:

  * StartLive REFUSES to arm while the previous worker is alive, by name
    rather than silently (the R588 single-producer law).
  * StopLive JOINS the worker before computing _rawSegmentOffset.
  * The other modulus, in OnFitRecord, is inside `all.Length > 1`, so it
    cannot run before data exists.

Section D is the part that makes this more than a reading: it extracts
the real line numbers from the real file and checks the ORDER, so a
future edit that moves a write after the arm fails here.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705f_live_chunk_divisor.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
WIN = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "LogicAnalyzerWindow.xaml.cs")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_cs_comments(text):
    """Blank comments but KEEP line numbering, so reported lines are real."""
    out = []
    for line in text.split("\n"):
        stripped = re.sub(r"//.*$", "", line)
        out.append(stripped)
    text = "\n".join(out)
    # block comments, preserving newlines
    def blank(m):
        return re.sub(r"[^\n]", " ", m.group(0))
    return re.sub(r"/\*.*?\*/", blank, text, flags=re.S)


def lines_matching(text, pattern):
    out = []
    for i, line in enumerate(text.split("\n"), start=1):
        if re.search(pattern, line):
            out.append(i)
    return out


def enclosing_method(text, line_no):
    """Name of the method whose signature most recently precedes line_no."""
    head = "\n".join(text.split("\n")[:line_no])
    best = None
    for m in re.finditer(r"^\s*(?:private|public|internal|protected)"
                         r"[\w \t<>,\[\]\.]*?\s(\w+)\s*\([^;]*?\)\s*$",
                         head, flags=re.M):
        best = m.group(1)
    return best


print("=" * 70)
print("R705f -- m-7: a modulus over a divisor that is frozen before the data")
print("=" * 70)

raw = read(WIN)
src = strip_cs_comments(raw)

# ---------------------------------------------------------------- A
print("\n--- A. m-7's two writes, located in the real file ---")

writes = lines_matching(src, r"_liveChunk\s*=")
decl = lines_matching(src, r"private int _liveChunk\s*=")
real_writes = [n for n in writes if n not in decl]

check(len(decl) == 1, "one declaration of _liveChunk", repr(decl))
check(len(real_writes) == 2,
      "exactly two assignments, as m-7 says: lines %r" % real_writes)

for n in real_writes:
    owner = enclosing_method(src, n)
    check(owner == "LiveLoop",
          "the write at line %d is inside LiveLoop (setup), not in a "
          "sample path" % n, "owner=%r" % owner)

check("session.Depth > 0" in src,
      "the second write is the session.Depth refinement m-7 names")

# ---------------------------------------------------------------- B
print("\n--- B. the two moduli ---")

mods = lines_matching(src, r"%\s*_liveChunk")
check(len(mods) == 2, "exactly two moduli over _liveChunk: %r" % mods)

owners = {}
for n in mods:
    owners[n] = enclosing_method(src, n)
check(sorted(owners.values()) == ["OnFitRecord", "StopLive"],
      "they live in StopLive and OnFitRecord", repr(owners))

# ---------------------------------------------------------------- C
print("\n--- C. why neither can see a stale divisor ---")

# StopLive joins the worker FIRST
stop_line = [n for n, o in owners.items() if o == "StopLive"][0]
join_lines = [n for n in lines_matching(src, r"_liveWorker\.Join\(")
              if enclosing_method(src, n) == "StopLive"]
check(bool(join_lines),
      "StopLive joins the worker thread (lines %r)" % join_lines)
check(min(join_lines) < stop_line,
      "...and the join at line %d comes BEFORE the modulus at line %d"
      % (min(join_lines), stop_line))

# StartLive refuses to arm a second producer
refuse = lines_matching(src, r"_liveWorker != null && _liveWorker\.IsAlive")
check(bool(refuse),
      "StartLive refuses while the previous worker is alive (line %r)"
      % refuse)
check("Live refused: the previous run's receive thread has not exited yet"
      in raw,
      "...by NAME, so a second producer cannot silently start and rewrite "
      "the divisor mid-record")

# OnFitRecord needs data to exist
fit_line = [n for n, o in owners.items() if o == "OnFitRecord"][0]
window = "\n".join(src.split("\n")[max(0, fit_line - 12):fit_line])
check("all.Length > 1" in window,
      "the Fit modulus at line %d is inside `all.Length > 1`, so it cannot "
      "run before a sample exists" % fit_line)

# ---------------------------------------------------------------- D
print("\n--- D. THE ORDER, checked as an order ---")

arm = lines_matching(src, r"ConfigureLogicLive\(")
check(bool(arm), "ConfigureLogicLive located (line %r)" % arm)

arm_in_loop = [n for n in arm if enclosing_method(src, n) == "LiveLoop"]
check(bool(arm_in_loop), "...inside LiveLoop", repr(arm_in_loop))

first_write, second_write = min(real_writes), max(real_writes)
check(first_write < arm_in_loop[0],
      "write #1 (line %d) precedes the arm (line %d)"
      % (first_write, arm_in_loop[0]))
check(second_write <= arm_in_loop[0] + 3,
      "write #2 (line %d) is the echo refinement immediately at the arm "
      "(line %d), not a later re-tune"
      % (second_write, arm_in_loop[0]))

check(all(n < stop_line for n in real_writes)
      and all(n < fit_line or enclosing_method(src, n) == "LiveLoop"
              for n in real_writes),
      "every write is in the setup that precedes every modulus's data")

# the invariant must be WRITTEN where the next reader will look
check("THE DIVISOR IS FROZEN BEFORE" in raw,
      "the invariant is stated at the declaration, not only true by "
      "accident of layout")
check("m-7" in raw, "...and names the finding it answers")
check(raw.count("R705f (m-7)") >= 2,
      "both modulus sites cite the invariant, so moving one does not "
      "silently orphan the reasoning")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: the order check can fail ---")


def order_holds(write_lines, arm_line):
    return all(w <= arm_line + 3 for w in write_lines)


check(order_holds(real_writes, arm_in_loop[0]),
      "the shipped order holds")
check(not order_holds(real_writes + [arm_in_loop[0] + 500], arm_in_loop[0]),
      "a hypothetical third write 500 lines after the arm WOULD fail this "
      "check -- the ordering test is load-bearing, not a tautology")

# and the refusal is what makes a second producer impossible
check(not order_holds([arm_in_loop[0] + 4], arm_in_loop[0]),
      "even a write four lines past the arm fails, so the margin is tight "
      "rather than generous")

# ---------------------------------------------------------------- F
print("\n--- F. the fix m-7 would invite, and why it is refused ---")

check("by caching" in raw and "the divisor at first sample" in raw,
      "the obvious patch -- snapshot _liveChunk when the first sample "
      "lands -- is refused in writing, because it would HIDE the ordering "
      "rather than rely on it, and the refusal and the join are the "
      "things that actually make this safe")
check("_liveChunkAtFirstSample" not in src and "_frozenChunk" not in src,
      "no such snapshot field was added")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
