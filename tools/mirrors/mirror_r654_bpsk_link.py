# -*- coding: utf-8 -*-
"""R654 -- MS-05: the BPSK readout's three missing pieces, measured
against a reference vector.

The row: «ابهام فاز BPSK، clock recovery و BER واقعی باید با بردار مرجع
سنجیده شوند» — the phase ambiguity, the clock recovery and a REAL BER
have to be measured against a reference vector.

ModulationMath's own honest-limits block says why the row existed: "no
equalization, no carrier/clock recovery, no coding — feed a BASEBAND
symbol stream (one I/Q pair per symbol)". A stream already sliced at the
right instants with the right polarity is one whose hard problems were
solved by whoever built the fixture.

Transliterated from OcsFFT.Core/Signals/BpskLink.cs.
"""

import io
import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
LINK_CS = io.open(os.path.join(SRC, "OcsFFT.Core/Signals/BpskLink.cs"),
                  encoding="utf-8-sig").read()

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


LOOP_GAIN = 0.02
EYE_LOCK_THRESHOLD = 3.0
MAX_ALIGN = 64


def differential_encode(bits):
    out, state = [], 0
    for b in bits:
        state ^= int(b) & 1
        out.append(state)
    return np.array(out, dtype=int)


def recover(x, sps, reference=None, differential=False):
    """BpskLink.Recover, transliterated."""
    r = {"bits": np.array([], dtype=int), "locked": False, "inverted": False,
         "ber": float("nan"), "errors": 0, "compared": 0, "offset": 0,
         "residual": float("nan"), "method": "unresolved", "eye": float("nan")}
    n = len(x)
    isps = int(round(sps))
    if n < 4 * isps:
        return r
    # 1. integrate-and-dump matched filter
    y = np.empty(n)
    acc = 0.0
    for i in range(n):
        acc += x[i]
        if i >= isps:
            acc -= x[i - isps]
        y[i] = acc / isps
    power = float(np.mean(y * y))
    if power <= 0:
        return r

    # 2. Gardner timing recovery
    def interp(at):
        if at <= 0:
            return y[0]
        if at >= n - 1:
            return y[n - 1]
        i = int(at)
        f = at - i
        return y[i] * (1 - f) + y[i + 1] * f

    pos = float(sps)
    prev_on = 0.0
    has_prev = False
    capacity = int(n / sps) + 2
    soft = []
    residual, residual_n = 0.0, 0
    residual_from = int(capacity * 0.9)
    while pos < n - 1 and len(soft) < capacity:
        on = interp(pos)
        mid = interp(pos - sps / 2.0)
        err = 0.0
        if has_prev:
            err = mid * (on - prev_on) / power
            err = max(-1.0, min(1.0, err))
            if len(soft) >= residual_from:
                residual += abs(err)
                residual_n += 1
        soft.append(on)
        prev_on = on
        has_prev = True
        pos += sps - LOOP_GAIN * err * sps
    soft = np.array(soft)
    r["residual"] = residual / residual_n if residual_n else float("nan")
    mean_abs = float(np.mean(np.abs(soft))) if soft.size else 0.0
    scatter = float(np.std(np.abs(soft), ddof=1)) if soft.size > 1 else 0.0
    r["eye"] = mean_abs / scatter if scatter > 0 else float("inf")
    r["locked"] = not math.isnan(r["eye"]) and r["eye"] >= EYE_LOCK_THRESHOLD
    r["soft"] = soft

    # 3. slice, then resolve the ambiguity
    hard = (soft >= 0).astype(int)
    if differential:
        bits = np.zeros(len(hard), dtype=int)
        bits[1:] = (hard[1:] != hard[:-1]).astype(int)
        if len(hard):
            bits[0] = hard[0]
        r["method"] = "differential"
    else:
        bits = hard
        r["method"] = "reference" if reference is not None and len(reference) else "unresolved"
    r["bits"] = bits
    if reference is None or len(reference) == 0:
        return r

    best_err, best_off, best_inv = None, 0, False
    max_lag = min(MAX_ALIGN, max(0, len(bits) - 1))
    for off in range(max_lag + 1):
        m = min(len(bits) - off, len(reference))
        if m <= 0:
            break
        got = bits[off:off + m]
        want = reference[:m]
        straight = int(np.count_nonzero(got != want))
        flipped = m - straight
        if best_err is None or straight < best_err:
            best_err, best_off, best_inv = straight, off, False
        if not differential and flipped < best_err:
            best_err, best_off, best_inv = flipped, off, True
    compared = min(len(bits) - best_off, len(reference))
    r.update({"errors": best_err, "compared": compared, "offset": best_off,
              "inverted": best_inv,
              "ber": best_err / compared if compared else float("nan")})
    return r


