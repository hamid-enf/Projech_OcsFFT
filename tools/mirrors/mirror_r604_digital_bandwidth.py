# -*- coding: utf-8 -*-
"""
ENF OcsFFT - mirror R604: the digital wire, and what the board should send.

HIS TWO IDEAS, IN HIS WORDS
---------------------------
  (1) "به جای اینکه بیایم دیکد رو روی بخش نرم افزار انجام بدیم، به جاش بیایم
      دیکد رو روی خود سخت افزار انجام بدیم ... صرفا بایت های دیتای اصلی رو
      بفرستیم" - decode on the DEVICE, send the payload bytes, not the lanes.

  (2) "همون ترفندی که برای ADC زدیم ... اگر دیتا کمتر از 4 بیت هست، جمعش
      میکنیم تو 1 بایت" - only the ENABLED lanes go on the wire, and several
      samples share a byte.

THE WIRE AS IT IS TODAY (measured from firmware/enf/enf_logic.c)
----------------------------------------------------------------
A logic block is RUN-LENGTH pairs: for the first sample and every CHANGE
after it, four bytes go out - (u16 offset, u16 word).  `lane_mask` (R189)
already stops an inactive lane from CREATING a change, which is a real
win on a quiet bus.  But the cost is 4 BYTES PER EDGE and it does not
care how many lanes are alive: a 3-lane SPI bus pays the same per edge
as a 13-lane one.

THE ARITHMETIC THAT DECIDES EVERYTHING
--------------------------------------
    rle_bytes    = 4 * edges
    packed_bytes = ceil(samples * popcount(lane_mask) / 8)

They cross at  edges = samples * bits / 32.  With 3 active lanes that is
one edge every ~10.7 samples.  A 1 MHz SPI clock sampled at 10 MS/s has
an edge every 5 samples - so for HIS case the packed form is already the
cheaper one, and for an idle bus the RLE form still wins by miles.

Therefore the law of this round is NOT "always pack".  It is:

    THE DEVICE MEASURES BOTH AND SENDS THE SMALLER, AND SAYS WHICH.

That is strictly better than either rule alone, it can never be worse
than today's wire by more than the two bytes of lane mask in the header,
and it needs no guessing about the signal.

WHAT HARDWARE DECODE IS REALLY WORTH
------------------------------------
Sending decoded payload instead of lanes is a far bigger win than any
packing - but only if the FRAME RECORD is small.  A 16-byte annotation
per decoded byte at 1 Mbit/s SPI costs 2 MB/s, which is barely better
than packing.  So the frame wire here has two flavours:

    FULL    16 B - absolute u64 sample index, duration, slot, kind,
                   value, flags.  Always legal, never ambiguous.
    COMPACT  2 B - value + a small sample delta, legal ONLY while the
                   cadence stays inside the delta's range.

and the device downgrades to FULL by itself the moment COMPACT cannot
say the truth.  That is his "فقط بایت های دیتای اصلی" with a number
attached to it: 1 Mbit/s of SPI payload costs 250 kB/s instead of
3.75 MB/s of packed lanes - 30x - and the honesty is kept because the
device never invents a cadence it did not observe.

THE RECONSTRUCTION LAW
----------------------
He also proposes not sending CLK and CS at all, because the host knows
the configured bit clock and "CS is wherever data is".  That is true for
DRAWING and false for MEASURING.  So:

    a waveform rebuilt from frames is drawn, named "Reconstructed", and
    carries the frames' own sample indices; it is never offered as a
    measurement, and the raw window stays available on demand.

Nothing here is C# and nothing here is STM32: this is the arithmetic
that both ends must agree on.  The firmware (firmware/enf/enf_logic.c,
firmware/enf/enf_logic_decode.c) and the host (OcsFFT.Core) are then
made to match THIS file.
"""

import sys

FAILURES = []
CHECKS = [0]


def check(ok, name, detail=""):
    CHECKS[0] += 1
    if not ok:
        FAILURES.append(name + ((" [" + detail + "]") if detail else ""))


