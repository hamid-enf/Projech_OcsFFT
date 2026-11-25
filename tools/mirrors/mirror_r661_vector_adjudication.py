#!/usr/bin/env python3
# =====================================================================
# R661 - TWO "DISPUTES" THAT WERE NOT DISPUTES.
#
# Three rows (B27, B24, R-08) had been carrying the same two items for
# dozens of rounds, both phrased as disagreements awaiting an
# independent authority:
#
#   1. CAN FD: "CRC17 want 0xC893 against the product's 0x18E21,
#      an independent reference is required"
#   2. Manchester: "the archived vector calls 1=rising IEEE802.3; the
#      product calls it Thomas"
#
# The probe that runs them says so in its own source: "This is a
# regression check for the OBSERVED discrepancy, not evidence that
# either interpretation is correct" and "do not adjudicate the standard
# name here". A disagreement nobody adjudicates is not a known issue,
# it is an unanswered question wearing a known issue's clothes - and in
# both cases the answer was reachable without any hardware at all.
#
# THIS FILE IS THE INDEPENDENT AUTHORITY. It implements CAN FD's CRC-17
# from the ISO 11898-1:2015 definition, validates that implementation
# against a CANalyzer-verified worked example that neither the product
# nor the vector produced, and only then adjudicates. The Manchester
# half is settled against the published definition of the two
# conventions, which agree across Wikipedia, Teledyne LeCroy (an
# oscilloscope vendor), Infineon and the IEEE 802.3 text itself.
#
# THE TWO VERDICTS:
#
#   1. CAN FD - THE PRODUCT IS RIGHT. The correct CRC-17 for that frame
#      is 0xC893. The vector's wire carries 0x18E21, which is exactly
#      what a generator produces when it leaves the 4-bit stuff-count
#      field OUT of the CRC input. The vector is defective; the
#      decoder's refusal is correct behaviour.
#
#   2. MANCHESTER - THE VECTOR IS RIGHT. IEEE 802.3 is 0 = HIGH-to-LOW
#      at mid-bit and 1 = LOW-to-HIGH; G.E. Thomas is the reverse. The
#      product had the two names swapped in the decoder, in the
#      firmware engine AND in the self-test's own wire generator.
#      Because the generator and the decoder shared the mistake, every
#      round trip passed while every name was wrong - a user selecting
#      IEEE 802.3 to read an Ethernet-style link got EVERY BIT
#      INVERTED. Fixed in R661 at all three sites.
# =====================================================================
import hashlib
import io
import json
import os
import re
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_n = [0]
_bad = []


def check(ok, what, detail=""):
    _n[0] += 1
    if not ok:
        _bad.append(what + ((" - " + detail) if detail else ""))
    print(("  ok  " if ok else "  FAIL") + "  " + what
          + ((" - " + detail) if detail else ""))


# ---------------------------------------------------------------------
# The independent CAN FD reference. Written from ISO 11898-1:2015, not
# from the product: the polynomial is
#   x^17 + x^16 + x^14 + x^13 + x^11 + x^6 + x^4 + x^3 + x + 1
# which is 0x3685B with the x^17 term and 0x1685B without it, and the
# register is initialised with a 1 in its top bit.
# ---------------------------------------------------------------------
def stuff(bits):
    out, pos, run, last = [], [], 0, None
    for b in bits:
        run = run + 1 if b == last else 1
        last = b
        out.append(b)
        if run == 5:
            out.append(1 - b)
            pos.append(len(out) - 1)
            last = 1 - b
            run = 1
    return out, pos


def gray3(n):
    g = (n & 7) ^ ((n & 7) >> 1)
    return [(g >> 2) & 1, (g >> 1) & 1, g & 1]


def crc17(bits, poly=0x1685B, init=0x10000):
    r = init
    for b in bits:
        top = (r >> 16) & 1
        r = (r << 1) & 0x1FFFF
        if top ^ b:
            r ^= poly & 0x1FFFF
    return r & 0x1FFFF


def num(v, n):
    return [(v >> (n - 1 - i)) & 1 for i in range(n)]


def frame_bits(idv, data, brs, esi, dlc):
    b = [0] + num(idv, 11) + [0, 0, 1, 0] + [brs, esi] + num(dlc, 4)
    for byte in data:
        b += num(byte, 8)
    return b