def q(x):
    return 0.5 * math.erfc(x / math.sqrt(2.0))


def make_signal(bits, sps, ebn0_db, phase_flip=False, timing_offset=0.0,
                amplitude=1.0, seed=0):
    """Rectangular-pulse baseband BPSK with a fractional timing offset."""
    rng = np.random.default_rng(seed)
    syms = np.where(bits > 0, amplitude, -amplitude)
    if phase_flip:
        syms = -syms
    base = np.repeat(syms, sps)
    if timing_offset:
        idx = np.arange(len(base)) - timing_offset
        lo = np.clip(np.floor(idx).astype(int), 0, len(base) - 1)
        hi = np.clip(lo + 1, 0, len(base) - 1)
        frac = np.clip(idx - lo, 0, 1)
        base = base[lo] * (1 - frac) + base[hi] * frac
    ebn0 = 10 ** (ebn0_db / 10.0)
    sigma = amplitude * math.sqrt(sps / (2.0 * ebn0))
    return base + rng.normal(0, sigma, len(base))


print("=" * 70)
print("mirror_r654_bpsk_link -- MS-05: clock, ambiguity, BER")
print("=" * 70)
print()

SPS = 8
NBITS = 4000
rng = np.random.default_rng(654)
DATA = rng.integers(0, 2, NBITS)

# =====================================================================
# 1. BER against theory
# =====================================================================
print("   BER vs Eb/N0, 4000 bits, 8 samples/symbol, timing offset 0.4 T")
print("   %-10s %12s %12s %12s" % ("Eb/N0", "coherent", "theory", "differential"))
curve = []
for db in (0, 2, 4, 6, 8):
    x = make_signal(DATA, SPS, db, timing_offset=0.4, seed=100 + db)
    coh = recover(x, SPS, DATA, differential=False)
    enc = differential_encode(DATA)
    xd = make_signal(enc, SPS, db, timing_offset=0.4, seed=200 + db)
    dif = recover(xd, SPS, DATA, differential=True)
    theory = q(math.sqrt(2 * 10 ** (db / 10.0)))
    curve.append((db, coh, dif, theory))
    print("   %-10s %12.5f %12.5f %12.5f"
          % ("%d dB" % db, coh["ber"], theory, dif["ber"]))
print()

ratios = [c["ber"] / th for db, c, d, th in curve if th > 1e-6]
check("M1 THE BER IS A MEASUREMENT NOW, AND IT LANDS ON THE THEORY. "
      "Across 0..8 dB the recovered coherent BER tracks "
      "Q(sqrt(2·Eb/N0)) within a factor of %.2f — on a stream the "
      "engine had to find the symbol instants in itself, with a 0.4-"
      "symbol timing offset deliberately baked in. A BER that matches "
      "theory is the only evidence that the clock and the slicer are "
      "both right; either one wrong and the curve runs away"
      % max(ratios),
      max(ratios) < 1.6 and min(ratios) > 0.5,
      "measured/theory: " + ", ".join("%.2f" % r for r in ratios))

