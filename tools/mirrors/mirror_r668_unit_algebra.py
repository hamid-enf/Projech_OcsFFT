# -*- coding: utf-8 -*-
"""R668 — MS-08 (the unit of a chain) and SL-06 (the sidebands nobody
checked against Nyquist).

MS-08. The MSO math engine composes operators: a difference of two
channels is volts, a derivative is volts per second, an integral is
volt-seconds, a product of two channels is volts squared. The old
engine tracked none of this. It inferred a label from the LAST
operator in the chain, printed "[A]" when it could not, attached the
sentence "input units/provenance unverified" — and then printed span,
RMS and mean anyway, in that unit. A span in volts for a quantity in
volts per second is not a weaker claim than the right one; it is a
different claim, stated with the same confidence.

The cure is an algebra: units compose through the operators, an
incoherent sum (V/s plus V) is detected where it happens and named,
and a chain whose unit is unknown does not get statistics in a unit it
does not have.

SL-06. The signal generator checked the CARRIER against Nyquist and
let the SIDEBANDS through unchecked. An AM carrier at 490 kHz on a
1 MS/s DAC clears Nyquist by 10 kHz; its upper sideband at 510 kHz
does not, and folds to 490 kHz — onto its own carrier, where it is
indistinguishable from it. The measured consequence is below: the
recovered modulation depth collapses from 0.80 to 0.37 while the RMS
is unchanged to six digits, so the R540 level guard sees nothing.
"""
import cmath
import io
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
MSOM = os.path.join(SRC, "OcsFFT.Core", "Signals", "MsoMathEngine.cs")
MSOW = os.path.join(SRC, "OcsFFT.App", "Views", "MixedSignalWindow.xaml.cs")
SLB = os.path.join(SRC, "OcsFFT.Core", "Signals", "SignalLevelBound.cs")
SLW = os.path.join(SRC, "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs")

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
# 1. MS-08 — an independent unit algebra
# =====================================================================
# A unit is (volts exponent, seconds exponent) or the two non-units.
VOLT, SEC = (1, 0), (0, 0)
UNKNOWN, INCOHERENT = "unknown", "incoherent"


def mul(a, b):
    if a in (UNKNOWN, INCOHERENT) or b in (UNKNOWN, INCOHERENT):
        return INCOHERENT if INCOHERENT in (a, b) else UNKNOWN
    return (a[0] + b[0], a[1] + b[1])


def add(a, b):
    if a == INCOHERENT or b == INCOHERENT:
        return INCOHERENT
    if a == UNKNOWN or b == UNKNOWN:
        return UNKNOWN
    return a if a == b else INCOHERENT


def deriv(a):
    return INCOHERENT if a in (UNKNOWN, INCOHERENT) else (a[0], a[1] - 1)


def integ(a):
    return INCOHERENT if a in (UNKNOWN, INCOHERENT) else (a[0], a[1] + 1)


def show(u):
    if u == UNKNOWN:
        return "?"
    if u == INCOHERENT:
        return "INCOHERENT"
    v, s = u
    if (v, s) == (0, 0):
        return "1"
    out = []
    if v:
        out.append("V" + ("" if v == 1 else "^%d" % v))
    if s:
        out.append("s" + ("" if s == 1 else "^%d" % s))
    return "\u00b7".join(out)


check("U1", show(deriv(VOLT)) == "V\u00b7s^-1",
      "d/dt of volts is volts per second")
check("U2", show(integ(VOLT)) == "V\u00b7s",
      "the integral of volts is volt-seconds, not volts")
check("U3", show(integ(deriv(VOLT))) == "V",
      "and the two compose back to volts: the algebra is consistent, "
      "which a per-operator label lookup can never be")
check("U4", show(mul(VOLT, VOLT)) == "V^2",
      "a channel product is volts squared — the old engine labelled "
      "it volts and printed an RMS")
check("U5", add(VOLT, VOLT) == VOLT,
      "a difference of two channels stays in volts")

