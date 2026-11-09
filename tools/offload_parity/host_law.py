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
