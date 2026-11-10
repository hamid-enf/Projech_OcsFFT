#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""run_parity.py — R656: run the board's engines and the PC's law on the
SAME waveforms and report every place they disagree.

This is the "مرجع مشترک" (shared reference) B-8 asks for and the
"equality با مرجع" B25 asks for, and it is the first thing in this repo
that has ever compared the two decoders the product ships.

What is proved by EXECUTION
---------------------------
The firmware C is compiled by gcc and run: parity_driver.c links the real
translation units (enf_logic_decode.c, enf_logic.c) and calls the real
entry points. Nothing here reimplements a board engine.

What is proved by READING
-------------------------
There is no .NET in this sandbox, so the C# cannot be executed. host_law.py
is a transcription of the shipped C#, and mirror_r656_offload_parity.py
asserts the C# still says what the transcription says. That link is weaker
than execution and is never called equality in the product.

Usage:
    python3 run_parity.py            # the battery, counted, exits 0/1
    python3 run_parity.py --verbose  # every case, not just the failures
"""

import io
import math
import os
import random
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, HERE)

import host_law                                      # noqa: E402
import vectors                                       # noqa: E402


FIRMWARE = os.path.join(ROOT, "firmware", "enf")
DRIVER = os.path.join(HERE, "build", "parity_driver")

# R657: read from the firmware header rather than retyped, so a renumbered
# kind or flag breaks the run instead of silently matching nothing.
def _enf_const(name):
    src = io.open(os.path.join(FIRMWARE, "enf.h"), encoding="utf-8").read()
    m = re.search(r"#define\s+" + name + r"\s+(0[xX][0-9a-fA-F]+|\d+)u?", src)
    if not m:
        raise RuntimeError("enf.h does not define " + name)
    return int(m.group(1), 0)


KIND_MOSI = _enf_const("ENF_DEC_KIND_MOSI")
KIND_START = _enf_const("ENF_DEC_KIND_START")
KIND_STOP = _enf_const("ENF_DEC_KIND_STOP")
KIND_ADDR = _enf_const("ENF_DEC_KIND_ADDR")
KIND_DATA = _enf_const("ENF_DEC_KIND_DATA")
FLAG_NACK = _enf_const("ENF_DEC_FLAG_NACK")
FLAG_CS_BREAK = _enf_const("ENF_DEC_FLAG_CS_BREAK")
Q16 = 65536

CC = os.environ.get("CC", "gcc")
SOURCES = ["enf_logic_decode.c", "enf_logic.c"]


def build():
    """Compile the driver against the REAL firmware sources.

    --gc-sections keeps the link to the translation units this driver
    actually calls; without it the whole device (PWM, DAC, the Cube port)
    would have to be linked to reach one decode engine.
    """
    out = os.path.join(HERE, "build")
    if not os.path.isdir(out):
        os.makedirs(out)
    cmd = [CC, "-std=c99", "-Wall", "-Wextra", "-Werror", "-O2",
           "-ffunction-sections", "-fdata-sections", "-Wl,--gc-sections",
           "-I" + FIRMWARE]
    cmd += [os.path.join(FIRMWARE, s) for s in SOURCES]
    cmd += [os.path.join(HERE, "parity_driver.c"), "-o", DRIVER]
    p = subprocess.run(cmd, capture_output=True, text=True)
    if p.returncode != 0:
        sys.stderr.write(p.stderr)
        return False
    return True


def drive(lines):
    p = subprocess.run([DRIVER], input="\n".join(lines) + "\n",
                       capture_output=True, text=True)
    if p.returncode != 0:
        raise RuntimeError("parity_driver failed (%d): %s"
                           % (p.returncode, p.stdout.strip()))
    frames, find, vote = [], None, None
    for ln in p.stdout.splitlines():
        f = ln.split()
        if not f:
            continue
        if f[0] == "F":
            frames.append({"start": int(f[1]), "duration": int(f[2]),
                           "slot": int(f[3]), "kind": int(f[4]),
                           "value": int(f[5]), "flags": int(f[6])})
        elif f[0] == "FIND":
            find = (int(f[1]), int(f[2]))
        elif f[0] == "VOTE":
            vote = (int(f[1]), int(f[2]))
        elif f[0] == "REFUSED":
            return None, None, None
    return frames, find, vote


def board_uart(words, lane, cell_q16, bits=8):
    return drive(["proto uart", "opt data_lane %d" % lane,
                  "opt bits %d" % bits, "opt cell_q16 %d" % cell_q16,
                  "words %d" % len(words), " ".join(map(str, words))])[0]


def board_find(words, mask, value, entry, pre=0):
    return drive(["find %d %d %d %d" % (mask, value, 1 if entry else 0, pre),
                  "words %d" % len(words), " ".join(map(str, words))])[1]


# ---------------------------------------------------------------------------
# The host's pattern search — OcsFFT.Core/Signals/DigitalTrigger.cs
# ---------------------------------------------------------------------------

def host_find(words, mask, value, entry, pre=0):
    """BusPatternTrigger.Feed in Equal mode, scanned over the record.

    The ENTRY form is the shipped law verbatim: a match only counts when
    the PREVIOUS sample did not match, and there must BE a previous
    sample (_hasPrev), so index 0 can never answer.
    """
    prev_match = False
    has_prev = False
    for i, w in enumerate(words):
        match = (w & mask) == (value & mask)
        if entry:
            hit = has_prev and not prev_match and match
        else:
            hit = match
        if hit:
            return (1, i - pre if i > pre else 0)
        prev_match = match
        has_prev = True
    return (0, 0)


# ---------------------------------------------------------------------------
# cases
# ---------------------------------------------------------------------------

class Battery(object):
    def __init__(self, verbose=False):
        self.passed = 0
        self.failed = 0
        self.verbose = verbose

    def check(self, ok, name, detail=""):
        if ok:
            self.passed += 1
            if self.verbose:
                print("  pass  %s%s" % (name, (" — " + detail) if detail else ""))
        else:
            self.failed += 1
            print("  FAIL  %s%s" % (name, (" — " + detail) if detail else ""))


def uart_cases(b):
    """Every single-sample flip, both engines, every rate."""
    combos = [(1000000, 115200), (2000000, 9600), (500000, 115200),
              (1000000, 9600), (4000000, 1000000), (2000000, 19200)]
    lane = 3
    values = [0x41, 0x55, 0xAA]
    total_flips = 0
    total_dis = 0
    for fs, baud in combos:
        spb = fs / float(baud)
        cell = int(round(spb * Q16))
        w = vectors.uart_wave(values, spb, lane=lane)

        hb = host_law.uart_host(w, lane, spb)
        bb = board_uart(w, lane, cell)
        b.check([f["value"] for f in hb] == values,
                "UART %d baud @ %d S/s: the PC reads the bytes that were sent" % (baud, fs))
        b.check(bb is not None and [f["value"] for f in bb] == values,
                "UART %d baud @ %d S/s: the board reads the bytes that were sent" % (baud, fs))

        dis = 0
        for i in range(len(w)):
            g = vectors.glitch(w, i, lane)
            h = [(f["value"], 1 if f["framing"] else 0)
                 for f in host_law.uart_host(g, lane, spb)]
            bo = board_uart(g, lane, cell)
            bv = [(f["value"], 1 if (f["flags"] & 1) else 0) for f in bo]
            if h != bv:
                dis += 1
                if b.verbose and dis <= 3:
                    print("      flip@%d host=%s board=%s" % (i, h, bv))
        total_flips += len(w)
        total_dis += dis
        b.check(dis == 0,
                "UART %d baud @ %d S/s: no single flipped sample splits the two engines" % (baud, fs),
                "%d of %d flips disagree" % (dis, len(w)))
    print("    [measured] %d single-sample flips, %d disagreements"
          % (total_flips, total_dis))


def find_cases(b):
    """The two search questions, and that the board can now ask both."""
    w = [0x0003, 0x0003, 0x0000, 0x0003, 0x0001, 0x0003]
    mask, value = 0x0003, 0x0003

    # level: both must say sample 0
    hb = host_find(w, mask, value, entry=False)
    bb = board_find(w, mask, value, entry=False)
    b.check(hb == bb == (1, 0),
            "LEVEL search: a record that already matches answers sample 0 on both sides",
            "host=%s board=%s" % (hb, bb))

    # entry: both must say sample 3
    hb = host_find(w, mask, value, entry=True)
    bb = board_find(w, mask, value, entry=True)
    b.check(hb == bb == (1, 3),
            "ENTRY search: the first sample the bus ENTERS the pattern is 3 on both sides",
            "host=%s board=%s" % (hb, bb))

    # the two questions genuinely differ - that is why they need naming
    b.check(host_find(w, mask, value, entry=False)
            != host_find(w, mask, value, entry=True),
            "and the two questions do NOT have the same answer, which is why one word for both was the bug")

    # a record that never enters the pattern
    never = [0x0003] * 8
    b.check(host_find(never, mask, value, True) == board_find(never, mask, value, True) == (0, 0),
            "ENTRY search: a bus that never leaves the pattern never enters it, on both sides")
    b.check(host_find(never, mask, value, False) == board_find(never, mask, value, False) == (1, 0),
            "LEVEL search: the same record matches at sample 0, on both sides")

    # pre-trigger, swept, both modes
    bad = 0
    for pre in range(0, 7):
        for entry in (False, True):
            if host_find(w, mask, value, entry, pre) != board_find(w, mask, value, entry, pre):
                bad += 1
    b.check(bad == 0,
            "pre-trigger offsets 0..6 in both modes place the window identically",
            "%d of 14 disagree" % bad)

    # randomised records
    import random
    rng = random.Random(656)
    bad = 0
    for _ in range(300):
        n = rng.randint(1, 40)
        rec = [rng.randint(0, 0x000F) for _ in range(n)]
        m = rng.choice([0x0001, 0x0003, 0x0007, 0x000F])
        v = rng.randint(0, 0x000F)
        for entry in (False, True):
            if host_find(rec, m, v, entry) != board_find(rec, m, v, entry):
                bad += 1
    b.check(bad == 0, "300 random records x 2 modes: the two searches agree everywhere",
            "%d disagree" % bad)


def board_spi(words, clk=0, mosi=1, cs=2, bits=8, msb_first=1,
              cpol=0, cpha=0, cs_active_high=0):
    return drive(["proto spi", "opt clk_lane %d" % clk,
                  "opt data_lane %d" % mosi, "opt cs_lane %d" % cs,
                  "opt bits %d" % bits, "opt msb_first %d" % msb_first,
                  "opt cpol %d" % cpol, "opt cpha %d" % cpha,
                  "opt cs_active_high %d" % cs_active_high,
                  "words %d" % len(words), " ".join(map(str, words))])[0]


def spi_cases(b):
    """R657 (B-3): the SPI engines, which is the pair this row names.

    The sampling algebra and the shift order agree exactly -- that is
    checked first, and over every CPOL/CPHA mode, so the disagreement
    below cannot be mistaken for a broken transcription.

    What does NOT agree is what a transaction that ends mid-word means.
    Both sides decided deliberately and wrote it down, in opposite
    directions:

      SpiDecoder.cs:599   "THE LAW: deselection resets the partial AT THE
                           SAMPLE" -- the bits are dropped, no row, no
                           warning.
      enf_logic_decode.c  "CS rising mid-word is a real event, not a
                           rounding error: the partial word is reported
                           with its flag instead of silently joining the
                           next transaction."

    So the same capture yields a different NUMBER OF ROWS depending on
    where it was decoded, and neither side says so.
    """
    # ---- the agreeing core, all four modes ---------------------------
    payload = [0xA5, 0x3C, 0x00, 0xFF, 0x81]
    agree = 0
    for msb in (1, 0):
        w = vectors.spi_wave(payload, half=3, bits=8, msb_first=bool(msb))
        host = host_law.spi_host(w, msb_first=bool(msb))
        board = board_spi(w, msb_first=msb)
        hv = [f["value"] for f in host]
        bv = [f["value"] for f in board if f["kind"] == KIND_MOSI]
        hs = [f["start"] for f in host]
        bs = [f["start"] for f in board if f["kind"] == KIND_MOSI]
        b.check(hv == bv == payload and hs == bs,
                "spi msb_first=%d: both engines read the same words at the "
                "same samples" % msb,
                "%s" % bv)
        agree += 1

    # Every CPOL/CPHA combination, on a waveform built for that mode.
    modes = 0
    for cpol in (0, 1):
        for cpha in (0, 1):
            w = vectors.spi_wave(payload, half=3, cpha=cpha)
            if cpol:
                w = [x ^ 1 for x in w]          # invert the clock lane
            host = host_law.spi_host(w, cpol=cpol, cpha=cpha)
            board = board_spi(w, cpol=cpol, cpha=cpha)
            hv = [f["value"] for f in host]
            bv = [f["value"] for f in board if f["kind"] == KIND_MOSI]
            if hv == bv == payload:
                modes += 1
    b.check(modes == 4,
            "spi the sampling edge agrees in all four CPOL/CPHA modes, so "
            "the edge algebra is transcribed correctly",
            "%d/4" % modes)

    # ---- the divergence, measured -------------------------------------
    split = []
    for extra in range(1, 8):
        w = vectors.spi_wave([0xA5, 0x3C], half=3, extra_bits=extra)
        host = host_law.spi_host(w)
        board = board_spi(w)
        hn = len(host)
        bn = len([f for f in board if f["kind"] == KIND_MOSI])
        if hn != bn:
            split.append((extra, hn, bn))
    b.check(len(split) == 7,
            "spi THE DIVERGENCE: a transaction that ends mid-word makes the "
            "two engines report a DIFFERENT NUMBER OF ROWS, for every "
            "partial length 1..7 bits",
            "PC %d rows vs board %d rows at each of %d lengths"
            % (split[0][1], split[0][2], len(split)))

    w = vectors.spi_wave([0xA5, 0x3C], half=3, extra_bits=5)
    board = board_spi(w)
    partial = [f for f in board if f["kind"] == KIND_MOSI
               and (f["flags"] & FLAG_CS_BREAK)]
    b.check(len(partial) == 1,
            "spi the board flags the partial word as a CS break rather than "
            "inventing a complete one -- the extra row is honest",
            "value 0x%02X flags 0x%02X" % (partial[0]["value"],
                                           partial[0]["flags"])
            if partial else "none")
    b.check(len(host_law.spi_host(w)) == 2,
            "spi and the PC drops it with no row and no warning, which is "
            "the half a user cannot see")

    # The complete words are identical either way: the disagreement is
    # confined to the partial, which is what makes it survivable to name
    # rather than cure blind.
    hv = [f["value"] for f in host_law.spi_host(w)]
    bv = [f["value"] for f in board if f["kind"] == KIND_MOSI
          and not (f["flags"] & FLAG_CS_BREAK)]
    b.check(hv == bv == [0xA5, 0x3C],
            "spi the COMPLETE words agree exactly, so the divergence is "
            "confined to the partial word and nothing else moved",
            str(bv))

    # R657: the row contract stays as R104 pinned it -- what the PC no
    # longer does is stay SILENT about the bits it threw away.
    spi_src = io.open(os.path.join(
        ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
        "Decoders", "SpiDecoder.cs"), encoding="utf-8-sig").read()
    b.check("droppedPartialWords" in spi_src and "droppedPartialBits" in spi_src,
            "spi the PC counts the bits a mid-word deselect discards")
    b.check("different row count" in spi_src,
            "spi and it names the disagreement itself, so a user reading "
            "one engine's output is told the other would answer differently")
    b.check("bitCount = 0;   // deselected: drop the partial" in spi_src,
            "spi control: R104's row law is UNCHANGED -- this round removed "
            "the silence, not the law")


def board_compact(words, cap_pairs, lane_mask):
    out = subprocess.run([DRIVER], text=True, capture_output=True,
                         input="compact %d %d\nwords %d\n%s\n"
                         % (cap_pairs, lane_mask, len(words),
                            " ".join(map(str, words))))
    if out.returncode != 0:
        raise RuntimeError("compact failed: " + out.stdout)
    pairs, head = [], None
    for ln in out.stdout.splitlines():
        f = ln.split()
        if not f:
            continue
        if f[0] == "COMPACT":
            head = (int(f[1]), int(f[2]), int(f[3]))   # pairs, out_count, compacted
        elif f[0] == "P":
            pairs.append((int(f[1]), int(f[2])))
    return head, pairs


def edge_cases(b):
    """R658 (B13, the edge half): the board's RLE edge encoder against the
    PC's expander.

    The board stores one (index, word) pair per CHANGE and the PC rebuilds
    a full span from them. The two halves have shipped together since R604
    and had never been run against each other: enf_goldens.h pins the wire
    FRAMING of a block, not what comes back out of it. This compresses
    with the real firmware and expands with the PC's law, which is the
    only way the pair can be wrong together and still look right.
    """
    rng = random.Random(658)

    # ---- control: a hand-checkable record ------------------------------
    w = [3, 3, 0, 0, 5, 5]
    head, pairs = board_compact(w, 100, 0xFFFF)
    b.check(head[:2] == (3, 6) and pairs == [(0, 3), (2, 0), (4, 5)],
            "edge control: three changes in six samples give three pairs at "
            "0, 2 and 4", str(pairs))
    b.check(host_law.logic_expand(pairs, 6) == w,
            "edge control: the PC rebuilds exactly those six samples")

    # ---- round trip over random records and masks ----------------------
    trials = mismatches = 0
    total_pairs = 0
    for lanes in (1, 2, 3, 8, 16):
        mask = (1 << lanes) - 1
        for _ in range(60):
            n = rng.randint(1, 400)
            # A bus, not noise: hold a level for a while, then change.
            words, v = [], rng.randrange(1 << lanes)
            while len(words) < n:
                run = rng.randint(1, 12)
                words.extend([v] * run)
                v = rng.randrange(1 << lanes)
            words = words[:n]
            head, pairs = board_compact(words, 4096, mask)
            got = host_law.logic_expand(pairs, head[1])
            want = [x & mask for x in words[:head[1]]]
            trials += 1
            total_pairs += head[0]
            if got != want:
                mismatches += 1
    b.check(mismatches == 0 and trials == 300,
            "edge the round trip is exact across 300 random records and 5 "
            "lane masks: every sample the board compressed comes back out "
            "of the PC's expander unchanged",
            "%d trials, %d pairs, %d mismatches"
            % (trials, total_pairs, mismatches))

    # ---- the mask is applied by the board, and the PC inherits it ------
    words = [0xFFFF] * 4
    head, pairs = board_compact(words, 100, 0x000F)
    b.check(head[0] == 1 and pairs[0][1] == 0x000F,
            "edge the board stores the MASKED word, so lanes nobody asked "
            "for never reach the wire", str(pairs))
    b.check(host_law.logic_expand(pairs, head[1]) == [0x000F] * 4,
            "edge and the PC rebuilds the masked record, not the original")

    # ---- the cut: a pair budget smaller than the record ----------------
    words = []
    for i in range(50):
        words.extend([i & 1] * 2)          # 50 changes
    head, pairs = board_compact(words, 10, 0xFFFF)
    b.check(head[0] == 10 and head[1] < len(words) and head[2] == 1,
            "edge when the pair budget runs out the board CUTS and reports "
            "how many samples it actually described, rather than truncating "
            "silently", "%d pairs covering %d of %d samples"
            % (head[0], head[1], len(words)))
    b.check(host_law.logic_expand(pairs, head[1])
            == [x & 0xFFFF for x in words[:head[1]]],
            "edge and the prefix it did describe round-trips exactly, so a "
            "cut block is short but never wrong")

    # ---- a flat record is one pair, not zero ---------------------------
    head, pairs = board_compact([0] * 64, 100, 0xFFFF)
    b.check(head[0] == 1 and pairs == [(0, 0)],
            "edge a record that never changes still emits its opening "
            "level, so an all-low bus is not an empty block", str(pairs))
    b.check(host_law.logic_expand(pairs, 64) == [0] * 64,
            "edge control: and that one pair rebuilds all 64 samples")


def i2c_wave(ops, q=4, scl_lane=0, sda_lane=1, idle=6, tail=6, settle=0):
    """Build an I2C waveform.

    q       = samples per SCL half-phase, so 2*q samples per SCL period.
    settle  = how many samples the SDA change LAGS the SCL rise. 0 is a
              clean setup time (SDA settled while SCL was low, which is
              what the bus specifies). A non-zero lag is what the SAMPLE
              GRID produces when the real setup time is shorter than one
              sample period -- at 4 samples per SCL period one sample is
              25% of the period, while I2C standard mode only promises
              250 ns of setup in a 10 us period, so the grid routinely
              lands the two edges on adjacent samples.
    """
    s = []

    def emit(scl, sda, n):
        s.extend([(scl, sda)] * n)

    emit(1, 1, idle)
    for op in ops:
        if op[0] == "start":
            emit(1, 1, q); emit(1, 0, q); emit(0, 0, q)
        elif op[0] == "restart":
            emit(0, 1, q); emit(1, 1, q); emit(1, 0, q); emit(0, 0, q)
        elif op[0] == "byte":
            val, ack = op[1], op[2]
            prev = s[-1][1]
            for k in range(8):
                bit = (val >> (7 - k)) & 1
                if settle == 0:
                    emit(0, bit, q); emit(1, bit, q)
                else:
                    emit(0, prev, q)
                    emit(1, prev, settle); emit(1, bit, q - settle)
                prev = bit
            a = 0 if ack else 1
            if settle == 0:
                emit(0, a, q); emit(1, a, q)
            else:
                emit(0, prev, q); emit(1, prev, settle); emit(1, a, q - settle)
        elif op[0] == "stop":
            emit(0, 0, q); emit(1, 0, q); emit(1, 1, q)
    emit(1, 1, tail)
    return [(scl << scl_lane) | (sda << sda_lane) for scl, sda in s]


def board_i2c(words, scl_lane=0, sda_lane=1):
    return drive(["proto i2c", "opt bits 8",
                  "opt clk_lane %d" % scl_lane,
                  "opt data_lane %d" % sda_lane,
                  "words %d" % len(words), " ".join(map(str, words))])[0]


def _i2c_norm_board(frames):
    """Board frames -> the comparable vocabulary.

    The board has no RESTART kind, so a repeated START arrives as a plain
    START; both sides are folded to 'cond' and the distinction is asserted
    separately rather than hidden here.
    """
    out = []
    for f in frames:
        if f["kind"] in (KIND_START, KIND_STOP):
            out.append(("cond", None, None))
        elif f["kind"] in (KIND_ADDR, KIND_DATA):
            out.append(("byte", f["value"], not (f["flags"] & FLAG_NACK)))
    return out


def _i2c_norm_host(items):
    out = []
    for it in items:
        if it["kind"] in (host_law.I2C_START, host_law.I2C_RESTART,
                          host_law.I2C_STOP):
            out.append(("cond", None, None))
        else:
            out.append(("byte", it["value"], it["ack"]))
    return out


def _i2c_rand_txn(rnd):
    """A random transaction plus the answer it MUST produce.

    R657's lesson (the SPI mode sweep): scoring board == host can pass on
    two engines being identically wrong, so every case here is scored
    against the payload that was built, not against the other engine.
    """
    ops = [("start",)]
    want = [("cond", None, None)]
    n = rnd.randint(1, 4)
    for k in range(n):
        v = rnd.randrange(256)
        a = rnd.random() < 0.8
        ops.append(("byte", v, a))
        want.append(("byte", v, a))
        if k == 0 and rnd.random() < 0.25:
            ops.append(("restart",))
            want.append(("cond", None, None))
            v2, a2 = rnd.randrange(256), rnd.random() < 0.8
            ops.append(("byte", v2, a2))
            want.append(("byte", v2, a2))
    ops.append(("stop",))
    want.append(("cond", None, None))
    return ops, want


def i2c_cases(b):
    """R659 (B-3, B25): the third engine put side by side -- I2C.

    I2cBytes.Extract is the SHARED core behind both I2cDecoder and
    SmbusDecoder ("the one-truth rule"), so this covers the SMBus ask in
    B26 at the byte level too.
    """
    rnd = random.Random(658)

    # --- 1. A well-formed bus: the two engines must simply agree. -------
    clean_dis = 0
    clean_bad = 0
    trials = 0
    for q in (2, 3, 4, 6, 8):
        for _ in range(200):
            ops, want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q)
            bd = _i2c_norm_board(board_i2c(w))
            hs = _i2c_norm_host(host_law.i2c_host(w))
            trials += 1
            if bd != hs:
                clean_dis += 1
            if bd != want or hs != want:
                clean_bad += 1
    b.check(clean_dis == 0 and clean_bad == 0,
            "i2c: on a well-formed bus the board and the PC agree AND are "
            "right",
            "%d transactions over 5 sample rates, %d disagreements, %d "
            "wrong answers" % (trials, clean_dis, clean_bad))

    # --- 2. THE RACE. ---------------------------------------------------
    # One sample of settling lag between the SDA change and the SCL rise.
    # R105 gave the PC a margin for exactly this and R115 made it read the
    # SETTLED level of the high phase rather than the level at the edge.
    # Neither crossed to the board, which still treats any SDA move while
    # SCL is high as a condition and samples the bit at the edge instant.
    tight_board_wrong = tight_host_wrong = tight_lost = 0
    tight_trials = 0
    for q in (2, 3):
        for _ in range(200):
            ops, want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q, settle=1)
            bd = _i2c_norm_board(board_i2c(w))
            hs = _i2c_norm_host(host_law.i2c_host(w))
            tight_trials += 1
            if bd != want:
                tight_board_wrong += 1
            if hs != want:
                tight_host_wrong += 1
            if not [x for x in bd if x[0] == "byte"]:
                tight_lost += 1
    b.check(tight_host_wrong == 0,
            "i2c: at a marginal sample rate the PC's race margin recovers "
            "every transaction",
            "%d transactions, %d wrong" % (tight_trials, tight_host_wrong))
    b.check(tight_board_wrong >= tight_trials - 1,
            "i2c: the SAME captures are destroyed on the board, which has "
            "no race margin",
            "%d of %d wrong, and %d lost EVERY byte"
            % (tight_board_wrong, tight_trials, tight_lost))
    b.check(tight_lost >= 380,
            "i2c: the board does not merely misread a bit -- the fake "
            "conditions wipe the whole transaction",
            "%d of %d captures returned not one byte"
            % (tight_lost, tight_trials))

    # --- 3. The bound, so the finding is not overstated. ----------------
    # With a long high phase an SDA move in the middle of it IS a START or
    # a STOP by the bus's own definition, and both engines say so. The
    # divergence is confined to the marginal-rate regime.
    loose_dis = 0
    for q in (6, 8):
        for _ in range(100):
            ops, _want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q, settle=1)
            bd = _i2c_norm_board(board_i2c(w))
            hs = _i2c_norm_host(host_law.i2c_host(w))
            if bd != hs:
                loose_dis += 1
    b.check(loose_dis <= 10,
            "i2c: at a generous sample rate a mid-phase SDA move IS a "
            "condition and both engines agree it is",
            "%d of 200 disagreements" % loose_dis)

    # --- 4. The distinction the board does not carry. -------------------
    w = i2c_wave([("start",), ("byte", 0xA0, True), ("restart",),
                  ("byte", 0xA1, True), ("stop",)], q=4)
    frames = board_i2c(w)
    items = host_law.i2c_host(w)
    b.check(len([f for f in frames if f["kind"] == KIND_START]) == 2
            and len([i for i in items
                     if i["kind"] == host_law.I2C_RESTART]) == 1,
            "i2c: the PC separates RESTART from START; the board emits "
            "START for both -- a real difference in what the row SAYS, "
            "with the same bytes under it",
            "board STARTs=%d, host RESTARTs=%d"
            % (len([f for f in frames if f["kind"] == KIND_START]),
               len([i for i in items
                    if i["kind"] == host_law.I2C_RESTART])))
    bd = _i2c_norm_board(frames)
    hs = _i2c_norm_host(items)
    b.check(bd == hs,
            "i2c: and once RESTART is folded to a condition the two "
            "engines read the repeated-start transaction identically")

    # --- 5. The address/data split, which the board DOES carry. ---------
    w = i2c_wave([("start",), ("byte", 0x5A, True), ("byte", 0x77, True),
                  ("stop",)], q=4)
    frames = board_i2c(w)
    addr = [f for f in frames if f["kind"] == KIND_ADDR]
    data = [f for f in frames if f["kind"] == KIND_DATA]
    items = [i for i in host_law.i2c_host(w) if i["kind"] == host_law.I2C_BYTE]
    b.check(len(addr) == 1 and addr[0]["value"] == 0x5A
            and len(data) == 1 and data[0]["value"] == 0x77
            and [i["addr"] for i in items] == [True, False],
            "i2c: both engines mark the first byte after START as the "
            "address and the rest as data")

    # --- 6. NACK is a flag on both sides, never a dropped row. ----------
    w = i2c_wave([("start",), ("byte", 0x33, False), ("stop",)], q=4)
    frames = board_i2c(w)
    items = [i for i in host_law.i2c_host(w) if i["kind"] == host_law.I2C_BYTE]
    nacked = [f for f in frames if f["flags"] & FLAG_NACK]
    b.check(len(nacked) == 1 and nacked[0]["value"] == 0x33
            and len(items) == 1 and items[0]["ack"] is False,
            "i2c: a NACKed byte is delivered and flagged by both, not "
            "dropped by either")


def budget_cases(b):
    """The measured budget's constants, pinned to the firmware header."""
    enf_h = open(os.path.join(FIRMWARE, "enf.h"), encoding="utf-8",
                 errors="replace").read()
    import re
    per = re.search(r"#define\s+ENF_DEC_WU_PER_SLOT\s+(\d+)u", enf_h)
    vote = re.search(r"#define\s+ENF_DEC_WU_VOTE\s+(\d+)u", enf_h)
    b.check(per is not None and vote is not None,
            "the firmware states the measured budget as named constants")
    if not (per and vote):
        return
    fleet = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                              "Signals", "DecoderFleet.cs"),
                 encoding="utf-8", errors="replace").read()
    cper = re.search(r"WorkUnitsPerSlot\s*=\s*(\d+)\s*;", fleet)
    cvote = re.search(r"WorkUnitsVote\s*=\s*(\d+)\s*;", fleet)
    b.check(cper is not None and cper.group(1) == per.group(1),
            "and the C# charges the same per-slot number the firmware does",
            "C %s vs C# %s" % (per.group(1), cper.group(1) if cper else "missing"))
    b.check(cvote is not None and cvote.group(1) == vote.group(1),
            "and the same for the vote")
    b.check("lanesUsed + 1 + (timed ? 1 : 0)" not in fleet,
            "the per-wire formula is gone from the C#, not merely commented out")
    b.check("lanes + 1u + timed" not in
            open(os.path.join(FIRMWARE, "enf_logic_decode.c"),
                 encoding="utf-8", errors="replace").read(),
            "and gone from the firmware")


