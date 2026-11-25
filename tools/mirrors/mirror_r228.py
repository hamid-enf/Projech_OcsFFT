# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r228.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R228 — THE EQUILIBRIUM CLOSURE (ENF: «الگوریتم
# فوق‌فوق پیشرفته ... هم محور y هم در محور x به تعادل برسه، نه به صورت
# اجباری ... به معنای واقعی کلمه باید دقیق باشه»).
# The R226 pinned snap closes the seam by RATIO (rho <= 1.05) — at high
# frequencies a ratio-passing seam still carries a REAL absolute error
# (the wrap step vs the natural continuation, ~200 mV class at 1 Vpp),
# because the only precision knob was the INTEGER truncation length
# S = round(K*P_est): one sample of S error = one full phase slip at the
# wrap. THE NEW LAW: close the loop to EQUILIBRIUM IN BOTH AXES —
#   Y (value): the wrap step equals the natural continuation step
#              ey = (out[0] - out[-1]) - (out[1] - out[0]) -> 0
#   X (phase): no slope kink at the wrap
#              ex = (out[1] - out[0]) - (out[-1] - out[-2]) -> 0
# THE ENGINE (close_loop): law-first bit-exact no-op; the period
# estimate; the INTEGER S search (S in round(K*P)+/-2, each candidate
# evaluated on the FULL table by |ey|+|ex|); then a CONTINUOUS secant
# refinement of the rate s inside the S bucket (the sub-sample phase),
# converging to the exact grid rate; reads go through a CUBIC
# (Catmull-Rom, neighborhood-clamped) period-continuation sampler —
# linear interpolation's own error (~1 mV at 48 s/cycle) would have
# been the floor. The report carries ABSOLUTE volts before/after.
# The trust answers are pinned: a no-op never touches a sample
# (bit-exact), the output length is pinned exactly, out[0] == src[0]
# (the phase anchor — NO time shift), and the level is preserved.
# =====================================================================

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from mirror_r225 import (  # noqa: E402 (the R225 law, reused)
    TWO_PI,
    estimate_period,
    is_seamless,
    seam_ratio,
)

VPP_TOL = 1e-9      # the equilibrium tolerance (volts)
LEVEL_TOL = 2e-3    # the cubic sampler's own error ceiling (volts at 1 Vpp)


# ── the sampler: cubic (Catmull-Rom) reads through the period
#    continuation — every read is interior, uniform precision everywhere ──

def _make_sampler(table, period):
    n = len(table)

    def raw(i):
        # integer read with the period continuation (pos >= n folds back
        # one period; pos < 0 folds forward)
        while i >= n:
            i -= period
        while i < 0:
            i += period
        return table[int(i)]

    def at(pos):
        # any real position: fold into [0, n) by whole periods, then
        # Catmull-Rom over the four-point neighborhood. UNCLAMPED on
        # smooth content (a crest between samples may exceed its
        # neighbours — cutting it was a 2 mV error); on a STEP-like
        # neighborhood (the big jump carries >= half the local range and
        # the curve changes direction) the cubic would ring ~10% of the
        # step, so the segment falls back to LINEAR — which is also the
        # exact reconstruction for piecewise-linear content.
        while pos >= n:
            pos -= period
        while pos < 0:
            pos += period
        i = int(pos)
        t = pos - i
        p0, p1, p2, p3 = raw(i - 1), raw(i), raw(i + 1), raw(i + 2)
        big_jump = abs(p2 - p1)
        rng = max(p0, p1, p2, p3) - min(p0, p1, p2, p3)
        step_like = rng > 0 and big_jump >= 0.5 * rng and (
            (p2 - p1) * (p1 - p0) <= 0 or (p3 - p2) * (p2 - p1) <= 0)
        if step_like or t == 0.0:
            return p1 + t * (p2 - p1)
        return (p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3
                                               + t * (3 * (p1 - p2) + p3 - p0))))

    return at


# ── the equilibrium errors (ABSOLUTE volts) ──────────────────────────

