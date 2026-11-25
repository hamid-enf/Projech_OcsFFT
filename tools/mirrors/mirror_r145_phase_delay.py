# -*- coding: utf-8 -*-
# mirror_r145_phase_delay.py — R145 (R282.246): the Delay/Phase
# accuracy law. Bench of R282.245 (the first complete suite run:
# 3260 pass / 2 fail) failed exactly two cards:
#   phase quarter-period:      89.9079205208053   (want 90)
#   phase three-quarter wrap: -89.91659719330727 (want -90)
# This mirror (1) reproduces both bench numbers BIT-EXACTLY from
# the shipped algorithm — the model IS the code — (2) decomposes
# the ~0.025-sample bias by ablation, (3) replays EVERY bench card
# that pins Delay/Phase under the new scoring, (4) derives the
# estimator's accuracy law on a grid, which sets the cards'
# tolerances (the integer-era 1e-9-relative Near() was a demand no
# estimator on finite data can meet), (5) pins the source shapes.
#
# THE BIAS, decomposed: R127's score is a per-lag COVARIANCE
# (global means, divided by the overlap count). As the lag moves
# one step, the overlap window slides over a finite, non-integer-
# period record (the card's b has a 25-sample zero head and 5.75
# periods of signal), so the window ENERGIES E_a(tau), E_b(tau)
# drift almost linearly across the peak's three lags. That tilt
# shifts the parabola's vertex by ~tilt/(2*curvature) = 0.0256
# samples. Local per-overlap means do NOT cure it (0.0274); a
# cosine peak model does NOT cure it (0.0256). Dividing by the
# per-lag energies -- the normalized cross-correlation (Pearson)
# -- cancels the tilt: 0.0009 samples (27x), and is scale- and
# offset-invariant per lag, strengthening S11-01's DC law for
# free. (R58's in-tree note already recorded this covariance
# window-edge residue swamping a sine pair; it worked around it
# with a square fixture. R145 removes the cause.)
import math, sys
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
MM = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/MeasurementMath.cs").read_text(encoding="utf-8-sig")
ST = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

FS_CARD = 100000.0
BENCH_Q, BENCH_TQ = 89.9079205208053, -89.91659719330727

# --------------------------------------------------------------------
# Sequential (C#-order) faithful Delay. mode: shipped | pearson
def delay_seq(a, b, i0, i1, max_lag, fs, mode="shipped"):
    def finite(v): return v == v and abs(v) != math.inf
    if mode == "shipped":
        ma = mb = 0.0; ca = cb = 0
        for i in range(i0, i1 + 1):
            if finite(a[i]): ma += a[i]; ca += 1
            if finite(b[i]): mb += b[i]; cb += 1
        mean_a = ma / ca if ca else 0.0
        mean_b = mb / cb if cb else 0.0
    scores = {}
    best = -math.inf; best_lag = 0
    for lag in range(-max_lag, max_lag + 1):
        pairs = [(a[i], b[i + lag]) for i in range(i0, i1 + 1)
                 if i0 <= i + lag <= i1 and finite(a[i]) and finite(b[i + lag])]
        n = len(pairs)
        if n == 0:
            scores[lag] = -math.inf; continue
        if mode == "shipped":
            s = 0.0
            for va, vb in pairs: s += (va - mean_a) * (vb - mean_b)
            score = s / n
        else:  # pearson: per-overlap means + energy normalization
            pa = pb = 0.0
            for va, vb in pairs: pa += va; pb += vb
            pa /= n; pb /= n
            sab = saa = sbb = 0.0
            for va, vb in pairs:
                da, db = va - pa, vb - pb
                sab += da * db; saa += da * da; sbb += db * db
            den = math.sqrt(saa * sbb)
            score = sab / den if den > 0 else 0.0
        scores[lag] = score
        if score > best or (score == best and abs(lag) < abs(best_lag)):
            best = score; best_lag = lag
    if best == -math.inf: return math.nan
    refined = float(best_lag)
    if -max_lag < best_lag < max_lag:
        ym, y0, yp = scores[best_lag - 1], scores[best_lag], scores[best_lag + 1]
        den = ym - 2.0 * y0 + yp
        if den != 0.0 and abs(ym) != math.inf and abs(yp) != math.inf:
            refined = best_lag + max(-1.0, min(1.0, 0.5 * (ym - yp) / den))
    return refined / fs

def phase_of(delay_s, freq=1000.0):
    ph = delay_s * freq * 360.0
    ph -= 360.0 * math.floor(ph / 360.0)
    return ph - 360.0 if ph > 180.0 else ph

def e14_fixture(delay_samples):
    a = [math.sin(2.0 * math.pi * i / 100.0) for i in range(600)]
    b = [0.0] * 600
    for i in range(delay_samples, 600): b[i] = a[i - delay_samples]
    return a, b

