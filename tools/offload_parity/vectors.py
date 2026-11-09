# -*- coding: utf-8 -*-
"""vectors.py — R656: waveforms both engines get, built on an exact timebase.

The first draft of this file built each bit as ``[level] * round(spb)``
and accumulated 0.17 samples of error per bit; by the 90th bit of a LIN
frame the waveform had walked 15 samples away from the decoders' own
arithmetic and BOTH engines "failed". The bug was in the generator.

So: a waveform is a list of (level, bit_count) spans in BIT time; the
sampler converts bit time to sample time once, with no accumulation. A
generator that drifts makes every parity verdict meaningless, which is
why ``selftest`` below asserts a round trip before any comparison runs.
"""

import math


def sample_spans(spans, samples_per_bit, idle=1):
    """(level, bits) spans in bit time -> one level per sample."""
    edges = []
    t = 0.0
    for level, nbits in spans:
        edges.append((t, level))
        t += nbits
    total = t
    n = int(math.ceil(total * samples_per_bit))
    out = [idle] * n
    k = 0
    for i in range(n):
        bt = i / float(samples_per_bit)
        while k + 1 < len(edges) and edges[k + 1][0] <= bt:
            k += 1
        out[i] = edges[k][1]
    return out


def to_words(levels, lane):
    """Put one lane's levels into LA words."""
    bit = 1 << lane
    return [(bit if v else 0) for v in levels]


def merge(words_a, words_b):
    n = max(len(words_a), len(words_b))
    out = []
    for i in range(n):
        a = words_a[i] if i < len(words_a) else 0
        b = words_b[i] if i < len(words_b) else 0
        out.append(a | b)
    return out


# ---------------------------------------------------------------------------
# UART / LIN
# ---------------------------------------------------------------------------

def uart_spans(values, data_bits=8, stop_bits=1, idle_before=4, idle_after=4):
    spans = [(1, idle_before)]
    for v in values:
        spans.append((0, 1))
        for k in range(data_bits):
            spans.append(((v >> k) & 1, 1))
        spans.append((1, stop_bits))
    spans.append((1, idle_after))
    return spans


def uart_wave(values, samples_per_bit, lane=0, **kw):
    return to_words(sample_spans(uart_spans(values, **kw), samples_per_bit), lane)


def lin_protected_id(fid):
    p0 = ((fid >> 0) & 1) ^ ((fid >> 1) & 1) ^ ((fid >> 2) & 1) ^ ((fid >> 4) & 1)
    p1 = 1 ^ (((fid >> 1) & 1) ^ ((fid >> 3) & 1) ^ ((fid >> 4) & 1)
              ^ ((fid >> 5) & 1))
    return (fid & 0x3F) | (p0 << 6) | (p1 << 7)


def lin_checksum(enhanced, pid, data):
    s = pid if enhanced else 0
    for d in data:
        s += d
        if s > 0xFF:
            s = (s & 0xFF) + 1
    return (~s) & 0xFF


def lin_spans(fid, data, enhanced=False, break_bits=13, idle_bits=10):
    pid = lin_protected_id(fid)
    csum = lin_checksum(enhanced, pid, data)
    spans = [(1, idle_bits), (0, break_bits), (1, 1)]
    for v in [0x55, pid] + list(data) + [csum]:
        spans.append((0, 1))
        for k in range(8):
            spans.append(((v >> k) & 1, 1))
        spans.append((1, 1))
    spans.append((1, idle_bits))
    return spans, pid, csum


def lin_wave(fid, data, samples_per_bit, lane=0, **kw):
    spans, pid, csum = lin_spans(fid, data, **kw)
    return to_words(sample_spans(spans, samples_per_bit), lane), pid, csum


def glitch(words, index, lane):
    """Flip one sample of one lane — the smallest disturbance a real probe
    produces, and the one a majority vote is supposed to absorb."""
    out = list(words)
    out[index] ^= (1 << lane)
    return out


# ---------------------------------------------------------------------------
# The generator polices itself before anything trusts it.
# ---------------------------------------------------------------------------

def selftest():
    """Round-trip: a waveform built here, read back by an independent
    reading of the same spans, must return the bytes that went in."""
    problems = []
    for spb in (4.0, 8.68, 10.0, 16.0, 104.1666):
        values = [0x00, 0x55, 0xAA, 0xFF, 0x41, 0x7F]
        w = uart_wave(values, spb, lane=2)
        from host_law import uart_host
        got = [f["value"] for f in uart_host(w, 2, spb)]
        if got != values:
            problems.append("uart spb=%.4f: built %s, read back %s"
                            % (spb, values, got))
    spans, pid, csum = lin_spans(0x14, [0x11, 0x22, 0x33, 0x44])
    bits_total = sum(n for _, n in spans)
    want = 10 + 13 + 1 + 7 * 10 + 10
    if bits_total != want:
        problems.append("lin frame is %d bit times, the protocol says %d"
                        % (bits_total, want))
    if pid != 0x14:
        problems.append("protected id of 0x14 should be 0x14, got 0x%02X" % pid)
    return problems


if __name__ == "__main__":
    import sys
    probs = selftest()
    for p in probs:
        print("GENERATOR FAIL: " + p)
    print("vectors selftest: %s" % ("clean" if not probs else "%d problems" % len(probs)))
    sys.exit(1 if probs else 0)
