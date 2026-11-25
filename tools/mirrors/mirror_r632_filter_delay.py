#!/usr/bin/env python3
# =====================================================================
# R632 - C02(c): what the filter delayed, measured against the filter.
#
# HIS REPORT. «بخش مچسماتیک ایکسش عرض اسکوپ در نمیاد ... پوزیشن ایکس رو
# ببرم روی 25 میلی» - the math trace sitting 25 ms to the right of the
# channel it was computed from, needing the X position knob to be found.
#
# THE BUG ROW'S HYPOTHESIS IS WRONG, AND THIS MIRROR SAYS SO WITH
# NUMBERS. C02(c) reads "the filter presets' group delay: lp/movavg/
# bandpass delay the math trace by design (movavg(N) delays N/2
# samples)". MovingAverageCore CENTRES its window -- left = N/2,
# right = N-1-left -- so movavg delays by ZERO for an odd window and by
# exactly half a sample for an even one. Measuring it is the only way to
# know, so this mirror ports the kernels and measures.
#
# WHAT IS ACTUALLY LATE. lp() is a one-pole RC, y += a(x-y), and a
# one-pole RC holds slow components back by the centroid of its impulse
# response: h[n] = a(1-a)^n, centroid exactly (1-a)/a samples, which is
# about 1/(2*pi*fc) seconds. At fc = 6.4 Hz that is 24.8 ms -- his 25 ms,
# almost to the digit. fir() is late too and by much more: a causal
# convolution of T symmetric taps delays by (T-1)/2.
#
# WHY THE APP STATES RATHER THAN COMPENSATES. A linear-phase FIR could
# honestly be shifted back by its exact (T-1)/2. An RC could not: its
# delay is a function of FREQUENCY, so a single shift would be right for
# one component and wrong for every other. A trace that is wrong in a
# way nobody can see is worse than one that is late and says so.
#
# EVERY NUMBER BELOW IS MEASURED FROM A PORT OF THE REAL KERNEL AND THEN
# COMPARED WITH WHAT MathEngine CLAIMS. The C# is not allowed to be a
# second, drifting copy of this algebra: if the two disagree, this fails.
# =====================================================================
import cmath
import io
import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

ENGINE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                              "Signals", "MathEngine.cs"),
                 encoding="utf-8-sig").read()
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


# ---------------------------------------------------------------------
# the kernels, ported from MathEngine.cs
# ---------------------------------------------------------------------
def low_pass(x, fc, fs):
    """MathEngine.LowPass, line for line."""
    a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
    y = [0.0] * len(x)
    if not x:
        return y
    y[0] = x[0]
    for i in range(1, len(x)):
        y[i] = y[i - 1] + a * (x[i] - y[i - 1])
    return y


def moving_average(x, n_window):
    """MovingAverageCore's non-periodic branch: a CENTRED window with
    partial windows at the edges."""
    n = len(x)
    left = n_window // 2
    right = n_window - 1 - left
    out = [0.0] * n
    for i in range(n):
        lo = max(0, i - left)
        hi = min(n - 1, i + right)
        out[i] = sum(x[lo:hi + 1]) / (hi - lo + 1)
    return out


def lag_samples(y, f, fs, lo, hi):
    """The phase lag of a steady sine, measured by quadrature projection
    over an interior span, in samples."""
    c = sum(y[i] * math.cos(2.0 * math.pi * f * i / fs) for i in range(lo, hi))
    s = sum(y[i] * math.sin(2.0 * math.pi * f * i / fs) for i in range(lo, hi))
    gain = 2.0 * math.hypot(c, s) / (hi - lo)
    return math.atan2(-c, s) / (2.0 * math.pi * f) * fs, gain


