#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R709 - the executable half of docs/AUDIT_V2_ADJUDICATION.md.

The adjudication of the six v2 audit reports states ~40 verdicts, and every
verdict rests on a file:line in this tree. A document full of anchors rots the
moment the code moves, and a rotted adjudication is worse than none: it is
quoted with confidence (the same lesson docs/REPO_MAP.md taught in R708).

So the anchors are re-checked here:

  [A] the document exists, names all six reports, and carries the verdict
      table, the corrections, the queue and the probe command;
  [B] every file:line the document cites resolves to the text it is cited for;
  [C] the arithmetic in the document is recomputed, not copied;
  [D] the two fixes shipped in R709 are in place, including the fallback trap
      the audit's own proposed patch would have introduced;
  [E] the conditions that make audit v2-5's C1 reachable are all still true -
      if any one of them changes, the Critical is stale and must be re-judged;
  [F] positive controls: the anchor checker and the absence checker must both
      be able to fail.

Run:  python3 tools/mirrors/mirror_r709_audit_adjudication.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DOC = "docs/AUDIT_V2_ADJUDICATION.md"
PROBE = "tools/probes/ffta_dc_pedestal_probe.c"
REPORTS = "Agent_reports_v6.txt"

PASSED = 0
FAILED = 0
_CACHE = {}


def read(rel):
    if rel not in _CACHE:
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            _CACHE[rel] = None
        else:
            with io.open(path, "r", encoding="utf-8-sig", errors="replace") as fh:
                _CACHE[rel] = fh.read()
    return _CACHE[rel]


def lines(rel):
    body = read(rel)
    return body.split("\n") if body is not None else None


def ok(label):
    global PASSED
    PASSED += 1
    print("PASS  " + label)


def bad(label, detail):
    global FAILED
    FAILED += 1
    print("FAIL  " + label + "\n        " + str(detail))


def check(label, condition, detail=""):
    if condition:
        ok(label)
    else:
        bad(label, detail or "condition is false")


def at(rel, line_no, needle, label=None):
    """The cited line must contain the cited text."""
    label = label or ("%s:%d has %r" % (rel, line_no, needle[:48]))
    src = lines(rel)
    if src is None:
        bad(label, "file missing: " + rel)
        return False
    if line_no < 1 or line_no > len(src):
        bad(label, "%s has %d lines, the document cites %d" % (rel, len(src), line_no))
        return False
    if needle not in src[line_no - 1]:
        bad(label, "line %d is: %s" % (line_no, src[line_no - 1].strip()[:120]))
        return False
    ok(label)
    return True


def at_quiet(rel, line_no, needle):
    """Same test, no tally - for the positive controls."""
    src = lines(rel)
    if src is None or line_no < 1 or line_no > len(src):
        return False
    return needle in src[line_no - 1]


def contains(rel, needle, label=None, count=None):
    label = label or ("%s contains %r" % (rel, needle[:48]))
    body = read(rel)
    if body is None:
        bad(label, "file missing: " + rel)
        return
    n = body.count(needle)
    if count is None:
        check(label, n > 0, "not found")
    else:
        check(label, n == count, "found %d, expected %d" % (n, count))


def absent(rel, needle, label):
    body = read(rel)
    if body is None:
        bad(label, "file missing: " + rel)
        return
    check(label, needle not in body, "still present in " + rel)


# ---------------------------------------------------------------------------
# pre-flight
# ---------------------------------------------------------------------------
_MISSING = [p for p in (DOC, PROBE, REPORTS) if read(p) is None]
if _MISSING:
    print("MISSING (nothing can be checked): " + ", ".join(_MISSING))
    sys.exit(1)

print("=" * 70)
print("R709 - audit v2 adjudication mirror")
print("=" * 70)

# ---------------------------------------------------------------------------
print("\n[A] the document itself")
# ---------------------------------------------------------------------------
doc = read(DOC)

for token in ("Audit V2-1", "Audit V2-2", "Audit V2-3",
              "Audit V2-4", "Audit V2-5", "Audit V2-6"):
    contains(DOC, token, "the adjudication names " + token)

contains(DOC, "Agent_reports_v6.txt", "the adjudication names its input")
contains(DOC, "## 3. Master verdict table", "it has the verdict table")
contains(DOC, "## 4. Corrections", "it has the corrections section")
contains(DOC, "## 6. The work queue", "it has the ranked queue")
contains(DOC, PROBE, "it names the probe it re-measured C1 with")