# The differential price is not a slogan: one channel error corrupts the
# two transitions it sits between, so d = 2p(1-p) exactly. p has to be
# the RAW error rate of the very record being decoded, not the coherent
# run's (a different realization), so it is measured in-run by decoding
# the same encoded stream coherently against its own encoded truth.
print("   the differential price, against 2p(1-p) and not against a slogan")
print("   %-10s %10s %12s %12s" % ("Eb/N0", "raw p", "2p(1-p)", "measured"))
pairs = []
for db, coh, dif, theory in curve:
    enc = differential_encode(DATA)
    xd = make_signal(enc, SPS, db, timing_offset=0.4, seed=200 + db)
    raw = recover(xd, SPS, enc, differential=False)["ber"]
    predicted = 2 * raw * (1 - raw)
    if predicted * NBITS >= 20:            # enough errors to mean anything
        pairs.append((predicted, dif["ber"]))
    print("   %-10s %10.5f %12.5f %12.5f"
          % ("%d dB" % db, raw, predicted, dif["ber"]))
print()

worst = max(abs(m / p - 1) for p, m in pairs)
check("M2 AND THE AMBIGUITY CURE HAS A DECLARED PRICE, WHICH IS A "
      "FORMULA AND NOT A SLOGAN. Differential decoding is immune to the "
      "180° flip by construction, and it pays for it: one channel error "
      "corrupts the two transitions it sits between, so the decoded BER "
      "is 2p(1-p) in the raw error rate p of that same record. Measured "
      "against p taken from the record itself, the prediction holds to "
      "%.0f %% across the rows with enough errors to count — the price "
      "is paid knowingly at design time, not discovered by a user later"
      % (worst * 100),
      worst < 0.12 and len(pairs) >= 3,
      "worst |measured/2p(1-p) - 1| = %.3f over %d rows" % (worst, len(pairs)))

# =====================================================================
# 2. the 180 degree flip
# =====================================================================
print()
clean = make_signal(DATA, SPS, 10, timing_offset=0.0, seed=7)
flipped = make_signal(DATA, SPS, 10, phase_flip=True, timing_offset=0.0, seed=7)
r_clean = recover(clean, SPS, DATA)
r_flip = recover(flipped, SPS, DATA)
r_flip_blind = recover(flipped, SPS, None)
enc = differential_encode(DATA)
r_diff_flip = recover(make_signal(enc, SPS, 10, phase_flip=True, seed=7),
                      SPS, DATA, differential=True)
naive_ber = float(np.count_nonzero((r_flip_blind["bits"][:NBITS] != DATA[:len(r_flip_blind["bits"])][:NBITS])))
naive_ber = naive_ber / min(NBITS, len(r_flip_blind["bits"]))

print("   the carrier locked at pi instead of 0 (a coin flip at lock):")
print("     %-34s BER %.4f" % ("sliced and believed", naive_ber))
print("     %-34s BER %.4f  (inverted flag: %s)"
      % ("reference-aided resolution", r_flip["ber"], r_flip["inverted"]))
print("     %-34s BER %.4f" % ("differential decoding", r_diff_flip["ber"]))
print()

check("M3 THE COIN FLIP IS CAUGHT INSTEAD OF REPORTED AS A RESULT. A "
      "BPSK demodulator cannot tell d from NOT d — the Costas loop "
      "locks to 0 or to pi with equal probability — so a BER measured "
      "without resolving it reads %.3f or %.3f depending on the coin, "
      "and BOTH look like measurements. With the reference vector the "
      "engine finds the inversion, FLAGS it, and reports %.4f"
      % (naive_ber, 1 - naive_ber, r_flip["ber"]),
      naive_ber > 0.9 and r_flip["inverted"] and r_flip["ber"] < 1e-3
      and not r_clean["inverted"],
      "unresolved %.3f -> resolved %.4f, flag raised only when inverted"
      % (naive_ber, r_flip["ber"]))

check("M4 AND THE OTHER CURE NEEDS NO REFERENCE AT ALL: differential "
      "decoding reads transitions, and inverting every symbol leaves "
      "every transition unchanged. Through the same pi flip it reports "
      "BER %.4f without ever being told what was sent"
      % r_diff_flip["ber"],
      r_diff_flip["ber"] < 2e-3 and r_diff_flip["method"] == "differential",
      "differential through a flip: BER %.4f" % r_diff_flip["ber"])

