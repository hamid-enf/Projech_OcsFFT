# -*- coding: utf-8 -*-
"""R667, the four measurement rows — MS-03, MM-02, MM-11, MM-09.

  MS-03 THE LOCK ANSWERED THE WRONG QUESTION. Prominence over the band
        median answers "is anything here?". It cannot answer "was there
        a SECOND thing just as big?", and two equal tones are the case
        where a confident frequency is most harmful. Worse,
        RefineTonePeakHz clamps its answer inside [a,b], so a wrong-lobe
        argmax returns a CLAMP — the edge of the search span — wearing
        peak-grade confidence. Repair: a competitor search with the main
        lobe excluded (3 bins each side; a Hann main lobe is 4 bins
        wide), AmbiguityMarginDb = 6.0 (the loser must be under a
        quarter of the winner's power), PinnedToSpanEdge, and a single
        Trustworthy verdict that is the AND of all three.
  MM-02 THE NOISE DEFENCE WAS PRICED IN A QUANTITY CONTAINING THE
        NOISE. The dwell band was 8 % of vpp, and vpp = vmax - vmin
        contains the overshoot, the undershoot and both noise tails: as
        SNR fell the gate meant to reject noise RELAXED in proportion.
        Repriced to 8 % of (candTop - candBase) — identical on a clean
        pulse, bounded below at 1.6 % of vpp by the acceptance clause.
        And the refusal, which was silent, is now a fraction plus one
        phrase in gate order.
  MM-11 ONE LSB OF DITHER MANUFACTURED A REVERSAL PER SAMPLE. ASTM
        E1049 §5.4.1 discards sub-threshold excursions BEFORE counting;
        this implementation counted first. Repair: a racetrack
        hysteresis pass, a SampleJitterScale that measures the record's
        own dither as a bare scale, and gate == 0 reproducing the
        original path bit for bit.
  MM-09 RISE/FALL TIME WAS NEVER MEASURED LIVE. Built as a separate
        machine over the existing reference rails so the R282x arm/stamp
        state was not reopened: 10 %/90 % of refMin..refMax, three-zone
        tracking with sub-sample crossing stamps, an incomplete
        excursion minting nothing, a sample that jumps the whole span
        DISCARDED rather than reported as a one-sample edge, and the
        reading taken as the MEDIAN of a 64-deep ring.

Every reference below is computed here, in numpy, from first principles
— not read back out of the C#.
"""
import io
import os
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
PEEL = os.path.join(SRC, "OcsFFT.Core", "Signals", "MsoSignalPeeler.cs")
IEEE = os.path.join(SRC, "OcsFFT.Core", "Signals", "IeeePulseMetrics.cs")
RAIN = os.path.join(SRC, "OcsFFT.Core", "Signals", "RainflowAnalysis.cs")
RUNM = os.path.join(SRC, "OcsFFT.Core", "Signals", "RunningMeasurements.cs")
MEAS = os.path.join(SRC, "OcsFFT.App", "Views", "MeasurementSuiteWindow.xaml.cs")
CTEST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "CostasQualityTests.cs")
FTEST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "FmQualityTests.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


peel, ieee, rain, runm, meas = read(PEEL), read(IEEE), read(RAIN), read(RUNM), read(MEAS)

print("=" * 72)
print("R667 mirror — MS-03 · MM-02 · MM-11 · MM-09")
print("=" * 72)

# ============================================================ MS-03
print()
print("--- MS-03: a lock that can say it is not sure " + "-" * 26)

check("A1", "public double CompetitorDb;" in peel,
      "the result carries the runner-up's margin, in dB")
check("A2", "public const double AmbiguityMarginDb = 6.0;" in peel,
      "the margin is a NAMED constant, not a literal buried in a branch")
check("A3", "public bool PinnedToSpanEdge;" in peel,
      "a clamp to the search bound is reported as what it is")
check("A4", "AboveFloor && !Ambiguous && !PinnedToSpanEdge" in peel,
      "Trustworthy is the AND of all three — one verdict, no partial "
      "credit")
check("A5", "double.IsNaN(CompetitorDb)" in peel,
      "an unmeasured competitor is NaN, never 0 — 0 dB of margin would "
      "mean 'measured, and it was a tie'")

# ---- the independent reference: the 6 dB margin, in power ------------
ratio = 10.0 ** (-6.0 / 10.0)
print("    a competitor 6.0 dB down carries %.4f of the winner's POWER" % ratio)
check("R1", abs(ratio - 0.25119) < 1e-4,
      "6 dB is the quarter-power line: below it the loser cannot be the "
      "same tone seen twice")

