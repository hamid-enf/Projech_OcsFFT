#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r19 — the R19 (V2 audit) round's numeric proofs.

Four independent proofs, each self-verifying, each naming the C# site it
mirrors. Run:  python3 tools/mirrors/mirror_r19.py   (exit 0 = all pass)

  M1  Averager EMA survival (ScopeAcquisition.cs, V2 S3-03):
      the OLD law kept a poisoned index NaN forever; the NEW law skips a
      non-finite input and re-seeds a non-finite accumulator. On finite
      streams the two laws are BIT-IDENTICAL (float64 arithmetic is the
      same expression: acc + alpha*(x - acc)).

  M2  The wire-grid rate law (EnfDevice.EmitFrame, V2 S2-01):
      the frame's SampleRateHz is the EFFECTIVE stream per transfer mode
      (EnfProtocol.EffectiveSampleRateHz): RAW -> the resolved echo rate,
      MINMAX -> 2*rate/K, AVG/RMS/SUM/SKIP -> rate/K; eff == 0 (a frame
      before any Configure — loopback harnesses) falls back to the
      request rate. The audit's own bench pair: 110 kHz asked -> the
      echo names 109 991.

  M3  The decimated reference axis (OnReferenceFile, V2 S8-01):
      a 5 M-sample 1 kHz capture drawn with stride 500 — the OLD
      header-rate stamp read the tone 500x fast; the NEW fs/stride law
      puts the drawn peaks 1 ms apart, the file's own truth.

  M4  The frozen-rolling axis in HighRes (RedrawFrozenRecord, V2 S7-01):
      the ring holds the ACQUIRED stream (rate/2); the window and the
      axis must ride ringFs. The OLD wire-rate labels drew a 2 ms record
      as 1 ms of data + 1 ms of empty axis; the NEW law spans exactly
      the record.
"""

import math
import sys

FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


def ema_old(acc, x, alpha):
    """The OLD C# law: _accumulator[i] += alpha * (chunk[i] - _accumulator[i])."""
    return acc + alpha * (x - acc)


def ema_new(acc, x, alpha):
    """The NEW C# law (R19): skip non-finite input; re-seed non-finite acc."""
    if math.isnan(x) or math.isinf(x):
        return acc
    if math.isnan(acc) or math.isinf(acc):
        return x
    return acc + alpha * (x - acc)


def m1_averager():
    print("M1 — Averager EMA survival (V2 S3-03)")
    n = 16
    alpha = 2.0 / (n + 1)

    # (a) the OLD law's forever-NaN, reproduced with numbers: one NaN in
    # chunk 3 keeps index 0 NaN through chunk 10.
    acc = 0.5
    chunks = [[0.5] * 4, [0.6] * 4, [float('nan'), 0.6, 0.6, 0.6]] + [[0.6] * 4] * 7
    for c in chunks:
        acc = ema_old(acc, c[0], alpha)
    check("old law keeps the poisoned index NaN forever",
          math.isnan(acc), "acc after 10 chunks = NaN")

    # (b) the NEW law recovers: the NaN is skipped, the accumulator keeps
    # its last finite state and converges back toward the clean signal.
    acc = 0.5
    for c in chunks:
        acc = ema_new(acc, c[0], alpha)
    check("new law skips the non-finite input and stays finite",
          math.isfinite(acc) and abs(acc - 0.6) < 0.05, "acc = %.6f" % acc)

    # (c) a poisoned SEED (non-finite accumulator) re-seeds from the next
    # finite sample instead of staying NaN forever.
    acc = float('nan')
    for x in (0.7, 0.7, 0.7):
        acc = ema_new(acc, x, alpha)
    check("new law re-seeds a non-finite accumulator",
          math.isfinite(acc) and 0.0 < acc <= 0.7, "acc = %.6f" % acc)

    # (d) finite streams: the two laws agree BIT FOR BIT (the new branch
    # is the same expression — the guards are the only new code).
    acc_o = acc_n = 0.123
    mismatch = 0
    for i in range(20000):
        x = 0.5 + 0.4 * math.sin(i * 0.01)  # finite, both regimes
        acc_o = ema_old(acc_o, x, alpha)
        acc_n = ema_new(acc_n, x, alpha)
        if acc_o != acc_n or (math.isnan(acc_o) != math.isnan(acc_n)):
            mismatch += 1
    check("finite streams: old and new laws bit-identical (20000 steps)",
          mismatch == 0, "mismatches = %d" % mismatch)


def effective_rate(rate_hz, transfer_mode, decim_k):
    """EnfProtocol.EffectiveSampleRateHz — the twin of the C# formula."""
    if transfer_mode == 'raw' or decim_k < 1:
        return float(rate_hz)
    if transfer_mode == 'minmax':
        return 2.0 * rate_hz / decim_k
    return float(rate_hz) / decim_k


