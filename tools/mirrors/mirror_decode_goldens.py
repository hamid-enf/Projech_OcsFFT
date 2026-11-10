#!/usr/bin/env python3
# =====================================================================
# R662 (B-3) - DECODE GOLDEN VECTORS.
#
# enf_goldens.h has pinned CTL and STREAM frames since R48. It has
# never pinned a single DECODE answer, and B-3 said so: the offload
# decoders were the one part of the wire whose output nobody could see
# move in a diff.
#
# This generator fixes that, and it refuses to write a golden it cannot
# justify THREE independent ways:
#
#   1. the PAYLOAD the stimulus was built from (the only real truth),
#   2. the PC's law, ported in tools/offload_parity/host_law.py,
#   3. the BOARD engine, compiled from the real firmware sources.
#
# If those three do not agree, the generator fails instead of writing -
# so the header can never quietly encode a bug the way a golden taken
# from one implementation would. R657's trap in one sentence: two
# engines agreeing proves nothing unless the payload agrees with them.
#
# Scope, stated: the six protocols that have an independent PC law.
# The other four board engines (Manchester, NEC, 1-Wire, JTAG) have no
# PC twin to cross-check against here; they are covered by R661's
# ten-engine resync bench instead, and are deliberately NOT given a
# single-source golden.
# =====================================================================
import io
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PARITY = os.path.join(ROOT, "tools", "offload_parity")
sys.path.insert(0, PARITY)

import host_law                      # noqa: E402
import run_parity as rp              # noqa: E402
import vectors                       # noqa: E402

OUT = os.path.join(ROOT, "firmware", "enf", "tests", "enf_decode_goldens.h")


# ---------------------------------------------------------------------
# stimulus builders the PC law does not own (so they are independent of
# both engines)
# ---------------------------------------------------------------------
def ps2_wave(vals, q=3):
    """Eleven bits per byte on the CLOCK FALLING edge: start(0),
    D0..D7 LSB first, ODD parity, stop(1)."""
    s = [(1, 1)] * (q * 2)
    for v in vals:
        bits = [0] + [(v >> k) & 1 for k in range(8)]
        bits.append(1 - (bin(v).count("1") & 1))      # odd parity
        bits.append(1)                                # stop
        for bit in bits:
            s.extend([(1, bit)] * q)
            s.extend([(0, bit)] * q)                  # the fall latches
        s.extend([(1, 1)] * q)
    s.extend([(1, 1)] * (q * 2))
    return [c | (d << 1) for c, d in s]


def par_wave(vals, q=3, d0=0, width=8, clk=12):
    """`width` data lanes latched on the strobe's RISING edge. The
    leading zero word is a real strobe and the decoders both report it;
    pretending otherwise would be shaping the vector to flatter."""
    s = []
    for v in [0] + list(vals):
        s.extend([(0, v)] * q)
        s.extend([(1, v)] * q)
    s.extend([(0, 0)] * q)
    return [(c << clk) | ((v & ((1 << width) - 1)) << d0) for c, v in s]


def i2s_wave(words_, q=2, bits=8, philips=True):
    """Philips: WS moves ONE clock before the word's MSB, so the first
    slot after the WS edge carries no data bit."""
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


# ---------------------------------------------------------------------
# the cases: stimulus, the driver options, and the PAYLOAD truth
# ---------------------------------------------------------------------
KIND = dict(start=4, stop=5, addr=3, data=0, mosi=1, miso=2,
            left=6, right=7)


def cases():
    out = []

    # --- UART ---------------------------------------------------------
    spb = 16
    w = vectors.uart_wave([0x5A, 0xC3], spb, lane=3)
    cell = spb << 16
    out.append(dict(
        name="uart", proto="uart",
        opts=["opt data_lane 3", "opt bits 8", "opt cell_q16 %d" % cell],
        words=w,
        want=[(KIND["data"], 0x5A, 0), (KIND["data"], 0xC3, 0)],
        host=lambda ww: [(KIND["data"], f["value"], 0)
                         for f in host_law.uart_host(ww, 3, spb)],
        note="two bytes at 16 samples per bit, LSB first, one stop bit"))

    # --- SPI ----------------------------------------------------------
    w = vectors.spi_wave([0xA5, 0x3C], half=3)
    out.append(dict(
        name="spi", proto="spi",
        opts=["opt clk_lane 0", "opt data_lane 1", "opt cs_lane 2",
              "opt bits 8", "opt msb_first 1"],
        words=w,
        want=[(KIND["mosi"], 0xA5, 0), (KIND["mosi"], 0x3C, 0)],
        host=lambda ww: [(KIND["mosi"], f["value"], 0)
                         for f in host_law.spi_host(ww)],
        note="mode 0, MSB first, CS framing the whole transaction"))

    # --- I2C ----------------------------------------------------------
    w = rp.i2c_wave([("start",), ("byte", 0xA0, True),
                     ("byte", 0x5A, True), ("stop",)], q=4)
    out.append(dict(
        name="i2c", proto="i2c",
        opts=["opt clk_lane 0", "opt data_lane 1", "opt bits 8"],
        words=w,
        want=[(KIND["start"], 0, 0), (KIND["addr"], 0xA0, 0),
              (KIND["data"], 0x5A, 0), (KIND["stop"], 0, 0)],
        host=lambda ww: [((KIND["start"] if it["kind"] == host_law.I2C_START
                           else KIND["stop"] if it["kind"] == host_law.I2C_STOP
                           else KIND["addr"] if it["addr"] else KIND["data"]),
                          it["value"], 0)
                         for it in host_law.i2c_host(ww)],
        note="addr 0x50 write (0xA0 on the wire) + one data byte, ACKed"))

    # --- PS/2 ---------------------------------------------------------
    w = ps2_wave([0x1C, 0xA5])
    out.append(dict(
        name="ps2", proto="ps2",
        opts=["opt clk_lane 0", "opt data_lane 1", "opt bits 8"],
        words=w,
        want=[(KIND["data"], 0x1C, 0), (KIND["data"], 0xA5, 0)],
        host=lambda ww: [(KIND["data"], f["value"], 0)
                         for f in host_law.ps2_host(ww)],
        note="two scan codes, odd parity correct, stop bit present"))

    # --- Parallel -----------------------------------------------------
    w = par_wave([0x5A, 0xC3])
    out.append(dict(
        name="parallel", proto="parallel",
        opts=["opt bits 8", "opt clk_lane 12", "opt data_lane 0",
              "opt base_lane 0", "opt lanes 8", "opt rising 1"],
        words=w,
        want=[(KIND["data"], 0x00, 0), (KIND["data"], 0x5A, 0),
              (KIND["data"], 0xC3, 0)],
        host=lambda ww: [(KIND["data"], f["value"], 0)
                         for f in host_law.parallel_host(ww, d0=0, width=8,
                                                         clk=12, rising=True)],
        note="eight lanes on rising strobes; the leading zero word is a\n * real strobe and is reported, not hidden"))

    # --- I2S ----------------------------------------------------------
    # the FIRST word of a capture has no WS edge in front of it, so both
    # engines correctly decline it - the stimulus therefore opens with a
    # throwaway word rather than the golden pretending otherwise
    w = i2s_wave([0x00, 0x5A, 0xC3])
    out.append(dict(
        name="i2s", proto="i2s",
        opts=["opt clk_lane 0", "opt ws_lane 1", "opt data_lane 2",
              "opt bits 8", "opt i2s_philips 1"],
        words=w,
        want=[(KIND["right"], 0x5A, 0), (KIND["left"], 0xC3, 0)],
        host=lambda ww: [((KIND["right"] if f["chan"] else KIND["left"]),
                          f["value"], 0)
                         for f in host_law.i2s_host(ww, bits=8,
                                                    philips=True)],
        note="Philips: WS moves one clock early, MSB first. The first\n * word has no WS edge before it and is correctly NOT reported"))

    return out


