# -*- coding: utf-8 -*-
"""host_law.py — R656: the HOST decoders' law, written once, executably.

This is the "مرجع مشترک" (shared reference) B-8 asks for. It is not a
third decoder invented for the test: every function here is transcribed
from the shipped C# and names the file and the rule it came from, so a
drift between this file and the C# is a drift a reader can see.

Why a transcription and not the real thing: there is no .NET in this
sandbox, so the C# cannot be executed. The firmware C CAN be (gcc), and
is — by parity_driver.c, which links the real translation unit. So the
chain this round can actually prove is:

    firmware C  ==(executed, both sides)==  this reference
    this reference  ==(source law, read)==  the C# decoders

The second link is verified by mirror_r656_offload_parity.py reading the
C# and asserting the constants and the branch structure match. That is
weaker than execution and is NEVER described as equality in the product.

Everything here works on a list of lane words (uint16, one per sample),
the same thing the board feeds its engines, so neither side gets an
input the other could not have had.
"""

import math


# ---------------------------------------------------------------------------
# UART — OcsFFT.Core/Signals/Decoders/UartBytes.cs :: ExtractCore
# ---------------------------------------------------------------------------

def uart_host(words, lane, samples_per_bit, data_bits=8, stop_bits=1,
              parity="none"):
    """The host's UART byte extractor.

    Three rules the board does NOT have, each with the C# line that owns it:

      * vote margin (R105): ``voteD = floor(spb/4)`` samples either side of
        the nominal bit centre, majority wins. The board reads ONE sample.
      * start-bit revalidation: the centre of the start bit must still be
        low or the falling edge was a glitch and is skipped.
      * resume at ``floor(frameEnd)`` — a whole frame is consumed even when
        the stop bit was wrong.
    """
    spb = float(samples_per_bit)
    if spb < 2.0:
        return []
    vote_d = int(math.floor(spb / 4.0))
    n = len(words)
    mask = 1 << lane

    def lvl(i):
        return 1 if (0 <= i < n and (words[i] & mask)) else 1 if i >= n else 0

    def level(i):
        if i < 0 or i >= n:
            return 1
        return 1 if (words[i] & mask) else 0

    def sample(idx):
        if vote_d <= 0:
            return level(idx)
        ones = 0
        tot = 0
        for d in range(-vote_d, vote_d + 1):
            j = idx + d
            if 0 <= j < n:
                ones += level(j)
                tot += 1
        return 1 if ones * 2 > tot else 0

    has_parity = parity != "none"
    out = []
    s = 1
    while s < n:
        if level(s - 1) != 1 or level(s) != 0:
            s += 1
            continue
        start = s
        centre = int(math.floor(start + 0.5 * spb + 0.5))
        if centre >= n:
            break
        if level(centre) != 0:          # glitch, not a start bit
            s += 1
            continue
        value = 0
        incomplete = False
        for k in range(data_bits):
            idx = int(math.floor(start + (1.5 + k) * spb + 0.5))
            if idx >= n:
                incomplete = True
                break
            if sample(idx) == 1:
                value |= 1 << k
        if incomplete:
            break
        if has_parity:
            pidx = int(math.floor(start + (1.5 + data_bits) * spb + 0.5))
            if pidx >= n:
                break
        base = 1.5 + data_bits + (1 if has_parity else 0)
        stop_high = True
        complete = True
        for j in range(stop_bits):
            sidx = int(math.floor(start + (base + j) * spb + 0.5))
            if sidx >= n:
                complete = False
                break
            if sample(sidx) != 1:
                stop_high = False
        if not complete:
            break
        end = start + (1 + data_bits + (1 if has_parity else 0) + stop_bits) * spb
        out.append({"start": start, "value": value, "framing": not stop_high})
        ns = int(math.floor(end))
        s = ns if ns > start else start + 1
    return out


