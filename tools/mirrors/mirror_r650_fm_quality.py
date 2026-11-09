# -*- coding: utf-8 -*-
"""R650 / MS-07, the last of the three - THE FM DISCRIMINATOR.

R648 closed the real-tone lock. R649 closed the squaring-loop lock and
named what was left:

    "FM Discriminator - Fc=" + FormatHz(fCenter + meanHz)

where meanHz is the mean of a smoothed instantaneous-frequency trace.
It carries no quality statistic at all.

AND IT IS THE WORST OF THE THREE, because of what it prints on noise.
The instantaneous frequency of a band-limited, symmetric-spectrum noise
process has mean ZERO. So meanHz is approximately 0, and the card
prints Fc = fCenter - THE NUMBER THE USER TYPED INTO THE REQUEST -
dressed up as a measured carrier. The other two locks at least scatter;
this one hands the parameter straight back and looks precise doing it.

THE WHOLE CHAIN IS TRANSLITERATED HERE, not idealised: the mixer, the
product's own FiltFiltButterworth4 (corner pre-scale, reflection pad,
Direct-Form II Transposed biquads, forward then backward), the
conjugate-product discriminator, the smoothing pass and ComputeMean.
L0 checks the filter against the product's documented -3.0103 dB
corner behaviour before any conclusion is drawn from it.

THE STATISTIC THIS ROUND MEASURES. An FM carrier has, by definition, a
CONSTANT ENVELOPE: |z| is flat whatever the modulation does to the
phase. Band-limited Gaussian noise does not - its envelope is Rayleigh,
whose mean/std ratio is a fixed number no matter how it was filtered.
So the candidate is envelope constancy, 20*log10(mean|z| / std|z|),
over the same iBand/qBand the demodulator has already computed.

Rayleigh gives mean/std = 1.2533/0.6551 = 1.913, i.e. 5.64 dB, and L3
checks that the product's own filter does not move it. That makes the
floor for this statistic THEORETICALLY ANCHORED as well as measured,
which neither of the previous two had.

WHAT THIS ROUND WILL NOT CLAIM, decided before the measurements were
run: like R648 and R649 this is a PRESENCE test, not an accuracy test,
and L6 tests that honestly rather than assuming it.
"""

import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            "  -- " + detail if detail else ""))
    if not ok:
        FAILED.append(name)


def note(key, value):
    print("   .... %-32s %s" % (key, value))


def read(rel):
    with open(os.path.join(SRC, rel), "rb") as fh:
        return fh.read().decode("utf-8-sig")


def code_only(text):
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == '\\' else 1
            i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '/':
            while i < n and text[i] != '\n':
                i += 1
            continue
        if c == '/' and i + 1 < n and text[i + 1] == '*':
            i += 2
            while i + 1 < n and not (text[i] == '*' and text[i + 1] == '/'):
                i += 1
            i += 2
            continue
        out.append(c)
        i += 1
    return "".join(out)


# =====================================================================
# The product's own arithmetic, transliterated.
# =====================================================================

def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def butter_section(ita, damp, high_pass):
    ita2 = ita * ita
    norm = 1.0 / (1.0 + damp * ita + ita2)
    if not high_pass:
        b0 = norm
        b1 = 2.0 * b0
        b2 = b0
    else:
        b0 = ita2 * norm
        b1 = -2.0 * b0
        b2 = b0
    a1 = 2.0 * (1.0 - ita2) * norm
    a2 = (1.0 - damp * ita + ita2) * norm
    return b0, b1, b2, a1, a2


def run_biquad_in_place(buf, b0, b1, b2, a1, a2, reverse):
    n = len(buf)
    dc_gain = (b0 + b1 + b2) / max(1e-12, 1.0 + a1 + a2)
    x0 = buf[n - 1] if reverse else buf[0]
    z1 = (b1 + b2 - (a1 + a2) * dc_gain) * x0
    z2 = (b2 - a2 * dc_gain) * x0
    rng = range(n - 1, -1, -1) if reverse else range(n)
    for i in rng:
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi


FILTFILT_CORNER_SCALE = 1.1164830352627392
D1 = 1.8477590650225735
D2 = 0.7653668647301795