# every verdict word used must be one of the declared grades
declared = set(re.findall(r"\*\*([A-Z][A-Z \-+/]+)\*\*", doc.split("## 3.")[0]))
used = set(re.findall(r"\*\*(CONFIRMED[A-Z \-+]*|ACCEPTED|REFUTED|PLAUSIBLE[A-Z /]*)\*\*",
                      doc.split("## 3.")[1].split("## 4.")[0]))
unknown = sorted(v.strip() for v in used
                 if not any(v.strip().startswith(d.strip().split()[0]) for d in declared))
check("every verdict in the table uses a grade declared in section 2",
      not unknown, "undeclared: %r" % unknown)

# the input really is the six reports, one header each
HEADERS = (
    "# Audit master-prompt 2 of 6",
    "# AUDIT V2 \u00b7 3 of 6",
    "# FFT library audit",
    "# AUDIT V2 \u2014 FFT library *usage*",
    "# Audit V2-6",
    "# Audit V2-1",
)
missing = [h for h in HEADERS if h not in read(REPORTS)]
check("Agent_reports_v6.txt holds all six report headers",
      not missing, "missing: %r" % missing)

# ---------------------------------------------------------------------------
print("\n[B] the anchors the document cites")
# ---------------------------------------------------------------------------
PORT = "firmware/enf/enf_stm32_port.c"
LOGIC = "firmware/enf/enf_logic.c"
IOC = "firmware/cube/projeh_ocs_fft.ioc"
ENGINE = "firmware/enf/enf_fft_engine.c"
DEVICE = "firmware/enf/enf_device.c"
LAW = "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs"
PLANNER = "OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepDecodePlanner.cs"
IDEC = "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/IDecoder.cs"
UART = "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/UartBytes.cs"
SPI = "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/SpiDecoder.cs"
LAWIN = "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs"
LIVEREC = "OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveRecord.cs"
LANECHART = "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs"
BANDPOL = "OcsFFT_Solution/src/OcsFFT.Charting/Views/DecoderBandPolicy.cs"
FFTWIN = "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs"
FFTXAML = "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml"
MEASWIN = "OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs"

# A/C-1 and A/C-2 - the firmware criticals
# R710 moved these: the two firmware findings were acted on, so the anchors
# are the POST-FIX ones and three of the checks below now assert the fix
# instead of the defect. A mirror that kept asserting the defect would pin
# the bug in place the day it was repaired.
#
# R716 moved them again, and for the same reason: it fixed A/C-1. The
# barrier helper it added sits above the pump, so every anchor below
# shifted. The old line is kept beside the new one so the shift stays
# readable as a shift and not as a different claim:
#   pump          :4144 -> :4344      cursor read   :4153 -> :4353
#   safe_cap      :4168 -> :4368      overrun test  :4176 -> :4376
#   drain loop    :4239 -> :4439
# R717 added the barrier's explanation above all of them and shifted the
# whole function again, by 23 lines:
#   pump          :4344 -> :4367      cursor read   :4353 -> :4376
#   safe_cap      :4368 -> :4391      overrun test  :4376 -> :4399
#   drain loop    :4439 -> :4462      function end  :4491 -> :4514
at(PORT, 4367, "static void la_rle_pump_from_dbm(void)", "A/C-1 the pump is at :4367")
at(PORT, 4376, "wpos = la_wpos_now(&la_dma_h);", "A/C-1 the cursor read is at :4376")
at(PORT, 4391, "safe_cap = (la_depth > 256u)", "A/C-1 the pump's safe_cap is at :4391")
at(PORT, 4399, "if (est_samples >= (uint64_t)safe_cap || raw_avail > safe_cap) {",
   "A/C-2 the pump's overrun test is at :4399 and is no longer quiesce-gated")
at(PORT, 4462, "while (avail > 0u)", "A/C-1 the drain loop is at :4462")
at(PORT, 3561, "static void port_logic_quiesce(void *ctx)", "A/C-2 quiesce is at :3561")
def _strip_c_comments(src):
    """R705c's lesson, second outing: both R710 comments QUOTE the guard
    they removed, so an absence grep over the raw text can never pass.
    Strip comments first or the law is unprovable."""
    out, i, nn = [], 0, len(src)
    while i < nn:
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = nn if j < 0 else j + 2
        elif src.startswith("//", i):
            j = src.find("\n", i)
            i = nn if j < 0 else j
        else:
            out.append(src[i])
            i += 1
    return "".join(out)


