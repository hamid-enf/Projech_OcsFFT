# -*- coding: utf-8 -*-
"""R705h mirror -- LA acquisition M-2 (arithmetic half): the poll leg's
serial ceiling is set by the REPLY, and M-2 costs only the request.

M-2: "12 bytes at 8N1 = 120 bits -> 1.042 ms at 115 200 baud, 120 us at
1 Mbaud. Against M-1's budget of 8192/rate, the poll leg's serial-time
ceiling is ~7.9 MS/s at 115 200 baud -- below the 10 and 20 MS/s presets
-- and ~68 MS/s at 1 Mbaud. The board is configured for 1 Mbaud, so a
correctly-configured host is fine."

The 12 bytes are right: BuildFrame is 3 + 5 + payload + 2, so a 2-byte
LOGIC_STREAM_READ really is 12 bytes. But that is the REQUEST, and the
request carries no samples. Everything the poll leg exists to move comes
back in the REPLY:

    12   ENF datagram header       dgram_header(), enf_stream.c
   + 3   channel byte + length16   ENF_EmitCtlResponse()
   + 3   cmd|0x80, seq, status     the cached response ruling
   + 4   the `dropped` u32 prefix  enf_ctl.c STREAM_READ
   + 17  logic block header        ENF_LOGIC_BLOCK_HEADER
   + 4 x pairs (<= 236)            ENF_LOGIC_STREAM_READ_MAX_PAIRS

983 bytes of reply, 995 per round trip, 9 950 bits at 8N1: 86.4 ms at
115 200 baud and 9.95 ms at 1 Mbaud. The ceiling that follows is ~95 kS/s
and ~823 kS/s -- 83x below M-2's numbers on BOTH links.

And the conclusion inverts. M-2 says a 1-Mbaud host "is fine". At
1 Mbaud the poll leg cannot sustain the 1 MS/s DEFAULT rate unless the
signal is quieter than one edge per ~43 samples. The poll leg is a
catch-up leg, which is why the board keeps a circular ring and reports
`dropped` rather than promising delivery.

Sections: A the frame sizes against the real sources, B the arithmetic
executed independently of the C# (two transliterations is the hazard, so
this one derives from the FIRMWARE's own numbers), C the 83x, D the
inversion, E the three copies of 236 agreeing across layers, F the
symmetry with R705d.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705h_poll_serial_ceiling.py
"""

import io
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LAWS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                    "LogicLaws.cs")
TESTS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest",
                     "SelfTestCases.cs")
DEVLOG = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                      "EnfDevice.Logic.cs")
PROTO = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                     "EnfProtocol.cs")
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")
STREAM_C = os.path.join(ROOT, "firmware", "enf", "enf_stream.c")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def cs_const(text, name):
    m = re.search(r"public const int\s+" + name + r"\s*=\s*([0-9 +*]+);", text)
    if not m:
        return None
    return eval(m.group(1))          # digits and + * only, from our own file


def c_const(text, name):
    m = re.search(r"#define\s+" + name + r"\s+\(?([0-9]+)u?\)?", text)
    return int(m.group(1)) if m else None


print("=" * 70)
print("R705h -- M-2: the reply is 983 bytes, and M-2 costs the 12-byte ask")
print("=" * 70)

laws = read(LAWS)
tests = read(TESTS)
proto = read(PROTO)
devlog = read(DEVLOG)
enf_h = read(ENF_H)
stream_c = read(STREAM_C)

# ---------------------------------------------------------------- A
print("\n--- A. the frame sizes, against the files that define them ---")

check("new byte[3 + 5 + payload.Length + 2]" in proto,
      "BuildFrame is 3 + 5 + payload + 2, so M-2's 12 bytes for a 2-byte "
      "LOGIC_STREAM_READ is CORRECT")

check("return 20;" in stream_c and "return 12;" in stream_c,
      "dgram_header returns 12 without a timestamp (20 with one)")
check("dev->dg[h] = ENF_CH_CTL_RESPONSE;" in stream_c
      and "wr16(dev->dg + h + 1, len);" in stream_c,
      "ENF_EmitCtlResponse adds a channel byte and a 16-bit length: +3")

ctl = read(os.path.join(ROOT, "firmware", "enf", "enf_ctl.c"))
check("dev->cache_buf[0] = (uint8_t)(cmd | 0x80u);" in ctl
      and "dev->cache_len = (uint16_t)(3 + dev->resp_body_len);" in ctl,
      "the response ruling is 3 bytes (cmd|0x80, seq, status)")