def rle(words):
    out = []
    i = 0
    while i < len(words):
        j = i
        while j < len(words) and words[j] == words[i]:
            j += 1
        out.append((words[i], j - i))
        i = j
    return out


def main():
    problems = []
    built = []
    if not rp.build():
        print("mirror_decode_goldens: BUILD FAILED")
        return 1
    for c in cases():
        lines = ["proto " + c["proto"]] + c["opts"]
        lines += ["words %d" % len(c["words"]),
                  " ".join(map(str, c["words"]))]
        frames, _f, _v = rp.drive(lines)
        board = [(f["kind"], f["value"], f["flags"]) for f in frames]
        host = c["host"](c["words"])
        if board != c["want"]:
            problems.append("%s: the BOARD disagrees with the payload: %s vs %s"
                            % (c["name"], board, c["want"]))
        if host != c["want"]:
            problems.append("%s: the PC LAW disagrees with the payload: %s vs %s"
                            % (c["name"], host, c["want"]))
        built.append((c, board))

    if problems:
        print("mirror_decode_goldens: REFUSING to write a golden")
        for p in problems:
            print("  " + p)
        return 1

    t = []
    t.append("/* enf_decode_goldens.h - GENERATED by")
    t.append(" * tools/mirrors/mirror_decode_goldens.py. Do not edit by hand.")
    t.append(" *")
    t.append(" * R662 (B-3): the decode answers, pinned. Every vector below")
    t.append(" * agreed THREE ways before it was written - the payload the")
    t.append(" * stimulus was built from, the PC's law, and the board engine")
    t.append(" * compiled from the real firmware sources. The generator")
    t.append(" * REFUSES to emit a vector when those three disagree, so this")
    t.append(" * file cannot encode a bug the way a golden captured from one")
    t.append(" * implementation would.")
    t.append(" *")
    t.append(" * Each vector is run-length encoded: pairs of (word, run).")
    t.append(" * Each expectation is a triple: (kind, value, flags). */")
    t.append("#ifndef ENF_DECODE_GOLDENS_H")
    t.append("#define ENF_DECODE_GOLDENS_H")
    t.append("")
    names = []
    for c, board in built:
        pairs = rle(c["words"])
        t.append("/* %s: %s */" % (c["name"], c["note"]))
        t.append("static const unsigned short g_dec_%s_rle[%d] = {"
                 % (c["name"], len(pairs) * 2))
        row = []
        for wd, run in pairs:
            row.append("%d,%d" % (wd, run))
        for k in range(0, len(row), 8):
            t.append("    " + ", ".join(row[k:k + 8]) + ",")
        t.append("};")
        t.append("static const unsigned short g_dec_%s_exp[%d] = {"
                 % (c["name"], len(board) * 3))
        for kind, val, fl in board:
            t.append("    %d, %d, %d," % (kind, val, fl))
        t.append("};")
        t.append("")
        names.append((c["name"], len(pairs), len(board)))
    t.append("#define ENF_DECODE_GOLDEN_COUNT %d" % len(names))
    t.append("")
    t.append("#endif /* ENF_DECODE_GOLDENS_H */")
    io.open(OUT, "w", encoding="utf-8").write("\n".join(t) + "\n")
    print("mirror_decode_goldens: %d vectors, all three sources agree"
          % len(names))
    for n, p, f in names:
        print("    %-9s %3d runs, %d frames" % (n, p, f))
    return 0


if __name__ == "__main__":
    sys.exit(main())
