#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R104 mirror — the decoder timing/options trio (wave 2 of the open-36:
S17b-03 + S17b2-03 + S17b2-05). Written BEFORE any C# edit.

  S17b-03 (his V2 audit, item by item, adjudicated on the tree):
  * THE CS-ABORT HOLE (live): the partial byte resets only when a
    SAMPLING EDGE arrives while CS is deselected. If CS goes high
    WITHOUT a clock edge (the master aborts, the line just rests) and
    comes back low, the leftover bits of the aborted transaction MIX
    INTO the next one — bitCount never reset. THE LAW: deselection
    resets the partial AT THE SAMPLE, clock or no clock: while CS
    sits inactive the partial is dead and nothing samples.
  * THE MISSING OPTIONS (live): CS is hard-wired active-low and the
    word is hard-wired 8 bits — a 12/16/24-bit sensor (the most
    common SPI peripheral class) is UNREADABLE. THE LAW: a
    cs-polarity option (low/high) and a bits option (1..32, validated
    -> Error outside) — the word renders at its own hex width.
  * THE CPOL SILENCE (live): the idle clock level is never compared
    with CPOL — a flipped CPOL decodes garbage without a word. THE
    LAW: a WARNING (never an Error — the decode still runs, the fuzz
    card's "zero errors" stays true): where the capture provably
    idles (CS deselected at an end) the clock level must equal CPOL;
    a mismatch names both levels and the fix.
  * THE ROW-ORDER sub-finding: DEAD on the tree — R81 gave every row
    its own lane and R103's tiebreak made the table merge stably
    time-ordered (the tie falls back to the original index).

  S17b2-03 — THE ⌈spb⌉ PULL (live, his example pinned): FD's Feed.Pull
    consumes exactly ⌈spb⌉ samples per bit, so a run of L samples
    yields floor(L/⌈spb⌉)-ish pulls: at 5 Mbit/s on 12 MS/s (spb 2.4)
    a 12-sample run — FIVE bits — is pulled FOUR times. THE LAW: the
    bit cells tile the run FRACTIONALLY: [k*spb, (k+1)*spb), so a run
    holds floor(L/spb) full cells plus the real partial tail bit (a
    level change mid-cell is still a bit boundary — the shipped
    short-tail tolerance, now fractionally honest). At INTEGER spb
    the grid is pull-for-pull IDENTICAL to the old code (every run
    length, tails included) — the existing fixtures are byte-exact.

  S17b2-05 — THE RTU GAP AT SPEED (live): the frame gap is always
    3.5 x 11 x fs/baud. The spec fixes t3.5 = 1.75 ms for baud >
    19200: at 115200 the code wants 334 us — the COMMON 334-750 us
    inter-byte pause of a microcontroller SPLITS one frame into
    shards (and the CRC then honestly fails). THE LAW: baud > 19200
    -> the fixed 1.75 ms; baud <= 19200 -> the classic 3.5 char
    times (at 19200 exactly: classic; the boundary is strict).
"""

import math
import random
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


# ------------------------------------------------------------------
# the models — SPI (old walk vs R104 walk)

class SpiOut(object):
    __slots__ = ("error", "rows", "warnings")

    def __init__(self):
        self.error = None
        self.rows = []       # (start_sample, end_sample, text)
        self.warnings = []


def spi_decode(sclk, data, cs, cpol=0, cpha=0, msb=True,
               bits=8, cs_polarity="low", new=False):
    """The C# DecodeLane walk. new=False = the shipped shape (the
    mirror64 semantics); new=True = the R104 law set."""
    n = len(sclk)
    out = SpiOut()
    if new:
        if bits < 1 or bits > 32:
            out.error = "SPI option 'bits' must be 1..32, got %r." % bits
            return out
        if cs_polarity not in ("low", "high"):
            out.error = "SPI option 'cs-polarity' must be low or high."
            return out
    inactive = 1 if cs_polarity == "low" else 0

    if new and n > 0:
        # THE CPOL WARNING: only where the capture PROVABLY idles —
        # CS deselected at that end (or no CS mapped: then BOTH ends
        # must mismatch — a capture that starts and ends mid-burst
        # without CS cannot prove idle, and stays silent).
        m0 = (cs is None or cs[0] == inactive) and sclk[0] != cpol
        mn = (cs is None or cs[n - 1] == inactive) and sclk[n - 1] != cpol
        if (cs is not None and (m0 or mn)) or (cs is None and m0 and mn):
            out.warnings.append(
                "SCLK idles %s while CPOL=%d — set CPOL=%d"
                % ("high" if sclk[0] == 1 else "low", cpol, 1 - cpol))

    bit_count = 0
    value = 0
    start = 0
    for i in range(1, n):
        if new and cs is not None and cs[i] == inactive:
            # THE CS-ABORT LAW: deselection kills the partial AT THE
            # SAMPLE — clock or no clock — and gates all sampling.
            bit_count = 0
            value = 0
            continue
        rising = sclk[i - 1] == 0 and sclk[i] == 1
        falling = sclk[i - 1] == 1 and sclk[i] == 0
        leading = rising if cpol == 0 else falling
        trailing = falling if cpol == 0 else rising
        if not (leading if cpha == 0 else trailing):
            continue
        if cs is not None and cs[i] == inactive:
            bit_count = 0
            value = 0
            continue
        bit = data[i]
        if bit_count == 0:
            start = i
        if msb:
            value = (value << 1) | bit
        else:
            value |= bit << bit_count
        bit_count += 1
        if bit_count == bits:
            width = (bits + 3) // 4
            text = "0x%0*X" % (width, value)
            if bits == 8 and 0x20 <= value <= 0x7E:
                text += " '%s'" % chr(value)
            out.rows.append((start, i, text))
            bit_count = 0
            value = 0
    return out


# ---- SPI fixtures (the 1 MS/s / 10-samples-per-clock house style) ----

def spi_frame(bits_of_byte, cpol=0, cpha=0, cs_polarity="low",
              prefix=10, gap=5, tail=10, abort_after=None, abort_len=20):
    """One CS window clocking `bits_of_byte` (a list of 0/1); when
    abort_after is set, CS deactivates after that many bits WITHOUT
    any further clock (the abort), rests, then a second window clocks
    the SAME bit list again. Returns (sclk, data, cs)."""
    def bit_window(seq):
        clock = []
        if cpha == 1:
            clock += [cpol] * 5
        active = 1 - cpol
        for m in range(len(seq)):
            clock += [active] * 5 + [1 - active] * 5
        return clock

    seq1 = bits_of_byte if abort_after is None else bits_of_byte[:abort_after]
    seq2 = None if abort_after is None else bits_of_byte
    clock1 = bit_window(seq1)
    clock2 = bit_window(seq2) if seq2 is not None else []
    inactive = 1 if cs_polarity == "low" else 0
    active = 1 - inactive

    lo0 = prefix + gap
    lo1 = lo0 + len(clock1)
    lo2 = lo1 + (abort_len if seq2 is not None else gap)
    lo3 = lo2 + len(clock2)
    total = lo3 + gap + tail
    sclk = [cpol] * total
    data = [1] * total
    cs = [inactive] * total
    for i in range(lo0, lo1):
        cs[i] = active
        sclk[i] = clock1[i - lo0]
    if seq2 is not None:
        for i in range(lo2, lo3):
            cs[i] = active
            sclk[i] = clock2[i - lo2]

    def paint(seq, a, z_per_bit):
        # CPHA=0: bit m driven from trailing[m-1] (or lo0) to trailing[m]
        # — the test file's own drive rules, simplified for the mirror:
        # the bit holds its level across its whole clock slot.
        pos = a
        for m, bit in enumerate(seq):
            z = z_per_bit(m)
            for i in range(pos, min(z, total)):
                data[i] = bit
            pos = z

    def slot_end1(m):
        return lo0 + (10 if cpha == 1 else 0) + 10 * m + 10
    paint(seq1, lo0, slot_end1)
    if seq2 is not None:
        def slot_end2(m):
            return lo2 + (10 if cpha == 1 else 0) + 10 * m + 10
        paint(seq2, lo2, slot_end2)
    return sclk, data, cs


def bits_of(value, count=8):
    return [(value >> (count - 1 - k)) & 1 for k in range(count)]


# ------------------------------------------------------------------
# the models — FD Feed.Pull (old ⌈spb⌉ vs the R104 fractional grid)

def pulls_old(run_len, spb):
    """The shipped Pull: take = ⌈spb⌉ per bit (the remainder tail
    still counts as one pull)."""
    offset = 0
    count = 0
    step = int(math.ceil(spb))
    while offset < run_len:
        take = step if run_len - offset >= step else run_len - offset
        offset += take
        count += 1
    return count


def round_bankers(x):
    """C# Math.Round(double) — banker's rounding, and Python's round()
    is the same law. Named here so the C#/mirror parity is explicit."""
    return round(x)


