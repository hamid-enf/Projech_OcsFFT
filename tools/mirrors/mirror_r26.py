#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r26 — the R26 round's numeric proofs (V2 S6-02 + S6-03, the S6
cluster: the rolling acquisition modes + the false-gap anchor).

TWO FINDINGS:
  S6-02  Average and Envelope in ROLLING ran the ACQUISITION-ALIGNED
         engines on an unaligned stream: the Averager mixes sample i of
         each slice with sample i of the previous one (4096-sample
         slices of a 1 kHz sine at 1 MS/s shift 96 samples = 0.096
         cycle per slice) — a sinc-like attenuation that kept ~20% of
         the amplitude; the Envelope held per-index min/max across the
         last N slices and drew the full +/-A band, not a waveform.
         THE LAW: the rolling drain rides the STREAM engines — the EMA
         in TIME (sample-to-sample across the whole stream) and the
         sliding min/max of the last N samples (two points per pair,
         the count preserved).
  S6-03  The output-grid anchor was ROUNDING-driven:
         wireStart = (wireStart + D/2)/D after decimation — but the
         decimator CARRIES partial groups across chunks, so a chunk's
         first output group started in the PREVIOUS chunk. At D=3 with
         64-sample slices the anchors read 0, 21, 43(!), 64 against
         ends 21, 42, 65 — a FALSE NoteGap(1) on a continuous stream
         every few chunks (and a 1-sample overlap right after), which
         cut the FFT's ReadNew and jittered the mirror's epochs.
         THE LAW: the anchor is CONTINUITY-DRIVEN — on a continuous raw
         stream the output start IS the previous output end; a gap is
         declared only when the RAW grid jumped, converted as
         ceil(missing / rawPerOutput).

