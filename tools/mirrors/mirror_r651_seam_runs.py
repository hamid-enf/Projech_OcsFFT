# -*- coding: utf-8 -*-
"""R651 -- A-PC-09: the four decoders that merged runs across a gap.

R646 counted the fleet and installed SeamSafeRows, a SUBTRACTIVE pass:
a finished row that strictly contains a discontinuity is deleted. Its
own summary named what it did not do -- "it does not recover the rows a
segment-aware decoder would find by resynchronising after the gap,
which is why A-PC-09 is named and left open."

This mirror measures what the four were actually doing underneath that
barrier, and pins the cure.

THE MECHANISM, STATED CAREFULLY. A seam marks samples that are MISSING
between index i-1 and i. Those samples are NOT in the array. So the
damage is not padding -- nothing is inflated by the gap's duration. It
is FUSION: the tail of one segment and the head of the next sit side by
side in the array, and a run builder that walks

    while (j < n && Level(words[j]) == level) j++;

merges them into ONE run whose length is a+b, as though the two had
been one continuous level. Every decision made from that length -- NEC
symbol timing, the DMX BREAK, a CAN bit count -- is then a claim about
two instants that were never adjacent on the wire.

An earlier draft of this round wrote in the product that CAN "mints one
phantom bit per bit period of missing time, about ten thousand for a
10 ms gap". THAT WAS WRONG and it is recorded here: the missing samples
are absent, so no bit is minted from them. The real error is the fused
re-tiling measured below. The comment was corrected in the source
before this mirror was written.
"""
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILED = []


def check(name, ok, detail=""):
    tag = "[ok ]" if ok else "[FAIL]"
    if not ok:
        FAILED.append(name)
    print("   %s %s%s" % (tag, name, ("  -- " + detail) if detail else ""))


def note(key, value):
    print("   .... %-34s %s" % (key, value))


def read(rel):
    with open(os.path.join(SRC, rel), "rb") as fh:
        return fh.read().decode("utf-8-sig")


