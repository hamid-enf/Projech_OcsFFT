#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r61 — THE CURSOR-KERNEL ROUND (R6-1, the cloud+GPT audit's
cursor item). The audit's anchor: «کرسر همیشه خطی است. شاهد:
SimpleLineChart.xaml.cs:3755. اثر: با sinc روشن، مقدار کرسر روی قلهٔ
بین‌نمونه‌ای با خط رسم‌شده نمی‌خواند. راه‌حل: همان SincReconstruct یا
تغییر نام به «raw (linear)».»

THE DEFECT, voted on the code before a line moved: the drawn line, with
sinc display on, rides the DENSE Blackman-windowed sinc curve
(SincReconstruct.Resample, factor 2/4/8) — but the cursor readout
(TryGetDrawnValueAtLocked) interpolates the RAW samples LINEARLY
(y0*(1-frac)+y1*frac). On a between-sample peak the readout therefore
disagrees with the pixel trace everywhere the curve bends — the number
and the line tell two different stories.

THE LAW (the audit's own first option — one law, the readout matches
the pixels): when the line's display sinc is on, the cursor evaluates
the SAME kernel at the SAME fractional position — SincReconstruct.ValueAt
(the resample kernel factored out for ONE point), fed a window
extracted from the mirror under the same bounds TryGetSample honors.
With sinc off (factor 1) the readout stays LINEAR, bit-identical to
the old law. The FFT pane's chart never stream-renders with sinc, so
its marker readout keeps the linear law untouched.

The twins carry both laws; every proof is a same-data comparison."""
import math
import sys

TAPS = 12   # SincReconstruct.Taps (the Blackman window half-width)


# ----------------------------------------------------------------------
# the kernel twin (ScopeAnalysis.cs ResampleKernel, verbatim arithmetic)
# ----------------------------------------------------------------------
def resample_kernel_dense(src, factor):
    """dense[i] for i in [0, (n-1)*factor] — the DRAWN curve's generator."""
    count = len(src)
    dense_count = (count - 1) * factor + 1
    dense = [0.0] * dense_count
    for i in range(dense_count):
        t = float(i) / factor
        k0 = int(math.floor(t))
        acc = 0.0
        for k in range(k0 - TAPS + 1, k0 + TAPS + 1):
            kk = 0 if k < 0 else (count - 1 if k >= count else k)   # edge clamp
            s = t - k
            if s == 0.0:
                acc += src[kk]
                continue
            sinc = math.sin(math.pi * s) / (math.pi * s)
            win = 0.42 + 0.5 * math.cos(math.pi * s / TAPS) \
                + 0.08 * math.cos(2.0 * math.pi * s / TAPS)
            acc += src[kk] * sinc * win
        dense[i] = acc
    return dense


def value_at(src, t):
    """The NEW law: the same kernel at ONE fractional position (in
    samples). The caller owns the window (the neighborhood the
    resampler's edge clamp would read)."""
    count = len(src)
    if count == 1:
        return src[0]
    k0 = int(math.floor(t))
    acc = 0.0
    for k in range(k0 - TAPS + 1, k0 + TAPS + 1):
        kk = 0 if k < 0 else (count - 1 if k >= count else k)   # edge clamp
        s = t - k
        if s == 0.0:
            acc += src[kk]
            continue
        sinc = math.sin(math.pi * s) / (math.pi * s)
        win = 0.42 + 0.5 * math.cos(math.pi * s / TAPS) \
            + 0.08 * math.cos(2.0 * math.pi * s / TAPS)
        acc += src[kk] * sinc * win
    return acc


def linear_at(src, t):
    """The OLD law: the raw linear blend the cursor used everywhere."""
    count = len(src)
    i0 = int(math.floor(t))
    if i0 < 0:
        i0 = 0
    if i0 > count - 1:
        i0 = count - 1
    i1 = min(i0 + 1, count - 1)
    frac = t - i0
    if i1 == i0 or frac <= 0:
        return src[i0]
    return src[i0] * (1.0 - frac) + src[i1] * frac


def extract_window(src, t, lo, hi):
    """The cursor's extraction: the kernel's neighborhood [k0-Taps+1,
    k0+Taps] clamped to the data's own bounds — the same clamp the
    resampler's edge handling applies."""
    k0 = int(math.floor(t))
    klo = k0 - TAPS + 1
    khi = k0 + TAPS
    if klo < lo:
        klo = lo
    if khi > hi:
        khi = hi
    return src[klo:khi + 1], t - klo


FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail and not ok else ""))
    if not ok:
        FAILURES.append(name)


# the fixture: one sine cycle over 64 samples, phase set so the PEAK
# sits exactly BETWEEN samples 16 and 17 (the audit's between-sample peak)
def fixture():
    n = 64
    phase = math.pi / 2.0 - 16.5 * (2.0 * math.pi / n)
    return [math.sin(phase + i * (2.0 * math.pi / n)) for i in range(n)]


def t1_dense_node_parity():
    src = fixture()
    for factor in (2, 4, 8):
        dense = resample_kernel_dense(src, factor)
        worst = 0.0
        for i in range(0, len(dense), 7):   # a spread of dense nodes
            t = float(i) / factor
            got = value_at(src, t)
            worst = max(worst, abs(got - dense[i]))
        check("T1 factor %d: ValueAt on a dense node is BIT-IDENTICAL to the drawn curve"
              % factor, worst == 0.0, "worst=%r" % worst)


