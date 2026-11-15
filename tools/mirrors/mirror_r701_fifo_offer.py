# -*- coding: utf-8 -*-
"""R701 mirror -- LA audit C1: the publish-path FIFO offer loop.

THE FINDING (mine, not the audit's). BuildEdgeStoreCensusR682d clears a
bounded FIFO and then offers it EVERY edge in the record. R695b made it
do that deliberately: an earlier `break` left DroppedEdges reading 1 no
matter how much had actually been refused, which is the exact opposite of
the counter's stated purpose.

The honesty was right. The cost was not, and the comment R695b left
behind says why it was missed:

    "Once the queue is full TryEnqueue is a compare and an increment, so
     finishing the walk costs one pass over edges the census has already
     materialised -- it does not add a scan"

True about TryEnqueue, wrong about the loop. LogicEdgeStore.ReadEdges()
is not an iteration over a materialised array: it is a VARINT DECODER,
two varints per edge, over the pages the store has just packed. At the
audit's own 5 M / 0.90 case that is 4 501 477 edges decoded, of which
4 500 117 exist only to add 4 500 117 to a single counter -- on the UI
thread, inside a synchronous publish.

THE FIX: stop at the first refusal and state the remainder once, via a
new LogicEdgeFifo.CountRefused(long). This mirror's job is to show the
FIFO cannot tell the difference: ring contents, AcceptedEdges,
DroppedEdges, PeakCount and Count must all land identical, at every
capacity boundary, or the fix is a lie about what the queue saw.

R695b's own post-mortem is the reason this mirror is shaped the way it
is. The bug it fixed "sat outside the coverage" of
mirror_r681_edge_engine.py because that mirror models the FIFO ALONE,
and the defect was in the caller. So sections C and D here model the
CALL SITE and the FIFO together, and the ablation puts the naive `break`
back to prove the mirror would now catch the 2026 regression that R695b
had to find by reading.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r701_fifo_offer.py
"""

import hashlib
import io
import os
import random
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCHED_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                         "Capture", "LogicDecodeScheduler.cs")
STORE_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                         "Capture", "LogicEdgeStore.cs")
WIN_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                       "Views", "LogicAnalyzerWindow.xaml.cs")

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
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def statements(body):
    pieces = re.split(r"[;{}]", body)
    return [re.sub(r"\s+", " ", p).strip() for p in pieces if p.strip()]


def fingerprint(body):
    return hashlib.sha256("|".join(statements(body)).encode("utf-8")).hexdigest()[:16]


# =====================================================================
# The model: LogicEdgeFifo, transliterated from the shipped C#.
# =====================================================================

class Fifo(object):
    """Transliteration of LogicEdgeFifo (ring, counters and all).

    The ring is modelled explicitly, not abstracted to a count: 'the
    queue cannot tell the difference' is a claim about its CONTENTS as
    much as its counters.
    """

    def __init__(self, capacity):
        self.ring = [None] * capacity
        self.head = 0
        self.count = 0
        self.accepted = 0
        self.dropped = 0
        self.peak = 0

    def try_enqueue(self, edge):
        if self.count >= len(self.ring):
            self.dropped += 1
            return False
        at = self.head + self.count
        if at >= len(self.ring):
            at -= len(self.ring)
        self.ring[at] = edge
        self.count += 1
        self.accepted += 1
        if self.count > self.peak:
            self.peak = self.count
        return True

    def count_refused(self, n):
        if n < 0:
            raise ValueError("negative refusal count")
        if self.count < len(self.ring) and n > 0:
            raise RuntimeError("CountRefused while the queue still has room")
        self.dropped += n

    def clear(self):
        self.head = 0
        self.count = 0

    def state(self):
        return (tuple(self.ring), self.head, self.count,
                self.accepted, self.dropped, self.peak)


class DecodeCounter(object):
    """Counts how many edges ReadEdges() actually had to decode."""

    def __init__(self):
        self.decoded = 0

    def read_edges(self, edges):
        for e in edges:
            self.decoded += 1
            yield e


def offer_shipped(fifo, edges, counter):
    """HEAD: offer every edge."""
    for edge in counter.read_edges(edges):
        fifo.try_enqueue(edge)


def offer_r701(fifo, edges, counter, edge_count):
    """R701: stop at the first refusal, then account for the rest."""
    accepted_here = 0
    queue_refused = False
    for edge in counter.read_edges(edges):
        if fifo.try_enqueue(edge):
            accepted_here += 1
            continue
        queue_refused = True
        break
    if queue_refused:
        unoffered = edge_count - accepted_here - 1
        if unoffered > 0:
            fifo.count_refused(unoffered)


def offer_naive_break(fifo, edges, counter, edge_count):
    """The pre-R695b defect: break and forget. Kept as the ablation."""
    for edge in counter.read_edges(edges):
        if not fifo.try_enqueue(edge):
            break


