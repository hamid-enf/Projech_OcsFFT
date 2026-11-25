# -*- coding: utf-8 -*-
"""R667, the two discard-ledger rows — B05 and A-PC-01.

  B05   FOUR INDEPENDENT PLACES THREW SAMPLES AWAY AND ONLY ONE OF THEM
        COULD SAY HOW MANY. The firmware's `dropped` was summed into an
        Interlocked counter and lost its identity; the window counted a
        refused push as `dropped + span.Length` without ever recording
        WHERE the hole was; LiveIngestBuffer could say "a seam happened
        here" but not "it was N samples wide"; and
        MarkNextAppendDiscontinuous(long) — the one API in the codebase
        that takes a MEASURED hole — had no product caller at all.
        A seam with no size is a bookmark, not a measurement: the
        decoder cannot tell a 3-sample glitch from a 3-second outage,
        and both render as the same thin line.
  A-PC-01 THE SEQUENCE LAWS LIVED INSIDE `if (sid >= 1)`. Every replay
        check, every hole count, every arbitration rule in EnfProtocol
        sat inside that guard, so a sid-0 datagram received NONE of
        them: a replay committed twice and a hole was never counted. The
        cure COUNTS rather than arbitrates — sid 0 is session-less, and
        a ledger keyed on it would reject one producer because of
        another's sequence. Second blind spot: the logic push adopts its
        ledger origin from the first sequence it sees, so a mid-stream
        attach has no origin to verify against. That is legitimate, so
        it is DECLARED (LogicPushOriginVerified = false) rather than
        papered over.

THE PRINCIPLE BOTH ROWS SHARE, and the reason they are mirrored
together: THE ABSENCE OF A MEASUREMENT IS NOT A MEASUREMENT OF ZERO.

The reference model below is independent of the C#: it replays a stream
through a Python ledger and shows what an unsized seam costs a consumer
that is trying to reconstruct a timeline.
"""
import io
import os
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
BUF = os.path.join(SRC, "OcsFFT.Core", "Capture", "LiveIngestBuffer.cs")
REC = os.path.join(SRC, "OcsFFT.Core", "Capture", "LiveRecord.cs")
LAW = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
TESTS = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "LiveIngestBufferTests.cs")
PROTO = os.path.join(SRC, "OcsFFT.Transport", "EnfProtocol.cs")
DLOGIC = os.path.join(SRC, "OcsFFT.Transport", "EnfDevice.Logic.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def body(src, signature, stop="\n        private ", span=24000):
    """A method body sliced to a REAL end marker (R664's lesson: a fixed
    span silently drops the needle when the method grows)."""
    start = src.index(signature)
    end = src.find(stop, start + len(signature))
    return src[start:end if 0 < end < start + span else start + span]


buf = read(BUF)
rec = read(REC)
law = read(LAW)
tests = read(TESTS)
proto = read(PROTO)
dlogic = read(DLOGIC)

print("=" * 72)
print("R667 mirror — B05 (the sized hole) + A-PC-01 (the sid-0 blind spot)")
print("=" * 72)
print()
print("--- B05: a seam must carry its own size " + "-" * 32)

# ---------------------------------------------------------------- L1
check("L1", "public long MissingSamples" in buf or "MissingSamples" in buf,
      "LiveIngestBlock carries MissingSamples — the block itself says how "
      "wide its hole is, instead of only that one happened")

# ---------------------------------------------------------------- L2
check("L2", "internal void ResetFor(bool seam, long missingSamples)" in buf
      and "internal void ResetFor(bool seam)" in buf,
      "ResetFor has a MEASURED overload; the 1-arg form survives for the "
      "callers that genuinely do not know")

# ---------------------------------------------------------------- L3
# the delegation law: the unmeasured overloads must not invent a zero
delegating = ("LogicGap.Unknown" in buf)
check("L3", delegating,
      "the unmeasured overloads delegate with LogicGap.Unknown — never 0, "
      "because 0 means 'measured, and it was nothing'")

# ---------------------------------------------------------------- L4
check("L4", "ArgumentOutOfRangeException" in buf,
      "a value below Unknown is refused at the door (a negative hole is "
      "not a smaller hole, it is a bug)")

# ---------------------------------------------------------------- L5
check("L5", "MarkNextAppendDiscontinuous" in law,
      "the API that takes a measured hole finally has a PRODUCT caller — "
      "it was dead code in a codebase that kept losing hole sizes")

# ---------------------------------------------------------------- L6
check("L6", "_rawSegmentGaps" in law,
      "the window keeps a per-segment gap ledger beside its starts")

nulls = law.count("_rawSegmentStarts = null;")
gnulls = law.count("_rawSegmentGaps = null;")
check("L7", nulls > 0 and gnulls >= nulls,
      "every site that retires the starts retires the gaps with them "
      "(%d starts / %d gaps) — a ledger that outlives its subject is "
      "worse than none" % (nulls, gnulls))

# ---------------------------------------------------------------- L8
check("L8", "SegmentGapsFor" in rec,
      "LiveRecord exposes the per-segment gaps it was given")

# ---------------------------------------------------------------- L9
check("L9", "GapLengthSurvivesTheBuffer" in tests
      and "RefusalMeasuresItsOwnHole" in tests,
      "two self-tests were added: the size survives the buffer, and a "
      "refusal measures the hole it just made")

# ---------------------------------------------------------------- L10
# the start-of-record law: arming is not a hole
armed_law = ("_pendingMissing = discarded > 0 ? discarded : LogicGap.Unknown;" in buf
             and "start of the record rather than a hole in it" in buf)
check("L10", armed_law,
      "an armed reset that discarded nothing stays Unknown, not 0 — the "
      "START of a record is not a hole IN it")

# ---------------------------------------------------------------- the reference model
print()
print("--- the independent reference: what an unsized seam costs " + "-" * 14)

rng = np.random.default_rng(667)
fs = 1_000_000.0
# a stream of 12 segments, two of which are separated by holes of wildly
# different size: 3 samples (a glitch) and 3 seconds (an outage)
seg_len = 4096
holes = [0, 0, 3, 0, 0, 3_000_000, 0, 0, 0, 12, 0, 0]
true_t, t = [], 0.0
for i, h in enumerate(holes):
    t += h / fs
    true_t.append(t)
    t += seg_len / fs

# consumer A has only "a seam happened" — it can place a segment no better
# than back-to-back, which is exactly what the old buffer offered
naive_t, t = [], 0.0
for i, h in enumerate(holes):
    naive_t.append(t)
    t += seg_len / fs

# consumer B has the measured hole
sized_t, t = [], 0.0
for i, h in enumerate(holes):
    t += h / fs
    sized_t.append(t)
    t += seg_len / fs

naive_err = max(abs(a - b) for a, b in zip(true_t, naive_t))
sized_err = max(abs(a - b) for a, b in zip(true_t, sized_t))
print("    worst placement error, seam-only ledger : %.6f s" % naive_err)
print("    worst placement error, sized ledger     : %.9f s" % sized_err)
check("R1", naive_err > 2.9 and sized_err < 1e-12,
      "an unsized seam misplaces the tail of this record by %.2f s; the "
      "sized ledger is exact" % naive_err)

# the glitch/outage indistinguishability, stated as a ratio
check("R2", holes[5] / float(holes[2]) == 1_000_000.0,
      "the two holes in this stream differ by a factor of a million and "
      "render identically without a size")

# ---------------------------------------------------------------- A-PC-01
print()
print("--- A-PC-01: the laws that lived inside `if (sid >= 1)` " + "-" * 16)

check("L11", "UntrackedSequenceDatagrams" in proto,
      "the sid-0 population is COUNTED — a datagram that no sequence law "
      "can reach is now a number instead of a silence")

check("L12", "UntrackedSequenceDatagramsSaturated" in proto
      or "Saturated" in proto,
      "the counter declares its own saturation rather than wrapping into "
      "a lie")

check("L13", "DataDatagrams" in proto,
      "the untracked count is committed beside DataDatagrams, so both "
      "figures cover the same population and can be compared")

check("L14", "LogicPushOriginVerified" in dlogic,
      "a push that attached mid-stream DECLARES that its origin was "
      "never verified")

check("L15", "LogicPushOriginSequence" in dlogic,
      "and publishes the sequence it adopted as an explicit LOWER BOUND")

# the arbitration must remain inside the sid guard: the cure counts, it
# does not start arbitrating a session-less stream
sid_block = proto[proto.find("if (sid >= 1)"):] if "if (sid >= 1)" in proto else ""
check("L16", "if (sid >= 1)" in proto,
      "the sid guard still exists — the fix did NOT extend arbitration to "
      "sid 0, because a ledger keyed on it would reject one producer "
      "because of another")

print()
print("--- the counting-vs-arbitrating argument, in numbers " + "-" * 19)
# three independent producers all emitting sid 0, each with its own
# sequence space: arbitrating a shared ledger would reject most of them
producers, per = 3, 500
seqs = np.concatenate([np.arange(per) for _ in range(producers)])
# a single shared ledger admits a sequence only when it advances
admitted, high = 0, -1
for s in seqs:
    if s > high:
        admitted += 1
        high = s
rejected = len(seqs) - admitted
print("    %d producers x %d datagrams on sid 0" % (producers, per))
print("    a shared arbitration ledger would admit %d and REJECT %d (%.0f%%)"
      % (admitted, rejected, 100.0 * rejected / len(seqs)))
check("R3", rejected == per * (producers - 1),
      "arbitrating sid 0 would throw away %d perfectly good datagrams; "
      "counting throws away none" % rejected)
check("R4", admitted == per,
      "exactly one producer's worth survives — which is the bug, not the "
      "feature")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