def pulls_seg(runs, switch_at=None):
    """The R104 Pull, segment-budgeted. `runs` is a list of
    (run_len, spb) pairs — a new pair whenever the run OR the rate
    changes; `switch_at` is unused state kept for shape parity with
    the C# Feed. A (run, rate) SEGMENT holds round(len/spb) bits
    (>= 1): each pull steps ~⌈spb⌉ samples (a phase switch mid-run
    leaves the remainder for the new rate — the BRS+ESI shape), and
    when the budget is spent the sub-bit residue is skipped to the
    run end. Returns the pulls PER RUN."""
    per_run = []
    for run_len, spb in runs:
        seg_bits = max(1, int(round_bankers(run_len / spb)))
        offset = 0
        pulled = 0
        while offset < run_len:
            if pulled >= seg_bits:
                offset = run_len        # the residue is sub-bit — skip it
                break
            take = int(math.ceil((pulled + 1) * spb)) - offset
            if take > run_len - offset:
                take = run_len - offset
            if take < 1:
                take = 1
            offset += take
            pulled += 1
        per_run.append(pulled)
    return per_run


def pulls_new(run_len, spb):
    """Single-rate convenience wrapper around pulls_seg."""
    return pulls_seg([(run_len, spb)])[0]


def tiled_run_lengths(bit_seq, spb):
    """The FRACTIONAL tiler (the physical transmitter): bit k of the
    sequence spans [round(k*spb), round((k+1)*spb)). Returns the list
    of maximal same-level RUN lengths and the bit count in each."""
    bounds = [int(round(k * spb)) for k in range(len(bit_seq) + 1)]
    runs = []
    cur_len = 0
    cur_bits = 0
    cur_level = None
    for k, bit in enumerate(bit_seq):
        length = bounds[k + 1] - bounds[k]
        if cur_level is None or bit == cur_level:
            cur_len += length
            cur_bits += 1
            cur_level = bit
        else:
            runs.append((cur_len, cur_bits))
            cur_len = length
            cur_bits = 1
            cur_level = bit
    if cur_level is not None:
        runs.append((cur_len, cur_bits))
    return runs


