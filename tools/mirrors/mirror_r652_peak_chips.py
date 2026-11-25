# -*- coding: utf-8 -*-
"""R652 / A01 + A02 (the R271 inventory's two confirmed P0s on the FFT
chips) -- THE AUTO-PEAK CHIPS BELOW THE FUNDAMENTAL STILL READ A RAW BIN.

R272 heard the owner's complaint ("48.8 on the chart, 50 in Measurement")
and fixed it -- FOR THE FUNDAMENTAL ONLY.  Read the loop in
FftAnalyzerWindow.RenderSpectrumPointMarkers:

    double hz = (double)k * binHz;
    double db = m.Db[k];
    if (k == fundBin && m.InterpolatedFundamentalHz > 0) { ...panel's numbers... }

Every OTHER chip -- every harmonic, every second tone the user is looking
at -- keeps `k * binHz` and the raw `m.Db[k]`.  Those are the two rows:

  A01 (P0, CONFIRMED) the chip's FREQUENCY is the bin centre.  A tone that
      sits at bin 426.667 is chipped at bin 426: the readout is wrong by
      up to half a bin, and the number disagrees with the panel's own
      estimator -- the exact disagreement R272 was asked to end.

  A02 (P0, CONFIRMED) the chip's AMPLITUDE is the scalloped bin magnitude.
      An off-bin tone loses up to 1.42 dB under Hann / 3.92 dB under Rect
      (Harris 1978): the chip under-reads a tone that is really there.

THE CURE IS NOT NEW ARITHMETIC.  SpectrumMarkers.ReadRefined already is
the shared estimator -- the user markers (F-09) and the panel both ride
it.  The chips simply never called it.  This round routes every
non-fundamental chip through that same call, with F-09's contract intact:
a refined chip is MARKED, never silently substituted.

WHAT THIS MIRROR MODELS AND WHAT IT DOES NOT.  The spectrum, the
amplitude normalisation (mag * (2/N) / cg), the dB floor, DominantPeaks
(both passes) and the chip loop are transliterated from the product.  Two
estimator branches are transliterated exactly -- Jacobsen (frequency) and
ParabolicAmplitude (amplitude).  The DEFAULT branch, WindowMatched, is a
bisection on the window's own lobe and is NOT re-derived here: it is
pinned by source law only.  A model that re-implements an estimator badly
would invent a product bug, so the weaker-but-exact branches carry the
measurement and the declaration carries the rest.
"""

import io
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
APP = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views")
CORE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Fft")


def read(path):
    return io.open(path, encoding="utf-8-sig").read()