# ---------------------------------------------------------------------------
# The board's law, stated here so the DIFFERENCE is in one readable place.
# Transcribed from firmware/enf/enf_logic_decode.c :: uart_feed.
# ---------------------------------------------------------------------------

Q16 = 65536


def uart_board_model(words, lane, cell_q16, bits=8):
    """What enf_logic_decode.c's uart_feed does, in Python.

    Used only to explain a divergence in words; the NUMBERS in the parity
    report always come from the compiled C through parity_driver, never
    from this model. (R655's lesson: a model that disagrees with the thing
    it models is the more likely to be wrong, so it is never the witness.)
    """
    n = len(words)
    mask = 1 << lane
    out = []
    have_prev = False
    prev = 1
    state = 0
    rx_start = 0
    at_q16 = 0
    next_q16 = 0
    rx_bits = 0
    value = 0
    for i in range(n):
        rx = 1 if (words[i] & mask) else 0
        if not have_prev:
            prev = rx
            have_prev = True
            continue
        if state == 0:
            if prev and not rx:
                state = 1
                rx_start = i
                at_q16 = 0
                next_q16 = cell_q16 + (cell_q16 >> 1)
                rx_bits = 0
                value = 0
            prev = rx
            continue
        prev = rx
        at_q16 += Q16
        if at_q16 < next_q16:
            continue
        if rx_bits < bits:
            value |= rx << rx_bits
            rx_bits += 1
            next_q16 += cell_q16
            continue
        out.append({"start": rx_start, "value": value, "framing": rx == 0})
        state = 0
    return out


def spi_host(words, clk_lane=0, mosi_lane=1, cs_lane=2, cs_active=0,
             cpol=0, cpha=0, bits=8, msb_first=True):
    """The PC's SPI law (SpiDecoder.cs), restricted to the core both engines
    implement: no seams, CS mapped, one data direction.

    The edge algebra below is transcribed literally from SpiDecoder.cs:

        leading  = cpol == 0 ? rising : falling
        trailing = cpol == 0 ? falling : rising
        sampleEdge = cpha == 0 ? leading : trailing

    and the deselect branch is SpiDecoder.cs's stated law (R104, line 599):
    "deselection resets the partial AT THE SAMPLE". The partial word is
    dropped, with no row and no warning. The firmware's spi_feed does the
    opposite on purpose. This function reproduces the PC, not the truth.
    """
    def lvl(w, lane):
        return (w >> lane) & 1

    out = []
    bit_count = 0
    value = 0
    start = 0
    for i in range(1, len(words)):
        prev = lvl(words[i - 1], clk_lane)
        cur = lvl(words[i], clk_lane)
        rising = (prev == 0 and cur == 1)
        falling = (prev == 1 and cur == 0)
        leading = rising if cpol == 0 else falling
        trailing = falling if cpol == 0 else rising
        sample_edge = leading if cpha == 0 else trailing

        if cs_lane is not None and lvl(words[i], cs_lane) != cs_active:
            bit_count = 0          # THE LAW: drop the partial
            value = 0
            continue
        if not sample_edge:
            continue

        bit = lvl(words[i], mosi_lane)
        if bit_count == 0:
            start = i
        if msb_first:
            value = (value << 1) | bit
        else:
            value |= bit << bit_count
        bit_count += 1
        if bit_count == bits:
            out.append({"start": start, "value": value})
            bit_count = 0
            value = 0
    return out


def logic_expand(pairs, samples):
    """The PC's LogicBlock.Expand(), transcribed literally.

    Run-length pairs are (index, word). The tail deliberately keeps the
    last pair's level: "a partial block is the port's honest cut, not
    missing data". This function reproduces the PC, not the truth.
    """
    words = [0] * samples
    if not pairs:
        return words
    at = 0
    value = pairs[0][1]
    for p in range(len(pairs)):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else samples
        if until > samples:
            until = samples
        value = pairs[p][1]
        for i in range(at, until):
            words[i] = value
        at = until
        if at >= samples:
            break
    for i in range(at, samples):
        words[i] = value
    return words


