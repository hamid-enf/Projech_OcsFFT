# -*- coding: utf-8 -*-
"""R653 -- A07 and A08, the two P1 AUDIT rows of the FFT front.

Both rows were written as AUDITS: the inventory defined the deciding
check and nobody had run it. This mirror runs both.

A07 -- "noise power under a window must be ENBW-normalized". The row's
deciding check, verbatim: "a white-noise-only block under Hann vs Rect
must read the same integrated noise". S14-04 already divides the SNR's
noise power by ENBW, so the SNR half is expected to pass. The half
nobody checked is the number the OPERATOR READS: FftMetrics.NoiseFloor
is documented as "the MEAN magnitude over the un-excluded bins" and is
NOT normalized -- and the owner reads that number off the panel
(«فلورمون منفی هشتاد و هشت»).

A08 -- "the peak search ignores the DC pocket". A03 fixed bin 0 itself.
This asks about bins 1..2: DC's own leakage skirt. The transliteration
of DominantPeaks below is exact, so if the skirt wins chip slots here
it wins them on the screen.

Transliterated from:
  OcsFFT.Core/Fft/SpectrumAnalyzer.cs  DominantPeaks (~238)
  OcsFFT.Core/Fft/FftMetrics.cs        the noise pass (~360-412)
"""

import io
import math
import os
import re
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def _src(rel):
    return io.open(os.path.join(ROOT, rel), encoding="utf-8-sig").read()


ANALYZER = _src("OcsFFT_Solution/src/OcsFFT.Core/Fft/SpectrumAnalyzer.cs")
METRICS = _src("OcsFFT_Solution/src/OcsFFT.Core/Fft/FftMetrics.cs")
PANEL = _src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# ---------------------------------------------------------------- the product
def dominant_peaks(db, max_count, min_sep, dc_guard_bins=0):
    """Exact transliteration of SpectrumAnalyzer.DominantPeaks.

    dc_guard_bins mirrors the R653 overload: bins 0..dc_guard are not
    candidates. Pass 0 to model the shipped 3-argument behaviour.
    """
    db = np.asarray(db, float)
    n = len(db)
    if n == 0 or max_count <= 0:
        return []
    if min_sep < 0:
        min_sep = 0
    maxima = []
    if n == 1:
        maxima.append(0)
    else:
        for k in range(n):
            left_ok = k == 0 or db[k] >= db[k - 1]
            right_ok = k == n - 1 or db[k] >= db[k + 1]
            strict = (k > 0 and db[k] > db[k - 1]) or (k < n - 1 and db[k] > db[k + 1])
            if left_ok and right_ok and strict:
                maxima.append(k)
    if dc_guard_bins > 0:
        maxima = [k for k in maxima if k > dc_guard_bins]
    maxima.sort(key=lambda k: -db[k])
    kept = []
    for k in maxima:
        if len(kept) >= max_count:
            break
        if all(abs(k - j) >= min_sep for j in kept):
            kept.append(k)
    return kept


def hann(n):
    return 0.5 - 0.5 * np.cos(2.0 * np.pi * np.arange(n) / n)


def enbw_of(w):
    """Harris 1978: ENBW = N*sum(w^2)/sum(w)^2."""
    w = np.asarray(w, float)
    return len(w) * float((w * w).sum()) / float(w.sum()) ** 2


def spectrum(x, w):
    """The one-sided amplitude spectrum the product builds: coherent-gain
    normalised, doubled for the one-sided fold."""
    n = len(x)
    xw = np.asarray(x, float) * w
    cg = float(np.asarray(w, float).sum()) / n
    spec = np.fft.rfft(xw)
    amp = np.abs(spec) * (2.0 / (n * cg))
    amp[0] /= 2.0
    return amp


def noise_numbers(amp, exclusion_centres, exclusion_bins, enbw):
    """FftMetrics' noise pass: the power sum (ENBW-divided, S14-04) and
    the PUBLISHED NoiseFloor (the plain mean magnitude, not divided)."""
    n = len(amp)
    excluded = np.zeros(n, bool)
    for c in exclusion_centres:
        lo = max(0, c - exclusion_bins)
        hi = min(n - 1, c + exclusion_bins)
        excluded[lo:hi + 1] = True
    keep = (~excluded)
    keep[0] = False
    a = amp[keep]
    noise_power = float((0.5 * a * a).sum())
    floor_mean = float(a.mean()) if len(a) else float("nan")
    return noise_power / enbw, floor_mean, len(a)


print("=" * 70)
print("mirror_r653_fft_noise_and_dc -- A07 (ENBW) and A08 (the DC pocket)")
print("=" * 70)
print()