def seam_errors(out):
    """(ey, ex): the value equilibrium and the phase (slope) equilibrium
    at the wrap, in the table's own units."""
    n = len(out)
    ey = (out[0] - out[n - 1]) - (out[1] - out[0])
    ex = (out[1] - out[0]) - (out[n - 1] - out[n - 2])
    return ey, ex


def _closure_at_rate(table, s, target, period):
    at = _make_sampler(table, period)
    return [at(j * s) for j in range(target)]


# ── the engine ───────────────────────────────────────────────────────

def close_loop(table, target):
    """Returns (out, report dict). out=None is the honest refusal.
    report: path ('noop'/'resample'/'integer'/'refined'/'refused'),
    cycles, ey/ex before and after, S, rate."""
    n = len(table)
    if target < 2:
        raise ValueError("target >= 2")
    if n < 16:
        raise ValueError(">= 16 samples")

    ey0, ex0 = seam_errors(table)

    # THE LAW FIRST: a passing table at its length is a bit-exact no-op
    if is_seamless(table) and n == target:
        return list(table), {"path": "noop", "cycles": 0,
                             "ey_before": ey0, "ex_before": ex0,
                             "ey_after": ey0, "ex_after": ex0,
                             "S": n, "rate": 1.0}
    # a passing table at another length: the loop maps onto the loop
    if is_seamless(table):
        # a seamless table IS its own period: the sampler folds by the
        # whole table (the closed curve maps onto itself)
        out = _closure_at_rate(table, n / float(target), target, n / 1.0)
        ey1, ex1 = seam_errors(out)
        return out, {"path": "resample", "cycles": 0,
                     "ey_before": ey0, "ex_before": ex0,
                     "ey_after": ey1, "ex_after": ex1,
                     "S": n, "rate": n / float(target)}

    period, strength = estimate_period(table)
    if strength < 0.75 or period <= 0:
        return None, {"path": "refused", "cycles": 0,
                      "ey_before": ey0, "ex_before": ex0,
                      "ey_after": float("nan"), "ex_after": float("nan"),
                      "S": 0, "rate": 0.0}

    k = max(1, int(round(n / period)))

    # THE INTEGER SEARCH: S = round(K*P) +/- 2 — the only integer knob
    s0 = int(round(k * period))
    best = None
    for cand in range(max(8, s0 - 2), s0 + 3):
        rate = cand / float(target)
        out = _closure_at_rate(table, rate, target, cand / float(k))
        ey, ex = seam_errors(out)
        score = abs(ey) + abs(ex)
        if best is None or score < best[0]:
            best = (score, cand, out, ey, ex)
    _, s_best, out, ey_b, ex_b = best

    # THE CONTINUOUS REFINEMENT: the secant on ey(rate) inside the S
    # bucket (+/- half a source sample) — the sub-sample phase
    def ey_of(rate):
        o = _closure_at_rate(table, rate, target, rate * target / k)
        return seam_errors(o)

    lo = (s_best - 0.5) / float(target)
    hi = (s_best + 0.5) / float(target)
    r0, r1 = s_best / float(target), s_best / float(target) + 0.25 / target
    f0, f1 = ey_of(r0)[0], ey_of(r1)[0]
    rate = r0
    for _ in range(24):
        if f1 == f0:
            break
        r2 = r1 - f1 * (r1 - r0) / (f1 - f0)
        if r2 < lo:
            r2 = lo
        if r2 > hi:
            r2 = hi
        e2 = ey_of(r2)
        r0, f0 = r1, f1
        r1, f1 = r2, e2[0]
        if abs(f1) <= VPP_TOL:
            break
    if abs(f1) < abs(ey_b):
        out = _closure_at_rate(table, r1, target, r1 * target / k)
        ey_b, ex_b = seam_errors(out)
        rate = r1
        path = "refined"
    else:
        rate = s_best / float(target)
        path = "integer"
    return out, {"path": path, "cycles": k,
                 "ey_before": ey0, "ex_before": ex0,
                 "ey_after": ey_b, "ex_after": ex_b,
                 "S": s_best, "rate": rate}