_port_code = _strip_c_comments(read(PORT))
check("A/C-2 the quiesced exemption is gone from the port's CODE (R710)",
      "la_quiesced == 0u" not in _port_code,
      "the `la_quiesced == 0u &&` guard is back -- A/C-2 is live again")
check("control: both R710 comments still QUOTE the removed guard, so the "
      "absence check above is only provable after stripping comments",
      read(PORT).count("la_quiesced == 0u") == 2,
      "the trap this strip exists for is gone -- re-read the check above")
check("A/C-2 ...and it was replaced by a latch, not by deleting the check",
      "static uint64_t la_now_us_latched(void)" in read(PORT)
      and "la_quiesce_us = port_now_us(NULL);" in read(PORT),
      "the clock is not latched -- removing the exemption alone makes C-2 WORSE")
at(LOGIC, 493, "port->logic_quiesce(port->ctx);", "A/C-2 LogicStop quiesces at :493")
at(LOGIC, 496, "ENF_LogicStreamPoll(dev, 1u);", "A/C-2 the final flush is at :496")
at(LOGIC, 593, "logic_stream_peek_rle", "A/M-1 every loop step peeks at :593")

# the load-bearing claim of A/C-1 -- and R716's answer to it.
body = lines(PORT)
pump = "\n".join(body[4366:4514])          # :4367 .. :4514, the whole function
drain = pump.split("while (avail > 0u)")[-1]

# SUPERSEDED BY R716. These three read, verbatim:
#
#   check("A/C-1 the pump reads the write cursor exactly once",
#         pump.count("la_wpos_now(&la_dma_h)") == 1, ...)
#   check("A/C-1 the drain loop never re-reads the cursor",
#         "la_wpos_now" not in drain, "the loop does re-read it")
#   check("A/C-1 the drain loop never re-reads the clock",
#         "port_now_us" not in drain, "the loop does re-read the clock")
#
# They pinned the SHAPE of the defect so that repairing it would have to
# come through this file. R716 repaired it, so they are replaced by their
# opposites rather than deleted -- a round that retires a law should have
# to say which law it retired. The first of the three would in fact still
# pass (the pump body still reads the cursor once; the re-reads happen in
# the barrier helper it calls), which is exactly why it is no longer
# evidence: it had stopped tracking the property it was named for.
check("A/C-1 is FIXED (R716): the drain loop re-proves the read barrier "
      "on every chunk",
      "la_read_barrier_holds(" in drain,
      "the chunk loop no longer re-validates -- A/C-1 is live again")
check("A/C-1 ...and it does so between the copy and the push, which is the "
      "only window where it can save the chunk",
      "la_copy_contig_span" in drain and "la_rle_push_words(" in drain
      and drain.index("la_copy_contig_span")
          < drain.index("la_read_barrier_holds(")
          < drain.index("la_rle_push_words("),
      "the barrier is not between the copy and the push")
check("A/C-1 ...and the barrier re-reads BOTH witnesses, the cursor and "
      "the latched clock",
      "la_wpos_now(&la_dma_h)" in read(PORT)[read(PORT).index(
          "static int la_read_barrier_holds("):]
      and "la_now_us_latched()" in read(PORT)[read(PORT).index(
          "static int la_read_barrier_holds("):],
      "the barrier does not re-read one of its two witnesses")
check("control: the superseded pin is genuinely retired -- the pump body "
      "alone would still satisfy it, so it proved nothing by R716",
      pump.count("la_wpos_now(&la_dma_h)") == 1,
      "the pump body changed shape too; re-read the three retired checks")

# A/M-2 - the profiler brackets the wrong reader
# R716 shifted these too: :3915 -> :4055, :4005 -> :4155
# R717 shifted them again, by the same 23: :4055 -> :4078, :4155 -> :4178
at(PORT, 4078, "ENF_PROF_BEGIN(t0);", "A/M-2 the slot-6 bracket opens at :4078")
at(PORT, 4178, "ENF_PROF_END(t0, ENF_PROF_LOGIC_DRAIN);", "A/M-2 it closes at :4178")
check("A/M-2 slot 6 is still the POLL leg, and only the poll leg",
      4078 > body.index([l for l in body if "static" in l
                         and "port_logic_stream_read" in l][0])
      and read(PORT).count("ENF_PROF_LOGIC_DRAIN)") == 1,
      "slot 6 no longer brackets exactly port_logic_stream_read")