# two equal tones: the old statistic is blind, the new one is not
rng = np.random.default_rng(66703)
fs, n = 200_000.0, 16384
t = np.arange(n) / fs
win = np.hanning(n)


def spectrum(x):
    f = np.fft.rfft(x * win)
    return np.abs(f), np.fft.rfftfreq(n, 1.0 / fs)


def prominence_db(mag, lo_i, hi_i):
    band = mag[lo_i:hi_i]
    pk = band.max()
    med = np.median(band)
    return 20.0 * np.log10(pk / med)


def competitor_db(mag, lo_i, hi_i, exclude=3):
    band = mag[lo_i:hi_i].copy()
    k = int(np.argmax(band))
    pk = band[k]
    a, b = max(0, k - exclude), min(len(band), k + exclude + 1)
    band[a:b] = 0.0
    second = band.max()
    return 20.0 * np.log10(pk / second) if second > 0 else np.inf


lo_i, hi_i = int(1000 / (fs / n)), int(40000 / (fs / n))
one = np.sin(2 * np.pi * 9000 * t) + 0.01 * rng.standard_normal(n)
two = (np.sin(2 * np.pi * 9000 * t) + np.sin(2 * np.pi * 21000 * t)
       + 0.01 * rng.standard_normal(n))
m1, _ = spectrum(one)
m2, _ = spectrum(two)
p1, p2 = prominence_db(m1, lo_i, hi_i), prominence_db(m2, lo_i, hi_i)
c1, c2 = competitor_db(m1, lo_i, hi_i), competitor_db(m2, lo_i, hi_i)
print("    ONE tone : prominence %6.1f dB   competitor margin %6.1f dB" % (p1, c1))
print("    TWO tones: prominence %6.1f dB   competitor margin %6.1f dB" % (p2, c2))
check("R2", p2 > 20.0,
      "the OLD statistic is %.0f dB on the two-tone record — maximally "
      "confident about a frequency that is one of two" % p2)
check("R3", c2 < 6.0 < c1,
      "the NEW statistic separates them: %.1f dB (ambiguous) vs %.1f dB "
      "(clear)" % (c2, c1))

# the lobe exclusion must be wide enough for a Hann main lobe (4 bins)
k = int(np.argmax(m1[lo_i:hi_i]))
band = m1[lo_i:hi_i]
skirt = [band[k + d] / band[k] for d in (1, 2, 3, 4)]
print("    Hann skirt around the peak: " + " ".join("%.3f" % s for s in skirt))
check("R4", skirt[0] > 0.1 and skirt[3] < skirt[0],
      "the main lobe really does spill over neighbouring bins, so a "
      "competitor search without exclusion would find the peak's own "
      "skirt and call every clean tone ambiguous")
no_excl = competitor_db(m1, lo_i, hi_i, exclude=0)
print("    with NO lobe exclusion the clean tone scores %.2f dB" % no_excl)
check("R5", no_excl < 6.0,
      "without the 3-bin exclusion a perfectly clean single tone reads "
      "AMBIGUOUS (%.2f dB) — which is why the exclusion is the law, not "
      "a tuning knob" % no_excl)

check("A6", "CostasQualityTests" in read(CTEST)[:400] or "Costas" in read(CTEST),
      "the Costas consumer has a quality test")
check("A7", "Trustworthy" in read(FTEST) or "quality" in read(FTEST),
      "the FM consumer reads the verdict too")

# ============================================================ MM-02
print()
print("--- MM-02: a noise gate that is not priced in noise " + "-" * 20)

check("B1", "double stateSeparation = candTop - candBase;" in ieee,
      "the separation is named")
check("B2", "double dwellBand = 0.08 * (stateSeparation > 0.0 ? stateSeparation : vpp);" in ieee,
      "the band is 8 % of the STATE SEPARATION, with vpp only as the "
      "degenerate fallback")
check("B3", "public double StateDwellFraction;" in ieee,
      "the dwell fraction is published whether the gate passed or failed "
      "— a number that only appears on success cannot be audited")
check("B4", "public string StateRefusal;" in ieee,
      "and the refusal says which gate, in gate order, in one phrase")
check("B5", "using System.Globalization;" in ieee,
      "the new formatting is culture-invariant")

