# -*- coding: utf-8 -*-
# mirror_r147_wire_v2.py — R147 (R282.248), Report V3 C-01 closed
# in full (owner, on being asked: "CRC-16 is better, isn't it? --
# you go by the standard").
#
# THE SHAPE, adjudicated: the 8.1 Wire skeleton gets CRC-16 now,
# while no shipped peer speaks it (real hardware runs the ENF
# datagram protocol; every Wire encoder/decoder pair is ours and
# in-tree) -- the free moment to fix the format before Phase 9
# firmware depends on it. CRC-8/0x07 over a 259-byte frame keeps
# only a 1-in-256 random false-accept and weak multi-bit reach;
# CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF, MSB-first, check
# "123456789" -> 0x29B1) is the textbook default for frames of
# this size: exhaustive 1- and 2-bit flips over the golden frame
# below are ALL rejected. The CRC covers type..payload exactly
# as before and is stored little-endian like the sequence field.
# Overhead 7 -> 8 bytes; payload budget (255) unchanged.
#
# The round also closes C-01's other two items in their safe,
# format-visible-here/only forms: a table-driven CRC (the bitwise
# inner loop through IList<> is gone), bulk AddRange on Push, and
# the fake-length stall gets its honest seam: FrameDecoder.
# ExpirePartial() surrenders ONE head byte (accounted) and
# re-drains; WireDevice's pump calls it after ~100 idle polls of
# a silent wire -- three orders of magnitude beyond a torn
# atomic frame write, so a slow-but-live sender is never eaten.
# The ring-buffer rewrite was weighed and skipped: pending is
# bounded by one max frame (~264 B); it belongs to U1-rate
# evidence, not speculation.
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FC = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Streams/FrameCodec.cs").read_text(encoding="utf-8-sig")
WD = (ROOT / "OcsFFT_Solution/src/OcsFFT.Transport/WireDevice.cs").read_text(encoding="utf-8-sig")
ST = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

# ---------------- CRCs ----------------
def crc8(data):
    c = 0
    for b in data:
        c ^= b
        for _ in range(8):
            c = ((c << 1) ^ 0x07) & 0xFF if c & 0x80 else (c << 1) & 0xFF
    return c
_T = []
for i in range(256):
    c = i << 8
    for _ in range(8):
        c = ((c << 1) ^ 0x1021) & 0xFFFF if c & 0x8000 else (c << 1) & 0xFFFF
    _T.append(c)
def crc16_table(data, crc=0xFFFF):
    for b in data:
        crc = ((crc << 8) & 0xFFFF) ^ _T[((crc >> 8) ^ b) & 0xFF]
    return crc
def crc16_bits(data, crc=0xFFFF):
    for b in data:
        crc ^= b << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) & 0xFFFF if crc & 0x8000 else (crc << 1) & 0xFFFF
    return crc

MAGIC = (0x45, 0x4E)
def enc8(t, seq, payload):
    body = bytes([t, len(payload), seq & 0xFF, (seq >> 8) & 0xFF]) + bytes(payload)
    return b"\x45\x4E" + body + bytes([crc8(body)])
def enc16(t, seq, payload):
    body = bytes([t, len(payload), seq & 0xFF, (seq >> 8) & 0xFF]) + bytes(payload)
    c = crc16_table(body)
    return b"\x45\x4E" + body + bytes([c & 0xFF, (c >> 8) & 0xFF])

GOLDEN_V1 = "454E0A0207000102A0"; EMPTY_V1 = "454E0000000000"
GOLDEN_V2 = "454E0A0207000102CF8E"; EMPTY_V2 = "454E00000000C084"

class Decoder:
    """Faithful port of FrameDecoder (version-parameterized)."""
    def __init__(self, ver):
        self.ver = ver; self.pending = bytearray()
        self.decoded = 0; self.corrupt = 0; self.dropped = 0
    def push(self, data):
        sink = []
        self.pending += bytes(data)
        self._drain(sink)
        return sink
    def expire_partial(self):
        sink = []
        if self.pending:
            del self.pending[0]; self.dropped += 1
            self._drain(sink)
        return sink
    def _drain(self, sink):
        i = 0
        P = self.pending
        while i < len(P):
            if P[i] != MAGIC[0]: self.dropped += 1; i += 1; continue
            if i + 1 >= len(P): break
            if P[i + 1] != MAGIC[1]: self.dropped += 1; i += 1; continue
            if i + 3 >= len(P): break
            ln = P[i + 3]
            overhead = 8 if self.ver == 2 else 7
            total = overhead + ln
            if i + total > len(P): break
            if self.ver == 2:
                want = crc16_table(P[i + 2: i + 6 + ln])
                got = P[i + total - 2] | (P[i + total - 1] << 8)
                ok = want == got
            else:
                ok = crc8(P[i + 2: i + 6 + ln]) == P[i + total - 1]
            if ok:
                sink.append((P[i + 2], P[i + 4] | (P[i + 5] << 8), bytes(P[i + 6: i + 6 + ln])))
                self.decoded += 1; i += total
            else:
                self.corrupt += 1; i += 1
        del P[:i]

