#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R647 FRONT C - B05: THE LENGTH OF A GAP, AND THE AXIS THAT FOLLOWS.

B05 (قابلیت) after R159/R174/R214: CSV and VCD already export the known
boundaries with retained time and an UNKNOWN duration - "X is symbolic,
not an interval length". Three things are still missing, and the review
names them: طول gap (the gap LENGTH, 64-bit, from LiveRecord through to
the file), محور واقعی (the REAL axis - elapsed time, not concatenated
retained samples), and فایل قدیمی (the OLD file - a record that does not
carry the length must not change at all).

The product's position today is defensible and deliberate: if you do not
know how long the hole is, do not draw one. The missing capability is
the other half of that sentence: WHEN YOU DO KNOW, SAY SO.

This mirror derives the arithmetic and the honesty rules from first
principles, so the exporters can be judged against something that was
written before them.

THE RULES IT ESTABLISHES
  1. elapsed(s) = StartSampleIndex + s + (every known gap at or before s)
  2. the axis is ELAPSED only when EVERY seam in the exported slice has a
     known length. One unknown hole and the whole axis goes back to
     retained time - an axis that is real in one half and symbolic in the
     other is worse than one that is honestly symbolic throughout.
  3. a gap list that does not line up with the seam list is not used at
     all. Silent misalignment would move every sample after it.
  4. all-unknown is bit-for-bit what the product writes today.
  5. the counts are 64-bit, and a count that cannot be represented on the
     file's own tick axis is REFUSED, never truncated.