def t_reproduction():
    a, b = e14_fixture(25)
    ph = phase_of(delay_seq(a, b, 0, 599, 50, FS_CARD))
    check("bench quarter-phase reproduced BIT-EXACTLY from the shipped algorithm",
          abs(ph - BENCH_Q) < 1e-12, f"mine={ph:.17g} bench={BENCH_Q}")
    a, b = e14_fixture(75)
    ph = phase_of(delay_seq(a, b, 0, 599, 100, FS_CARD))
    check("bench three-quarter phase reproduced BIT-EXACTLY",
          abs(ph - BENCH_TQ) < 1e-12, f"mine={ph:.17g} bench={BENCH_TQ}")

def t_cards_replay_new():
    # the two failing cards under the NEW scoring (+ the delay card)
    a, b = e14_fixture(25)
    d_new = delay_seq(a, b, 0, 599, 50, FS_CARD, mode="pearson") * FS_CARD
    check("E1.4 delay card under Pearson: |lag-25| <= 0.005 samples (was 0.0256)",
          abs(d_new - 25.0) <= 0.005, f"lag={d_new:.6f}")
    check("E1.4 quarter phase under Pearson within the card law (0.05 deg = 0.01-sample law at 100 spp, rounded)",
          abs(phase_of(d_new / FS_CARD) - 90.0) < 0.05,
          f"phase={phase_of(d_new / FS_CARD):.6f}")
    a, b = e14_fixture(75)
    d_new = delay_seq(a, b, 0, 599, 100, FS_CARD, mode="pearson") * FS_CARD
    check("E1.4 three-quarter phase under Pearson within the law, lag err <= 0.005",
          abs(phase_of(d_new / FS_CARD) + 90.0) < 0.05 and abs(d_new - 75.0) <= 0.005,
          f"lag={d_new:.6f} phase={phase_of(d_new / FS_CARD):.6f}")
    # the flat law: exactly 0
    flat = [5.0] * 50
    check("flat pair reads exactly 0.0 under Pearson (denominator-0 scores tie to lag 0)",
          delay_seq(flat, flat, 0, 49, 10, 1000.0, mode="pearson") == 0.0)
    # all-NaN partner -> NaN
    nan_b = [math.nan] * 600
    s600 = [math.sin(2.0 * math.pi * i / 20.0) for i in range(600)]
    check("all-NaN partner reads NaN under Pearson",
          math.isnan(delay_seq(s600, nan_b, 0, 599, 9, 1000.0, mode="pearson")))

def t_r127_and_s11_replay():
    # R127 card: true 2.4-sample lag at 20 spp, clean + NaN-sprayed
    A = [math.sin(2.0 * math.pi * i / 20.0) for i in range(600)]
    B = [math.sin(2.0 * math.pi * (i - 2.4) / 20.0) for i in range(600)]
    for mode in ("shipped", "pearson"):
        d = delay_seq(A, B, 0, 599, 9, 1000.0, mode=mode) * 1000.0
        check(f"R127 fractional lag ({mode}): |lag-2.4| < 0.02", abs(d - 2.4) < 0.02, f"lag={d:.5f}")
    Bn = list(B)
    for i in range(0, 600, 37): Bn[i] = math.nan
    d = delay_seq(A, Bn, 0, 599, 9, 1000.0, mode="pearson") * 1000.0
    check("R127 NaN-sprayed lag (pearson): |lag-2.4| < 0.1", abs(d - 2.4) < 0.1, f"lag={d:.5f}")
    # S11-01 offset square pair: 25 us at 1 MS/s, card wants |err| <= 1 us
    sA, sB = [], []
    for i in range(2000):
        mA = i % 1000; mB = (i - 25) % 1000
        sA.append(2.15 if 250 <= mA < 750 else 1.15)
        sB.append(2.15 if 250 <= mB < 750 else 1.15)
    d = delay_seq(sA, sB, 0, 1999, 200, 1e6, mode="pearson") * 1e6
    check("S11-01 offset square (pearson): lag reads 25 samples to <= 0.05",
          abs(d - 25.0) <= 0.05, f"lag={d:.5f}")

# --------------------------------------------------------------------
# Vectorized scorer for the grid (cross-checked against delay_seq).
def delay_np(a, b, max_lag, mode):
    a = np.asarray(a, float); b = np.asarray(b, float)
    n = len(a)
    if mode == "shipped":
        ma, mb = np.nanmean(a), np.nanmean(b)
    scores = np.full(2 * max_lag + 1, -np.inf)
    for k, lag in enumerate(range(-max_lag, max_lag + 1)):
        if lag >= 0: x, y = a[:n - lag], b[lag:]
        else:        x, y = a[-lag:], b[:n + lag]
        ok = np.isfinite(x) & np.isfinite(y)
        x, y = x[ok], y[ok]
        if len(x) == 0: continue
        if mode == "shipped":
            scores[k] = np.mean((x - ma) * (y - mb))
        else:
            xc, yc = x - x.mean(), y - y.mean()
            den = math.sqrt(float(xc @ xc) * float(yc @ yc))
            scores[k] = float(xc @ yc) / den if den > 0 else 0.0
    kbest = int(np.argmax(scores)); best_lag = kbest - max_lag
    if not np.isfinite(scores[kbest]): return math.nan
    ref = float(best_lag)
    if 0 < kbest < len(scores) - 1:
        ym, y0, yp = scores[kbest - 1], scores[kbest], scores[kbest + 1]
        den = ym - 2 * y0 + yp
        if den != 0 and np.isfinite(ym) and np.isfinite(yp):
            ref = best_lag + max(-1.0, min(1.0, 0.5 * (ym - yp) / den))
    return ref

