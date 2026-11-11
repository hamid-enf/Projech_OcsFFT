# -*- coding: utf-8 -*-
"""R668, the alignment spine — MS-10, MM-12 and MM-07.

THE LAW THAT WAS ONLY EVER A COMMENT.

Three rows of the owner's book say the same thing about three
different windows:

  MS-10  analog and digital captures are not necessarily simultaneous;
         skew must not be assumed known without a shared trigger or
         timestamp.
  MM-12  equal software position is not proof of skew or physical sync.
  MM-07  two-channel lag/phase must not be reported definitively
         without proof of physical synchronisation.

And the code agreed with all three — in prose. Before this round the
tree carried these sentences, every one of them true and every one of
them unenforced:

  DualChannelSource.cs  "Equal sample counters and one caller do not
                         establish a shared physical time origin."
  MixedCapture.cs       "Burst seams or physical synchronization are
                         not represented by this API."
  MsoMathEngine.cs      "Their units and synchronization are not
                         tracked here"

Underneath them, MixedCorrelationMath.Analyze still returned
MeanDelaySec, and the Measurement Suite still printed a skew in
nanoseconds to two decimals. A comment cannot refuse. The apology was
issued in advance and the number was printed anyway.

R668 makes the claim a VALUE: TimeAlignment, carried with the data,
naming its own evidence, and carrying the floor under any delay
derived from it. This mirror pins the arithmetic of that type and the
plumbing that consumes it.

THE FLOOR, derived rather than chosen: the claim "index i of A is
index i of B" is an integer relation. It says nothing about where
inside that sample interval either event fell, and a multiplexed front
end visits its channels in turn — so two rows sharing an index were
sampled as much as one period apart. The alignment's uncertainty is
therefore one sample period, 1/fs, and at 10 MS/s that is 100 ns,
which is 36 degrees of phase at 1 MHz.
"""
import io
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
ALIGN = os.path.join(SRC, "OcsFFT.Core", "Signals", "TimeAlignment.cs")
MIXC = os.path.join(SRC, "OcsFFT.Core", "Signals", "MixedCapture.cs")
IEEE = os.path.join(SRC, "OcsFFT.Core", "Signals", "IeeePulseMetrics.cs")
MEAS = os.path.join(SRC, "OcsFFT.App", "Views", "MeasurementSuiteWindow.xaml.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def code_only(text):
    """Strip // comments and /* */ blocks so a law cannot be satisfied
    by a sentence that describes it."""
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
# 1. The independent model of the claim
# =====================================================================
UNKNOWN, UNRELATED, SHARED_CLOCK, MEASURED, SAME_ACQ = range(5)


class Align(object):
    """A Python twin of TimeAlignment, written from the row text."""

    def __init__(self, relation, offset=float("nan"), unc=float("nan"), evidence="?"):
        self.relation = relation
        self.offset = offset
        self.unc = unc
        self.evidence = evidence

    @staticmethod
    def same_acquisition(fs, evidence):
        if not (fs > 0) or math.isinf(fs):
            raise ValueError("a shared acquisition must state its sample rate")
        return Align(SAME_ACQ, 0.0, 1.0 / fs, evidence)

    @staticmethod
    def measured(offset, unc, evidence):
        if math.isnan(offset) or math.isinf(offset):
            raise ValueError("a measured offset must be finite")
        if math.isnan(unc) or math.isinf(unc) or unc <= 0.0:
            raise ValueError("a measured offset must carry a positive uncertainty")
        return Align(MEASURED, offset, unc, evidence)

    @property
    def absolute(self):
        return self.relation in (SAME_ACQ, MEASURED)

    @property
    def relative(self):
        return self.absolute or self.relation == SHARED_CLOCK

    def resolvable(self, delay):
        if not self.absolute:
            return False
        if math.isnan(delay) or math.isinf(delay):
            return False
        return abs(delay) > self.unc


# A1..A6 — the relation table, which is the whole policy
check("A1", not Align(UNKNOWN).absolute and not Align(UNKNOWN).relative,
      "UNKNOWN licenses nothing: not an absolute delay, not even a "
      "relative one — the default, and the honest one")
check("A2", not Align(UNRELATED).absolute and not Align(UNRELATED).relative,
      "UNRELATED is not 'unmeasured', it is 'no common axis exists'")
check("A3", Align(SHARED_CLOCK).relative and not Align(SHARED_CLOCK).absolute,
      "SHARED CLOCK buys intervals and jitter and NOT an absolute skew: "
      "constant-but-unknown is still unknown")
a = Align.same_acquisition(10e6, "one trigger")
check("A4", a.absolute and abs(a.unc - 1e-7) < 1e-18,
      "SAME ACQUISITION at 10 MS/s carries a 100 ns floor = one sample "
      "period, because the claim it makes is an INTEGER index relation")
check("A5", Align.measured(3e-9, 2e-10, "cal").absolute,
      "a MEASURED offset is absolute, to the uncertainty it states")
refused = False
try:
    Align.measured(3e-9, 0.0, "cal with no error bar")
except ValueError:
    refused = True
check("A6", refused,
      "and a 'measured' offset with no uncertainty is refused outright "
      "— a measurement without a stated error is the thing this round "
      "exists to stop")

# A7..A10 — the floor comparison
check("A7", not a.resolvable(0.0),
      "zero never resolves: 'no delay was observed' and 'the question "
      "cannot be asked' are different sentences and must not share a 0")
check("A8", not a.resolvable(99e-9) and a.resolvable(101e-9),
      "at a 100 ns floor, 99 ns is withheld and 101 ns is reported — "
      "the comparison is strict and it is the only gate")
check("A9", not Align(SHARED_CLOCK).resolvable(1.0),
      "a one-SECOND skew is still withheld under a shared clock: the "
      "size of a number cannot supply the licence it lacks")
check("A10", not a.resolvable(float("nan")),
      "NaN resolves to nothing rather than to false-with-a-number")

# A11 — the phase floor the suite has to print
fs, f0 = 10e6, 1e6
floor_s = 1.0 / fs
floor_deg = 360.0 * f0 * floor_s
print("    at fs=%.0f MS/s and f0=%.0f MHz the floor is %.0f ns = %.1f deg"
      % (fs / 1e6, f0 / 1e6, floor_s * 1e9, floor_deg))
check("A11", abs(floor_deg - 36.0) < 1e-9,
      "the suite prints phase to 0.01 deg off a pair whose alignment "
      "floor is 36 deg — a reading 3600x finer than its own licence")

# =====================================================================
# 2. The product carries it
# =====================================================================
align_cs = read(ALIGN)
align_code = code_only(align_cs)
check("A12", "public enum TimeOriginRelation" in align_code
      and "Unknown = 0" in align_code,
      "TimeOriginRelation exists and UNKNOWN is zero — the default "
      "value of an uninitialised field is the honest answer")
for name in ("SameAcquisition", "MeasuredOffset", "SharedClockOnly",
             "Unrelated", "Unknown"):
    check("A13", ("public static TimeAlignment " + name + "(") in align_code,
          "the only way to build a %s claim is to state its evidence" % name)
check("A14", "public bool AbsoluteDelayIsMeasurable" in align_code
      and "public bool RelativeTimingIsMeasurable" in align_code
      and "public bool IsResolvable(double delaySeconds)" in align_code,
      "the three questions a consumer may ask are the three the type "
      "answers")
check("A14b", "return Relation == TimeOriginRelation.SameAcquisition\n"
      "                    || Relation == TimeOriginRelation.MeasuredOffset;"
      in align_code,
      "and an ABSOLUTE delay is licensed by exactly two relations, "
      "named: a predicate written as 'not Unrelated' would hand the "
      "licence to Unknown and SharedClockOnly, which is the whole "
      "fault this row exists for")
check("A14c", "return AbsoluteDelayIsMeasurable\n"
      "                    || Relation == TimeOriginRelation.SharedClockOnly;"
      in align_code,
      "while RELATIVE timing adds exactly one more — so the two "
      "predicates cannot silently converge")
check("A15", "PairFloorSamples = 1.0" in align_code,
      "the floor is ONE sample period and the header derives it from "
      "the integer-index claim rather than asserting it")
check("A16", "if (!AbsoluteDelayIsMeasurable) return false;" in align_code,
      "IsResolvable refuses before it compares — the licence is "
      "checked first, the magnitude second")
check("A17", 'throw new ArgumentException(' in align_code
      and 'uncertaintySeconds <= 0.0' in align_code,
      "MeasuredOffset refuses a non-positive uncertainty in the "
      "product, not only in this model")

mix = read(MIXC)
mix_code = code_only(mix)
check("A18", "public readonly TimeAlignment Alignment;" in mix_code,
      "MS-10: the mixed capture CARRIES the claim rather than implying "
      "it from two equal lengths and one rate field")
check("A19", "TimeAlignment.Unknown(" in mix_code
      and "the caller supplied two rows and one rate" in mix,
      "a caller that states nothing gets Unknown with the reason "
      "written out")
check("A20", "a common grid is not a common trigger" in mix,
      "AlignStreams — which RESAMPLES two independently acquired "
      "streams onto one index grid — stamps Unknown at the exact site "
      "where the old code's comment said the opposite")
check("A20b", "TimeAlignment.SameAcquisition(sampleRateHz," in mix_code
      and "the digital words are computed from the " in mix,
      "and the SYNTHETIC demo — whose words[i] is computed FROM "
      "ch1[i] at the same index — declares SameAcquisition, because "
      "there it is not a claim but a construction")
# Three sites in Core claim SameAcquisition, and the law is not their
# NUMBER -- it is that every one of them is a site where one domain is
# COMPUTED from the other inside the same method. Nothing that arrives
# from the instrument may assert this.
sa_sites = [("synthetic demo", "the digital words are computed from the "),
            ("derived comparator", "the lane words were thresholded from "),
            ("derived monitor", "the 3.3 V analog traces were synthesized ")]
check("A20c", mix_code.count("TimeAlignment.SameAcquisition(") == len(sa_sites)
      and all(ev in mix for _, ev in sa_sites),
      "every site in Core claiming a shared acquisition is one where "
      "one domain is COMPUTED from the other in the same method -- the "
      "synthetic demo, the derived comparator and the derived monitor "
      "-- and each states that construction as its evidence")
check("A20d", "TimeAlignment.SameAcquisition(" not in
      mix_code[:mix_code.find("private MixedCapture(")],
      "and no PUBLIC entry point manufactures the claim on the "
      "caller's behalf: a capture handed in from the instrument "
      "reaches the private ctor with whatever the caller could prove, "
      "which for every real acquisition path is Unknown")
check("A21", "public bool DelayIsMeasured;" in mix_code
      and "public double DelayFloorSeconds" in mix_code,
      "and the report carries the verdict beside the three delay "
      "fields, so no consumer can read one without the other")
check("A22", "r.DelayIsMeasured = capture.Alignment.AbsoluteDelayIsMeasurable" in mix_code,
      "the verdict is DERIVED from the claim at the one exit point")

ieee = read(IEEE)
ieee_code = code_only(ieee)
check("A23", "double freqHintHz, TimeAlignment alignment)" in ieee_code,
      "MM-07: AnalyzeDualChannel can be told what the caller proved")
check("A24", "public bool SkewIsAbsolute;" in ieee_code
      and "public double SkewFloorSeconds" in ieee_code
      and "public double PhaseFloorDeg" in ieee_code,
      "and the report carries the licence, the floor in seconds, and "
      "the floor in the unit the window actually renders")
check("A25", "public double SkewAmbiguityPeriodSeconds = double.NaN;" in ieee_code
      and "SkewAmbiguityPeriodSeconds = (!double.IsNaN(f0)" in ieee_code,
      "MM-07: the ambiguity nobody declared — a skew recovered from a "
      "WRAPPED phase is known only modulo one reference period")
check("A26", "SkewIsResolvable = resolvable" in ieee_code
      and "claim.IsResolvable(skewSec)" in ieee_code,
      "and the one question a UI should ask is answered in Core, once")

meas = read(MEAS)
meas_code = code_only(meas)
check("A27", "_refAlignment = TimeAlignment.SharedClockOnly(" in meas_code,
      "MM-12: the tap path's long match test now PRODUCES the claim it "
      "earned — one run header, one epoch, one end position: a shared "
      "clock, not a measured skew")
check("A28", "no per-channel trigger timestamp exists" in meas,
      "and names exactly what is missing, so the next round knows what "
      "would upgrade the claim")
check("A29", meas_code.count("_refAlignment = TimeAlignment.Unknown(") >= 2,
      "the file path and the no-selection path both answer Unknown")
check("A30", "_refAlignment = TimeAlignment.MeasuredOffset(" in meas_code
      and "shiftSamples / _sampleRateHz" in meas_code,
      "and the SYNTHETIC reference declares the offset this window "
      "itself authored — which turns the demo row into the suite's own "
      "end-to-end check")
check("A31", 'refSel <= 4 ? " \u00b7 software-aligned only' not in meas,
      "the hard-coded evidence sentence chosen by COMBO BOX INDEX is "
      "gone; adding a clause to the match test used to leave it "
      "unchanged")
check("A32", "_dualChannel.Alignment.Describe()" in meas_code,
      "and what prints is the claim the match test produced")
check("A33", "WITHHELD: skew not measurable from this pair" in meas
      and "BELOW FLOOR" in meas,
      "MM-07: the window withholds the skew in both failing cases and "
      "says which one it is")
check("A33b", "_dualChannel.Alignment.RelativeTimingIsMeasurable" in meas_code
      and "NO COMMON TIME AXIS" in meas,
      "and the WITHHELD case is split in two: a shared clock buys "
      "intervals (the r= and the phase stay measurements) while no "
      "common axis buys neither — collapsing them teaches the "
      "operator that a blank always means the same thing")
check("A34", "TimeAlignment refAlignment = _refAlignment;" in meas_code,
      "and the claim is FLATTENED with the samples before the worker "
      "starts (R620's shape): a claim about channel 2 pinned onto "
      "channel 3's numbers is worse than no claim")

# =====================================================================
# 3. The consequence, in numbers
# =====================================================================
# A wrapped phase cannot see whole cycles. This is the arithmetic the
# window now declares.
f0 = 1e6
for true_skew_ui in (0.25, 1.25, 2.25):
    true_skew = true_skew_ui / f0
    phase = (-360.0 * f0 * true_skew) % 360.0
    if phase > 180.0:
        phase -= 360.0
    reported = -(phase / 360.0) / f0
    if true_skew_ui == 0.25:
        check("A35", abs(reported - true_skew) < 1e-18,
              "a skew inside one period is recovered exactly")
    else:
        print("    true skew %.2f UI -> reported %.2f UI" % (true_skew_ui, reported * f0))
check("A36", abs((-(((-360.0 * f0 * (1.25 / f0)) % 360.0) - 360.0) / 360.0) / f0
                 - 0.25 / f0) < 1e-18,
      "a skew of 1.25 periods reads as 0.25 of one — the whole cycles "
      "are invisible, which is why the modulo must be printed beside it")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