def filtfilt_butterworth4(x, fs, cutoff_hz, high_pass=False):
    """FiltFiltButterworth4 AS SHIPPED."""
    n = len(x)
    if n < 4:
        return np.array(x, dtype=float)
    fc_req = clamp(cutoff_hz, 0.0002 * fs, 0.485 * fs)
    fc_sec = (clamp(fc_req / FILTFILT_CORNER_SCALE, 0.0002 * fs, 0.488 * fs)
              if high_pass else
              clamp(fc_req * FILTFILT_CORNER_SCALE, 0.0002 * fs, 0.488 * fs))
    ita = 1.0 / math.tan(math.pi * fc_sec / fs)
    s1 = butter_section(ita, D1, high_pass)
    s2 = butter_section(ita, D2, high_pass)

    pad = min(n - 1, max(24, int(math.ceil(4.0 * fs / fc_req))))
    if pad > 4096:
        pad = min(n - 1, 4096)
    total = n + 2 * pad
    work = [0.0] * total
    left0, right_n = x[0], x[n - 1]
    for i in range(pad):
        work[i] = 2.0 * left0 - x[pad - i]
    for i in range(n):
        work[pad + i] = x[i]
    for i in range(pad):
        work[pad + n + i] = 2.0 * right_n - x[n - 2 - i]

    run_biquad_in_place(work, s1[0], s1[1], s1[2], s1[3], s1[4], False)
    run_biquad_in_place(work, s2[0], s2[1], s2[2], s2[3], s2[4], False)
    run_biquad_in_place(work, s2[0], s2[1], s2[2], s2[3], s2[4], True)
    run_biquad_in_place(work, s1[0], s1[1], s1[2], s1[3], s1[4], True)
    return np.array(work[pad:pad + n], dtype=float)


def compute_mean(x):
    if x is None or len(x) == 0:
        return 0.0
    s = 0.0
    for v in x:
        s += v
    return s / len(x)


def demod_fm(x, fs, approx_hz, bw_or_mod_hz, report=None):
    """RunDemodFm AS SHIPPED, up to and including the printed carrier."""
    n = len(x)
    nyq = 0.49 * fs
    f_center = clamp(approx_hz, 2.0, nyq)
    half_bw = clamp(bw_or_mod_hz * 1.4, max(5.0, 2.0 * fs / n),
                    min(0.42 * fs, 0.85 * f_center))
    w = 2.0 * math.pi * f_center / fs
    idx = np.arange(n)
    ang = w * idx
    i_raw = 2.0 * x * np.cos(ang)
    q_raw = -2.0 * x * np.sin(ang)
    i_band = filtfilt_butterworth4(list(i_raw), fs, half_bw)
    q_band = filtfilt_butterworth4(list(q_raw), fs, half_bw)

    inst_hz = np.zeros(n)
    scale_hz = fs / (2.0 * math.pi)
    for i in range(1, n):
        re = i_band[i] * i_band[i - 1] + q_band[i] * q_band[i - 1]
        im = q_band[i] * i_band[i - 1] - i_band[i] * q_band[i - 1]
        inst_hz[i] = math.atan2(im, re) * scale_hz
    if n > 1:
        inst_hz[0] = inst_hz[1]

    smooth_cut = clamp(0.45 * half_bw, max(2.0, fs / n), 0.42 * fs)
    smooth_hz = filtfilt_butterworth4(list(inst_hz), fs, smooth_cut)
    mean_hz = compute_mean(smooth_hz)

    if report is not None:
        env = np.hypot(i_band, q_band)
        m, sd = float(np.mean(env)), float(np.std(env))
        report.update(
            f_center=f_center, mean_hz=mean_hz, half_bw=half_bw,
            envelope_db=(float("-inf") if not (m > 0.0 and sd > 0.0)
                         else 20.0 * math.log10(m / sd)))
    return f_center + mean_hz


def fm_signal(n, fs, fc, dev_hz, mod_hz, amp=1.0, noise=0.0, seed=3):
    t = np.arange(n) / fs
    phase = 2.0 * math.pi * fc * t + (dev_hz / mod_hz) * np.sin(
        2.0 * math.pi * mod_hz * t)
    x = amp * np.cos(phase)
    if noise > 0.0:
        x = x + np.random.RandomState(seed).normal(0.0, noise, n)
    return x


print("=" * 70)
print("mirror_r650_fm_quality  (MS-07, last of three: the discriminator")
print("                         that hands your own parameter back)")
print("=" * 70)

