#!/usr/bin/env python3
# =====================================================================
# mirror_r160_logic_engine.py — R160: the logic engine's LAWS in Python
# ---------------------------------------------------------------------------
# The C engine (firmware/enf/enf_logic.c), the host parser
# (Core/Signals/LogicBlock.cs) and this mirror implement ONE set of laws:
#
#   rate   : 1000 .. 10_000_000 Hz         (else refused, NOT clamped)
#   depth  : 16 .. 262144 samples
#   pre    : pre < depth
#   trigger: (value & ~mask) == 0
#   block  : seq u16 | flags u8 | first u32 | samples u32 | rate u32 | pairs u16
#            then pairs x (offset u16, word u16)         -- all little-endian
#   compact: the FIRST sample, then every CHANGE (offset = index in the block)
#   expand : sample i keeps the level of the last pair with offset <= i
#   trigger: first block index i where (word & mask) == (value & mask)
#            start = i > pre ? i - pre : 0
#
# Runs with no board and no numpy:  python3 tools/mirrors/mirror_r160_logic_engine.py
# =====================================================================
import struct
import sys

BLOCK_HEADER = 17
MAX_PAIRS = 240          # 17 + 240*4 = 977 < the 1024-byte payload
MIN_RATE = 1000
MAX_RATE = 10000000
MIN_DEPTH = 16
MAX_DEPTH = 262144
FLAG_RLE = 0x01
ST_UNSUPPORTED = 0x07

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
        print("  ok   %s" % name)
    else:
        _fail += 1
        print("  FAIL %s (got %r, want %r)" % (name, got, want))


def accept_rate(rate):
    return isinstance(rate, int) and MIN_RATE <= rate <= MAX_RATE


def accept_depth(depth):
    return isinstance(depth, int) and MIN_DEPTH <= depth <= MAX_DEPTH


def accept_pre(pre, depth):
    return 0 <= pre < depth


def accept_trigger(mask, value):
    return (value & ~mask) == 0


def compact(words):
    """The firmware's ENF_LogicCompact: the first sample, then every change."""
    if not words:
        return []
    pairs = [(0, words[0])]
    for i in range(1, len(words)):
        if words[i] != words[i - 1]:
            pairs.append((i, words[i]))
    return pairs


def expand(pairs, samples):
    if samples <= 0:
        return []
    out = [0] * samples
    lvl = pairs[0][1] if pairs else 0
    at = 0
    for p, (offset, word) in enumerate(pairs):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else samples
        until = min(until, samples)
        lvl = word
        for i in range(at, until):
            out[i] = lvl
        at = until
        if at >= samples:
            break
    for i in range(at, samples):
        out[i] = lvl
    return out


def build_block(seq, flags, first, samples, rate, pairs):
    body = struct.pack("<HBIIIH", seq & 0xFFFF, flags & 0xFF, first & 0xFFFFFFFF,
                       samples & 0xFFFFFFFF, rate & 0xFFFFFFFF, len(pairs))
    for offset, word in pairs:
        body += struct.pack("<HH", offset & 0xFFFF, word & 0xFFFF)
    return body


def parse_block(buf):
    if len(buf) < BLOCK_HEADER:
        raise ValueError("short header")
    seq, flags, first, samples, rate, n = struct.unpack("<HBIIIH", buf[:BLOCK_HEADER])
    if n > MAX_PAIRS:
        raise ValueError("too many pairs")
    if rate == 0:
        raise ValueError("zero rate")
    need = BLOCK_HEADER + 4 * n
    if len(buf) < need:
        raise ValueError("cut block")
    pairs = [struct.unpack("<HH", buf[BLOCK_HEADER + 4 * i: BLOCK_HEADER + 4 * i + 4])
             for i in range(n)]
    return dict(seq=seq, flags=flags, first=first, samples=samples, rate=rate,
                pairs=pairs)


def find_trigger(words, mask, value, pre):
    """Software trigger over a captured block: the honest fallback when the
    port has no comparator. Returns None when nothing matches."""
    for i, w in enumerate(words):
        if (w & mask) == (value & mask):
            return (i - pre) if i > pre else 0
    return None


def build_config(rate, depth, mask, value, pre):
    return (bytes([0x50, 4]) + struct.pack("<I", rate)
            + bytes([0x51, 4]) + struct.pack("<I", depth)
            + bytes([0x52, 4]) + struct.pack("<HH", mask, value)
            + bytes([0x53, 2]) + struct.pack("<H", pre))


def build_request(frm, pairs):
    pairs = max(1, min(MAX_PAIRS, pairs))
    return struct.pack("<IH", frm, pairs)


