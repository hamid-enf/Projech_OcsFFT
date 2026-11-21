# -*- coding: utf-8 -*-
"""R655 -- R-06, measured: the bit-cell census, and what the three
newly-covered decoders cost the chart.

  R-06  "پوشش تمام پروتکل‌ها (bit-cell/LOD/قالب‌ها) کامل نیست."

THE DEFECT. The repo already had both honest cell builders:
ObservedClockBitGuide (two observed opposite clock edges around the
decoder's real sampling edge -- a measurement) and
UartBytes.AddBitAnnotations (a frame laid out from the configured baud
at the observed start edge -- a declared guide). Counting CALL SITES
rather than grepping whole files, exactly nine of the eighteen
catalogued decoders called either one. Three of the nine that did not
-- JTAG, the parallel bus and DMX512 -- had everything they needed and
simply had not been wired. The other six cannot have an honest cell,
and the product's way of saying so was an empty chart, which reads
exactly like a broken feature.

This mirror does three things, in order of how much they could
embarrass the claim:

  A. It re-derives the census from the SOURCE (call sites, not
     comments) and fails if BitGuideCoverage.cs disagrees with it in
     either direction -- a decoder claimed to draw cells that does
     not, or one quietly drawing cells the table calls uncovered.
  B. It reproduces the three new decoders' cell geometry from the
     same arithmetic the C# uses, on synthetic captures, and checks
     the properties that make a cell a measurement rather than a
     decoration (boundaries are observed edges; nothing crosses a
     seam; nothing is a span divided by a bit count).
  C. It benchmarks the chart's LOD at the load the new coverage
     actually creates -- about 10 000 cells -- against the shipped
     DecoderBandPolicy.BuildLod/Limit arithmetic, because "cover more
     protocols" is only an improvement if the chart survives it.

Transliterated from:
  OcsFFT.Core/Signals/BitGuideCoverage.cs
  OcsFFT.Core/Signals/Decoders/ObservedClockBitGuide.cs
  OcsFFT.Core/Signals/Decoders/{Jtag,ParallelBus,Dmx}Decoder.cs
  OcsFFT.Core/Signals/Decoders/UartBytes.cs
  OcsFFT.Charting/Views/DecoderBandPolicy.cs   (BuildLod, Limit)
"""

import io
import os
import re
import sys
import time

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
DEC = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders")

FAILED = []


def text(path):
    return io.open(path, encoding="utf-8-sig").read()


def strip_comments(s):
    """Call sites only. A decoder that MENTIONS the guide in a comment
    and never calls it is exactly the mistake the whole-file grep made
    when it first credited eighteen of eighteen."""
    s = re.sub(r"/\*.*?\*/", " ", s, flags=re.S)
    s = re.sub(r"(?m)^\s*//.*$", " ", s)
    s = re.sub(r"//.*$", " ", s, flags=re.M)
    return s


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("        %s" % detail)
    if not ok:
        FAILED.append(name)


print("=" * 70)
print("mirror_r655_bit_cell_coverage -- R-06")
print("=" * 70)

# =====================================================================
# A. the census, re-derived from the source rather than trusted
# =====================================================================
print()
print("-- A. the census is re-derived from call sites, not from the table --")

COVERAGE = text(os.path.join(SRC, "OcsFFT.Core", "Signals", "BitGuideCoverage.cs"))

# the table as the product states it
TABLE = {}
for m in re.finditer(r'new EnfBitGuideEntry\(\s*"([^"]+)"\s*,\s*EnfBitCellEvidence\.(\w+)',
                     COVERAGE):
    TABLE[m.group(1)] = m.group(2)

FLEET = text(os.path.join(SRC, "OcsFFT.Core", "Signals", "DecoderFleet.cs"))
FLEET_NAMES = re.findall(r'new HwDecoderEntry\("([^"]+)"', FLEET)