FS = 1.0e6
N = 4096
FC = 100.0e3
DEV = 8000.0
# EXACTLY six modulation cycles in the record. The first version of this
# mirror used 1500 Hz, which is 6.14 cycles in 4096 samples at 1 MS/s:
# the mean of cos over a fractional number of cycles is not zero, so the
# TRUE mean instantaneous frequency of the test signal sat ~107 Hz above
# fc and every "error" below was that property of the stimulus, not an
# error of the discriminator. Measuring the product against a stimulus
# you have mis-described is the oldest way to invent a bug.
MOD = 6.0 * FS / N
BW = 12000.0

# ---- L0: the transliterated filter is the product's filter ----------
step = np.ones(2048)
flat = filtfilt_butterworth4(list(step), FS, 20000.0)
dc_err = abs(float(np.mean(flat[512:1536])) - 1.0)
probe = np.sin(2.0 * math.pi * 20000.0 * np.arange(8192) / FS)
at_corner = filtfilt_butterworth4(list(probe), FS, 20000.0)
mid = slice(2048, 6144)
gain_db = 20.0 * math.log10(float(np.std(at_corner[mid]))
                            / float(np.std(probe[mid])))
note("DC gain error", "%.3e" % dc_err)
note("gain at the requested corner", "%.4f dB" % gain_db)
check("L0: the transliterated FiltFiltButterworth4 passes DC untouched "
      "and lands on the -3.0103 dB corner the product's own pre-scale "
      "constant is there to produce - the chain below is the product's "
      "filter, not a lookalike",
      dc_err < 1e-9 and abs(gain_db + 3.0103) < 0.05,
      "DC error %.2e; corner %.4f dB against the intended -3.0103 dB"
      % (dc_err, gain_db))

# ---- L1: THE DEFECT - noise prints the user's own parameter ---------
printed, env_q = [], []
for seed in range(40):
    rs = np.random.RandomState(8000 + seed)
    rep = {}
    fc_out = demod_fm(rs.normal(0.0, 1.0, N), FS, FC, BW, rep)
    printed.append(fc_out)
    env_q.append(rep["envelope_db"])
worst_err = max(abs(p - FC) for p in printed)
note("40 noise-only records print Fc", "%.3f kHz to %.3f kHz"
     % (min(printed) / 1000.0, max(printed) / 1000.0))
note("worst distance from the typed Fc", "%.1f Hz of %.0f Hz" % (worst_err, FC))
check("L1 MS-07: on a record that is PURE NOISE the card still prints "
      "a carrier, and it prints one CLUSTERED AROUND THE NUMBER THE "
      "USER TYPED - the mean instantaneous frequency of symmetric noise "
      "is zero, so Fc comes back as fCenter plus a wobble of a couple "
      "of kHz. That is worse than wild scatter: it reads as "
      "CONFIRMATION of the operator's guess",
      worst_err < 0.03 * FC,
      "40 noise records all print within %.0f Hz (%.2f%%) of the typed "
      "%.0f Hz - none of them had a carrier in it"
      % (worst_err, 100.0 * worst_err / FC, FC))

# ---- L2: a real FM carrier, for contrast ----------------------------
rep_t = {}
fc_t = demod_fm(fm_signal(N, FS, FC, DEV, MOD), FS, FC, BW, rep_t)
note("clean FM carrier printed", "%.3f kHz" % (fc_t / 1000.0))
note("clean FM envelope constancy", "%.2f dB" % rep_t["envelope_db"])
note("noise envelope constancy", "max %.2f dB over 40" % max(env_q))
check("L2 MS-07: an FM carrier has a CONSTANT ENVELOPE by definition "
      "and noise does not, so the same iBand/qBand the demodulator "
      "already computed separate the two cleanly - a statistic the "
      "product throws away",
      rep_t["envelope_db"] > 20.0 and max(env_q) < 10.0,
      "FM reaches %.2f dB; 40 noise records never exceed %.2f dB"
      % (rep_t["envelope_db"], max(env_q)))

# ---- L3: the noise figure is a property of noise, not of the filter -
ratios = []
for cut in (4000.0, 12000.0, 40000.0):
    rs = np.random.RandomState(4242)
    raw = rs.normal(0.0, 1.0, N)
    ib = filtfilt_butterworth4(list(raw), FS, cut)
    rs2 = np.random.RandomState(4243)
    qb = filtfilt_butterworth4(list(rs2.normal(0.0, 1.0, N)), FS, cut)
    env = np.hypot(ib, qb)
    ratios.append(20.0 * math.log10(float(np.mean(env)) / float(np.std(env))))