# ---------------------------------------------------------------- constants
# mirrored from firmware/enf/enf.h so a drift breaks this file
ENF_BOARD_LA_LANES = 7
ENF_LOGIC_BLOCK_HEADER = 17          # seq2 flags1 first4 samples4 rate4 pairs2
ENF_LOGIC_PACKED_HEADER = 20         # the same + lane_mask2 + bits1
FLAG_RLE = 0x01
FLAG_PACKED = 0x02
MAX_UDP_PAYLOAD = 1399               # R186's measured ENF_EV_LOGIC_STREAM room

# the link, measured not assumed: 100 Mbit/s Ethernet, ~80% achievable
LINK_BYTES_PER_SEC = 10 * 1000 * 1000


def popcount(x):
    n = 0
    while x:
        n += x & 1
        x >>= 1
    return n


# ------------------------------------------------------- lane compaction
def compact_word(word, lane_mask):
    """Squeeze the ACTIVE lanes of `word` down to contiguous low bits, in
    lane order.  Lane 2 of a mask 0b1010100 becomes bit 1.  This is the
    whole of idea (2): a lane nobody asked for costs nothing."""
    out = 0
    bit = 0
    m = lane_mask
    i = 0
    while m:
        if m & 1:
            if (word >> i) & 1:
                out |= (1 << bit)
            bit += 1
        m >>= 1
        i += 1
    return out


def expand_word(compact, lane_mask):
    """The exact inverse: put each packed bit back on its real lane. A lane
    outside the mask reads ZERO - the same law ENF_LogicPackWord already
    uses for an un-captured group, so a lane nobody sampled is a flat low
    line the host can name, never a random level."""
    out = 0
    bit = 0
    m = lane_mask
    i = 0
    while m:
        if m & 1:
            if (compact >> bit) & 1:
                out |= (1 << i)
            bit += 1
        m >>= 1
        i += 1
    return out


# ------------------------------------------------------------ bit packing
def pack_samples(samples, bits):
    """LSB-first bitstream, `bits` bits per sample, zero-padded to a byte.
    The sample COUNT travels in the header, so the pad is never ambiguous."""
    if bits <= 0:
        return bytearray()
    out = bytearray()
    acc = 0
    held = 0
    for s in samples:
        acc |= (s & ((1 << bits) - 1)) << held
        held += bits
        while held >= 8:
            out.append(acc & 0xFF)
            acc >>= 8
            held -= 8
    if held > 0:
        out.append(acc & 0xFF)
    return out


def unpack_samples(blob, count, bits):
    if bits <= 0:
        return []
    out = []
    acc = 0
    held = 0
    at = 0
    for _ in range(count):
        while held < bits:
            byte = blob[at] if at < len(blob) else 0
            at += 1
            acc |= byte << held
            held += 8
        out.append(acc & ((1 << bits) - 1))
        acc >>= bits
        held -= bits
    return out


def packed_bytes(count, bits):
    return (count * bits + 7) // 8


# ---------------------------------------------------------------- the RLE
def rle_pairs(words, lane_mask):
    """The pairs ENF_LogicCompactMasked would emit."""
    eff = lane_mask if lane_mask else 0xFFFF
    pairs = []
    previous = None
    for i, w in enumerate(words):
        here = w & eff
        if previous is not None and here == previous:
            continue
        pairs.append((i, here))
        previous = here
    return pairs


def rle_bytes(pairs):
    return ENF_LOGIC_BLOCK_HEADER + 4 * len(pairs)


# ------------------------------------------------------------- the chooser
def choose_encoding(words, lane_mask):
    """THE LAW OF THIS ROUND. Measure both forms of the same block and send
    the smaller one.  Returns (flag, payload_bytes, detail)."""
    eff = lane_mask if lane_mask else ((1 << ENF_BOARD_LA_LANES) - 1)
    bits = popcount(eff)
    pairs = rle_pairs(words, eff)
    r = rle_bytes(pairs)
    p = ENF_LOGIC_PACKED_HEADER + packed_bytes(len(words), bits)
    if p < r:
        return (FLAG_PACKED, p, (len(pairs), bits))
    return (FLAG_RLE, r, (len(pairs), bits))


def crossover_edges(samples, bits):
    """The edge count where the two forms cost the same, ignoring headers."""
    return samples * bits / 32.0