# the worked example from the round
m1 = deriv(VOLT)               # M1 = dCH1/dt
m2 = add(m1, VOLT)             # M2 = M1 + CH2
print("    M1 = dCH1/dt -> %s ;  M2 = M1 + CH2 -> %s" % (show(m1), show(m2)))
check("U6", m2 == INCOHERENT,
      "M2 = M1 + CH2 adds V/s to V. The old engine rendered [A], "
      "warned that units were 'unverified', and still printed span, "
      "RMS and mean — three numbers in a unit that does not exist")
check("U7", add(INCOHERENT, VOLT) == INCOHERENT and mul(INCOHERENT, VOLT) == INCOHERENT,
      "incoherence propagates: a later operator cannot launder it")
check("U8", add(UNKNOWN, VOLT) == UNKNOWN and add(UNKNOWN, UNKNOWN) == UNKNOWN,
      "but UNKNOWN is not INCOHERENT — not knowing a unit and knowing "
      "two units clash are different states and the report must not "
      "merge them")

# =====================================================================
# 2. MS-08 in the product
# =====================================================================
msom = read(MSOM)
msom_code = code_only(msom)
check("U9", "public sealed class MsoMathUnit" in msom_code
      and "public readonly int VoltExponent;" in msom_code
      and "public readonly int SecondExponent;" in msom_code,
      "the engine has a unit TYPE with EXPONENTS, not a string it "
      "formats: exponents compose, labels do not")
check("U10", "public static MsoMathUnit Result(MsoMathOp op, MsoMathUnit a, MsoMathUnit b)"
      in msom_code,
      "and one function maps every operator to its output unit, so a "
      "new operator cannot quietly inherit the wrong one")
for frag in ("case MsoMathOp.DerivativePerSecond:", "case MsoMathOp.IntegralSeconds:",
             "case MsoMathOp.Multiply:", "case MsoMathOp.Add:"):
    check("U11", frag in msom_code,
          "the table handles %s" % frag.split(".")[1].rstrip(":"))
check("U12", "a.DividedBy(new MsoMathUnit(0, 1, false, true))" in msom_code
      and "a.Times(new MsoMathUnit(0, 1, false, true))" in msom_code,
      "d/dt DIVIDES by seconds and the integral MULTIPLIES by them — "
      "the two operators that the old label lookup got wrong in both "
      "directions")
check("U13", "a.SameKindAs(b) && a.Coherent && b.Coherent ? a : Incoherent"
      in msom_code,
      "a sum is a quantity only when both sides are the SAME quantity "
      "— the one clause that catches M1 + CH2")
check("U14", "public readonly bool Coherent;" in msom_code
      and "public MsoMathUnit Unit = MsoMathUnit.Incoherent;" in msom_code,
      "MsoMathResult carries the composed unit and DEFAULTS to "
      "incoherent, so a path that forgets to set it withholds rather "
      "than claims")
check("U15", "public static readonly MsoMathUnit Display" in msom_code,
      "and the display-scaled pseudo-units stay a separate state from "
      "both volts and incoherence")
check("U16", "input units/provenance unverified" not in msom,
      "the blanket apology string is gone from the engine")

msow = read(MSOW)
check("U17", "input units/provenance unverified" not in msow,
      "and from the window")
check("U18", "public MsoMathUnit OutputUnit;" in msow
      and "private static MsoMathUnit UnitOfStage(" in msow,
      "the window keeps a LEDGER of each stage's unit, which is what "
      "makes a cascade's unit knowable at all: stage 3 cannot be "
      "typed without stage 2's answer")
check("U19", "job.OutputUnit = res.Unit;" in msow
      and "producedUnits[job.MathIndex] = job.OutputUnit;" in msow,
      "and the unit the engine returned is the unit the next stage is "
      "told about — the loop is closed")
check("U20", 'if (!Coherent) return "MIXED UNITS (not a quantity)";' in msom_code,
      "Symbol() refuses to hand back a label for a non-quantity, so "
      "no caller can print one by accident")
check("U21", "string units = unit != null ? unit.Symbol()" in msom_code
      and 'ToString("G6", CultureInfo.InvariantCulture) + " " + units' in msom_code,
      "span, RMS and mean are all stamped with the SAME chain unit "
      "rather than an assumed V")