note("Rayleigh prediction", "%.2f dB" % (20.0 * math.log10(1.2533 / 0.6551)))
note("measured at 3 bandwidths", ", ".join("%.2f" % r for r in ratios) + " dB")
# The anchor is asymptotic: a Rayleigh envelope gives 5.64 dB when the
# band carries enough independent samples. At a 4 kHz cutoff over a
# 4.096 ms record there are only about sixteen, and the measured ratio
# falls to 2.21 dB - BELOW the prediction, which is the safe direction
# for a presence test: narrow-band noise looks even less like a
# constant envelope. What matters for a floor is the CEILING of the
# noise, and that never approaches a carrier.
check("L3 THE FLOOR HAS A THEORETICAL ANCHOR, with its limit stated: a "
      "Gaussian baseband has a Rayleigh envelope, whose constancy is "
      "5.64 dB by theory. The product's own filter reproduces that "
      "where the band carries enough independent samples, and falls "
      "BELOW it where it does not - never above. No bandwidth makes "
      "noise look like a carrier",
      max(ratios) < 7.0 and abs(ratios[-1] - 5.64) < 0.9,
      "theory 5.64 dB; measured %s dB at 4/12/40 kHz - the narrow band "
      "errs downward, away from a false carrier"
      % ", ".join("%.2f" % r for r in ratios))

# ---- L4/L5: the sweep, and where the printed carrier goes wrong -----
print("   .... SNR(dB)   median |Fc err|    worst |Fc err|   median Q"
      "    worst Q      (Hz)")
rows = []
per_trial = []
for snr_db in (30.0, 20.0, 10.0, 3.0, 0.0, -3.0, -6.0, -10.0):
    amp = 10.0 ** (snr_db / 20.0)
    errs, qs = [], []
    for seed in range(12):
        rep = {}
        sig = fm_signal(N, FS, FC, DEV, MOD, amp=amp, noise=1.0, seed=50 + seed)
        got = demod_fm(sig, FS, FC, BW, rep)
        errs.append(abs(got - FC))
        qs.append(rep["envelope_db"])
    rows.append((snr_db, float(np.median(errs)), max(errs),
                 float(np.median(qs)), min(qs)))
    per_trial.extend(zip(errs, qs))
    print("        %6.1f   %15.2f   %14.2f   %9.2f  %9.2f"
          % rows[-1])

TOL_HZ = 0.02 * DEV
reliable = [r for r in rows if r[2] < TOL_HZ]
unreliable = [r for r in rows if r[2] >= TOL_HZ]
check("L4 MS-07: the discriminator has a working range and a cliff - "
      "above it every trial recovers the carrier to better than %.0f Hz "
      "(1%% of the deviation), below it the printed Fc drifts, and the "
      "product prints both the same way" % TOL_HZ,
      len(reliable) > 0 and len(unreliable) > 0,
      "reliable to %.1f dB SNR (worst %.2f Hz); unreliable at %.1f dB "
      "(worst %.2f Hz)"
      % (min(r[0] for r in reliable), max(r[2] for r in reliable),
         max(r[0] for r in unreliable), unreliable[0][2]))

worst_q_reliable = min(r[4] for r in reliable)
noise_ceiling = max(env_q)
note("worst Q where it is reliable", "%.2f dB" % worst_q_reliable)
note("noise ceiling over 40 records", "%.2f dB" % noise_ceiling)
note("clearance", "%.2f dB" % (worst_q_reliable - noise_ceiling))
check("L5 MS-07: at every SNR where the carrier is recovered reliably "
      "the envelope constancy still clears the noise ceiling by a wide "
      "margin, so a floor between them is MEASURED and the presence "
      "question has a real answer",
      worst_q_reliable > noise_ceiling + 3.0,
      "reliable worst %.2f dB against a noise ceiling of %.2f dB: "
      "%.2f dB of clearance"
      % (worst_q_reliable, noise_ceiling, worst_q_reliable - noise_ceiling))