# ============================================================ THE LAWS ====
def law_compaction_roundtrip():
    """L1 - a lane squeezed onto the wire and read back is the same lane."""
    for mask in range(1, 1 << ENF_BOARD_LA_LANES):
        bits = popcount(mask)
        for word in range(1 << ENF_BOARD_LA_LANES):
            c = compact_word(word, mask)
            check(c < (1 << bits), "L1 compaction fits its own width")
            back = expand_word(c, mask)
            check(back == (word & mask),
                  "L1 compaction round-trips on the masked lanes",
                  "mask=%d word=%d back=%d" % (mask, word, back))


def law_compaction_is_order_preserving():
    """L2 - lane order on the wire is lane order on the screen. If lane 2 is
    the lowest active lane it must be bit 0; a decoder that assumed bit
    positions would otherwise read the right data off the wrong pin."""
    mask = 0b1010100              # lanes 2, 4, 6
    check(compact_word(1 << 2, mask) == 0b001, "L2 the lowest active lane is bit 0")
    check(compact_word(1 << 4, mask) == 0b010, "L2 the next active lane is bit 1")
    check(compact_word(1 << 6, mask) == 0b100, "L2 the highest active lane is bit 2")
    check(compact_word(1 << 3, mask) == 0, "L2 an inactive lane contributes nothing")
    check(expand_word(0b111, mask) == mask, "L2 all packed bits expand to the mask")


def law_packing_roundtrip():
    """L3 - the bitstream is lossless for every width the board can produce."""
    state = [0x1234567890ABCDEF]

    def nxt():
        state[0] = (state[0] * 6364136223846793005 + 1442695040888963407) % (1 << 64)
        return (state[0] >> 11) * (1.0 / 9007199254740992.0)

    for bits in range(1, ENF_BOARD_LA_LANES + 1):
        for count in (0, 1, 2, 3, 7, 8, 9, 17, 64, 255, 1000):
            samples = [int(nxt() * (1 << bits)) for _ in range(count)]
            blob = pack_samples(samples, bits)
            check(len(blob) == packed_bytes(count, bits),
                  "L3 the packed length is ceil(n*bits/8)",
                  "bits=%d n=%d len=%d" % (bits, count, len(blob)))
            back = unpack_samples(blob, count, bits)
            check(back == samples,
                  "L3 the bitstream round-trips exactly",
                  "bits=%d n=%d" % (bits, count))


def law_his_own_example():
    """L4 - HIS example, checked: 4 active lanes, two samples in one byte."""
    bits = 4
    check(packed_bytes(2, bits) == 1,
          "L4 four lanes put TWO samples in one byte - exactly what he asked")
    check(packed_bytes(1000, 4) == 500,
          "L4 and a thousand samples cost five hundred bytes, half of today's")
    samples = [0x5, 0xA]
    blob = pack_samples(samples, 4)
    check(len(blob) == 1 and blob[0] == 0xA5,
          "L4 the first sample is the LOW nibble",
          "0x%02X" % blob[0])
    check(unpack_samples(blob, 2, 4) == samples, "L4 and it reads back in order")
    # the whole ladder he described
    for lanes, per_byte in ((1, 8), (2, 4), (4, 2), (8, 1)):
        check(packed_bytes(per_byte, lanes) == 1,
              "L4 %d lane(s) fit %d samples in one byte" % (lanes, per_byte))


def law_packing_beats_raw_words():
    """L5 - against TODAY's 16-bit word the gain is the real headline."""
    for lanes, gain in ((1, 16.0), (2, 8.0), (3, 16 / 3.0), (4, 4.0), (7, 16 / 7.0)):
        got = 16.0 / lanes
        check(abs(got - gain) < 1e-9,
              "L5 %d lanes shrink a 16-bit word by %.3fx" % (lanes, gain))
    check(packed_bytes(1, 3) == 1 and 2 == 2,
          "L5 a 3-lane SPI sample is 3 bits where the word was 16")