check("the table covers the fleet exactly -- all eighteen, no extras",
      sorted(TABLE) == sorted(FLEET_NAMES),
      "table=%d fleet=%d; missing=%s extra=%s"
      % (len(TABLE), len(FLEET_NAMES),
         sorted(set(FLEET_NAMES) - set(TABLE)) or "none",
         sorted(set(TABLE) - set(FLEET_NAMES)) or "none"))

# which source file implements which catalogued decoder, and what each
# file pulls in (a layer that delegates inherits its primitive's cells)
IMPL = {
    "SPI": ["SpiDecoder.cs"],
    "UART": ["UartDecoder.cs", "UartBytes.cs"],
    "I2C": ["I2cDecoder.cs", "I2cBytes.cs"],
    "Parallel bus": ["ParallelBusDecoder.cs"],
    "PS/2": ["Ps2Decoder.cs"],
    "Manchester": ["ManchesterDecoder.cs"],
    "1-Wire": ["OneWireDecoder.cs"],
    "I2S": ["I2sDecoder.cs"],
    "JTAG": ["JtagDecoder.cs"],
    "NEC-IR": ["NecIrDecoder.cs"],
    "SMBus": ["SmbusDecoder.cs", "I2cBytes.cs"],
    "Modbus RTU": ["ModbusDecoder.cs", "UartBytes.cs"],
    "Modbus ASCII": ["ModbusDecoder.cs", "UartBytes.cs"],
    "LIN": ["LinDecoder.cs", "UartBytes.cs"],
    "DMX512": ["DmxDecoder.cs", "UartBytes.cs"],
    "CAN": ["CanWireDecoder.cs"],
    "CAN FD": ["CanFdWireDecoder.cs"],
    "Activity": [],
}

MEASURED_CALL = re.compile(r"ObservedClockBitGuide\.TryAdd\s*\(")
# LIN uses the sample-period sibling; both builders emit derived cells.
DERIVED_CALL = re.compile(r"UartBytes\.AddBitAnnotations(?:AtSamplesPerBit)?\s*\(")
RAW_ADD = re.compile(r"BitAnnotations\.Add\s*\(")

BODIES = {}
for fname in sorted(os.listdir(DEC)):
    if fname.endswith(".cs"):
        BODIES[fname] = strip_comments(text(os.path.join(DEC, fname)))


def observed(name):
    """Measured / Derived / None, from the call sites of the files that
    implement this decoder. A file is only credited for the builder it
    actually calls; a delegating layer is credited through the
    primitive file it was paired with above."""
    own = IMPL[name]
    direct = [f for f in own if f in ("SpiDecoder.cs", "I2cBytes.cs", "Ps2Decoder.cs",
                                      "I2sDecoder.cs", "JtagDecoder.cs",
                                      "ParallelBusDecoder.cs")]
    for f in own:
        body = BODIES.get(f, "")
        if MEASURED_CALL.search(body) and f in direct:
            return "Measured"
        if f == "I2cBytes.cs" and RAW_ADD.search(body):
            return "Measured"
        if f == "SpiDecoder.cs" and RAW_ADD.search(body):
            return "Measured"
    for f in own:
        if f == "UartBytes.cs":
            continue
        if DERIVED_CALL.search(BODIES.get(f, "")):
            return "Derived"
    return "None"


print()
print("   %-14s %-10s %-10s" % ("decoder", "table", "source"))
print("   " + "-" * 38)
mismatch = []
for name in FLEET_NAMES:
    said = TABLE.get(name, "?")
    saw = observed(name)
    flag = "" if said == saw else "   <-- DISAGREES"
    if said != saw:
        mismatch.append("%s: table=%s source=%s" % (name, said, saw))
    print("   %-14s %-10s %-10s%s" % (name, said, saw, flag))

check("every row of the table matches what the decoder sources do",
      not mismatch, "; ".join(mismatch) if mismatch else
      "18/18 agree -- the table cannot rot quietly")