GRID_MAX = {"shipped": 0.0, "pearson": 0.0}
def t_grid_law():
    # cross-check the two implementations on the card fixture
    a, b = e14_fixture(25)
    s = delay_seq(a, b, 0, 599, 50, FS_CARD, mode="pearson") * FS_CARD
    v = delay_np(a, b, 50, "pearson")
    check("grid scorer == sequential scorer on the card fixture (1e-9)",
          abs(s - v) < 1e-9, f"seq={s:.9f} np={v:.9f}")
    worst = {"shipped": (0, ""), "pearson": (0, "")}
    for spp in (10.0, 20.0, 50.0, 100.0, 200.0):
        # Peak SELECTION among whole-period aliases is the CALLER's
        # maxLag law (a periodic pair delayed tau aliases to
        # tau + k*spp; every bench card keeps maxLag below the
        # period). The grid measures peak REFINEMENT accuracy, so
        # the search bound excludes the first alias by design:
        # maxLag = 0.6*spp, tau <= spp/3.
        max_lag_g = max(3, int(spp * 0.6))
        for n in (600, 2000):
            for tau in (2.0, 2.13, 2.25, 2.4, 2.5, 7.31, 25.0):
                if tau > spp / 3.0: continue
                i = np.arange(n)
                A = np.sin(2 * np.pi * i / spp)
                for tag, B in (
                    ("clean", np.sin(2 * np.pi * (i - tau) / spp)),
                    ("dc+gain", 1.65 + 0.185 * np.sin(2 * np.pi * (i - tau) / spp)),
                ):
                    for mode in ("shipped", "pearson"):
                        est = delay_np(A, B, max_lag_g, mode)
                        err = abs(est - tau)
                        if err > worst[mode][0]:
                            worst[mode] = (err, f"spp={spp} n={n} tau={tau} {tag}")
    for mode in ("shipped", "pearson"):
        GRID_MAX[mode] = worst[mode][0]
        print(f"   grid worst |lag err| [{mode}] = {worst[mode][0]:.5f} samples @ {worst[mode][1]}")
    check("Pearson's grid worst-case lag error <= 0.01 samples (THE card law; measured worst 0.00648 @ spp=10 — the parabola-on-cosine floor)",
          GRID_MAX["pearson"] <= 0.01, f"max={GRID_MAX['pearson']:.5f}")
    check("Pearson beats the shipped covariance by >= 5x on the grid worst case",
          GRID_MAX["pearson"] * 5 <= GRID_MAX["shipped"] + 1e-12,
          f"pearson={GRID_MAX['pearson']:.5f} shipped={GRID_MAX['shipped']:.5f}")

def t_source_laws():
    check("MeasurementMath.Delay scores by NORMALIZED correlation (Pearson per lag)",
          "Math.Sqrt(saa * sbb)" in MM and "sab / denom" in MM.replace(" ", "") or "sab / denom" in MM)
    check("the R127 skeleton literals stay (its static check keeps passing)",
          all(p in MM for p in ("double lagRefined = bestLag;",
                                "return lagRefined / sampleRateHz;",
                                "if (double.IsNegativeInfinity(best)) return double.NaN;",
                                "scores[lag + maxLagSamples] = score;")))
    check("the accuracy law is stated at the estimator (no stale ~0.01 claim)",
          "R145 accuracy law" in MM and "0.01 sample" in MM and "~0.01 sample (the" not in MM)
    check("the two phase cards carry the derived tolerance law (not Near 1e-9)",
          "R145 tolerance law" in ST and ST.count("Math.Abs(MeasurementMath.Phase(a, b") >= 2)

for name, fn in [("bench reproduction (bit-exact)", t_reproduction),
                 ("E1.4 cards under the new scoring", t_cards_replay_new),
                 ("R127 + S11-01 card replay", t_r127_and_s11_replay),
                 ("the accuracy grid -> the law", t_grid_law),
                 ("source laws", t_source_laws)]:
    section(name, fn)

print(f"TOTAL {passed} passed, {failed} failed")
print("R145 MIRROR: ALL PASS" if failed == 0 else "R145 MIRROR: FAULT")
sys.exit(0 if failed == 0 else 1)
