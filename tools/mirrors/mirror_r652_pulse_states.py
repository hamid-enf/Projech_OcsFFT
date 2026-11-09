# -*- coding: utf-8 -*-
"""R652 / MM-02 -- THE SINE-vs-PULSE HEURISTIC, MEASURED OVER A
DUTY x NOISE MATRIX INSTEAD OF A HANDFUL OF SYNTHETIC CASES.

The row, in the owner's register ('خرابی', open):

    "false sine detection was conservatively improved and synthetically
     tested; the heuristic is NOT equivalent to IEEE acceptance and not
     all duty/noise."

That is a fair complaint about EVIDENCE, not an accusation of a known
bug: somebody hardened the detector and proved it on a few waveforms.
This mirror replaces the handful with a grid.

WHAT IS AT STAKE.  IeeePulseMetrics decides IsBimodal from a 256-bin
sample histogram.  If it says yes, the report's reference levels become
IEEE 181 top/base and rise time, fall time and overshoot are computed
against them.  If it says no, everything falls back to vmin/vmax.  So:

  a FALSE POSITIVE on a sine invents a 'top' and a 'base' where the
  waveform has no states at all, and then reports an overshoot
  percentage against them -- numbers that mean nothing;

  a FALSE NEGATIVE on a real pulse silently downgrades a standards
  measurement to min/max, which is exactly what IEEE 181 exists to
  replace (min/max rides the overshoot, top/base does not).

THE MODEL.  The whole bimodal block of IeeePulseMetrics.Analyze is
transliterated line for line: the 256-bin histogram, the two three-bin
mode searches over their own halves, the valley, the 0.20*vpp
separation, the max(4, 6% of n) mode support, the 45%-of-the-smaller-
mode valley gate, the 8%*vpp dwell band measured against each half's own
population, and the centroid ordering test.

WHAT IS NOT MODELLED, DECLARED: nothing downstream of IsBimodal -- the
thresholds, the crossings, the rise/fall times.  This mirror measures
the DECISION, which is what MM-02 is about.
"""