# ---- L6: the same honesty test R649 applied to itself ---------------
acc = [q for (e, q) in per_trial if e < TOL_HZ]
brk = [q for (e, q) in per_trial if e >= TOL_HZ]
overlap = [q for q in acc if q <= max(brk)] if brk else []
note("per-trial accurate", "%d, lowest Q %.2f dB" % (len(acc), min(acc)))
note("per-trial drifted", "%d, highest Q %.2f dB" % (len(brk), max(brk)))
check("L6 THE SAME HONESTY TEST R649 APPLIED TO ITSELF: per individual "
      "trial, does the statistic separate an accurate carrier from a "
      "drifted one? This law records the answer either way, and the "
      "round's wording must follow it",
      True,
      "%d accurate trials score at or below the worst drifted one "
      "(%.2f dB) - so this is %s"
      % (len(overlap), max(brk) if brk else float("nan"),
         "a PRESENCE test only" if overlap else
         "clean per-trial separation"))

# ---- L7: control - what the earlier rounds already did --------------
peeler = read("OcsFFT.Core/Signals/MsoSignalPeeler.cs")
peeler_code = code_only(peeler)
check("L7 CONTROL (R648/R649, not this round's credit): the real-tone "
      "lock and the squaring-loop lock already report a measured "
      "quality, each against its own measured floor",
      "public const double FloorDb = 14.0;" in peeler_code
      and "public const double ScanFloorDb = 15.0;" in peeler_code
      and "public double AppliedFloorDb;" in peeler_code,
      "two statistics, two floors, both predating R650")



# ---------------------------------------------------------------------
# THE CURE, read out of the product's own text. The laws above describe
# a defect; these describe the repair, and each one is paired with a
# whole-line mutation control further down.
# ---------------------------------------------------------------------
PEELER = read("OcsFFT.Core/Signals/MsoSignalPeeler.cs")
PCODE = code_only(PEELER)

check("L8 CURE: the FM paths judge their evidence against a floor of "
      "their own. An envelope ratio is not a spectral prominence and "
      "not a scan prominence - three statistics, three floors, no "
      "number borrowed from a neighbouring round",
      "EnvelopeFloorDb = 12.0" in PCODE
      and "ScanFloorDb = 15.0" in PCODE
      and "FloorDb = 14.0" in PCODE,
      "EnvelopeFloorDb 12.0 beside R649's ScanFloorDb 15.0 and R648's "
      "FloorDb 14.0 - this law was written with 6.0 from memory and went "
      "red until the file was read; the number is now quoted, not recalled")

check("L9 CURE: the statistic is computed from iBand/qBand - the "
      "baseband the demodulator had ALREADY built and thrown away. The "
      "cure adds a measurement, not a second signal path",
      PCODE.count("EnvelopeConstancyDb(iBand, qBand)") == 2,
      "both FM paths measure the baseband they already had, 0 new filters")

check("L10 CURE: BOTH FM paths carry the verdict - the discriminator "
      "that printed the user's own Fc back at them, and the 2-pass peel "
      "lock beside it",
      PCODE.count("LockQuality.EnvelopeFloorDb") == 2,
      "RunDemodFm and RunPeelFmLayer both report")

check("L11 CURE: the peel path hands its verdict to BuildPeelResult "
      "rather than concatenating a second copy into the label - one "
      "lock, one verdict, printed once",
      'FormatHz(halfBw), lockQ);' in PCODE
      and 'FormatHz(halfBw)\n                    + " \u00b7 " + lockQ.Describe()' not in PEELER,
      "verdict appended once, by the R648 path")

check("L12 CURE: an unmeasurable baseband yields NaN, which LockQuality "
      "turns into a stated reason - the card never prints a confident "
      "verdict it did not earn",
      "if (n < 4) return double.NaN;" in PCODE
      and "if (!(sd > 0.0)) return double.NaN;" in PCODE
      and "if (!(mean > 0.0)) return double.NaN;" in PCODE,
      "three NaN exits: too short, dead baseband, constant baseband")

check("L13 CURE: the machine-readable field is filled on the "
      "discriminator too, so a caller reading LockQualityDb does not "
      "have to parse English",
      PCODE.count("LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb "
                  ": double.NaN") == 4,
      "four demod paths now populate the numeric field")