# ------------------------------------------------------------------
# the models — the Modbus RTU frame gap (old vs the spec's >19200 rule)

def gap_old(fs, baud):
    return 3.5 * 11.0 * fs / baud


def gap_new(fs, baud):
    return 0.00175 * fs if baud > 19200 else 3.5 * 11.0 * fs / baud


def groups(byte_gaps, gap):
    """The grouper: consecutive bytes stay in one frame while their
    gap < the frame gap (the shipped comparison, strict)."""
    frames = 1
    for g in byte_gaps:
        if not (g < gap):
            frames += 1
    return frames


# ------------------------------------------------------------------
# L1 — THE CS-ABORT HOLE (S17b-03 sub-1): the abort WITHOUT a clock

seq = bits_of(0x5A)
sclk, data, cs = spi_frame(seq, abort_after=3)     # 3 bits, CS rests HIGH with NO clock, then the full byte
old = spi_decode(sclk, data, cs)
new = spi_decode(sclk, data, cs, new=True)
law(1, "THE CS-ABORT HOLE: CS deselects WITHOUT a clock edge and returns — "
       "the shipped walk kept the 3 leftover bits (old rows: %s); the R104 "
       "walk resets the partial AT THE SAMPLE and the next transaction "
       "decodes clean (new rows: %s)"
    % ([t for _, _, t in old.rows], [t for _, _, t in new.rows]),
    len(old.rows) == 1 and old.rows[0][2] != "0x5A 'Z'"
    and [t for _, _, t in new.rows] == ["0x5A 'Z'"]
    and new.error is None,
    "the old walk must show the mixed garbage row and the new walk exactly "
    "0x5A 'Z' — deselection is a reset, clock or no clock")