check("A/M-2 the pump IS bracketed now (R710), on a site of its own",
      "ENF_PROF_END(tp, ENF_PROF_LOGIC_PUMP);" in pump,
      "the pump lost its bracket - A/M-2 is live again and C-1 undecidable")
check("A/M-2 ...and the new site is an APPEND, so no row is renumbered",
      "#define ENF_PROF_LOGIC_PUMP   10u" in read("firmware/enf/enf.h")
      and "#define ENF_PROF_SITES        11u" in read("firmware/enf/enf.h"),
      "the pump site is not where the ABI says it is")

# A/m-6 - the linker comment against the project's own Cube file
at(IOC, 37, "Region1_Settings_S=0xc0000000", "A/m-6 Cube region 1 is the SDRAM")
at(IOC, 39, "CPU_DCache=Enabled", "A/m-6 the D-cache is on")
at(IOC, 46, "IsShareable_S-Cortex_Memory_Protection_Unit_Region1_Settings_S=MPU_ACCESS_SHAREABLE",
   "A/m-6 region 1 is SHAREABLE")
at(IOC, 48, "Region1_Settings_S=MPU_REGION_SIZE_32MB", "A/m-6 region 1 is 32 MB")
contains("firmware/enf/enf_sdram.ld", "is CACHED by the default memory map",
         "A/m-6 the linker comment still claims SDRAM is cached")
contains("firmware/enf/enf_sdram.ld", "outside every region the Cube MPU_Config declares",
         "A/m-6 ... and claims SDRAM is outside every declared region")
# the contradiction is the finding: both statements must still be there while
# the .ioc declares the region. If either side changes, re-judge.

# B - decoders
at(PLANNER, 286, "DefaultWindowSamples = 1 << 20", "B the window is 1<<20 at :286")
at(PLANNER, 298, "DefaultGuardSamples = 1 << 16", "B the guard is 1<<16 at :298")
at(PLANNER, 303, "DefaultMaxWindows = 4096", "B the window budget is 4096 at :303")
# R713 FLIPPED (was: `contains(IDEC, "if (other == null || other.Counts.Length
# != Counts.Length) return this;")` asserting the DEFECT). The finding was
# upheld and fixed: Plus() still refuses rather than throwing, but the refusal
# is now observable through PlusRefused.
contains(IDEC, "PlusRefused = true;",
         "B/MIN-4 FIXED by R713: Plus() records the refusal")
check("B/MIN-4 CONTROL: the silent early return is gone",
      "if (other == null || other.Counts.Length != Counts.Length) return this;"
      not in (read(IDEC) or ""),
      "the one-line swallow is back in IDecoder.cs")
at(LAWIN, 6805, "if (!win.Owns(startSample)) continue;",
   "B/M-1 rows ARE ownership-filtered at :6805 (:6768 before R713)")
# R713 FLIPPED (was: `"running.Plus(cw)" in merge and "Owns(" not in merge`
# over lines 6700-6724, asserting the DEFECT -- the merge summed every
# window's counts with no ownership term). Queue item 5 fixed it: a count
# cannot be filtered at the merge because it arrives as a total with no
# sample attached, so the ownership range travels INTO the decoder instead.
_lawin = read(LAWIN) or ""
check("B/M-1 FIXED by R713: the merge hands each window its ownership range",
      "config.RestrictCountsTo(win.OwnedStart - win.Start, win.OwnedEnd - win.Start);"
      in _lawin,
      "the merge no longer scopes the decoder's counting")
check("B/M-1 FIXED by R713: and takes it back, so no later pass inherits it",
      "config.CountEverySample();" in _lawin)
check("B/M-1 CONTROL: the sum is still a sum — the fix changed WHO counts, "
      "not how counts combine",
      "running.Plus(cw)" in _lawin or "Plus(cw)" in _lawin,
      "the counted channel stopped adding altogether")
# R713 FLIPPED (was: `at(UART, 271, "if (incomplete) { s = segmentEnd;
# idleRun = -1; continue; }")` and `at(UART, 290, "if (!stopComplete) { ... }")`,
# asserting the DEFECT -- both drops took a bare `continue` with no counter).
# Queue item 6 fixed it. The REFUSAL is still correct and still happens; what
# changed is that it is now counted and reported.
_uart = read(UART) or ""
check("B/M-2 FIXED by R713: every segment-end refusal is noted",
      _uart.count("drops.Note(start);") == 4,
      "found %d of the 4 noted refusals" % _uart.count("drops.Note(start);"))
