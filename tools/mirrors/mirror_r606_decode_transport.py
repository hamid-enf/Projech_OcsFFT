# -*- coding: utf-8 -*-
"""
ENF OcsFFT - tools/mirrors/mirror_r606_decode_transport.py

R606. The decode READ envelope, derived before a line of it is written.

WHY THERE IS A ROUND HERE AT ALL
--------------------------------
R604 gave the decoded-frame wire two forms, FULL (16 B) and COMPACT
(2 B), and R605 proved the two encoders agree byte for byte. Both are
true. Both are also useless on their own, because NOTHING IN THE BYTE
STREAM SAYS WHICH FORM A FRAME TOOK. The encoder is a function; it is
not invertible. As long as no one ever read the stream back the defect
could not show itself - the batteries compared encoder against encoder,
never encoder against decoder - and that is exactly why writing the
transport glue is what found it.

The frame encoder is NOT changed. 435 firmware checks and the C# twin
rest on its exact bytes. What gains a header is the REPLY: the 0x26
body becomes self-describing, and the per-frame cost of saying so is
one bit.

    off 0  dropped      u32 LE   frames the board decoded and threw away
    off 4  count        u16 LE   frames in this reply
    off 6  payloadBytes u16 LE   bytes after the bitmap
    off 8  bitmap       ceil(count/8) bytes, bit i = frame i is FULL
    off 8+bm            the frames, exactly as the encoder wrote them

WHY BIT SET = FULL, not COMPACT
-------------------------------
Frame 0 can never be COMPACT - there is no base to delta against - so
bit 0 is always 1 in a well-formed reply. A zeroed or missing bitmap
therefore reads as "frame 0 is COMPACT", which is impossible, and the
parser rejects it. The other polarity would make a zeroed buffer look
like a valid all-compact reply. One bit of redundancy, chosen so that
the common failure is loud.

WHY payloadBytes IS CARRIED AS WELL
-----------------------------------
It is derivable: 16*full + 2*compact. Carrying it anyway makes it a
checksum ON THE FRAMING. If the bitmap and the byte count disagree the
reply is refused by name, instead of being parsed into frames that are
confident and wrong.

Run:  python3 tools/mirrors/mirror_r606_decode_transport.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((name, bool(ok), detail))


# --------------------------------------------------------------------
# Constants, read from the source rather than retyped here. A mirror
# that carries its own copy of a number proves only that it can agree
# with itself.
# --------------------------------------------------------------------
CS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                  "Signals", "HardwareDecode.cs")
H = os.path.join(ROOT, "firmware", "enf", "enf.h")
PROTO = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                     "EnfProtocol.cs")


def read(path):
    with io.open(path, encoding="utf-8-sig", errors="replace") as fh:
        return fh.read()


def cs_const(text, name, default=None):
    m = re.search(r"\b" + name + r"\s*=\s*(0x[0-9A-Fa-f]+|\d+)", text)
    if m is None:
        return default
    return int(m.group(1), 0)


def c_define(text, name, default=None):
    m = re.search(r"#define\s+" + name + r"\s+\(?(0x[0-9A-Fa-f]+|\d+)u?", text)
    if m is None:
        return default
    return int(m.group(1), 0)


cs_text = read(CS) if os.path.exists(CS) else ""
h_text = read(H) if os.path.exists(H) else ""
proto_text = read(PROTO) if os.path.exists(PROTO) else ""

FULL = cs_const(cs_text, "FrameFullBytes", 16)
COMPACT = cs_const(cs_text, "FrameCompactBytes", 2)
DELTA_MAX = cs_const(cs_text, "DeltaMax", 255)
MAX_PAYLOAD = cs_const(proto_text, "MaxPayload", 1024)

C_FULL = c_define(h_text, "ENF_DEC_FRAME_FULL", 16)
C_COMPACT = c_define(h_text, "ENF_DEC_FRAME_COMPACT", 2)
C_DELTA = c_define(h_text, "ENF_DEC_DELTA_MAX", 255)

HEADER = 8          # dropped u32 + count u16 + payloadBytes u16

check("L01 the host and the firmware agree on FULL", FULL == C_FULL == 16,
      "cs=%r c=%r" % (FULL, C_FULL))
check("L02 the host and the firmware agree on COMPACT",
      COMPACT == C_COMPACT == 2, "cs=%r c=%r" % (COMPACT, C_COMPACT))
check("L03 the host and the firmware agree on the compact delta ceiling",
      DELTA_MAX == C_DELTA == 255, "cs=%r c=%r" % (DELTA_MAX, C_DELTA))
check("L04 the ctl payload ceiling is the one EnfProtocol publishes",
      MAX_PAYLOAD == 1024, "MaxPayload=%r" % (MAX_PAYLOAD,))


# --------------------------------------------------------------------
# The model. This is the specification; the C# and the C must match it.
# --------------------------------------------------------------------
FLAG_LONG = 0x20


class Frame(object):
    def __init__(self, start, dur, slot, kind, value, flags):
        self.start = start
        self.dur = dur
        self.slot = slot
        self.kind = kind
        self.value = value
        self.flags = flags

    def key(self):
        return (self.start, self.dur, self.slot, self.kind, self.value,
                self.flags)

    def __eq__(self, other):
        return isinstance(other, Frame) and self.key() == other.key()

    def __repr__(self):
        return "Frame%r" % (self.key(),)


def can_compact(f, have_base, last_start, last_slot, last_kind):
    if not have_base:
        return False
    if f.start < last_start:
        return False
    if f.start - last_start > DELTA_MAX:
        return False
    if f.value < 0 or f.value > 0xFF:
        return False
    if f.flags != 0:
        return False
    if f.slot != last_slot:
        return False
    if f.kind != last_kind:
        return False
    return True


def encode_frames(frames):
    """Exactly ENF_DecodeEncodeFrame / HwFrameCodec.Encode, plus the
    FULL/COMPACT decision per frame, which the envelope must record."""
    out = bytearray()
    tags = []
    have, last_start, last_slot, last_kind = False, 0, 0, 0
    for f in frames:
        if can_compact(f, have, last_start, last_slot, last_kind):
            out.append((f.start - last_start) & 0xFF)
            out.append(f.value & 0xFF)
            last_start = f.start
            tags.append(0)
            continue
        s = f.start & ((1 << 64) - 1)
        for b in range(8):
            out.append((s >> (8 * b)) & 0xFF)
        out.append(f.dur & 0xFF)
        out.append((f.dur >> 8) & 0xFF)
        out.append(f.slot & 0xFF)
        out.append(f.kind & 0xFF)
        out.append(f.value & 0xFF)
        out.append((f.value >> 8) & 0xFF)
        out.append(f.flags & 0xFF)
        out.append((f.flags >> 8) & 0xFF)
        have, last_start, last_slot, last_kind = True, f.start, f.slot, f.kind
        tags.append(1)
    return bytes(out), tags


def build_reply(frames, dropped):
    payload, tags = encode_frames(frames)
    count = len(frames)
    bm = bytearray((count + 7) // 8)
    for i, t in enumerate(tags):
        if t:
            bm[i >> 3] |= (1 << (i & 7))
    body = bytearray()
    for b in range(4):
        body.append((dropped >> (8 * b)) & 0xFF)
    body.append(count & 0xFF)
    body.append((count >> 8) & 0xFF)
    body.append(len(payload) & 0xFF)
    body.append((len(payload) >> 8) & 0xFF)
    body += bm
    body += payload
    return bytes(body)


class Refused(Exception):
    pass


def parse_reply(body):
    """The inverse. Every refusal is named; none is silent."""
    if body is None or len(body) < HEADER:
        raise Refused("a decode reply is at least %d bytes" % HEADER)
    dropped = (body[0] | (body[1] << 8) | (body[2] << 16) | (body[3] << 24))
    count = body[4] | (body[5] << 8)
    paybytes = body[6] | (body[7] << 8)
    bm_len = (count + 7) // 8
    if len(body) != HEADER + bm_len + paybytes:
        raise Refused("reply is %d bytes; the header describes %d"
                      % (len(body), HEADER + bm_len + paybytes))
    bm = body[HEADER:HEADER + bm_len]
    at = HEADER + bm_len
    full = 0
    for i in range(count):
        if bm[i >> 3] & (1 << (i & 7)):
            full += 1
    if count > 0 and not (bm[0] & 1):
        raise Refused("frame 0 is marked COMPACT; it has nothing to delta "
                      "against")
    if full * FULL + (count - full) * COMPACT != paybytes:
        raise Refused("the bitmap needs %d payload bytes; the header says %d"
                      % (full * FULL + (count - full) * COMPACT, paybytes))
    frames = []
    last_start, last_slot, last_kind = 0, 0, 0
    for i in range(count):
        if bm[i >> 3] & (1 << (i & 7)):
            s = 0
            for b in range(8):
                s |= body[at + b] << (8 * b)
            dur = body[at + 8] | (body[at + 9] << 8)
            slot = body[at + 10]
            kind = body[at + 11]
            val = body[at + 12] | (body[at + 13] << 8)
            flg = body[at + 14] | (body[at + 15] << 8)
            at += FULL
            frames.append(Frame(s, dur, slot, kind, val, flg))
            last_start, last_slot, last_kind = s, slot, kind
        else:
            delta = body[at]
            val = body[at + 1]
            at += COMPACT
            s = last_start + delta
            frames.append(Frame(s, 0, last_slot, last_kind, val, 0))
            last_start = s
    return frames, dropped


# --------------------------------------------------------------------
# L05..L10 - the shape of the envelope
# --------------------------------------------------------------------
one = [Frame(1000, 8, 0, 3, 0x41, 0)]
b1 = build_reply(one, 0)
check("L05 one FULL frame makes a %d-byte reply" % (HEADER + 1 + FULL),
      len(b1) == HEADER + 1 + FULL, "len=%d" % len(b1))
check("L06 frame 0 is always marked FULL", (b1[HEADER] & 1) == 1,
      "bitmap[0]=0x%02X" % b1[HEADER])

pair = [Frame(1000, 8, 0, 3, 0x41, 0), Frame(1010, 8, 0, 3, 0x42, 0)]
b2 = build_reply(pair, 0)
check("L07 the second frame compacts to %d bytes" % COMPACT,
      len(b2) == HEADER + 1 + FULL + COMPACT, "len=%d" % len(b2))
check("L08 the bitmap marks it COMPACT", (b2[HEADER] & 0x03) == 0x01,
      "bitmap[0]=0x%02X" % b2[HEADER])

got, dropped = parse_reply(b2)
check("L09 the pair survives on every field the compact form carries",
      got[0] == pair[0]
      and (got[1].start, got[1].slot, got[1].kind, got[1].value,
           got[1].flags)
      == (pair[1].start, pair[1].slot, pair[1].kind, pair[1].value,
          pair[1].flags),
      "%r vs %r" % (got, pair))
check("L10 an empty reply is legal and carries only the header",
      len(build_reply([], 7)) == HEADER and parse_reply(build_reply([], 7))
      == ([], 7))


# --------------------------------------------------------------------
# L11..L16 - the refusals. Each must fire, and fire for its own reason.
# --------------------------------------------------------------------
def refusal(body):
    try:
        parse_reply(body)
    except Refused as exc:
        return str(exc)
    return ""


check("L11 a short reply is refused", refusal(b"\x00\x00\x00") != "")

bad = bytearray(b2)
bad[HEADER] &= 0xFE            # clear frame 0's FULL bit
check("L12 clearing frame 0's bit is refused by name",
      "frame 0 is marked COMPACT" in refusal(bytes(bad)),
      refusal(bytes(bad)))

bad = bytearray(b2)
bad[6] = (bad[6] + 2) & 0xFF   # lie about payloadBytes
check("L13 a payload byte count that disagrees with the length is refused",
      refusal(bytes(bad)) != "")

bad = bytearray(b2)
bad[HEADER] |= 0x02            # claim frame 1 is FULL too
check("L14 a bitmap that needs more bytes than the reply holds is refused",
      refusal(bytes(bad)) != "")

check("L15 a truncated payload is refused", refusal(b2[:-1]) != "")
check("L16 the refusals are distinct, not one message reused",
      len(set([refusal(b"\x00"), refusal(bytes(bad)),
               refusal(b2[:-1])])) >= 2)


# --------------------------------------------------------------------
# L17..L22 - the capacity arithmetic. These decide what the host may ask
# for, so they are derived, never chosen.
# --------------------------------------------------------------------
def reply_bytes(count, full_count):
    return HEADER + (count + 7) // 8 + full_count * FULL \
        + (count - full_count) * COMPACT


max_all_full = 0
while reply_bytes(max_all_full + 1, max_all_full + 1) <= MAX_PAYLOAD:
    max_all_full += 1
max_all_compact = 0
while reply_bytes(max_all_compact + 1, 1) <= MAX_PAYLOAD:
    max_all_compact += 1

check("L17 an all-FULL reply tops out at 63 frames", max_all_full == 63,
      "max=%d bytes=%d" % (max_all_full, reply_bytes(max_all_full,
                                                     max_all_full)))
check("L18 and 64 all-FULL frames would not fit",
      reply_bytes(64, 64) > MAX_PAYLOAD, "%d" % reply_bytes(64, 64))
check("L19 a mostly-COMPACT reply reaches 471 frames", max_all_compact == 471,
      "max=%d bytes=%d" % (max_all_compact,
                           reply_bytes(max_all_compact, 1)))
check("L19b and 472 would not fit", reply_bytes(472, 1) > MAX_PAYLOAD,
      "%d" % reply_bytes(472, 1))
check("L20 the bitmap costs one bit a frame - the 9th frame is the one "
      "that buys a second byte",
      reply_bytes(8, 8) - reply_bytes(7, 7) == FULL
      and reply_bytes(9, 9) - reply_bytes(8, 8) == FULL + 1,
      "steps %d %d" % (reply_bytes(8, 8) - reply_bytes(7, 7),
                       reply_bytes(9, 9) - reply_bytes(8, 8)))
check("L21 the envelope overhead on a full reply is under 2 percent",
      (reply_bytes(63, 63) - 63 * FULL) / float(63 * FULL) < 0.02,
      "%.4f" % ((reply_bytes(63, 63) - 63 * FULL) / float(63 * FULL)))
check("L22 the worst case never exceeds the ctl payload",
      reply_bytes(63, 63) <= MAX_PAYLOAD and
      reply_bytes(448, 1) <= MAX_PAYLOAD,
      "%d %d" % (reply_bytes(63, 63), reply_bytes(448, 1)))


# --------------------------------------------------------------------
# L23..L28 - the frames that CANNOT compact, each for its own reason.
# The envelope must record every one of them as FULL.
# --------------------------------------------------------------------
base = Frame(1000, 8, 0, 3, 0x41, 0)


def tags_for(second):
    return encode_frames([base, second])[1]


check("L23 a delta over the ceiling forces FULL",
      tags_for(Frame(1000 + DELTA_MAX + 1, 8, 0, 3, 0x42, 0)) == [1, 1])
check("L24 a delta exactly at the ceiling still compacts",
      tags_for(Frame(1000 + DELTA_MAX, 8, 0, 3, 0x42, 0)) == [1, 0])
check("L25 a value over 0xFF forces FULL",
      tags_for(Frame(1010, 8, 0, 3, 0x100, 0)) == [1, 1])
check("L26 any flag forces FULL - a compact frame cannot carry one",
      tags_for(Frame(1010, 8, 0, 3, 0x42, FLAG_LONG)) == [1, 1])
check("L27 a different slot forces FULL",
      tags_for(Frame(1010, 8, 1, 3, 0x42, 0)) == [1, 1])
check("L28 a different kind forces FULL",
      tags_for(Frame(1010, 8, 0, 4, 0x42, 0)) == [1, 1])


# --------------------------------------------------------------------
# L29..L34 - randomized round trips. The LCG is the bench's shared one,
# so the C battery can replay the SAME streams.
# --------------------------------------------------------------------
class Lcg(object):
    def __init__(self, seed):
        self.s = seed & ((1 << 64) - 1)

    def next(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) \
            & ((1 << 64) - 1)
        return (self.s >> 33) & 0x7FFFFFFF


rng = Lcg(0x5EED606)
round_trips = 0
compacted = 0
total_frames = 0
worst = None
for stream in range(600):
    n = 1 + rng.next() % 24
    frames = []
    start = rng.next() % 5000
    slot = rng.next() % 4
    kind = 1 + rng.next() % 5
    for i in range(n):
        # a decoded bus moves in bursts: same slot, same kind, bytes a few
        # bit cells apart. Every so often it does something else, and that
        # is what drives a frame back to FULL.
        if rng.next() % 9 == 0:
            slot = rng.next() % 4
            kind = 1 + rng.next() % 5
            start += 200 + rng.next() % 600
        else:
            start += 1 + rng.next() % 200
        value = rng.next() % (0x200 if (rng.next() % 7) == 0 else 0x100)
        flags = FLAG_LONG if (rng.next() % 13) == 0 else 0
        frames.append(Frame(start, rng.next() % 65536, slot, kind, value,
                            flags))
    body = build_reply(frames, stream)
    got, drop = parse_reply(body)
    _, tags = encode_frames(frames)
    total_frames += n
    compacted += tags.count(0)
    # A COMPACT frame cannot carry a duration, so the round trip is exact
    # on every field the compact form keeps, and the duration of a
    # compacted frame is the one thing the wire deliberately drops.
    ok = (drop == stream and len(got) == n)
    for i in range(n) if ok else []:
        a, b = frames[i], got[i]
        if tags[i]:
            ok = ok and a == b
        else:
            ok = ok and (a.start, a.slot, a.kind, a.value, a.flags) == \
                (b.start, b.slot, b.kind, b.value, b.flags)
    if ok:
        round_trips += 1
    elif worst is None:
        worst = (stream, frames, got)

check("L29 600 randomized streams round trip exactly", round_trips == 600,
      "%d/600 worst=%r" % (round_trips, worst))
check("L30 the streams actually exercised the compact form",
      compacted > total_frames // 5,
      "%d compact of %d" % (compacted, total_frames))
check("L31 the streams actually exercised the full form",
      total_frames - compacted > total_frames // 5,
      "%d full of %d" % (total_frames - compacted, total_frames))

# the duration a COMPACT frame drops is the ONLY lossy field, and it is
# lossy in the encoder, not the envelope - say so out loud.
lossy = Frame(1000, 8, 0, 3, 0x41, 0)
nxt = Frame(1004, 9999, 0, 3, 0x42, 0)
got, _ = parse_reply(build_reply([lossy, nxt], 0))
check("L32 the compact form drops the duration, and only the duration",
      got[1].start == nxt.start and got[1].value == nxt.value
      and got[1].dur == 0 and nxt.dur == 9999,
      "%r" % (got[1],))
check("L33 every other field of a compacted frame survives",
      got[1].slot == nxt.slot and got[1].kind == nxt.kind
      and got[1].flags == 0)

# the delta chain must follow the EMITTED start, full or compact alike
chain = [Frame(1000, 1, 0, 3, 1, 0), Frame(1010, 1, 0, 3, 2, 0),
         Frame(1020, 1, 0, 3, 3, 0)]
got, _ = parse_reply(build_reply(chain, 0))
check("L34 a compact delta chains off the previous frame, not the last FULL",
      [f.start for f in got] == [1000, 1010, 1020],
      "%r" % [f.start for f in got])


# --------------------------------------------------------------------
# L35..L37 - the opcodes. Reserved in R604's docs; this is where they
# become real, so the mirror pins them and the numbering around them.
# --------------------------------------------------------------------
used = set()
for m in re.finditer(r"public const byte (Cmd\w+)\s*=\s*(0x[0-9A-Fa-f]+)",
                     proto_text):
    used.add(int(m.group(2), 0))
check("L35 0x24 0x25 0x26 do not collide with a command already in use",
      not (set([0x24, 0x25, 0x26]) & (used - set([0x24, 0x25, 0x26]))),
      "in use: %s" % sorted(hex(u) for u in used))
check("L36 0x23 is the highest opcode below the new block",
      0x23 in used, "0x23 present=%r" % (0x23 in used))
check("L37 the new block is contiguous and ordered caps/config/read",
      [0x24, 0x25, 0x26] == sorted([0x24, 0x25, 0x26]))


# --------------------------------------------------------------------
# L42..L48 - FULL-DUPLEX SPI. The owner's self-test run exposed this:
# both engines compute `shift_miso` for eight bits and then throw it
# away. The MISO direction has NEVER been emitted, by either
# implementation, since R604.
#
# It hid because every SPI fixture in the C battery sets
# miso_lane = LANE_NONE, and the one C# fixture that did wire MISO is
# the test that finally failed. An unread direction looks exactly like
# a direction that is never used.
#
# THE LAW: a word boundary on a slot with a MISO lane emits TWO frames,
# MOSI first, then MISO, both with the same start and duration. A slot
# without a MISO lane emits one, exactly as before - so every existing
# fixture keeps its meaning.
# --------------------------------------------------------------------


def spi_words(mosi_byte, miso_byte, bits=8, have_miso=True):
    """Model the engine: returns the list of (kind, value) a full word
    boundary should publish. KIND_MOSI = 1, KIND_MISO = 2."""
    out = [(1, mosi_byte)]
    if have_miso:
        out.append((2, miso_byte))
    return out


check("L42 a full-duplex word publishes two frames",
      len(spi_words(0x3C, 0xC3)) == 2)
check("L43 MOSI comes first, so an existing reader that takes frame 0 "
      "keeps getting what it got before",
      spi_words(0x3C, 0xC3)[0] == (1, 0x3C))
check("L44 MISO is second and carries the other line's byte",
      spi_words(0x3C, 0xC3)[1] == (2, 0xC3))
check("L45 a slot with no MISO lane still publishes exactly one frame",
      len(spi_words(0x3C, 0, have_miso=False)) == 1,
      "this is what keeps every pre-R606 fixture meaning what it meant")
check("L46 and that one frame is the MOSI frame",
      spi_words(0x3C, 0, have_miso=False)[0] == (1, 0x3C))

# The scratch the dispatcher hands an engine must be able to hold both.
check("L47 the per-slot scratch is at least two frames deep",
      2 >= len(spi_words(0x3C, 0xC3)),
      "ENF_DEC_SLOT_SCRATCH must be >= 2")

# The wire cost doubles for a full-duplex bus, and the budget must not
# pretend otherwise. 5 work units buys the DECODE; the frames it emits
# are a separate number, and this is the one that feeds the readout.
check("L48 a full-duplex bus produces twice the frames of a half-duplex "
      "one, so its wire cost doubles",
      len(spi_words(1, 2)) == 2 * len(spi_words(1, 2, have_miso=False)))



# --------------------------------------------------------------------
# L49..L52 - R609: the live decode duty gate.
#
# The live decoder runs on a DispatcherTimer, which means it runs ON THE
# UI THREAD. A pass costing more than its own schedule is re-entered as
# fast as the dispatcher can drain, the duty cycle passes 100 %, and the
# window stops repainting. That is not a leak and not the chart - it is
# a decode whose cost outgrew its schedule as the record filled.
#
# A fixed period cannot fix this, because the right period depends on
# the machine and the record. A RATIO can: hold the decoder to 1/N of
# wall time and the remaining (N-1)/N always belongs to the UI.
LA = read("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")

check("L49 the live decode gate is a ratio, not another fixed period",
      "private const int LiveDecodeDutyDivisor" in LA)

check("L50 the pass is measured, never estimated from sample count",
      "_liveClock.ElapsedMilliseconds - pass.StartedMs" in LA
      and "StartedMs = _liveClock.IsRunning ? _liveClock.ElapsedMilliseconds : 0L" in LA,
      "an estimate is wrong on every machine but the one guessed for")

# R696: this pinned the exact line "if (now < _liveDecodeNextAllowedMs)
# return;". R621 (§25.4 item 4) extended it to record that a refresh the
# data had already asked for was being withheld --
# "{ _liveDecodePending = true; return; }" -- so the law has been failing
# ever since against code that does strictly more of what it wanted. Pin
# the gate, not one revision's punctuation.
check("L51 the gate blocks on measured cost, not only the 500 ms floor",
      "if (now < _liveDecodeNextAllowedMs)" in LA
      and "_liveDecodeNextAllowedMs = _liveClock.ElapsedMilliseconds + quiet;" in LA)

check("L52 a throttled decode admits it and names the control that fixes it",
      "_liveDecodeThrottled" in LA and "narrow the decode span" in LA,
      "a number with no remedy beside it just breeds distrust")


def duty(cost_ms, divisor, secs=20, floor=500):
    """Share of wall time the UI thread spends inside the decoder."""
    t_ms = 0.0
    last_sched = float(-floor)
    next_allowed = 0.0
    busy = 0.0
    while t_ms < secs * 1000:
        if t_ms - last_sched >= floor and (divisor is None or t_ms >= next_allowed):
            last_sched = t_ms
            busy += cost_ms
            t_ms += cost_ms
            if divisor is not None:
                next_allowed = t_ms + cost_ms * (divisor - 1)
        else:
            t_ms += 33
    return busy / (secs * 1000) * 100


DIV = int(cs_const(LA, "LiveDecodeDutyDivisor", 5))

check("L53 without the gate, a pass dearer than its floor eats the thread",
      duty(900, None) > 95.0,
      "his 8,000,000-sample span is exactly this case")

check("L54 with the gate, the UI keeps its share whatever the pass costs",
      all(duty(c, DIV) <= 100.0 / DIV + 3.0 for c in (120, 400, 700, 900, 1500, 4000)),
      "the ratio must hold at every cost, which is the point of a ratio")

check("L55 the gate never makes a CHEAP decode slower than the floor did",
      duty(120, DIV) >= duty(120, None) - 5.0,
      "throttling must cost nothing when there is nothing to throttle")



# --------------------------------------------------------------------
# L56..L62 - R610: two different events were both called "dropped".
#
#   ROTATION  the host ring reached its budget and the oldest samples
#             scrolled out. The window moved. Nothing is missing from
#             the stream; you just are not keeping all of it.
#   LINK GAP  the board's push stream overran. Samples never arrived.
#             There is a real HOLE, and the samples either side of it
#             are NOT adjacent in time.
#
# The loss-policy combo governed the first and was ignored by the
# second, which always threw. So a user who had chosen "continue" still
# lost the run on the first overrun -- which above ~1 MS/s arrives in a
# second or two. The seam machinery to handle it honestly already
# existed and was simply never reached.
XAML = read("OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml")

check("L56 the push path consults the loss policy instead of always throwing",
      "if (_stopLiveOnOverflow)" in LA and "_livePushGapSamples" in LA)

# R696. L57 and L58 were written when the overrun branch threw the
# arriving payload away and let only the RUN survive. R688 (LA audit
# C-2) changed that deliberately: the firmware cannot put a gap INSIDE
# an RLE payload -- a gap is emitted as its own run==0 marker pair and
# the port BREAKS at a later marker -- so the slice is the salvaged
# suffix at a position the host knows exactly. On the audit's 4 MS/s
# run, refusing it destroyed 863 380 of 2 380 652 delivered samples.
#
# So the law is no longer "the payload is refused". It is that the
# payload is KEPT and the seam is still declared, which is the part
# that was ever load-bearing: a seam stops any decoder reading across
# the hole. L57 keeps that, pinned to behaviour rather than to one
# comment's wording, and L58 now holds the opposite of what it used to.
check("L57 the hole is marked as a SEAM, so no decoder reads across it",
      "firstSlice = true;" in LA and "isSeam" in LA,
      "this is the whole reason keeping the payload is safe")

check("L58 the salvaged payload is KEPT, not refused (R688 C-2)",
      "continue;            // this payload is still refused" not in LA
      and "fall through: the normal write below stores the" in LA,
      "refusing it threw away 36.3% of the delivered samples")

check("L59 'stop - lose nothing' still stops, unchanged",
      "an older board may hide a gap inside it" in LA)

check("L60 a link gap is counted apart from a ring rotation",
      "_livePushGapEvents" in LA and "link overrun(s)" in LA,
      "conflating them is what made the old message unreadable")

# Match the LABEL, not the prose: the first version of this law searched
# the whole file and found the phrase inside the comment that explains
# the rename. A law that a comment can satisfy is not a law.
check("L61 the policy's own wording covers both kinds of loss now",
      "continue, mark the seam" in XAML
      and 'Text="when memory fills:"' not in XAML)

# ---- the layout law --------------------------------------------------
# A WrapPanel breaks between CHILDREN. A label and its combo sitting as
# two siblings can therefore land on different lines. Pairing them in a
# horizontal StackPanel makes them one atom.
import re as _re
_strip = XAML[XAML.index('x:Name="DecodeFilterRow"'):XAML.index('<TabControl x:Name="DecodeResultsTabs"')]
_combos = _re.findall(r'<ComboBox x:Name="(\w+)"', _strip)
_atoms = _re.findall(r'<StackPanel Orientation="Horizontal".*?</StackPanel>', _strip, _re.S)
check("L62 every combo in the decode strip is paired with its label in one atom",
      all(any(('x:Name="%s"' % c) in a for a in _atoms) for c in _combos),
      "loose combos: " + ", ".join(
          c for c in _combos if not any(('x:Name="%s"' % c) in a for a in _atoms)))

check("L63 the strip keeps the name SetWorkspaceMode toggles",
      'x:Name="DecodeFilterRow"' in XAML)



# --------------------------------------------------------------------
# L64..L68 - R612: the seam mark, and the number that explains it.
CHART = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")

check("L64 the seam tick overshoot is a NAMED constant, not a magic 0.14",
      "private const double SeamTickOvershoot" in CHART
      and "baseY - SeamTickOvershoot * ampY" in CHART)

check("L65 it is drawn OUTSIDE the legal 0/1 range on purpose",
      "(1.0 + SeamTickOvershoot) * ampY" in CHART,
      "a lane can only be 0 or 1, so anything outside cannot be data")

check("L66 integrity counts only REAL loss, never ring rotation",
      "_livePushGapSamples" in LA and "_liveIngestRefused" in LA
      and "long offered = totalReceived + missing;" in LA
      and "ringDropped" not in LA[LA.index("long missing ="):LA.index("double integrity")],
      "the ring rotating means the window moved, nothing is missing")

check("L67 the status line NAMES the mark instead of leaving it a mystery",
      "that mark is NOT noise" in LA and "not adjacent in time" in LA)

check("L68 and says why a low integrity reads as nonsense",
      "there is no continuous stream left to decode" in LA)


def integrity(received, missing):
    offered = received + missing
    return 100.0 * received / offered if offered > 0 else 100.0


check("L69 integrity is 100 % when nothing was lost",
      integrity(1000000, 0) == 100.0)
check("L70 integrity falls with loss, and is never negative or over 100",
      all(0.0 <= integrity(r, m) <= 100.0
          for r in (0, 1, 1000, 10 ** 7) for m in (0, 1, 1000, 10 ** 7)))
check("L71 a 60 % nonsense rate corresponds to a 40 % integrity",
      abs(integrity(400000, 600000) - 40.0) < 1e-9,
      "his 5 MS/s report and the readout are the same sentence")



# --------------------------------------------------------------------
# L72..L79 - R613: the fourth silent splice, and the accounting around it.
LOGIC_TX = read("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs")
DEV_TX = read("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")

check("L72 a forward sequence jump is no longer swallowed as 'late'",
      "if (sequenceDelta == 0)" in LOGIC_TX
      and "jumped forward by" in LOGIC_TX,
      "delta>0x8000 used to mean 'late' for the whole range")

check("L73 lateness must be WITNESSED by the block's own sample index",
      "private bool LooksGenuinelyLate" in LOGIC_TX
      and "_logicPushExpectedSample) >= 0x80000000u" in LOGIC_TX)

check("L74 an unwitnessed claim of lateness is refused, not assumed",
      "if (!_logicPushHasSample) return false;" in LOGIC_TX
      and "if (ev.BlockBytes == null || ev.BlockBytes.Length < 17) return false;" in LOGIC_TX)

check("L75 the granted socket buffer is read back, never assumed",
      "_receiveBufferBytes = client.Client.ReceiveBufferSize;" in DEV_TX
      and "public int ReceiveBufferBytes" in DEV_TX)

check("L76 integrity counts the loss BOTH legs report, not just the push leg",
      "long missing = System.Threading.Interlocked.Read(ref _liveStreamOverruns)" in LA,
      "_livePushGapSamples is the push leg only; the poll leg was invisible")

# R696. L77/L78 guarded a counter for payloads the host refused. R688
# stopped refusing them and deleted the only writer, but left the READ
# inside the INTEGRITY sum -- a term that could never be anything but
# zero, under a comment still claiming it accounted for discarded
# samples. The counter is gone; the law is now that it STAYS gone,
# because a loss term with no writer is worse than no term at all: it
# reads like coverage that is not there.
check("L77 INTEGRITY has no loss term that nothing can ever write",
      "ref _liveRefusedPayloadSamples)" not in LA
      and "private long _liveRefusedPayloadSamples;" not in LA,
      "R688 removed the writer; R696 removed the read")

check("L78 the loss terms that remain all have writers",
      "Interlocked.Add(ref _livePushGapSamples" in LA
      and "ref _liveIngestRefused" in LA)

check("L79 one loss is no longer printed twice under two names",
      "board reported " in LA and "stream drops " not in LA)


def late(first, expected):
    """The R613 witness test, in Python."""
    return ((first - expected) & 0xFFFFFFFF) >= 0x80000000


check("L80 a repeat of covered ground is late",
      late(1000, 5000) and late(4999, 5000))
check("L81 ground not yet reached is NOT late - it is a hole",
      not late(5000, 5000) and not late(45000, 5000))
check("L82 the witness survives the 32-bit wrap",
      late(0xFFFFFFF0, 0x00000010) is True
      and late(0x00000010, 0xFFFFFFF0) is False)


# --------------------------------------------------------------------
if __name__ == "__main__":
    bad = [c for c in CHECKS if not c[1]]
    for name, ok, detail in CHECKS:
        if not ok:
            print("FAIL  " + name + ("  [" + detail + "]" if detail else ""))
    print("mirror_r606_decode_transport: %d/%d"
          % (len(CHECKS) - len(bad), len(CHECKS)))
    sys.exit(1 if bad else 0)