def vote_cases(b):
    """The vote span, and that the board declares when it is not the PC's."""
    lane = 3
    for fs, baud, want_parity in ((1000000, 115200, 1), (2000000, 9600, 0)):
        spb = fs / float(baud)
        cell = int(round(spb * Q16))
        w = vectors.uart_wave([0x41], spb, lane=lane)
        _, _, vote = drive(["proto uart", "opt data_lane %d" % lane,
                            "opt bits 8", "opt cell_q16 %d" % cell,
                            "words %d" % len(w), " ".join(map(str, w))])
        span, parity = vote
        pc_span = int(math.floor(spb / 4.0))
        b.check(span == min(32, pc_span),
                "UART %d @ %d: the board resolves the PC's vote span, capped" % (baud, fs),
                "board %d, PC %d" % (span, pc_span))
        b.check(parity == want_parity,
                "UART %d @ %d: and it reports %s"
                % (baud, fs, "identical sampling"
                   if want_parity else "that the cap left the windows different"))


def main():
    verbose = "--verbose" in sys.argv
    if not build():
        print("mirror_r656 offload parity: BUILD FAILED")
        return 1
    print("R656 offload parity — the board's engines against the PC's law")
    b = Battery(verbose)
    uart_cases(b)
    find_cases(b)
    spi_cases(b)
    edge_cases(b)
    i2c_cases(b)
    budget_cases(b)
    vote_cases(b)
    print("offload parity: %d/%d" % (b.passed, b.passed + b.failed))
    return 1 if b.failed else 0


if __name__ == "__main__":
    sys.exit(main())
