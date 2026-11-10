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


def drive_meta(lines):
    """R660: the same driver, for the answers that are not frames.

    drive() returns a 3-tuple that a dozen call sites unpack, so the
    detector's guesses and the per-slot census get their own reader
    rather than a fourth element nobody asked for.
    """
    p = subprocess.run([DRIVER], input="\n".join(lines) + "\n",
                       capture_output=True, text=True)
    if p.returncode != 0:
        raise RuntimeError("parity_driver failed (%d): %s"
                           % (p.returncode, p.stdout.strip()))
    out = {"guesses": [], "stats": None, "refused": False}
    for ln in p.stdout.splitlines():
        f = ln.split()
        if not f:
            continue
        if f[0] == "GUESS":
            out["guesses"].append({"proto": int(f[1]), "clk": int(f[2]),
                                   "data": int(f[3]), "conf": int(f[4]),
                                   "cell_q16": int(f[5])})
        elif f[0] == "STATS":
            if f[1] == "REFUSED":
                out["refused"] = True
            else:
                out["stats"] = {"frames": int(f[1]), "errors": int(f[2]),
                                "timeouts": int(f[3]), "edges": int(f[4])}
        elif f[0] == "REFUSED":
            out["refused"] = True
    return out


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

    # --- 2. THE RACE, CURED ON BOTH SIDES (R662, B-3). -----------------
    # R659 measured one sample of settling lag between the SDA change and
    # the SCL rise and reported "the PC's margin recovers, the board has
    # none". That was true only at the 2..3 samples per SCL period it
    # tried. Swept properly, the PC's forward half of the pause test --
    # "SCL is still high two samples from now" -- is satisfied by the
    # ORDINARY high phase of any clock sampled at 4+ samples per period,
    # so from q=4 upward BOTH engines turned every settling data bit into
    # a fake condition and returned NOT ONE BYTE. The old case #3 below
    # then recorded that as the two engines "agreeing" -- R657's trap,
    # written down as reassurance.
    #
    # Both now take the margin from the clock itself: a condition must sit
    # at least half of the last completed high phase into the current high
    # run. Causal on both sides, so the board runs the same law.
    race_board = race_host = race_dis = 0
    race_trials = 0
    for q in (2, 3, 4, 6, 8, 12, 16):
        for _ in range(60):
            ops, want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q, settle=1)
            bd = _i2c_norm_board(board_i2c(w))
            hs = _i2c_norm_host(host_law.i2c_host(w))
            race_trials += 1
            if bd != want:
                race_board += 1
            if hs != want:
                race_host += 1
            if bd != hs:
                race_dis += 1
    b.check(race_board == 0 and race_host == 0 and race_dis == 0,
            "i2c: with one sample of settling lag BOTH engines now read "
            "every transaction correctly, across 7 sample rates - the "
            "regime that used to return zero bytes on both sides",
            "%d transactions, board wrong %d, PC wrong %d, disagreements %d"
            % (race_trials, race_board, race_host, race_dis))

    # The cure is not "accept everything": a condition must still be a
    # condition. Scored against the PAYLOAD, never against the other
    # engine (R657).
    cond_ok = 0
    for q in (4, 8):
        for _ in range(40):
            ops, want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q, settle=0)
            if (_i2c_norm_board(board_i2c(w)) == want
                    and _i2c_norm_host(host_law.i2c_host(w)) == want):
                cond_ok += 1
    b.check(cond_ok == 80,
            "i2c: and a clean bus is still read exactly right - the margin "
            "suppresses the settling race, not the START and STOP it "
            "exists to find", "%d of 80" % cond_ok)

    # --- 3. THE BOUND, MEASURED RATHER THAN HOPED. ---------------------
    # The margin is half the observed high phase and never below two
    # samples, so the lag it can absorb is bounded BY THE SAMPLE RATE.
    # Two samples of lag at q=4 is a change halfway through the high
    # phase, which is genuinely indistinguishable from a condition - and
    # both engines say so, together. This is the honest edge of the cure,
    # not a regime anyone should pretend is covered.
    edge = {}
    for q in (4, 8):
        bad = 0
        for _ in range(40):
            ops, want = _i2c_rand_txn(rnd)
            w = i2c_wave(ops, q=q, settle=2)
            if _i2c_norm_board(board_i2c(w)) != want:
                bad += 1
        edge[q] = bad
    b.check(edge[4] >= 35 and edge[8] == 0,
            "i2c: the bound is the clock, and it MOVES with it - two "
            "samples of lag is fatal at 4 samples per SCL period (half "
            "the phase) and harmless at 8, where half the phase is 4",
            "q=4: %d of 40 wrong, q=8: %d of 40 wrong" % (edge[4], edge[8]))

    # A NEGATIVE CONTROL for the margin itself: if the margin is the
    # thing doing the work, a waveform whose condition sits INSIDE the
    # margin must be missed. Build a START whose SDA fall is one sample
    # after the clock rises -- physically a malformed condition -- and
    # require BOTH engines to decline it rather than invent a frame.
    bad_start = [(1, 1)] * 6 + [(0, 1)] * 4 + [(1, 1)] * 1 + [(1, 0)] * 3 \
        + [(0, 0)] * 4 + [(1, 1)] * 6
    bw = [(scl << 0) | (sda << 1) for scl, sda in bad_start]
    b.check(not [x for x in _i2c_norm_board(board_i2c(bw)) if x[0] == "cond"]
            and not [x for x in _i2c_norm_host(host_law.i2c_host(bw))
                     if x[0] == "cond"],
            "i2c NEGATIVE CONTROL: an SDA fall one sample into a high "
            "phase is NOT promoted to a START by either engine - which is "
            "the only reason the settling bits above survive")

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