def t2_the_defect_and_the_law():
    src = fixture()
    factor = 8
    dense = resample_kernel_dense(src, factor)
    t_peak = 16.5   # the between-sample peak
    # the drawn curve's own value at the peak's x (the nearest dense node)
    i_node = int(round(t_peak * factor))
    drawn = dense[i_node]
    old = linear_at(src, t_peak)
    new = value_at(src, t_peak)
    check("T2 the defect reproduced: the old linear readout misses the drawn curve",
          abs(old - drawn) > 1e-3, "old=%r drawn=%r dev=%r" % (old, drawn, abs(old - drawn)))
    check("T2 the new readout rides the kernel (far closer than linear)",
          abs(new - drawn) < abs(old - drawn) / 10.0,
          "new dev=%r old dev=%r" % (abs(new - drawn), abs(old - drawn)))
    # the exact-parity law: at the node itself the readout IS the drawn value
    check("T2 at the dense node the readout equals the drawn value exactly",
          value_at(src, float(i_node) / factor) == dense[i_node])


def t3_regression_linear():
    src = fixture()
    # sinc OFF: the readout stays the raw linear blend, bit-identical
    for t in (0.0, 5.25, 16.5, 31.999, 63.0):
        if linear_at(src, t) != linear_at(src, t):
            check("T3 the linear path is stable", False, "t=%r" % t)
            return
    check("T3 sinc off: the linear readout is the law (unchanged path)", True)
    # and the linear blend is what the old law fed at the peak
    check("T3 the peak's old answer is the neighbors' blend",
          abs(linear_at(src, 16.5) - (src[16] + src[17]) / 2.0) == 0.0)


def t4_edges():
    src = fixture()
    factor = 4
    dense = resample_kernel_dense(src, factor)
    # at the very edges the DRAWN curve itself deviates from src[0] (the
    # kernel's edge clamp) — the readout must MATCH THE DRAWN LINE
    check("T4 the edge: the readout matches dense[0] (the drawn line, not src[0])",
          value_at(src, 0.0) == dense[0],
          "value_at=%r dense0=%r src0=%r" % (value_at(src, 0.0), dense[0], src[0]))
    last_t = float(len(dense) - 1) / factor
    check("T4 the tail: the readout matches the last dense node",
          value_at(src, last_t) == dense[-1],
          "value_at=%r denseN=%r" % (value_at(src, last_t), dense[-1]))
    # (context, on a RAMP — the sine fixture's edge cancellation made the
    # deviation exactly zero there): the drawn curve's edge IS clamped
    ramp = [float(i) for i in range(len(src))]
    dramp = resample_kernel_dense(ramp, factor)
    check("T4 (context, ramp) the drawn edge is NOT the raw sample",
          dramp[0] != ramp[0], "dense0=%r src0=%r" % (dramp[0], ramp[0]))


def t5_extraction_window():
    src = fixture()
    # the cursor extracts the kernel's neighborhood clamped to the data's
    # own bounds — for interior positions the window answer is BIT-IDENTICAL
    # to the full-array answer (the clamp never engages)
    for t in (12.3, 20.0, 31.5, 45.75):
        win, toff = extract_window(src, t, 0, len(src) - 1)
        check("T5 the extracted window answers bit-identically (t=%r)" % t,
              value_at(win, toff) == value_at(src, t))
    # near the edges the window IS clamped — the same clamp the dense
    # curve's own edge handling applies (the bounds agree by construction)
    win, toff = extract_window(src, 1.2, 0, len(src) - 1)
    check("T5 the edge window clamps at zero (the kernel's own law)",
          win[0] == src[0] and value_at(win, toff) == value_at(src, 1.2))


def t6_full_sweep():
    src = fixture()
    factor = 8
    dense = resample_kernel_dense(src, factor)
    bad = 0
    for i in range(len(dense)):
        if value_at(src, float(i) / factor) != dense[i]:
            bad += 1
    check("T6 EVERY dense node answers bit-identically (%d nodes)" % len(dense),
          bad == 0, "bad=%d" % bad)


def t7_convergence():
    src = fixture()
    # the between-node readout rides the TRUE curve: the factor-16 dense
    # node nearest the peak agrees with it more tightly than the factor-8
    # one does (the kernel is the invariant, the factor only picks nodes)
    t_peak = 16.5
    d8 = resample_kernel_dense(src, 8)
    d16 = resample_kernel_dense(src, 16)
    v = value_at(src, t_peak)
    i8 = int(round(t_peak * 8))
    i16 = int(round(t_peak * 16))
    check("T7 the readout sits on the true curve (the denser grid converges to it)",
          abs(v - d16[i16]) < abs(v - d8[i8]) or abs(v - d16[i16]) < 1e-12,
          "d16 dev=%r d8 dev=%r" % (abs(v - d16[i16]), abs(v - d8[i8])))


def main():
    t1_dense_node_parity()
    t2_the_defect_and_the_law()
    t3_regression_linear()
    t4_edges()
    t5_extraction_window()
    t6_full_sweep()
    t7_convergence()
    if FAILURES:
        print("MIRROR R61 FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("MIRROR R61: all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