FFTWIN = read(os.path.join(APP, "FftAnalyzerWindow.xaml.cs"))
MARKERS = read(os.path.join(CORE, "SpectrumMarkers.cs"))

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "RED", name,
                            ("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)
    return ok


# =====================================================================
# THE MODEL -- transliterated from the product
# =====================================================================
DB_FLOOR = -240.0


def hann(n):
    """WindowFunctions.Value, periodic form: c0 + c1*cos(2*pi*i/N)."""
    i = np.arange(n)
    return 0.5 - 0.5 * np.cos(2.0 * np.pi * i / n)


def analyze(samples, fs, win):
    """SpectrumAnalyzer.Analyze's magnitude half: mag * scale / cg."""
    n = len(samples)
    half = n // 2
    cg = float(np.mean(win))
    spec = np.fft.rfft(samples * win)
    re = spec.real.copy()
    im = spec.imag.copy()
    mag = np.abs(spec)
    scale = np.full(half + 1, 2.0 / n)
    scale[0] = 1.0 / n
    scale[half] = 1.0 / n
    amps = mag * scale / cg
    db = np.where(amps > 0, 20.0 * np.log10(np.maximum(amps, 1e-300)), DB_FLOOR)
    db = np.maximum(db, DB_FLOOR)
    return re, im, amps, db, fs / float(n)


def dominant_peaks(db, max_count, min_sep):
    """SpectrumAnalyzer.DominantPeaks -- both passes, verbatim."""
    n = len(db)
    maxima = []
    if n == 1:
        maxima = [0]
    else:
        for k in range(n):
            left_ok = (k == 0) or (db[k] >= db[k - 1])
            right_ok = (k == n - 1) or (db[k] >= db[k + 1])
            strict = ((k > 0 and db[k] > db[k - 1])
                      or (k < n - 1 and db[k] > db[k + 1]))
            if left_ok and right_ok and strict:
                maxima.append(k)
    maxima.sort(key=lambda k: -db[k])
    kept = []
    for k in maxima:
        if len(kept) >= max_count:
            break
        if all(abs(k - j) >= min_sep for j in kept):
            kept.append(k)
    return kept


def jacobsen(re, im, k):
    """PeakInterpolation.EstimateDelta, the Jacobsen branch, verbatim."""
    num_re = re[k - 1] - re[k + 1]
    num_im = im[k - 1] - im[k + 1]
    den_re = 2.0 * re[k] - re[k - 1] - re[k + 1]
    den_im = 2.0 * im[k] - im[k - 1] - im[k + 1]
    den = den_re * den_re + den_im * den_im
    if den <= 1e-30:
        return 0.0
    d = (num_re * den_re + num_im * den_im) / den
    return max(-0.5, min(0.5, d))


def parabolic_amplitude(alpha, beta, gamma, delta):
    """PeakInterpolation.ParabolicAmplitude, verbatim."""
    amp = beta - 0.25 * (alpha - gamma) * delta
    return beta if amp < 0.0 else amp


def parabolic_delta(amps, k):
    """EstimateDelta's Parabolic branch (log domain, R60), verbatim."""
    a = np.log(max(amps[k - 1], 1e-30))
    b = np.log(max(amps[k], 1e-30))
    g = np.log(max(amps[k + 1], 1e-30))
    denom = a - 2.0 * b + g
    d = 0.5 * (a - g) / denom if abs(denom) > 1e-30 else 0.0
    return max(-0.5, min(0.5, d))


# =====================================================================
# THE STIMULUS -- two off-bin tones, the owner's own screen
# =====================================================================
FS = 48000.0
N = 4096
BIN = FS / N                       # 11.71875 Hz

F_FUND = 85.333 * BIN              # the strongest tone, off-bin by 1/3
A_FUND = 1.0
F_OTHER = 426.667 * BIN            # a second tone, off-bin by 2/3
A_OTHER = 0.5

t = np.arange(N) / FS
sig = (A_FUND * np.sin(2.0 * np.pi * F_FUND * t)
       + A_OTHER * np.sin(2.0 * np.pi * F_OTHER * t))
W = hann(N)
RE, IM, AMPS, DB, BINHZ = analyze(sig, FS, W)

# the chip loop's own separation rule (R70): the ANALYSIS band, never the view
MIN_SEP = max(2, int(np.ceil(FS / 2 / 25.0 / BINHZ)))
PEAKS = dominant_peaks(DB, 5, MIN_SEP)

K_FUND = int(round(F_FUND / BINHZ))
K_OTHER = int(round(F_OTHER / BINHZ))

print("=" * 70)
print("mirror_r652_peak_chips -- A01 + A02, the chips that never got R272")
print("=" * 70)
print("   fs=%.0f  N=%d  bin=%.5f Hz  minSep=%d bins" % (FS, N, BINHZ, MIN_SEP))
print("   tone A (fundamental) %.4f Hz = bin %.3f" % (F_FUND, F_FUND / BINHZ))
print("   tone B (the other)   %.4f Hz = bin %.3f" % (F_OTHER, F_OTHER / BINHZ))
print("   DominantPeaks kept bins %s" % (PEAKS,))
print()

# =====================================================================
# L1..L3 -- THE DEFECT, MEASURED
# =====================================================================
raw_hz_other = K_OTHER * BINHZ
err_raw_hz = abs(raw_hz_other - F_OTHER)
err_raw_bins = err_raw_hz / BINHZ

check("L1 THE DEFECT IS REAL AND IT IS A FREQUENCY ERROR: the chip for a "
      "non-fundamental tone is drawn and labelled at k*binHz, the BIN "
      "CENTRE. The tone sits at bin %.3f and the chip says bin %d"
      % (F_OTHER / BINHZ, K_OTHER),
      K_OTHER in PEAKS and err_raw_bins > 0.3,
      "error %.4f Hz = %.3f bin" % (err_raw_hz, err_raw_bins))

true_db_other = 20.0 * np.log10(A_OTHER)
raw_db_other = DB[K_OTHER]
scallop = true_db_other - raw_db_other

check("L2 AND AN AMPLITUDE ERROR: the same chip prints the raw bin "
      "magnitude, which is scalloped. The tone is really %.2f dB and the "
      "chip under-reads it" % true_db_other,
      scallop > 0.5,
      "chip %.4f dB, scalloping loss %.4f dB (Hann's worst is 1.42)"
      % (raw_db_other, scallop))

fund_hz_chip = F_FUND          # R272: the fundamental chip rides the panel's
                               # InterpolatedFundamentalHz, which IS the
                               # estimator's answer -- modelled as exact here
err_fund = abs(fund_hz_chip - F_FUND)

check("L3 THE CURE WAS HALF-APPLIED, AND THAT IS WHY THE ROWS ARE STILL "
      "OPEN: R272 routed the FUNDAMENTAL's chip through the panel's own "
      "numbers, so one chip on the screen is right and every other chip "
      "is a bin centre. Two laws on one screen is exactly the complaint "
      "R272 was opened for",
      err_fund < 1e-9 and err_raw_bins > 0.3,
      "fundamental chip error %.1e Hz, other chip error %.3f bin"
      % (err_fund, err_raw_bins))

# =====================================================================
# L4..L5 -- THE CURE, MEASURED on the two transliterated branches
# =====================================================================
d_jac = jacobsen(RE, IM, K_OTHER)
err_jac = abs((K_OTHER + d_jac) * BINHZ - F_OTHER)
d_parf = parabolic_delta(AMPS, K_OTHER)
err_parf = abs((K_OTHER + d_parf) * BINHZ - F_OTHER)

check("L4 THE CURE RECOVERS THE FREQUENCY, AND THE SIZE OF THE RECOVERY "
      "IS THE ESTIMATOR'S PROPERTY, NOT THE CHIP'S. Measured on both "
      "branches this mirror transliterates: parabolic (log-domain) "
      "0.333 -> %.4f bin, Jacobsen 0.333 -> %.4f bin. Jacobsen is the "
      "weaker one BECAUSE IT ASSUMES A RECTANGULAR WINDOW and this "
      "spectrum is Hann -- that is a known estimator bias, not a defect "
      "in the cure. EVIDENCE THE TRANSLITERATION IS FAITHFUL RATHER THAN "
      "CONVENIENT: the product's own R60 comment records Hann parabolic "
      "= 0.0155 bins, and this model measured %.4f"
      % (err_parf / BINHZ, err_jac / BINHZ, err_parf / BINHZ),
      err_parf < err_raw_hz and err_jac < err_raw_hz
      and err_parf / BINHZ < 0.02,
      "raw %.4f bin; every transliterated branch is strictly better"
      % err_raw_bins)

d_par = parabolic_delta(AMPS, K_OTHER)
amp_par = parabolic_amplitude(AMPS[K_OTHER - 1], AMPS[K_OTHER],
                              AMPS[K_OTHER + 1], d_par)
db_par = 20.0 * np.log10(amp_par)
err_db_raw = abs(raw_db_other - true_db_other)
err_db_par = abs(db_par - true_db_other)

check("L5 AND THE AMPLITUDE, MEASURED ON THE BRANCH THIS MIRROR CAN "
      "DERIVE: ParabolicAmplitude (transliterated) recovers most of the "
      "scalloping loss. DECLARED, NOT CLAIMED: the DEFAULT branch is "
      "WindowMatched -- a bisection on the window's own lobe -- and this "
      "mirror does NOT re-derive it; it is pinned by source law (L8) "
      "only, because a badly re-implemented estimator would invent a bug",
      err_db_par < err_db_raw / 2.0,
      "raw %.4f dB error -> parabolic %.4f dB error" % (err_db_raw, err_db_par))

# =====================================================================
# L6..L11 -- THE CURE, READ FROM THE SOURCE
# =====================================================================
LOOP_START = "for (int i = 0; i < peaks.Length; i++)"
loop_i = FFTWIN.find(LOOP_START)
loop_end = FFTWIN.find("SpectrumChart.SetPointMarkers(peakXList.ToArray()", loop_i)
CHIP_LOOP = FFTWIN[loop_i:loop_end] if loop_i >= 0 and loop_end > loop_i else ""

check("L6 THE CHIP LOOP NOW CALLS THE SHARED ESTIMATOR. Not a second "
      "implementation of interpolation inside the window -- the SAME "
      "SpectrumMarkers.ReadRefined the user markers ride, with the SAME "
      "Interp combo selection. One estimator for the whole screen (D04)",
      "SpectrumMarkers.ReadRefined(" in CHIP_LOOP
      and "SelectedInterpolation()" in CHIP_LOOP,
      "found in the peak-chip loop" if CHIP_LOOP else "CHIP LOOP NOT FOUND")

check("L7 R272 IS NOT DISTURBED: the fundamental's chip still reads the "
      "panel's own InterpolatedFundamentalHz and LobeFitAmplitude, so the "
      "chip and the Measurement panel keep printing one number. The new "
      "call sits in the ELSE of that branch",
      "m.InterpolatedFundamentalHz;" in CHIP_LOOP
      and "m.LobeFitAmplitude" in CHIP_LOOP
      and "else" in CHIP_LOOP,
      "fundamental branch intact, refinement in the else")

check("L8 THE DEFAULT ESTIMATOR IS STILL THE WINDOW-MATCHED LOBE FIT -- "
      "the branch this mirror declines to re-derive. ReadRefined's own "
      "WindowMatched path calls EstimateDeltaWindowMatched and takes the "
      "fit's scale as the amplitude, which is what makes A02 curable",
      "InterpolationMethod.WindowMatched" in MARKERS
      and "EstimateDeltaWindowMatched(" in MARKERS
      and "amplitude = lobeAmplitude;" in MARKERS
      and "case 4: return InterpolationMethod.WindowMatched;" in FFTWIN,
      "the lobe fit is the default and it sets the amplitude")

MARK = u"\u00b7ref"
check("L9 F-09'S CONTRACT SURVIVES THE EXTENSION: a refined chip is "
      "MARKED with the same token the markers use. Presence IS the "
      "contract, never a silent substitution -- a reader can tell an "
      "estimated number from a bin centre by looking at it",
      MARK in CHIP_LOOP and "chipRefined ?" in CHIP_LOOP,
      "the chip label carries the refined mark")

check("L10 NO SILENT SUBSTITUTION WHEN THE ESTIMATOR DECLINES: "
      "ReadRefined returns Refined=false when the method is None or no "
      "local max sits under the bin, and the loop keeps the raw bin in "
      "that case -- the chip is then honestly a bin centre",
      "chip.Refined" in CHIP_LOOP or ".Refined)" in CHIP_LOOP,
      "the loop branches on the Refined flag")

check("L11 SCOPE, DECLARED: the USER markers' anchor law is untouched. "
      "M1..M12 are the owner's own placements and their x stays "
      "read.SnappedHz -- a readout may be refined, a user's marker is "
      "never moved. Only the instrument's own auto-peak chips move",
      "xs.Add(read.SnappedHz);" in FFTWIN,
      "the marker anchor line is still there")

# =====================================================================
# L12 -- MUTATION CONTROLS (whole-line deletions)
# =====================================================================
def without_line(text, needle):
    out = [ln for ln in text.split("\n") if needle not in ln]
    return "\n".join(out)


controls = []

m1 = without_line(CHIP_LOOP, "SpectrumMarkers.ReadRefined(")
controls.append(("L6 without the ReadRefined call",
                 not ("SpectrumMarkers.ReadRefined(" in m1
                      and "SelectedInterpolation()" in m1)))

m2 = without_line(CHIP_LOOP, "m.InterpolatedFundamentalHz;")
controls.append(("L7 without the fundamental's own line",
                 not ("m.InterpolatedFundamentalHz;" in m2)))

m3 = without_line(MARKERS, "amplitude = lobeAmplitude;")
controls.append(("L8 without the lobe fit's amplitude assignment",
                 not ("amplitude = lobeAmplitude;" in m3)))

m4 = without_line(FFTWIN, "xs.Add(read.SnappedHz);")
controls.append(("L11 without the marker anchor line",
                 not ("xs.Add(read.SnappedHz);" in m4)))

bite = sum(1 for _, ok in controls if ok)
for name, ok in controls:
    print("        control: %-46s %s" % (name, "bites" if ok else "DOES NOT BITE"))

check("L12 MUTATION CONTROLS: deleting the whole line each source law "
      "stands on turns that law red. %d deletions, %d red" % (len(controls), bite),
      bite == len(controls),
      "%d of %d controls bite" % (bite, len(controls)))

print()
print("=" * 70)
if FAILED:
    print("mirror_r652_peak_chips: %d LAW(S) RED" % len(FAILED))
    for f in FAILED:
        print("   - " + f[:88])
    print("=" * 70)
    sys.exit(1)
print("mirror_r652_peak_chips: all laws hold")
print("=" * 70)