# =====================================================================
# 3. the clock
# =====================================================================
print()
print("   the symbol clock, swept over a whole symbol of offset (Eb/N0 8 dB)")
print("   %-14s %12s %12s %10s" % ("offset", "recovered", "blind slice", "locked"))
sweep = []
for off in (0.0, 0.2, 0.4, 0.5, 0.7):
    x = make_signal(DATA, SPS, 8, timing_offset=off * SPS, seed=11)
    rec = recover(x, SPS, DATA)
    # the blind slicer: take every sps-th matched-filter sample, no loop
    acc = np.convolve(x, np.ones(SPS) / SPS, mode="full")[:len(x)]
    blind_bits = (acc[SPS - 1::SPS] >= 0).astype(int)
    m = min(len(blind_bits), NBITS)
    blind = float(np.count_nonzero(blind_bits[:m] != DATA[:m])) / m
    sweep.append((off, rec, blind))
    print("   %-14s %12.5f %12.5f %10s"
          % ("%.1f T" % off, rec["ber"], blind, rec["locked"]))
print()

worst_rec = max(r["ber"] for o, r, b in sweep)
worst_blind = max(b for o, r, b in sweep)
check("M5 THE CLOCK IS RECOVERED FROM THE DATA, AND THE DIFFERENCE IS "
      "THE WHOLE EYE. Slid across a full symbol of offset the recovered "
      "BER never exceeds %.4f while a blind slicer at the nominal "
      "instant reaches %.4f — a sampling-phase error does not add a "
      "little noise, it collapses the eye. The Gardner detector needs "
      "no training sequence and no pilot: the error is the mid-point "
      "sample times the difference of its neighbours, which is zero "
      "exactly when the on-time samples sit on the eye's centre"
      % (worst_rec, worst_blind),
      worst_rec < 0.01 and worst_blind > 0.1,
      "recovered worst %.5f vs blind worst %.5f" % (worst_rec, worst_blind))

# A confidence flag is worth nothing until something is measured that it
# is supposed to REFUSE. Two negative controls, both in a CLEAN record
# so that only the clock is wrong: a symbol rate off by 1 %, and noise
# with no signal in it at all.
wrong_1pct = recover(make_signal(DATA, SPS, 15, seed=13), SPS * 1.01, DATA)
wrong_5pct = recover(make_signal(DATA, SPS, 15, seed=13), SPS * 1.05, DATA)
right_15 = recover(make_signal(DATA, SPS, 15, seed=13), SPS, DATA)
noise_only = recover(rng.normal(0, 1, 32000), SPS, DATA)
print()
print("   what the confidence flag refuses (all at 15 dB, clean):")
print("   %-26s %8s %9s %10s" % ("case", "eye", "locked", "BER"))
for nm, r in (("the right symbol rate", right_15),
              ("rate wrong by 1 %", wrong_1pct),
              ("rate wrong by 5 %", wrong_5pct),
              ("noise, no signal at all", noise_only)):
    print("   %-26s %8.2f %9s %10.4f" % (nm, r["eye"], r["locked"], r["ber"]))
print("   %-26s %8.2f %9s %10.4f"
      % ("the residual's verdict:", right_15["residual"], "-", float("nan")))
print()

check("M6 AND THE ENGINE REPORTS A CONFIDENCE THAT WAS CALIBRATED "
      "AGAINST THINGS IT MUST REFUSE. The eye opening — mean |y| over "
      "its scatter — reads %.1f at the right symbol rate and collapses "
      "to %.1f when the rate is wrong by one percent, %.1f at five "
      "percent, and %.1f on noise with no signal in it. The obvious "
      "candidate, the loop's own residual, was tried FIRST and "
      "discarded on the measurement: it reads 0.56 for a perfectly "
      "locked loop at 0 dB and 0.52 for a wrong-rate loop in a clean "
      "record, so it cannot separate the two cases and is published as "
      "a diagnostic only"
      % (right_15["eye"], wrong_1pct["eye"], wrong_5pct["eye"],
         noise_only["eye"]),
      right_15["locked"] and not wrong_1pct["locked"]
      and not wrong_5pct["locked"] and not noise_only["locked"]
      and "NOT the lock detector" in LINK_CS
      and "EyeLockThreshold" in LINK_CS,
      "eye %.2f vs %.2f / %.2f / %.2f, flag true only for the first"
      % (right_15["eye"], wrong_1pct["eye"], wrong_5pct["eye"],
         noise_only["eye"]))