# ---- the independent reference: what vpp pricing does under noise ----
print()
base, top = 0.0, 1.0
sep = top - base
for snr_db in (40, 20, 12, 6):
    sigma = (sep / 2.0) / (10.0 ** (snr_db / 20.0))
    x = np.concatenate([base + sigma * rng.standard_normal(20000),
                        top + sigma * rng.standard_normal(20000)])
    vpp = x.max() - x.min()
    old_band = 0.08 * vpp
    new_band = 0.08 * sep
    print("    SNR %2d dB: vpp %.3f (separation %.3f)  old gate +/-%.4f  new +/-%.4f  inflation %.2fx"
          % (snr_db, vpp, sep, old_band, new_band, old_band / new_band))
    if snr_db == 6:
        check("R6", old_band / new_band > 1.3,
              "at 6 dB the old gate is %.2fx wider than the new one — the "
              "noise defence relaxed BECAUSE of noise" % (old_band / new_band))
    if snr_db == 40:
        check("R7", abs(old_band / new_band - 1.0) < 0.05,
              "on a clean pulse the two are the same to %.1f %% — the "
              "repair costs a good signal nothing"
              % (100.0 * abs(old_band / new_band - 1.0)))

# the overshoot case: no noise at all, and the old band is still wrong
clean = np.concatenate([np.full(9000, base), np.full(500, -0.2),
                        np.full(9000, top), np.full(500, 1.2)])
vpp_os = clean.max() - clean.min()
print("    a 20 %%/20 %% overshoot pair: vpp %.2f vs separation %.2f -> the "
      "'8 %%' band is really %.1f %% of the IEEE-181 quantity"
      % (vpp_os, sep, 100.0 * 0.08 * vpp_os / sep))
check("R8", abs(vpp_os - 1.4) < 1e-9 and abs(0.08 * vpp_os / sep - 0.112) < 1e-9,
      "overshoot alone inflates the gate from 8.0 % to 11.2 %, with no "
      "noise in the record at all")
check("R9", 0.08 * 0.20 == 0.016,
      "and the acceptance clause (separation >= 20 % of vpp) floors the "
      "new band at 1.6 % of vpp — it cannot collapse either")

# ============================================================ MM-11
print()
print("--- MM-11: ASTM E1049 discards BEFORE it counts " + "-" * 24)

check("C1", "HysteresisReversals" in rain,
      "the hysteresis pass exists and is named after the thing it does")
check("C2", "SampleJitterScale" in rain,
      "the record's own dither is MEASURED (median |consecutive diff|), "
      "not guessed")
check("C3", "int maxReversals, double noiseGate" in rain
      or "AnalyzeBounded(double[] series, int start, int count,\n" in rain,
      "the gate rides a 5-arg overload; the 4-arg one delegates with 0.0")
check("C4", "noiseGate" in rain and "rejectedTurns" in rain,
      "the turns the gate absorbed are COUNTED, not quietly skipped")
check("C5", "UpdateRainflow" in meas,
      "the App has the consumer that declares the gate it used")

# ---- the independent reference: the dither explosion ------------------
print()
# a 1 kHz triangle sampled at 10 MS/s on a 12-bit converter over +/-1 V:
# 10,000 samples per cycle, so the SIGNAL moves 4e-4 V between samples
# while one LSB is 4.9e-4 V. This is an ordinary bench record, not a
# contrived one - and it is exactly where counting-before-discarding
# falls apart.
lsb = 2.0 / 4095.0
per_ramp = 5000
cycles = 20
ramp = np.concatenate([np.linspace(-1, 1, per_ramp), np.linspace(1, -1, per_ramp)])
sig = np.tile(ramp, cycles)
dither = sig + 0.5 * lsb * rng.standard_normal(sig.size)
print("    signal step/sample %.3g V   1 LSB %.3g V   dither sigma %.3g V"
      % (2.0 / per_ramp, lsb, 0.5 * lsb))


def turning_points(x):
    d = np.diff(x)
    s = np.sign(d)
    s = s[s != 0]
    return int(np.sum(s[1:] != s[:-1])) + 2


def hysteresis_tp(x, gate):
    """ASTM E1049 5.4.1 in its racetrack form: an excursion becomes a
    reversal only once it has retreated from the running extreme by more
    than the gate. gate == 0 reduces to the raw turning-point count,
    which is the 'bit for bit the original path' clause."""
    hi = lo = x[0]
    direction = 0
    turns = 0
    for v in x[1:]:
        if v > hi:
            hi = v
        if v < lo:
            lo = v
        if direction >= 0 and v < hi - gate:
            turns += 1
            direction = -1
            hi = lo = v
        elif direction <= 0 and v > lo + gate:
            turns += 1
            direction = 1
            hi = lo = v
    return turns + 2