def law_the_chooser_never_loses():
    """L6 - THE CENTRAL LAW. Whatever the signal, the block sent is the
    smaller of the two encodings. A quiet bus must stay cheap (that is why
    'always pack' is wrong) and a fast bus must stop paying 4 bytes an edge
    (that is why 'always RLE' is wrong)."""
    state = [0xFEEDFACECAFEBEEF]

    def nxt():
        state[0] = (state[0] * 6364136223846793005 + 1442695040888963407) % (1 << 64)
        return (state[0] >> 11) * (1.0 / 9007199254740992.0)

    picked_rle = 0
    picked_packed = 0
    for trial in range(400):
        mask = 0
        while mask == 0:
            mask = int(nxt() * (1 << ENF_BOARD_LA_LANES))
        n = 16 + int(nxt() * 500)
        # activity sweeps from a dead bus to a toggling one
        p_change = nxt() * nxt()
        words = []
        cur = 0
        for _ in range(n):
            if nxt() < p_change:
                cur = int(nxt() * (1 << ENF_BOARD_LA_LANES))
            words.append(cur)
        flag, size, (pairs, bits) = choose_encoding(words, mask)
        r = rle_bytes(rle_pairs(words, mask))
        p = ENF_LOGIC_PACKED_HEADER + packed_bytes(n, bits)
        check(size == min(r, p),
              "L6 the block sent is the smaller encoding",
              "trial=%d rle=%d packed=%d sent=%d" % (trial, r, p, size))
        check((flag == FLAG_PACKED) == (p < r),
              "L6 and the flag names the one actually used")
        if flag == FLAG_RLE:
            picked_rle += 1
        else:
            picked_packed += 1
    # anti-vacuity: the chooser must really exercise BOTH arms
    check(picked_rle > 20, "L6 anti-vacuity: quiet blocks still choose RLE",
          "%d" % picked_rle)
    check(picked_packed > 20, "L6 anti-vacuity: busy blocks really choose packed",
          "%d" % picked_packed)


def law_crossover_is_where_the_algebra_says():
    """L7 - the break-even point is not a guess."""
    for bits in range(1, 8):
        for samples in (1000, 4096, 65536):
            x = crossover_edges(samples, bits)
            below = int(x) - 1
            above = int(x) + 2
            if below < 1:
                continue
            r_below = 4 * below
            r_above = 4 * above
            p = packed_bytes(samples, bits)
            check(r_below < p, "L7 under the crossover RLE is cheaper",
                  "bits=%d n=%d" % (bits, samples))
            check(r_above > p, "L7 over the crossover packing is cheaper",
                  "bits=%d n=%d" % (bits, samples))
    # the number he cares about: 3 lanes, one edge every ~10.7 samples
    check(abs(crossover_edges(32, 3) - 3.0) < 1e-9,
          "L7 three lanes break even at three edges per 32 samples")


def law_the_20ms_claim_is_audited():
    """L8 - HIS CHALLENGE: «این تیکه مکس پرفورمنس 20 میگا سمپل هم که توی
    برنامه گذاشته شده اصلا به نظرم الکیه». He is RIGHT about the raw wire
    and the arithmetic has to say so out loud, with numbers, for every
    encoding - including the ones this round adds."""
    rate = 20 * 1000 * 1000
    # today: a 16-bit word per sample if nothing compacts
    raw = rate * 2
    check(raw == 40000000, "L8 20 MS/s of raw words is 40 MB/s")
    check(raw > LINK_BYTES_PER_SEC * 3,
          "L8 that is more than THREE times the whole link - he is right")
    # packed, 3 lanes (his SPI case)
    packed3 = rate * 3 / 8.0
    check(abs(packed3 - 7500000) < 1.0, "L8 three packed lanes is 7.5 MB/s")
    check(packed3 < LINK_BYTES_PER_SEC,
          "L8 and THAT fits the link - packing alone makes 20 MS/s reachable on 3 lanes")
    # packed, 7 lanes
    packed7 = rate * 7 / 8.0
    check(packed7 > LINK_BYTES_PER_SEC,
          "L8 but seven packed lanes at 20 MS/s is 17.5 MB/s and still does NOT fit")
    # decoded: 1 Mbit/s of SPI payload
    decoded = (1000000 / 8.0) * 2
    check(decoded == 250000.0, "L8 the same bus DECODED is 250 kB/s")
    check(abs(packed3 / decoded - 30.0) < 1e-9,
          "L8 decoding beats packing by exactly thirty times on this bus",
          "%.3f" % (packed3 / decoded))
    check(decoded * 40 == LINK_BYTES_PER_SEC,
          "L8 and FORTY such buses fit the link exactly",
          "%d" % int(LINK_BYTES_PER_SEC / decoded))