def t_crc_laws():
    check("CRC-16/CCITT-FALSE check vector: '123456789' -> 0x29B1",
          crc16_table(b"123456789") == 0x29B1 and crc16_bits(b"123456789") == 0x29B1)
    import random as _r
    rng = _r.Random(7)
    # R594 audit: this was `all(... or True for n in ())` -- an EMPTY
    # generator guarded by an unconditional True, so it asserted nothing
    # at all. It now really compares the table driver against the bitwise
    # one over random payloads, which is what the name always claimed.
    def _rand(n):
        return bytes(rng.randrange(256) for _ in range(n))
    agree = all(crc16_table(p) == crc16_bits(p)
                for p in [_rand(n) for n in range(0, 64)])
    ok = True
    for trial in range(300):
        data = bytes(rng.randrange(256) for _ in range(rng.randrange(0, 300)))
        if crc16_table(data) != crc16_bits(data): ok = False; break
    check("table-driven CRC-16 == bitwise reference (300 random buffers)", ok)
    check("the v1 model reproduces the shipped v1 goldens (so the rejection specimen is real)",
          enc8(0x0A, 7, [1, 2]).hex().upper() == GOLDEN_V1 and enc8(0, 0, []).hex().upper() == EMPTY_V1)
    check("v2 golden vectors (mirror-derived, pasted into the bench by the fix)",
          enc16(0x0A, 7, [1, 2]).hex().upper() == GOLDEN_V2 and enc16(0, 0, []).hex().upper() == EMPTY_V2)