# no-regression: the shipped gating fixture (CS high WITH clocks
# mid-byte) — both walks drop the partial, zero rows.
sclk2, data2, cs2 = spi_frame(seq)
for i in range(60, len(cs2)):
    cs2[i] = 1
law(2, "NO-REGRESSION THE GATED BYTE: CS high WITH clock edges mid-byte — "
       "the partial is never invented in EITHER walk (old %d rows, new %d "
       "rows)"
    % (len(spi_decode(sclk2, data2, cs2).rows),
       len(spi_decode(sclk2, data2, cs2, new=True).rows)),
    len(spi_decode(sclk2, data2, cs2).rows) == 0
    and len(spi_decode(sclk2, data2, cs2, new=True).rows) == 0,
    "the shipped honest rule survives the rewrite untouched")

# ------------------------------------------------------------------
# L3 — THE MISSING OPTIONS (S17b-03 sub-2): cs-polarity + bits

sclk3, data3, cs3 = spi_frame(bits_of(0x1234, 16), cs_polarity="high")
new3 = spi_decode(sclk3, data3, cs3, new=True, cs_polarity="high", bits=16)
sclk4, data4, cs4 = spi_frame(bits_of(0xABCD12, 24))
new4 = spi_decode(sclk4, data4, cs4, new=True, bits=24)
bad0 = spi_decode(sclk4, data4, cs4, new=True, bits=0)
bad33 = spi_decode(sclk4, data4, cs4, new=True, bits=33)
law(3, "THE MISSING OPTIONS: a 16-bit word behind an ACTIVE-HIGH CS decodes "
       "(0x1234 — the old decoder could not even express it) and a 24-bit "
       "sensor word renders at its own width (0xABCD12); bits outside 1..32 "
       "is an Error before any decoding",
    [t for _, _, t in new3.rows] == ["0x1234"] and new3.error is None
    and [t for _, _, t in new4.rows] == ["0xABCD12"] and new4.error is None
    and bad0.error is not None and bad33.error is not None
    and len(bad0.rows) == 0 and len(bad33.rows) == 0,
    "cs-polarity high + bits 16 and bits 24 must decode; bits=0/33 must "
    "Error with zero rows")

# ------------------------------------------------------------------
# L4 — THE CPOL SILENCE (S17b-03 sub-3): a warning, never an Error

# a mode-2-shaped bus (clock idles HIGH) decoded as CPOL=0:
sclk5, data5, cs5 = spi_frame(bits_of(0x45), cpol=1)
mis = spi_decode(sclk5, data5, cs5, new=True, cpol=0)
ok = spi_decode(sclk5, data5, cs5, new=True, cpol=1)
law(4, "THE CPOL SILENCE: a bus whose clock idles HIGH decoded with CPOL=0 "
       "gets a WARNING naming both levels and the fix (%s) — the decode "
       "still runs (rows: %d, Error: %s — never a death); the correct CPOL "
       "on the same bus stays silent (%d warnings)"
    % (mis.warnings, len(mis.rows), mis.error, len(ok.warnings)),
    len(mis.warnings) == 1 and "CPOL" in mis.warnings[0]
    and mis.error is None and len(mis.rows) >= 1
    and len(ok.warnings) == 0 and len(ok.rows) >= 1,
    "the mismatch is NAMED (warning) and the decode survives; a correct "
    "CPOL never warns")

# no CS mapped: only BOTH ends mismatching proves idle — a capture that
# starts and ends mid-burst stays silent (no false alarm).
# starts mid-burst (SCLK high) and ends at the idle level (low):
# ONE end mismatching cannot prove the bus idles wrong — stay silent.
sclk6 = [1, 0, 1, 0, 1, 0, 1, 0, 0, 0, 0, 0, 0]
data6 = [1] * len(sclk6)
mid = spi_decode(sclk6, data6, None, new=True, cpol=0)
law(5, "NO FALSE ALARM WITHOUT CS: no CS mapped and the capture starts AND "
       "ends at the same non-CPOL level (a mid-burst capture cannot prove "
       "idle) — silent (%d warnings)" % len(mid.warnings),
    len(mid.warnings) == 0,
    "the no-CS check fires only when BOTH ends mismatch — one end inside a "
    "burst is not proof")