check("B/M-2 FIXED by R713: the data-bit drop (the report's :271) is counted",
      "// R713 (B/M-2): a DATA bit would have to be sampled past" in _uart)
check("B/M-2 FIXED by R713: the stop-bit drop (the report's :290) is counted",
      "// is the report's :290 -- the one whose tail a sibling" in _uart)
check("B/M-2 CONTROL: neither silent one-liner survives",
      "if (incomplete) { s = segmentEnd; idleRun = -1; continue; }" not in _uart
      and "if (!stopComplete) { s = segmentEnd; idleRun = -1; continue; }" not in _uart,
      "a bare continue is back in the UART walk")
check("B/M-2 CONTROL: and the refusal itself is unchanged — the walk still "
      "jumps to the segment end rather than sampling across the boundary",
      _uart.count("s = segmentEnd; idleRun = -1; continue;") == 4)
at(SPI, 422, "if (periodCount < 4) return 0.0;",
   "B the >=4-period floor is at :422 (:383 after R713, :369 before it). "
   "R717 re-stated it: the floor survives, but the `? 0.0 : shortestPeriod` "
   "it used to share a line with does not -- the global minimum let one "
   "wire spike set the sample-rate advice for a whole capture.")
pyramid = 0
sigdir = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals")
for dirpath, _dirs, files in os.walk(sigdir):
    for name in files:
        if name.endswith(".cs"):
            rel = os.path.relpath(os.path.join(dirpath, name), ROOT)
            txt = read(rel) or ""
            pyramid += len(re.findall(r"pyramid|edgestore", txt, re.I))
check("B/section 5 no decoder reads the LOD pyramid", pyramid == 0,
      "%d pyramid/edgestore mentions under Core/Signals" % pyramid)

# C - display
# R712 CLOSED THIS ONE. The report cited LiveRecord.cs:398 for the
# inline clamp `Math.Min(maxSamples, _lastFrameSamples)`; that spelling
# existed four times and now exists nowhere, because R712 lifted it
# into the single public law WindowCap(). Re-anchoring this check to a
# new line number would pin the defect's shape back into the mirror,
# which is precisely the failure mode the mirror-maintenance law warns
# about. So the claim is flipped: the clamp still EXISTS (C/C1 was
# never wrong about that), it is simply published once -- and the
# control below proves the old inline shape is really gone.
contains(LIVEREC, "return newestRunSamples > 0 ? Math.Min(maxSamples, newestRunSamples) : maxSamples;",
         "C/C1 the live decode clamp survives, now as one published law (R712)")
contains(LIVEREC, "public int NewestUnbrokenRunSamples { get { return _lastFrameSamples; } }",
         "C/C1 the bound the report says is invisible is now published (R712)")
check("C/C1 control: the inline clamp the report cited is gone",
      "_lastFrameSamples > 0" not in (read(LIVEREC) or "x"),
      "an inline re-spelling of the clamp is back, so the screen's copy "
      "can drift from the slice again")
at(LAWIN, 7054, "widen the decode span to reach the rest",
   "C/C1 remedy 1 names the span at :7054 (:7004 before R713)")
# R714 REMOVED this remedy. Superseded assertion, kept for the record:
#   at(LAWIN, 7104, "narrow the decode span for a faster live refresh",
#      "C/C1 remedy 2 names the span")
# It advised narrowing a span to move a number measured AFTER the decode
# returned, so it could not work; C/M3 showed why. Remedy 1 (:7054) still
# names the span and is still correct, because widening really does
# reach more of the record.
# The control is scoped to the literal R714 deleted, NOT to the phrase:
# ":5463" still says "lower the rate, fewer lanes, or narrow the decode span"
# about a capture too big to decode at all, and that advice is sound -- it is
# only the THROTTLE's copy, about a number measured after the decode returned,
# that could not work.
check("C/C1 (R714) control: the inert narrow-the-span remedy is gone",
      "narrow the decode span for a faster live refresh"
      not in (read(LAWIN) or "narrow the decode span for a faster live refresh"),
      "the throttle advises narrowing the span again, which cannot move "
      "a view-assembly number")
contains(LAWIN, "fewer decoder instances, or fewer lanes",
         "C/C1 (R714) the throttle now names a lever that acts on assembly")