def frame_crc(idv, data, brs, esi, dlc):
    st, pos = stuff(frame_bits(idv, data, brs, esi, dlc))
    cnt = gray3(len(pos))
    cnt = cnt + [sum(cnt) & 1]
    return crc17(st + cnt), len(pos), pos, cnt, st


def main():
    # -----------------------------------------------------------------
    # L1: the reference is validated BEFORE it is used to judge anyone.
    # The anchor is a CANalyzer-verified worked example: ID 0x5AA, eight
    # 0xFF bytes, BRS on, ESI error-active -> 98 stuffed bits, 12 stuff
    # bits at 27/33/.../93, stuff-count field 1100, CRC17 0x6BD.
    # -----------------------------------------------------------------
    c, n, pos, cnt, st = frame_crc(0x5AA, [0xFF] * 8, 1, 0, 8)
    check(len(st) == 98, "L1 the independent reference reproduces the "
                         "CANalyzer anchor's 98 stuffed bits",
          "%d" % len(st))
    check(pos == [27, 33, 39, 45, 51, 57, 63, 69, 75, 81, 87, 93],
          "L1 ... at the same twelve positions", "%s" % pos)
    check(cnt == [1, 1, 0, 0], "L1 ... with the same stuff-count field",
          "%s" % cnt)
    check(c == 0x6BD, "L1 ... and the same CRC17 0x6BD, so the reference "
                      "may now be used to judge the vector",
          "0x%X" % c)

    # A reference that cannot fail is not a reference.
    check(crc17(st + [0, 0, 0, 0]) != 0x6BD,
          "L1 negative control: feeding the anchor a wrong stuff-count "
          "field does NOT still produce 0x6BD")

    # -----------------------------------------------------------------
    # L2: the disputed vector, read from the archive itself.
    # -----------------------------------------------------------------
    zp = os.path.join(ROOT, "Debugs_v0.1.zip")
    if not os.path.exists(zp):
        check(False, "L2 the archived report is present")
        return 1
    with zipfile.ZipFile(zp) as outer:
        inner = zipfile.ZipFile(io.BytesIO(
            outer.read("Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip")))
        raw = inner.read("OcsFFT_Debug_Package/golden/vectors_all.json")
    check(hashlib.sha256(raw).hexdigest()
          == "2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5",
          "L2 the archived vector set is the one the probe pins")
    vectors = json.loads(raw)
    v = [x for x in vectors if x["name"] == "canfd_id123_12B_brs"][0]

    data = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88,
            0x99, 0xAA, 0xBB, 0xCC]
    c2, n2, pos2, cnt2, st2 = frame_crc(0x123, data, 1, 0, 9)
    check(n2 == 0 and v["expected"]["dynamic_stuff_bits"] == 0,
          "L2 the vector's claim of zero dynamic stuff bits is CORRECT - "
          "the disagreement is not about stuffing")
    check(cnt2 == [0, 0, 0, 0]
          and v["expected"]["stuff_count_field"] == [0, 0, 0, 0],
          "L2 and its stuff-count field is correct too")

    # -----------------------------------------------------------------
    # L3: what is actually on the vector's wire. 5 MS/s, 40 samples per
    # arbitration bit, 10 per data bit.
    # -----------------------------------------------------------------
    total = v["total_samples"]
    lv = []
    for val, cntr in v["rle"]:
        lv.extend([val & 1] * cntr)
    check(len(lv) == total, "L3 the vector's RLE expands to its declared "
                            "length", "%d" % len(lv))
    i = 0
    while i < total and lv[i] == 1:
        i += 1
    p, bits = i, []
    for _ in range(17):                      # SOF..BRS at 40 samples/bit
        bits.append(lv[min(p + 20, total - 1)])
        p += 40
    rest = []
    while p < total:                         # data phase at 10
        rest.append(lv[min(p + 5, total - 1)])
        p += 10
    wire_id = int("".join(map(str, bits[1:12])), 2)
    wire_data = [int("".join(map(str, rest[5 + 8 * b:13 + 8 * b])), 2)
                 for b in range(12)]
    check(bits[0] == 0 and wire_id == 0x123 and bits[16] == 1
          and rest[0] == 0
          and int("".join(map(str, rest[1:5])), 2) == 9
          and wire_data == data,
          "L3 the wire really carries ID 0x123, DLC 9, BRS on, ESI "
          "error-active and the twelve declared bytes")

    # After the data: one fixed stuff bit, the 4-bit stuff count, then
    # the CRC with a fixed stuff bit after every four bits.
    tail = rest[5 + 96:]
    crc_bits = []
    for grp in (range(6, 10), range(11, 15), range(16, 20),
                range(21, 25), range(26, 27)):
        crc_bits.extend(tail[k] for k in grp)
    wire_crc = int("".join(map(str, crc_bits)), 2)
    check(tail[1:5] == [0, 0, 0, 0],
          "L3 the stuff-count field on the wire is 0000, as declared")
    check(wire_crc == 0x18E21,
          "L3 and the CRC on the wire is 0x18E21 - the value the decoder "
          "reported as GOT", "0x%X" % wire_crc)

    # -----------------------------------------------------------------
    # L4: THE VERDICT.
    # -----------------------------------------------------------------
    check(c2 == 0xC893,
          "L4 VERDICT CAN FD: the correct CRC17 for this frame is 0xC893 - "
          "the value the PRODUCT computes. The product is right",
          "0x%X" % c2)
    check(crc17(st2) == 0x18E21,
          "L4 ... and 0x18E21 is exactly what a generator produces when it "
          "omits the 4-bit stuff-count field from the CRC input, which "
          "ISO 11898-1 requires. The VECTOR is defective, and the root "
          "cause is named rather than guessed", "0x%X" % crc17(st2))
    check(wire_crc != c2,
          "L4 ... so the decoder refusing this frame is CORRECT behaviour, "
          "not a bug to be worked around")

    # -----------------------------------------------------------------
    # L5: MANCHESTER. The published definition, and the product's
    # agreement with it at all three sites.
    # -----------------------------------------------------------------
    m = [x for x in vectors if x["name"] == "manchester_ieee8023"][0]
    check("1 = rising" in m["expected"]["convention"],
          "L5 the archived vector states IEEE 802.3 means 1 = rising "
          "mid-bit", m["expected"]["convention"])

    dec = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src",
                               "OcsFFT.Core", "Signals", "Decoders",
                               "ManchesterDecoder.cs"),
                  encoding="utf-8").read()
    mm = re.search(r'if \(convention == "ieee8023"\)\s*\{\s*'
                   r'bit = rising == 1 \? (\d) : (\d);', dec)
    check(mm is not None and mm.group(1) == "1",
          "L5 VERDICT MANCHESTER: the PC decoder now maps a rising "
          "mid-bit to 1 under IEEE 802.3 - the vector was right and the "
          "product was wrong",
          "" if mm is None else "rising -> %s" % mm.group(1))

    fw = io.open(os.path.join(ROOT, "firmware", "enf",
                              "enf_logic_decode.c"), encoding="utf-8").read()
    check(re.search(r"c->ieee \? \(rising \? 1u : 0u\) : "
                    r"\(rising \? 0u : 1u\)", fw) is not None,
          "L5 and the firmware engine agrees, so the two ends cannot "
          "drift apart again")

    st_cs = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src",
                                 "OcsFFT.Core", "SelfTest",
                                 "SelfTestCases.cs"), encoding="utf-8").read()
    check(re.search(r'convention == "thomas"\s*\?\s*\(bit == 0 \? 0 : 1\)'
                    r'\s*:\s*\(bit == 0 \? 1 : 0\)', st_cs) is not None,
          "L5 and the self-test's own WIRE GENERATOR was corrected too - "
          "it carried the same swap, which is why every round trip passed "
          "while every name was wrong")
    check(re.search(r'if \(convention == "thomas"\)\s*\{\s*'
                    r'lo = bit == 0 \? 0 : 1;', st_cs) is not None,
          "L5 ... at both of its generators")

    # The names must be OPPOSITE, or they are decorative.
    mt = re.search(r'else\s*\{\s*bit = rising == 1 \? (\d) : (\d);', dec)
    check(mm is not None and mt is not None
          and mm.group(1) != mt.group(1),
          "L5 negative control: the two conventions map a rising edge to "
          "OPPOSITE bits, so the setting is real rather than decorative")

    print("")
    print("mirror_r661_vector_adjudication: %d/%d laws hold"
          % (_n[0] - len(_bad), _n[0]))
    for b in _bad:
        print("  FAILED: " + b)
    return 1 if _bad else 0


if __name__ == "__main__":
    sys.exit(main())