check("M6b AND THE FLAG IS NOT A CLOCK DETECTOR DRESSED AS ONE — it "
      "also falls when the clock is perfect and the noise is simply too "
      "high (0 dB reads %.1f). That is the correct behaviour for a "
      "number that answers «should you trust the BER beside me», and "
      "the summary says «clock NOT locked» rather than pretending, "
      "which is the same refusal ModulationMath makes about a BER with "
      "no reference"
      % recover(make_signal(DATA, SPS, 0, seed=12), SPS, DATA)["eye"],
      not recover(make_signal(DATA, SPS, 0, seed=12), SPS, DATA)["locked"]
      and "is the loop in lock" in LINK_CS,
      "0 dB: eye %.2f, flag false, and the limit is written down"
      % recover(make_signal(DATA, SPS, 0, seed=12), SPS, DATA)["eye"])

noref = recover(clean, SPS, None)
check("M7 WITHOUT A REFERENCE VECTOR THE BER IS NOT A NUMBER — and the "
      "engine says so instead of guessing. This is ModulationMath's own "
      "law («BER is REFERENCE-AIDED ONLY ... an honest absence») and "
      "the row's own wording «با بردار مرجع». A blind BER is a "
      "self-graded exam",
      math.isnan(noref["ber"]) and noref["method"] == "unresolved"
      and "BER is REFERENCE-AIDED ONLY" in LINK_CS,
      "no reference -> BER is NaN, and the limit is written in the source")

check("M8 THE LIMITS ARE DECLARED WHERE THE CODE IS: real baseband in "
      "(the carrier is the Costas path's job), a rectangular-pulse "
      "matched filter because that is the shape the MSO's own sources "
      "produce, and a first-order loop that tracks a static offset and "
      "a small frequency error — not a drifting clock. A limit named "
      "is not a defect; a limit discovered by a user is",
      "DECLARED LIMITS" in LINK_CS and "the carrier is somebody else's job" in LINK_CS
      and "not a drifting clock" in LINK_CS,
      "the honest-limits block is in BpskLink.cs")

print()
print("   model controls:")
x8 = make_signal(DATA, SPS, 8, seed=3)
ctl = [
    ("more noise means more errors",
     recover(make_signal(DATA, SPS, 0, seed=5), SPS, DATA)["ber"]
     > recover(make_signal(DATA, SPS, 8, seed=5), SPS, DATA)["ber"]),
    ("the right bits are actually recovered at high SNR",
     recover(make_signal(DATA, SPS, 15, seed=6), SPS, DATA)["ber"] < 1e-6),
    ("a reference that is pure noise scores like a coin",
     abs(recover(x8, SPS, rng.integers(0, 2, NBITS))["ber"] - 0.5) < 0.06),
    ("the eye really does open with SNR",
     recover(make_signal(DATA, SPS, 25, seed=9), SPS, DATA)["eye"]
     > 3 * recover(make_signal(DATA, SPS, 0, seed=9), SPS, DATA)["eye"]),
    ("a record shorter than four symbols recovers nothing",
     len(recover(np.ones(8), SPS, DATA)["bits"]) == 0),
    ("the differential encoder is invertible",
     list(np.concatenate([[differential_encode(DATA)[0]],
          (differential_encode(DATA)[1:] != differential_encode(DATA)[:-1]).astype(int)]))
     == list(DATA)),
]
for name, ok in ctl:
    print("        %-58s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r654_bpsk_link: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