at(LAWIN, 5476, "decode is NOT capped", "C/C1 claim 3 is at :5476")
at(LANECHART, 318, "BandBoxBudget = 240",
   "C/M1 the band budget is 240 at :318 (:303 before R714)")
contains(BANDPOL, "limited.Add(bands[(int)((long)i * bands.Count / budget)]);",
         "C/M1 Limit() is a uniform subsample")
# R714 CLOSED C/M1. The finding was never that subsampling is wrong -- it
# is that nothing said so. The budget and the uniform rule above are
# unchanged; what is new is that the chart publishes what it dropped and
# the headline confesses when the SUBSAMPLE (not LOD) did the dropping.
contains(LANECHART, "public static int BandBoxBudgetPublic",
         "C/M1 (R714) the chart publishes the budget the headline quotes")
contains(LAWIN, "DescribeBandBudgetR714()",
         "C/M1 (R714) and the headline asks what was dropped")
check("C/M1 (R714) control: the sentence does not restate 240",
      "of 240 bands" not in (read(LAWIN) or "of 240 bands"),
      "the headline hardcodes the budget again, so it can drift from the "
      "renderer that enforces it")
at(LAWIN, 8396, "applyStartMs",
   "C/M3 _lastDecodeMs is UI assembly time at :8396 (:8375 before R714)")
# R714 CLOSED C/M3. Superseded assertion, kept for the record:
#   the label used to read "ms/pass decoding", which named the worker's
#   work while measuring the UI thread's.
contains(LAWIN, "ms/pass building the view",
         "C/M3 (R714) the number says it measures view assembly")
check("C/M3 (R714) control: the old decode label is gone",
      "ms/pass decoding" not in (read(LAWIN) or "ms/pass decoding"),
      "the label calls it decode time again")

at(LANECHART, 127, "FastPoolThreshold = 65536", "C/M4 the threshold is 65536 at :127")
# R715 CLOSED C/M4. Superseded assertions, kept for the record:
#   at(LANECHART, 1705, "_laneEdges[lane].Clear();", "the edge list is cleared")
#   check("_laneEdges is still write-only (8 code references, no consumer)",
#         len(refs) == 10)   # 8 code + 2 comments
# The field was deleted rather than filled: pooling exists so that a lane
# above FastPoolThreshold is NOT walked sample by sample, and filling the
# list would reinstate that walk to feed a reader that never existed.
chart = read(LANECHART)
refs = [m.start() for m in re.finditer(r"_laneEdges", chart)]
check("C/M4 (R715) _laneEdges is gone -- its only remaining mentions are "
      "the comments that record its removal",
      len(refs) == 3, "found %d references" % len(refs))
check("C/M4 (R715) control: no CODE reference survives",
      not re.search(r"^\s*(?!//)[^\n/]*_laneEdges", chart, re.M),
      "a live reference to the deleted field is back")
contains(LANECHART, "index the RETAINED",
         "C/M4 (R715) the pooling comment now cites _retainedWords, which "
         "is what actually makes the readouts exact under pooling")
at(LAWIN, 10107, "AutoResumeMaxSamples = 2000000",
   "C/section 1 AutoResumeMaxSamples is declared at :10107 (:10048 before R714)")
check("C/section 1 AutoResumeMaxSamples is read exactly once",
      read(LAWIN).count("AutoResumeMaxSamples") == 3,   # decl + read + message
      "found %d mentions" % read(LAWIN).count("AutoResumeMaxSamples"))

# E - FFT usage
at(ENGINE, 110, "static float enf_fft_volts(int16_t raw, float vref)",
   "E/C1 the volts law is enf_fft_volts at :110")
contains(ENGINE, "return ((float)raw + 32768.0f) / 65535.0f * vref;",
         "E/C1 ... and it maps raw 0 to the mid-scale pedestal")
at(ENGINE, 156, "FFTA_BACKEND_NATIVE_FAST", "E/C1 the board runs the fast backend at :156")
at(ENGINE, 161, "fc.enableDcRemoval = dev->fft.remove_dc", "E/C1 DC removal is the wire's flag")
at(DEVICE, 37, "dev->fft.window = 1u", "E/C1 the board's default window is HANN")
at(DEVICE, 38, "dev->fft.size = 4096u", "E/C1 the board's default size is 4096")
at(DEVICE, 39, "dev->fft.remove_dc = 0u", "E/C1 the board keeps DC by default")
at("libs/FFT_lib/src/ffta_peak.c", 8, "if (k == 0u || k + 1u >= length) return false;",
   "E/C1 FFTA's peak detector excludes bin 0 ONLY")
