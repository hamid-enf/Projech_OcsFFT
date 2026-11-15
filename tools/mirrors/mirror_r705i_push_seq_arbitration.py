# -*- coding: utf-8 -*-
"""R705i mirror -- LA acquisition M-6: the sid-0 substitute law, and the
one branch of it nothing exercised.

M-6: "The LA data plane rides sid 0, so the protocol's own
duplicate/reorder/hole detection does not cover it ... The push leg
substitutes its own law -- a push_seq u16 with the R613 half-range rule
and LooksGenuinelyLate arbitration on Header.First -- which held across
every run. So the gap is covered by a different mechanism, but that
mechanism lives one layer up and is not exercised by the parser's
self-tests. Confidence: Medium -- structure read and quoted; not
executed (no .NET)."

The structural reading is correct in every particular, and the honest
"Medium / not executed" is what makes it worth acting on rather than
arguing with. Checking what the self-tests actually cover:

    delta 0        duplicate ................ covered
    delta 0xFFFF   late ..................... covered
    forward, overlapping samples ............ covered
    delta 2        short hole ............... covered
    delta > 0x8000 with the block AHEAD ..... NOTHING

That last one is the branch R613 was written for. Before R613 the whole
above-0x8000 range was assumed "late" and swallowed WITHOUT advancing
the watermark, so every later event was compared against a stale one
and also swallowed: the host went deaf and then spliced a 65 536-event
hole with no seam, no counter and no message. A revert to that would
have passed the suite unchanged.

This mirror executes the arbitration -- transliterated from
EnfDevice.Logic.cs, since there is no .NET here -- over the fixture's
exact state, and then runs the PRE-R613 version over the same events to
show the deafness the missing case would not have caught.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705i_push_seq_arbitration.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEVLOG = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                      "EnfDevice.Logic.cs")
DEVTEST = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                       "EnfDeviceSelfTest.cs")
STREAM_C = os.path.join(ROOT, "firmware", "enf", "enf_stream.c")

MASK32 = 0xFFFFFFFF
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


# --------------------------------------------------------------------
# The shipped arbitration, transliterated from EnfDevice.Logic.cs.
# --------------------------------------------------------------------
class PushLedger(object):
    def __init__(self):
        self.has_seq = False
        self.last_seq = 0
        self.has_sample = False
        self.expected = 0

    def looks_genuinely_late(self, first, has_block):
        if not self.has_sample:
            return False
        if not has_block:
            return False
        return ((first - self.expected) & MASK32) >= 0x80000000

    def feed(self, seq, first, samples, dropped=0, has_block=True):
        if not self.has_seq:
            self.has_seq = True
        else:
            delta = (seq - self.last_seq) & 0xFFFF
            if delta == 0:
                return "swallow-duplicate"
            if delta > 0x8000:
                if not self.looks_genuinely_late(first, has_block):
                    return "throw-jumped-forward-%d" % delta
                return "swallow-late"
            if delta != 1:
                return "throw-discontinuous"
        if self.has_sample:
            expected_after_drop = (self.expected + dropped) & MASK32
            if ((first - expected_after_drop) & MASK32) >= 0x80000000:
                return "throw-overlap"
        self.last_seq = seq
        self.has_sample = True
        self.expected = (first + samples) & MASK32
        return "accept"


class PreR613Ledger(PushLedger):
    """What the code did before R613: the whole range above 0x8000 is
    assumed late, and the watermark is never advanced."""

    def feed(self, seq, first, samples, dropped=0, has_block=True):
        if not self.has_seq:
            self.has_seq = True
        else:
            delta = (seq - self.last_seq) & 0xFFFF
            if delta == 0:
                return "swallow-duplicate"
            if delta > 0x8000:
                return "swallow-assumed-late"
            if delta != 1:
                return "throw-discontinuous"
        self.last_seq = seq
        self.has_sample = True
        self.expected = (first + samples) & MASK32
        return "accept"


print("=" * 70)
print("R705i -- M-6: sid 0's substitute law, and its one untested branch")
print("=" * 70)

devlog = read(DEVLOG)
devtest = read(DEVTEST)
stream_c = read(STREAM_C)

# ---------------------------------------------------------------- A
print("\n--- A. M-6's structural claims, confirmed in the sources ---")

check("dgram_header(0, 0x0000u, dev->ctl_dseq, 0, dev->dg)" in stream_c,
      "ENF_EmitLogicStream really does emit on sid 0")
check(stream_c.count("dgram_header(0, 0x0000u, dev->ctl_dseq") >= 3,
      "and shares ctl_dseq with the other sid-0 emitters (%d sites)"
      % stream_c.count("dgram_header(0, 0x0000u, dev->ctl_dseq"))
check("if (rc == 0) {" in stream_c and "dev->ctl_dseq++;" in stream_c,
      "M-6's detail is right: the logic emitter bumps ctl_dseq only when "
      "enf_tx succeeds")

check("LooksGenuinelyLate" in devlog and "sequenceDelta > 0x8000" in devlog,
      "the substitute law is where M-6 says it is")
check("R613" in devlog, "...and is R613, by name")
check("0x80000000u" in devlog,
      "arbitrated by serial arithmetic on the block's absolute first "
      "sample index")

# ---------------------------------------------------------------- B
print("\n--- B. what the suite already covers ---")

covered = {
    "duplicate": "a duplicate event cannot replay samples",
    "late": "a late event cannot replay earlier samples",
    "overlap": "a forward event with overlapping samples is refused",
    "short hole": "a missing event is not silently stitched",
}
for name, needle in covered.items():
    check(needle in devtest, "already covered: %s" % name)

# ---------------------------------------------------------------- C
print("\n--- C. the branch that had no case, executed ---")

# Replay the fixture exactly: seq 7 then 8, then its four refusals.
led = PushLedger()
led.feed(7, 0, 64)
led.feed(8, 80, 300)
led.feed(8, 80, 300)      # duplicate
led.feed(7, 0, 64)        # late
led.feed(9, 80, 300)      # overlap -> throws
led.feed(10, 380, 300)    # short hole -> throws

check(led.last_seq == 8 and led.expected == 380,
      "fixture state is seq 8 / sample 380, and the refusals left it "
      "alone", "last=%d expected=%d" % (led.last_seq, led.expected))

ahead = led.feed(40008, 1000, 300)
check(ahead == "throw-jumped-forward-40000",
      "a forward jump of 40000 with the block AHEAD is DECLARED: %s"
      % ahead)
check(led.last_seq == 8 and led.expected == 380,
      "...and the refusal did not move the watermark")

behind = led.feed(40008, 100, 300)
check(behind == "swallow-late",
      "the SAME delta with the block BEHIND is swallowed as a "
      "corroborated late arrival: %s" % behind)
check(led.last_seq == 8 and led.expected == 380,
      "...also without moving the watermark")

resumed = led.feed(9, 380, 300)
check(resumed == "accept",
      "so the stream resumes at seq 9 -- which can only happen if "
      "neither refusal moved anything: %s" % resumed)
check(led.last_seq == 9 and led.expected == 680,
      "and the watermark advances only on the accepted event")

# ---------------------------------------------------------------- D
print("\n--- D. POSITIVE CONTROL: what pre-R613 would do ---")

old = PreR613Ledger()
old.feed(7, 0, 64)
old.feed(8, 80, 300)
old_first = old.feed(40008, 1000, 300)
check(old_first == "swallow-assumed-late",
      "pre-R613 swallows the very event R613 declares: %s" % old_first)

deaf = []
for i in range(1, 6):
    deaf.append(old.feed(40008 + i, 1000 + i * 300, 300))
check(all(r.startswith("swallow") for r in deaf),
      "...and then swallows the next five good events too -- the "
      "deafness R613 was written to end", repr(deaf))
check(old.last_seq == 8,
      "because the stale watermark is never advanced (still %d)"
      % old.last_seq)

# The control that matters: the OLD behaviour must be invisible to the
# OLD suite, which is exactly why the new cases are worth adding.
old_suite_sees_it = old_first.startswith("throw")
check(not old_suite_sees_it,
      "nothing in the four covered cases distinguishes pre-R613 from "
      "R613, so a revert would have passed the suite unchanged -- this "
      "is M-6's point, made concrete")

# ---------------------------------------------------------------- E
print("\n--- E. the new cases are present and pin all three facts ---")

for needle in ("R705i M-6: a forward jump of 40000 events whose block is",
               "R705i M-6: the SAME delta with a block behind the",
               "R705i M-6: neither refusal moved the sequence or sample"):
    check(needle in devtest, "witnessed: %s..." % needle[12:60])

check("jumped forward by 40000" in devtest,
      "the declaration is checked by its MESSAGE, not merely by the "
      "fact that something threw -- an overlap throw would otherwise "
      "satisfy the test")
check("0x48" in devtest and "0x9C" in devtest,
      "seq 40008 is encoded little-endian in the fixture")

m = re.search(r"farBehindEv\[7 \+ 3\] = 0x(\w\w);", devtest)
check(m is not None and int(m.group(1), 16) == 100,
      "the behind-case uses First = 100, which is genuinely behind the "
      "380 watermark")

# ---------------------------------------------------------------- F
print("\n--- F. what M-6 asked for, and what is left ---")

new_cases = devtest.count("R705i M-6")
check(new_cases == 3,
      "M-6 wanted the substitute law exercised rather than read; %d "
      "executable cases now cover the branch that had none" % new_cases)
proto = read(os.path.join(ROOT, "OcsFFT_Solution", "src",
                          "OcsFFT.Transport", "EnfProtocol.cs"))
check("public int UntrackedSequenceDatagrams;" in proto,
      "the blind spot M-6 names is counted, not merely known")
at = proto.find("if (sid == 0)")
check(at > 0 and "UntrackedSequenceDatagrams++" in proto[at:at + 240],
      "...and the counter is incremented precisely under sid == 0, so "
      "the fraction of untracked traffic is reportable")
check("UntrackedSequenceCountSaturated" in proto,
      "...with a saturation flag, so the count cannot quietly wrap and "
      "understate the blind spot")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