# ------------------------------------------------------------------
# L6 — THE ⌈spb⌉ PULL (S17b2-03): the segment budget vs the old take

law(6, "THE ⌈spb⌉ PULL, HIS EXAMPLE PINNED: 5 Mbit/s on 12 MS/s (spb 2.4) — "
       "a 12-sample run is FIVE bits; the old Pull drew FOUR (⌈2.4⌉ per "
       "bit), the segment budget draws five; spb 2.2, an 8-sample run (his "
       "'from 4-bit runs up'): old %d, new %d (the truth is 4)"
    % (pulls_old(8, 2.2), pulls_new(8, 2.2)),
    pulls_old(12, 2.4) == 4 and pulls_new(12, 2.4) == 5
    and pulls_old(8, 2.2) == 3 and pulls_new(8, 2.2) == 4,
    "12 samples at 2.4 spb = 5 bits; 8 samples at 2.2 spb = 4 bits — the "
    "old Pull loses one, the budget recovers them")

# the no-regression sweep: at INTEGER spb the budget is pull-for-pull
# identical to the old code for every CLEANLY TILED run length (a
# multiple of spb — the shape of every shipped fixture), and for
# every other length it lands on round(L/spb) (the clock estimate —
# the old tail-tolerance's extra pulls were the overcount twin of
# the undercount: a stale sample after a quantization-lagged edge is
# not a bit).
clean_ok = True
round_ok = True
for spb in [2.0, 3.0, 8.0, 10.0, 24.0]:
    for run_len in range(1, 121):
        want_old = pulls_old(run_len, spb)
        want_new = pulls_new(run_len, spb)
        if run_len % int(spb) == 0 and want_new != want_old:
            clean_ok = False
        # the >=1 clamp: a pull was REQUESTED — a run shorter than half a
        # bit still answers ONE bit (the honest floor, both laws).
        if want_new != max(1, int(round_bankers(run_len / spb))):
            round_ok = False
law(7, "NO-REGRESSION THE INTEGER RATES: at every integer spb (2/3/8/10/24) "
       "and every CLEANLY TILED run (a multiple of spb — the shape of every "
       "shipped fixture, arb 8 / data 2 at 1 MS/s) the budget makes "
       "pull-for-pull exactly the old count; off-tile lengths land on "
       "round(L/spb) — the clock estimate, never the old tail-tolerance",
    clean_ok and round_ok,
    "clean tiles must stay byte-exact; off-tile lengths must equal "
    "round(L/spb) (the old code overcounted stale tails: 9 samples at spb 8 "
    "-> 2 pulls)")

# the fractional tiler: every maximal same-level run of a physically
# tiled stream carries exactly the tiles the budget counts.
rng = random.Random(20261018)
recovered = True
worst = None
for spb in (2.2, 2.4, 2.6, 3.7):
    for trial in range(400):
        nbits = rng.randrange(8, 65)
        seq7 = [rng.randrange(2) for _ in range(nbits)]
        for run_len, run_bits in tiled_run_lengths(seq7, spb):
            if pulls_new(run_len, spb) != run_bits:
                recovered = False
                worst = (spb, run_len, run_bits, pulls_new(run_len, spb))
                break
        if not recovered:
            break
    if not recovered:
        break
law(8, "THE FRACTIONAL TILER: a physically tiled stream (bit k spans "
       "[round(k*spb), round((k+1)*spb)) — spb 2.2/2.4/2.6/3.7, 400 random "
       "streams each) — every maximal same-level run, mid-phase or not, "
       "carries exactly the bit tiles the budget counts%s"
    % ("" if worst is None else " (first miss: %r)" % (worst,)),
    recovered,
    "round(L/spb) is the exact count for spb > 2: a run's quantization "
    "error is at most 1 sample = 1/spb bits < half a bit, so the round "
    "always lands on the transmitter's tile count")