check("o = (uint16_t)(o + 4u);" in ctl and "dropped_samples >> 24" in ctl,
      "STREAM_READ prefixes its body with the 4-byte `dropped` u32")

hdr = c_const(enf_h, "ENF_LOGIC_BLOCK_HEADER")
pairs_max = c_const(enf_h, "ENF_LOGIC_STREAM_READ_MAX_PAIRS")
scan_max = c_const(enf_h, "ENF_LOGIC_BLOCK_SCAN_MAX")
check(hdr == 17, "ENF_LOGIC_BLOCK_HEADER = 17", repr(hdr))
check(pairs_max == 236, "ENF_LOGIC_STREAM_READ_MAX_PAIRS = 236", repr(pairs_max))
check(scan_max == 8192, "ENF_LOGIC_BLOCK_SCAN_MAX = 8192", repr(scan_max))

# ---------------------------------------------------------------- B
print("\n--- B. the arithmetic, derived from the FIRMWARE's numbers ---")

# Deliberately NOT read from LogicLaws: two transliterations sharing one
# misreading is this project's recurring failure. Build it from enf.h and
# the framing proved in section A, then compare against the C#.
REQUEST = 3 + 5 + 2 + 2
REPLY_OVERHEAD = 12 + 3 + 3 + 4 + hdr
RLE_PAIR = 4
BITS_PER_BYTE = 10


def round_trip_bytes(pairs):
    pairs = max(0, min(pairs, pairs_max))
    return REQUEST + REPLY_OVERHEAD + pairs * RLE_PAIR


def samples_per_round_trip(samples_per_edge):
    spe = max(1.0, samples_per_edge)
    by_pairs = pairs_max * spe
    return by_pairs if by_pairs < scan_max else float(scan_max)


def max_poll_rate(samples_per_edge, baud):
    if baud <= 0:
        return 0.0
    spe = max(1.0, samples_per_edge)
    samples = samples_per_round_trip(spe)
    pairs = min(pairs_max, int(math.ceil(samples / spe)))
    bits = round_trip_bytes(pairs) * BITS_PER_BYTE
    return (baud / bits) * samples


full_reply = REPLY_OVERHEAD + pairs_max * RLE_PAIR
check(full_reply == 983, "a full reply is 983 bytes", repr(full_reply))
check(round_trip_bytes(pairs_max) == 995,
      "a full round trip is 995 bytes", repr(round_trip_bytes(pairs_max)))

ms_115k = round_trip_bytes(pairs_max) * BITS_PER_BYTE / 115200.0 * 1000.0
ms_1m = round_trip_bytes(pairs_max) * BITS_PER_BYTE / 1000000.0 * 1000.0
check(86.0 < ms_115k < 87.0,
      "one round trip is %.1f ms at 115 200 baud, not M-2's 1.042" % ms_115k)
check(9.9 < ms_1m < 10.0,
      "and %.2f ms at 1 Mbaud, not M-2's 0.120" % ms_1m)

# the C# must agree with this, derived separately
check(cs_const(laws, "PollRequestBytes") == REQUEST,
      "LogicLaws.PollRequestBytes agrees")
check(cs_const(laws, "PollReplyOverheadBytes") == REPLY_OVERHEAD,
      "LogicLaws.PollReplyOverheadBytes agrees (%d)" % REPLY_OVERHEAD)
check(cs_const(laws, "SerialBitsPerByte") == BITS_PER_BYTE,
      "LogicLaws.SerialBitsPerByte agrees")

# ---------------------------------------------------------------- C
print("\n--- C. the 83x, on both links ---")

CROSSOVER = scan_max / float(pairs_max)          # 34.71 samples per edge
r115 = max_poll_rate(CROSSOVER, 115200)
r1m = max_poll_rate(CROSSOVER, 1000000)

check(94000 < r115 < 96000,
      "best realistic ceiling at 115 200 baud: %.0f S/s" % r115)
check(820000 < r1m < 826000,
      "best realistic ceiling at 1 Mbaud: %.0f S/s" % r1m)

over115 = 7.9e6 / r115
over1m = 68e6 / r1m
check(80 < over115 < 86,
      "M-2's 7.9 MS/s overstates the 115 200 ceiling by %.0fx" % over115)
check(80 < over1m < 86,
      "M-2's 68 MS/s overstates the 1 Mbaud ceiling by %.0fx" % over1m)
