# -*- coding: utf-8 -*-
"""R651 -- C37: the row says the frequency cell dies. It no longer does.

THE ROW, as the owner's table carries it:

    C37 | the frequency cell dies permanently when the view window is
          shorter than one signal period | OPEN (P1) -- acceptance
          criterion measured: a record window of two periods

THAT ROW IS STALE, and this mirror is the evidence rather than the
assertion. R592 measured the defect; R629 cured it and its own mirror
still passes. What nobody did afterwards was go back and MOVE THE ROW,
so the register has been advertising a P1 defect that the shipped
algorithm does not reproduce -- the same failure mode C04 had, where
the table carried a row that had been fixed thirty rounds earlier.

The honest way to close a row like this is not to read R629's mirror
and believe it. It is to run the SHIPPED algorithm against the ROW'S
OWN WORDS -- windows shorter than one period -- and against the OWNER'S
OWN ACCEPTANCE CRITERION -- a record window of two periods -- and to
keep the control that shows the defect was real, so "it is fixed" never
decays into "it was never broken".

WHAT THIS MIRROR DOES NOT CLAIM. The model below is the R592
transliteration, and its median-interval reader is a SIMPLIFICATION: it
takes the median of all crossing gaps, while the product's
MedianUpInterval implements the R260 window-serial law (spans whose
crossings share a window serial decide whenever any exist). So this
mirror can speak about BLANKING -- which depends only on how many
crossings exist -- and it deliberately does NOT adjudicate the exact Hz
of the first reading after a cold start on an ultra-short timebase,
where the two readers can differ. That first-tick deviation is
reported, not claimed as a product defect.
"""
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MIRRORS = os.path.join(ROOT, "tools", "mirrors")

FAILED = []


def check(name, ok, detail=""):
    tag = "[ok ]" if ok else "[FAIL]"
    if not ok:
        FAILED.append(name)
    print("   %s %s%s" % (tag, name, ("  -- " + detail) if detail else ""))


def note(key, value):
    print("   .... %-34s %s" % (key, value))


print("=" * 70)
print("mirror_r651_c37_stale  (C37: a P1 row that no longer reproduces)")
print("=" * 70)

# ---------------------------------------------------------------------
# The model, borrowed from the mirror that MEASURED the defect, and the
# two adaptation rules, borrowed from the mirror that cured it. Nothing
# is re-derived here: if either file changes, this round's claim moves
# with it.
# ---------------------------------------------------------------------
r592 = io.open(os.path.join(MIRRORS, "mirror_r592_lowrate_frequency.py"),
               encoding="utf-8").read()
ns = {}
exec(compile(r592[:r592.index('print("=" * 70)')], "r592-model", "exec"), ns)
Running = ns["Running"]

r629 = io.open(os.path.join(MIRRORS, "mirror_r629_c37_frequency_cell.py"),
               encoding="utf-8").read()
i0 = r629.index("def install(fixed):")
exec(compile(r629[i0:r629.index("# ----", i0)], "r629-install", "exec"), ns, ns)
install = ns["install"]


def run(sig_hz, rate_hz, sec_per_div, seconds=6.0):
    """Feed a clean sine, sample the reading once per 50 ms repaint."""
    window = int(math.ceil(rate_hz * 10.0 * sec_per_div))
    m = Running(window)
    n = int(rate_hz * seconds)
    tick = max(1, int(rate_hz * 0.05))
    out = []
    for k in range(n):
        m.add(math.sin(2.0 * math.pi * sig_hz * k / rate_hz))
        if k % tick == 0 and k > tick:
            out.append(m.frequency_hz(rate_hz))
    return out, window


# ---------------------------------------------------------------------
# 1. The control: the defect was REAL. Without it, "it is fixed" is an
#    unfalsifiable sentence.
# ---------------------------------------------------------------------
install(False)                                    # R592's adaptation
r, win = run(50.0, 925.0, 0.001)
blank_before = sum(1 for v in r if v == 0.0)
note("R592 algorithm, 1 ms/div", "%d of %d ticks blank" % (blank_before, len(r)))
check("L1 CONTROL (the defect was real, not remembered): with R592's "
      "adaptation rule the cell DOES collapse to zero on a window "
      "shorter than one period - this mirror can still see the bug it "
      "is about to declare absent",
      blank_before > 0,
      "%d of %d ticks blank at a %d-sample window"
      % (blank_before, len(r), win))