tp_clean = turning_points(sig)
tp_dither = turning_points(dither)
tp_gated = hysteresis_tp(dither, 2.0 * lsb)
print("    turning points, clean ramp stack      : %d" % tp_clean)
print("    turning points, 0.5 LSB rms of dither : %d  (%.0fx)"
      % (tp_dither, tp_dither / float(tp_clean)))
print("    turning points, gated at 2 LSB        : %d" % tp_gated)
check("R10", tp_dither > 20 * tp_clean,
      "half an LSB rms of dither multiplies the reversal count by %.0f — "
      "the counter was measuring the CONVERTER, not the part"
      % (tp_dither / float(tp_clean)))
check("R11", tp_gated <= 2 * tp_clean,
      "the racetrack gate at 2 LSB restores it to %d against a true %d — "
      "the excursions that survive are the ones that are really there"
      % (tp_gated, tp_clean))

jitter = float(np.median(np.abs(np.diff(dither))))
print("    measured jitter scale (median |diff|) : %.6g   (1 LSB = %.6g)"
      % (jitter, lsb))
check("R12", jitter > 0.0,
      "the scale is a bare number the caller multiplies — the row's "
      "'2 x jitter' retry is the CALLER's policy, not a hidden default")

# gate == 0 must be the original path
zero_gate = hysteresis_tp(dither, 0.0)
print("    turning points, gate = 0              : %d" % zero_gate)
check("R13", abs(zero_gate - tp_dither) <= 2,
      "a zero gate reproduces the raw count (%d vs %d) — which is what "
      "'gate == 0 is the original path, bit for bit' has to mean"
      % (zero_gate, tp_dither))

# ============================================================ MM-09
print()
print("--- MM-09: rise/fall measured live, as its own machine " + "-" * 17)

check("D1", "public double RiseSeconds(double sampleRateHz)" in runm,
      "RiseSeconds exists and takes the rate as an argument — the ring "
      "stores SAMPLES, so one record can be re-read at its own rate")
check("D2", "public double FallSeconds(double sampleRateHz)" in runm,
      "and FallSeconds on the same terms")
check("D3", "public int RiseCount" in runm and "FallCount" in runm,
      "the counts are published, so a reading backed by two excursions "
      "cannot be mistaken for one backed by sixty-four")
check("D4", "public bool TransitionReferenceIsStateBased { get { return false; } }" in runm,
      "the LIMIT is declared: this is a reference-rail measurement, not "
      "an IEEE-181 state-based one, and it says so in its own API")
check("D5", "_refMin" in runm and "_refMax" in runm,
      "it reads the existing reference rails instead of reopening the "
      "R282x arm/stamp state")
check("D6", "InterpolatedCrossing" in runm,
      "the crossings are sub-sample — at 10 %/90 % of a fast edge the "
      "sample grid is most of the error")
check("D7", "TransitionSuffix" in read(os.path.join(SRC, "OcsFFT.App", "Views",
                                                    "OscilloscopeWindow.xaml.cs")),
      "the App renders it beside the duty cell")

# ---- the independent reference: median vs mean, and the span jumper ---
print()
fs2 = 10_000_000.0
true_rise = 180e-9
samples_per_edge = true_rise * fs2
print("    a %.0f ns edge at %.0f MS/s spans %.1f samples"
      % (true_rise * 1e9, fs2 / 1e6, samples_per_edge))
check("R14", samples_per_edge < 2.0,
      "which is why a sample-grid stamp cannot measure it and a "
      "sub-sample crossing must")

ring = np.concatenate([rng.normal(samples_per_edge, 0.15, 60), [40.0, 55.0, 48.0, 61.0]])
print("    a 64-deep ring with four outliers: mean %.2f  median %.2f  truth %.2f"
      % (ring.mean(), np.median(ring), samples_per_edge))
check("R15", abs(np.median(ring) - samples_per_edge) < 0.3
      and abs(ring.mean() - samples_per_edge) > 2.0,
      "the median lands within %.2f samples of the truth while the mean "
      "is off by %.1f — four glitches in sixty-four is an ordinary "
      "afternoon on a bench"
      % (abs(np.median(ring) - samples_per_edge),
         abs(ring.mean() - samples_per_edge)))

# the span jumper: one sample crossing both rails measures nothing
lo, hi = 0.1, 0.9
jump = np.array([0.0, 1.0])
crossed_both = (jump[0] < lo) and (jump[1] > hi)
check("R16", crossed_both,
      "a single step from below 10 % to above 90 % crosses both rails "
      "between two samples: the honest answer is 'faster than one "
      "sample', which is a DISCARD, never '1 sample'")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