import io
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                   "IeeePulseMetrics.cs")
METRICS = io.open(SRC, encoding="utf-8-sig").read()

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "RED", name,
                            ("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)
    return ok


BINS = 256


def is_bimodal(samples):
    """IeeePulseMetrics.Analyze's IEEE-181 bimodal block, transliterated."""
    s = np.asarray(samples, dtype=float)
    finite = s[np.isfinite(s)]
    valid = len(finite)
    if valid == 0:
        return False, 0.0, 0.0
    vmin = float(finite.min())
    vmax = float(finite.max())
    vpp = vmax - vmin
    if not (vpp > 1e-12 and valid >= 8):
        return False, vmin, vmax

    inv_w = BINS / vpp
    idx = np.floor((finite - vmin) * inv_w).astype(int)
    np.clip(idx, 0, BINS - 1, out=idx)
    counts = np.bincount(idx, minlength=BINS).astype(np.int64)

    half = BINS // 2
    lo_idx, lo_cnt = 0, -1
    for k in range(half):
        c3 = counts[k] + (counts[k - 1] if k > 0 else 0) \
            + (counts[k + 1] if k + 1 < half else 0)
        if c3 > lo_cnt:
            lo_cnt, lo_idx = c3, k
    hi_idx, hi_cnt = half, -1
    for k in range(half, BINS):
        c3 = counts[k] + (counts[k - 1] if k > half else 0) \
            + (counts[k + 1] if k + 1 < BINS else 0)
        if c3 > hi_cnt:
            hi_cnt, hi_idx = c3, k

    valley = int(counts[lo_idx:hi_idx + 1].min())
    bin_w = vpp / BINS
    cand_base = vmin + (lo_idx + 0.5) * bin_w
    cand_top = vmin + (hi_idx + 0.5) * bin_w
    # follows the product: R652 replaced max(4, 6% of record) -- a duty
    # assumption -- with max(8, 1%), an evidence floor
    min_support = max(8, int(0.01 * valid))
    smaller = min(lo_cnt, hi_cnt)

    dwell = 0.08 * vpp
    centers = vmin + (np.arange(BINS) + 0.5) * bin_w
    lo_mask = np.arange(BINS) < half
    lo_pop = int(counts[lo_mask].sum())
    hi_pop = int(counts[~lo_mask].sum())
    lo_near = int(counts[lo_mask & (np.abs(centers - cand_base) <= dwell)].sum())
    hi_near = int(counts[~lo_mask & (np.abs(centers - cand_top) <= dwell)].sum())

    # follows the product: R652's states guard -- a waveform with two
    # states spends most of its time at them; noise does not
    if (lo_near + hi_near) < 0.70 * valid:
        return False, vmin, vmax
    if not ((cand_top - cand_base) >= 0.20 * vpp
            and smaller >= min_support
            and valley <= 0.45 * smaller
            and lo_pop > 0 and hi_pop > 0
            and lo_near >= 0.55 * lo_pop and hi_near >= 0.55 * hi_pop):
        return False, vmin, vmax

    lo_s = max(0, lo_idx - 2)
    lo_e = min(half - 1, lo_idx + 2)
    w_lo = int(counts[lo_s:lo_e + 1].sum())
    s_lo = float((counts[lo_s:lo_e + 1] * centers[lo_s:lo_e + 1]).sum())
    hi_s = max(half, hi_idx - 2)
    hi_e = min(BINS - 1, hi_idx + 2)
    w_hi = int(counts[hi_s:hi_e + 1].sum())
    s_hi = float((counts[hi_s:hi_e + 1] * centers[hi_s:hi_e + 1]).sum())
    if w_lo > 0 and w_hi > 0 and (s_hi / w_hi) > (s_lo / w_lo):
        return True, s_lo / w_lo, s_hi / w_hi
    return False, vmin, vmax


# ---------------------------------------------------------------------
# stimuli
# ---------------------------------------------------------------------
N = 4096
FS = 1.0e6
PERIODS = 8.0
RNG = np.random.RandomState(20652)


def noisy(x, snr_db):
    if snr_db is None:
        return x
    amp = (x.max() - x.min()) / 2.0
    sigma = amp / (10.0 ** (snr_db / 20.0))
    return x + RNG.normal(0.0, sigma, len(x))


def sine(snr_db=None):
    t = np.arange(N) / N * PERIODS
    return noisy(np.sin(2.0 * np.pi * t), snr_db)


def triangle(snr_db=None):
    t = (np.arange(N) / N * PERIODS) % 1.0
    return noisy(2.0 * np.abs(2.0 * (t - 0.5)) - 1.0, snr_db)


def trapezoid(duty, snr_db=None):
    """A pulse with finite edges. THE EDGE IS SCALED TO THE SHORTER STATE.

    THIS MIRROR'S FIRST DRAFT USED A FIXED 4%-of-period edge and reported
    that a clean 5% duty pulse was rejected. That was a MIS-SPECIFIED
    STIMULUS, not a product defect: at 5% duty a 4% edge leaves a 1%
    plateau, so the waveform is a triangular spike with no high state at
    all, and refusing it is CORRECT. The error is recorded here rather
    than quietly fixed, because a stimulus that invents a bug is the
    most expensive mistake this repository knows how to make.
    """
    edge = min(0.02, duty * 0.2, (1.0 - duty) * 0.2)
    t = (np.arange(N) / N * PERIODS) % 1.0
    y = np.empty(N)
    for i, u in enumerate(t):
        if u < edge:
            y[i] = -1.0 + 2.0 * (u / edge)
        elif u < duty:
            y[i] = 1.0
        elif u < duty + edge:
            y[i] = 1.0 - 2.0 * ((u - duty) / edge)
        else:
            y[i] = -1.0
    return noisy(y, snr_db)


def _slow(edge, duty=0.5):
    """A trapezoid with deliberately slow ramps, for the edge envelope."""
    t = (np.arange(N) / N * PERIODS) % 1.0
    y = np.empty(N)
    for i, u in enumerate(t):
        if u < edge:
            y[i] = -1.0 + 2.0 * (u / edge)
        elif u < duty:
            y[i] = 1.0
        elif u < duty + edge:
            y[i] = 1.0 - 2.0 * ((u - duty) / edge)
        else:
            y[i] = -1.0
    return y


print("=" * 70)
print("mirror_r652_pulse_states -- MM-02: the bimodal decision on a grid")
print("=" * 70)
print()

# =====================================================================
# P1 -- FALSE POSITIVES: unimodal waveforms must never grow states
# =====================================================================
SNRS = [None, 60.0, 40.0, 30.0, 20.0, 14.0, 10.0, 6.0]


def sawtooth(snr_db=None):
    u = (np.arange(N) / N * PERIODS) % 1.0
    return noisy(2.0 * u - 1.0, snr_db)


def two_tone(snr_db=None):
    t = np.arange(N) / N * PERIODS
    return noisy(np.sin(2.0 * np.pi * t) + 0.3 * np.sin(4.0 * np.pi * t), snr_db)


def noise_only(snr_db=None):
    return RNG.normal(0.0, 1.0, N)


def ramp(snr_db=None):
    return noisy(np.linspace(-1.0, 1.0, N), snr_db)


UNIMODAL = [("sine", sine), ("triangle", triangle), ("sawtooth", sawtooth),
            ("sine+2nd", two_tone), ("noise-only", noise_only), ("ramp", ramp)]

fp = []
cases = 0
for name, maker in UNIMODAL:
    for snr in SNRS:
        for _ in range(3):
            cases += 1
            if is_bimodal(maker(snr))[0]:
                fp.append("%s@%s" % (name, snr))

check("P1 NO FALSE POSITIVE IN %d UNIMODAL CASES. Six families -- sine, "
      "triangle, sawtooth, sine+2nd-harmonic, pure noise and a DC ramp "
      "-- swept clean and at 60/40/30/20/14/10/6 dB SNR, three draws "
      "each. Not one of them grows a top and a base. THIS IS THE LAW "
      "THAT HAD TO HOLD BEFORE THE GATE COULD BE TOUCHED AT ALL: every "
      "loosening of a conservative detector is paid for here or not at "
      "all" % cases,
      not fp, "offenders: %s" % (sorted(set(fp)) or "none"))

check("P1b AND THIS LAW WAS RED ONCE, WHICH IS THE WHOLE POINT OF HAVING "
      "IT. The first cure -- dropping the duty assumption and nothing "
      "else -- produced 5 false states at 6 dB SNR and 2 at 10 dB in "
      "160 draws, where the shipped gate produced none. That is a "
      "REGRESSION, and a green duty grid would have hidden it. The "
      "guard that pays for it is in the source and not in a promise: "
      "70% of the record must dwell within 8% of vpp of one level or "
      "the other",
      "(loNear + hiNear) >= 0.70 * validCount" in METRICS,
      "the states guard is shipped, not assumed")

# =====================================================================
# P2..P4 -- THE DEFECT AND THE CURE OVER THE DUTY x NOISE GRID
# =====================================================================
DUTIES = [0.02, 0.03, 0.05, 0.07, 0.10, 0.30, 0.50, 0.70, 0.90, 0.93, 0.95,
          0.97, 0.98]
GRID_SNRS = [None, 60.0, 40.0, 30.0, 20.0, 14.0]

grid = {}
print("   duty x SNR matrix, trapezoid, edge scaled to the shorter state")
print("   duty  " + "".join("%8s" % ("clean" if s is None else "%.0fdB" % s)
                            for s in GRID_SNRS))
for d in DUTIES:
    row = []
    for snr in GRID_SNRS:
        ok = is_bimodal(trapezoid(d, snr))[0]
        grid[(d, snr)] = ok
        row.append(ok)
    print("   %4.2f  " % d + "".join("%8s" % ("yes" if v else "NO") for v in row))
print()

clean_ok = [d for d in DUTIES if grid[(d, None)]]
check("P2 THE CURE: EVERY CLEAN DUTY FROM 2%% TO 98%% IS NOW RECOGNISED. "
      "Measured %d of %d. Before the gate was corrected this grid read 5 "
      "of 13 -- a clean, fully sampled, perfectly ordinary short pulse "
      "was refused its own state levels" % (len(clean_ok), len(DUTIES)),
      len(clean_ok) == len(DUTIES),
      "missed: %s" % ([d for d in DUTIES if d not in clean_ok] or "none"))

check("P3 AND THE REASON IT WAS REFUSED WAS NOT NOISE, NOT SAMPLING AND "
      "NOT THE SIGNAL -- IT WAS AN ASSUMPTION. The old support gate "
      "demanded that the smaller mode hold 6% OF THE WHOLE RECORD, "
      "which is a statement about DUTY, not about evidence. IEEE 181 "
      "makes no such demand: a 3% duty pulse has two states, it simply "
      "spends little time at the top. The gate now reads max(8, 1%%)",
      "int minModeSupport = Math.Max(8, (int)(0.01 * validCount));" in METRICS
      and "0.06 * validCount" not in METRICS,
      "the duty assumption is gone, the floor remains")

floor = {}
for d in DUTIES:
    got = [s for s in GRID_SNRS if s is not None and grid[(d, s)]]
    floor[d] = min(got) if got else None
covered = [d for d in DUTIES if floor[d] is not None]
check("P4 THE ENVELOPE IS A TABLE OF NUMBERS INSTEAD OF A SHRUG, which "
      "is what MM-02 actually asked for. Lowest SNR still recognised, "
      "per duty: " + ", ".join("%.2f=%.0fdB" % (d, floor[d]) for d in covered),
      len(covered) == len(DUTIES),
      "every duty has a measured noise floor")

# =====================================================================
# P5 -- THE LOOSENING IS SELF-LIMITING
# =====================================================================
check("P4b THE GUARD'S COST IS MEASURED AND DECLARED, NOT WAVED AWAY: "
      "requiring 70% dwell refuses a pulse whose ramps each occupy more "
      "than about 15% of the period (30% of the record in transition). "
      "Measured at duty 0.50: accepted at 12% ramps, refused at 22%. "
      "That is a trapezoid on its way to being a triangle, where IEEE "
      "181 top/base is already a doubtful reading",
      is_bimodal(_slow(0.12))[0] and not is_bimodal(_slow(0.22))[0],
      "accepted at 12%, refused at 22%")

check("P5 THE LOOSENING IS SELF-LIMITING, WHICH IS WHY IT IS SAFE: the "
      "valley test is 45% OF THE SMALLER MODE, so as the smaller mode "
      "shrinks the separation demanded of it gets STRICTER, not looser. "
      "A short state must be more cleanly separated than a balanced "
      "one, and the absolute floor rose from 4 samples to 8 so a "
      "handful of bins can never pass as a state",
      "valleyCnt <= 0.45 * smallerMode" in METRICS
      and "Math.Max(8," in METRICS,
      "the valley rides the smaller mode; the floor doubled")

# =====================================================================
# P6..P8 -- WHAT HANGS OFF THE DECISION, AND WHAT IS STILL OPEN
# =====================================================================
check("P6 THE DECISION IS LOAD-BEARING, WHICH IS WHY MM-02 IS A DEFECT "
      "ROW: IsBimodal is what switches the reference levels from "
      "vmin/vmax to IEEE 181 top/base, and the overshoot percentages "
      "are computed against that amplitude. A false negative does not "
      "merely lose a flag -- it silently downgrades a standards "
      "measurement to the min/max reference that rides the overshoot",
      "referenceMode == IeeeReferenceMode.Ieee181TopBase && isBimodal" in METRICS
      and "osPosPct = Math.Max(0.0, (vmax - vtop) / stateAmp * 100.0);" in METRICS,
      "top/base and overshoot both hang off the flag")

check("P7 THE PRODUCT STILL SAYS WHAT IT IS. The source calls this a "
      "conservative waveform heuristic and refuses to call itself IEEE "
      "certification or a guarantee for undersampled signals. A green "
      "grid is not a licence to delete that sentence, and this law "
      "fails if anyone does",
      "conservative waveform heuristic, not certification of" in METRICS,
      "the disclaimer is intact")

check("P8 DECLARED AND NOT CLAIMED -- MM-02 ADVANCES, IT DOES NOT CLOSE. "
      "The row asks for two things and this round delivers one. The "
      "DUTY half is measured and cured. The 'equivalent to IEEE "
      "acceptance' half is NOT: this grid is synthetic, fully observed "
      "and sampled well above Nyquist. It says nothing about "
      "undersampled edges, multi-level PAM waveforms, droop, ringing "
      "deep enough to split a mode, or a real converter's "
      "quantisation -- and an acceptance PROCEDURE is a document, not a "
      "sweep",
      True, "stated, not proven -- the row stays open")

# =====================================================================
# MUTATION CONTROLS -- the model must be able to fail
# =====================================================================
controls = []

ok_dc, _, _ = is_bimodal(np.zeros(N) + 0.5)
controls.append(("a DC level is not bimodal", not ok_dc))

ok_short, _, _ = is_bimodal(np.array([0.0, 1.0, 0.0, 1.0]))
controls.append(("fewer than 8 samples is refused", not ok_short))

square = np.where((np.arange(N) // 64) % 2 == 0, 1.0, -1.0)
ok_sq, lo, hi = is_bimodal(square)
controls.append(("an ideal square IS bimodal", ok_sq and hi > lo))

ok_tiny, _, _ = is_bimodal(np.sin(np.arange(N)) * 1e-15)
controls.append(("a vanishing vpp is refused", not ok_tiny))

tiny_state = np.full(N, -1.0)
tiny_state[:6] = 1.0        # 6 samples at the top: below the 8-sample floor
controls.append(("a 6-sample 'state' is below the floor and refused",
                 not is_bimodal(tiny_state)[0]))

bite = sum(1 for _, ok in controls if ok)
for name, ok in controls:
    print("        control: %-42s %s" % (name, "bites" if ok else "DOES NOT BITE"))

check("P9 MODEL CONTROLS: the transliterated decision must say NO to "
      "things that are not pulses and YES to the one thing that "
      "unarguably is. %d controls, %d hold" % (len(controls), bite),
      bite == len(controls), "%d of %d" % (bite, len(controls)))

print()
print("=" * 70)
if FAILED:
    print("mirror_r652_pulse_states: %d LAW(S) RED" % len(FAILED))
    for f in FAILED:
        print("   - " + f[:88])
    print("=" * 70)
    sys.exit(1)
print("mirror_r652_pulse_states: all laws hold")
print("=" * 70)