KIND_LEFT = _enf_const("ENF_DEC_KIND_LEFT")
KIND_RIGHT = _enf_const("ENF_DEC_KIND_RIGHT")
KIND_RESET = _enf_const("ENF_DEC_KIND_RESET")
KIND_PRESENCE = _enf_const("ENF_DEC_KIND_PRESENCE")
KIND_TDI = _enf_const("ENF_DEC_KIND_TDI")
KIND_TDO = _enf_const("ENF_DEC_KIND_TDO")
FLAG_PARITY = _enf_const("ENF_DEC_FLAG_PARITY")
FLAG_FRAMING = _enf_const("ENF_DEC_FLAG_FRAMING")


def fleet_cases(b):
    """R660 (B-3, R-03, B25, B26): the REST of the fleet.

    B-3 asks for the independent correctness of the board's remaining
    engines. Six of the ten had never been executed against anything but
    hand-written expectations in test_host.c. Each engine below is driven
    with a waveform built to the PROTOCOL, and the board's answer is
    scored against the payload that was encoded -- not against another
    engine, which R657 showed can agree while both are wrong.
    """
    rnd = random.Random(662)

    # ---- Parallel: N lanes latched on one strobe edge -----------------
    def par_wave(vals, q=3, d0=0, width=8, clk=12):
        s = []
        for v in [0] + list(vals):
            s.extend([(0, v)] * q)
            s.extend([(1, v)] * q)
        s.extend([(0, 0)] * q)
        return [(c << clk) | ((v & ((1 << width) - 1)) << d0) for c, v in s]

    bad = 0
    for _ in range(200):
        vals = [rnd.randrange(256) for _ in range(rnd.randint(1, 6))]
        w = par_wave(vals)
        fr = drive(["proto parallel", "opt bits 8", "opt clk_lane 12",
                    "opt data_lane 0", "opt base_lane 0", "opt lanes 8",
                    "opt rising 1", "words %d" % len(w),
                    " ".join(map(str, w))])[0]
        bv = [f["value"] for f in fr if f["kind"] == KIND_DATA]
        hv = [x["value"] for x in host_law.parallel_host(w, 0, 8, 12, True)]
        if bv != hv or bv != [0] + list(vals):
            bad += 1
    b.check(bad == 0, "parallel: board and PC latch the same value on the "
                      "same strobe edge", "200 random bursts, %d wrong" % bad)

    # ---- PS/2: 11 bits on the clock's falling edge --------------------
    def ps2_wave(vals, q=3, bad_parity=False, bad_stop=False):
        s = [(1, 1)] * (q * 2)
        for v in vals:
            bits = [0] + [(v >> k) & 1 for k in range(8)]
            par = 1 - (bin(v).count("1") & 1)
            if bad_parity:
                par ^= 1
            bits.append(par)
            bits.append(0 if bad_stop else 1)
            for bit in bits:
                s.extend([(1, bit)] * q)
                s.extend([(0, bit)] * q)
            s.extend([(1, 1)] * q)
        s.extend([(1, 1)] * (q * 2))
        return [c | (d << 1) for c, d in s]

    bad = 0
    for _ in range(200):
        vals = [rnd.randrange(256) for _ in range(rnd.randint(1, 4))]
        w = ps2_wave(vals)
        fr = drive(["proto ps2", "opt bits 8", "opt clk_lane 0",
                    "opt data_lane 1", "words %d" % len(w),
                    " ".join(map(str, w))])[0]
        bv = [f["value"] for f in fr if f["kind"] == KIND_DATA]
        hv = [x["value"] for x in host_law.ps2_host(w)]
        flagged = [f for f in fr
                   if f["flags"] & (FLAG_PARITY | FLAG_FRAMING)]
        if bv != hv or bv != vals or flagged:
            bad += 1
    b.check(bad == 0, "ps2: board and PC read the same byte on every clock "
                      "falling edge, with no false parity or framing flag",
            "200 random bursts, %d wrong" % bad)
    w = ps2_wave([0x5A], bad_parity=True)
    fr = drive(["proto ps2", "opt bits 8", "opt clk_lane 0",
                "opt data_lane 1", "words %d" % len(w),
                " ".join(map(str, w))])[0]
    hv = host_law.ps2_host(w)
    b.check(len(fr) == 1 and (fr[0]["flags"] & FLAG_PARITY)
            and fr[0]["value"] == 0x5A
            and len(hv) == 1 and (hv[0]["flags"] & 1) and hv[0]["value"] == 0x5A,
            "ps2: a bad parity bit flags the byte on both sides and still "
            "delivers it")

    # ---- I2S: the format the board could not be told about ------------
    def i2s_wave(words_, q=2, bits=8, philips=True):
        s = [(0, 0, 0)] * q
        for wi, v in enumerate(words_):
            ch = wi & 1
            seq = ([None] if philips else []) \
                + [(v >> (bits - 1 - k)) & 1 for k in range(bits)]
            for bit in seq:
                lv = 0 if bit is None else bit
                s.extend([(0, ch, lv)] * q)
                s.extend([(1, ch, lv)] * q)
        s.extend([(0, 0, 0)] * q)
        return [c | (ws << 1) | (d << 2) for c, ws, d in s]

    for philips in (True, False):
        bad = 0
        for _ in range(200):
            vals = [rnd.randrange(256) for _ in range(rnd.randint(2, 6))]
            w = i2s_wave(vals, philips=philips)
            fr = drive(["proto i2s", "opt bits 8", "opt clk_lane 0",
                        "opt ws_lane 1", "opt data_lane 2",
                        "opt i2s_philips %d" % (1 if philips else 0),
                        "words %d" % len(w), " ".join(map(str, w))])[0]
            bv = [f["value"] for f in fr
                  if f["kind"] in (KIND_LEFT, KIND_RIGHT)]
            hv = [x["value"] for x in
                  host_law.i2s_host(w, bits=8, philips=philips)]
            # Neither side may guess the word whose WS boundary it never
            # saw, so both start at the second word.
            if bv != hv or bv != vals[1:]:
                bad += 1
        b.check(bad == 0,
                "i2s: board and PC agree word for word in %s format"
                % ("Philips" if philips else "left-justified"),
                "200 random streams, %d wrong" % bad)

    # The defect this round cured, pinned so it cannot come back: with
    # the format flag OFF a Philips stream is read one bit out.
    w = i2s_wave([0xA5, 0x3C, 0x5A, 0xC3], philips=True)
    fr = drive(["proto i2s", "opt bits 8", "opt clk_lane 0", "opt ws_lane 1",
                "opt data_lane 2", "opt i2s_philips 0",
                "words %d" % len(w), " ".join(map(str, w))])[0]
    shifted = [f["value"] for f in fr if f["kind"] in (KIND_LEFT, KIND_RIGHT)]
    b.check(shifted == [0x1E, 0x2D, 0x61],
            "i2s: and the old left-justified reading of a Philips stream "
            "really is every word shifted one bit -- the defect, kept "
            "visible so the flag cannot quietly stop mattering",
            "%s" % [hex(v) for v in shifted])

    # ---- Manchester: the mid-bit transition IS the data ---------------
    def manch_wave(bits, cell=8):
        # The engine locks on the FIRST transition and treats it as a
        # MID-BIT, so the line must idle at the first half-cell's own
        # level. Idling high regardless makes the idle->bit0 boundary a
        # spurious transition and loses half the bytes -- a harness bug
        # that cost 106 of 200 before it was found.
        # R661: IEEE 802.3 is 0 = HIGH-to-LOW at mid-bit, 1 = LOW-to-HIGH,
        # so a 1 starts LOW. Until R661 this builder (and both engines,
        # and the PC's own generator) had the two convention names
        # swapped, so everything agreed while everything was mislabelled.
        lvl = 0 if bits[0] else 1
        s = [lvl] * cell
        for bit in bits:
            s.extend([0 if bit else 1] * (cell // 2))
            s.extend([1 if bit else 0] * (cell // 2))
        s.extend([s[-1]] * cell)
        return [v << 3 for v in s]

    bad = 0
    for _ in range(200):
        v = rnd.randrange(256)
        w = manch_wave([(v >> (7 - k)) & 1 for k in range(8)])
        fr = drive(["proto manchester", "opt bits 8", "opt data_lane 3",
                    "opt ieee 1", "opt cell_q16 %d" % (8 * Q16),
                    "words %d" % len(w), " ".join(map(str, w))])[0]
        if [f["value"] for f in fr if f["kind"] == KIND_DATA] != [v]:
            bad += 1
    b.check(bad == 0, "manchester: every IEEE 802.3 byte comes back exactly, "
                      "with no clock anywhere in the capture",
            "200 random bytes, %d wrong" % bad)

    # ---- 1-Wire: the bit is the LOW DURATION --------------------------
    def ow_wave(vals, slot=70, reset=600):
        s = [1] * slot
        s.extend([0] * reset); s.extend([1] * slot)
        s.extend([0] * 120);   s.extend([1] * slot)
        for v in vals:
            for k in range(8):
                low = 6 if ((v >> k) & 1) else 60
                s.extend([0] * low)
                s.extend([1] * (slot - low))
        s.extend([1] * slot)
        return [v << 2 for v in s]

    bad = 0
    for _ in range(100):
        vals = [rnd.randrange(256) for _ in range(rnd.randint(1, 3))]
        w = ow_wave(vals)
        fr = drive(["proto onewire", "opt bits 8", "opt data_lane 2",
                    "opt cell_q16 %d" % (70 * Q16),
                    "opt reset_q16 %d" % (600 * Q16 // 2),
                    "words %d" % len(w), " ".join(map(str, w))])[0]
        if ([f["value"] for f in fr if f["kind"] == KIND_DATA] != vals
                or len([f for f in fr if f["kind"] == KIND_RESET]) != 1
                or len([f for f in fr if f["kind"] == KIND_PRESENCE]) != 1):
            bad += 1
    b.check(bad == 0, "onewire: reset, presence and every byte are read from "
                      "pure timing, and the reset pulse does not become a bit",
            "100 random frames, %d wrong" % bad)

    # ---- NEC IR: pulse distance, and the header that is not a bit -----
    def nec_wave(code, tick=10):
        s = [0] * (tick * 4)
        s.extend([1] * (tick * 16)); s.extend([0] * (tick * 8))
        for k in range(32):
            s.extend([1] * tick)
            s.extend([0] * (tick * 3 if ((code >> k) & 1) else tick))
        s.extend([1] * tick); s.extend([0] * (tick * 4))
        return [v << 1 for v in s]

    bad = 0
    for _ in range(100):
        code = rnd.randrange(1 << 16)
        w = nec_wave(code)
        fr = drive(["proto nec", "opt bits 8", "opt data_lane 1",
                    "opt active_low 0", "opt cell_q16 %d" % (10 * Q16),
                    "words %d" % len(w), " ".join(map(str, w))])[0]
        if [f["value"] for f in fr if f["kind"] == KIND_DATA] != [code]:
            bad += 1
    b.check(bad == 0, "nec: the 9 ms lead-in and its 4.5 ms space stay a "
                      "HEADER, so no spurious leading 1 enters the payload",
            "100 random frames, %d wrong" % bad)

    # ---- JTAG: TDI and TDO shifted together ---------------------------
    bad = 0
    for _ in range(100):
        ti = [rnd.randrange(2) for _ in range(8)]
        to = [rnd.randrange(2) for _ in range(8)]
        s = [(0, 0, 0)] * 2
        for a, c in zip(ti, to):
            s.extend([(0, a, c)] * 2)
            s.extend([(1, a, c)] * 2)
        s.extend([(0, 0, 0)] * 2)
        w = [c | (i_ << 1) | (o << 2) for c, i_, o in s]
        fr = drive(["proto jtag", "opt bits 8", "opt clk_lane 0",
                    "opt data_lane 1", "opt tdo_lane 2", "opt tms_lane 3",
                    "words %d" % len(w), " ".join(map(str, w))])[0]
        wi = sum(v << k for k, v in enumerate(ti))
        wo = sum(v << k for k, v in enumerate(to))
        if ([f["value"] for f in fr if f["kind"] == KIND_TDI] != [wi]
                or [f["value"] for f in fr if f["kind"] == KIND_TDO] != [wo]):
            bad += 1
    b.check(bad == 0, "jtag: TDI and TDO are shifted on the same TCK rise "
                      "and reported as a labelled pair",
            "100 random shifts, %d wrong" % bad)


PROTO_SPI = _enf_const("ENF_DEC_PROTO_SPI")
PROTO_UART = _enf_const("ENF_DEC_PROTO_UART")
PROTO_I2C = _enf_const("ENF_DEC_PROTO_I2C")
PROTO_MANCHESTER = _enf_const("ENF_DEC_PROTO_MANCHESTER")
PROTO_ONEWIRE = _enf_const("ENF_DEC_PROTO_ONEWIRE")
PROTO_NEC = _enf_const("ENF_DEC_PROTO_NEC")


def _det_waves(rnd):
    """Captures built to each protocol, for the detector to name."""
    def spi(vals, q=3):
        s = [(0, 0)] * q
        for v in vals:
            for k in range(7, -1, -1):
                bit = (v >> k) & 1
                s.extend([(0, bit)] * q)
                s.extend([(1, bit)] * q)
        s.extend([(0, 0)] * q)
        return [c | (d << 1) for c, d in s]

    def i2c(vals, q=4):
        s = [(1, 1)] * q * 2
        s.extend([(1, 0)] * q)                 # START: SDA falls, SCL high
        for v in vals:
            for k in range(7, -1, -1):
                bit = (v >> k) & 1
                s.extend([(0, bit)] * q)
                s.extend([(1, bit)] * q)
            s.extend([(0, 0)] * q)
            s.extend([(1, 0)] * q)             # ACK
        s.extend([(0, 0)] * q)
        s.extend([(1, 0)] * q)
        s.extend([(1, 1)] * q * 2)             # STOP
        return [c | (d << 1) for c, d in s]

    def uart(vals, spb=16):
        s = [1] * spb * 2
        for v in vals:
            s.extend([0] * spb)
            for k in range(8):
                s.extend([(v >> k) & 1] * spb)
            s.extend([1] * spb)
        s.extend([1] * spb * 2)
        return [x << 1 for x in s]

    def manch(bits, cell=8):
        s = [1 if bits[0] else 0] * cell
        for bit in bits:
            s.extend([1 if bit else 0] * (cell // 2))
            s.extend([0 if bit else 1] * (cell // 2))
        s.extend([s[-1]] * cell)
        return [v << 1 for v in s]

    def onewire(vals, slot=70, reset=600):
        s = [1] * slot
        s.extend([0] * reset); s.extend([1] * slot)
        s.extend([0] * 120);   s.extend([1] * slot)
        for v in vals:
            for k in range(8):
                low = 6 if ((v >> k) & 1) else 60
                s.extend([0] * low)
                s.extend([1] * (slot - low))
        s.extend([1] * slot)
        return [v << 1 for v in s]

    def nec(code, tick=10):
        s = [0] * (tick * 4)
        s.extend([1] * (tick * 16)); s.extend([0] * (tick * 8))
        for k in range(32):
            s.extend([1] * tick)
            s.extend([0] * (tick * 3 if ((code >> k) & 1) else tick))
        s.extend([1] * tick); s.extend([0] * (tick * 4))
        return [v << 1 for v in s]

    return [
        ("SPI", PROTO_SPI,
         lambda: spi([rnd.randrange(256) for _ in range(4)])),
        ("I2C", PROTO_I2C,
         lambda: i2c([rnd.randrange(256) for _ in range(3)])),
        ("UART", PROTO_UART,
         lambda: uart([rnd.randrange(256) for _ in range(3)])),
        ("Manchester", PROTO_MANCHESTER,
         lambda: manch([rnd.randrange(2) for _ in range(8)])),
        ("1-Wire", PROTO_ONEWIRE,
         lambda: onewire([rnd.randrange(256)])),
        ("NEC", PROTO_NEC, lambda: nec(rnd.randrange(1 << 16))),
    ]


def detect_cases(b):
    """R660 (B-8, B25): WHICH PROTOCOL IS THIS?

    Until now the operator's actual question could only be answered by
    guessing a protocol, arming it, and seeing whether the output
    looked like anything. ENF_DecodeDetect answers it from the shape of
    the capture.

    Every case below is scored against the protocol the waveform was
    BUILT from, and the negative controls matter at least as much: a
    detector that names something for every input is not a detector,
    it is a random number generator with opinions.
    """
    rnd = random.Random(991)
    # UART is the one member of the family with an IRREDUCIBLE overlap,
    # and the floor says so honestly rather than being tuned away. See
    # the ambiguity witness below for what the two misses actually are.
    floor = {"UART": 38}
    for name, want, make in _det_waves(rnd):
        hits = 0
        for _ in range(40):
            w = make()
            g = drive_meta(["detect 0", "words %d" % len(w),
                            " ".join(map(str, w))])["guesses"]
            if g and g[0]["proto"] == want:
                hits += 1
        need = floor.get(name, 40)
        b.check(hits >= need,
                "detect: a %s capture is named %s, unprompted%s"
                % (name, name, "" if need == 40 else " (%d/40 or better)"
                   % need),
                "%d/40 top-1" % hits)

    # THE AMBIGUITY, named instead of buried. A UART byte stream whose
    # every run happens to be one or two bit-cells long is not merely
    # hard to tell from Manchester - it is the SAME WAVEFORM. Both are
    # two levels alternating at one or two units. No pulse-width
    # analysis can separate them, so the detector reports Manchester
    # and is not wrong to; it is the caller's reminder that this
    # function suggests and does not decide.
    def uart_bytes(vals, spb=16):
        s = [1] * spb * 2
        for v in vals:
            s.extend([0] * spb)
            for k in range(8):
                s.extend([(v >> k) & 1] * spb)
            s.extend([1] * spb)
        s.extend([1] * spb * 2)
        return [x << 1 for x in s]

    # 0x55 and 0xAA alternate on every bit, so every run is exactly one
    # cell: a perfect Manchester impostor.
    w = uart_bytes([0x55, 0xAA, 0x55])
    g = drive_meta(["detect 0", "words %d" % len(w),
                    " ".join(map(str, w))])["guesses"]
    b.check(g and g[0]["proto"] == PROTO_MANCHESTER,
            "detect: a UART stream of 0x55/0xAA is reported as Manchester, "
            "because at one cell per run the two waveforms are identical -- "
            "the limit is stated, not tuned away",
            "%s" % g)

    # The lanes it reports must be usable, not decorative.
    w = _det_waves(random.Random(5))[0][2]()
    g = drive_meta(["detect 0", "words %d" % len(w),
                    " ".join(map(str, w))])["guesses"]
    b.check(g and g[0]["clk"] == 0 and g[0]["data"] == 1,
            "detect: and it reports WHICH lane is the clock and which is "
            "the data, not just the protocol name")

    # ---- negative controls -------------------------------------------
    silent = drive_meta(["detect 0", "words 500",
                         " ".join(["0"] * 500)])["guesses"]
    b.check(silent == [], "detect: a dead bus is named nothing at all")

    loud = 0
    for _ in range(60):
        w = [rnd.randrange(8) for _ in range(400)]
        g = drive_meta(["detect 0", "words %d" % len(w),
                        " ".join(map(str, w))])["guesses"]
        if g and g[0]["conf"] >= 75:
            loud += 1
    b.check(loud <= 3, "detect: white noise on three lanes almost never "
                       "earns a confident name",
            "%d/60 confident claims" % loud)

    loud = 0
    for _ in range(40):
        w = []
        for _ in range(300):
            w.extend([rnd.randrange(2) << 1] * rnd.randint(1, 9))
        g = drive_meta(["detect 0", "words %d" % len(w),
                        " ".join(map(str, w))])["guesses"]
        if g and g[0]["conf"] >= 75:
            loud += 1
    b.check(loud == 0,
            "detect: and a lane with random pulse widths earns none -- the "
            "dominant-cell gate, without which this was confidently calling "
            "noise NEC 40 times out of 40",
            "%d/40 confident claims" % loud)


def census_cases(b):
    """R660 (B-8, B25, B26): the census, and the timeout it counts.

    The board reported frames and a dropped-sample total and nothing
    else, so a quiet bus and a misconfigured slot that had been
    discarding every byte produced the same reading: zero frames.
    """
    def spi_bits(bits, q=3):
        s = []
        for bit in bits:
            s.extend([(0, bit)] * q)
            s.extend([(1, bit)] * q)
        return [c | (d << 1) for c, d in s]

    def go(w, idle_q16):
        d = ["proto spi", "opt clk_lane 0", "opt data_lane 1", "opt bits 8",
             "stats"]
        if idle_q16:
            d.append("idle %d" % idle_q16)
        d += ["words %d" % len(w), " ".join(map(str, w))]
        return drive(d)[0], drive_meta(d)["stats"]

    # A master that stalls after four bits and returns later with a
    # whole byte. This is a cable being knocked, and it is the exact
    # case the timeout exists for.
    w = spi_bits([1, 0, 1, 0]) + [0] * 600 \
        + spi_bits([1, 1, 1, 1, 0, 0, 0, 0]) + [0] * 20

    fr_no, st_no = go(w, 0)
    b.check([f["value"] for f in fr_no] == [0xF5] and st_no["timeouts"] == 0,
            "census: WITHOUT a timeout the stalled master's four stale bits "
            "are welded to the next byte's four and published as 0xF5 -- a "
            "byte that was never on the wire",
            "%s" % [hex(f["value"]) for f in fr_no])

    fr_to, st_to = go(w, 100 * Q16)
    b.check([f["value"] for f in fr_to] == [0x0F] and st_to["timeouts"] == 1,
            "census: WITH it the partial word is abandoned and counted, and "
            "the real byte that followed comes through clean",
            "%s timeouts=%d" % ([hex(f["value"]) for f in fr_to],
                                st_to["timeouts"]))

    # The timeout must not chop a bus that is merely slow.
    slow = spi_bits([1, 1, 1, 1, 0, 0, 0, 0], q=20) + [0] * 20
    fr_s, st_s = go(slow, 100 * Q16)
    b.check([f["value"] for f in fr_s] == [0x0F] and st_s["timeouts"] == 0,
            "census: and a healthy but slow byte is NOT chopped -- an edge "
            "is activity, so the idle clock only runs while the bus is "
            "actually still")

    # Errors are counted apart from frames.
    def ps2_wave(v, q=3, bad_parity=False):
        s = [(1, 1)] * (q * 2)
        bits = [0] + [(v >> k) & 1 for k in range(8)]
        par = 1 - (bin(v).count("1") & 1)
        if bad_parity:
            par ^= 1
        bits += [par, 1]
        for bit in bits:
            s.extend([(1, bit)] * q)
            s.extend([(0, bit)] * q)
        s.extend([(1, 1)] * (q * 2))
        return [c | (d << 1) for c, d in s]

    for broken, want in ((False, 0), (True, 1)):
        w2 = ps2_wave(0x5A, bad_parity=broken)
        d = ["proto ps2", "opt clk_lane 0", "opt data_lane 1", "opt bits 8",
             "stats", "words %d" % len(w2), " ".join(map(str, w2))]
        st = drive_meta(d)["stats"]
        b.check(st["frames"] == 1 and st["errors"] == want,
                "census: a %s PS/2 byte counts as 1 frame and %d error"
                % ("corrupt" if broken else "clean", want),
                "%s" % st)

    # And the reading refuses to exist for a slot nobody armed, so an
    # empty census can never be read as a quiet bus.
    d = ["proto spi", "opt clk_lane 0", "opt data_lane 1", "opt bits 0",
         "stats", "words 8", "0 0 0 0 0 0 0 0"]
    b.check(drive_meta(d)["refused"],
            "census: an unarmed slot refuses to report a census rather than "
            "returning zeros that look like silence")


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
    fleet_cases(b)
    detect_cases(b)
    census_cases(b)
    budget_cases(b)
    vote_cases(b)
    print("offload parity: %d/%d" % (b.passed, b.passed + b.failed))
    return 1 if b.failed else 0


if __name__ == "__main__":
    sys.exit(main())