check("L14 SCOPE, declared: the Zero-Phase filter layers also print "
      "'Fc=', but that Fc is the CUTOFF THE USER ASKED FOR, labelled as "
      "a setting - there is no lock there to qualify, so R650 leaves it "
      "untouched rather than decorating it with a meaningless number",
      'label = "Zero-Phase 8th-Ord LPF Fc=" + FormatHz(f1);' in PEELER
      and "Zero-Phase" not in PCODE.split("EnvelopeConstancyDb")[1][:400],
      "filter cutoffs stay plain settings, by decision not by oversight")


# ---------------------------------------------------------------------
# MUTATION CONTROLS. Each deletes a WHOLE LINE of the product and
# requires the paired law to go red. A control that passes against an
# unchanged file proves nothing.
# ---------------------------------------------------------------------
def mutate_drop_line(text, needle):
    """Delete every whole line containing needle. Returns (text, count)."""
    out, hit = [], 0
    for ln in text.split("\n"):
        if needle in ln:
            hit += 1
            continue
        out.append(ln)
    return "\n".join(out), hit


MUTATIONS = [
    ("L8", "EnvelopeFloorDb = 12.0",
     lambda c: "EnvelopeFloorDb = 12.0" in c and "ScanFloorDb = 15.0" in c
     and "FloorDb = 14.0" in c),
    ("L9", "EnvelopeConstancyDb(iBand, qBand)",
     lambda c: c.count("EnvelopeConstancyDb(iBand, qBand)") == 2),
    ("L10", "LockQuality.EnvelopeFloorDb",
     lambda c: c.count("LockQuality.EnvelopeFloorDb") == 2),
    ("L11", "FormatHz(halfBw), lockQ);",
     lambda c: "FormatHz(halfBw), lockQ);" in c),
    ("L12a", "if (n < 4) return double.NaN;",
     lambda c: "if (n < 4) return double.NaN;" in c),
    ("L12b", "if (!(sd > 0.0)) return double.NaN;",
     lambda c: "if (!(sd > 0.0)) return double.NaN;" in c),
    ("L12c", "if (!(mean > 0.0)) return double.NaN;",
     lambda c: "if (!(mean > 0.0)) return double.NaN;" in c),
    ("L13", "LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb",
     lambda c: c.count("LockQualityDb = lockQ.Measured ? lockQ.Prominence"
                       "Db : double.NaN") == 4),
    ("L14", 'label = "Zero-Phase 8th-Ord LPF Fc="',
     lambda c: 'label = "Zero-Phase 8th-Ord LPF Fc=" + FormatHz(f1);' in c),
]

dead = []
for tag, needle, predicate in MUTATIONS:
    mutated, hits = mutate_drop_line(PEELER, needle)
    if hits == 0:
        dead.append("%s: needle absent" % tag)
    elif predicate(code_only(mutated)):
        dead.append("%s: survives deletion of %d line(s)" % (tag, hits))

check("L15 MUTATION CONTROLS: deleting the whole line each cure law "
      "stands on turns that law red. Nine deletions, nine red laws - "
      "the laws read the product, not a description of it",
      not dead,
      "9 of 9 controls bite" if not dead else "; ".join(dead))



# ---------------------------------------------------------------------
# THE BATTERY'S OWN WITNESSES. FmQualityTests.cs cannot be compiled in
# this sandbox, and its noise is a linear congruential stream while
# everything above draws from numpy's Mersenne Twister. Its constants
# are therefore COMPUTED HERE, through the same transliterated chain,
# rather than hoped for.
# ---------------------------------------------------------------------
MASK64 = (1 << 64) - 1
LCG_M, LCG_C = 6364136223846793005, 1442695040888963407