def main():
    print("R160 logic engine mirror")

    # 1) the accepted ranges, and the open ends
    check("rate 1000 accepted", accept_rate(MIN_RATE), True)
    check("rate 10 MHz accepted", accept_rate(MAX_RATE), True)
    check("rate 999 refused", accept_rate(999), False)
    check("rate 10_000_001 refused", accept_rate(10_000_001), False)
    check("depth 16 accepted", accept_depth(16), True)
    check("depth 262144 accepted", accept_depth(MAX_DEPTH), True)
    check("depth 15 refused", accept_depth(15), False)
    check("depth 262145 refused", accept_depth(262145), False)

    # 2) pre and trigger laws
    check("pre 0 < depth 16", accept_pre(0, 16), True)
    check("pre 16 of depth 16 refused", accept_pre(16, 16), False)
    check("trigger inside the mask ok", accept_trigger(0x03, 0x01), True)
    check("trigger outside the mask refused", accept_trigger(0x01, 0x02), False)

    # 3) compaction: the first sample then every change
    words = [0, 0, 0, 1, 1, 0, 1, 1, 1, 1]
    pairs = compact(words)
    check("pairs start at offset 0", pairs[0], (0, 0))
    check("pair count (first + 3 changes)", len(pairs), 4)
    check("offsets", [p[0] for p in pairs], [0, 3, 5, 6])
    check("levels", [p[1] for p in pairs], [0, 1, 0, 1])
    check("a flat run is ONE pair", compact([1, 1, 1, 1]), [(0, 1)])
    check("round trip", expand(pairs, len(words)), words)

    # 4) a deep record: u16 pairs are OFFSETS, so 5M samples still fit the
    #    law -- the absolute start lives in `first`
    deep = [0] * 1000 + [1] * 1000
    dpairs = compact(deep)
    check("deep: two pairs", len(dpairs), 2)
    check("deep: change at 1000", dpairs[1], (1000, 1))
    check("deep: expand matches", expand(dpairs, len(deep)), deep)
    blk = build_block(7, FLAG_RLE, 5_000_000, len(deep), 1_000_000, dpairs)
    parsed = parse_block(blk)
    check("block length = 17 + 2*4", len(blk), 25)
    check("seq survives", parsed["seq"], 7)
    check("flags survive", parsed["flags"], FLAG_RLE)
    check("first is absolute", parsed["first"], 5_000_000)
    check("rate survives", parsed["rate"], 1_000_000)
    check("pairs survive", parsed["pairs"], dpairs)

    # 5) the ceiling: 240 pairs = 977 bytes (the 1024 payload has room)
    big = []
    for i in range(MAX_PAIRS):
        big.append((i, i & 1))
    bigblock = build_block(0, FLAG_RLE, 0, MAX_PAIRS, 1000, big)
    check("max block bytes", len(bigblock), BLOCK_HEADER + 4 * MAX_PAIRS)
    check("max block fits 1024", len(bigblock) <= 1024, True)
    lying = struct.pack("<HBIIIH", 0, 1, 0, 1, 1000, 241) + struct.pack("<HH", 0, 0) * 241
    check("241 pairs refused", _parse_raises(lying), True)

    # 6) refusals the firmware answers by name
    check("cut block refused", _parse_raises(blk[:-4]), True)
    check("zero rate refused", _parse_raises(build_block(0, 1, 0, 4, 0, [(0, 0)])), True)
    check("short header refused", _parse_raises(b"abc"), True)
    check("UNSUPPORTED is its own status", ST_UNSUPPORTED, 0x07)

    # 7) software trigger: start = i > pre ? i - pre : 0
    stream = [0, 0, 0, 0, 3, 0, 3]
    check("trigger first match", find_trigger(stream, 0x03, 0x03, 2), 2)
    check("trigger clamps at zero", find_trigger([3, 0, 0], 0x03, 0x03, 5), 0)
    check("trigger at index 0", find_trigger([3, 0], 0x03, 0x03, 0), 0)
    check("no match is None", find_trigger([0, 0, 0], 0x03, 0x03, 1), None)
    check("masked compare", find_trigger([1, 3], 0x01, 0x01, 0), 0)

    # 8) the wire: config TLVs and the block request
    cfg = build_config(1_000_000, 4096, 0x03, 0x01, 64)
    check("config tags in order", [cfg[0], cfg[6], cfg[12], cfg[18]], [0x50, 0x51, 0x52, 0x53])
    check("config length", len(cfg), 22)
    check("config rate", struct.unpack("<I", cfg[2:6])[0], 1_000_000)
    check("config depth", struct.unpack("<I", cfg[8:12])[0], 4096)
    check("config pre", struct.unpack("<H", cfg[20:22])[0], 64)
    req = build_request(1234, 999)
    check("request clamps pairs", struct.unpack("<H", req[4:6])[0], MAX_PAIRS)
    check("request keeps from", struct.unpack("<I", req[:4])[0], 1234)
    check("request length", len(req), 6)

    print("\n%d passed, %d failed" % (_pass, _fail))
    return 0 if _fail == 0 else 1


def _parse_raises(buf):
    try:
        parse_block(buf)
        return False
    except ValueError:
        return True


if __name__ == "__main__":
    sys.exit(main())