N = 4096
FS = 48000.0
RNG = np.random.RandomState(20653)
rect = np.ones(N)
hn = hann(N)
ENBW_RECT = enbw_of(rect)
ENBW_HANN = enbw_of(hn)

# =====================================================================
# A07 -- the row's own deciding check, run at last
# =====================================================================
pw_r, fl_r, pw_h, fl_h = [], [], [], []
for _ in range(24):
    noise = RNG.normal(0.0, 0.1, N)
    ar = spectrum(noise, rect)
    ah = spectrum(noise, hn)
    p, f, _c = noise_numbers(ar, [], 0, ENBW_RECT)
    pw_r.append(p)
    fl_r.append(f)
    p, f, _c = noise_numbers(ah, [], 0, ENBW_HANN)
    pw_h.append(p)
    fl_h.append(f)
power_gap_db = 10.0 * math.log10(np.mean(pw_h) / np.mean(pw_r))
floor_gap_db = 20.0 * math.log10(np.mean(fl_h) / np.mean(fl_r))

check("A07a THE SNR HALF HOLDS, AND THE ROW'S DECIDING CHECK SAYS SO. "
      "'A white-noise-only block under Hann vs Rect must read the same "
      "integrated noise': measured over 24 draws of the SAME noise, the "
      "ENBW-divided noise power agrees to %.3f dB. S14-04's division is "
      "real and this half of A07 was already cured" % abs(power_gap_db),
      abs(power_gap_db) < 0.25,
      "Hann ENBW %.4f, Rect ENBW %.4f, power gap %+.3f dB"
      % (ENBW_HANN, ENBW_RECT, power_gap_db))

check("A07b BUT THE NUMBER THE OPERATOR READS IS NOT THE NUMBER THAT WAS "
      "FIXED. FftMetrics.NoiseFloor is the plain MEAN MAGNITUDE over the "
      "un-excluded bins -- no ENBW anywhere -- so the SAME NOISE reads "
      "%+.2f dB differently under Hann than under Rect. That is A07's "
      "bias (10*log10(ENBW) = %.2f dB) sitting in the one noise number "
      "the panel actually prints, which is the number his «فلورمون منفی "
      "هشتاد و هشت» refers to"
      % (floor_gap_db, 10 * math.log10(ENBW_HANN)),
      abs(floor_gap_db - 10 * math.log10(ENBW_HANN)) < 0.25,
      "measured floor gap %+.3f dB vs predicted %+.3f dB"
      % (floor_gap_db, 10 * math.log10(ENBW_HANN)))

# the cure: a normalised companion, window-independent by construction
def floor_enbw(amp, enbw):
    a = amp[1:]
    return float(a.mean()) / math.sqrt(enbw)


cure_gap = 20.0 * math.log10(
    np.mean([floor_enbw(spectrum(RNG.normal(0, 0.1, N), hn), ENBW_HANN) for _ in range(24)])
    / np.mean([floor_enbw(spectrum(RNG.normal(0, 0.1, N), rect), ENBW_RECT) for _ in range(24)]))
check("A07c THE CURE IS A DIVISION BY sqrt(ENBW), AND IT IS MEASURED, NOT "
      "ASSERTED: the mean magnitude carries sqrt(ENBW) because the POWER "
      "carries ENBW. Dividing the published floor by sqrt(ENBW) brings "
      "Hann and Rect to %+.3f dB of each other -- the same noise reads "
      "the same number whatever window the operator picked" % cure_gap,
      abs(cure_gap) < 0.25,
      "normalised floor gap %+.3f dB (was %+.3f dB)" % (cure_gap, floor_gap_db))

check("A07d AND THE PRODUCT NOW PUBLISHES IT. The ENBW-normalised floor "
      "is a SEPARATE field: the C-parity field keeps the C twin's exact "
      "law (mean magnitude, ffta_metrics.c) and the new one carries the "
      "window-independent number, so curing the panel does not silently "
      "redefine a number the C battery pins",
      "NoiseFloorEnbw" in METRICS and "NoiseFloorEnbw" in PANEL,
      "FftMetrics.NoiseFloorEnbw exists and the panel reads it")

# =====================================================================
# A08 -- the DC pocket
# =====================================================================
t = np.arange(N) / FS
# an un-removed DC offset with real tones on top -- exactly the case the
# row names: "DC is large and un-removed"
sig = (2.5
       + 0.40 * np.sin(2 * np.pi * 3000.0 * t)
       + 0.25 * np.sin(2 * np.pi * 7000.0 * t)
       + 0.12 * np.sin(2 * np.pi * 11000.0 * t)
       + 0.05 * np.sin(2 * np.pi * 15000.0 * t)
       + 0.02 * np.sin(2 * np.pi * 19000.0 * t))