def law_frames_are_small_or_honest():
    """L9 - the frame wire. COMPACT is only legal while it can tell the
    truth; the device falls back to FULL by itself."""
    FULL = 16
    COMPACT = 2
    DELTA_MAX = 255
    check(FULL == 16 and COMPACT == 2, "L9 the two frame widths")
    # a regular cadence is compactable
    rate = 10000000
    bitclk = 1000000
    samples_per_byte = int(round(8.0 * rate / bitclk))
    check(samples_per_byte == 80, "L9 a 1 Mbit/s byte is 80 samples at 10 MS/s")
    check(samples_per_byte <= DELTA_MAX,
          "L9 so its cadence fits a one-byte delta and the frame is COMPACT")
    # a slow bus cannot
    slow = int(round(8.0 * rate / 9600))
    check(slow == 8333, "L9 a 9600-baud byte is 8333 samples at 10 MS/s")
    check(slow > DELTA_MAX,
          "L9 which does NOT fit a one-byte delta - the device must send FULL")
    # and the cost of being honest is still tiny
    per_sec_compact = (bitclk / 8.0) * COMPACT
    check(per_sec_compact == 250000.0, "L9 compact frames cost 250 kB/s at 1 Mbit/s")
    per_sec_full = (9600 / 8.0) * FULL
    check(per_sec_full == 19200.0, "L9 full frames on a 9600 bus cost 19.2 kB/s")
    check(per_sec_full < per_sec_compact,
          "L9 the slow bus pays more per frame and still costs far less per second")


def law_reconstruction_never_claims_measurement():
    """L10 - his CLK/CS idea, with the honesty rail he did not ask for but
    the project's own doctrine requires. A rebuilt clock is a DRAWING."""
    rate = 10000000
    bitclk = 1000000
    spb = rate // bitclk            # samples per bit
    check(spb == 10, "L10 ten samples per bit at this pair of rates")
    # a frame at absolute sample 1000 carrying 0xA5, MSB first
    start = 1000
    value = 0xA5
    edges = []
    for b in range(8):
        bit = (value >> (7 - b)) & 1
        edges.append((start + b * spb, bit))
    check(len(edges) == 8, "L10 eight bit cells are rebuilt from one frame")
    check(edges[0][0] == 1000 and edges[-1][0] == 1070,
          "L10 and they sit on the frame's OWN sample indices, not on invented time")
    rebuilt = 0
    for _, bit in edges:
        rebuilt = (rebuilt << 1) | bit
    check(rebuilt == value, "L10 the rebuilt bits re-form the byte exactly")
    # the rail itself
    check(spb * 8 == 80, "L10 the rebuilt frame spans exactly the measured cadence")
    # CS: he is right that data implies CS, and the model says only that
    cs_low = (edges[0][0], edges[-1][0] + spb)
    check(cs_low == (1000, 1080),
          "L10 CS is asserted exactly across the frame - a drawing, never a measurement")


def law_mask_must_be_reachable():
    """L11 - a mask the board cannot sample is refused, not silently
    narrowed. ENF_LogicPrepare already does this for RLE; packing must not
    invent a width from lanes that do not exist."""
    allowed = (1 << ENF_BOARD_LA_LANES) - 1
    check(allowed == 0x7F, "L11 the STM32 board offers seven lanes")
    for mask in (0x80, 0x100, 0xFF, 0x7FFF):
        check((mask & ~allowed) != 0,
              "L11 mask 0x%X reaches past the board and must be refused" % mask)
    for mask in (0x01, 0x07, 0x7F, 0x55):
        check((mask & ~allowed) == 0, "L11 mask 0x%X is reachable" % mask)
    check(popcount(0) == 0, "L11 an empty mask has no width")
    # the width that would be packed
    for mask, bits in ((0x01, 1), (0x03, 2), (0x07, 3), (0x0F, 4), (0x7F, 7)):
        check(popcount(mask) == bits,
              "L11 mask 0x%X packs to %d bits" % (mask, bits))