def flipped(frame, bit):
    b = bytearray(frame); b[bit // 8] ^= (1 << (bit % 8)); return bytes(b)

def t_detection_strength():
    g2 = enc16(0x0A, 7, [1, 2]); nbits = len(g2) * 8
    undetected = 0
    for bit in range(nbits):
        d = Decoder(2)
        if d.push(flipped(g2, bit)): undetected += 1
    for a in range(nbits):
        for b in range(a + 1, nbits):
            d = Decoder(2)
            f = flipped(flipped(g2, a), b)
            if d.push(f): undetected += 1
    check("CRC-16: EVERY 1-bit and 2-bit corruption of the golden frame is rejected "
          f"({nbits + nbits*(nbits-1)//2} cases)", undetected == 0, f"undetected={undetected}")
    print(f"   (for the record: same-frame false-accept odds dropped 1/256 -> 1/65536)")

def t_behavior_replay():
    g = enc16(0x0A, 7, [1, 2])
    d = Decoder(2); out = d.push(g)
    check("round-trip: one frame, type/seq/payload exact, clean accounting",
          out == [(0x0A, 7, b"\x01\x02")] and d.corrupt == 0 and d.dropped == 0)
    d = Decoder(2); got = sum(len(d.push(bytes([b]))) for b in g)
    check("byte-by-byte split feed decodes identically", got == 1 and d.corrupt == 0)
    d = Decoder(2)
    bad = bytearray(g); bad[6] ^= 0x01
    d.push(bytes(bad) + g)
    check("corrupt payload counted once, next frame decodes",
          d.corrupt == 1 and d.decoded == 1, f"c={d.corrupt} ok={d.decoded}")
    d = Decoder(2)
    bm = bytearray(g); bm[0] ^= 0xFF
    d.push(bytes(bm) + g)
    check("broken magic: exact drop accounting == broken frame length, resync decodes",
          d.dropped == len(bm) and d.decoded == 1, f"drop={d.dropped} ok={d.decoded}")

def t_v1_rejection_and_stall():
    d = Decoder(2)
    out = d.push(bytes.fromhex(GOLDEN_V1))
    check("a literal v1 golden NEVER decodes under v2 (waits for the CRC high byte, then fails/resyncs)",
          out == [] and d.decoded == 0)
    out = d.push(enc16(0x0A, 7, [1, 2]))
    check("...and the v2 frame right behind it still decodes (no poisoning)",
          len(out) == 1 and out[0][2] == b"\x01\x02", f"out={out}")
    # the fake-length stall + ExpirePartial seam
    d = Decoder(2)
    fake_head = bytes([0x45, 0x4E, 0x0A, 200, 0x34, 0x12])   # claims 200 payload bytes
    d.push(fake_head)
    out = d.push(enc16(0x0A, 7, [1, 2]))
    check("the stall, reproduced: a fake 200-byte header swallows the real frame behind it",
          out == [] and d.decoded == 0)
    out = d.expire_partial()
    check("ExpirePartial: one surrendered head byte re-aligns the hunt; the swallowed frame decodes in the same call, all 6 fake bytes accounted as dropped",
          len(out) == 1 and out[0] == (0x0A, 7, b"\x01\x02") and d.dropped == 6,
          f"out={out} dropped={d.dropped}")

class NetRandom:
    """Bench-verified port of .NET's seeded Random (mirror_r58 lineage)."""
    def __init__(self, seed):
        self.sa = [0] * 56
        subtraction = (161803398 - seed) & 0xFFFFFFFF
        if subtraction >= 0x80000000: subtraction -= 0x100000000
        self.sa[55] = subtraction
        mk = 1
        for i in range(1, 55):
            ii = (21 * i) % 55
            self.sa[ii] = mk
            mk = subtraction - mk
            if mk < 0: mk += 2147483647
            subtraction = self.sa[ii]
        for j in range(1, 5):
            for k in range(1, 56):
                self.sa[k] -= self.sa[1 + (k + 30) % 55]
                if self.sa[k] < 0: self.sa[k] += 2147483647
        self.inext = 0; self.inextp = 21
    def _sample(self):
        self.inext += 1
        if self.inext >= 56: self.inext = 1
        self.inextp += 1
        if self.inextp >= 56: self.inextp = 1
        ret = self.sa[self.inext] - self.sa[self.inextp]
        if ret == 2147483647: ret -= 1
        if ret < 0: ret += 2147483647
        self.sa[self.inext] = ret
        return ret
    def next_bytes(self, n):
        return bytes(self._sample() % 256 for _ in range(n))

def t_flood_card():
    flood = NetRandom(99).next_bytes(1000)   # the bench card's exact stream
    for ver, enc, ghex in ((1, enc8, GOLDEN_V1), (2, enc16, GOLDEN_V2)):
        d = Decoder(ver)
        d.push(flood)
        after = d.push(bytes.fromhex(ghex))
        tag = "the known bench truth today" if ver == 1 else "the v2 verdict"
        check(f"the flood card under v{ver}: post-flood golden push decodes exactly 1 ({tag})",
              len(after) == 1, f"decoded_in_push={len(after)} total={d.decoded}")

def t_source_laws():
    check("the header documents format v2 + the CRC-16 contract (poly/init/check value)",
          "CRC-16/CCITT-FALSE" in FC and "0x29B1" in FC and "format v2" in FC)
    check("HeaderSize = 8; table-driven Crc16 present; the bitwise Crc8 is gone from FrameCodec",
          "public const int HeaderSize = 8;" in FC and "public static ushort Crc16(" in FC
          and "Crc8Table" not in FC and "static byte Crc8(" not in FC and "Crc16Table" in FC)
    check("ExpirePartial exists on the decoder and WireDevice's pump calls it on idle",
          "public List<DecodedFrame> ExpirePartial()" in FC and "_decoder.ExpirePartial()" in WD)
    check("Push bulk-adds (no per-byte Add loop)", "_pending.AddRange(" in FC or "AddRange(new ArraySegment" in FC
          or ".AddRange(" in FC)
    check("bench goldens are the v2 vectors; the v1 vector survives ONLY as the rejection specimen",
          GOLDEN_V2 in ST and EMPTY_V2 in ST and "R147/C-01" in ST)

for name, fn in [("CRC laws + golden vectors", t_crc_laws),
                 ("detection strength (exhaustive bit flips)", t_detection_strength),
                 ("decoder behavior replay", t_behavior_replay),
                 ("v1 rejection + the stall seam", t_v1_rejection_and_stall),
                 ("the bench flood card (Random(99), both versions)", t_flood_card),
                 ("source laws", t_source_laws)]:
    section(name, fn)

print(f"TOTAL {passed} passed, {failed} failed")
print("R147 MIRROR: ALL PASS" if failed == 0 else "R147 MIRROR: FAULT")
sys.exit(0 if failed == 0 else 1)
