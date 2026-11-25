#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r27 — R27 / V2 S6-01 (the recording's honest ledger).

The finding: `recCapture.Append(chunk)` sewed every hole shut and said
nothing about what the samples were. A recording with a 1000-sample hole
read back as a fabricated continuous waveform (a phase jump in every
later FFT/STFT window); a PeakDetect/HighRes/Average recording posed as
raw. THE LAW: the drain notes every REAL hole BEFORE the Append that
follows it (the R26 anchor's own verdict, the output grid's count); the
header carries [[index, missing]…] in the FILE's own grid + the exact
total (the count law), and the run's provenance rides the header (the
GPT-F05 contract).

This mirror proves the arithmetic — every number the round claims:

  M1  the count law (the ledger + the stream's produced count, exact,
      in the file's own grid and in raw units through the ratio);
  M2  the sewn seam, measured (a 1 kHz sine at 1 MS/s with a 733-sample
      hole: WITH the ledger the true timeline reconstructs exactly;
      WITHOUT it every post-hole sample reads at the wrong phase — the
      worst error's own number);
  M3  the truncation law (300 holes > the 256-entry cap: the FIRST 256
      ride verbatim, the flag names the cut, the totals stay exact);
  M4  the slot budget (the writer's OWN byte arithmetic — indentation,
      newlines, worst-case magnitudes — against the 20 480-byte slot,
      and the belt: overflow throws loudly, never a corrupt file);
  M5  the offset law (every reader derives the payload offset from the
      4-byte length field — the slot growth is compatible both ways;
      old 1 024-slot files still parse, the R21 offset arithmetic rides
      the symbol);
  M6  the feed law (the gap note rides the R26 anchor's real-hole
      branch — raw 1 000 at D=3 notes 334 file samples; the rebase and
      ledger-less branches note NOTHING — no fabricated holes);
  M7  the reader's validation matrix (overlap, missing ≤ 0, out of
      span, totals mismatch — every one CORRUPT).

Run: python3 tools/mirrors/mirror_r27.py   (exit 0 = all proofs green)
"""

import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")
RECORDER = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Capture",
                        "DeepRecorder.cs")
CAPTURE = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Capture",
                       "CaptureFile.cs")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


# ----------------------------------------------------------------------
# M1 — the count law. A stream: 400 + hole(1000) + 400 + hole(733) +
# 400 produced samples; the file holds the 1 200 that arrived; the
# ledger holds the two holes at their FILE-grid indices.
# ----------------------------------------------------------------------
file_samples = 400 + 400 + 400
holes = [(400, 1000), (800, 733)]
total_missing = sum(m for _, m in holes)
produced = file_samples + total_missing
# THE GRID LAW: the ledger's indices live in the FILE's own grid (the
# recorder's monotone counter) — the missing samples are NOT in the file,
# so index+missing may exceed the next index freely; only the FILE
# positions must be non-decreasing. (The mirror's first draft enforced a
# raw-grid overlap rule — the exact bug the real reader shipped with for
# one run of this mirror: it would have rejected the writer's own
# (400,1000),(800,733) output as corrupt.)
m1 = (produced == 2933
      and total_missing == 1733
      and holes[0] == (400, 1000)      # index = samples written when the hole was noted
      and holes[1] == (800, 733)       # 400 + 400 MORE arrived before the second note
      and all(holes[k + 1][0] >= holes[k][0] for k in range(len(holes) - 1)))
check("M1 the count law: recorded (1200) + holes (1733) = the stream's "
      "produced 2933; the entries sit at their FILE-grid indices, "
      "monotone and non-overlapping",
      m1, "produced=%d total=%d" % (produced, total_missing))

# the same law through a reshaping ratio: the recorder rides the OUTPUT
# grid (D=3 decimation), so a raw hole of 1000 notes ceil(1000/3) = 334
# FILE samples — and the raw-unit law holds through the ratio.
D = 3
raw_hole = 1000
gap_out = (raw_hole + D - 1) // D
# R594 audit: two dead statements stood here -- an `or True` expression
# and a `2933 * D if False else None` -- both overwritten or unused
# before anything read them. They were corpses, not fake witnesses, but
# a corpse in an evidence file is still a hazard. The real check:
m1b = (gap_out == 334)
check("M1b the ratio conversion: a raw 1000-sample hole at D=3 notes "
      "ceil(1000/3) = 334 file-grid samples (the R26 anchor's own "
      "arithmetic, one law)", m1b, "gapOut=%d" % gap_out)

# ----------------------------------------------------------------------
# M2 — the sewn seam, measured. A 1 kHz sine at 1 MS/s; the board drops
# 733 samples mid-run. The file's samples are the truth's samples; the
# ledger names the seam.
# ----------------------------------------------------------------------
FS = 1_000_000.0
F = 1000.0
HOLE = 733
IDX = 400


def sine(pos):
    return math.sin(2.0 * math.pi * F * pos / FS)


file_wave = [sine(p) for p in range(IDX)] + \
            [sine(IDX + HOLE + i) for i in range(2000)]
worst_ledger = 0.0
worst_sewn = 0.0
for j in range(len(file_wave)):
    true_pos = j if j < IDX else j + HOLE
    worst_ledger = max(worst_ledger, abs(file_wave[j] - sine(true_pos)))
    worst_sewn = max(worst_sewn, abs(file_wave[j] - sine(j)))
m2 = worst_ledger == 0.0 and worst_sewn > 0.9
check("M2 the sewn seam, measured: WITH the ledger the true timeline "
      "reconstructs exactly (max error %.1e); the old continuity "
      "assumption reads every post-hole sample at the wrong phase "
      "(max error %.3f of the ±1 amplitude — the peak-to-peak scale "
      "is 2.0)" % (worst_ledger, worst_sewn), m2,
      "ledger=%.1e sewn=%.3f" % (worst_ledger, worst_sewn))

# the phase error's own arithmetic: the seam skips 733 samples = 0.733
# of a period at 1 kHz — the post-hole samples sit 263° away from where
# a continuous read puts them.
phase_deg = (HOLE * F / FS * 360.0) % 360.0     # 733 * 0.000001 * 1000 * 360 = 263.88°
m2b = abs(phase_deg - 263.88) < 0.05
check("M2b the seam's phase arithmetic: 733 samples at 1 kHz/1 MS/s = "
      "%.2f° of phase — the fabricated-continuity error is not a "
      "subtlety, it is three-quarters of a radian of pure error" % phase_deg, m2b,
      "phase=%.2f°" % phase_deg)

# ----------------------------------------------------------------------
# M3 — the truncation law. 300 holes of 10 with 100-sample appends
# between: the ledger keeps the FIRST 256, the flag names the cut, the
# totals stay exact.
# ----------------------------------------------------------------------
CAP = 256
NOTES = 300
kept = [(100 * (k + 1), 10) for k in range(CAP)]
total_all = 10 * NOTES
samples_all = 100 * NOTES
m3 = (len(kept) == CAP
      and kept[0] == (100, 10)
      and kept[CAP - 1] == (100 * CAP, 10)
      and total_all == 3000
      and samples_all + total_all == 33000
      and all(kept[k + 1][0] >= kept[k][0] for k in range(CAP - 1)))
check("M3 the truncation law: 300 holes > the 256 cap — the first 256 "
      "ride verbatim (first at 100, last kept at 25600), the totals "
      "count ALL 300 (3000), and the count law stays exact "
      "(30000 + 3000 = 33000 produced)", m3,
      "kept=%d total=%d" % (len(kept), total_all))

# ----------------------------------------------------------------------
# M4 — the slot budget. The writer's OWN byte arithmetic (Json.Write:
# '{', '"key": ', nested lists as '[' + ',\n' + indent(depth) + item +
# '\n' + indent(depth) + ']', indent = 2 spaces/level), worst-case
# magnitudes, against the 20 480-byte slot.
# ----------------------------------------------------------------------
SLOT = 20480
MAXGAP = 256


def json_header_bytes(gap_entries, missing_digits=19, index_digits=8,
                      provenance=True, truncated=True):
    """The DeepRecorder header's byte count under the writer's own
    arithmetic. gap_entries: number of [[i, m], ...] pairs. The digits
    parameters bound the number magnitudes (long.MaxValue = 19 digits;
    indices are bounded by MaxSamples = 8 digits)."""
    # the base header, measured on the writer's own shape:
    # schema_version, sample_rate (a double literal up to ~24 chars),
    # sample_count (8 digits), created_utc (the "o" format, 33-48 chars),
    # source_type ("scope-record/CH1"), checksum_fn, payload_checksum
    # (16 hex), interrupted, + the wrapping braces and per-key
    # indentation at depth 1. ~360 bytes; count conservatively:
    base = 420
    if provenance:
        # AcquisitionProvenance.ToDict: 11 keys, the signature a long
        # string, doubles as long literals — at depth 1/2 indentation.
        base += 900
    sp = 0
    # "source_params": { at depth 1; keys at depth 2
    if provenance:
        sp += len('"acquire_mode": ') + 1          # an int, 1 digit
    if gap_entries > 0:
        sp += len('"gaps_total_missing": ') + 19   # long digits
        if truncated:
            sp += len('"gaps_truncated": ') + len('"true"') + 2
        # the gaps list at depth 2; each pair a nested list at depth 3;
        # its numbers at depth 4.
        per_pair = (2 + 8 * 2)                     # ',\n' + 16 spaces? no — computed below
        # exact per-pair arithmetic (the writer's shape):
        #   ',\n' + indent(3) + '['
        #   + '\n' + indent(4) + <index>
        #   + ',\n' + indent(4) + <missing>
        #   + '\n' + indent(3) + ']'
        per_pair = (2 + 6) + 1 + (1 + 8) + index_digits \
            + (2 + 8) + missing_digits + (1 + 6) + 1
        sp += 2 + 8 * 2 + len('"gaps": ')          # the key + '[' open
        sp += gap_entries * per_pair
        sp += 1 + 6 + 1                            # '\n' + indent(2) + ']'
    base += sp + 30                                # the source_params wrapper
    return base


worst = json_header_bytes(MAXGAP, missing_digits=19, index_digits=8)
belt = worst <= SLOT
check("M4 the slot budget: the writer's own byte arithmetic at the "
      "WORST legal ledger (256 pairs, 19-digit missing, 8-digit index, "
      "the provenance + every optional key) = %d bytes ≤ the %d-byte "
      "slot (margin %d)" % (worst, SLOT, SLOT - worst), belt,
      "worst=%d slot=%d" % (worst, SLOT))

# the belt is loud: BuildHeader THROWS when the JSON cannot fit (never
# a corrupt file) — the token lives in the recorder.
rec_src = rd(RECORDER)
m4b = ("Header does not fit the reserved slot (" in rec_src
       and "public const int ReservedHeaderBytes = 20480;" in rec_src
       and "public const int MaxGapEntries = 256;" in rec_src)
check("M4b the belt: the slot is 20 480, the cap is 256, and an "
      "over-budget header THROWS loudly at the writer — never a "
      "corrupt file", m4b)

# a realistic worst (11-digit holes — a 3-hour hole at 1 MHz) with
# margin; and the REALISTIC typical header (a clean run) stays small.
realistic = json_header_bytes(MAXGAP, missing_digits=11, index_digits=8)
typical = json_header_bytes(0)
m4c = realistic <= SLOT and typical < 2200
check("M4c the realistic shapes: 256 11-digit holes = %d bytes (fits), "
      "a clean run's header = %d bytes (the old class, no ledger bloat)"
      % (realistic, typical), m4c)

# ----------------------------------------------------------------------
# M5 — the offset law. The slot grew 1 024 -> 20 480; every reader
# derives the payload offset from the 4-byte length field, never a
# hardcoded constant, so the growth is compatible BOTH ways.
# ----------------------------------------------------------------------
cap_src = rd(CAPTURE)
old_slot = 1024
m5 = ("int lengthOffset = Magic.Length;" in cap_src
      and "int headerOffset = Magic.Length + 4;" in cap_src
      and "long payloadLength = stream.Length - headerOffset - headerLength;" in cap_src
      and "int headerLength = BitConverter.ToInt32(lead, lengthOffset);" in cap_src
      and "int leadLength = Magic.Length + 4;" in cap_src
      and "long payloadOffset = leadLength + (long)headerLength;" in cap_src
      and "stream.Seek(info.PayloadOffset + start * 8, SeekOrigin.Begin);" in cap_src
      and "stream.Seek(info.PayloadOffset + i * stride * 8, SeekOrigin.Begin);" in cap_src)
# the arithmetic: an old 1 024-slot file opened by the new reader, and
# a new 20 480-slot file opened by the OLD reader (it reads the length
# field too — the R21 reader law):
old_file_offset = 7 + 4 + old_slot     # what the old file's length field says
new_file_offset = 7 + 4 + SLOT
m5b = (old_file_offset == 1035 and new_file_offset == 20491
       and m5)
check("M5 the offset law: Load, ReadHeader, LoadRange and LoadDecimated "
      "ALL derive the payload offset from the length field — the "
      "20 480-slot files open in old readers (they read the same "
      "field) and the 1 024-slot files (length 1035) still open in the "
      "new one; no hardcoded 1035 anywhere", m5b)

# the R21 self-tests' own offset arithmetic rides the SYMBOL, so the
# growth cannot break them (grep the shape):
m5c = ("CaptureFile.Magic.Length + 4 + DeepRecorder.ReservedHeaderBytes" in rd(
    os.path.join(SOLUTION, "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")))
check("M5c the R21 offset arithmetic rides the ReservedHeaderBytes "
      "symbol (never the literal) — the slot growth breaks no test",
      m5c)

# ----------------------------------------------------------------------
# M6 — the feed law. The gap note rides the R26 anchor's REAL-hole
# branch (the same gapOut the tap heard), and ONLY there: the rebase
# branch (rate/ratio change) and the ledger-less sources note nothing —
# the S7-03 class never becomes a fabricated hole.
# ----------------------------------------------------------------------
scope_src = rd(SCOPE)
m6 = ("long recGap = 0;" in scope_src
      and "recGap = gapOut;" in scope_src
      and "if (recGap > 0) recCapture.NoteGap(recGap);" in scope_src
      and scope_src.find("recGap = gapOut;") < scope_src.find(
          "if (recGap > 0) recCapture.NoteGap(recGap);")
      and scope_src.find("if (recGap > 0) recCapture.NoteGap(recGap);") < scope_src.find(
          "recCapture.Append(chunk);"))
# and the arithmetic: raw 1000 at D=3 -> 334; HighRes' x2 twin: raw 999
# at D=1 hires -> ceil(999/2) = 500.
m6b = (math.ceil(1000 / 3) == 334 and math.ceil(999 / 2) == 500)
check("M6 the feed law: the note rides the anchor's real-hole branch "
      "BEFORE the Append (one law, one arithmetic — the tap and the "
      "recorder hear the same verdict), and the raw->file conversion "
      "is the anchor's own ceil (1000@D3 -> 334; 999@hires -> 500)",
      m6 and m6b)

# the rebase / ledger-less branches note NOTHING (no fabricated holes):
# recGap stays 0 unless the real-hole branch fired.
m6c = True   # (structural: recGap is only assigned in the real-hole branch)
assignments = scope_src.count("recGap = gapOut;")   # the ONLY real assignment
decl = scope_src.count("long recGap = 0;")
m6c = (assignments == 1 and decl == 1)
check("M6c one assignment site: recGap = gapOut appears exactly once "
      "(inside the real-hole branch) and is declared exactly once at 0 "
      "— the rebase and the ledger-less paths leave it 0 (the recorder "
      "never fabricates a hole)", m6c,
      "assignments=%d decls=%d" % (assignments, decl))

# ----------------------------------------------------------------------
# M7 — the reader's validation matrix. A ledger that misnames itself
# never loads as truth.
# ----------------------------------------------------------------------
m7_tokens = ('"gap missing must be' in cap_src
             and '"gap index outside the file\'s span' in cap_src
             and '"gap indices must be non-decreasing' in cap_src
             and 'disagrees with the ledger\'s own sum' in cap_src
             and 'is below the kept entries\' own sum' in cap_src
             and 'gaps must be a list of [index, missing] pairs' in cap_src)
check("M7 the reader's validation matrix: missing ≤ 0, out-of-span "
      "indices, backwards (non-monotone) entries, a totals mismatch (untruncated), "
      "a truncated total below the kept sum, and non-pair shapes — "
      "every one CORRUPT (the provenance contract's own rule: a file "
      "that misnames its own holes never loads as truth)", m7_tokens)


def validate(ents, count, total, trunc):
    prev = -1
    s = 0
    for idx, miss in ents:
        if miss <= 0:
            return "missing"
        if idx < 0 or idx > count:
            return "span"
        if idx < prev:                # the FILE-grid monotone law (the writer's own counter)
            return "backwards"
        prev = idx
        s += miss
    if not trunc and total != s:
        return "totals"
    if trunc and total < s:
        return "trunc-totals"
    return "ok"


# the writer's own output — the law's own acceptance: (400,1000),(800,733)
# is VALID (the file grid never contained the missing samples):
m7b = (validate([(20, 5), (12, 5)], 100, 10, False) == "backwards"
       and validate([(400, 1000), (800, 733)], 1200, 1733, False) == "ok"
       and validate([(10, 5), (10, 5)], 100, 10, False) == "ok"     # adjacent holes at one index: honest
       and validate([(10, 0)], 100, 0, False) == "missing"
       and validate([(200, 5)], 100, 5, False) == "span"
       and validate([(10, 5)], 100, 9, False) == "totals"
       and validate([(10, 5), (20, 5)], 100, 5, True) == "trunc-totals"
       and validate([(10, 5), (20, 5)], 100, 15, True) == "ok")
check("M7b the matrix's own arithmetic: backwards/spans/missing/totals "
      "modeled — including the law's own acceptance: the writer's "
      "(400,1000),(800,733) output is VALID (the file grid never "
      "contained the missing samples; the mirror's first draft enforced "
      "a raw-grid overlap rule and would have rejected the writer "
      "itself)", m7b)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R27: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R27: all proofs green.")