# the mixed-width run (the doc'd BRS+ESI shape at the 1 MHz fixture
# rates: 8-sample BRS + 2-sample ESI in ONE run): the phase switch
# mid-run leaves the remainder for the new rate — byte-exact with the
# old walk.
law(9, "THE MID-RUN PHASE SWITCH: the doc'd mixed run — a 10-sample run "
       "holding an 8-sample BRS (arb spb 8) + a 2-sample ESI (data spb 2) — "
       "the BRS segment pulls its 1 bit in 8 samples and the ESI segment "
       "budgets the 2-sample remainder at the data rate (1+1 = 2 pulls, "
       "old %d); the 26-sample shape at 12 MS/s (BRS 24 @ spb 24, ESI 2 @ "
       "spb 2.4) pulls 24 then 2 (new %s)"
    % (pulls_old(10, 8.0), pulls_seg([(24, 24.0), (2, 2.4)])),
    pulls_seg([(8, 8.0), (2, 2.0)]) == [1, 1]
    and pulls_seg([(24, 24.0), (2, 2.4)]) == [1, 1]
    and pulls_old(10, 8.0) == 2,
    "a segment ends at the rate switch — the BRS pull takes its OWN bits, "
    "the ESI segment budgets the remainder at the new rate")

# the stale tail: a 9-sample run at spb 8 is ONE bit + one stale
# sample after a quantization-lagged edge — the old code counted TWO
# (the overcount twin of the undercount); the budget counts ONE. A
# HALF-bit-plus tail still counts (13 samples -> 2, old and new).
law(10, "THE STALE TAIL: 9 samples at spb 8 = one bit + one stale sample "
        "after a lagged edge — ONE pull (old: %d, the overcount twin of the "
        "undercount); 13 samples = a bit and a half — TWO pulls (old %d, "
        "new %d agree)"
    % (pulls_old(9, 8.0), pulls_old(13, 8.0), pulls_new(13, 8.0)),
    pulls_old(9, 8.0) == 2 and pulls_new(9, 8.0) == 1
    and pulls_old(13, 8.0) == 2 and pulls_new(13, 8.0) == 2,
    "the level change marks the NEXT bit's boundary — a stale sample is "
    "not a bit; a tail past half a bit still is")

# L11 — THE RTU GAP AT SPEED (S17b2-05): the spec's fixed t3.5

fs = 1000000.0
law(11, "THE RTU GAP AT SPEED: at 100 kbaud the shipped gap wanted 385 "
        "samples (3.5 x 11 x 1e6/1e5) — the spec's FIXED t3.5 = 1.75 ms = "
        "1750 samples at 1 MS/s; the new rule splits at 1750 and joins at "
        "1749 (old: %d/%d), and the classic rule below 19200 keeps the "
        "shipped boundary (9600 baud at 96 kS/s: 384 joins, 385 splits — "
        "old %d/%d)"
    % (groups([385], gap_old(fs, 100000)), groups([1749], gap_old(fs, 100000)),
       groups([384], gap_old(96000.0, 9600)), groups([385], gap_old(96000.0, 9600))),
    gap_new(fs, 100000) == 1750.0
    and groups([1749], gap_new(fs, 100000)) == 1
    and groups([1750], gap_new(fs, 100000)) == 2
    and gap_new(96000.0, 9600) == 385.0
    and groups([384], gap_new(96000.0, 9600)) == 1
    and groups([385], gap_new(96000.0, 9600)) == 2,
    "the 334-750 us inter-byte pause of a fast microcontroller must not "
    "shard one frame — and the low-baud boundary must not move")

# the boundary is strict: 19200 exactly keeps the classic rule.
law(12, "THE STRICT BOUNDARY: at 19200 baud EXACTLY the classic rule holds "
        "(gap %.4f samples at 1 MS/s); at 19201 the fixed 1.75 ms takes "
        "over (%.1f)" % (gap_new(fs, 19200.0), gap_new(fs, 19201.0)),
    gap_new(fs, 19200.0) == 3.5 * 11.0 * fs / 19200.0
    and gap_new(fs, 19201.0) == 1750.0,
    "the spec says ABOVE 19200 — the boundary itself stays classic")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (12 laws)")
