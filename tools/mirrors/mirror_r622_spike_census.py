#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R622 — the impulse-pulse census and the discriminator it exists for.

His bench report is the specification: ~90 % good at 2 MS/s, nearly all
"uncertain data transition" at 5 MS/s, worse at 10, impulse pulses
throughout. SPI's transitionAtSample can only fire when Fs < 2*Fsclk, so
RAISING the rate must make it rarer. It does the opposite, which means
the samples are not spaced the way they claim.

The census must therefore do one job properly: tell a per-lane analog
fault apart from a shared-word digital one. If it only prints counts, it
hands the inference back to the reader -- which is how rounds get spent
on the wrong suspect.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC  = os.path.join(ROOT, "OcsFFT_Solution", "src")
CEN  = os.path.join(SRC, "OcsFFT.Core", "Signals", "LogicSpikeCensus.cs")
LA   = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
CASES= os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

def main():
    for p in (CEN, LA, CASES):
        if not os.path.isfile(p):
            print("mirror_r622: missing " + os.path.basename(p)); return 1
    cen = io.open(CEN, encoding="utf-8-sig", newline="").read()
    la  = io.open(LA,  encoding="utf-8-sig", newline="").read()
    cases = io.open(CASES, encoding="utf-8-sig", newline="").read()
    laws, bad = [], []
    def law(name, ok, detail=""):
        laws.append(name)
        if not ok: bad.append(name + ((" -- " + detail) if detail else ""))

    law("r622: the census lives in this assembly's namespace",
        "namespace Enf.OcsFFT.Core.Signals" in cen,
        "the first draft said OcsFFT.Core.Signals and would have been a "
        "CS0246 on his machine only")
    law("r622: coincidence across lanes is measured",
        "CoincidentShare" in cen and "spikeStartsPerSample" in cen,
        "this is the ONLY measurement that separates an analog fault from "
        "a shared-32-bit-word one")
    # Anchor on the EMITTED literal, not the word: "DIGITAL" also appears in
    # this file's own commentary, and a law satisfied by a comment is not a
    # law (the substring trap, now caught twice).
    law("r622: the verdict names the capture path when lanes agree",
        'sb.Append(" => DIGITAL: most spikes hit several lanes in the SAME sample, "' in cen)
    law("r622: and rules it out when they do not",
        'sb.Append(" => ANALOG/WIRE: spikes are independent per lane, which rules the "' in cen)
    law("r622: a mixed population is not forced into one answer",
        'sb.Append(" => MIXED:' in cen)
    law("r622: the flat-histogram reference is computed, not hand-written",
        re.search(r'double uniform = 1\.0 / 32\.0;', cen) is not None
        and "uniform * 4.0" in cen,
        "the standing rule: never ship a hand-computed constant inside a "
        "diagnostic -- 1/32 is derived from the bucket count")
    law("r622: window-clipped runs are excluded from the evidence",
        re.search(r'bool interior = runStart > 0 && i < sampleCount;', cen) is not None,
        "the first and last run are short because of where we cut, not "
        "because of a glitch")
    law("r622: counts are normalised per million samples",
        "SpikesPerMillion" in cen and "1000000.0" in cen,
        "his 2 / 5 / 10 MS/s runs cannot be compared on raw counts")
    law("r622: the census reads the SAME samples the decoders just read",
        re.search(r'LogicSpikeCensus\.Analyze\(\s*decodeCapture\.Words', la) is not None,
        "a verdict about different data than the complaint is worthless")
    law("r622: it stays quiet when there is nothing to report",
        re.search(r'if \(spikes\.TotalSpikes > 0\)', la) is not None,
        "a diagnostic that prints every pass stops being read by the third")
    law("r622: the self-test proves the ANALOG direction",
        "single-lane spikes are called out as per-lane" in cases)
    law("r622: the self-test proves the DIGITAL direction",
        "a sample corrupted on every lane is called out as the capture path" in cases,
        "a discriminator proven in only one direction is not a discriminator")
    law("r622: the self-test proves a clean signal reports nothing",
        "a clean square wave has no narrow pulses" in cases)
    law("r622: the width bound is proven to be a bound",
        "a four-sample run is not counted against a three-sample bound" in cases)

    # ---- R624: the verdict must carry the evidence that earns it --------
    law("r624: the coincidence verdict is a comparison against luck",
        "ExpectedCoincidencesByChance" in cen
        and re.search(r'census\.CoincidentSpikes > census\.ExpectedCoincidencesByChance \* 20\.0', cen) is not None,
        "an absolute ceiling answered MIXED for 3,800 coincidences against "
        "an expectation of 1.6 -- what matters is how far observation runs "
        "ahead of luck, not an arbitrary floor")
    law("r624: the null hypothesis is computed from this capture",
        re.search(r'double pairs = \(double\)census\.TotalSpikes \* \(census\.TotalSpikes - 1\) / 2\.0;', cen)
        is not None and "pairs / sampleCount" in cen)
    law("r624: the counts behind the share are printed",
        'Append(" of ")' in cen and "chance would give " in cen,
        "'50 %' out of four events and out of four thousand are different "
        "claims; the first version printed only the share")
    law("r624: a 32-bucket histogram is not read below 32 points",
        "census.TotalSpikes >= census.WordPositionHistogram.Length" in cen,
        "with four spikes a two-item pile-up is an 18 % coincidence -- the "
        "birthday problem, announced as 'the bit packer'")
    law("r624: and the pile-up must beat three sigma",
        "threeSigmaCount" in cen and "3.0 * sigma" in cen)
    law("r624: the packing inference is conditional, not asserted",
        "if one sample is one word" in cen,
        "a sample index mod 32 only means packing where the transport packs "
        "32 samples per word")
    law("r624: the narrowest run is always reported",
        "ShortestInteriorRun" in cen and "narrowest run " in cen,
        "a capture whose only defect is 6 samples wide used to report 'no "
        "narrow pulses' -- blind, and silent about being blind")
    # NB: the C# holds the ESCAPE SEQUENCE \u00b7, not the character, so a
    # law written with a real middle dot never matches. Match on text that
    # carries no escape at all.
    law("r624: so is the run-width distribution",
        "RunWidthHistogram" in cen and 'Append(" ' + chr(92) + 'u00b7 widths")' in cen)
    law("r624: an empty spike list says what it did NOT look at",
        "If the pulses you SEE are wider than that" in cen)
    for tag, text in (("tiny-histogram", "a 32-bucket histogram is not read from a handful of spikes"),
                      ("shows-luck", "the coincidence verdict shows the luck it is beating"),
                      ("few-can-decide", "few spikes can still be decisive when luck is ruled out"),
                      ("wide-glitch", "a glitch wider than the bound is still reported, not called absent"),
                      ("widths-shown", "the run-width distribution is always shown")):
        law("r624 " + tag + ": proven by a self-test", text in cases)

    for b in bad: print("  [FAIL] " + b)
    print("mirror_r622_spike_census: %d/%d" % (len(laws) - len(bad), len(laws)))
    return 1 if bad else 0

if __name__ == "__main__":
    sys.exit(main())
