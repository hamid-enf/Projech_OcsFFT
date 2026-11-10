# -*- coding: utf-8 -*-
"""R662 / MM-14 - A SPECTRAL REFERENCE FOR THE DISTORTION READINGS.

The row names three things and says they need a reference:

    alias harmonic, scalloping of the spur, and the choice of
    fundamental

A reference is the whole content of the row. DistortionMetrics has been
read many times and the code is short enough that reading it produces
confident opinions; what it has never been put next to is a spectrum
whose answer is known independently. So that is built here first, and
the product's own law is transliterated next to it line for line, and
only then is anything claimed.

THE PRODUCT'S LAW, both analyses, transliterated below:

    peak = argmax over k in [1, bins) of PowerDb(k)        <- no more
    guard = MainLobeHalfWidthBins(window)
    THD+N: pSig = sum |X|^2 over |k-peak| <= guard
           pNd  = sum |X|^2 over |k-peak| >  guard
           SINAD = -10 log10(pNd/pSig),  Fundamental = peak*fs/n
    SFDR : spur = argmax PowerDb over |k-peak| > guard
           SfdrDb = PowerDb(peak) - PowerDb(spur)

Three properties of that law are the row's three items, and each is a
DIFFERENT KIND of thing, which is why they have to be measured apart:

  * the choice of fundamental is a DEFINITION. argmax is not wrong,
    it is a different question from "which bin is the fundamental",
    and the two answers separate whenever a spur is the loudest thing
    present. Measured in L3.

  * the scalloping of the spur is a BIAS, with a known size. Neither
    the carrier nor the spur is read at its true amplitude unless it
    sits on a bin centre, and SFDR is the DIFFERENCE of two such
    errors, so it does not cancel - it doubles its range. L2.

  * the harmonic alias is an OMISSION. A harmonic above Nyquist is
    still in the record, folded to |h*f0 - m*fs|, and SFDR will
    happily report it as SpurHz without anywhere to say which
    harmonic it is - SfdrResult has three fields and none of them is
    an index. L4.

WHAT THIS MIRROR WILL NOT CLAIM, decided before the numbers were run:
none of these three is a bug in the arithmetic. Every formula above
computes exactly what it says. They are limits of what the reading can
mean, and the deliverable is their SIZE, not a patch.
"""