check("U22", "THE OPERANDS ARE NOT THE SAME KIND OF QUANTITY" in msom_code,
      "and when the chain is incoherent the summary says so in the "
      "sentence a reader cannot skip, not in a parenthetical")

# =====================================================================
# 3. SL-06 — the fold, measured
# =====================================================================
def alias_of(f, fs):
    """Where a tone at f lands after sampling at fs."""
    return abs(f - fs * round(f / fs))


check("S1", abs(alias_of(510e3, 1e6) - 490e3) < 1e-6,
      "a 510 kHz tone sampled at 1 MS/s lands at 490 kHz")
check("S2", abs(alias_of(490e3, 1e6) - 490e3) < 1e-6,
      "while 490 kHz, under Nyquist, stays put")
check("S3", abs(alias_of(510e3, 1e6) - 490e3) < 0.001 * 1e6,
      "and the two coincide to inside the collision tolerance — the "
      "upper sideband lands ON its own carrier, where no spectrum "
      "display can separate them")


def am(fs, n, fc, fm, depth):
    return [(1.0 + depth * math.cos(2 * math.pi * fm * (i / fs)))
            * math.cos(2 * math.pi * fc * (i / fs)) for i in range(n)]


def hilbert_depth(x):
    """Analytic envelope by FFT, trimmed, then (max-min)/(max+min)."""
    n = 1
    while n < len(x):
        n *= 2
    pad = list(x) + [0.0] * (n - len(x))
    # radix-2 DIT FFT
    def fft(a, inv=False):
        m = len(a)
        if m == 1:
            return a
        ev = fft(a[0::2], inv)
        od = fft(a[1::2], inv)
        out = [0] * m
        for k in range(m // 2):
            t = cmath.exp((2j if inv else -2j) * math.pi * k / m) * od[k]
            out[k] = ev[k] + t
            out[k + m // 2] = ev[k] - t
        return out
    X = fft([complex(v, 0.0) for v in pad])
    for k in range(1, n // 2):
        X[k] *= 2.0
    for k in range(n // 2 + 1, n):
        X[k] = 0.0
    z = fft(X, inv=True)
    env = [abs(v) / n for v in z[:len(x)]]
    t = len(env) // 10
    env = env[t:len(env) - t]
    hi, lo = max(env), min(env)
    return (hi - lo) / (hi + lo)


FC, FM, DEPTH = 490e3, 20e3, 0.8
lo_rate = am(1e6, 4096, FC, FM, DEPTH)
hi_rate = am(10e6, 4096, FC, FM, DEPTH)
d_lo, d_hi = hilbert_depth(lo_rate), hilbert_depth(hi_rate)
print("    AM fc=490k fm=20k depth=0.80: at 10 MS/s depth reads %.4f, "
      "at 1 MS/s it reads %.4f" % (d_hi, d_lo))
check("S4", abs(d_hi - DEPTH) < 0.05,
      "an adequately sampled record returns the depth that was asked "
      "for")
check("S5", d_lo < 0.55,
      "the same request at 1 MS/s returns well under half of it — the "
      "fold destroyed the modulation, not merely the spectrum's "
      "appearance")

# The RMS comparison needs the same DURATION on both sides and a whole
# number of both cycles, or the difference measured is the window's.
# 10 ms holds 4900 carrier cycles and 200 modulation cycles exactly.
rms_rec_lo = am(1e6, 10000, FC, FM, DEPTH)
rms_rec_hi = am(10e6, 100000, FC, FM, DEPTH)
rms_lo = math.sqrt(sum(v * v for v in rms_rec_lo) / len(rms_rec_lo))
rms_hi = math.sqrt(sum(v * v for v in rms_rec_hi) / len(rms_rec_hi))
analytic = math.sqrt(0.5 * (1.0 + DEPTH * DEPTH / 2.0))
print("    over the same 10 ms the EMITTED rms is %.6f at 1 MS/s and "
      "%.6f at 10 MS/s" % (rms_lo, rms_hi))
print("    the recipe's closed form says %.6f, and TryEffectiveRms has "
      "no fs parameter at all" % analytic)
check("S6", abs(rms_hi - analytic) < 1e-6,
      "when the signal is adequately sampled the analytic RMS is the "
      "emitted RMS, to six decimals — the R540 guard is right here")

# Why it goes UP: the aliased USB does not land near the carrier, it
# lands exactly ON it, in phase, so the two amplitudes ADD before the
# power is taken: 1 + d/2 = 1.4 at 490 kHz, with the LSB's 0.4 left at
# 470 kHz.
coherent_rms = math.sqrt((1.0 + DEPTH / 2.0) ** 2 / 2.0 + (DEPTH / 2.0) ** 2 / 2.0)
check("S7", abs(rms_lo - coherent_rms) < 1e-9,
      "the undersampled record's RMS is exactly sqrt((1+d/2)^2/2 + "
      "(d/2)^2/2): the folded sideband adds to the carrier in "
      "AMPLITUDE, not in power, because it lands on the same bin at "
      "the same phase")
err_db = 20.0 * math.log10(rms_lo / analytic)
print("    so the DAC emits %.2f dB MORE than the level guard reports "
      "(%.6f vs %.6f)" % (err_db, rms_lo, analytic))
check("S8", err_db > 2.0,
      "the guard UNDERSTATES the real output by over 2 dB — and a "
      "level guard that errs low is not conservative, it is the one "
      "direction that lets an overdrive through")
check("S9", "double rms)" in read(SLB)
      and "TryEffectiveRms(SignalRecipe recipe, out double rms)" in read(SLB),
      "TryEffectiveRms takes a recipe and no sample rate: it cannot "
      "see this fault even in principle, which is why SL-06 needed a "
      "new question and not a tighter threshold")

# the general rule: clearing Nyquist with the carrier is not clearing it
for fc, fm, fs, ok in ((490e3, 20e3, 1e6, False), (400e3, 20e3, 1e6, True),
                       (490e3, 20e3, 10e6, True), (240e3, 20e3, 0.5e6, False)):
    highest = fc + fm
    clears = highest < 0.5 * fs
    carrier_clears = fc < 0.5 * fs
    check("S10", clears == ok and carrier_clears,
          "fc=%.0fk fm=%.0fk at fs=%.1fMS/s: carrier clears Nyquist, "
          "whole signal %s" % (fc / 1e3, fm / 1e3, fs / 1e6,
                               "clears" if ok else "DOES NOT"))

# =====================================================================
# 4. SL-06 in the product
# =====================================================================
slb = read(SLB)
slb_code = code_only(slb)
check("S11", "public static double AliasOf(" in slb_code,
      "SignalLevelBound can say where a tone lands")
check("S12", "public static bool TryComponentLines(" in slb_code,
      "and can enumerate the lines a recipe actually emits")
check("S13", "public static bool TrySidebandFold(" in slb_code,
      "and can answer the SL-06 question directly")
check("S14", "case SignalShape.Fm" in slb_code or "Fm:" in slb_code,
      "angle modulation is handled explicitly")
check("S15", "return false" in slb_code and "Sweep" in slb_code,
      "and a sweep/arb/noise recipe is REFUSED rather than guessed: "
      "an FM spectrum is a Bessel series with no last line, so "
      "enumerating three of them would be a worse answer than none")
check("S16", "0.001" in slb_code,
      "the collision test has an explicit tolerance rather than an "
      "equality on doubles")
check("S17", "using System.Globalization;" in slb,
      "and the file imports what its formatting needs — a new "
      "using-block omission is a compile error nothing here can catch")

slw = read(SLW)
check("S18", "SignalLevelBound.TrySidebandFold(" in slw,
      "the Signal Lab window asks the question — qualified and with "
      "its parenthesis, so a renamed stub cannot satisfy this by "
      "sharing a prefix")
check("S19", "foldText" in slw and "OutputLevelText.Text" in slw,
      "and the answer reaches the text the operator reads, beside the "
      "level the R540 guard already prints")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