# ---------------------------------------------------------------------------
# I2C — OcsFFT.Core/Signals/Decoders/I2cBytes.cs  (R658/R659)
# ---------------------------------------------------------------------------
# A transcription of I2cBytes.Extract, which is the SHARED engine behind
# both I2cDecoder and SmbusDecoder ("the one-truth rule"). The parity
# harness feeds one continuous segment, so the seam machinery collapses
# to segment_start = 0 and segment_end = n; everything else is the
# shipped law verbatim, including the two guards the comments name:
#
#   R105 THE RACE MARGIN  — a START/STOP fires only when the clock is
#   PAUSED around the change (SCL high across the transition AND high
#   two samples before, or still high two samples after). Without it a
#   data change that settles just after the SCL rise raises a fake
#   condition and kills the whole transaction.
#
#   R115 THE SETTLED BIT  — the bit is the level of the LAST constant SDA
#   run inside the high phase, not the level at the rising edge. R115
#   records a held-from-rise window reading 0x0F as an '0x03 R' address.
#
# Returned items are normalised to the board's frame vocabulary so the
# two can be compared field by field.

I2C_START = "start"
I2C_RESTART = "restart"
I2C_STOP = "stop"
I2C_BYTE = "byte"


def i2c_host(words, scl_lane=0, sda_lane=1):
    """I2cBytes.Extract over one continuous segment."""
    n = len(words)

    def lvl(lane, i):
        return (words[i] >> lane) & 1

    seg_start, seg_end = 0, n
    items = []
    in_transaction = False
    is_first_byte = False
    bit_count = 0
    value = 0
    first_rise = 0

    i = 1
    while i < n:
        scl_both_high = lvl(scl_lane, i - 1) == 1 and lvl(scl_lane, i) == 1
        sda_falls = lvl(sda_lane, i - 1) == 1 and lvl(sda_lane, i) == 0
        sda_rises = lvl(sda_lane, i - 1) == 0 and lvl(sda_lane, i) == 1
        scl_rises = lvl(scl_lane, i - 1) == 0 and lvl(scl_lane, i) == 1

        scl_paused = scl_both_high and (
            (i >= seg_start + 2 and lvl(scl_lane, i - 2) == 1)
            or (i + 2 < seg_end and lvl(scl_lane, i + 1) == 1
                and lvl(scl_lane, i + 2) == 1))

        if scl_paused and sda_falls:
            items.append({"kind": I2C_RESTART if in_transaction else I2C_START,
                          "value": 0, "addr": False, "ack": False,
                          "start": 0, "cond": i})
            in_transaction = True
            is_first_byte = True
            bit_count = 0
            value = 0
            i += 1
            continue
        if scl_paused and sda_rises:
            items.append({"kind": I2C_STOP, "value": 0, "addr": False,
                          "ack": False, "start": 0, "cond": i})
            in_transaction = False
            bit_count = 0
            value = 0
            i += 1
            continue
        if in_transaction and scl_rises:
            high_end = i
            while high_end + 1 < seg_end and lvl(scl_lane, high_end + 1) == 1:
                high_end += 1
            seg = i
            for j in range(i + 1, high_end + 1):
                if lvl(sda_lane, j) != lvl(sda_lane, j - 1):
                    seg = j
            if high_end == seg_end - 1 and seg > i:
                sample_at = i + (seg - 1 - i) // 2
            else:
                sample_at = seg + (high_end - seg) // 2
            bit = lvl(sda_lane, sample_at)
            if bit_count == 0:
                first_rise = i
            if bit_count == 8:
                items.append({"kind": I2C_BYTE, "value": value,
                              "addr": is_first_byte, "ack": bit == 0,
                              "start": first_rise, "cond": i})
                is_first_byte = False
                bit_count = 0
                value = 0
            else:
                value = ((value << 1) | bit)
                bit_count += 1
        i += 1
    return items