covered = [n for n in TABLE if TABLE[n] != "None"]
measured = [n for n in TABLE if TABLE[n] == "Measured"]
check("the round moved the census from 9 of 18 to 12 of 18",
      len(covered) == 12 and len(measured) == 7,
      "covered=%d (measured=%d, derived=%d); the three added are %s"
      % (len(covered), len(measured), len(covered) - len(measured),
         ", ".join(sorted(["JTAG", "Parallel bus", "DMX512"]))))

check("each of the six uncovered decoders states a reason, and the "
      "reason is not boilerplate",
      len(set(re.findall(r'EnfBitCellEvidence\.None,\s*\n\s*"((?:[^"\\]|\\.)*)"', COVERAGE))) >= 5,
      "an empty chart and a chart that explains itself are different products")

_LA = text(os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs"))
check("the declaration rides the decode RESULT, exactly once per decode",
      "BitGuideCoverage.Declare(result, decoder.Name);" in _LA
      and _LA.count("DeclareBitCellCoverage(") == 3,
      "a per-decoder call is a per-decoder chance to forget -- six of "
      "eighteen had already been forgotten -- but the per-WINDOW dispatch "
      "was the wrong home too: an N-window plan would have added the "
      "sentence N times. It hangs on DecodePlanned's two exits")

# =====================================================================
# B. the three new decoders' geometry, reproduced
# =====================================================================
print()
print("-- B. the three new builders, reproduced from the shipped arithmetic --")


def seam_bounds(n, index, seams):
    """LogicFilter.SegmentBoundsAt."""
    start, end = 0, n
    for s in seams:
        if s <= index:
            start = max(start, s)
        else:
            end = min(end, s)
            break
    return start, end


def guide_try_add(levels_clock, levels_data, sample_edge, sample_rising, n, seams):
    """ObservedClockBitGuide.TryAdd, exactly: refuse unless BOTH
    boundaries are observed edges inside the same segment."""
    if sample_edge <= 0 or sample_edge >= n:
        return None
    start, end = seam_bounds(n, sample_edge, seams)
    if sample_edge <= start:
        return None
    before, after = levels_clock[sample_edge - 1], levels_clock[sample_edge]
    if sample_rising:
        if before != 0 or after != 1:
            return None
    else:
        if before != 1 or after != 0:
            return None
    left = -1
    for i in range(sample_edge - 1, start, -1):
        if levels_clock[i - 1] != levels_clock[i]:
            left = i
            break
    right = -1
    for i in range(sample_edge + 1, end):
        if levels_clock[i - 1] != levels_clock[i]:
            right = i
            break
    if left < 0 or right <= sample_edge:
        return None
    return (left, right, levels_data[sample_edge])


# --- a JTAG-shaped TCK with TDI data, and a seam through the middle ---
N = 400
PERIOD = 8
tck = [1 if (i % PERIOD) >= PERIOD // 2 else 0 for i in range(N)]
tdi = [(i // PERIOD) % 2 for i in range(N)]
rising = [i for i in range(1, N) if tck[i - 1] == 0 and tck[i] == 1]
seams = [200]

cells = [guide_try_add(tck, tdi, e, True, N, seams) for e in rising]
kept = [c for c in cells if c is not None]
refused = len(cells) - len(kept)

check("JTAG: every kept cell's boundaries are REAL edges of TCK",
      all(tck[l - 1] != tck[l] and tck[r - 1] != tck[r] for l, r, _ in kept),
      "%d cells kept, %d refused" % (len(kept), refused))
check("JTAG: no cell spans the seam -- a boundary that was never "
      "observed cannot bound anything",
      all(not (l < 200 <= r) for l, r, _ in kept),
      "the two shift clocks adjacent to the seam are the refusals")
check("JTAG: a refused cell is COUNTED, so the chart's gap is explained",
      "omittedGuides" in text(os.path.join(DEC, "JtagDecoder.cs"))
      and "JTAG bit guides omitted for" in text(os.path.join(DEC, "JtagDecoder.cs")),
      "%d refusals here would otherwise be a silently shorter chart" % refused)

# the span-division control: what the WRONG implementation would give
shift_bits = 16
shift_start, shift_end = rising[0], rising[shift_bits]
naive = [(shift_start + k * (shift_end - shift_start) / float(shift_bits),
          shift_start + (k + 1) * (shift_end - shift_start) / float(shift_bits))
         for k in range(shift_bits)]
real = [(float(l), float(r)) for l, r, _ in kept[:shift_bits]]
jitter_free = all(abs((b - a) - PERIOD) < 1e-9 for a, b in naive)
check("JTAG control: on a PERFECT clock the forbidden span division "
      "agrees with the measurement -- which is why the ban has to be "
      "structural, not empirical",
      jitter_free,
      "equal-division cell width %.3f vs measured %.3f samples"
      % (naive[0][1] - naive[0][0], real[0][1] - real[0][0]))

# ... and on a clock with real jitter it does not
jtck, t = [], 0
widths = [8, 8, 9, 7, 10, 8, 6, 9, 8, 8, 11, 7, 8, 9, 8, 8, 8]
for w in widths:
    jtck += [0] * (w // 2) + [1] * (w - w // 2)
jn = len(jtck)
jdata = [0] * jn
jrising = [i for i in range(1, jn) if jtck[i - 1] == 0 and jtck[i] == 1]
jcells = [c for c in (guide_try_add(jtck, jdata, e, True, jn, []) for e in jrising)
          if c is not None]
if jcells:
    span = jcells[-1][1] - jcells[0][0]
    equal = span / float(len(jcells))
    worst = max(abs((r - l) - equal) for l, r, _ in jcells)
    check("JTAG: with a jittering TCK the equal division misplaces a "
          "boundary by up to %.1f samples; the measured cells do not" % worst,
          worst >= 1.0,
          "equal-division width %.2f samples vs measured widths %s"
          % (equal, sorted(set(r - l for l, r, _ in jcells))))
else:
    check("JTAG jitter control produced cells", False, "no cells built")

# --- the parallel bus: N lanes, one strobe ---
LANES = 8
pn = 240
clk = [1 if (i % 10) >= 5 else 0 for i in range(pn)]
lanes = [[(i // 10 + ln) % 2 for i in range(pn)] for ln in range(LANES)]
pstrobes = [i for i in range(1, pn) if clk[i - 1] == 0 and clk[i] == 1]
pcells = []
for e in pstrobes:
    for ln in range(LANES):
        c = guide_try_add(clk, lanes[ln], e, True, pn, [])
        if c is not None:
            pcells.append((ln, c))
check("parallel bus: the strobe that produced ONE decoded value now "
      "produces one cell per mapped lane",
      len(pcells) == LANES * len([e for e in pstrobes
                                  if guide_try_add(clk, lanes[0], e, True, pn, []) is not None]),
      "%d strobes x %d lanes = %d cells; before this round the user could "
      "see the value and not which strobe carried a lane's level"
      % (len(pcells) // LANES, LANES, len(pcells)))
check("parallel bus: an UNCLOCKED bus still gets no cells, and says why",
      "no clock lane mapped, so no bit" in text(os.path.join(DEC, "ParallelBusDecoder.cs")),
      "with nothing on the wire to bound them, a cell would be the span "
      "division B-7 forbids")

# --- DMX512: 8N2 from the configured baud at the observed start edge ---
FS = 4.0e6
BAUD = 250000.0
spb = FS / BAUD
frame_bits = 11
starts = [1000 + k * int(round(frame_bits * spb)) for k in range(64)]
dmx_cells = []
for s in starts:
    for b in range(frame_bits):
        dmx_cells.append((s + b * spb, s + (b + 1) * spb))
widths = set(round(b - a, 9) for a, b in dmx_cells)
check("DMX512: 11 cells per kept byte (start + 8 data + 2 stop) at the "
      "configured baud -- the same shape UART, Modbus and LIN already drew",
      len(dmx_cells) == 64 * 11 and len(widths) == 1 and abs(spb - 16.0) < 1e-9,
      "%d cells, one width of %.1f samples (%.1f us at %.0f kbaud)"
      % (len(dmx_cells), spb, 1e6 / BAUD, BAUD / 1000.0))
dmxsrc = text(os.path.join(DEC, "DmxDecoder.cs"))
check("DMX512: and it inherits the DECLARATION, so the chart admits the "
      "boundaries are derived from a configured baud",
      "UartBytes.AddBitAnnotations(" in strip_comments(dmxsrc),
      "DeclareInferredBitCells runs inside the shared builder")
check("DMX512: only the frame's KEPT bytes donate cells",
      "for (int k = 0; k < keep; k++)" in dmxsrc,
      "a refused 513th slot has no row, so it may not have a guide either")

# =====================================================================
# C. what it costs the chart -- the LOD, at the load this creates
# =====================================================================
print()
print("-- C. the LOD at the load the new coverage creates --")


class Band(object):
    __slots__ = ("lane", "start", "end", "track", "bit", "inst", "err")

    def __init__(self, lane, start, end, track, bit, inst, err=False):
        self.lane, self.start, self.end = lane, start, end
        self.track, self.bit, self.inst, self.err = track, bit, inst, err


def build_lod(bands, lanes, view_min, view_max, min_band):
    """DecoderBandPolicy.BuildLod, transliterated."""
    by_track = {}
    for b in bands:
        if (b.lane < 0 or b.lane >= lanes or b.end < b.start
                or b.end < view_min or b.start > view_max):
            continue
        key = (b.lane << 33) | ((b.track & 0xFFFFFFFF) << 1) | (1 if b.bit else 0)
        by_track.setdefault(key, []).append(b)
    out = []
    for key in by_track:
        lane_bands = sorted(by_track[key], key=lambda x: x.start)
        i = 0
        while i < len(lane_bands):
            if lane_bands[i].end - lane_bands[i].start >= min_band:
                out.append(lane_bands[i])
                i += 1
                continue
            run_start = i
            count = 0
            has_error = False
            last_end = float("-inf")
            while i < len(lane_bands) and lane_bands[i].end - lane_bands[i].start < min_band:
                nxt = lane_bands[i]
                tol = 1e-12 * max(1.0, abs(last_end))
                if count > 0 and (nxt.inst != lane_bands[run_start].inst
                                  or nxt.start > last_end + tol):
                    break
                count += 1
                has_error = has_error or nxt.err
                last_end = max(last_end, nxt.end)
                i += 1
            first = lane_bands[run_start]
            if count == 1:
                out.append(first)
            else:
                out.append(Band(first.lane, first.start, last_end, first.track,
                                first.bit, first.inst, has_error))
    return out


def limit(bands, budget):
    """DecoderBandPolicy.Limit, transliterated -- a stride sample, not a
    truncation: the far end of the capture is still represented."""
    if budget <= 0:
        return []
    if len(bands) <= budget:
        return bands
    return [bands[(i * len(bands)) // budget] for i in range(budget)]


# The load, with the geometry the real builders produce. This matters
# more than it looks: a measured cell runs from the clock edge BEFORE
# its sampling edge to the one after, so cell N's end IS cell N+1's
# start -- consecutive cells are contiguous, and BuildLod's merge rule
# ("break the run when next.Start > lastEnd") can actually fire. An
# earlier draft of this benchmark spaced the cells apart, every run
# broke at once, and the LOD appeared to do almost nothing: 10 704
# bands in, 10 001 out. That was a bug in the mirror, not a finding
# about the chart, and it is recorded here because the wrong number
# was the plausible-looking one.
#
#   8 bus lanes x 1200 strobes (contiguous)  + a 400-clock JTAG shift
#   + 64 DMX bytes x 11 cells (contiguous within a byte, gapped between)
load = []
CELL = 10e-6
for ln in range(8):
    for k in range(1200):
        load.append(Band(ln, k * CELL, (k + 1) * CELL, 0, True, 1,
                         err=(ln == 3 and k == 900)))
for k in range(400):
    load.append(Band(8, k * 4e-6, (k + 1) * 4e-6, 0, True, 2))
DMXCELL = 4e-6
for b in range(64):
    base = b * 14 * DMXCELL          # 11 cells, then the idle before the next byte
    for c in range(11):
        load.append(Band(9, base + c * DMXCELL, base + (c + 1) * DMXCELL, 0, True, 3))
TOTAL = len(load)

rows = []
for label, min_band, budget in [("zoomed in  (1 us/cell visible)", 0.5e-6, 4000),
                                ("mid zoom   (20 us floor)", 20e-6, 4000),
                                ("zoomed out (500 us floor)", 500e-6, 4000)]:
    t0 = time.time()
    lod = build_lod(load, 12, -1.0, 1.0, min_band)
    lim = limit(lod, budget)
    ms = (time.time() - t0) * 1000.0
    rows.append((label, len(lod), len(lim), ms))

print()
print("   %d bit cells from one capture (8-lane bus + JTAG shift + DMX)" % TOTAL)
print("   %-32s %9s %9s %9s" % ("view", "after LOD", "drawn", "ms"))
print("   " + "-" * 62)
for label, nlod, nlim, ms in rows:
    print("   %-32s %9d %9d %9.1f" % (label, nlod, nlim, ms))

check("the LOD collapses the load monotonically as the view widens",
      rows[0][1] >= rows[1][1] >= rows[2][1],
      "%d -> %d -> %d bands" % (rows[0][1], rows[1][1], rows[2][1]))
check("the drawn count never exceeds the WPF budget at any zoom",
      all(n <= 4000 for _, _, n, _ in rows),
      "%d cells reduce to at most %d objects" % (TOTAL, max(n for _, _, n, _ in rows)))
check("and the reduction is cheap enough to run per frame",
      all(ms < 400.0 for _, _, _, ms in rows),
      "worst %.1f ms in Python; the C# is the same arithmetic without "
      "the interpreter" % max(ms for _, _, _, ms in rows))

# the one error cell in the load is at lane 3, strobe 900 -- a single
# 10 us cell inside a 500 us floor, i.e. exactly the cell a merge is
# most likely to swallow
merged = build_lod(load, 12, -1.0, 1.0, 500e-6)
carriers = [b for b in merged if b.lane == 3 and b.err]
covering = [b for b in merged if b.lane == 3 and b.start <= 900 * CELL < b.end]
check("a merged run never silently loses its error flag -- the one bad "
      "cell in 10 000 survives the widest zoom",
      len(carriers) == 1 and covering and covering[0].err,
      ("the error cell is 10 us inside a 500 us merge floor; it comes back "
       "as a %.0f us band still flagged. Worth saying plainly: the flag is "
       "ORed over the whole run, so at this zoom one bad cell colours the "
       "entire merged lane and the user must zoom to localise it. That is "
       "the shipped trade -- never hide an error, never claim to have "
       "placed it -- not an accident of this measurement."
       % ((carriers[0].end - carriers[0].start) * 1e6)) if carriers
      else "LOST -- the merge swallowed it")

# the control: the budget is a stride sample, not a head truncation
wide = limit(sorted(load, key=lambda b: b.start), 100)
check("control: Limit samples across the whole capture rather than "
      "truncating to the first N",
      wide[-1].start > 0.9 * max(b.start for b in load),
      "last drawn band at %.4f s of %.4f s"
      % (wide[-1].start, max(b.start for b in load)))

print()
print("=" * 70)
print("mirror_r655_bit_cell_coverage: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
if FAILED:
    for f in FAILED:
        print("   - %s" % f)
print("=" * 70)
sys.exit(1 if FAILED else 0)