# =====================================================================
print("=" * 70)
print("R701 -- LA audit C1: the publish-path FIFO offer loop")
print("=" * 70)

sched = strip_comments(read(SCHED_SRC))
store = strip_comments(read(STORE_SRC))
win = strip_comments(read(WIN_SRC))

# ---------------------------------------------------------------- A
print("\n--- A. the finding: ReadEdges is a decoder, not an array walk ---")

read_body = body_of(store, "public IEnumerable<LogicEdge> ReadEdges()")
check(bool(read_body), "LogicEdgeStore.ReadEdges located")
check(read_body.count("ReadVarint(") == 2,
      "ReadEdges decodes TWO varints per edge -- it is not a free iteration "
      "over a materialised array (%d ReadVarint calls)" % read_body.count("ReadVarint("))
check("yield return new LogicEdge" in read_body,
      "...and yields a freshly built LogicEdge each time")

enq = body_of(sched, "public bool TryEnqueue(LogicEdge edge)")
check("_dropped++;" in enq and "return false;" in enq,
      "TryEnqueue on a full queue does exactly one thing: it increments _dropped")
clear_body = body_of(sched, "public void Clear()")
check("_dropped" not in clear_body,
      "Clear() leaves DroppedEdges alone, so the counter accumulates across publishes")
check("_count = 0;" in clear_body and "_head = 0;" in clear_body,
      "...and resets only the ring position")
check("_count--" not in enq,
      "nothing in TryEnqueue can make room, so a full queue stays full for the rest "
      "of the walk -- the premise the whole fix rests on")

CAP_M = re.search(r"DefaultCapacity\s*=\s*340\s*\*\s*4", sched)
check(CAP_M is not None, "DefaultCapacity is still 340 * 4 = 1360 (four datagrams' worth)")
CAPACITY = 1360

# ---------------------------------------------------------------- B
print("\n--- B. the fix is wired ---")

census = body_of(win, "private string BuildEdgeStoreCensusR682d(uint[] words)")
check(bool(census), "BuildEdgeStoreCensusR682d located")
check("fifo.CountRefused(unoffered)" in census,
      "the census states the remainder once instead of offering it edge by edge")
check("queueRefused = true;" in census and "break;" in census,
      "...and stops the varint walk at the first refusal")
check("_edgeStore.EdgeCount - acceptedHere - 1" in census,
      "the remainder subtracts the edge TryEnqueue already counted -- "
      "an off-by-one here would corrupt the very number the loop exists to report")

cr = body_of(sched, "public void CountRefused(long count)")
check(bool(cr), "LogicEdgeFifo.CountRefused exists")
check("_dropped += count;" in cr,
      "CountRefused touches _dropped and nothing else -- it is an accounting entry, "
      "not a queue operation")
check("_ring" not in cr.replace("_ring.Length", ""),
      "...it never writes the ring")
check("ArgumentOutOfRangeException" in cr and "InvalidOperationException" in cr,
      "CountRefused refuses a negative count AND refuses to be used while the "
      "queue still has room (it would otherwise invent drops that never happened)")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: the FIFO cannot tell the difference ---")

boundaries = [0, 1, 2, CAPACITY - 2, CAPACITY - 1, CAPACITY, CAPACITY + 1,
              CAPACITY + 2, CAPACITY * 2, CAPACITY * 3 + 7, 100000, 4501477]
bad = []
savings = []
for n in boundaries:
    edges = range(n)   # identity is enough; the ring stores what it is given
    a, b = Fifo(CAPACITY), Fifo(CAPACITY)
    a.clear()
    b.clear()
    ca, cb = DecodeCounter(), DecodeCounter()
    offer_shipped(a, edges, ca)
    offer_r701(b, edges, cb, n)
    if a.state() != b.state():
        bad.append("n=%d" % n)
    savings.append((n, ca.decoded, cb.decoded))

check(not bad,
      "ring, head, count, accepted, dropped and peak all identical over %d edge "
      "counts including every capacity boundary (%d-2 .. %d+2)"
      % (len(boundaries), CAPACITY, CAPACITY),
      "diverged at: " + ", ".join(bad[:5]))

for n, old, new in savings:
    if n in (CAPACITY - 1, CAPACITY, CAPACITY + 1, 4501477):
        print("        n=%-9d decoded %9d -> %6d" % (n, old, new))

n, old, new = savings[-1]
check(new <= CAPACITY + 1,
      "at the audit's 4 501 477-edge case the walk decodes %d edges instead of %d "
      "(%.0fx fewer)" % (new, old, old / float(new)))

# accumulation across publishes: DroppedEdges must keep adding up
acc_a, acc_b = Fifo(CAPACITY), Fifo(CAPACITY)
for publish in range(5):
    n = [4501477, 10, CAPACITY, CAPACITY + 1, 99999][publish]
    acc_a.clear()
    acc_b.clear()
    offer_shipped(acc_a, range(n), DecodeCounter())
    offer_r701(acc_b, range(n), DecodeCounter(), n)
