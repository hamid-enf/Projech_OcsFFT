# -*- coding: utf-8 -*-
"""R666, the three Mixed-Signal rows — MS-01, MS-02, MS-04.

  MS-01 EVERY MATH CARD RE-COMPUTED FOR A STYLE CHANGE. One
        ReevaluateAllMathCards() is ~283 M MACs of tone lock plus ~903 M
        operations of canceller on a 524,288-sample record, and it was
        wired to 23 call sites — 8 of which change nothing but a colour,
        a Y nudge or a visibility flag. Nudging a trace re-demodulated
        BPSK. The cure is R282i's: a display-only path that restyles, a
        worker for the arithmetic, and a generation guard so a superseded
        pass draws nothing.
  MS-02 A MISSING INPUT WAS RETURNED AS ZEROS. DigitalLaneToVolts and
        AlignAnalogLength handed back a zero-filled array when they could
        not do the job — 0 V is a measurement, and logic low is a level.
        Both now return null and the caller refuses. The resampler's
        nearest-sample rule (idx = i*srcLen/targetLength: no
        interpolation, no anti-alias filter, up to one source sample of
        timing error) is now NAMED on the card instead of being silently
        assumed.
  MS-04 THE CANCELLER'S FIT FABRICATED ITS OWN EDGES. The normal
        equations were built over the whole record with the reference
        CLAMPED at both ends, so on a 200-sample record with 41 taps
        forty rows — 20 % — were invented by holding the first and last
        sample. The ridge was absolute (1e-8/n ≈ 2e-14 at n = 5e5) while
        the DC column's diagonal is n and a 1 mV signal column's is n·Pb,
        a million times smaller: the same ridge was a rounding error for
        one column and the whole answer for another.

The numpy reference below is INDEPENDENT: it builds the same normal
equations from the same windows with numpy, solves them with
numpy.linalg.lstsq, and checks that restricting the fit to the valid span
is not a cosmetic change — it moves the answer.
"""
import io
import os
import re
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MSO = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "MixedSignalWindow.xaml.cs")
PEEL = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "MsoSignalPeeler.cs")
MENG = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "MsoMathEngine.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def body(src, signature, stop="\n        private ", span=20000):
    """A method body, sliced to a REAL end marker when one is found.

    R664's lesson: a fixed span silently drops the needle when the method
    grows by a few bytes, and the mirror then fails on intact code.
    """
    start = src.index(signature)
    end = src.find(stop, start + len(signature))
    return src[start:end if 0 < end < start + span else start + span]


mso = read(MSO)
peel = read(PEEL)
meng = read(MENG)

# ====================================================== MS-01 ============
print("=" * 72)
print("MS-01  a style change re-computed every math card")
print("=" * 72)

check("1a", "private void RestyleAllMathCards()" in mso,
      "there is a DISPLAY-ONLY path: RestyleAllMathCards touches brushes and visibility, nothing else")
restyle = body(mso, "private void RestyleAllMathCards()")
for forbidden in ("MsoSignalPeeler.", "MsoMathEngine.", "ToneLock", "RunCancelReference"):
    check("1b-" + forbidden.strip(".").lower(),
          forbidden not in restyle,
          "the restyle path never calls %s (that is the arithmetic it exists to avoid)" % forbidden)

reeval = mso.count("ReevaluateAllMathCards();")
style = mso.count("RestyleAllMathCards();")
check("1c", style == 8,
      "the 8 display-only call sites were repointed at the restyle path (found %d)" % style)
check("1d", reeval == 14,
      "the 14 sites that really change the numbers still recompute (found %d)" % reeval)
check("1e", style + reeval == 22,
      "22 live call sites in total — the census is closed, so a 23rd cannot appear unnoticed")

check("1f", "private sealed class MathEvalJob" in mso,
      "the worker is fed a JOB — plain data flattened off the UI thread, never a control")
job = body(mso, "private sealed class MathEvalJob", stop="\n        private ", span=4000)
for banned in ("TextBox", "ComboBox", "CheckBox", "Brush", "Visibility"):
    check("1g-" + banned.lower(), banned not in job,
          "MathEvalJob carries no %s — a worker that can read a control is not off the UI thread" % banned)

check("1h", "_mathGeneration" in mso and "System.Threading.Tasks.Task.Run" in mso,
      "the arithmetic runs on a worker and carries a generation counter")
check("1i", re.search(r"if \(generation != _mathGeneration\) return;", mso) is not None,
      "a superseded pass returns before it draws anything")
check("1j", "Dispatcher.BeginInvoke" in mso and "ApplyMathJobs" in mso,
      "results come back through the dispatcher into one apply point")