# ── the pins (the C# goldens, one for one) ───────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    exact = [math.sin(TWO_PI * 21 * i / 1008.0) for i in range(1008)]
    frac = [math.sin(TWO_PI * 1000 * i / 48000.0) for i in range(1024)]
    sine2k = [math.sin(TWO_PI * 2000 * i / 48000.0) for i in range(1024)]
    sine60 = [math.sin(TWO_PI * 60 * i / 48000.0) for i in range(1000)]
    dual = [0.5 * math.sin(TWO_PI * 3 * i / 1024) + 0.5 * math.sin(TWO_PI * 7 * i / 1024)
            for i in range(1024)]

    # (1) THE TRUST ANSWER: a passing table at its length is NEVER touched
    out, rep = close_loop(exact, 1008)
    pin("trust: an exact 21-cycle table is a BIT-EXACT no-op (not one sample moves)",
        rep["path"] == "noop" and out == exact,
        "path=%s equal=%s" % (rep["path"], out == exact))
    out, rep = close_loop(dual, 1024)
    pin("trust: the 3+7 dual tone is a bit-exact no-op",
        rep["path"] == "noop" and out == dual)

    # (2) THE EQUILIBRIUM: 1 kHz @1024 (21.333 cycles) — the case ENF
    # measured at ~200 mV class residual
    out, rep = close_loop(frac, 1024)
    pin("equilibrium: 1 kHz @1024 closes the VALUE axis to <= 10 uV (the law)",
        len(out) == 1024 and abs(rep["ey_after"]) <= 10e-6,
        "path=%s ey=%.9f" % (rep["path"], rep["ey_after"]))

    # THE PRECISION CLAIM: the closure's wrap is INDISTINGUISHABLE from a
    # BORN-PERFECT table — the same K-cycle grid a generator would emit.
    # (The raw ex/ey of an ideal grid sine are NOT zero — the wrap sits
    # between samples and carries the signal's own curvature O(phi^3);
    # the law is that the closure adds NOTHING on top of it.)
    ideal21 = [math.sin(TWO_PI * 21 * j / 1024.0) for j in range(1024)]
    ey_i, ex_i = seam_errors(ideal21)
    pin("equilibrium: 1 kHz — the closure matches the BORN-PERFECT 21-cycle grid (<= 10 uV on both axes)",
        abs(rep["ey_after"] - ey_i) <= 10e-6 and abs(rep["ex_after"] - ex_i) <= 10e-6,
        "dEy=%.9f dEx=%.9f" % (abs(rep["ey_after"] - ey_i), abs(rep["ex_after"] - ex_i)))
    worst1 = max(abs(out[j] - ideal21[j]) for j in range(1024))
    pin("equilibrium: 1 kHz — every sample within 0.2 mV of the ideal grid (the sampler's floor)",
        worst1 <= 2e-4,
        "worst=%.9f V" % worst1)

    # the before error is the REAL one (the raw 21.333-cycle wrap: > 1 V
    # at 1 Vpp — the disaster the closure removes)
    pin("equilibrium: the BEFORE error is honestly reported in volts",
        abs(rep["ey_before"]) > 0.5,
        "ey_before=%.4f V" % rep["ey_before"])

    # (3) the phase anchor: NO time shift — out[0] is src[0], exactly
    pin("trust: the closure never time-shifts (out[0] == src[0], the phase anchor)",
        out[0] == frac[0],
        "out0=%.12f src0=%.12f" % (out[0], frac[0]))

    # (4) the PAD path: 2 kHz @1024 (S=1032 > 1024) — the continuation
    # must read one period back, NOT wrap into the raw seam
    out2, rep2 = close_loop(sine2k, 1024)
    ideal43 = [math.sin(TWO_PI * 43 * j / 1024.0) for j in range(1024)]
    ey_i2, ex_i2 = seam_errors(ideal43)
    worst2 = max(abs(out2[j] - ideal43[j]) for j in range(1024))
    pin("equilibrium: the PAD case (2 kHz, S=1032) closes through the period continuation, "
        "matching the born-perfect 43-cycle grid",
        len(out2) == 1024 and rep2["cycles"] == 43
        and abs(rep2["ey_after"] - ey_i2) <= 10e-6 and abs(rep2["ex_after"] - ex_i2) <= 10e-6
        and worst2 <= 5e-4,
        "path=%s S=%s dEy=%.9f dEx=%.9f worst=%.6f" % (
            rep2["path"], rep2["S"], abs(rep2["ey_after"] - ey_i2),
            abs(rep2["ex_after"] - ex_i2), worst2))

    # (5) the level is preserved (no theft): RMS within 0.2%; and the
    # closed loop's OWN DC is ~0 — the fractional cycle's residual DC
    # (the source carried +14 mV of it) is removed BY CONSTRUCTION, not
    # invented
    rms_src = math.sqrt(sum(v * v for v in frac) / len(frac))
    rms_out = math.sqrt(sum(v * v for v in out) / len(out))
    mean_out = sum(out) / len(out)
    pin("trust: the closure preserves the level (RMS within 0.2%) and closes the DC",
        abs(rms_out - rms_src) <= LEVEL_TOL and abs(mean_out) <= LEVEL_TOL,
        "dRMS=%.6f mean_out=%.6f" % (abs(rms_out - rms_src), mean_out))

    # (6) the honest refusal travels (unmeasurable period)
    out3, rep3 = close_loop(sine60, 1000)
    pin("trust: fewer than ~2.5 cycles is still refused honestly",
        out3 is None and rep3["path"] == "refused",
        "path=%s" % rep3["path"])

    # (7) a seamless table at ANOTHER length still rides the loop resample
    out4, rep4 = close_loop(exact, 2048)
    pin("equilibrium: a seamless table at another length resamples (1008 -> 2048)",
        len(out4) == 2048 and abs(rep4["ey_after"]) <= 10e-6,
        "path=%s ey=%.9f" % (rep4["path"], rep4["ey_after"]))

    # ---- the SnapToLength COMPAT pins (the R226 goldens must pass on the
    # new engine — the mapping: cycles from the report, rho from the output) ----
    def snap_to_length(table, target):
        out, rep = close_loop(table, target)
        if out is None:
            return None, float("nan"), 0
        return (out, seam_ratio(out), rep["cycles"])

    default_expr = [math.sin(TWO_PI * 1000 * i / 48000.0) * math.exp(-3.0 * i / 48000.0)
                    for i in range(1024)]
    pulse = [0.0] * 20 + [5.0] * 20

    o, r, c = snap_to_length(frac, 1024)
    pin("compat: frac @1024 -> exactly 1024, K=21, rho <= 1.05",
        len(o) == 1024 and c == 21 and r <= 1.05,
        "len=%s K=%s rho=%.4f" % (len(o), c, r))
    o, r, c = snap_to_length(default_expr, 1024)
    pin("compat: the ENVELOPE expression @1024 -> 1024, K=21, rho <= 1.05",
        len(o) == 1024 and c == 21 and r <= 1.05,
        "len=%s K=%s rho=%.4f" % (len(o), c, r))
    o, r, c = snap_to_length(frac, 512)
    pin("compat: frac @512 -> exactly 512, K=21, rho <= 1.05",
        len(o) == 512 and c == 21 and r <= 1.05,
        "len=%s K=%s rho=%.4f" % (len(o), c, r))
    o, r, c = snap_to_length(dual, 1024)
    pin("compat: the dual tone @1024 is still a certified no-op",
        o == dual and c == 0)
    o, r, c = snap_to_length(exact, 1024)
    pin("compat: exact @1024 resamples with cycles 0",
        len(o) == 1024 and c == 0 and r <= 1.05,
        "len=%s K=%s rho=%.4f" % (len(o), c, r))
    o, r, c = snap_to_length(sine60, 1000)
    pin("compat: sine60 @1000 is still refused",
        o is None and r != r)
    o, r, c = snap_to_length(pulse, 40)
    pin("compat: the pulse @40 is still a no-op",
        o == pulse and c == 0)

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r228: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