check(abs(over115 - over1m) < 1.0,
      "the factor is the same on both links, because it is one ratio -- "
      "995 bytes of round trip against the 12 M-2 counted")

# ---------------------------------------------------------------- D
print("\n--- D. the conclusion that inverts ---")

check(max_poll_rate(1.0, 1000000) < 1000000,
      "M-2 says a 1-Mbaud host 'is fine'; a dense signal tops out at "
      "%.0f S/s there" % max_poll_rate(1.0, 1000000))
check(max_poll_rate(CROSSOVER, 1000000) < 1000000,
      "even the best-compressing case misses the 1 MS/s DEFAULT rate")
check(max_poll_rate(64.0, 1000000) > 1000000,
      "a quiet signal (1 edge per 64) does make it: %.0f S/s -- so the "
      "bound is edges per second, exactly as M-5 concluded for the push "
      "leg" % max_poll_rate(64.0, 1000000))

# where is the break-even density at 1 Mbaud for the default rate?
be = None
spe = CROSSOVER
while spe < 512.0:
    if max_poll_rate(spe, 1000000) >= 1000000.0:
        be = spe
        break
    spe += 0.1
check(be is not None and 40.0 < be < 46.0,
      "the break-even density for 1 MS/s at 1 Mbaud is about one edge "
      "per %.0f samples" % (be if be else 0))

# ---------------------------------------------------------------- E
print("\n--- E. three copies of 236, which must never disagree ---")

cs_laws = cs_const(laws, "StreamReadMaxPairs")
m = re.search(r"public const int\s+StreamReadMaxPairs\s*=\s*(\d+);", devlog)
cs_transport = int(m.group(1)) if m else None

check(cs_laws == 236, "LogicLaws.StreamReadMaxPairs = 236", repr(cs_laws))
check(cs_transport == 236,
      "EnfDevice.Logic.StreamReadMaxPairs = 236", repr(cs_transport))
check(pairs_max == cs_laws == cs_transport,
      "firmware, Core and Transport all say %d -- the Core copy exists "
      "only because Core cannot reference Transport, and this check is "
      "what keeps it honest" % pairs_max)
check("mirror_r705h_poll_serial_ceiling.py" in laws,
      "and the declaration names THIS mirror as its guard, so a future "
      "reader knows where the agreement is enforced")

# ---------------------------------------------------------------- F
print("\n--- F. same axis as R705d, deliberately ---")

for name in ("PollRoundTripBytes", "PollSamplesPerRoundTrip",
             "MaxPollRateForBaud", "PollKeepsUp"):
    check(("public static" in laws) and (name in laws),
          "LogicLaws.%s exists" % name)

check("MaxRateForLink" in laws and "StreamFitsLink" in laws,
      "R705d's Ethernet pair is still there, so the two legs can be "
      "compared on one axis: demand against a link")

check(tests.count("R705h M-2") >= 5,
      "the self-test pins this (%d cases), including the 83x and the "
      "missed default" % tests.count("R705h M-2"))
# The preset split is DERIVED here rather than trusted from the self-test.
# An earlier draft assumed a five-entry ladder; later 24/30 MS/s presets
# expanded the ladder again. Only the three slowest fit at this baud and
# density, regardless of how many faster presets are added.
preset_block = laws[laws.index("PresetRatesHz"):]
preset_block = preset_block[preset_block.index("{") + 1:preset_block.index("}")]
presets = [int(x.strip()) for x in preset_block.split(",") if x.strip().isdigit()]
fits = [r for r in presets if r <= max_poll_rate(1.0, 1000000)]
misses = [r for r in presets if r > max_poll_rate(1.0, 1000000)]

check(len(presets) >= 3 and len(presets) == len(set(presets)),
      "PresetRatesHz has %d distinct entries; additions must not change "
      "the measured poll ceiling" % len(presets))
check(len(fits) == 3 and len(misses) == len(presets) - 3,
      "for a toggling signal at 1 Mbaud, %d presets fit and %d do not"
      % (len(fits), len(misses)))
check(len(fits) > 0 and len(misses) > 0
      and max(fits) == 20000 and min(misses) == 50000,
      "the line falls between 20 kS/s and 50 kS/s, so every rate a logic "
      "analyser is actually bought for is catch-up on this leg")
check("is catch-up" in tests,
      "...and the self-test says so, counted rather than assumed")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