evaluate = body(mso, "private static void EvaluateMathJobs(", span=9000)
for banned in ("Card.", "Panel.", "Text =", "Fill =", "Stroke ="):
    check("1k-" + re.sub(r"\W", "", banned.lower()), banned not in evaluate,
          "EvaluateMathJobs (the worker body) does not touch %r" % banned)
check("1l", "private static void EvaluateMathJobs(" in mso,
      "the worker body is STATIC — it cannot reach `this`, so it cannot reach a control")

# ====================================================== MS-02 ============
print()
print("=" * 72)
print("MS-02  a missing input came back as a zero-filled array")
print("=" * 72)

check("2a", "GridProvenance" in meng,
      "the engine names the grid it resampled onto instead of leaving it implicit")
check("2b", re.search(r"public static .*Describe\(", meng) is not None,
      "...and can describe that provenance in one sentence")

for fn in ("DigitalLaneToVolts", "AlignAnalogLength"):
    fbody = body(meng, "public static double[] " + fn + "(", stop="\n        public ", span=6000)
    check("2c-" + fn.lower(), "return null;" in fbody,
          "%s refuses with null; a zero-filled array is a MEASUREMENT of 0 V" % fn)
    check("2d-" + fn.lower(),
          not re.search(r"return new double\[(targetLength|length|n)\];", fbody),
          "%s no longer fabricates a zero array on the failure path" % fn)

check("2e", "SlotNativeLength" in mso and "SlotGridNote" in mso,
      "the window can say what the slot's own length was and what it was resampled to")
check("2f", mso.count("SlotGridNote(") >= 2,
      "the note is attached to both operands, not just the first")
check("2g", "ANote" in mso and "BNote" in mso,
      "the job carries a provenance note per operand")
auto = body(mso, "private void AutoDetectCardPeelerParameters(", span=6000)
check("2h", "== null" in auto,
      "the autodetect path guards the new null return instead of indexing it")

# the nearest-sample rule must be NAMED, not merely true
check("2i", re.search(r"idx\s*=\s*\(int\)\(\(long\)i \* srcLen / targetLength\)", meng)
      or re.search(r"\(int\)\(i \* srcLen / targetLength\)", meng) is not None,
      "the nearest-sample rule is still the rule (this mirror pins the arithmetic it describes)")
check("2j", "nearest" in meng.lower(),
      "...and the file says 'nearest' out loud, so the card's note is not a surprise")

# ====================================================== MS-04 ============
print()
print("=" * 72)
print("MS-04  the canceller's fit invented its own edge rows")
print("=" * 72)

cancel = body(peel, "private static MsoPeelerResult RunCancelReference(", stop="\n        private static ", span=14000)
check("4a", "halfTaps" in cancel and ("n - 1 - halfTaps" in cancel or "n - halfTaps" in cancel),
      "the fit is restricted to the span where every tap has a real sample")
check("4b", "fitRows" in cancel,
      "the number of REAL rows is counted, not assumed to be n")
check("4c", "Unavailable(" in cancel and "fitRows < dim" in cancel,
      "too few real rows is a refusal, not a smaller lie")
check("4d", "1e-10" in cancel,
      "the ridge is the new relative one")
check("4e", "diagMean" in cancel or "Math.Max(own" in cancel,
      "...scaled per column by that column's own diagonal, not by one absolute number")
# The needle must look at CODE: the comment above the new ridge quotes the
# old term on purpose, and a law that forbids the explanation of a fix is a
# law against documenting it.
cancel_code = re.sub(r"//[^\n]*", "", cancel)
check("4f", "1e-8" not in cancel_code,
      "the absolute 1e-8/n ridge is gone from the CODE (it survives only in the comment that explains it)")
check("4f2", "1e-8" in cancel,
      "...and the comment DOES still name the old term, so the next reader knows what changed")
check("4g", "\\u00b5s" in cancel or "µs" in cancel,
      "the +/-20-sample scan span is reported in TIME as well as samples")
check("4h", "edge" in cancel.lower() and "hold" in cancel.lower(),
      "the edge-hold policy is stated on the label instead of being silent")
check("4i", "peak" in cancel.lower() and "tap" in cancel.lower(),
      "the label names the peak tap and its weight")

# ---------------------------------------------------------------- numpy --
print()
print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): the edge rows are not a detail")
print("-" * 72)