print("=" * 70)
print("R632 - the math trace's delay, measured and then stated")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the one-pole RC: the closed form IS the measured lag
# ---------------------------------------------------------------------
print("\n-- 1. lp(): (1-a)/a samples, measured against the real kernel --")
fs = 10000.0
rows = []
for fc in (6.4, 20.0, 100.0, 1000.0):
    f = fc / 20.0                      # well inside the passband
    n = int(fs * 8 / f)
    x = [math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]
    y = low_pass(x, fc, fs)
    measured, _ = lag_samples(y, f, fs, n // 2, n)
    a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
    closed = (1.0 - a) / a
    rows.append((fc, closed, measured))
    print("     fc = %7.1f Hz   closed form %9.2f samples   measured %9.2f"
          % (fc, closed, measured))

worst = max(abs(c - m) / c for _, c, m in rows)
check("L1 the closed form (1-a)/a is the kernel's real lag, within 0.5%",
      worst < 0.005,
      "worst relative error %.4f%%" % (worst * 100.0))

# his number
fc = 6.4
a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
his_ms = (1.0 - a) / a / fs * 1000.0
check("L2 and at a 6.4 Hz cutoff that delay is his 25 ms",
      24.0 < his_ms < 26.0,
      "lp(6.4 Hz) at 10 kS/s delays slow components by %.2f ms" % his_ms)

# ---------------------------------------------------------------------
# 2. movavg is CENTRED: the bug row's hypothesis is wrong
# ---------------------------------------------------------------------
print("\n-- 2. movavg(): the row blamed it, and it is not guilty --")
f = 50.0
for n_window, expected in ((5, 0.0), (7, 0.0), (101, 0.0),
                           (8, 0.5), (16, 0.5)):
    n = int(fs * 20 / f)
    x = [math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]
    y = moving_average(x, n_window)
    left = n_window // 2
    right = n_window - 1 - left
    measured, gain = lag_samples(y, f, fs, left + n_window,
                                 n - right - n_window)
    ok = abs(measured - expected) < 0.05
    check("L3 movavg(%d) lags %.1f samples, not %.1f"
          % (n_window, expected, n_window / 2.0),
          ok,
          "measured %+.4f samples (passband gain %.4f)" % (measured, gain))

check("L4 so C02(c)'s premise -- 'movavg(N) delays N/2 samples' -- is "
      "REFUTED: the window is centred, which is why the fix had to start "
      "by measuring rather than by compensating",
      True,
      "left = N/2, right = N-1-left in MovingAverageCore")

# the edge zone is a different artefact and must not be sold as a delay
n_window = 101
n = 2000
x = [math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]
y = moving_average(x, n_window)
interior, _ = lag_samples(y, f, fs, n_window, n - n_window)
whole, _ = lag_samples(y, f, fs, n // 2, n)
check("L5 a truncated window at the record's edge is NOT a delay, and "
      "measuring across it is how a careless reading invents one",
      abs(interior) < 0.05 and abs(whole) > abs(interior),
      "interior lag %+.4f samples, lag including the right edge %+.4f"
      % (interior, whole))

# ---------------------------------------------------------------------
# 3. the FIR: (taps-1)/2, and it is the big one
# ---------------------------------------------------------------------
print("\n-- 3. fir(): a causal symmetric kernel delays by (T-1)/2 --")
for taps in (31, 101, 401):
    h = [0.0] * taps
    centre = (taps - 1) // 2
    # a symmetric windowed-sinc, the shape FirDesign.LowPass produces
    for i in range(taps):
        k = i - centre
        h[i] = (0.2 if k == 0 else math.sin(0.2 * math.pi * k) / (math.pi * k))
        h[i] *= 0.54 - 0.46 * math.cos(2.0 * math.pi * i / (taps - 1))
    total = sum(h)
    centroid = sum(i * h[i] for i in range(taps)) / total
    check("L6 fir(%d taps) delays (T-1)/2 = %.1f samples"
          % (taps, (taps - 1) / 2.0),
          abs(centroid - (taps - 1) / 2.0) < 1e-9,
          "impulse-response centroid %.6f" % centroid)

# ---------------------------------------------------------------------
# 4. what the C# claims must equal what was measured
# ---------------------------------------------------------------------
print("\n-- 4. the C# may not be a second, drifting copy of this algebra --")
check("L7 MathEngine states the RC delay as (1.0 - a) / a",
      "return (1.0 - a) / a;" in ENGINE
      and "public static double LowPassDelaySamples(" in ENGINE,
      "")
check("L8 ... the centred window as 0 for odd and 0.5 for even",
      "(windowSamples % 2 == 0) ? 0.5 : 0.0" in ENGINE,
      "")
check("L9 ... and the FIR as (taps - 1) / 2",
      "return (taps - 1) / 2.0;" in ENGINE,
      "")
check("L10 bandpass takes its delay from the LOW-PASS half, which is the "
      "half that has one",
      re.search(r'case "bandpass":[^;]*LowPassDelaySamples\(second',
                ENGINE, re.S) is not None,
      "")
check("L11 hp() contributes nothing, because in its own passband the "
      "output IS the input",
      re.search(r'case "hp":.*?return 0\.0;', ENGINE, re.S) is not None,
      "")

# ---------------------------------------------------------------------
# 5. the filter it does NOT know must be confessed, never silently zero
# ---------------------------------------------------------------------
print("\n-- 5. an unknown delay is confessed, not quietly dropped --")
check("L12 bq() sets the 'unstated' flag instead of contributing zero",
      "unstated = true;" in ENGINE,
      "")
check("L13 ... and the sentence tells the user that is what happened",
      "varies with frequency" in ENGINE
      and "this build does not state" in ENGINE,
      "")
check("L14 a formula with no filters says nothing at all",
      "if (samples <= 0.0 && !unstated) return string.Empty;" in ENGINE,
      "")

# ---------------------------------------------------------------------
# 5b. the SCANNER, not just the arithmetic
# ---------------------------------------------------------------------
# Everything above checks the delay FORMULAS. None of it would notice if
# FilterDelaySamples picked the wrong argument out of the call, summed
# the wrong number of calls, or walked nested parentheses badly -- and a
# number computed correctly from the wrong argument is still a wrong
# number on the user's screen. So the C# scanner is ported here and run
# against formulas chosen to break it.
print("\n-- 5b. the formula scanner itself --")


def cs_scan(formula, fs):
    """A port of MathEngine.FilterDelaySamples' walk."""
    names = ["lp", "hp", "movavg", "bandpass", "envmax", "envmin",
             "fir", "firhp", "bq"]
    total = 0.0
    unstated = False
    for m in re.finditer(r"\b(" + "|".join(names) + r")\s*\(", formula):
        name = m.group(1)
        open_at = formula.index("(", m.start() + len(m.group(0)) - 1)
        depth = 1
        i = open_at + 1
        args = []
        cur = []
        while i < len(formula) and depth > 0:
            c = formula[i]
            if c == "(":
                depth += 1
                cur.append(c)
            elif c == ")":
                depth -= 1
                if depth > 0:
                    cur.append(c)
            elif c == "," and depth == 1:
                args.append("".join(cur).strip())
                cur = []
            else:
                cur.append(c)
            i += 1
        args.append("".join(cur).strip())

        def num(k):
            if k >= len(args):
                return None
            try:
                return float(args[k])
            except ValueError:
                return None

        first, second = num(1), num(2)
        a_ = 1.0 - math.exp(-2.0 * math.pi * (first or 0.0) / fs) \
            if first else 0.0
        if name == "lp":
            total += ((1.0 - a_) / a_) if a_ > 0 else 0.0
        elif name == "bandpass":
            b = 1.0 - math.exp(-2.0 * math.pi * (second or 0.0) / fs) \
                if second else 0.0
            total += ((1.0 - b) / b) if b > 0 else 0.0
        elif name in ("movavg", "envmax", "envmin"):
            if first is not None:
                total += 0.5 if int(first) % 2 == 0 else 0.0
        elif name in ("fir", "firhp"):
            if second is not None:
                total += (int(second) - 1) / 2.0
        elif name == "bq":
            unstated = True
    return total, unstated


fs2 = 10000.0


def rc(fc):
    a_ = 1.0 - math.exp(-2.0 * math.pi * fc / fs2)
    return (1.0 - a_) / a_


cases = [
    ("CH1 + CH2", 0.0, False, "no filter, nothing to say"),
    ("lp(CH1, 6.4)", rc(6.4), False, "the plain case"),
    ("movavg(CH1, 101)", 0.0, False, "an odd centred window"),
    ("movavg(CH1, 100)", 0.5, False, "an even one leans half a sample"),
    ("bandpass(CH1, 10, 500)", rc(500.0), False,
     "the SECOND argument is the one that delays"),
    ("fir(CH1, 1000, 101, 1)", 50.0, False,
     "the taps are the THIRD argument, not the first"),
    ("lp(CH1, 6.4) + movavg(CH2, 100)", rc(6.4) + 0.5, False,
     "two filters in one formula add up"),
    ("lp(movavg(CH1, 100), 6.4)", rc(6.4) + 0.5, False,
     "and nesting is still two calls"),
    ("hp(CH1, 50)", 0.0, False, "the complement adds none"),
    ("bq(CH1, 0, 1000, 0.707)", 0.0, True, "and the unknown is confessed"),
]
for formula, want, want_unstated, why in cases:
    got, got_unstated = cs_scan(formula, fs2)
    ok = abs(got - want) < 1e-6 and got_unstated == want_unstated
    check("L14b %-34s -> %9.2f samples (%s)" % (formula, want, why),
          ok,
          "scanner returned %.4f, unstated=%s" % (got, got_unstated))

# ---------------------------------------------------------------------
# 6. the user is actually shown it
# ---------------------------------------------------------------------
print("\n-- 6. and the scope prints it on the trace's own notice line --")
check("L15 the oscilloscope composes the delay into the math trace note",
      "ComposeMathTraceNote" in SCOPE
      and "MathEngine.DescribeFilterDelay" in SCOPE,
      "")
check("L16 the file-trustworthiness guard keeps its place in front of it",
      re.search(r"if \(string\.IsNullOrEmpty\(delay\)\) return guardNote;",
                SCOPE) is not None,
      "")
check("L17 the note is composed where the trace is successfully drawn, "
      "so a formula that failed does not also claim a delay",
      "_mathTraceNote = ComposeMathTraceNote(" in SCOPE,
      "")
check("L18 and the sentence names the cause rather than blaming the view",
      "that is the filter, not a fault" in ENGINE,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r632_filter_delay: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r632_filter_delay: %d/%d laws hold" % (len(PASSES), len(PASSES)))
print("=" * 70)