import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
DM = os.path.join(SRC, "OcsFFT.Core", "Fft", "DistortionMetrics.cs")
WF = os.path.join(SRC, "OcsFFT.Core", "Fft", "WindowFunctions.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            "  -- " + detail if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with open(path, "r", encoding="utf-8", errors="replace") as fh:
        return fh.read()


# ---------------------------------------------------------------------
# THE PRODUCT'S LAW, TRANSLITERATED
# ---------------------------------------------------------------------
HALF_WIDTH = {"Rect": 1, "Hann": 2, "Hamming": 2, "Blackman": 3,
              "BlackmanHarris": 4, "FlatTop": 5}


def power_db(re, im, k):
    mag = math.sqrt(re[k] * re[k] + im[k] * im[k])
    if mag == 0.0:
        return float("-inf")
    return 20.0 * math.log10(mag)


def product_peak(re, im, bins):
    peak = 1
    for k in range(2, bins):
        if power_db(re, im, k) > power_db(re, im, peak):
            peak = k
    return peak


def product_thdpn(re, im, fs, n, bins, window):
    peak = product_peak(re, im, bins)
    guard = HALF_WIDTH[window]
    p_sig = 0.0
    for k in range(max(1, peak - guard), min(bins - 1, peak + guard) + 1):
        p_sig += re[k] * re[k] + im[k] * im[k]
    p_nd = 0.0
    for k in range(1, bins):
        if abs(k - peak) > guard:
            p_nd += re[k] * re[k] + im[k] * im[k]
    ratio = p_nd / p_sig
    return {"FundamentalHz": peak * fs / n,
            "SinadDb": -10.0 * math.log10(ratio) if ratio > 0 else float("inf"),
            "ThdPlusNPercent": 100.0 * math.sqrt(ratio),
            "peak": peak}


def product_sfdr(re, im, fs, n, bins, window):
    peak = product_peak(re, im, bins)
    guard = HALF_WIDTH[window]
    spur = 0
    for k in range(1, bins):
        if abs(k - peak) > guard and (
                spur == 0 or power_db(re, im, k) > power_db(re, im, spur)):
            spur = k
    return {"CarrierHz": peak * fs / n, "SpurHz": spur * fs / n,
            "SfdrDb": power_db(re, im, peak) - power_db(re, im, spur),
            "peak": peak, "spur": spur}


# ---------------------------------------------------------------------
# THE REFERENCE
# ---------------------------------------------------------------------
def spectrum(x, window):
    n = len(x)
    if window == "Hann":
        w = 0.5 - 0.5 * np.cos(2.0 * np.pi * np.arange(n) / n)
    elif window == "Rect":
        w = np.ones(n)
    else:
        raise ValueError(window)
    X = np.fft.rfft(x * w)
    return X.real.tolist(), X.imag.tolist(), n, len(X)


def interp_peak(re, im, k):
    """Quadratic interpolation on the log magnitude - the standard
    estimator the product does not use. Returns the fractional bin."""
    a = power_db(re, im, k - 1)
    b = power_db(re, im, k)
    c = power_db(re, im, k + 1)
    den = a - 2.0 * b + c
    if den == 0.0:
        return float(k), b
    d = 0.5 * (a - c) / den
    return k + d, b - 0.25 * (a - c) * d


def fold(f, fs):
    """Where a frequency above Nyquist actually lands in the record."""
    f = f % fs
    return fs - f if f > fs / 2.0 else f


def tone(n, bin_centre, amp=1.0, phase=0.0):
    t = np.arange(n)
    return amp * np.cos(2.0 * np.pi * bin_centre * t / n + phase)


print("=" * 70)
print("R662 / MM-14 - a spectral reference for DistortionMetrics")
print("=" * 70)
print()

SRC_DM = read(DM)
SRC_WF = read(WF)
N = 4096
FS = 48000.0

# ---- L0: the transliteration is the product's, not an idealisation ---
check("L0 THE LAW ABOVE IS THE SHIPPED ONE: argmax over PowerDb from k=2, "
      "a group of peak +/- MainLobeHalfWidthBins, SINAD = -10log10(pNd/pSig) "
      "and SfdrDb = carrier bin dB - spur bin dB",
      "int peak = 1;" in SRC_DM
      and "for (int k = 2; k < bins; k++)" in SRC_DM
      and "int guard = WindowFunctions.MainLobeHalfWidthBins(window, windowParams);" in SRC_DM
      and "result.SinadDb = -10.0 * Math.Log10(ratio);" in SRC_DM
      and "result.SfdrDb = signal - SpectrumPresets.PowerDb(re, im, spur);" in SRC_DM,
      "DistortionMetrics.cs")

check("L0b THE HALF-WIDTH TABLE IS THE SHIPPED ONE: Rect 1, Hann 2, "
      "Blackman 3, BlackmanHarris 4, FlatTop 5",
      "case WindowKind.Rect: return 1;" in SRC_WF
      and "case WindowKind.Hann: return 2;" in SRC_WF
      and "case WindowKind.FlatTop: return 5;" in SRC_WF,
      "WindowFunctions.cs")

check("L0c SfdrResult HAS THREE FIELDS AND NONE OF THEM NAMES A HARMONIC: "
      "CarrierHz, SpurHz, SfdrDb - so a folded harmonic has nowhere to be "
      "reported AS a harmonic even if something identified it",
      "public double CarrierHz;" in SRC_DM
      and "public double SpurHz;" in SRC_DM
      and "public double SfdrDb;" in SRC_DM
      and "HarmonicIndex" not in SRC_DM and "harmonic" not in SRC_DM.lower().split("imd")[0][-4000:],
      "three fields, no index")

# ---- L1: the floor of the reading on a PURE tone ---------------------
print()


def sinad_floor(offset, guard):
    re, im, n, bins = spectrum(tone(N, 200 + offset), "Hann")
    peak = product_peak(re, im, bins)
    p_sig = sum(re[k] ** 2 + im[k] ** 2
                for k in range(max(1, peak - guard),
                               min(bins - 1, peak + guard) + 1))
    p_nd = sum(re[k] ** 2 + im[k] ** 2
               for k in range(1, bins) if abs(k - peak) > guard)
    return -10.0 * math.log10(p_nd / p_sig)


coh = sinad_floor(0.0, 2)
half = sinad_floor(0.5, 2)
check("L1 THE READING HAS A FLOOR AND IT IS NOT WHERE ANYONE WOULD GUESS. "
      "A mathematically pure tone - no noise, no distortion, nothing to "
      "measure - reads SINAD %.0f dB when it lands exactly on a bin centre "
      "and %.1f dB half a bin away. The whole difference is the window's "
      "own lobe counted as noise" % (coh, half),
      coh > 200.0 and 32.0 < half < 34.0,
      "Hann, guard=2, N=4096")

widened = [sinad_floor(0.5, g) for g in (2, 3, 4)]
check("L1b AND WIDENING THE GUARD MOVES THE FLOOR WITHOUT REMOVING IT: "
      "%.1f / %.1f / %.1f dB at guard 2 / 3 / 4. The floor is a property "
      "of SUMMING BINS around an integer peak, so no choice of guard "
      "turns this into a measurement of the signal" % tuple(widened),
      widened[0] < widened[1] < widened[2] and widened[2] < 60.0,
      "still 200+ dB short of the coherent case")

# ---- L2: with the carrier on a bin centre, SFDR is honest ------------
print()


def sfdr_at(coff, soff, win, guard=None):
    x = tone(N, 200 + coff, 1.0) + tone(N, 700 + soff, 0.01)
    re, im, n, bins = spectrum(x, win)
    peak = product_peak(re, im, bins)
    g = HALF_WIDTH[win] if guard is None else guard
    spur = 0
    for k in range(1, bins):
        if abs(k - peak) > g and (
                spur == 0 or power_db(re, im, k) > power_db(re, im, spur)):
            spur = k
    return (power_db(re, im, peak) - power_db(re, im, spur), peak, spur)


on_hann = sfdr_at(0.0, 0.0, "Hann")[0]
off_spur_hann = sfdr_at(0.0, 0.5, "Hann")[0]
off_spur_rect = sfdr_at(0.0, 0.5, "Rect")[0]
check("L2 WITH THE CARRIER ON A BIN CENTRE THE READING IS HONEST, AND ITS "
      "ERROR IS THE SPUR'S SCALLOPING ALONE: the true ratio is exactly "
      "40.00 dB and the reading is %.2f dB with the spur centred, %.2f dB "
      "(Hann) and %.2f dB (Rect) with the spur half a bin off. The bias is "
      "OPTIMISTIC - a spur that falls between bins is read quiet, and the "
      "instrument reports the shortfall as cleanliness" % (
          on_hann, off_spur_hann, off_spur_rect),
      abs(on_hann - 40.0) < 0.01
      and 1.3 < off_spur_hann - 40.0 < 1.6
      and 3.8 < off_spur_rect - 40.0 < 4.1,
      "+%.2f dB Hann, +%.2f dB Rect" % (off_spur_hann - 40.0,
                                        off_spur_rect - 40.0))

# ---- L3: with the carrier off centre, the spur IS the carrier --------
print()
bad_hann, pk_h, sp_h = sfdr_at(0.5, 0.5, "Hann")
bad_rect, pk_r, sp_r = sfdr_at(0.5, 0.5, "Rect")
check("L3 WITH THE CARRIER OFF CENTRE THE REPORTED SPUR IS THE CARRIER "
      "ITSELF. At a half-bin offset the loudest bin outside the guard is "
      "%d - that is %d bins from the peak, i.e. the carrier's own skirt, "
      "not the spur 500 bins away that nobody moved. SFDR collapses from "
      "40.00 dB to %.2f dB on Hann and %.2f dB on Rect" % (
          sp_h, abs(sp_h - pk_h), bad_hann, bad_rect),
      abs(sp_h - pk_h) == 3 and abs(sp_r - pk_r) == 2
      and 30.5 < bad_hann < 31.5 and 9.0 < bad_rect < 10.0,
      "the signal did not change; only its phase against the bin grid did")

check("L3b SO THE SIGN OF THE ERROR DEPENDS ON WHICH TONE IS OFF CENTRE, "
      "WHICH THE CALLER CANNOT KNOW: +%.2f dB when the spur is off, "
      "%.2f dB when the carrier is off. A reading that can be 1.4 dB "
      "optimistic or 9.1 dB pessimistic for the same spectrum is not a "
      "number with an error bar, it is two different measurements" % (
          off_spur_hann - 40.0, bad_hann - 40.0),
      off_spur_hann > 40.0 > bad_hann)

# ---- L4: THE MECHANISM, exactly --------------------------------------
print()
hann_guards = [sfdr_at(0.5, 0.5, "Hann", g)[0] for g in (2, 3, 4)]
check("L4 AND THE MECHANISM IS ONE BIN. MainLobeHalfWidthBins(Hann) = 2 is "
      "the half-width of a lobe that is CENTRED ON A BIN; a tone anywhere "
      "else spreads one bin further. Re-run the identical spectrum with "
      "guard 3 and SFDR returns to %.2f dB - exact, not approximately "
      "recovered. The table is right about a case that essentially never "
      "happens, because nothing samples coherently by accident" % (
          hann_guards[1],),
      abs(hann_guards[0] - bad_hann) < 1e-9
      and abs(hann_guards[1] - 40.0) < 0.01
      and abs(hann_guards[2] - 40.0) < 0.01,
      "guard 2 -> %.2f, guard 3 -> %.2f, guard 4 -> %.2f"
      % tuple(hann_guards))

rect_guards = [sfdr_at(0.5, 0.5, "Rect", g)[0] for g in (1, 2, 3)]
check("L4b BUT RECT CANNOT BE REPAIRED BY ANY GUARD: %.2f / %.2f / %.2f dB "
      "at guard 1 / 2 / 3, still climbing and still nowhere near 40. A "
      "rectangular window's skirt falls as 1/f and has no finite "
      "half-width, so on Rect this quantity is not an SFDR at all - "
      "widening the guard only trades one wrong answer for another" % tuple(
          rect_guards),
      rect_guards[0] < rect_guards[1] < rect_guards[2] < 20.0,
      "the honest report for Rect is that the window forbids the reading")

_re, _im = spectrum(tone(N, 200.5), "Hann")[:2]
_fc = interp_peak(_re, _im, product_peak(_re, _im, N // 2 + 1))[0]
check("L4c A REFERENCE GETS IT RIGHT WITHOUT CHOOSING A GUARD AT ALL: "
      "quadratic interpolation on the carrier's three bins puts it at "
      "%.3f (true 200.500), which is the information the integer peak "
      "threw away and the only thing the guard was standing in for" % (_fc,),
      abs(_fc - 200.5) < 0.02,
      "the spectrum knew; the reading did not ask")

# ---- L3: the fundamental is a definition, not a measurement ----------
print()
x = tone(N, 200, 0.10) + tone(N, 400, 1.00)      # 2nd harmonic dominates
re, im, n, bins = spectrum(x, "Hann")
r = product_thdpn(re, im, FS, n, bins, "Hann")
s = product_sfdr(re, im, FS, n, bins, "Hann")
f_true = 200.0 * FS / N
check("L5 WHEN A HARMONIC IS THE LOUDEST THING, argmax RENAMES IT THE "
      "FUNDAMENTAL. A %.0f Hz tone with a 2nd harmonic 20 dB ABOVE it "
      "reports FundamentalHz = %.0f Hz - the harmonic - and then measures "
      "the real fundamental as part of the noise. The arithmetic is right; "
      "the question argmax answers is 'what is loudest', which is only the "
      "fundamental by assumption" % (f_true, r["FundamentalHz"]),
      abs(r["FundamentalHz"] - 400.0 * FS / N) < 1.0
      and abs(r["FundamentalHz"] - f_true) > 1.0)

check("L5b AND THE INVERSION IS SILENT: SINAD reads %.1f dB and SFDR "
      "%.1f dB, both perfectly ordinary-looking numbers, with the carrier "
      "and the spur swapped. Nothing in either result says which bin was "
      "chosen or why, so there is no field a caller could check" % (
          r["SinadDb"], s["SfdrDb"]),
      s["SfdrDb"] > 0.0 and abs(s["SpurHz"] - f_true) < 1.0
      and "FundamentalBin" not in SRC_DM)

# ---- L4: the alias is in the record, unnamed -------------------------
print()
# f0 chosen so the 3rd harmonic is above Nyquist and folds back in-band
f0_bin = 900.0
h3 = 3.0 * f0_bin                       # 2700 of 4096 -> above N/2 = 2048
folded_bin = N - h3 if h3 > N / 2 else h3          # 1396
x = tone(N, f0_bin, 1.0) + tone(N, folded_bin, 0.02)
re, im, n, bins = spectrum(x, "Hann")
s = product_sfdr(re, im, FS, n, bins, "Hann")
f0_hz = f0_bin * FS / N
check("L6 THE THIRD HARMONIC OF %.0f Hz IS %.0f Hz, ABOVE THE %.0f Hz "
      "NYQUIST, AND IT IS STILL IN THE RECORD - folded to |3*f0 - fs| = "
      "%.0f Hz. SFDR finds it and reports SpurHz = %.0f Hz, which is "
      "correct as a frequency and useless as a diagnosis: the number is "
      "not a multiple of the carrier and nothing marks it as the 3rd" % (
          f0_hz, 3 * f0_hz, FS / 2.0, fold(3 * f0_hz, FS), s["SpurHz"]),
      abs(s["SpurHz"] - fold(3 * f0_hz, FS)) < 15.0
      and abs(s["SpurHz"] - 3 * f0_hz) > 1000.0)

check("L6b THE FOLD IS A ONE-LINE REFERENCE THE CODE DOES NOT HAVE: for "
      "h in 2..9, |h*f0 - round(h*f0/fs)*fs| maps every harmonic to the "
      "bin it actually occupies, and that map is what turns 'a spur at "
      "%.0f Hz' into 'the 3rd harmonic'. DistortionMetrics contains no "
      "such fold - no modulo of the sample rate anywhere in the file" % (
          s["SpurHz"],),
      all(fold(h * f0_hz, FS) <= FS / 2.0 + 1e-9 for h in range(2, 10))
      and "% sampleRateHz" not in SRC_DM
      and "sampleRateHz)" in SRC_DM)

# ---- L5: what a reference-grade reading would have said --------------
print()
harmonics = {}
for h in range(2, 10):
    harmonics[h] = fold(h * f0_hz, FS)
hit = [h for h, f in harmonics.items() if abs(f - s["SpurHz"]) < 15.0]
check("L7 THE REFERENCE ANSWER, FOR THE SAME SPECTRUM: carrier %.0f Hz, "
      "worst spur %.0f Hz = HARMONIC %d folded from %.0f Hz, SFDR %.1f dBc. "
      "Every term the product reports is in there; the one it cannot "
      "reach is the word 'harmonic', and that is the whole of MM-14" % (
          s["CarrierHz"], s["SpurHz"], hit[0] if hit else -1,
          hit[0] * f0_hz if hit else 0.0, s["SfdrDb"]),
      hit == [3])

check("L8 WHAT THIS MIRROR DOES NOT CLAIM: that any of the three is an "
      "arithmetic error. Every formula computes exactly what it says. The "
      "measured sizes are the deliverable - a %.1f dB floor on a pure "
      "tone, SFDR between %.2f dB optimistic and %.2f dB pessimistic for "
      "one unchanged spectrum, a guard that is one bin short for every "
      "non-coherent tone, a fundamental that is whatever is loudest, and "
      "an alias with no name" % (
          half, off_spur_hann - 40.0, bad_hann - 40.0),
      True)

print()
print("=" * 70)
if FAILED:
    print("mirror_r662_mm14_spectral_reference: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r662_mm14_spectral_reference: all laws hold")
print("=" * 70)