at(FFTXAML, 225, 'x:Name="RemoveDcCheck"', "E/C1 the checkbox is at XAML:225")
xaml = read(FFTXAML)
chk = xaml[xaml.index('x:Name="RemoveDcCheck"'):]
chk = chk[:chk.index("/>")]
check("E/C1 RemoveDcCheck still ships with no IsChecked (default off)",
      "IsChecked" not in chk, "the checkbox now sets IsChecked - re-judge C1")
at("libs/FFT_lib/src/ffta_config.c", 30, "FFTA_BACKEND_PORTABLE_REFERENCE",
   "D/M-1a the library default backend is the reference DFT")
at("libs/FFT_lib/src/ffta_config.c", 33, "gaussianSigma = 0.4f",
   "E/M6 FFTA's DefaultConfig sigma is 0.4")
at("libs/FFT_lib/src/ffta_window.c", 229, "cfg->gaussianSigma : 0.5f",
   "E/M6 FFTA's own window fallback is 0.5")
at("OcsFFT_Solution/src/OcsFFT.Core/Fft/WindowFunctions.cs", 71, "GaussianSigma = 0.5",
   "E/M6 the C# default sigma is 0.5")
at(FFTWIN, 363, "BlockSizes = { 4096, 16384, 65536, 262144 }", "E/M8 the block ladder")
at(FFTWIN, 367, "_blockIndex = 2", "E/M8 the default block index is 2 (65536)")
# R715 CLOSED E/M8. Superseded assertion, kept for the record:
#   at(FFTWIN, 688, "if (block < 256 || block > 16384)",
#      "E/M8 the parity refusal")
# The refusal STANDS -- clamping would run the board at a different block
# than the window and break the parity the mode claims -- but the bound is
# named once and the sentence now says which blocks fit.
contains(FFTWIN, "private const int HwParityMaxBlock = 16384;",
         "E/M8 (R715) the board's arena bound is named once")
contains(FFTWIN, "if (block < 256 || block > HwParityMaxBlock)",
         "E/M8 (R715) and the refusal reads that constant")
contains(FFTWIN, "DescribeHwParityBlocks()",
         "E/M8 (R715) the refusal names a reachable block instead of "
         "leaving a dead end")
check("E/M8 (R715) control: the block is still NOT clamped",
      "block = Math.Min(block, HwParityMaxBlock)" not in (read(FFTWIN) or ""),
      "a silent clamp is back, so the two spectra can differ for a reason "
      "that is not the hardware")
# R711 moved this line (TryHostEnbwForBoardWindow was inserted above
# HwParityPushConfig): the CLAIM is unchanged -- the parity push still
# refuses any block outside 256..16384, which is why E/M8 stands and is
# still queue item 10.

# F - render anchors
at("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleHeatmapChart.xaml.cs", 104,
   "DefaultCellBudget = 1000 * 1000", "F/B2 the cell budget is 1,000,000")

# ---------------------------------------------------------------------------
print("\n[C] the arithmetic, recomputed")
# ---------------------------------------------------------------------------
win = 1 << 20
guard = 1 << 16
check("B the guard overlap is 131,072 samples", 2 * guard == 131072,
      2 * guard)
check("B the owned stride is 917,504 samples", win - 2 * guard == 917504,
      win - 2 * guard)
check("E/C1 750 Hz at N=4096, fs=48000 is exactly bin 64 (so it is bin-CENTRED)",
      abs(750.0 * 4096 / 48000.0 - 64.0) < 1e-12,
      750.0 * 4096 / 48000.0)
off = 755.0 * 4096 / 48000.0
check("E/C1 the report's measured numbers belong to an OFF-bin tone",
      abs(off - round(off)) > 0.4, off)
# the pedestal: the volts law's zero point, from the law itself
vref = 3.3
check("E/C1 the wire's volts law puts 0 V at 1.65 V (vref/2)",
      abs((0.0 + 32768.0) / 65535.0 * vref - 1.65) < 1e-4,
      (0.0 + 32768.0) / 65535.0 * vref)

# ---------------------------------------------------------------------------
print("\n[D] the two fixes shipped in R709")
# ---------------------------------------------------------------------------
absent(MEASWIN, "StatusText.Text = StatusText.Text +",
       "C/M2 the append-to-itself pattern is gone")