def m2_wire_rate():
    print("M2 — the wire-grid rate law (EnfDevice.EmitFrame, V2 S2-01)")
    # (a) the per-mode table, straight from the C# formula's own doc law.
    cases = [
        ('raw',    1_000_000, 1, 1_000_000.0),   # RAW: the resolved echo rate
        ('minmax', 1_000_000, 4, 500_000.0),     # both extremes join: 2*rate/K
        ('avg',    1_000_000, 8, 125_000.0),     # one honest mean per window
        ('rms',    1_000_000, 8, 125_000.0),
        ('sum',    1_000_000, 16, 62_500.0),     # the means path (R282g)
        ('skip',   1_000_000, 10, 100_000.0),
    ]
    for mode, rate, k, want in cases:
        got = effective_rate(rate, mode, k)
        check("%s K=%d -> %s S/s" % (mode, k, format(int(want), ',d')),
              got == want, "got %s" % format(got, ',.1f'))

    # (b) the ternary's fall-back: eff == 0 (no Configure yet — a loopback
    # harness) keeps the request rate, never a zero stamp.
    eff = 0.0
    request = 48_000.0
    frame_rate = eff if eff > 0 else request
    check("eff == 0 falls back to the request rate",
          frame_rate == 48_000.0, "frame = %s" % frame_rate)

    # (c) the audit's off-ladder pair: 110 kHz asked, the echo names the
    # ladder rung (240 MHz / 2182 = 109 990.83 — the ledger's «109 991»
    # is the rounded display) — the frame now carries the ECHO, the
    # ladder's own truth, not the request.
    div = (240_000_000 * 2 + 110_000) // (2 * 110_000)     # the twin's rounding
    echo = (240_000_000 * 2 + div) // (2 * div)            # integer math, the C# law
    check("110 kHz asked -> the frame carries the echo 109 991, not 110 000",
          echo == 109_991, "div = %d, echo = %d" % (div, echo))


def m3_ref_stride():
    print("M3 — the decimated reference axis (OnReferenceFile, V2 S8-01)")
    fs = 1_000_000.0          # the file's header rate
    total = 5_000_000         # a big capture
    stride = 500              # LoadDecimated's stride for the render cap
    tone_hz = 1000.0

    # The drawn samples: every stride-th file sample.
    drawn_period_samples = (fs / tone_hz) / stride      # 2.0 drawn samples/period

    # OLD law: _refFs = header.SampleRateHz -> each drawn sample labelled 1 us
    old_peak_dt = drawn_period_samples / fs             # 2 us
    # NEW law: _refFs = header.SampleRateHz / stride
    new_peak_dt = drawn_period_samples / (fs / stride)  # 1 ms

    check("old law read the tone %.0fx fast" % stride,
          abs(old_peak_dt - 2e-6) < 1e-12 and abs(old_peak_dt / (1.0 / tone_hz) - 1.0 / stride) < 1e-9,
          "old peak-to-peak = %.1f us" % (old_peak_dt * 1e6))
    check("new law puts the drawn peaks 1 ms apart (the file's truth)",
          abs(new_peak_dt - 1e-3) < 1e-12, "new peak-to-peak = %.3f ms" % (new_peak_dt * 1e3))

    # The window math follows the same law: a 2 ms triggered window over
    # the DRAWN stream is WindowSamples(fs/stride) = 4 drawn samples. The
    # old header-rate stamp asked for 2000 drawn samples — 2000 x 500 us
    # = 1.0 s of the file's time, a 500x window on top of the 500x axis.
    window_s = 2e-3
    new_window = int(window_s * (fs / stride))
    old_window = int(window_s * fs)
    new_window_seconds = new_window / (fs / stride)
    old_window_seconds = old_window * (stride / fs)   # what 2000 DRAWN samples cover
    check("WindowSamples rides fs/stride (a 2 ms window is 4 drawn samples)",
          new_window == 4 and abs(new_window_seconds - 2e-3) < 1e-12,
          "new window = %d drawn samples = %.1f ms" % (new_window, new_window_seconds * 1e3))
    check("the old header-rate window covered 500x the asked span",
          old_window == 2000 and abs(old_window_seconds - 1.0) < 1e-9,
          "old window = %d drawn samples = %.3f s of file time" % (old_window, old_window_seconds))


def m4_frozen_rolling():
    print("M4 — the frozen-rolling axis in HighRes (RedrawFrozenRecord, V2 S7-01)")
    fs_wire = 1_000_000.0
    fs_ring = fs_wire * 0.5        # HighRes halves the acquired stream
    sdiv = 200e-6                  # 200 us/div
    window_s = 10 * sdiv           # 2 ms

    wire_window = int(window_s * fs_wire)    # 2000 samples — the OLD number
    ring_window = int(window_s * fs_ring)    # 1000 samples — the ring's truth
    ring_count = 1000

    # OLD law: take = min(wire_window, ring.Count) = 1000 samples, but the
    # axis spanned window/wire = 2 ms while 1000 samples at 1 us labels =
    # 1 ms of data -> 1 ms of EMPTY axis on the right.
    old_take = min(wire_window, ring_count)
    old_axis_span = wire_window / fs_wire
    old_data_span = old_take / fs_wire
    check("old law: 1 ms of empty axis beside a 2 ms record",
          abs(old_axis_span - 2e-3) < 1e-12 and abs(old_data_span - 1e-3) < 1e-12,
          "axis %.1f ms, data %.1f ms" % (old_axis_span * 1e3, old_data_span * 1e3))

    # NEW law: ringFs everywhere — the window, the labels and the span all
    # ride the ring's own clock: 1000 samples = exactly 2 ms.
    new_take = min(ring_window, ring_count)
    new_axis_span = ring_window / fs_ring
    new_data_span = new_take / fs_ring
    check("new law: the axis spans exactly the record",
          new_take == 1000 and abs(new_axis_span - 2e-3) < 1e-12
          and abs(new_data_span - 2e-3) < 1e-12,
          "axis %.1f ms == data %.1f ms" % (new_axis_span * 1e3, new_data_span * 1e3))


def main():
    print("mirror_r19 — the R19 round's numeric proofs (V2 audit)\n")
    m1_averager()
    print()
    m2_wire_rate()
    print()
    m3_ref_stride()
    print()
    m4_frozen_rolling()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (15 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