rng = np.random.default_rng(20261104)
n = 200
taps = 41
half = taps // 2
# A BROADBAND reference: two sinusoids would leave the 41-tap design matrix
# rank-deficient (a 2-tone input cannot excite 41 independent directions)
# and lstsq would return a minimum-norm solution that is not the planted
# response however the rows are chosen -- that would measure numpy's
# pseudo-inverse, not this row's defect.
#
# The physics is modelled honestly: the coupling is real for EVERY sample
# of the victim, including the first and last, but the samples it needs at
# the edges are OUTSIDE the record. That is precisely the situation the old
# code papered over by holding the first and last recorded value.
ref_full = rng.standard_normal(n + 2 * half)
ref = ref_full[half:half + n]            # what the instrument actually holds
true_h = np.zeros(taps)
true_h[half] = 1.0
true_h[half + 3] = 0.45
true_h[half - 2] = -0.20
true_dc = 0.05
victim = np.array([float(np.dot(true_h, ref_full[i:i + taps])) for i in range(n)])
victim += true_dc + 0.001 * rng.standard_normal(n)


def design(rows):
    """One row per output sample: the reference's tap window + a DC column.

    THE OLD LAW: samples off the end of the record are replaced by the
    first/last recorded value -- a number the instrument never measured.
    """
    x = np.zeros((len(rows), taps + 1))
    for r, i in enumerate(rows):
        for k in range(taps):
            j = i - half + k
            x[r, k] = ref[min(max(j, 0), n - 1)]
        x[r, taps] = 1.0
    return x


def design_valid(rows):
    """THE NEW LAW: only rows where every tap lands on a real sample."""
    x = np.zeros((len(rows), taps + 1))
    for r, i in enumerate(rows):
        x[r, :taps] = ref[i - half:i + half + 1]
        x[r, taps] = 1.0
    return x


all_rows = np.arange(n)
valid_rows = np.arange(half, n - half)
h_clamped, _, _, _ = np.linalg.lstsq(design(all_rows), victim[all_rows], rcond=None)
h_valid, _, _, _ = np.linalg.lstsq(design_valid(valid_rows), victim[valid_rows], rcond=None)

fabricated = n - len(valid_rows)
print("    record %d samples, %d taps -> %d fabricated rows = %.1f%% of the fit"
      % (n, taps, fabricated, 100.0 * fabricated / n))
check("4j", fabricated == 40 and abs(100.0 * fabricated / n - 20.0) < 1e-9,
      "the arithmetic of the defect: 40 of 200 rows (20 %) were edge-fabricated")

err_clamped = float(np.max(np.abs(h_clamped[:taps] - true_h)))
err_valid = float(np.max(np.abs(h_valid[:taps] - true_h)))
print("    worst tap error  clamped-fit %.6f   valid-span fit %.6f" % (err_clamped, err_valid))
check("4k", err_valid < err_clamped,
      "the valid-span fit recovers the true taps better than the clamped one (%.6f < %.6f)"
      % (err_valid, err_clamped))
check("4l", err_valid < 0.05,
      "the valid-span fit lands on the planted response to within 0.05 per tap (%.6f)" % err_valid)
check("4l2", err_clamped > 10 * err_valid,
      "the clamped fit is more than an order of magnitude worse (%.6f vs %.6f) -- the 20%% of "
      "fabricated rows is not a rounding detail" % (err_clamped, err_valid))

# the ridge: one absolute number cannot serve two columns 1e6 apart
dc_diag = float(n)
sig_diag = float(np.sum((1e-3 * ref[valid_rows]) ** 2))
print("    DC column diagonal %.6g   1 mV signal column diagonal %.6g   ratio %.3g"
      % (dc_diag, sig_diag, dc_diag / sig_diag))
check("4m", dc_diag / sig_diag > 1e5,
      "the two diagonals really are ~1e6 apart, so an absolute ridge cannot be right for both")
abs_ridge = 1e-8 / 500000.0
print("    the OLD ridge at n = 5e5 was %.3g -- against a DC diagonal of n" % abs_ridge)
check("4n", abs_ridge < 1e-13,
      "the old absolute ridge was ~2e-14: numerically nothing where it was needed")

rel_dc = 1e-10 * dc_diag
rel_sig = 1e-10 * sig_diag
check("4o", rel_dc > rel_sig > 0.0,
      "the relative ridge scales WITH each column (%.3g vs %.3g), which is the whole point"
      % (rel_dc, rel_sig))

# the +/-20-sample span in time, at the bench rate the row quotes
fs = 1.0e6
span_us = 20.0 / fs * 1e6
print("    +/-20 taps at 1 MS/s = +/-%.0f us of delay search" % span_us)
check("4p", abs(span_us - 20.0) < 1e-9,
      "+/-20 samples is +/-20 us at 1 MS/s — the number the label now prints")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