contains(MEASWIN, "_measureDropNote", "C/M2 the note is remembered in a field")
contains(MEASWIN, "statusBase.EndsWith(_measureDropNote, StringComparison.Ordinal)",
         "C/M2 the previous note is stripped before the new one is written")
meas = read(MEASWIN)
apply_body = meas[meas.index("private void ApplyMeasurementPass"):]
apply_body = apply_body[:apply_body.index("\n        }")]
check("C/M2 the note is written exactly once per pass",
      apply_body.count("StatusText.Text = statusBase + _measureDropNote;") == 1,
      "found %d writes" % apply_body.count("StatusText.Text = statusBase + _measureDropNote;"))
check("C/M2 the note is rebuilt, never concatenated onto itself",
      "StatusText.Text + " not in apply_body, "concatenation is back")

contains(FFTWIN, "case 2: return InterpolationMethod.Jacobsen;",
         "E/M2 index 2 now returns Jacobsen")
contains(FFTWIN, "InterpCombo != null ? InterpCombo.SelectedIndex : 4",
         "E/M2 the null-combo fallback moved to 4 (section 4.3's trap)")
sel = read(FFTWIN)
sel = sel[sel.index("private InterpolationMethod SelectedInterpolation()"):]
sel = sel[:sel.index("\n        }")]
for idx, name in ((0, "None"), (1, "Parabolic"), (2, "Jacobsen"),
                  (3, "QuinnSecond"), (4, "WindowMatched")):
    check("E/M2 case %d returns %s" % (idx, name),
          ("case %d: return InterpolationMethod.%s;" % (idx, name)) in sel,
          "missing")
check("E/M2 the default arm is still WindowMatched",
      "default: return InterpolationMethod.WindowMatched;" in sel, "changed")
check("E/M2 the fallback index names a real case",
      re.search(r"SelectedIndex\s*:\s*(\d)", sel).group(1) in "01234", "out of range")

# ---------------------------------------------------------------------------
print("\n[E] the probe that re-measured C1")
# ---------------------------------------------------------------------------
probe = read(PROBE)
for token in ("FFTA_BACKEND_NATIVE_FAST", "FFTA_AMPLITUDE_PEAK",
              "enableDcRemoval = 0", "(unsigned)(enbw + 0.999f) + 4u"):
    contains(PROBE, token, "the probe copies the engine's config: " + token)
check("the probe runs 4096 points", "#define N 4096u" in probe, "N changed")
check("the probe uses the 1.65 V pedestal", "1.65f" in probe, "pedestal changed")
check("the probe covers the bin-centred AND the off-bin case",
      "== A) bin-centred 750 Hz" in probe and "== B) OFF-bin 755 Hz" in probe
      and probe.count("755.0f") >= 3 and probe.count("750.0f") >= 1,
      "a case is missing: A=%s B=%s off=%d on=%d"
      % ("== A) bin-centred 750 Hz" in probe, "== B) OFF-bin 755 Hz" in probe,
         probe.count("755.0f"), probe.count("750.0f")))
check("the probe marks a wrong reading",
      "<<< WRONG" in probe, "the verdict string is gone")
# the engine's own guard arithmetic must still be the one the probe copied
eng = read(ENGINE)
check("the engine still derives exclusionBins from FFTA's own ENBW",
      "(uint32_t)(enbw + 0.999f) + 4u" in eng,
      "the engine's guard changed - rebuild the probe")

# ---------------------------------------------------------------------------
print("\n[F] positive controls - these checks must be able to fail")
# ---------------------------------------------------------------------------
check("control: the anchor checker rejects a wrong line",
      not at_quiet(PORT, 4153, "this text is not on that line"),
      "the anchor checker passes anything")
check("control: the anchor checker rejects an out-of-range line",
      not at_quiet(PORT, 10 ** 7, "wpos"), "no bounds test")
check("control: the anchor checker accepts the real line",
      at_quiet(PORT, 4376, "la_wpos_now"), "the checker cannot see a true anchor")
check("control: the absence checker can see a present string",
      "StatusText" in read(MEASWIN), "the file is not being read")
check("control: the document is not empty boilerplate",
      len(doc) > 12000 and doc.count("|") > 200,
      "the adjudication lost its tables (len=%d)" % len(doc))
check("control: every section promised by the document's own index exists",
      all(("## %d." % i) in doc for i in range(1, 10)), "a section is missing")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASSED, FAILED))
print("=" * 70)
sys.exit(1 if FAILED else 0)