check(acc_a.state() == acc_b.state(),
      "across five successive publishes (Clear between, DroppedEdges never reset) "
      "the two forms still agree exactly: dropped=%d" % acc_b.dropped,
      "shipped=%r r701=%r" % (acc_a.state()[1:], acc_b.state()[1:]))

# randomised
fuzz_bad = []
for trial in range(400):
    rng = random.Random(0x701 + trial)
    cap = rng.choice([1, 2, 7, 64, 1360])
    n = rng.randint(0, cap * 3 + 5)
    a, b = Fifo(cap), Fifo(cap)
    a.clear()
    b.clear()
    offer_shipped(a, range(n), DecodeCounter())
    offer_r701(b, range(n), DecodeCounter(), n)
    if a.state() != b.state():
        fuzz_bad.append("cap=%d n=%d" % (cap, n))
check(not fuzz_bad,
      "randomised fuzz: 400 trials over capacities 1..1360 and every fill level, "
      "all identical",
      "; ".join(fuzz_bad[:5]))

# ---------------------------------------------------------------- D
print("\n--- D. POSITIVE CONTROL: the 2026 defect R695b fixed by reading ---")

probes = [CAPACITY + 1, CAPACITY + 2, CAPACITY * 2, 100000, 4501477]
caught = []
agreed = []
for n in probes:
    good, naive = Fifo(CAPACITY), Fifo(CAPACITY)
    good.clear()
    naive.clear()
    offer_r701(good, range(n), DecodeCounter(), n)
    offer_naive_break(naive, range(n), DecodeCounter(), n)
    if good.dropped != naive.dropped:
        caught.append((n, good.dropped, naive.dropped))
    else:
        agreed.append((n, good.dropped))

check(len(caught) == len(probes) - 1,
      "re-inserting the naive `break` is CAUGHT on every record more than one "
      "edge past capacity (%d of %d probes)" % (len(caught), len(probes)),
      "caught=%r agreed=%r -- the ablation is not biting" % (caught, agreed))
check(agreed == [(CAPACITY + 1, 1)],
      "...and the ONE case it is not caught on is exactly n = capacity + 1, where "
      "a single edge is refused and `break`-and-forget happens to be right. That "
      "is why a small test never found this: the defect only shows past the "
      "second refused edge",
      "expected only (%d, 1) to agree, got %r" % (CAPACITY + 1, agreed))
check(caught and caught[-1] == (4501477, 4501477 - CAPACITY, 1),
      "...and at the audit's own case the naive form reproduces the exact symptom "
      "R695b recorded: \"DROPPED 1 edges\" while %d went unoffered"
      % (4501477 - CAPACITY),
      "got %r" % (caught[-1] if caught else None,))

# the component-vs-caller lesson -- and the repair R701 had to make to it
r681 = os.path.join(ROOT, "tools", "mirrors", "mirror_r681_edge_engine.py")
if os.path.exists(r681):
    r681_body = read(r681)
    check("def _offer_block" in r681_body,
          "mirror_r681's census check now slices the WHOLE brace-balanced offer "
          "block. It used to stop at the brace closing the `if (TryEnqueue)`, so "
          "R701's `break` sat outside the slice and its no-break law passed "
          "without being able to see the statement it judged")
    check("break\" not in feed or accounts_for_remainder" in r681_body,
          "...and that law is now the INVARIANT (break is allowed if the "
          "remainder is accounted for) rather than the token `break`, which the "
          "shipped fix legitimately contains")

# ---------------------------------------------------------------- E
print("\n--- E. drift: the model still matches the C# ---")

EXPECTED = {
    "TryEnqueue": ("9ae64cc549c123cb", 10),
    "CountRefused": ("8b0886cc7e5a6c1c", 5),
}
for name, sig in (("TryEnqueue", "public bool TryEnqueue(LogicEdge edge)"),
                  ("CountRefused", "public void CountRefused(long count)")):
    body = body_of(sched, sig)
    want_fp, want_n = EXPECTED[name]
    got_fp, got_n = fingerprint(body), len(statements(body))
    check(got_fp == want_fp and got_n == want_n,
          "%s is the logic this mirror models (%d statements, fingerprint %s)"
          % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the Python model, confirm "
          "section C still passes, and only then re-pin" % (got_n, got_fp))

offer = re.search(r"foreach \(LogicEdge edge in _edgeStore\.ReadEdges\(\)\)(.{0,400})",
                  census, re.S)
check(offer is not None and "acceptedHere++" in offer.group(1),
      "the offer loop still counts its own acceptances rather than trusting "
      "fifo.Count, which a later edit could repurpose")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