# ---------------------------------------------------------------------
# 2. The row's own words: "shorter than one signal period".
# ---------------------------------------------------------------------
install(True)                                     # the SHIPPED rule
PERIOD_FRACTIONS = []
rows = [(50.0, 925.0, 0.001), (50.0, 1.0e6, 0.001), (50.0, 1.0e6, 0.0001)]
worst_blank = 0
for sig, rate, spd in rows:
    r, win = run(sig, rate, spd)
    period = rate / sig
    blanks = sum(1 for v in r if v == 0.0)
    worst_blank = max(worst_blank, blanks)
    PERIOD_FRACTIONS.append(win / period)
    note("%.0f Hz @ %.0f S/s, %g s/div" % (sig, rate, spd),
         "window %.3f period, %d/%d blank" % (win / period, blanks, len(r)))

check("L2 C37 DOES NOT REPRODUCE: on the shipped algorithm, at every "
      "window the row describes - down to %.3f of a single period - the "
      "cell never blanks once. The 'permanent death' the register has "
      "been advertising as an open P1 is not in the product"
      % min(PERIOD_FRACTIONS),
      worst_blank == 0 and min(PERIOD_FRACTIONS) < 1.0,
      "0 blank ticks across %d window sizes, the shortest %.1f%% of a "
      "period" % (len(rows), 100.0 * min(PERIOD_FRACTIONS)))

# ---------------------------------------------------------------------
# 3. The OWNER'S acceptance criterion, in his own words: a record
#    window of two periods.
# ---------------------------------------------------------------------
worst_err = 0.0
worst_blank2 = 0
for sig, rate in ((50.0, 1.0e6), (1000.0, 1.0e6), (50.0, 925.0)):
    period = rate / sig
    spd = (2.0 * period / rate) / 10.0            # 10 divisions = 2 periods
    r, win = run(sig, rate, spd, seconds=max(6.0, 20.0 / sig))
    errs = [abs(v - sig) for v in r]
    worst_err = max(worst_err, max(errs))
    worst_blank2 += sum(1 for v in r if v == 0.0)
    note("%.0f Hz, window = 2 periods" % sig,
         "%d samples, worst error %.4f Hz" % (win, max(errs)))

check("L3 THE OWNER'S OWN ACCEPTANCE CRITERION IS MET: at a record "
      "window of exactly two periods the cell reads the true frequency "
      "on every tick, at three rate/frequency combinations, with no "
      "blanking at all",
      worst_blank2 == 0 and worst_err < 0.05,
      "0 blank ticks, worst error %.4f Hz across three combinations"
      % worst_err)

# ---------------------------------------------------------------------
# 4. What IS still imperfect, reported and deliberately not claimed.
# ---------------------------------------------------------------------
r, win = run(50.0, 1.0e6, 0.00001)
first, rest = r[0], r[1:]
note("ultra-short window, first tick", "%.2f Hz" % first)
note("ultra-short window, every later tick",
     "worst error %.4f Hz" % max(abs(v - 50.0) for v in rest))
check("L4 THE ONE RESIDUAL, REPORTED AND NOT CLAIMED: on a window of "
      "0.5%% of a period the model's FIRST tick after a cold start "
      "reads %.1f Hz instead of 50, and every tick after it is exact. "
      "This mirror does NOT call that a product defect: its median "
      "reader is the R592 simplification, while the product implements "
      "the R260 window-serial law that decides exactly this case. "
      "Saying so is the whole point - a model that omits a law cannot "
      "convict the code that has it" % first,
      abs(first - 50.0) > 1.0 and max(abs(v - 50.0) for v in rest) < 0.01,
      "one transient tick, then exact - mechanism not adjudicated here")

# ---------------------------------------------------------------------
# 5. The cure it rests on is still in the product.
# ---------------------------------------------------------------------
CS = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                          "Signals", "RunningMeasurements.cs"),
             "rb").read().decode("utf-8-sig")
check("L5 THE ROW CLOSES ON A CURE THAT IS STILL THERE: R629's two "
      "rules are in the shipped source, so this row is being closed "
      "against code rather than against a memory of code",
      "windowWatchedItDrive" in CS and "_samplesSinceUp" in CS,
      "both R629 conditions present in RunningMeasurements.cs")

print()
print("=" * 70)
if FAILED:
    print("mirror_r651_c37_stale: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r651_c37_stale: all laws hold")
print("=" * 70)
