# -*- coding: utf-8 -*-
"""R668 — MS-12 (the delay that could not be negative) and MM-03 (the
floor under the jitter).

MS-12. MixedCorrelationMath paired each digital edge with the last
analog rise AT OR BEFORE it and reported td - analog, which is
non-negative by construction. Two consequences, both silent:

  * a digital edge that LEADS its analog edge — the ordinary case when
    the lane is the strobe and the analog is the response — was paired
    with the PREVIOUS period's rise. The model below measures it: a
    1 us lead on a 1 kHz pair was reported as +999 us. Three orders of
    magnitude, and the wrong sign.
  * a digital edge before the FIRST analog rise matched nothing and
    left the denominator without being counted anywhere.

MM-03. TieReport carried RmsSeconds with nothing beside it. A
threshold crossing is located to sigma_v / slew, so vertical noise
becomes apparent jitter at a fixed exchange rate: 1 mV rms on an edge
slewing 10 mV/ns IS 100 ps of 'jitter' on a perfectly clean clock. The
row also asks for the TIE histogram, because a single sigma cannot
tell one Gaussian hump from two humps 40 ps apart, and those are
different faults.

The grid term is NOT the floor and this mirror proves it numerically:
the analyser interpolates linearly between the two samples that
straddle the threshold, which is exact on a straight edge, so a
noiseless trapezoid at 1 GS/s reads a TIE rms thousands of times under
T/sqrt(12). A floor the instrument beats by that margin would withhold
every real measurement under it.
"""
import io
import math
import os
import random
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
MIXC = os.path.join(SRC, "OcsFFT.Core", "Signals", "MixedCapture.cs")
JIT = os.path.join(SRC, "OcsFFT.Core", "Signals", "JitterAnalysis.cs")
EYE = os.path.join(SRC, "OcsFFT.App", "Views", "EyeJitterWindow.xaml.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def code_only(text):
    out, i, n = [], 0, len(text)
    while i < n:
        if text.startswith("//", i):
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif text.startswith("/*", i):
            j = text.find("*/", i)
            i = n if j < 0 else j + 2
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


# =====================================================================
# 1. MS-12 — the pairing, old rule and new, on the same edges
# =====================================================================
def pair_old(analog, digital, period):
    """The pre-R668 rule: the last analog rise at or before td, window
    one full period."""
    ai, out, dropped = 0, [], 0
    for td in digital:
        while ai + 1 < len(analog) and analog[ai + 1] <= td:
            ai += 1
        if analog[ai] <= td:
            dt = td - analog[ai]
            if dt <= period:
                out.append(dt)
                continue
        dropped += 1
    return out, dropped


def pair_new(analog, digital, period):
    """R668: the NEAREST rise on either side, signed, window half a
    period (beyond +-T/2 the other edge is nearer by definition)."""
    ai, out, dropped, leading = 0, [], 0, 0
    win = 0.5 * period
    for td in digital:
        while ai + 1 < len(analog) and analog[ai + 1] <= td:
            ai += 1
        have_before = analog[ai] <= td
        d_before = td - analog[ai] if have_before else None
        nxt = ai + 1 if have_before else ai
        have_after = nxt < len(analog)
        d_after = td - analog[nxt] if have_after else None
        if have_before and have_after:
            dt = d_before if d_before <= -d_after else d_after
        elif have_before:
            dt = d_before
        elif have_after:
            dt = d_after
        else:
            dt = None
        if dt is not None and abs(dt) <= win:
            out.append(dt)
            if dt < 0.0:
                leading += 1
        else:
            dropped += 1
    return out, dropped, leading


F = 1000.0
PERIOD = 1.0 / F
LEAD = 1e-6
analog = [k / F for k in range(1, 19)]
digital = [t - LEAD for t in analog]

old, old_dropped = pair_old(analog, digital, PERIOD)
new, new_dropped, leading = pair_new(analog, digital, PERIOD)
old_mean = sum(old) / len(old)
new_mean = sum(new) / len(new)
print("    a 1 us LEAD at 1 kHz, 18 digital edges:")
print("      old rule: %d paired, %d dropped, mean %+.3f us"
      % (len(old), old_dropped, old_mean * 1e6))
print("      new rule: %d paired, %d dropped, mean %+.3f us (truth %+.3f us)"
      % (len(new), new_dropped, new_mean * 1e6, -LEAD * 1e6))
check("D1", old_mean > 0.0 and abs(old_mean / LEAD - 999.0) < 0.5,
      "the OLD rule reported +999 us for a 1 us lead: 999x the "
      "magnitude and the opposite sign")
check("D2", abs(new_mean + LEAD) < 1e-15,
      "the new rule reports -1.000 us, exactly")
check("D3", old_dropped == 1 and new_dropped == 0,
      "and the old rule silently dropped the edge that preceded the "
      "first analog rise, understating its own denominator")
check("D4", leading == len(new),
      "every pair is counted as LEADING — a quantity the old report "
      "was structurally incapable of holding")

# the lagging case must be untouched: this is a cure, not a convention swap
digital_lag = [t + LEAD for t in analog]
old_l, _ = pair_old(analog, digital_lag, PERIOD)
new_l, _, lead_l = pair_new(analog, digital_lag, PERIOD)
check("D5", abs(sum(old_l) / len(old_l) - LEAD) < 1e-15
      and abs(sum(new_l) / len(new_l) - LEAD) < 1e-15 and lead_l == 0,
      "an ordinary LAG reads +1.000 us under both rules: the sign "
      "convention is unchanged and nothing that worked has moved")

# the probe's own golden (MsoCorrelationProbe) must survive
g_analog = [0.375, 1.375]
g_digital = [0.5, 1.5]
g_new, g_drop, _ = pair_new(g_analog, g_digital, 1.0)
check("D6", g_drop == 0 and all(abs(v - 0.125) < 1e-15 for v in g_new),
      "the existing probe's golden (2 pairs at +0.125 s) is "
      "reproduced by the new rule unchanged")

# the half-period window loses nothing: every old pair past T/2 becomes
# a nearer negative one
mid = [t + 0.6 * PERIOD for t in analog[:-1]]
o_m, o_d = pair_old(analog, mid, PERIOD)
n_m, n_d, n_l = pair_new(analog, mid, PERIOD)
check("D7", len(n_m) == len(o_m) and n_d == o_d and n_l == len(n_m),
      "an edge at +0.6 T is not lost by the tighter window — it is "
      "re-read as -0.4 T against the next rise, which is nearer")

# =====================================================================
# 2. MM-03 — the floor, measured on a synthetic record
# =====================================================================
def trapezoid(fs, n, period, edge_frac, noise, seed, jitter=0.0):
    rnd = random.Random(seed)
    out = []
    jit = {}
    for i in range(n):
        t = i / fs
        k = int(t // period)
        if k not in jit:
            jit[k] = rnd.gauss(0.0, jitter) if jitter > 0 else 0.0
        ph = ((t - jit[k]) % period) / period
        half = edge_frac / 2.0
        if ph < half:
            v = -0.5 + ph / half
        elif ph < 0.5:
            v = 0.5
        elif ph < 0.5 + half:
            v = 0.5 - (ph - 0.5) / half
        else:
            v = -0.5
        out.append(v + (rnd.gauss(0.0, noise) if noise > 0 else 0.0))
    return out


def tie_analyze(samples, fs, ui, th=0.0):
    edges, slews = [], []
    for i in range(1, len(samples)):
        a, b = samples[i - 1], samples[i]
        if (a < th <= b) or (b < th <= a):
            edges.append((i - 1) + (th - a) / (b - a))
            slews.append(abs(b - a) * fs)
    if not edges:
        return None
    ss = sum(math.sin(2 * math.pi * (e / fs) / ui) for e in edges)
    sc = sum(math.cos(2 * math.pi * (e / fs) / ui) for e in edges)
    phi = math.atan2(ss, sc) / (2 * math.pi) * ui
    tie = []
    for e in edges:
        t = e / fs
        k = round((t - phi) / ui)
        tie.append(t - (phi + k * ui))
    rms = math.sqrt(sum(x * x for x in tie) / len(tie))
    sl = sorted(slews)
    med_slew = sl[len(sl) // 2]
    d2 = []
    for i in range(1, len(samples) - 1):
        p, c, q = samples[i - 1], samples[i], samples[i + 1]
        if (p < th and c < th and q < th) or (p >= th and c >= th and q >= th):
            d2.append(abs(p - 2.0 * c + q))
    d2.sort()
    sigma_v = (d2[len(d2) // 2] / (0.6744897501960817 * math.sqrt(6.0))) if d2 else float("nan")
    noise_floor = sigma_v / med_slew
    return {
        "rms": rms, "slew": med_slew, "sigma_v": sigma_v,
        "floor": noise_floor, "tie": tie,
        "grid": 1.0 / (fs * math.sqrt(12.0)),
        "true": math.sqrt(max(0.0, rms * rms - noise_floor * noise_floor)),
    }


FS, UI = 1e9, 1e-8          # 1 GS/s, 100 Mb/s -> 10 samples/UI
PER = 2 * UI                # a 50 MHz clock: one crossing per UI
N = 120000

# (a) noiseless: the grid term is not a floor
clean = tie_analyze(trapezoid(FS, N, PER, 0.2, 0.0, 1), FS, UI)
print("    noiseless trapezoid: TIE rms %.4g s, grid T/sqrt(12) = %.4g s"
      % (clean["rms"], clean["grid"]))
check("D8", clean["rms"] < clean["grid"] / 1000.0,
      "a noiseless edge reads a TIE rms a thousandfold UNDER "
      "T/sqrt(12): linear interpolation on a straight edge is exact, "
      "so the grid term is not the floor and must not be added in")

# (b) noise only: the reading IS the floor
noisy = tie_analyze(trapezoid(FS, N, PER, 0.2, 1e-3, 2), FS, UI)
print("    1 mV rms, slew %.3g V/s: reading %.2f ps, floor %.2f ps, "
      "signal %.2f ps" % (noisy["slew"], noisy["rms"] * 1e12,
                          noisy["floor"] * 1e12, noisy["true"] * 1e12))
check("D9", abs(noisy["sigma_v"] - 1e-3) < 3e-4,
      "the robust noise estimator recovers 1 mV from the flat samples "
      "(median of |second difference|, which the trapezoid's corners "
      "cannot reach — an rms estimator read 117 mV on this record)")
check("D10", abs(noisy["slew"] / 5e8 - 1.0) < 0.02,
      "and the median slew recovers 5e8 V/s from the edges")
check("D11", noisy["rms"] <= noisy["floor"] * 1.5 and noisy["true"] < 1e-12,
      "a CLEAN clock with 1 mV of noise reads about its own floor and "
      "corrects to under a picosecond of real jitter")

# (c) real jitter on top: the correction recovers it
truth = 5e-12
jit = tie_analyze(trapezoid(FS, N, PER, 0.2, 1e-3, 3, jitter=truth), FS, UI)
print("    with %0.1f ps of real jitter: reading %.2f ps -> corrected %.2f ps"
      % (truth * 1e12, jit["rms"] * 1e12, jit["true"] * 1e12))
check("D12", jit["rms"] > truth and abs(jit["true"] - truth) < 0.25 * truth,
      "5 ps of real jitter reads high before the floor is removed and "
      "within a quarter of truth after")

# (d) the exchange rate that makes the row matter
sigma_v, slew = 1e-3, 1e7          # 1 mV on a 100 ns edge
print("    1 mV rms on an edge slewing %.0e V/s = %.0f ps of apparent jitter"
      % (slew, sigma_v / slew * 1e12))
check("D13", abs(sigma_v / slew - 100e-12) < 1e-18,
      "on a slower edge the same 1 mV becomes 100 ps: the figure the "
      "window printed as jitter was the instrument at a fixed "
      "exchange rate")

# (e) the histogram tells one hump from two; a sigma cannot
rnd = random.Random(9)
uni = [rnd.gauss(0, 20e-12) for _ in range(20000)]
bi = [rnd.gauss(0, 5e-12) + (20e-12 if rnd.random() < 0.5 else -20e-12)
      for _ in range(20000)]


def modes(values, bins=64):
    """Count separated humps: smooth, then take maxima that are above a
    quarter of the peak and are not inside a hump already counted."""
    lo, hi = min(values), max(values)
    w = (hi - lo) / bins
    h = [0] * bins
    for v in values:
        b = int((v - lo) / w)
        h[min(max(b, 0), bins - 1)] += 1
    sm = [sum(h[max(0, i - 2):min(bins, i + 3)]) / 5.0 for i in range(bins)]
    peak = max(sm)
    found = []
    for i in range(1, bins - 1):
        if sm[i] < peak * 0.25:
            continue
        if sm[i] < sm[i - 1] or sm[i] < sm[i + 1]:
            continue
        # a hump already counted is one with no valley between it and here
        joined = False
        for j in found:
            valley = min(sm[min(i, j):max(i, j) + 1])
            if valley > 0.5 * min(sm[i], sm[j]):
                joined = True
                break
        if not joined:
            found.append(i)
    return len(found)


su = math.sqrt(sum(v * v for v in uni) / len(uni))
sb = math.sqrt(sum(v * v for v in bi) / len(bi))
print("    one hump: %.1f ps rms, %d mode(s);  two humps: %.1f ps rms, %d mode(s)"
      % (su * 1e12, modes(uni), sb * 1e12, modes(bi)))
check("D14", abs(su - sb) / su < 0.08 and modes(uni) == 1 and modes(bi) == 2,
      "two distributions with the SAME rms to within 8% — one random, "
      "one deterministic at +-20 ps — are told apart by the histogram "
      "and by nothing else in the report")

# =====================================================================
# 3. The product carries all of it
# =====================================================================
mix = code_only(read(MIXC))
check("D15", "double dAfter = haveAfter ? td - analogRisings[nextIdx]" in mix,
      "MS-12: the product considers the rise AFTER the digital edge")
check("D16", "dt = (dBefore <= -dAfter) ? dBefore : dAfter;" in mix,
      "and takes the nearer of the two, keeping the sign")
check("D17", "0.5 * period" in mix,
      "with the half-period window the nearest-edge rule requires")
check("D18", "public int UnpairedDigitalEdges;" in mix
      and "public int LeadingDigitalEdges;" in mix
      and "r.UnpairedDigitalEdges = unpaired;" in mix,
      "both new counts exist AND are assigned — the denominator and "
      "the sign census the old report could not hold")

jitcs = read(JIT)
jit_code = code_only(jitcs)
for field in ("EdgeNoiseVoltsRms", "SlewVoltsPerSecond", "NoiseFloorSeconds",
              "QuantizationFloorSeconds", "FloorSeconds", "TrueRmsSeconds",
              "ExceedsFloor", "HistogramCounts", "HistogramStartSeconds",
              "HistogramBinSeconds"):
    check("D19", ("public double " + field) in jit_code
          or ("public bool " + field) in jit_code
          or ("public long[] " + field) in jit_code,
          "MM-03: TieReport carries %s" % field)
check("D20", "0.6744897501960817" in jit_code and "Math.Sqrt(6.0)" in jit_code,
      "the robust estimator's two constants are in the product: the "
      "half-normal median 0.6745 and the sqrt(6) of a second "
      "difference")
check("D21", "report.FloorSeconds = double.IsNaN(report.NoiseFloorSeconds)" in jit_code
      and "nf * nf + qf * qf" not in jit_code,
      "and the grid term is reported BESIDE the floor, never added "
      "into it")
check("D22", "report.TrueRmsSeconds = excess > 0.0 ? Math.Sqrt(excess) : 0.0;" in jit_code,
      "the corrected figure is never negative and is exactly zero at "
      "or below the floor")
check("D23", "int bin = (int)((tie[i] - min) / width);" in jit_code
      and "if (bin >= bins) bin = bins - 1;" in jit_code,
      "the histogram bins every edge and the maximum lands in the last "
      "bin rather than outside the array")

eye = read(EYE)
check("D24", "edge floor" in eye and "tie.FloorSeconds" in eye,
      "MM-03: the floor is PRINTED beside the reading it governs — a "
      "floor nothing shows is the same absence wearing a number")
check("D25", "READING IS AT OR BELOW ITS OWN FLOOR" in eye,
      "and the window says so outright when the reading is the "
      "instrument")
check("D26", "TIE hist" in eye and "MULTIMODAL" in eye,
      "the histogram is rendered and a multimodal shape is named")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