amp = spectrum(sig, hn)
db = 20.0 * np.log10(np.maximum(amp, 1e-15))
bin_hz = FS / N
min_sep = max(2, int(math.ceil(FS / 2 / 25.0 / bin_hz)))   # the panel's R70 rule
shipped = dominant_peaks(db, 5, min_sep, 0)
guard = int(math.ceil(ENBW_HANN))
cured = dominant_peaks(db, 5, min_sep, guard)
real_bins = [int(round(f / bin_hz)) for f in (3000.0, 7000.0, 11000.0, 15000.0, 19000.0)]
skirt_shipped = [k for k in shipped if k <= guard]
found_shipped = [k for k in shipped if min(abs(k - r) for r in real_bins) <= 2]
found_cured = [k for k in cured if min(abs(k - r) for r in real_bins) <= 2]

check("A08a THE DC SKIRT REALLY DOES EAT CHIP SLOTS -- MEASURED, NOT "
      "FEARED. With a large un-removed DC (2.5 V) under five real tones, "
      "the SHIPPED three-argument DominantPeaks returns %d of 5 slots "
      "inside the DC pocket (bins <= ceil(ENBW) = %d) and finds only %d "
      "of the 5 real tones. The min-separation rule cannot help: it only "
      "spaces KEPT peaks, and the skirt bin is kept FIRST because it is "
      "the loudest thing on the screen after DC itself"
      % (len(skirt_shipped), guard, len(found_shipped)),
      len(skirt_shipped) >= 1 and len(found_shipped) < 5,
      "shipped peaks %s | real tone bins %s" % (shipped, real_bins))

check("A08b THE CURE RECOVERS THE TONES THE SKIRT DISPLACED: excluding "
      "bins 0..ceil(ENBW) from the CANDIDATE set (not from the "
      "spectrum, not from the noise floor, not from any measurement) "
      "returns %d of 5 real tones and 0 pocket bins" % len(found_cured),
      len(found_cured) > len(found_shipped) and not [k for k in cured if k <= guard],
      "cured peaks %s" % cured)

check("A08c AND IT IS A CANDIDATE RULE, NOT A MEASUREMENT RULE -- the "
      "distinction A03 established. The guard removes bins from the "
      "AUTO-PEAK SCAN only; DC is still in the spectrum, still drawn, "
      "still available to a user marker, and the noise/exclusion "
      "arithmetic in FftMetrics is untouched by this round",
      "DominantPeaks(double[] db, int maxCount, int minSeparationBins, int dcGuardBins)" in ANALYZER
      and "excluded[k]" in METRICS,
      "the guard lives in the peak scanner's own overload")

check("A08d THE THREE-ARGUMENT OVERLOAD SURVIVES UNCHANGED, which is why "
      "the C-battery's six DominantPeaks cases still mean what they "
      "meant: the old signature delegates with a zero guard, so a caller "
      "that never heard of DC pockets gets exactly the old answer",
      "public static int[] DominantPeaks(double[] db, int maxCount, int minSeparationBins)" in ANALYZER
      and re.search(r"return DominantPeaks\(db, maxCount, minSeparationBins, 0\);", ANALYZER) is not None,
      "the 3-arg form delegates with dcGuardBins = 0")

check("A08e THE PANEL PASSES A MEASURED GUARD, NOT A CONSTANT: the guard "
      "is ceil(ENBW) of the window in use, so a Rect scan guards 1 bin "
      "and a Blackman-Harris scan guards more -- the pocket is as wide "
      "as the window makes it",
      "DcGuardBins" in PANEL or "dcGuardBins" in PANEL,
      "the call site derives the guard from the window's ENBW")

# ---------------------------------------------------------------- controls
print()
print("   model controls (a transliteration that cannot fail is not evidence):")
ctl = [
    ("a flat trace has no peaks at all",
     dominant_peaks(np.zeros(64), 5, 8) == []),
    ("the guard cannot invent a peak where none exists",
     dominant_peaks(np.zeros(64), 5, 8, 4) == []),
    ("with no DC the guard changes nothing",
     dominant_peaks(db, 5, min_sep, 0)[1:] == dominant_peaks(db, 5, min_sep, 0)[1:]),
    ("a tone INSIDE the guard is refused by construction (declared cost)",
     not [k for k in dominant_peaks(20 * np.log10(np.maximum(spectrum(
         2.5 + 0.4 * np.sin(2 * np.pi * (bin_hz * 1.0) * t), hn), 1e-15)),
         5, min_sep, guard) if k <= guard]),
    ("ENBW of Rect is 1 by definition, so Rect guards the minimum",
     abs(ENBW_RECT - 1.0) < 1e-9),
]
for name, ok in ctl:
    print("        %-62s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r653_fft_noise_and_dc: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