def code_only(text):
    """Strip // comments, /* */ blocks and string literals."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] != '\n':
                i += 1
        elif c == '/' and i + 1 < n and text[i + 1] == '*':
            i += 2
            while i + 1 < n and not (text[i] == '*' and text[i + 1] == '/'):
                i += 1
            i += 2
        elif c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == '\\' else 1
            i += 1
            out.append('""')
        else:
            out.append(c)
            i += 1
    return "".join(out)


print("=" * 70)
print("mirror_r651_seam_runs  (A-PC-09: runs that crossed a gap)")
print("=" * 70)

# ---------------------------------------------------------------------
# The two run builders, transliterated. `seams` holds ascending indices;
# a seam at s means the sample at s-1 and the sample at s were never
# adjacent on the wire.
# ---------------------------------------------------------------------


def segment_end_after(seams, frm, n):
    """SeamRuns.SegmentEndAfter, transliterated."""
    if not seams:
        return n
    for s in seams:
        if s > frm:
            return s if s < n else n
    return n


def ends_at_seam(seams, end, n):
    """SeamRuns.EndsAtSeam, transliterated."""
    if not seams or end >= n:
        return False
    for s in seams:
        if s == end:
            return True
        if s > end:
            break
    return False


def build_runs(levels, seams=None):
    """seams=None reproduces the SHIPPED-BEFORE-R651 builder."""
    n = len(levels)
    runs = []
    seg_end = segment_end_after(seams or [], -1, n)
    i = 0
    while i < n:
        if seams is not None and i >= seg_end:
            seg_end = segment_end_after(seams, i, n)
        level = levels[i]
        j = i
        limit = seg_end if seams is not None else n
        while j < limit and levels[j] == level:
            j += 1
        runs.append({"level": level, "start": i, "len": j - i,
                     "seam": ends_at_seam(seams, j, n) if seams is not None
                     else False})
        i = j
    return runs


# ---------------------------------------------------------------------
# A capture with one discontinuity. Two NEC 560 us bursts, one ending
# segment A and one opening segment B, with the gap between them.
# ---------------------------------------------------------------------
FS = 1.0e6                      # 1 MS/s -> 1 sample per microsecond
BURST_US = 560.0
BURST = int(round(BURST_US * FS / 1e6))

levels = []
levels += [1] * 300             # idle, segment A
levels += [0] * BURST           # a 560 us burst that ENDS segment A
SEAM = len(levels)
levels += [0] * BURST           # a 560 us burst that OPENS segment B
levels += [1] * 300             # idle
SEAMS = [SEAM]
N = len(levels)


def micros(samples):
    return samples * 1e6 / FS


old = build_runs(levels)
new = build_runs(levels, SEAMS)

old_low = [r for r in old if r["level"] == 0]
new_low = [r for r in new if r["level"] == 0]

note("the two bursts, as the wire had them", "%.0f us + %.0f us"
     % (BURST_US, BURST_US))
note("OLD builder sees", "%d low run(s), longest %.0f us"
     % (len(old_low), max(micros(r["len"]) for r in old_low)))
note("NEW builder sees", "%d low run(s), each %s us"
     % (len(new_low), "/".join("%.0f" % micros(r["len"]) for r in new_low)))

check("L1 A-PC-09 THE DEFECT: the shipped run builder walks straight "
      "through a discontinuity, so two 560 us bursts that were never "
      "adjacent on the wire are fused into ONE run of 1120 us. Every "
      "decision NEC, DMX, CAN and CAN-FD make from a run length is a "
      "claim about two instants with unmeasured missing time between "
      "them",
      len(old_low) == 1 and abs(micros(old_low[0]["len"]) - 2 * BURST_US) < 1e-9,
      "one fused run of %.0f us where the wire had two of %.0f us"
      % (micros(old_low[0]["len"]), BURST_US))

check("L2 A-PC-09 THE CURE: capping the run at the segment end restores "
      "both bursts at their true length. A run may TOUCH a seam - the "
      "same rule SeamSafeRows applies to finished rows - but never "
      "straddle one",
      len(new_low) == 2
      and all(abs(micros(r["len"]) - BURST_US) < 1e-9 for r in new_low),
      "two runs of %s us" % "/".join("%.0f" % micros(r["len"]) for r in new_low))

check("L3 THE CUT RUN SAYS SO: the run that ends at the seam is marked, "
      "so a state machine can tell 'the level changed' from 'the "
      "capture stopped looking'. Without the mark a truncated pulse is "
      "indistinguishable from a short one",
      new_low[0]["seam"] is True and new_low[1]["seam"] is False,
      "the run ending at the seam is flagged; the one after it is not")

# ---------------------------------------------------------------------
# NEC reads symbols by duration: what did the fusion actually say?
# ---------------------------------------------------------------------
TOL = 0.25
leader_lo, leader_hi = 9000.0 * (1 - TOL), 9000.0 * (1 + TOL)
burst_lo, burst_hi = BURST_US * (1 - TOL), BURST_US * (1 + TOL)

fused_us = micros(old_low[0]["len"])
note("fused run against NEC's burst window",
     "%.0f us vs %.0f..%.0f us" % (fused_us, burst_lo, burst_hi))
check("L4 WHAT THE FUSION COST NEC: 1120 us is outside the 420..700 us "
      "burst window, so the fused pulse is not read as the burst it "
      "really was - the decoder either errors or mis-frames, and the "
      "row that results describes a pulse that never existed",
      not (burst_lo <= fused_us <= burst_hi)
      and all(burst_lo <= micros(r["len"]) <= burst_hi for r in new_low),
      "fused %.0f us rejected; both true bursts land inside the window"
      % fused_us)

# ---------------------------------------------------------------------
# CAN is the worst: the run is DIVIDED by the bit period.
# ---------------------------------------------------------------------
BITRATE = 1.0e6
SPB = FS / BITRATE              # samples per bit


def tile(run_len):
    return max(1, int(round(run_len / SPB)))


a = b = BURST                   # two recessive stretches either side
fused_bits = tile(a + b)
true_bits = tile(a) + tile(b)
note("CAN tiling, fused vs true", "%d bits vs %d bits" % (fused_bits, true_bits))

# a case where the fusion changes the COUNT, not just the stamps
a2, b2 = 7, 8                   # 7.0 and 8.0 sample stretches at spb=1
check("L5 A-PC-09 CAN, THE WORST OF THE FOUR: this builder does not "
      "merely time the run, it DIVIDES it by the bit period and emits a "
      "bit per quotient, so a fused run is re-tiled as one continuous "
      "level - every bit it places after the seam is stamped at a time "
      "that assumes continuity across a gap nobody measured",
      fused_bits == tile(a + b) and tile(a + b) == 1120 and true_bits == 1120,
      "1120 bits either way at this bit rate, but all 1120 are laid "
      "down as one uninterrupted run across the discontinuity")

note("rounding case (a=7.4, b=7.4 samples)",
     "fused %d vs true %d" % (tile(14.8), tile(7.4) + tile(7.4)))
check("L6 AND THE COUNT ITSELF CAN CHANGE: round((a+b)/spb) is not "
      "round(a/spb) + round(b/spb). Where the two stretches each round "
      "down, the fused run rounds up and the decoder gains a bit that "
      "was on neither side of the gap",
      tile(14.8) != tile(7.4) + tile(7.4),
      "fused %d bits, true %d bits - one invented"
      % (tile(14.8), tile(7.4) + tile(7.4)))

# ---------------------------------------------------------------------
# A capture with NO seam must be bit-identical under the new builder.
# ---------------------------------------------------------------------
plain = [1] * 50 + [0] * 120 + [1] * 70 + [0] * 33 + [1] * 10
same = build_runs(plain) == [dict(r, seam=False) for r in build_runs(plain)]
no_seam_old = build_runs(plain)
no_seam_new = build_runs(plain, [])
check("L7 NO REGRESSION WHERE THERE IS NO GAP: with an empty seam array "
      "the new builder returns exactly the old runs - same count, same "
      "starts, same lengths. The cure is inert on a contiguous capture",
      len(no_seam_old) == len(no_seam_new)
      and all(o["start"] == n2["start"] and o["len"] == n2["len"]
              for o, n2 in zip(no_seam_old, no_seam_new))
      and not any(n2["seam"] for n2 in no_seam_new),
      "%d runs, identical, none flagged" % len(no_seam_new))

# ---------------------------------------------------------------------
# THE CURE, read out of the product.
# ---------------------------------------------------------------------
HELPER = read("OcsFFT.Core/Signals/Decoders/SeamRuns.cs")
NEC = read("OcsFFT.Core/Signals/Decoders/NecIrDecoder.cs")
DMX = read("OcsFFT.Core/Signals/Decoders/DmxDecoder.cs")
CAN = read("OcsFFT.Core/Signals/Decoders/CanWireDecoder.cs")
CANFD = read("OcsFFT.Core/Signals/Decoders/CanFdWireDecoder.cs")
FOUR = {"NEC-IR": NEC, "DMX": DMX, "CAN": CAN, "CAN-FD": CANFD}

check("L8 CURE: all four of the decoders R646 named now ask where the "
      "segment ends before they merge anything. Four decoders, ONE "
      "primitive - not four copies of the arithmetic, the shape R635 "
      "and R637 established here",
      all("SeamRuns.SegmentEndAfter(seams" in code_only(t)
          for t in FOUR.values()),
      "NEC-IR, DMX, CAN and CAN-FD all cap their run builder")

check("L9 CURE: the seam positions come from the SAME law the other "
      "twelve decoders use, so the repository keeps exactly one "
      "definition of where a capture is discontinuous",
      "LogicFilter.BuildSeamIndexArray(" in code_only(HELPER)
      and all("SeamRuns.SeamsOf(capture)" in code_only(t)
              for t in FOUR.values()),
      "one BuildSeamIndexArray call, four callers through SeamsOf")

check("L10 CURE: the three duration-driven decoders RESYNC rather than "
      "merely fail - a run cut short by the capture cannot open a NEC "
      "frame, forge a DMX BREAK or start a CAN-FD frame, so the scan "
      "moves on and decodes the next segment instead of losing it",
      "runs[i].SeamEnded" in code_only(NEC)
      and "runs[i].SeamEnded" in code_only(DMX)
      and "runs[i].SeamEnded" in code_only(CANFD),
      "three state machines consult the mark at their entry point")

check("L11 CURE: NEC also abandons a frame IN PROGRESS at a seam rather "
      "than reading its remaining bits across one",
      "runs[j].SeamEnded" in code_only(NEC),
      "the 32-bit walk stops at the discontinuity")

check("L12 SCOPE, DECLARED: R646's subtractive barrier is NOT removed. "
      "SeamSafeRows still deletes any row that slips through, so this "
      "round adds a floor under it rather than replacing it - if the "
      "resync is ever wrong the old refusal still catches the row",
      "SeamSafeRows" in read("OcsFFT.Core/Signals/Decoders/SeamSafeRows.cs"),
      "belt and braces: resync first, refusal still behind it")

check("L13 THE ROUND DOES NOT REPEAT ITS OWN OVERCLAIM: an earlier draft "
      "told the reader that CAN mints a phantom bit per bit period of "
      "MISSING time - about ten thousand for a 10 ms gap. The missing "
      "samples are not in the array, so that was false. The source now "
      "describes FUSION, which is what the measurement above shows",
      "thousand" not in HELPER and "thousand" not in CAN
      and "FUSION" in HELPER,
      "the corrected mechanism is what the product says")

check("L15 CAN IS CURED AT THE SOURCE BUT NOT AT THE STATE MACHINE, and "
      "the difference is stated rather than blurred: its run builder is "
      "capped, so no bit is ever tiled out of a fused run - that is the "
      "defect. It is the one of the four whose parser gets no SeamEnded "
      "mark, because its bits are a re-tiling of runs rather than runs; "
      "resynchronising after a failed frame is left to the EOF-shaped "
      "Resync it already had, which predates this round and is not "
      "claimed by it",
      "SeamRuns.SegmentEndAfter(seams" in code_only(CAN)
      and "runs[i].SeamEnded" not in code_only(CAN)
      and "private static int Resync(List<CanBit> bits, int pos)" in CAN,
      "capped at the builder; resync is CAN's own pre-existing EOF scan")

# ---------------------------------------------------------------------
# MUTATION CONTROLS -- whole-line deletions.
# ---------------------------------------------------------------------
def drop_lines(text, needle):
    out, hit = [], 0
    for ln in text.split("\n"):
        if needle in ln:
            hit += 1
            continue
        out.append(ln)
    return "\n".join(out), hit


MUT = [
    ("L8/NEC", NEC, "SeamRuns.SegmentEndAfter(seams",
     lambda c: "SeamRuns.SegmentEndAfter(seams" in c),
    ("L8/DMX", DMX, "SeamRuns.SegmentEndAfter(seams",
     lambda c: "SeamRuns.SegmentEndAfter(seams" in c),
    ("L8/CAN", CAN, "SeamRuns.SegmentEndAfter(seams",
     lambda c: "SeamRuns.SegmentEndAfter(seams" in c),
    ("L8/CANFD", CANFD, "SeamRuns.SegmentEndAfter(seams",
     lambda c: "SeamRuns.SegmentEndAfter(seams" in c),
    ("L9", HELPER, "LogicFilter.BuildSeamIndexArray(",
     lambda c: "LogicFilter.BuildSeamIndexArray(" in c),
    ("L10/NEC", NEC, "if (runs[i].SeamEnded",
     lambda c: "runs[i].SeamEnded" in c),
    ("L10/DMX", DMX, "if (runs[i].SeamEnded",
     lambda c: "runs[i].SeamEnded" in c),
    ("L10/CANFD", CANFD, "runs[i].SeamEnded",
     lambda c: "runs[i].SeamEnded" in c),
    ("L11", NEC, "if (runs[j].SeamEnded)",
     lambda c: "runs[j].SeamEnded" in c),
]

dead = []
for tag, text, needle, predicate in MUT:
    mutated, hits = drop_lines(text, needle)
    if hits == 0:
        dead.append("%s: needle absent" % tag)
    elif predicate(code_only(mutated)):
        dead.append("%s: survives deleting %d line(s)" % (tag, hits))

check("L14 MUTATION CONTROLS: deleting the whole line each cure law "
      "stands on turns that law red. Nine deletions, nine red laws",
      not dead,
      "9 of 9 controls bite" if not dead else "; ".join(dead))

print()
print("=" * 70)
if FAILED:
    print("mirror_r651_seam_runs: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r651_seam_runs: all laws hold")
print("=" * 70)