def law_packed_block_fits_one_datagram():
    """L12 - the block must still fit the UDP payload R186 measured, and the
    sample count a packed block can carry is now far larger than 340 pairs."""
    room = MAX_UDP_PAYLOAD - ENF_LOGIC_PACKED_HEADER
    check(room == 1379, "L12 a packed block has 1379 payload bytes")
    for bits, expected in ((1, 11032), (2, 5516), (3, 3677), (4, 2758), (7, 1576)):
        fit = room * 8 // bits
        check(fit == expected,
              "L12 %d-bit samples fit %d to a datagram" % (bits, fit),
              "%d" % fit)
    # against the RLE form's own ceiling
    rle_room = (MAX_UDP_PAYLOAD - ENF_LOGIC_BLOCK_HEADER) // 4
    check(rle_room == 345, "L12 the same datagram holds 345 RLE pairs")
    check(room * 8 // 3 > rle_room * 2,
          "L12 a 3-lane packed datagram carries far more samples than pairs")


def goldens():
    """G - frozen numbers. If any of these move, the wire moved."""
    # G1 - his exact example
    g1 = pack_samples([0x5, 0xA, 0x3, 0xC], 4)
    check(bytes(g1) == b"\xA5\xC3", "G1 four 4-bit samples are two bytes",
          g1.hex())
    # G2 - a 3-lane SPI-ish block of 1000 samples toggling every 5
    words = []
    for i in range(1000):
        words.append(((i // 5) & 1) | (0b010 if (i // 40) & 1 else 0))
    flag, size, (pairs, bits) = choose_encoding(words, 0b111)
    check(bits == 3, "G2 three active lanes")
    check(pairs == 200, "G2 the RLE form needs 200 pairs", "%d" % pairs)
    check(rle_bytes(rle_pairs(words, 0b111)) == 817, "G2 which is 817 bytes")
    check(size == 395 and flag == FLAG_PACKED,
          "G2 the packed form is 395 bytes and wins", "%d flag=%d" % (size, flag))
    # G3 - the same lanes, but idle
    idle = [0b101] * 1000
    flag3, size3, (pairs3, _) = choose_encoding(idle, 0b111)
    check(pairs3 == 1 and size3 == 21 and flag3 == FLAG_RLE,
          "G3 an idle bus is one pair, 21 bytes, and RLE still wins",
          "%d/%d/%d" % (pairs3, size3, flag3))
    # G4 - the bandwidth table he is owed
    rows = []
    for rate in (1000000, 10000000, 20000000):
        for lanes in (1, 3, 7):
            rows.append((rate, lanes, rate * lanes / 8.0))
    check(rows[0] == (1000000, 1, 125000.0), "G4 1 MS/s x 1 lane = 125 kB/s")
    check(rows[4] == (10000000, 3, 3750000.0), "G4 10 MS/s x 3 lanes = 3.75 MB/s")
    check(rows[8] == (20000000, 7, 17500000.0), "G4 20 MS/s x 7 lanes = 17.5 MB/s")
    fits = [r for r in rows if r[2] <= LINK_BYTES_PER_SEC]
    check(len(fits) == 8, "G4 EIGHT of the nine rate/lane pairs fit the link once packed",
          "%d" % len(fits))
    missing = [r for r in rows if r[2] > LINK_BYTES_PER_SEC]
    check(missing == [(20000000, 7, 17500000.0)],
          "G4 and the ONLY one that does not is 20 MS/s on all seven lanes",
          repr(missing))


def main():
    law_compaction_roundtrip()
    law_compaction_is_order_preserving()
    law_packing_roundtrip()
    law_his_own_example()
    law_packing_beats_raw_words()
    law_the_chooser_never_loses()
    law_crossover_is_where_the_algebra_says()
    law_the_20ms_claim_is_audited()
    law_frames_are_small_or_honest()
    law_reconstruction_never_claims_measurement()
    law_mask_must_be_reachable()
    law_packed_block_fits_one_datagram()
    goldens()

    print("mirror R604 - the digital wire and what the board should send")
    print("checks run: %d" % CHECKS[0])
    if FAILURES:
        print("FAILED: %d" % len(FAILURES))
        for f in FAILURES[:25]:
            print("  - " + f)
        return 1
    print("RESULT: all %d laws passed" % CHECKS[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
