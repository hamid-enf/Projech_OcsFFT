#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r713_counted_ownership.py
================================================================================
R713 — v2 audit B/M-1 ("anchor counted warnings to a sample"), B/M-2 ("the UART
guard drop is silent") and B/MIN-4 ("CountedWarning.Plus swallows a shape
mismatch").

WHAT WENT WRONG
---------------
LogicAnalyzerWindow.DecodePlanned merges the planner's overlapping decode
windows. Rows, annotations and bit guides are kept by exactly ONE window --
`if (!win.Owns(startSample)) continue;` -- because every window decodes the
guard overlap and would otherwise show the same transaction twice.

COUNTED warnings had no such filter. The loop summed `part.CountedWarnings`
for every window through `CountedWarning.Plus`, so an event that happened
inside the 131,072-sample guard overlap was counted by BOTH windows and the
operator read a number the wire never produced. Measured warnings (Min/Max)
and retractable warnings (first-wins) are immune by construction; only the
additive channel was wrong.

Separately, the shared UART walk refuses a frame whose sampling points fall
past the end of its segment -- correctly, because sampling across a gap would
invent a byte -- but it did so with a bare `continue`: no counter, no warning,
and the R603 guard notice cannot see it either because that notice is fed only
by owned, COMPLETED rows.

THE SHAPE OF THE FIX
--------------------
Filtering counts at the merge is impossible: a count arrives as a total with
no sample attached. So the ownership range travels the OTHER way -- the window
tells the decoder which slice-local samples it will keep
(`config.RestrictCountsTo`), the decoder adopts it into its result, and each
counted event is anchored to a sample and admitted only by `CountsSample`.
The interval is the SAME half-open [OwnedStart, OwnedEnd) the row filter uses,
so rows and counts cannot disagree at a boundary.

HOW THIS FILE PROVES IT (no .NET in the sandbox)
------------------------------------------------
  A. A transliteration of the merge, the ownership predicates, the SPI seam
     count and the UART frame geometry, run on the same fixtures the card
     uses, with a CONTROL showing the pre-R713 sum was 2.
  B. String and structural laws read from the real sources, with comments
     stripped (`code_only`) and a control proving each phrase is in the raw
     text and absent from the stripped text where that matters.
  C. The self-test card is INTERPRETED, not assumed: every SelfTest.Check in
     CountedOwnershipTests is located, its condition translated, and evaluated
     against the model above. A condition that cannot be parsed is a FAIL, not
     a skip, and the section asserts a minimum number of modelled assertions
     so it cannot pass vacuously.
================================================================================
"""
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))

SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
IDECODER = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "IDecoder.cs")
SPI = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
JTAG = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "JtagDecoder.cs")
PARBUS = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "ParallelBusDecoder.cs")
MANCH = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "ManchesterDecoder.cs")
LIN = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "LinDecoder.cs")
UARTB = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "UartBytes.cs")
UARTD = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "UartDecoder.cs")
MODBUS = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "ModbusDecoder.cs")
PLANNER = os.path.join(SRC, "OcsFFT.Core", "Signals", "DeepDecodePlanner.cs")
APPVIEW = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
CASES = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
SELFTEST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTest.cs")

PASS = []
FAIL = []


def ok(label, cond, detail=""):
    (PASS if cond else FAIL).append(label + (("  [" + str(detail) + "]") if detail else ""))


def read(path):
    try:
        return io.open(path, encoding="utf-8-sig").read()
    except Exception as exc:                                   # never die on IO
        ok("read " + os.path.basename(path), False, exc)
        return ""


def code_only(text):
    """C# with // and /* */ comments and string/char literals blanked, line
    structure preserved. A string LAW must read code, not prose."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i))
            i = j
        elif c == "/" and i + 1 < n and text[i + 1] == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append("".join(ch if ch == "\n" else " " for ch in text[i:j]))
            i = j
        elif c == '"':
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"' or text[j] == "\n":
                    j += 1
                    break
                j += 1
            out.append('""' + " " * max(0, j - i - 2))
            i = j
        elif c == "'":
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == "'":
                    j += 1
                    break
                j += 1
            out.append(" " * (j - i))
            i = j
        else:
            out.append(c)
            i += 1
    return "".join(out)


def block_after(text, anchor, opener="{"):
    """Brace-matched block following `anchor`. Slicing N characters would
    swallow the next method."""
    i = text.find(anchor)
    if i < 0:
        return ""
    j = text.find(opener, i)
    if j < 0:
        return ""
    d, k = 0, j
    while k < len(text):
        if text[k] == "{":
            d += 1
        elif text[k] == "}":
            d -= 1
            if d == 0:
                return text[i:k + 1]
        k += 1
    return text[i:]


# =============================================================================
# SECTION A — the mechanics, transliterated
# =============================================================================
print("=" * 78)
print("A. THE MECHANICS, TRANSLITERATED")
print("=" * 78)

LONG_MIN = -(2 ** 63)
LONG_MAX = 2 ** 63 - 1


class DecodeWindow(object):
    """DeepDecodePlanner.DecodeWindow — the row filter."""

    def __init__(self, start, end, owned_start, owned_end, index=0):
        self.Start, self.End = start, end
        self.OwnedStart, self.OwnedEnd = owned_start, owned_end
        self.Index = index

    @property
    def OwnedLength(self):
        return self.OwnedEnd - self.OwnedStart

    def Owns(self, sample):
        return self.OwnedStart <= sample < self.OwnedEnd


class CountedWarning(object):
    """IDecoder.cs CountedWarning, including R713's PlusRefused."""

    def __init__(self, segments, counts):
        if len(segments) != len(counts) + 1:
            raise ValueError("segments must be one longer than counts")
        self.Segments, self.Counts = list(segments), list(counts)
        self.PlusRefused = False

    @property
    def Identity(self):
        return "\u0001".join(self.Segments)

    def Render(self):
        out = []
        for i, seg in enumerate(self.Segments):
            out.append(seg)
            if i < len(self.Counts):
                out.append(str(self.Counts[i]))
        return "".join(out)

    def Plus(self, other):
        if other is None or len(other.Counts) != len(self.Counts):
            self.PlusRefused = True                            # R713 (B/MIN-4)
            return self
        return CountedWarning(self.Segments,
                              [a + b for a, b in zip(self.Counts, other.Counts)])


class DecoderConfig(object):
    def __init__(self):
        self._start, self._end = LONG_MIN, LONG_MAX

    def RestrictCountsTo(self, s, e):
        self._start, self._end = s, e

    def CountEverySample(self):
        self._start, self._end = LONG_MIN, LONG_MAX

    @property
    def CountsEverySample(self):
        return self._start == LONG_MIN and self._end == LONG_MAX

    CountedOwnedStart = property(lambda self: self._start)
    CountedOwnedEnd = property(lambda self: self._end)


class DecoderResult(object):
    def __init__(self):
        self._start, self._end = LONG_MIN, LONG_MAX
        self.Warnings, self.CountedWarnings, self.Rows = [], [], []

    def RestrictCountsTo(self, s, e):
        self._start, self._end = s, e

    def CountsSample(self, sample):
        return self._start <= sample < self._end

    @property
    def CountsEverySample(self):
        return self._start == LONG_MIN and self._end == LONG_MAX

    def AddCountedWarning(self, segments, counts):
        cw = CountedWarning(segments, counts)
        self.CountedWarnings.append(cw)
        self.Warnings.append(cw.Render())


def build_seam_index_array(total, segment_starts):
    """LogicFilter.BuildSeamIndexArray, the SegmentStarts branch."""
    if total <= 1 or segment_starts is None or not segment_starts:
        return []
    valid, last, sorted_ok = [], 0, True
    for s in segment_starts:
        if s <= 0 or s >= total:
            continue
        if s <= last:
            sorted_ok = False
        valid.append(s)
        last = s
    if not valid:
        return []
    if not sorted_ok:
        return sorted(set(valid))
    return valid


SEAM_SEGMENTS = ["SPI capture has ", " discontinuity boundary/boundaries. ..."]


def spi_seam_count(slice_len, local_seams, owned_start, owned_end):
    """SpiDecoder's post-R713 seam count: build the array, then admit only
    the seams this window owns."""
    r = DecoderResult()
    r.RestrictCountsTo(owned_start, owned_end)
    seams = build_seam_index_array(slice_len, local_seams)
    owned = 0
    for s in seams:
        if r.CountsSample(s):
            owned += 1
    if owned > 0:
        r.AddCountedWarning(SEAM_SEGMENTS, [owned])
    return r, len(seams), owned


def merge(parts):
    """DecodePlanned's counted-warning channel: reserve a slot on first
    sight, rewrite it with the total at the end."""
    totals, slot, order, refusals = {}, {}, [], 0
    merged = DecoderResult()
    for part in parts:
        for cw in part.CountedWarnings:
            if cw.Identity in totals:
                s = totals[cw.Identity].Plus(cw)
                if s.PlusRefused:
                    refusals += 1
                totals[cw.Identity] = s
            else:
                totals[cw.Identity] = cw
                order.append(cw.Identity)
                slot[cw.Identity] = len(merged.Warnings)
                merged.Warnings.append(cw.Render())
    for key in order:
        merged.CountedWarnings.append(totals[key])
        merged.Warnings[slot[key]] = totals[key].Render()
    return merged, refusals


# ---- A1. the two filters are one filter ------------------------------------
w = DecodeWindow(1000, 3000, 1500, 2500)
probe = DecoderResult()
probe.RestrictCountsTo(w.OwnedStart - w.Start, w.OwnedEnd - w.Start)
agree = all(w.Owns(a) == probe.CountsSample(a - w.Start)
            for a in range(w.Start, w.End))
ok("A1 the row filter and the count filter agree on all %d slice samples"
   % (w.End - w.Start), agree)
ok("A1 the interval is half-open at BOTH ends",
   w.Owns(1500) and not w.Owns(2500)
   and probe.CountsSample(500) and not probe.CountsSample(1500))

# ---- A2. the defaults leave an unwindowed decode alone ---------------------
fresh_cfg, fresh_res = DecoderConfig(), DecoderResult()
ok("A2 a fresh config counts every sample",
   fresh_cfg.CountsEverySample and fresh_cfg.CountedOwnedStart == LONG_MIN
   and fresh_cfg.CountedOwnedEnd == LONG_MAX)
ok("A2 a fresh result counts every sample",
   fresh_res.CountsEverySample and fresh_res.CountsSample(0)
   and fresh_res.CountsSample(262143))
fresh_cfg.RestrictCountsTo(10, 20)
ok("A2 a restricted config says so", not fresh_cfg.CountsEverySample)
fresh_cfg.CountEverySample()
ok("A2 and the merge can hand it back", fresh_cfg.CountsEverySample)

# ---- A3. THE DEFECT: the seam in the guard overlap -------------------------
# 4,000 samples, one seam at 2,000. Window A = [0, 2400) owning [0, 2000);
# window B = [1600, 4000) owning [2000, 4000).
WIN_A = DecodeWindow(0, 2400, 0, 2000, 0)
WIN_B = DecodeWindow(1600, 4000, 2000, 4000, 1)
ok("A3 the owned ranges TILE the record with no hole and no overlap",
   WIN_A.OwnedEnd == WIN_B.OwnedStart and WIN_A.OwnedStart == 0
   and WIN_B.OwnedEnd == 4000)
ok("A3 and the SLICES do overlap, which is what makes the bug possible",
   WIN_B.Start < WIN_A.End, "overlap %d samples" % (WIN_A.End - WIN_B.Start))

SEAM_ABS = 2000
parts_fixed, parts_old = [], []
seen_by = {}
for win, name in ((WIN_A, "A"), (WIN_B, "B")):
    local = [SEAM_ABS - win.Start] if win.Start < SEAM_ABS < win.End else []
    r, saw, owned = spi_seam_count(win.End - win.Start, local,
                                   win.OwnedStart - win.Start,
                                   win.OwnedEnd - win.Start)
    seen_by[name] = (saw, owned)
    parts_fixed.append(r)
    old = DecoderResult()                                      # pre-R713: no filter
    if saw:
        old.AddCountedWarning(SEAM_SEGMENTS, [saw])
    parts_old.append(old)

ok("A3 CONTROL: BOTH windows decode the seam (A saw %d, B saw %d)"
   % (seen_by["A"][0], seen_by["B"][0]),
   seen_by["A"][0] == 1 and seen_by["B"][0] == 1)
ok("A3 pre-R713 the merge summed them to 2 — the defect, reproduced",
   merge(parts_old)[0].CountedWarnings[0].Counts[0] == 2,
   "old total %d" % merge(parts_old)[0].CountedWarnings[0].Counts[0])
post = merge(parts_fixed)[0]
post_total = post.CountedWarnings[0].Counts[0] if post.CountedWarnings else 0
ok("A3 post-R713 the merge reports 1 — the capture's own seam count",
   post_total == 1, "new total %d" % post_total)
ok("A3 and the counter is B, which OWNS sample 2,000 — first sight is not "
   "ownership (A saw it first, its slice runs to 2,400)",
   seen_by["A"][1] == 0 and seen_by["B"][1] == 1,
   "owned A %d, B %d" % (seen_by["A"][1], seen_by["B"][1]))
ok("A3 the merged warning still renders ONCE, in its reserved slot",
   len(post.Warnings) == 1 and post.Warnings[0] == post.CountedWarnings[0].Render())

# A seam exactly on a boundary must belong to exactly one window, whichever
# boundary it lands on. Sweep every position in the overlap.
both, neither = [], []
for seam in range(WIN_B.Start, WIN_A.End):
    owners = [win for win in (WIN_A, WIN_B) if win.Owns(seam)]
    if len(owners) > 1:
        both.append(seam)
    if not owners:
        neither.append(seam)
ok("A3 across the whole overlap no sample is owned twice and none is orphaned",
   not both and not neither,
   "double %d, orphan %d" % (len(both), len(neither)))

# ---- A4. B/MIN-4 -----------------------------------------------------------
two = CountedWarning(["x ", " y ", " z"], [1, 2])
good = two.Plus(CountedWarning(["x ", " y ", " z"], [10, 20]))
ok("A4 a matching shape adds element-wise and reports no refusal",
   not good.PlusRefused and good.Counts == [11, 22])
bad = two.Plus(CountedWarning(["x ", " z"], [5]))
ok("A4 a mismatched shape refuses, keeps the running total, and SAYS so",
   bad.PlusRefused and bad.Counts == [1, 2])
nulled = two.Plus(None)
ok("A4 a null addend is refused the same way",
   nulled.PlusRefused and nulled.Counts == [1, 2])
mixed, nrefuse = merge([
    _mk for _mk in (
        (lambda: (lambda r: (r.AddCountedWarning(["p ", " q ", " r"], [1, 1]), r)[1])(
            DecoderResult()))(),
        (lambda: (lambda r: (r.AddCountedWarning(["p ", " q ", " r"], [2, 2]), r)[1])(
            DecoderResult()))(),
    )])
ok("A4 a well-formed pair merges with zero refusals",
   nrefuse == 0 and mixed.CountedWarnings[0].Counts == [3, 3])

# ---- A5. the UART frame refused at a segment end ---------------------------
SPB = 1000000.0 / 115200.0


def frame_geometry(start, spb, data_bits=8, parity=False, stop_bits=1):
    """The sampling points UartBytes.ExtractCore needs for one frame."""
    start_centre = int((start + 0.5 * spb) // 1)
    last_data = int((start + (0.5 + data_bits) * spb) // 1)
    parity_idx = int((start + (1.5 + data_bits) * spb) // 1) if parity else None
    stop_centre = int((start + (0.5 + data_bits + (1 if parity else 0) + 1) * spb) // 1)
    return start_centre, last_data, parity_idx, stop_centre


def uart_drops(n, starts, owned_start=LONG_MIN, owned_end=LONG_MAX, spb=SPB):
    """Which of these frames the walk must refuse, and which refusals this
    window owns."""
    owner = DecoderResult()
    owner.RestrictCountsTo(owned_start, owned_end)
    refused, owned, first = 0, 0, -1
    for s in starts:
        sc, ld, _p, stop = frame_geometry(s, spb)
        if sc >= n or ld >= n or stop >= n:
            refused += 1
            if owner.CountsSample(s):
                owned += 1
                if first < 0:
                    first = s
    return refused, owned, first


N_U, GOOD_START, CUT_START = 1200, 100, 1160
_g = frame_geometry(GOOD_START, SPB)
_c = frame_geometry(CUT_START, SPB)
ok("A5 the frame at %d finishes inside the record (stop centre %d < %d)"
   % (GOOD_START, _g[3], N_U), _g[3] < N_U)
ok("A5 the frame at %d does NOT (a sampling point lands at %d >= %d)"
   % (CUT_START, max(_c[1], _c[3]), N_U), max(_c[1], _c[3]) >= N_U)
refused, owned, first = uart_drops(N_U, [GOOD_START, CUT_START])
ok("A5 exactly one frame is refused, anchored at its START BIT",
   refused == 1 and owned == 1 and first == CUT_START,
   "refused %d owned %d first %d" % (refused, owned, first))
_r2, owned2, _f2 = uart_drops(N_U, [GOOD_START, CUT_START], 0, 1000)
ok("A5 a window owning [0, 1000) does not count the tail's refusal",
   owned2 == 0, "owned %d" % owned2)
_r3, owned3, _f3 = uart_drops(N_U, [GOOD_START, CUT_START], 1000, 1200)
ok("A5 the window that owns [1000, 1200) does — the refusal is owned exactly "
   "once across the pair", owned3 == 1 and owned2 + owned3 == 1)

# =============================================================================
# SECTION B — the laws, read from the real sources
# =============================================================================
print()
print("=" * 78)
print("B. THE LAWS, READ FROM THE SOURCES")
print("=" * 78)

idec_raw, idec = read(IDECODER), ""
idec = code_only(idec_raw)
app_raw = read(APPVIEW)
app = code_only(app_raw)
plan_raw = read(PLANNER)
plan = code_only(plan_raw)

ok("B1 DecoderConfig carries the range",
   "public void RestrictCountsTo(long ownedStartSample, long ownedEndSample)" in idec
   and "public void CountEverySample()" in idec
   and "public long CountedOwnedStart" in idec and "public long CountedOwnedEnd" in idec)
ok("B1 DecoderResult answers the per-event question",
   "public bool CountsSample(long sample)" in idec
   and "return sample >= _countedOwnedStart && sample < _countedOwnedEnd;" in idec)

owns_block = block_after(plan, "public bool Owns(long sample)")
counts_block = block_after(idec, "public bool CountsSample(long sample)")
owns_expr = re.search(r"return\s+(.+?);", owns_block, re.S)
counts_expr = re.search(r"return\s+(.+?);", counts_block, re.S)
ok("B2 both predicates are a single half-open comparison",
   bool(owns_expr) and bool(counts_expr)
   and owns_expr.group(1).count(">=") == 1 and owns_expr.group(1).count("<") >= 1
   and counts_expr.group(1).count(">=") == 1 and counts_expr.group(1).count("<") >= 1,
   " / ".join(" ".join(e.group(1).split()) for e in (owns_expr, counts_expr)
             if e))

# Structural: the restrict/restore pair must sit INSIDE the window loop and
# straddle the InvokeDecoder call. "Is this line inside that loop?" is a
# brace-matching question, never a line-number one.
loop = block_after(app, "for (int wi = 0; wi < plan.Count; wi++)")
ok("B3 the window loop was located by brace matching", len(loop) > 400,
   "%d chars" % len(loop))
ok("B3 the restrict/restore pair lives inside it",
   loop.count("config.RestrictCountsTo(") == 1
   and loop.count("config.CountEverySample();") == 1)
_need = ("config.RestrictCountsTo(", "InvokeDecoder(", "config.CountEverySample();")
if all(s in loop for s in _need):
    ok("B3 and it straddles the decode: restrict -> InvokeDecoder -> restore",
       loop.index(_need[0]) < loop.index(_need[1]) < loop.index(_need[2]))
else:
    ok("B3 and it straddles the decode", False,
       "missing from the loop: " + ", ".join(s for s in _need if s not in loop))
ok("B3 the range is translated into SLICE-LOCAL coordinates",
   "config.RestrictCountsTo(win.OwnedStart - win.Start, win.OwnedEnd - win.Start);"
   in loop)

# The single-window short-circuit must be untouched: R625/R627's law.
single = block_after(app, "if (plan == null || plan.Count <= 1)")
ok("B4 the plan.Count <= 1 short-circuit was located", "InvokeDecoder(" in single)
ok("B4 and it carries NO R713 call — an unwindowed decode is unchanged",
   "RestrictCountsTo" not in single and "CountEverySample" not in single)

# Every production AddCountedWarning producer adopts the range.
producers = {
    "SpiDecoder.cs": read(SPI), "JtagDecoder.cs": read(JTAG),
    "ParallelBusDecoder.cs": read(PARBUS), "ManchesterDecoder.cs": read(MANCH),
    "LinDecoder.cs": read(LIN), "UartDecoder.cs": read(UARTD),
    "ModbusDecoder.cs": read(MODBUS),
}
for name in sorted(producers):
    c = code_only(producers[name])
    ok("B5 %s adopts the window's range at its entry point" % name,
       c.count("result.RestrictCountsTo(config.CountedOwnedStart, "
               "config.CountedOwnedEnd);") == 1)

spi_c = code_only(producers["SpiDecoder.cs"])
gated = len(re.findall(r"CountsSample\(", spi_c))
ok("B5 SpiDecoder anchors every counted event (%d CountsSample sites)" % gated,
   gated >= 10, gated)
def seam_gate_is_live(code, who):
    """`ownedSeams++` must sit behind a CountsSample test, not merely exist.
    Counting the variable is not the law; the gate is."""
    bumps = re.findall(r"[^\n]*ownedSeams\+\+[^\n]*", code)
    ok("B5 %s declares the owned-seam accumulator" % who, "long ownedSeams = 0;" in code)
    ok("B5 %s increments it exactly once" % who, len(bumps) == 1, len(bumps))
    gated = bool(bumps) and all(
        re.search(r"if\s*\(\s*result\.CountsSample\(seams\[\w+\]\)\s*\)", b)
        for b in bumps)
    ok("B5 %s GATES that increment on CountsSample — the seam in the guard "
       "overlap is counted by one window, not both" % who, gated,
       "; ".join(b.strip()[:60] for b in bumps) or "no increment found")
    ok("B5 %s never reports the raw seams.Length" % who,
       "AddCountedWarning(\"" not in code or "seams.Length," not in code)


seam_gate_is_live(spi_c, "SpiDecoder")
seam_gate_is_live(code_only(producers["ManchesterDecoder.cs"]), "ManchesterDecoder")
ok("B5 the SPI sentence renders the OWNED total",
   'result.AddCountedWarning("SPI capture has ", ownedSeams,' in producers["SpiDecoder.cs"])
ok("B5 and the Manchester sentence likewise",
   'result.AddCountedWarning("Manchester capture has ", ownedSeams,'
   in producers["ManchesterDecoder.cs"])

# ---- the comment control: a law must read CODE, not prose ------------------
PHRASE = "win.Owns(startSample)"
ok("B6 CONTROL: the phrase '%s' appears in the raw App source" % PHRASE,
   PHRASE in app_raw)
ok("B6 CONTROL: the stripped text keeps the THREE real ownership filters "
   "(rows, annotations, bit guides) and loses exactly the one comment that "
   "quotes them — so code_only() strips prose and not code",
   app.count(PHRASE) == 3 and app_raw.count(PHRASE) == 4,
   "raw %d, code %d" % (app_raw.count(PHRASE), app.count(PHRASE)))
ok("B6 CONTROL: and the three survivors are all the guard clause, not prose",
   code_only(app_raw).count("if (!win.Owns(startSample)) continue;") == 3)

# ---- B/MIN-4 ---------------------------------------------------------------
plus = block_after(idec, "public CountedWarning Plus(CountedWarning other)")
ok("B7 Plus() still refuses rather than throwing",
   "return this;" in plus and "throw" not in plus)
ok("B7 but the refusal is recorded", "PlusRefused = true;" in plus)
ok("B7 the merge reads it and reports it",
   "if (sum.PlusRefused) countedShapeRefusals++;" in app
   and "countedShapeRefusals > 0" in app)
refusal_msg = re.search(r'"Decode merge: "(.{0,400})', app_raw, re.S)
ok("B7 and the sentence says which WAY the error runs (the totals are low)",
   bool(refusal_msg) and "LOW" in refusal_msg.group(1))

# ---- B/M-2 -----------------------------------------------------------------
ub_raw = read(UARTB)
ub = code_only(ub_raw)
ok("B8 the drop ledger exists and is anchored at the start bit",
   "public sealed class UartFrameDrops" in ub
   and "public void Note(long startSample)" in ub
   and "FirstStartSample" in ub)
notes = ub.count("drops.Note(start);")
ok("B8 all four segment-end refusals are counted (%d)" % notes, notes == 4, notes)
exits = len(re.findall(r"s = segmentEnd;\s*idleRun = -1;\s*continue;", ub))
ok("B8 and that is EVERY segment-end exit in the walk (%d)" % exits, exits == 4, exits)
ok("B8 each refusal is itself ownership-filtered",
   ub.count("if (owner == null || owner.CountsSample(start)) drops.Note(start);") == 4)
_drop_fn = block_after(ub, "internal static void AddFrameDropWarning(DecoderResult result")
ok("B8 AddFrameDropWarning was located by brace matching", len(_drop_fn) > 120,
   "%d chars" % len(_drop_fn))
ok("B8 the warning rides the COUNTED channel, so two windows' refusals add",
   _drop_fn.count("result.AddCountedWarning(") == 1)
ok("B8 and NOT the plain channel, which would overwrite instead of adding — "
   "a plain Warnings.Add here would silently restore the defect in a new place",
   "result.Warnings.Add(" not in _drop_fn and "Warnings.Add(" not in _drop_fn)
ok("B8 and it is silent when nothing was refused",
   "if (result == null || drops == null || !drops.Any) return;" in ub)
for name, path in (("UartDecoder.cs", UARTD), ("ModbusDecoder.cs", MODBUS),
                   ("LinDecoder.cs", LIN)):
    c = code_only(read(path))
    ok("B8 %s asks for the drops and reports them" % name,
       "UartFrameDrops drops;" in c and "AddFrameDropWarning(" in c)
ok("B8 the old parameterless doors survive for callers that do not care",
   "UartFrameDrops ignored;" in ub and ub.count("UartFrameDrops ignored;") == 2)

# ---- registration ----------------------------------------------------------
st = code_only(read(SELFTEST))
ok("B9 the card is registered exactly once",
   st.count("CountedOwnershipTests.Run") == 1)
cases_raw = read(CASES)
ok("B9 and the class it names exists at class indentation",
   re.search(r"^    internal static class CountedOwnershipTests\s*$",
             cases_raw, re.M) is not None)

# =============================================================================
# SECTION C — the card, INTERPRETED
# =============================================================================
print()
print("=" * 78)
print("C. THE SELF-TEST CARD, INTERPRETED STATEMENT BY STATEMENT")
print("=" * 78)

card = block_after(cases_raw, "internal static class CountedOwnershipTests")
ok("C0 the card was located by brace matching", len(card) > 2000, "%d chars" % len(card))

# --- C#-shaped collections, so the card's own expressions read directly ----
class CList(list):
    @property
    def Count(self):
        return len(self)


class CArr(list):
    @property
    def Length(self):
        return len(self)


class MDrops(object):
    def __init__(self, count, first):
        self.Count, self.FirstStartSample = count, first


class MCounted(object):
    def __init__(self, cw):
        self._cw = cw
        self.Counts = CArr(cw.Counts)
        self.PlusRefused = cw.PlusRefused

    def Render(self):
        return self._cw.Render()


class MResult(object):
    def __init__(self, r):
        self.Warnings = CList(SStr(x) for x in r.Warnings)
        self.CountedWarnings = CList(MCounted(c) for c in r.CountedWarnings)


class SStr(str):
    """A string whose IndexOf is the real one."""

    def IndexOf(self, needle, _cmp=None):
        return str.find(self, needle)


# --- the model the card's statements describe, built in the card's order ---
MODEL = {}
_win = DecodeWindow(1000, 3000, 1500, 2500, 0)
_probe = DecoderResult()
_probe.RestrictCountsTo(1500 - 1000, 2500 - 1000)
MODEL["win"] = _win
MODEL["probe"] = _probe
MODEL["agree"] = all(_win.Owns(a) == _probe.CountsSample(a - 1000)
                     for a in range(1000, 3000))
MODEL["open"] = DecoderResult()
MODEL["cfg"] = DecoderConfig()                     # mutated as the card walks

MODEL["seamsOnce"] = spi_seam_count(4000, [2000], LONG_MIN, LONG_MAX)[2]
MODEL["a"], MODEL["b"] = seen_by["A"][1], seen_by["B"][1]
MODEL["aRaw"], MODEL["bRaw"] = seen_by["A"][0], seen_by["B"][0]

_two = CountedWarning(["x ", " y ", " z"], [1, 2])
MODEL["good"] = MCounted(_two.Plus(CountedWarning(["x ", " y ", " z"], [10, 20])))
MODEL["bad"] = MCounted(_two.Plus(CountedWarning(["x ", " z"], [5])))
MODEL["nulled"] = MCounted(_two.Plus(None))

_ref, _own, _first = uart_drops(N_U, [GOOD_START, CUT_START])
MODEL["drops"] = MDrops(_own, _first)
MODEL["bytes"] = CList([0])                        # the complete 'A' decodes
MODEL["notMine"] = MDrops(uart_drops(N_U, [GOOD_START, CUT_START], 0, 1000)[1], -1)

_spoken = DecoderResult()
_spoken.AddCountedWarning(
    ["UART D3: ", " frame(s) began inside the capture but needed a sample PAST "
     "the end of their segment. The first begins at sample ", "."],
    [MODEL["drops"].Count, MODEL["drops"].FirstStartSample])
MODEL["spoken"] = MResult(_spoken)
MODEL["quiet"] = MResult(DecoderResult())
MODEL["Math"] = type("M", (), {"Min": staticmethod(min)})
MODEL["StringComparison"] = type("SC", (), {"Ordinal": 0})
MODEL["long"] = type("L", (), {"MaxValue": LONG_MAX, "MinValue": LONG_MIN})

# --- walk the card: apply each mutation where it occurs, check where it does -
MUTATIONS = {
    "cfg.RestrictCountsTo(10L, 20L);": lambda m: m["cfg"].RestrictCountsTo(10, 20),
    "cfg.CountEverySample();": lambda m: m["cfg"].CountEverySample(),
}
EVENTS = []
for name in MUTATIONS:
    i = card.find(name)
    ok("C1 the card's mutation `%s` occurs exactly once" % name,
       i >= 0 and card.count(name) == 1, card.count(name))
    if i >= 0:
        EVENTS.append((i, "mut", name))

CHECK = re.compile(r"SelfTest\.Check\(", re.S)
conds, pos = [], 0
while True:
    m = CHECK.search(card, pos)
    if not m:
        break
    i, depth, j = m.end(), 1, m.end()
    while j < len(card) and depth:
        if card[j] == "(":
            depth += 1
        elif card[j] == ")":
            depth -= 1
        j += 1
    args, d2, st_, parts = card[i:j - 1], 0, 0, []
    for k, ch in enumerate(args):          # commas must be matched by DEPTH,
        if ch in "([":                     # not by a character class
            d2 += 1
        elif ch in ")]":
            d2 -= 1
        elif ch == "," and d2 == 0:
            parts.append(args[st_:k])
            st_ = k + 1
    parts.append(args[st_:])
    cond = " ".join(parts[0].split())
    conds.append(cond)
    EVENTS.append((m.start(), "check", cond))
    pos = j

EVENTS.sort(key=lambda e: e[0])
print("  %d SelfTest.Check calls found in the card" % len(conds))
ok("C1 the card's assertions were parsed (non-zero, so C cannot pass vacuously)",
   len(conds) >= 14, len(conds))


def to_python(expr):
    """C# boolean expression -> Python. Every substitution is declared here;
    anything left untranslatable raises, and the caller records a FAIL."""
    e = re.sub(r'"(?:[^"\\]|\\.)*"', lambda m: "'" + m.group(0)[1:-1]
               .replace("\\\"", '"').replace("'", "\\'") + "'", expr)
    e = e.replace("long.MaxValue", str(LONG_MAX)).replace("long.MinValue", str(LONG_MIN))
    e = re.sub(r"\b(\d+)L\b", r"\1", e)
    e = e.replace("&&", " and ").replace("||", " or ")
    e = re.sub(r"!(?=[A-Za-z_(])", " not ", e)
    return e


modelled, unparsed = 0, []
for _at, kind, payload in EVENTS:
    if kind == "mut":
        MUTATIONS[payload](MODEL)
        continue
    py = to_python(payload)
    try:
        value = eval(py, {"__builtins__": {}}, dict(MODEL))     # noqa: S307
    except Exception as exc:
        unparsed.append((payload, py, exc))
        continue
    modelled += 1
    ok("C2.%02d  %s" % (modelled, payload[:84]), bool(value))

for payload, py, exc in unparsed:
    ok("C2 UNPARSED — a condition the model cannot evaluate is a FAILURE, "
       "never a skip: %s" % payload[:70], False,
       "%s: %s" % (type(exc).__name__, exc))

ok("C3 every one of the card's assertions was modelled and verified",
   modelled == len(conds) and modelled >= 14,
   "modelled %d of %d" % (modelled, len(conds)))

# --- C7: the card's assertions must be TIGHT, not merely true --------------
# Evaluating a condition proves it holds of the model. It does NOT prove the
# condition says anything: `drops.FirstStartSample >= -1L` is true and empty.
# So the quantities this round exists to pin are checked for a two-sided
# bound, and the controls for the exact values they were written to assert.
def pins(var, conds_):
    """Every condition mentioning `var`, flattened."""
    return [c for c in conds_ if re.search(r"\b" + re.escape(var) + r"\b", c)]


def two_sided(var, conds_):
    """Is `var` bounded from BOTH directions, or equated outright?"""
    low = high = eq = False
    for c in pins(var, conds_):
        for m in re.finditer(re.escape(var) + r"\s*(==|>=|<=|>|<)", c):
            op = m.group(1)
            if op == "==":
                eq = True
            elif op in (">=", ">"):
                low = True
            else:
                high = True
    return eq or (low and high)


for _v in ("drops.FirstStartSample", "a", "b", "aRaw", "bRaw", "seamsOnce",
           "notMine.Count"):
    ok("C7 the card bounds `%s` on both sides (or pins it exactly) — a "
       "one-sided assertion would pass while saying nothing" % _v,
       two_sided(_v, conds), "; ".join(c[:46] for c in pins(_v, conds)) or "unmentioned")

# The control that makes A3 meaningful: both windows must be asserted to see
# the seam, and their unfiltered sum asserted to be 2.
_ctrl = [c for c in conds if "aRaw" in c and "bRaw" in c]
ok("C7 the card keeps ONE control asserting both windows decode the overlap",
   len(_ctrl) == 1, len(_ctrl))
ok("C7 and that control pins each window to 1 and the raw sum to 2 — the "
   "defect's own number, so the control cannot be weakened into a tautology",
   bool(_ctrl) and "aRaw == 1" in _ctrl[0] and "bRaw == 1" in _ctrl[0]
   and "aRaw + bRaw == 2" in _ctrl[0],
   _ctrl[0][:88] if _ctrl else "(none)")

# And the fixed sum is asserted to be exactly 1, not merely "less than 2".
_sum = [c for c in conds if re.search(r"\ba \+ b\b", c)]
ok("C7 the card pins the FIXED total to exactly 1", len(_sum) == 1
   and "a + b == 1" in _sum[0], _sum[0][:70] if _sum else "(none)")

# The UART anchor must be pinned inside the last frame's span, not to the universe.
_anchor = [c for c in conds if "FirstStartSample" in c]
ok("C7 the UART anchor is pinned to a window narrower than the record",
   len(_anchor) == 1 and "1100" in _anchor[0] and "1200" in _anchor[0],
   _anchor[0][:76] if _anchor else "(none)")

# The card's fixture arithmetic, re-derived rather than trusted.
ok("C4 the card's window pair really does overlap by 400 samples",
   "new DecodeWindow(1000L, 3000L, 1500L, 2500L, 0)" in card
   and "SeamsSeenBy(spi, map, words, 0, 2400, 0, 2000)" in card
   and "SeamsSeenBy(spi, map, words, 1600, 4000, 2000, 4000)" in card)
ok("C5 the card keeps the CONTROL that both windows see the seam unfiltered",
   "long.MinValue, long.MaxValue" in card and "aRaw" in card and "bRaw" in card)
ok("C6 the card's UART fixture puts the cut frame where the record ends",
   "MarkFrame(u, 1160, 8.68, 0x42)" in card and "int nU = 1200;" in card)

# =============================================================================
print()
print("=" * 78)
print("PASS %d   FAIL %d" % (len(PASS), len(FAIL)))
print("=" * 78)
for f in FAIL:
    print("  FAIL  " + f)
sys.exit(1 if FAIL else 0)