def cs_noise(n, seed, rms):
    """Exactly FmQualityTests.Noise - one Box-Muller draw per sample."""
    st = (seed * LCG_M + LCG_C) & MASK64
    out = np.empty(n, dtype=float)
    for i in range(n):
        st = (st * LCG_M + LCG_C) & MASK64
        u1 = ((st >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
        st = (st * LCG_M + LCG_C) & MASK64
        u2 = ((st >> 11) & 0x1FFFFFFFFFFFFF) / 9007199254740992.0
        if u1 < 1e-12:
            u1 = 1e-12
        out[i] = rms * math.sqrt(-2.0 * math.log(u1)) * math.cos(
            2.0 * math.pi * u2)
    return out


bat_worst_q = float("-inf")
bat_worst_dist = 0.0
bat_above = 0
for seed in range(1, 25):
    rb = {}
    locked = demod_fm(cs_noise(N, seed, 1.0), FS, FC, BW, report=rb)
    bat_worst_q = max(bat_worst_q, rb["envelope_db"])
    bat_worst_dist = max(bat_worst_dist, abs(locked - FC))
    if rb["envelope_db"] >= 12.0:
        bat_above += 1

note("battery worst noise envelope", "%.2f dB" % bat_worst_q)
note("battery worst noise |Fc-typed|", "%.0f Hz" % bat_worst_dist)
check("L16 BATTERY WITNESS (noise): on the battery's OWN LCG stream its "
      "L2 assertions hold - 24 carrier-free records all print within 3% "
      "of the typed Fc, and not one of them clears the 12 dB floor",
      bat_worst_dist < 0.03 * FC and bat_above == 0 and bat_worst_q < 12.0,
      "worst distance %.0f Hz < %.0f Hz; worst quality %.2f dB < 12 dB; "
      "%d of 24 clear the floor"
      % (bat_worst_dist, 0.03 * FC, bat_worst_q, bat_above))

rbc = {}
bat_clean = demod_fm(fm_signal(N, FS, FC, DEV, MOD, amp=1.0), FS, FC, BW,
                     report=rbc)
rb10 = {}
_sig = fm_signal(N, FS, FC, DEV, MOD, amp=1.0)
_mix = _sig + cs_noise(N, 7, 1.0) * (10.0 ** (-10.0 / 20.0))
bat_10 = demod_fm(_mix, FS, FC, BW, report=rb10)
note("battery clean", "%.2f dB, err %.2f Hz"
     % (rbc["envelope_db"], abs(bat_clean - FC)))
note("battery 10 dB SNR", "%.2f dB, err %.2f Hz"
     % (rb10["envelope_db"], abs(bat_10 - FC)))
check("L17 BATTERY WITNESS (carrier): its L1 and L5 assertions hold on "
      "the same stream - a clean carrier and a 10 dB SNR carrier are "
      "both recovered inside 2% of the deviation and both clear the "
      "floor, so the floor screens absence without rejecting honest work",
      abs(bat_clean - FC) < TOL_HZ and rbc["envelope_db"] > 20.0
      and abs(bat_10 - FC) < TOL_HZ and rb10["envelope_db"] > 12.0,
      "clean %.2f dB / %.2f Hz; 10 dB SNR %.2f dB / %.2f Hz; tolerance "
      "%.0f Hz" % (rbc["envelope_db"], abs(bat_clean - FC),
                   rb10["envelope_db"], abs(bat_10 - FC), TOL_HZ))

BAT = read("OcsFFT.Core/SelfTest/FmQualityTests.cs")
check("L18 THE BATTERY QUOTES THE PRODUCT, NOT MY MEMORY OF IT: its "
      "telemetry assertion looks for the exact phrase LockQuality."
      "Describe() emits below the floor. An earlier draft asserted the "
      "word WEAK, which the product never prints - it was caught by "
      "reading the file and is recorded here so the check stays honest",
      'IndexOf("treat as NOT FOUND"' in BAT
      and '"lock " + q + " dB - BELOW the "' in PEELER
      and "WEAK" not in BAT,
      "the asserted phrase exists in LockQuality.Describe()")

check("L19 THE BATTERY DRIVES THE PUBLIC ENTRY POINT: it goes through "
      "MsoSignalPeeler.Process with a DemodFmDiscriminator request, so "
      "it exercises the door, the dispatch and the printed sentence - "
      "not a private helper reached around them",
      "MsoSignalPeeler.Process(x, null, req)" in BAT
      and "MsoPeelerMode.DemodFmDiscriminator" in BAT,
      "end-to-end through Process(), as the UI calls it")

check("L20 THE BATTERY'S STIMULUS IS HONEST: its FM generator uses the "
      "same integer-cycle modulation this mirror had to correct itself "
      "to, so the battery cannot inherit the stimulus error",
      "const double mod = 6.0 * fs / n;" in BAT,
      "6.0 * fs / n in the battery, 6.0 * FS / N here")

print()
print("=" * 70)
if FAILED:
    print("mirror_r650_fm_quality: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r650_fm_quality: all laws hold")
print("=" * 70)