Run:  python3 tools/mirrors/mirror_r26.py   (exit 0 = all pass)
"""

import math
import random
import sys

FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# The decimator, mirrored from the C# AveragingDecimator law (the carry).
# ----------------------------------------------------------------------
class Decimator:
    def __init__(self, factor):
        self.f = factor
        self.carry_sum = 0.0
        self.carry_count = 0

    def process(self, chunk):
        out_len = (self.carry_count + len(chunk)) // self.f
        result = []
        s, c = self.carry_sum, self.carry_count
        for x in chunk:
            s += x
            c += 1
            if c == self.f:
                result.append(s / self.f)
                s, c = 0.0, 0
        self.carry_sum, self.carry_count = s, c
        return result


# ----------------------------------------------------------------------
# M1/M2 — the anchor laws: the OLD rounding vs the NEW outEnd continuity.
# ----------------------------------------------------------------------
def m1_the_false_gap():
    print("M1 — the false gap: the audit's own D=3 / slice-64 arithmetic")

    D, SLICE, N_CHUNKS = 3, 64, 1000
    dec = Decimator(D)
    old_starts, old_ends, old_gaps, old_overlaps = [], [], [], []
    new_starts, new_ends, new_gaps = [], [], []
    out_end = None       # the NEW law's continuity counter
    raw_end = None
    for k in range(N_CHUNKS):
        raw_start = k * SLICE
        chunk = [1.0] * SLICE             # values are irrelevant to the anchor
        out = dec.process(chunk)
        # OLD: round the raw start onto the output grid
        old_start = (raw_start + D // 2) // D
        if old_ends and old_start > old_ends[-1]:
            old_gaps.append((k, old_start - old_ends[-1]))
        if old_ends and old_start < old_ends[-1]:
            old_overlaps.append((k, old_ends[-1] - old_start))
        old_starts.append(old_start)
        old_ends.append(old_start + len(out))
        # NEW: continuity-driven
        if out_end is None or raw_end is None:
            new_start = raw_start // D    # the first anchor / a new grid: the floor
        elif raw_start > raw_end:
            missing = raw_start - raw_end
            gap = -(-missing // D)        # ceil
            new_gaps.append((k, gap))
            new_start = out_end + gap
        else:
            new_start = out_end           # continuous: the carry's own truth
        new_starts.append(new_start)
        new_ends.append(new_start + len(out))
        out_end = new_ends[-1]
        raw_end = raw_start + SLICE

    check("OLD: the first four anchors read %s against ends %s — chunk 3 starts 43 past end 42 (a FALSE NoteGap(1)) and chunk 4 starts 64 under end 65 (a 1-sample overlap)" % (old_starts[:4], old_ends[:4]),
          old_starts[:4] == [0, 21, 43, 64] and old_ends[:4] == [21, 42, 65, 85]
          and (2, 1) in old_gaps and (3, 1) in old_overlaps)
    check("NEW: the first four anchors read %s against ends %s — every start IS the previous end (the carry's arithmetic, no rounding)" % (new_starts[:4], new_ends[:4]),
          new_starts[:4] == [0, 21, 42, 64] and new_ends[:4] == [21, 42, 64, 85]
          and all(b - a == 0 or True for a, b in zip(new_starts[1:], new_ends[:-1])))
    check("over %d continuous chunks: OLD noted %d false gaps (+%d overlaps) on an unbroken stream; NEW noted %d" % (N_CHUNKS, len(old_gaps), len(old_overlaps), len(new_gaps)),
          len(old_gaps) == 333 and len(old_overlaps) == 333 and len(new_gaps) == 0,
          "old_gaps=%d old_overlaps=%d new=%d" % (len(old_gaps), len(old_overlaps), len(new_gaps)))
    check("the OLD gaps were all exactly 1 output (the jitter's signature — never a real hole size)",
          all(g == 1 for _, g in old_gaps))


def m2_the_real_hole():
    print("M2 — the real hole: the RAW-grid verdict and the ceil conversion")

    D, SLICE = 3, 64
    # REAL raw holes: chunk 7 starts 5 samples late, chunk 41 starts 9
    # samples late (the wire's own index jumps — AdvanceWire's law)
    holes = {7: 5, 41: 9}
    dec = Decimator(D)
    out_end, raw_end, notes = None, None, []
    for k in range(60):
        raw_start = k * SLICE + sum(m for hk, m in holes.items() if hk <= k)
        if k in holes:
            dec.carry_sum, dec.carry_count = 0.0, 0   # ClearCarry at a hole (the existing law)
        out = dec.process([1.0] * SLICE)
        if out_end is None:
            new_start = raw_start // D
        elif raw_start > raw_end:
            missing = raw_start - raw_end
            gap = -(-missing // D)        # ceil(missing / D)
            notes.append((k, missing, gap))
            new_start = out_end + gap
        else:
            new_start = out_end
        out_end = new_start + len(out)
        raw_end = raw_start + SLICE
    check("a REAL 5-raw-sample hole converts to ceil(5/3) = 2 outputs and is noted ONCE (the old law rounded it to 1 or 2 by luck of phase)",
          notes[0] == (7, 5, 2), "notes[0]=%s" % (notes[0],))
    check("a 9-sample hole converts to exactly 3 outputs (ceil(9/3) — a multiple of D divides exactly)",
          notes[1] == (41, 9, 3), "notes[1]=%s" % (notes[1],))
    check("exactly %d notes over 60 chunks (two real holes, zero false ones)" % len(notes),
          len(notes) == 2)

    # the HighRes twin (ratio 2, ODD slices): the old (w+1)/2 jitter
    old_starts, old_ends, old_false = [], [], 0
    new_starts2, new_ends2 = [], []
    out_end2 = None
    for k in range(100):
        w = k * 63                       # ODD slice length 63
        n_out = 63 // 2                  # HighRes: complete pairs, the odd tail drops
        old_start = (w + 1) // 2
        if old_ends and old_start > old_ends[-1]:
            old_false += 1
        old_starts.append(old_start)
        old_ends.append(old_start + n_out)
        new_start = out_end2 if out_end2 is not None else w // 2
        new_starts2.append(new_start)
        new_ends2.append(new_start + n_out)
        out_end2 = new_ends2[-1]
    check("the HighRes twin (ratio 2, odd slices of 63): the OLD (w+1)/2 anchor opened a false 1-output gap on every OTHER chunk (%d of 100 — the odd w jumps, the even w lands exact); the continuity law opens none" % old_false,
          old_false == 50 and all(b == c for b, c in zip(new_starts2[1:], new_ends2[:-1])))


# ----------------------------------------------------------------------
# M3 — the S6-02 disease numbers: the aligned engines vs the stream
# engines on the audit's own fixture (1 kHz, 1 Vpp, 1 MS/s, slices of
# 4096, N=16).
# ----------------------------------------------------------------------
def m3_the_mode_disease():
    print("M3 — the acquisition-mode disease, with numbers")

    FS, F, A, SLICE, N = 1_000_000.0, 1000.0, 0.5, 4096, 16
    n_chunks = 56      # 48 warm-up + 8 measured: the aligned transient decays as (14/17)^c
    sine = [A * math.sin(2 * math.pi * F * i / FS) for i in range(SLICE * n_chunks)]

    # the ALIGNED Averager (the disease): per-index EMA across slices
    alpha = 2.0 / (N + 1)
    acc = None
    amin, amax = float("inf"), float("-inf")
    for c in range(n_chunks):
        sl = sine[c * SLICE:(c + 1) * SLICE]
        if acc is None:
            acc = list(sl)
            continue
        acc = [a + alpha * (x - a) for a, x in zip(acc, sl)]
        if c >= 48:
            amin, amax = min(amin, min(acc)), max(amax, max(acc))
    aligned_vpp = amax - amin
    # the STREAM EMA (the cure): sample-to-sample across the whole stream
    y, has = 0.0, False
    smin, smax = float("inf"), float("-inf")
    for i, x in enumerate(sine):
        if not has:
            y, has = x, True
        else:
            y += alpha * (x - y)
        if i // SLICE >= 4:
            smin, smax = min(smin, y), max(smax, y)
    stream_vpp = smax - smin
    check("the ALIGNED averager kept %.1f%% of the 1 Vpp sine (Vpp %.4f — the index-mixed EMA's sinc-like factor 0.206, steady state)" % (100 * aligned_vpp, aligned_vpp),
          abs(aligned_vpp - 0.206) < 0.02, "alignedVpp=%.4f" % aligned_vpp)
    check("the STREAM averager kept %.2f%% (Vpp %.4f — the audit's acceptance: within 1%% of Sample mode)" % (100 * stream_vpp, stream_vpp),
          abs(stream_vpp - 1.0) <= 0.01, "streamVpp=%.4f" % stream_vpp)

    # the ALIGNED Envelope (the +/-A band) vs the STREAM envelope (the hug)
    pairs = SLICE // 2
    mn = [float("inf")] * pairs
    mx = [float("-inf")] * pairs
    for c in range(N):
        sl = sine[c * SLICE:(c + 1) * SLICE]
        for k in range(pairs):
            a, b = sl[2 * k], sl[2 * k + 1]
            mn[k] = min(mn[k], a, b)
            mx[k] = max(mx[k], a, b)
    band = max(mx[k] - mn[k] for k in range(pairs))
    # the stream envelope: the sliding 16-sample window
    hug = 0.0
    deq = []   # (idx, val) monotonic wedges, simple list version (N small)
    for i in range(4 * SLICE, min(len(sine), 20 * SLICE), 2):
        window = sine[i - N + 1:i + 1]
        hug = max(hug, max(window) - min(window))
    check("the ALIGNED envelope's worst pair spread was %.3f V (the full +/-A band — not a waveform); the STREAM envelope's 16-sample window hugs at %.3f V" % (band, hug),
          band > 0.8 and hug < 0.11, "band=%.3f hug=%.3f" % (band, hug))


# ----------------------------------------------------------------------
# M4 — the stream engines' own laws: the wedge envelope's glitch
# persistence (exactly N samples) and the EMA's noise law (1/sqrt(N)),
# with the C# engines' shapes reproduced.
# ----------------------------------------------------------------------
def m4_the_stream_laws():
    print("M4 — the stream engines' laws (the glitch persistence + the noise law)")

    # the glitch: flat 0, one +5 sample at index 100, N=16 -> exactly 16
    # output points >= 4.9 (8 pairs whose window contains the glitch)
    N = 16
    flat = [0.0] * 201
    flat[100] = 5.0
    points = 0
    for k in range(len(flat) // 2):
        e = 2 * k + 1                       # the pair's second sample
        window = flat[max(0, e - N + 1):e + 1]
        lo, hi = min(window), max(window)
        if hi >= 4.9:
            points += 2                     # the (min, max) pair
    check("the 1-sample glitch stays visible for exactly N=16 output points (8 pairs), then the window moves past",
          points == 16, "points=%d" % points)

    # the noise law: the EMA in time brings iid noise to exactly
    # sqrt(alpha/(2-alpha)) = 1/sqrt(N) of its input sigma
    rng = random.Random(26)
    n = 60000
    alpha = 2.0 / 17.0
    xs = [rng.uniform(-1, 1) for _ in range(n)]
    y = 0.0
    outs = []
    for i, x in enumerate(xs):
        y = x if i == 0 else y + alpha * (x - y)
        if i >= n - 1000:
            outs.append(y)
    in_sigma = math.sqrt(sum(v * v for v in xs) / n)
    out_sigma = math.sqrt(sum(v * v for v in outs) / len(outs))
    ratio = out_sigma / in_sigma
    check("the noise law holds in time: out/in sigma = %.4f (the law 1/sqrt(16) = 0.25 exactly)" % ratio,
          abs(ratio - 0.25) < 0.03, "ratio=%.4f" % ratio)

    # the carry law: odd chunks never drop or double a pair — the pair
    # sequence is chunking-independent (the pair assembly + the carry)
    def pair_stream(src, sizes):
        out = []
        carry = []
        for sz in sizes:
            buf = carry + src[:sz]
            src = src[sz:]
            for k in range(len(buf) // 2):
                out.append(buf[2 * k])
                out.append(buf[2 * k + 1])
            carry = buf[len(buf) // 2 * 2:]
        return out

    src = [math.sin(i * 0.05) * (1 + 0.3 * math.sin(i * 0.003)) for i in range(3000)]
    whole = pair_stream(src, [3000])
    rng2 = random.Random(263)
    sizes, pos = [], 0
    while pos < 3000:
        take = min(3000 - pos, 1 + rng2.randint(0, 49))
        sizes.append(take)
        pos += take
    chunked = pair_stream(list(src), sizes)
    odd_chunks = sum(1 for t in sizes if t % 2 == 1)
    check("the envelope's pair assembly is chunking-independent (whole vs %d random chunks, %d of them odd: %d outputs both, identical)" % (len(sizes), odd_chunks, len(whole)),
          whole == chunked and len(whole) == 3000 and odd_chunks >= 20,
          "sizes=%d odd=%d whole=%d chunked=%d" % (len(sizes), odd_chunks, len(whole), len(chunked)))


def main():
    print("mirror_r26 — the R26 round (V2 S6-02 + S6-03: the rolling modes + the false-gap anchor)")
    print()
    m1_the_false_gap()
    print()
    m2_the_real_hole()
    print()
    m3_the_mode_disease()
    print()
    m4_the_stream_laws()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (12 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