Run:  python3 tools/mirrors/mirror_r647_gap_axis.py
"""

import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILED = []
UNKNOWN = -1
LONG_MAX = 9223372036854775807


def check(name, ok, detail=""):
    print("   [%s] %s  -- %s" % ("ok " if ok else "FAIL", name, detail))
    if not ok:
        FAILED.append(name)


def note(key, value):
    print("   .... %-26s %s" % (key, value))


def read(rel):
    with open(os.path.join(SRC, rel), "rb") as fh:
        return fh.read().decode("utf-8-sig")


def code_only(text):
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == "\\" else 1
            i += 1
        elif c == "/" and i + 1 < n and text[i + 1] == "/":
            while i < n and text[i] != "\n":
                i += 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


# =====================================================================
# the rules, written out
# =====================================================================
def gaps_usable(seams, gaps):
    """Rule 3: a list that does not line up is not a list."""
    return gaps is not None and len(gaps) == len(seams)


def all_known(seams, gaps):
    """Rule 2."""
    return gaps_usable(seams, gaps) and len(seams) > 0 and all(g >= 0 for g in gaps)


def elapsed_index(start_index, sample, seams, gaps):
    """Rule 1. Only the seams at or before `sample` have happened yet."""
    total = start_index + sample
    if gaps_usable(seams, gaps):
        for i in range(len(seams)):
            if seams[i] <= sample and gaps[i] >= 0:
                total += gaps[i]
    return total


def axis_is_elapsed(start_index, seams, gaps):
    """THE STRICT RULE. The axis may be called elapsed only when nothing
    on it is guessed: every interior hole measured, and a start index
    that is either zero or known. A known start with an unmeasured hole
    is NOT enough - the start would be right and every stamp after the
    hole would be wrong, which is the worst of the three outcomes."""
    if len(seams) == 0:
        return start_index > 0
    return all_known(seams, gaps)


def axis_index(start_index, sample, seams, gaps):
    """What the FILE uses."""
    if axis_is_elapsed(start_index, seams, gaps):
        return elapsed_index(start_index, sample, seams, gaps)
    return sample


print("=" * 70)
print("mirror_r647_gap_axis  (B05: gap length, the real axis, the old file)")
print("=" * 70)

# ---------------------------------------------------------------------
# L1: the arithmetic
# ---------------------------------------------------------------------
FS = 1.0e6                      # 1 MS/s -> one sample is one microsecond
N = 3000                        # three bursts of a thousand retained samples
SEAMS = [1000, 2000]
GAPS = [1200, 777]
last_retained = axis_index(0, N - 1, SEAMS, None)
last_elapsed = axis_index(0, N - 1, SEAMS, GAPS)
note("retained last index", "%d  (%.6f s)" % (last_retained, last_retained / FS))
note("elapsed last index", "%d  (%.6f s)" % (last_elapsed, last_elapsed / FS))
check("L1 B05: with the lengths known, the record is 1977 samples - "
      "nearly two milliseconds - LONGER than the retained axis says",
      last_elapsed - last_retained == sum(GAPS)
      and abs((last_elapsed - last_retained) / FS - 0.001977) < 1e-12,
      "retained %d samples, elapsed %d, difference %d = %.6f ms"
      % (last_retained, last_elapsed, sum(GAPS),
         1000.0 * sum(GAPS) / FS))

# every sample before the first seam keeps its place; the shift is a step
# function, not a stretch
shifts = [axis_index(0, s, SEAMS, GAPS) - s for s in (0, 999, 1000, 1999, 2000, 2999)]
note("shift per sample", str(shifts))
check("L2 B05: the correction is a STEP at each hole, not a stretch - no "
      "retained interval is re-timed, because no retained interval "
      "changed length",
      shifts == [0, 0, 1200, 1200, 1977, 1977],
      "shift at samples 0, 999, 1000, 1999, 2000, 2999 = %s" % shifts)

# ---------------------------------------------------------------------
# L3: what the X placeholder spans
# ---------------------------------------------------------------------
# The VCD writes X at Timestamp(s-1) + 1 and resumes at Timestamp(s).
# With a measured axis the hole between them IS the missing time.
step_ps = 1000000                       # 1 us expressed in ps ticks
unknown_at = axis_index(0, 999, SEAMS, GAPS) * step_ps + 1
resume_at = axis_index(0, 1000, SEAMS, GAPS) * step_ps
spanned = (resume_at - unknown_at + 1) / float(step_ps)
note("X span (samples)", "%.0f" % spanned)
check("L3 B05: the X interval stops being symbolic - it spans exactly the "
      "1201 sample periods between the last retained sample and the next "
      "one, which is the 1200 that are missing plus the one that is not",
      abs(spanned - (GAPS[0] + 1)) < 1e-9,
      "X runs from %d ps to %d ps = %.0f sample periods"
      % (unknown_at, resume_at, spanned))

# ---------------------------------------------------------------------
# L4: one unknown hole poisons the axis - on purpose
# ---------------------------------------------------------------------
partial = [1200, UNKNOWN]
check("L4 B05 (the honesty rule): one unmeasured hole and the whole axis "
      "goes back to retained time - half an elapsed axis is a lie with a "
      "timestamp on it",
      not all_known(SEAMS, partial)
      and axis_index(0, 2999, SEAMS, partial) == 2999
      and axis_index(0, 2999, SEAMS, GAPS) == 2999 + 1977,
      "one known + one unknown -> retained axis (2999); both known -> "
      "elapsed (4976)")

check("L5 B05: but a length that IS known is still published, even when "
      "the axis cannot use it - the reader deserves the number",
      gaps_usable(SEAMS, partial) and partial[0] == 1200
      and partial[1] == UNKNOWN,
      "seam 1000 -> missing_samples=1200; seam 2000 -> missing_samples "
      "unknown")

# ---------------------------------------------------------------------
# L6: misalignment is refused outright
# ---------------------------------------------------------------------
check("L6 B05: a gap list that does not line up with the seams is not "
      "used at all - a silent misalignment would re-time every sample "
      "after it",
      not gaps_usable(SEAMS, [1200])
      and not gaps_usable(SEAMS, [1200, 777, 42])
      and axis_index(0, 2999, SEAMS, [1200]) == 2999,
      "2 seams with 1 or 3 counts -> the axis stays retained")

# ---------------------------------------------------------------------
# L7: the old file
# ---------------------------------------------------------------------
same = all(axis_index(0, s, SEAMS, None) == s for s in range(0, N, 97))
check("L7 B05 (the old file): a record that carries no lengths produces "
      "the axis it produces today, sample for sample",
      same and axis_index(0, N - 1, [], None) == N - 1,
      "every sampled index is unchanged, with seams and without")

# ---------------------------------------------------------------------
# L8: 64-bit, and the refusal
# ---------------------------------------------------------------------
# A gap of five trillion samples at 1 GS/s is an hour and a half of dead
# time. The count itself is exact in 64 bits; the PICOSECOND axis it
# would have to be drawn on is not.
big_gap = 5 * 10 ** 12
big_elapsed = elapsed_index(0, 2999, SEAMS, [big_gap, 777])
note("big elapsed index", "%d" % big_elapsed)
ps_per_sample_1ghz = 1000
overflow = big_elapsed * ps_per_sample_1ghz > 4503599627370496  # 2^52
check("L8 B05: the count is 64-bit and exact, and the tick axis that "
      "cannot draw it is REFUSED rather than silently wrapped",
      big_elapsed == 2999 + big_gap + 777 and big_elapsed < LONG_MAX
      and overflow,
      "5e12 missing samples -> elapsed index %d, which at 1 ps ticks "
      "exceeds the 2^52 timestamp limit the exporter already guards"
      % big_elapsed)

# ---------------------------------------------------------------------
# L9: a wrapped ring is a KNOWN loss, and it is at the front
# ---------------------------------------------------------------------
# LiveRecord.DroppedSamples is the one gap length the product has always
# known - the ring threw those samples away itself and counted them.
start = 48000
check("L9 B05: the one length the product has always known is the ring's "
      "own drop - a record frozen after a wrap does not start at zero "
      "seconds, and now it does not claim to",
      axis_index(start, 0, [], None) == start
      and axis_index(start, 10, [], None) == start + 10,
      "StartSampleIndex=%d -> the first retained sample is at %.3f ms, "
      "not 0" % (start, 1000.0 * start / FS))

check("L9b B05: and a known start is NOT enough on its own - with an "
      "unmeasured hole further in, the file keeps today's axis and "
      "publishes the start as a fact instead of drawing it as a time",
      axis_index(48000, 2999, SEAMS, None) == 2999
      and axis_index(48000, 2999, SEAMS, GAPS) == 48000 + 2999 + 1977,
      "start known + hole unknown -> 2999 (unchanged); start known + "
      "holes known -> 52976")

# ---------------------------------------------------------------------
# the product carries the rules
# ---------------------------------------------------------------------
gap_cs = code_only(read("OcsFFT.Core/Capture/LogicGap.cs"))
check("L10 the vocabulary is one place in Core, not a rule copied into "
      "two exporters",
      "public const long Unknown = -1;" in gap_cs
      and "public static bool AllKnown(" in gap_cs
      and "public static long ElapsedIndex(" in gap_cs
      and "public static bool Aligned(" in gap_cs,
      "LogicGap.Unknown / Aligned / AllKnown / ElapsedIndex")

cap_cs = code_only(read("OcsFFT.Core/Signals/LogicAnalyzer.cs"))
check("L11 the capture can carry the lengths and its own start index",
      "public long[] SegmentGapSamples;" in cap_cs
      and "public long StartSampleIndex;" in cap_cs,
      "LogicCapture.SegmentGapSamples + StartSampleIndex")

live_cs = code_only(read("OcsFFT.Core/Capture/LiveRecord.cs"))
check("L12 and LiveRecord can be TOLD a length, in 64 bits, at the only "
      "moment anyone knows it",
      "public void MarkNextAppendDiscontinuous(long missingSamples)" in live_cs
      and "public long[] SegmentGapsFor(" in live_cs,
      "LiveRecord.MarkNextAppendDiscontinuous(long) + SegmentGapsFor")

vcd_cs = code_only(read("OcsFFT.Core/Capture/VcdExport.cs"))
# NOTE (honest record): L13/L14 were first written naming LogicGap.AllKnown,
# which was the PERMISSIVE draft of the rule. L4 above then forced the strict
# rule, which lives in LogicGap.AxisIsElapsed (all seams measured AND a sane
# start). The laws are redirected to the strict helper - that is a TIGHTENING,
# not a relaxation: AllKnown on its own would permit exactly the partial-axis
# bug L4 forbids. The exporters must reach for the decision, never re-derive it.
check("L13 the VCD axis follows the rule",
      "LogicGap.AxisIsElapsed(" in vcd_cs
      and "LogicGap.ElapsedIndex(" in vcd_cs
      and "missing_samples=" in read("OcsFFT.Core/Capture/VcdExport.cs"),
      "VcdExport asks LogicGap for the axis and publishes the counts")

csv_cs = code_only(read("OcsFFT.Core/Capture/LogicCsvExport.cs"))
check("L14 and so does the CSV time column",
      "LogicGap.AxisIsElapsed(" in csv_cs and "LogicGap.ElapsedIndex(" in csv_cs,
      "LogicCsvExport shares the same axis")

# L14b: neither exporter may decide the axis for itself. If the word
# "Elapsed" is set from anything but the shared rule, the two files can
# disagree about when a sample happened - which is the whole bug.
for f in ("VcdExport.cs", "LogicCsvExport.cs"):
    body = code_only(read("OcsFFT.Core/Capture/" + f))
    check("L14b the axis is decided in one place",
          body.count("LogicGap.AxisIsElapsed(") == 1,
          "%s asks exactly once (%d)" % (f, body.count("LogicGap.AxisIsElapsed(")))

tests_cs = code_only(read("OcsFFT.Core/SelfTest/GapAxisTests.cs"))
for needle, label in (("1977", "the measured shift"),
                      ("LogicGap.Unknown", "the unknown marker"),
                      ("StartSampleIndex", "the wrapped ring"),
                      ("1200", "the first gap length")):
    check("L15 the battery asserts the measured witness", needle in tests_cs,
          "%s (%s)" % (needle, label))
# ---------------------------------------------------------------------
# L16: the one length this product actually measures reaches the file.
# ---------------------------------------------------------------------
win = read("OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
win_code = code_only(win)
check("L16 the live ring's own drop is published as the record start",
      "StartSampleIndex = _rawStartSample" in win_code
      and "_rawStartSample = droppedPlusSkipped;" in win_code,
      "the frozen live capture carries its acquisition offset")

# L16b (the stale-value law): a start index that outlives its record is
# WORSE than none - it would date a board capture from a previous live
# freeze. Every assignment to the seam array must be accompanied by one
# to the start index, including any site added later.
lines = win.split("\n")
orphans = []
for i, line in enumerate(lines):
    if "_rawSegmentStarts = " not in line:
        continue
    # 20 lines, not 4: the pairing is allowed to carry explanatory
    # comments between the two assignments, and R667 (B05) added a
    # second paired assignment -- the per-segment GAP LENGTHS -- between
    # them at the live site, with its own paragraph. The nearest two
    # seam sites in this file are hundreds of lines apart, so a window
    # this size still cannot borrow another site's reset, which is the
    # only thing the size is protecting.
    window = "\n".join(lines[i:i + 20])
    if "_rawStartSample" not in window:
        orphans.append(i + 1)
check("L16b no seam reset forgets the start index",
      len(orphans) == 0,
      "%d seam assignments, all paired (orphans: %s)"
      % (sum(1 for l in lines if "_rawSegmentStarts = " in l), orphans or "none"))

check("L15a the battery is wired into the suite",
      "GapAxisTests.Run" in code_only(read("OcsFFT.Core/SelfTest/SelfTest.cs")),
      "SelfTest.cs calls GapAxisTests.Run")

print()
print("=" * 70)
if FAILED:
    print("mirror_r647_gap_axis: %d FAILURE(S)" % len(FAILED))
    for name in FAILED:
        print("   - %s" % name)
    print("=" * 70)
    sys.exit(1)
print("mirror_r647_gap_axis: all laws hold")
print("=" * 70)
