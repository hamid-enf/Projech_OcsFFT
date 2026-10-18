#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R105 mirror — the I2C/UART decode-surface pair (wave 3 of the open-36:
S17b-04, every sub-finding adjudicated live on the tree). Written
BEFORE any C# edit.

  S17b-04 sub-1 — THE INVISIBLE CONDITIONS: I2cBytes has extracted
    START/RESTART/STOP items since R177 (SMBus groups its
    transactions on them) but I2cDecoder SKIPPED them — the table
    showed a flat byte list with no transaction structure. THE LAW:
    the decoder renders every condition as its own row (kinds
    i2c-start/i2c-restart/i2c-stop, a 1-sample span at the condition
    sample, an annotation on the SDA lane) — and the BYTE stream is
    untouched: condition rows carry NO i2c stream (their own kinds
    are their event sources), so the matcher's "i2c" run and the
    address trigger (which filters kind i2c-addr) see nothing new.

  S17b-04 sub-2 — THE EDGE RACE: SDA was read ON the SCL-rise sample
    — zero setup margin. At < 4 samples per SCL period an SDA
    transition landing one sample after the rise read the OLD level
    (the transmitter's intended bit lost to the race). THE LAW: the
    bit is the SDA level HELD through the SCL-high phase — sample the
    CENTRE of the phase (the UartBytes house style, maximum margin
    from both the rise and the fall). Clean captures are
    byte-identical (SDA is stable through the phase).

  S17b-04 sub-3 — THE SINGLE SAMPLE: UART read ONE sample per bit —
    a glitch AT the centre read as data. THE LAW: a THREE-SAMPLE
    majority at +-floor(spb/4) around the centre (the centre wins a
    tie — it is the bit's canonical position); at spb < 4 the voters
    collapse onto the centre (the old shape — no room to vote). Clean
    captures are byte-identical.

  S17b-04 sub-4 — THE BREAK CONFUSION: a held-low frame (start 0 +
    all data 0 + parity 0 + stop 0) is the sender's deliberate
    out-of-band BREAK; the decoder reported it as "0x00 — framing
    error (stop bit low)". THE LAW: BREAK is named BREAK; a genuine
    framing error keeps its text (nonzero data, or parity 1 with a
    low stop).
"""

import math
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


# ------------------------------------------------------------------
# the I2C walk (old vs R105). lanes are lists of 0/1.

def i2c_walk(scl, sda, new=False):
    """Returns rows: (kind, text, start_sample, end_sample). The old
    shape skips conditions; the R105 shape renders them and samples
    SDA at the CENTRE of the SCL-high phase."""
    n = len(scl)
    rows = []
    in_transaction = False
    is_first_byte = False
    bit_count = 0
    value = 0
    first_rise = 0
    i = 1
    while i < n:
        scl_both_high = scl[i - 1] == 1 and scl[i] == 1
        sda_falls = sda[i - 1] == 1 and sda[i] == 0
        sda_rises = sda[i - 1] == 0 and sda[i] == 1
        scl_rises = scl[i - 1] == 0 and scl[i] == 1

        # R105 THE RACE MARGIN: a condition fires only when the clock is
        # PAUSED somewhere around the change — SCL high across the
        # transition sample AND (two samples before OR two samples
        # after). A data change landing a sample after the SCL rise (the
        # race, < 4 samples per SCL period) sits in a high phase that
        # ENDS within two samples — a paused clock does not; a real
        # minimal STOP (1 sample per level: the ACK's single high sample
        # + the stop region) carries its pause AFTER the change.
        scl_paused = (not new) or (
            scl[i - 1] == 1 and scl[i] == 1
            and ((i >= 2 and scl[i - 2] == 1)
                 or (i + 2 < n and scl[i + 1] == 1 and scl[i + 2] == 1)))
        if scl_paused and scl_both_high and sda_falls:
            if new:
                rows.append(("i2c-start" if not in_transaction else "i2c-restart",
                             "START" if not in_transaction else "RESTART",
                             i, i + 1))
            in_transaction = True
            is_first_byte = True
            bit_count = 0
            value = 0
            i += 1
            continue
        if scl_paused and scl_both_high and sda_rises:
            if new:
                rows.append(("i2c-stop", "STOP", i, i + 1))
            in_transaction = False
            bit_count = 0
            value = 0
            i += 1
            continue
        if in_transaction and scl_rises:
            if new:
                # THE CENTRE LAW: the bit is the level HELD through the
                # high phase — sample the phase's centre, not the rise.
                j = i
                while j + 1 < n and scl[j + 1] == 1:
                    j += 1
                bit = sda[i + (j - i) // 2]
            else:
                bit = sda[i]
            if bit_count == 0:
                first_rise = i
            if bit_count == 8:
                if is_first_byte:
                    text = "0x%02X %s" % (value >> 1, "R" if value & 1 else "W")
                    kind = "i2c-addr"
                else:
                    text = "0x%02X" % value
                    kind = "i2c-data"
                rows.append((kind, text, first_rise, i + 1))
                is_first_byte = False
                bit_count = 0
                value = 0
            else:
                value = (value << 1) | bit
                bit_count += 1
        i += 1
    return rows


def i2c_fixture(bits_per_byte, race_bit=None, samples_per_phase=5):
    """SCL/SDA pair stream: idle, START, bytes MSB-first with a 9th ACK
    clock (ACK low), STOP, idle. Each bit = samples_per_phase low +
    samples_per_phase high. When race_bit is set, that DATA bit's SDA
    transition lands one sample AFTER the SCL rise (the race)."""
    scl = []
    sda = []
    def idle(k):
        for _ in range(k):
            scl.append(1); sda.append(1)
    idle(10)
    # START: SDA falls while SCL high
    scl.append(1); sda.append(1)
    scl.append(1); sda.append(0)
    bit_index = 0
    for byte in bits_per_byte:
        for k in range(9):          # 8 data + ACK
            bit = (byte >> (7 - k)) & 1 if k < 8 else 0
            for phase in range(2 * samples_per_phase):
                scl.append(0 if phase < samples_per_phase else 1)
                if (race_bit is not None and bit_index == race_bit
                        and phase <= samples_per_phase):
                    # THE RACE: the change lands AT/just after the rise —
                    # the low phase and the RISE SAMPLE still hold the OLD
                    # level; the new bit settles from the next sample on.
                    prev = ((byte >> (8 - k)) & 1) if 1 <= k <= 8 else 0
                    sda.append(prev)
                else:
                    sda.append(bit)
            bit_index += 1
    # STOP: SDA rises while SCL high
    scl.append(1); sda.append(0)
    scl.append(1); sda.append(1)
    idle(10)
    return scl, sda


# ------------------------------------------------------------------
# the UART extraction (old vs R105)

def uart_extract(levels, spb, data_bits=8, parity="none", stop_bits=1, new=False):
    """The UartBytes walk: start-candidate scan (1->0), centre-of-bit
    sampling, optional parity, 1..2 stop bits, the exact resume
    positions. new=True adds the three-sample majority and the BREAK
    verdict. Returns rows: (text, start, end)."""
    n = len(levels)
    rows = []
    d = int(math.floor(spb / 4.0)) if new else 0

    def vote(idx):
        if not new or d == 0:
            return levels[idx]
        votes = [levels[idx]]
        if idx - d >= 0:
            votes.append(levels[idx - d])
        if idx + d < n:
            votes.append(levels[idx + d])
        ones = sum(votes)
        if ones * 2 > len(votes):
            return 1
        if ones * 2 < len(votes):
            return 0
        return levels[idx]      # the tie breaks to the CENTRE sample

    s = 1
    while s < n:
        if levels[s - 1] != 1 or levels[s] != 0:
            s += 1
            continue
        start = s
        centre = int(math.floor(start + 0.5 * spb + 0.5))
        if centre >= n:
            break
        if levels[centre] != 0:
            s += 1
            continue
        value = 0
        incomplete = False
        for k in range(data_bits):
            idx = int(math.floor(start + (1.5 + k) * spb + 0.5))
            if idx >= n:
                incomplete = True
                break
            if vote(idx) == 1:
                value |= 1 << k
        if incomplete:
            break
        parity_bit = -1
        has_parity = parity != "none"
        if has_parity:
            pidx = int(math.floor(start + (1.5 + data_bits) * spb + 0.5))
            if pidx >= n:
                break
            parity_bit = vote(pidx)
        base = 1.5 + data_bits + (1 if has_parity else 0)
        stop_high = True
        stop_complete = True
        for j in range(stop_bits):
            sidx = int(math.floor(start + (base + j) * spb + 0.5))
            if sidx >= n:
                stop_complete = False
                break
            if vote(sidx) != 1:
                stop_high = False
        if not stop_complete:
            break
        frame_end = start + (1 + data_bits + (1 if has_parity else 0) + stop_bits) * spb
        if frame_end > n:
            frame_end = n
        if stop_high:
            rows.append(("0x%02X" % value, start, frame_end))
            resume = int(math.floor(frame_end))
        else:
            if new and value == 0 and (not has_parity or parity_bit == 0):
                rows.append(("BREAK", start, frame_end))       # the deliberate signal
            else:
                rows.append(("0x%02X \u2014 framing error" % value, start, frame_end))
            resume = int(math.floor(start + (1 + data_bits + (1 if has_parity else 0)) * spb)) + 1
        if resume > n:
            resume = n
        s = resume
    return rows


# ------------------------------------------------------------------
# L1 — THE INVISIBLE CONDITIONS (S17b-04 sub-1)

scl1, sda1 = i2c_fixture([0xA0, 0x01])          # START, addr W, data, STOP
old_rows = i2c_walk(scl1, sda1, new=False)
new_rows = i2c_walk(scl1, sda1, new=True)
kinds_new = [r[0] for r in new_rows]
law(1, "THE INVISIBLE CONDITIONS: two transactions' worth of structure — the "
       "old table showed %d byte rows (a flat list, no structure); the R105 "
       "table shows %d rows: %s — every condition named, chronologically "
       "interleaved, the bytes untouched"
    % (len(old_rows), len(new_rows), [r[1] for r in new_rows]),
    len(old_rows) == 2
    and kinds_new == ["i2c-start", "i2c-addr", "i2c-data", "i2c-stop"]
    and [r[1] for r in new_rows] == ["START", "0x50 W", "0x01", "STOP"]
    and new_rows[0][2] < new_rows[1][2] < new_rows[2][2] < new_rows[3][2]
    and all(new_rows[i][3] - new_rows[i][2] == 1 for i in (0, 3)),
    "START before the address, STOP after the data, 1-sample spans, and "
    "the byte rows keep their texts and spans")

# the byte stream is untouched: the conditions carry NO i2c stream —
# their own kinds are their event sources (the matcher's 'i2c' run and
# the address trigger — which filters kind i2c-addr — see nothing new).
law(2, "THE STREAM UNTOUCHED: the condition rows' kinds are their own "
       "(i2c-start/i2c-restart/i2c-stop — never 'i2c'), so the byte "
       "stream's event source set and the matcher's runs are exactly the "
       "old ones; the address trigger's kind filter (i2c-addr) still "
       "finds the same row in the same place",
    "i2c" not in kinds_new
    and kinds_new.count("i2c-addr") == 1 and kinds_new.count("i2c-data") == 1
    and [r[1] for r in new_rows if r[0] == "i2c-addr"] == ["0x50 W"],
    "conditions are STRUCTURE, not bytes — the search plane must not "
    "even notice them")

# a RESTART is named a RESTART (not a second START). The real shape:
# after the ACK, SDA is released while SCL is LOW, the clock pauses
# HIGH, then SDA falls — the same shape as the shipped
# RestartTransaction fixture.
def restart_fixture(byte1, byte2, half=5):
    scl = []
    sda = []
    def lev(a, b, k):
        for _ in range(k):
            scl.append(a); sda.append(b)
    lev(1, 1, 20)                                # idle
    lev(1, 1, 1); lev(1, 0, 1)                   # START (SDA falls, SCL high)
    for byte, restart in ((byte1, False), (byte2, True)):
        if restart:
            lev(0, 0, half)                      # clock low after the ACK
            lev(0, 1, half)                      # SDA released while SCL LOW
            lev(1, 1, 2)                         # the clock pauses high
            lev(1, 0, 1)                         # RESTART: SDA falls
        for k in range(9):                       # 8 bits + ACK
            bit = (byte >> (7 - k)) & 1 if k < 8 else 0
            lev(0, bit, half); lev(1, bit, half)
    lev(0, 0, half)                              # clock low
    lev(1, 0, half)                              # SCL high, SDA still low
    lev(1, 1, half)                              # STOP: SDA rises
    lev(1, 1, 20)
    return scl, sda

scl3, sda3 = restart_fixture(0xA0, 0xA1)
old_rows3 = i2c_walk(scl3, sda3, new=False)
new_rows3 = i2c_walk(scl3, sda3, new=True)
law(3, "THE RESTART NAME: a START inside a transaction renders as "
       "RESTART (kind i2c-restart), not a second START: the old table %s, "
       "the R105 table %s"
    % ([r[1] for r in old_rows3], [r[1] for r in new_rows3]),
    [r[1] for r in new_rows3] == ["START", "0x50 W", "RESTART", "0x50 R", "STOP"]
    and [r[1] for r in old_rows3] == ["0x50 W", "0x50 R"],
    "the table must show the transaction's structure, not flatten it")

# ------------------------------------------------------------------
# L4 — THE EDGE RACE (S17b-04 sub-2)

# data bit 3's SDA transition lands ONE SAMPLE after the SCL rise:
# the old walk read the OLD level (the race); the centre law reads
# the settled bit.
scl4, sda4 = i2c_fixture([0x0F], race_bit=4, samples_per_phase=3)
old4 = i2c_walk(scl4, sda4, new=False)
new4 = i2c_walk(scl4, sda4, new=True)
law(4, "THE EDGE RACE: bit 4 of 0x0F (a 0->1 transition) settles one "
       "sample after the SCL rise (3 samples per phase): the OLD walk "
       "fired a fake STOP on the settling transition and KILLED the "
       "transaction (rows: %s); the R105 pair — the pause margin (a "
       "condition needs SCL high two samples BEFORE the change) plus "
       "the centre sample — decodes the settled byte (%s)"
    % ([r[1] for r in old4], [r[1] for r in new4]),
    [r[1] for r in old4] == []
    and [r[1] for r in new4] == ["START", "0x07 R", "STOP"],
    "a racing data change is a DATA BIT, not a condition — and the bit "
    "is the level HELD through the high phase, read at its centre")

# no-regression: clean captures are byte-identical
scl5, sda5 = i2c_fixture([0xA0, 0x42, 0x7F])
old5 = i2c_walk(scl5, sda5, new=False)
new5 = i2c_walk(scl5, sda5, new=True)
law(5, "NO-REGRESSION THE CLEAN CAPTURE: with SDA stable through every "
       "high phase (the shape of every shipped fixture), the centre "
       "sample reads exactly the rise sample — the byte rows are "
       "byte-identical (texts AND spans)",
    [r for r in old5] == [(k, t, a, b) for (k, t, a, b) in new5
                          if k in ("i2c-addr", "i2c-data")]
    and len(old5) == 3 and len(new5) == 5,
    "clean captures must not change by one sample")

# ------------------------------------------------------------------
# L6 — THE SINGLE SAMPLE (S17b-04 sub-3): the majority vote

# a 1-sample glitch AT the bit centre, stable neighbours: the old read
# the glitch, the vote reads the bit.
levels6 = []
frame6 = [1, 1, 1]                       # idle
frame6.append(0)                          # start
for k in range(8):
    frame6.append((0x55 >> k) & 1)        # 0x55 = 01010101 LSB-first
frame6.append(1)                          # stop
frame6 += [1, 1, 1]
for bit in frame6:
    for r in range(10):
        levels6.append(bit)
glitch_at = 30 + 10 + 10 * 3 + 5          # the centre of data bit 3
levels6[glitch_at] ^= 1                   # ONE sample flipped
old6 = uart_extract(levels6, 10.0)
new6 = uart_extract(levels6, 10.0, new=True)
law(6, "THE SINGLE SAMPLE: a one-sample glitch AT a bit's centre (data "
       "bit 3 of 0x55 at 10 samples/bit): the old single sample read "
       "the glitch (byte %s); the three-sample majority reads the bit "
       "(%s)"
    % (old6[0][0], new6[0][0]),
    old6[0][0] == "0x5D" and new6[0][0] == "0x55",
    "a glitch AT the centre is outvoted 2:1 by the neighbours at "
    "+-floor(spb/4)")

# d collapses at spb < 4: the old single-sample shape
law(7, "NO ROOM TO VOTE: at spb < 4 (d = floor(spb/4) = 0) the voters "
       "collapse onto the centre — the extraction is exactly the old "
       "single-sample shape (the guard's own floor)",
    uart_extract(levels6, 3.0) == uart_extract(levels6, 3.0, new=True)
    and uart_extract(levels6, 2.0) == uart_extract(levels6, 2.0, new=True),
    "below 4 samples per bit there is no margin to vote with — the old "
    "shape stands, honestly")

# no-regression: clean captures are byte-identical
levels8 = []
for bit in frame6:
    for r in range(10):
        levels8.append(bit)
law(8, "NO-REGRESSION THE CLEAN CAPTURE: with every bit a clean level "
       "(the shape of every shipped fixture), the vote is unanimous "
       "everywhere — the rows are byte-identical",
    uart_extract(levels8, 10.0) == uart_extract(levels8, 10.0, new=True)
    and uart_extract(levels8, 10.0)[0][0] == "0x55",
    "clean captures must not change at all")

# ------------------------------------------------------------------
# L9 — THE BREAK CONFUSION (S17b-04 sub-4)

# a held-low frame: start 0 + all data 0 + stop 0 = the sender's BREAK
levels9 = [1] * 10 + [0] * 100 + [1] * 20
old9 = uart_extract(levels9, 10.0)
new9 = uart_extract(levels9, 10.0, new=True)
law(9, "THE BREAK CONFUSION: a held-low frame (start 0, all data 0, stop "
       "0) is the sender's deliberate out-of-band signal — the old "
       "shape reported it as %r; the R105 shape names it %r"
    % (old9[0][0], new9[0][0]),
    old9[0][0] == "0x00 \u2014 framing error" and new9[0][0] == "BREAK",
    "a BREAK is not a framing error")

# a GENUINE framing error keeps its text: nonzero data with a low stop
levels10 = [1] * 10
frame10 = [0] + [(0x0B >> k) & 1 for k in range(8)] + [0]
for bit in frame10:
    for r in range(10):
        levels10.append(bit)
levels10 += [1] * 10
new10 = uart_extract(levels10, 10.0, new=True)
law(10, "THE GENUINE FRAMING ERROR SURVIVES: nonzero data (0x0B) with a "
        "low stop stays a framing error (%r) — only the all-zero "
        "held-low frame is a BREAK",
    new10[0][0] == "0x0B \u2014 framing error",
    "the BREAK verdict is the narrow exception, not a blanket rename")

# and with parity: an all-zero frame with PARITY 1 is still a framing
# error (the parity bit breaks the held-low shape)
levels9e = [1] * 10 + [0] * 110 + [1] * 20      # 8E1: 11 bits held low
new11 = uart_extract(levels9e, 10.0, parity="even", new=True)
# data 0x00, even parity wants 0; force parity 1 by hand-check: the
# walk reads whatever the line holds — the line is LOW, so parity
# reads 0 and even parity WANTS 0 for value 0: this IS a break.
law(11, "THE BREAK WITH PARITY: a held-low frame under an even-parity "
        "config reads parity 0 and wants 0 (value 0) — still the "
        "deliberate held-low shape, still BREAK",
    new11[0][0] == "BREAK",
    "the verdict asks: was the WHOLE frame held low?")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (11 laws)")
