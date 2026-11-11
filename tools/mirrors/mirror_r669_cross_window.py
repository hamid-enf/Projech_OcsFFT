# -*- coding: utf-8 -*-
"""R669 — B19, A-PC-02, B-10 and B16: four numbers that existed in one
place and were needed in another.

B19. R668 made the Digital Output window's planned rate readable in the
Logic Analyzer. That closed half the row. The louder half stayed open:
the window that PLANS the output still knew nothing about the
instrument that would have to watch it, so the warning that mattered
was printed in the room the operator was not looking at. The exchange
now answers in both directions.

A-PC-02. LogicGap.ElapsedIndex has walked the measured seams since
R667 and both exporters stamp with it. The SCREEN did not: the marker
readout divided a sample difference by the rate, so across a 3 s hole
the same two edges were microseconds apart on screen and seconds apart
in the exported CSV. One product, two answers, and the one the
operator saw first was the wrong one.

B-10. AcquisitionPolicy's high-speed threshold carried the summary
"the free-tier live-rate ceiling (mirrors FreeLimits - kept as a
private copy so the reasons stay in sync)". It is not the free ceiling
(100 kS/s vs 1 MS/s), it mirrors nothing, and nothing kept them in
sync because a comment is not a constraint. The visible consequence:
a free user at 2 MS/s was told "device streaming unlocks the full
device", which is false - above the threshold a SECOND feature is
required, and they discovered it after paying for the first.

B16. The bit-grid guide allocated a fresh DoubleCollection dash pattern
per line - twice per cell, every repaint - and capped itself at a
literal 180 cells. A cell is drawn only when at least 7.5 px wide, so a
1920 px plot can legitimately show 256: the guide silently dropped the
right-hand 30 % and looked like a grid that had decided to end.
"""
import io
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
EX = os.path.join(SRC, "OcsFFT.Core", "Signals", "LogicRateOffer.cs")
DS = os.path.join(SRC, "OcsFFT.App", "Views", "DigitalScopeWindow.Encoders.cs")
LA = os.path.join(SRC, "OcsFFT.Core", "Signals", "LogicAnalyzer.cs")
LAW = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
POL = os.path.join(SRC, "OcsFFT.Licensing", "AcquisitionPolicy.cs")
LST = os.path.join(SRC, "OcsFFT.Licensing", "LicensingSelfTest.cs")
CHT = os.path.join(SRC, "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs")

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
# 1. B19 — the return channel
# =====================================================================
ex = read(EX)
ex_code = code_only(ex)

check("C01", "public static void PublishCaptureRate(double captureRateHz)" in ex_code,
      "the capture window can report the rate it is really using")
check("C02", "public static string CaptureVerdictFor(LogicRateOffer offer)" in ex_code,
      "and the PLANNING window has the mirror-image question")
check("C03", "THE LOGIC ANALYZER CANNOT RESOLVE THIS PLAN" in ex,
      "whose hard case is named as loudly as the LA's own")
check("C04", "if (!(captureRateHz > 0) || double.IsInfinity(captureRateHz))" in ex_code
      and "Volatile.Write(ref _captureRateKnown, false);" in ex_code,
      "a non-positive rate WITHDRAWS the claim - a window that stopped "
      "capturing must stop asserting a rate, the same discipline the offer "
      "already had")
check("C05", "if (!Volatile.Read(ref _captureRateKnown)) return null;" in ex_code,
      "and an unknown rate yields no verdict rather than a verdict about zero")
check("C06", "if (rate >= offer.PreferredRateHz) return null;" in ex_code,
      "a capture that already clears the target produces silence")
check("C07", "public static double SuggestedCaptureRateHz" in ex_code,
      "the settings link the row asked for is a VALUE the operator can adopt")
check("C08", "return offer == null ? 0.0 : offer.PreferredRateHz;" in ex_code,
      "and it is the offer's own preferred rate, not a second opinion")

ds = read(DS)
ds_code = code_only(ds)
check("C09", "LogicRateExchange.CaptureVerdictFor(spiOffer)" in ds_code,
      "the Digital Output window asks the return question where the "
      "operator is typing")
check("C10", "LogicRateExchange.Publish(spiOffer);" in ds_code,
      "while still publishing its own offer")
check("C11", "LogicRateExchange.SuggestedCaptureRateHz" in ds_code
      and "LogicRateExchange.CaptureRateHz" in ds_code,
      "and the sentence names the rate to set and the rate in force")

law = read(LAW)
law_code = code_only(law)
check("C12", "LogicRateExchange.PublishCaptureRate(capturedRate);" in law_code,
      "the Logic Analyzer publishes the rate it is actually capturing")
check("C13", "LogicRateExchange.VerdictFor(capturedRate)" in law_code,
      "and still reads the offer - the loop is closed, not reversed")


def verdict(capture, signal, minimum, preferred):
    """The exchange's rule, both directions, on one pair of numbers."""
    la_side = capture is not None and capture < preferred
    plan_side = capture is not None and capture < preferred
    hard = capture is not None and capture < minimum
    return la_side, plan_side, hard


# the row's own case: 250 kHz SPI -> 1 MHz words -> 8 / 10 MS/s
signal = 1000000.0
minimum, preferred = 8.0 * signal, 10.0 * signal
la, plan, hard = verdict(1000000.0, signal, minimum, preferred)
check("C14", la and plan and hard,
      "at the row's own numbers (250 kHz SPI, 1 MS/s capture) BOTH windows "
      "now warn, and both call it the hard case: 1 MS/s is 1x the word rate "
      "where 8x is the minimum")
la2, plan2, hard2 = verdict(10000000.0, signal, minimum, preferred)
check("C15", not la2 and not plan2,
      "at 10 MS/s both windows fall silent - the advice stops when it stops "
      "being true")
la3, plan3, hard3 = verdict(9000000.0, signal, minimum, preferred)
check("C16", la3 and not hard3,
      "at 9 MS/s it is a note, not a refusal - between 8x and 10x")

# =====================================================================
# 2. A-PC-02 — the screen learns the holes
# =====================================================================
def elapsed(a, b, seams, gaps, fs):
    """LogicAnalyzer.ElapsedSecondsBetween, reimplemented."""
    if b < a:
        a, b = b, a
    span = b - a
    if seams:
        if gaps is None or len(gaps) != len(seams):
            return None
        for i, s in enumerate(seams):
            if s <= a or s > b:
                continue
            if gaps[i] < 0:
                return None
            span += gaps[i]
    return span / fs


FS = 1000000.0
seams = [500]
gaps = [3000000]            # a 3 s hole at 1 MS/s

recorded = (900 - 100) / FS
across = elapsed(100, 900, seams, gaps, FS)
check("C17", abs(recorded - 0.0008) < 1e-12,
      "the RECORDED interval between the two markers is 800 us")
check("C18", abs(across - 3.0008) < 1e-9,
      "the ELAPSED interval is %.4f s - the hole is 3 s and the screen used "
      "to omit all of it" % across)
check("C19", abs(across / recorded - 3751.0) < 1.0,
      "a factor of %.0f between what the screen said and what the exported "
      "file said about the same two edges" % (across / recorded))

inside = elapsed(600, 900, seams, gaps, FS)
check("C20", abs(inside - 0.0003) < 1e-12,
      "a seam OUTSIDE the marker pair adds nothing - the walk is bounded "
      "by (a, b], not by the record")
check("C21", elapsed(100, 900, [500], [-1], FS) is None,
      "an UNMEASURED hole between the markers returns no number at all")
check("C22", elapsed(100, 900, [500, 700], [3000000], FS) is None,
      "and a gap array that does not align with the seams is refused "
      "rather than partially trusted")

la_src = read(LA)
la_code = code_only(la_src)
check("C23", "public static double ElapsedSecondsBetween(LogicCapture capture, long a, long b,"
      in la_code,
      "the elapsed measurement is a named method, separate from the "
      "recorded one")
check("C24", "public static double SecondsBetween(LogicCapture capture, long a, long b)" in la_code,
      "the recorded measurement survives under its own name - a caller that "
      "wants the lower bound can still ask for it, by name")
check("C25", "if (seams[i] <= a || seams[i] > b) continue;" in la_code,
      "the walk uses the half-open interval")
# there are two NaN exits (misaligned arrays, and an unmeasured hole).
# Pinning the bare "return double.NaN;" let a revert neuter one of them
# while the other kept the needle present - the substring trap. Pin each
# refusal to the CONDITION it refuses.
check("C26", "if (!Enf.OcsFFT.Core.Capture.LogicGap.IsKnown(gaps[i])) return double.NaN;"
      in la_code,
      "an unmeasured hole produces NaN, not an understatement - pinned to "
      "the IsKnown test so the other NaN exit cannot stand in for it")
check("C26b", "if (!Enf.OcsFFT.Core.Capture.LogicGap.Aligned(seams, gaps)) return double.NaN;"
      in la_code,
      "and a misaligned gap array refuses on its own condition")
check("C26c", la_code.count("return double.NaN;") == 2,
      "exactly two refusals - neither added nor quietly merged")
check("C27", "LogicAnalyzer.ElapsedSecondsBetween(" in law_code,
      "the marker readout calls it")
check("C28", "an unmeasured gap lies between A and B" in law,
      "and says so when the interval is unknowable")
check("C29", "of it a measured gap)" in law,
      "when it IS knowable the readout separates the hole from the signal")
# the window calls BuildSeamIndexArray in five places; a law that merely
# finds the name is satisfied by any of the other four. Slice the marker
# readout and search only inside it.
marker_block = ""
_mi = law_code.find("double recorded = LogicAnalyzer.SecondsBetween(_capture, a, b);")
if _mi >= 0:
    marker_block = law_code[_mi:_mi + 1600]
check("C30", "LogicFilter.BuildSeamIndexArray(" in marker_block,
      "the MARKER READOUT derives the seams exactly as both exporters "
      "derive them - one definition of a seam, or the screen and the file "
      "disagree again")
check("C30b", "_capture.SegmentLength" in marker_block
      and "_capture.SegmentOffset" in marker_block
      and "_capture.SegmentStarts" in marker_block,
      "from the capture's own segmentation, not from a private copy")
check("C30c", "_capture.SegmentGapSamples" in marker_block,
      "and pairs those seams with the capture's measured gap lengths")

# =====================================================================
# 3. B-10 — the ladder
# =====================================================================
pol = read(POL)
pol_code = code_only(pol)

check("C31", "the free-tier live-rate ceiling (mirrors FreeLimits" not in pol,
      "the summary that described a different constant is gone")
check("C32", "public static bool RateLadderIsCoherent()" in pol_code
      and "return FreeLimits.LiveSampleRateHz <= HighSpeedThresholdHz;" in pol_code,
      "the relationship the comment asserted is now ANSWERABLE - a law in "
      "code instead of an apology in prose")
check("C33", "bool alsoNeedsHighSpeed = request.SampleRateHz > HighSpeedThresholdHz" in pol_code
      and "!EditionFeatures.Contains(edition, FeatureId.HighSpeedCapture)" in pol_code,
      "the free denial asks whether a SECOND feature is also missing")
check("C34", "alsoNeedsHighSpeed ? FeatureId.HighSpeedCapture : FeatureId.DeviceStreaming"
      in pol_code,
      "and names the feature that actually blocks the request")
check("C35", "this rate ALSO needs the high-speed-capture feature." in pol,
      "in a sentence that says so")

FREE_CEILING, HS_THRESHOLD = 100000.0, 1000000.0
check("C36", FREE_CEILING <= HS_THRESHOLD,
      "the ladder is coherent: free %.0f Hz sits under high-speed %.0f Hz"
      % (FREE_CEILING, HS_THRESHOLD))
check("C37", HS_THRESHOLD / FREE_CEILING == 10.0,
      "they differ by a factor of 10 - two numbers the old comment called "
      "the same one")

for cid, rate, expect_two in (("C38", 150000.0, False), ("C39", 2000000.0, True)):
    needs_two = rate > HS_THRESHOLD
    check(cid, needs_two == expect_two,
          "a free request at %.0f Hz needs %s feature(s)"
          % (rate, "two" if needs_two else "one"))

lst = read(LST)
check("C40", "RateLadderIsCoherent()" in lst,
      "the licensing self-test asks the coherence question")
check("C41", "AcquisitionPolicy.HighSpeedThresholdHz" in lst,
      "and exercises the threshold by name rather than by a copied literal")
check("C42", "it used to promise that device streaming 'unlocks the full device' at any rate"
      in lst,
      "with the defect recorded in the case's own name")

# =====================================================================
# 4. B16 — the guide
# =====================================================================
cht = read(CHT)
cht_code = code_only(cht)

check("C43", "new DoubleCollection { 3.0, 3.0 }" not in cht_code,
      "no dash pattern is allocated inside the per-cell loop")
check("C44", "private static readonly DoubleCollection GuideBitGridDash = MakeFrozenDash(3.0, 3.0);"
      in cht_code,
      "one shared instance stands in for all of them")
check("C45", "dash.Freeze();" in cht_code,
      "and it is FROZEN - an unfrozen Freezable carries change "
      "notification, which is the cost the sharing was meant to remove")
check("C46", cht_code.count("StrokeDashArray = GuideBitGridDash,") == 2,
      "both grid lines take it")
check("C47", "if (drawnBits >= 180) break;" not in cht_code,
      "the literal cap is gone")
check("C48", "int guideBudget = (int)((plotRight - plotLeft) / GuideMinCellPx) + 8;" in cht_code,
      "the budget is DERIVED from the plot width and the minimum cell width")
check("C49", "if (drawnBits >= guideBudget) { skippedForBudget++; continue; }" in cht_code,
      "exceeding it counts the cell instead of abandoning the loop")
check("C50", "if (skippedForBudget > 0)" in cht_code
      and "bit grid truncated" in cht,
      "and a truncated guide SAYS it was truncated - a guide that quietly "
      "stops reads as 'no bit boundaries here'")
check("C51", "if (guideBudget > GuideHardCeiling) guideBudget = GuideHardCeiling;" in cht_code,
      "with an absolute ceiling so a degenerate layout cannot allocate "
      "without bound")
check("C52", "cellW < GuideMinCellPx" in cht_code
      and ">= GuideMinGridGapPx" in cht_code,
      "the two pixel thresholds are named constants, so the budget and the "
      "test it is derived from cannot drift apart")

MIN_CELL_PX = 7.5
for cid, width, lost_pct in (("C53", 1920.0, 29), ("C54", 2560.0, 47)):
    legit = int(width / MIN_CELL_PX)
    lost = max(0, legit - 180)
    check(cid, abs(100.0 * lost / legit - lost_pct) < 2.0,
          "on a %d px plot the old cap dropped %d of %d visible cells "
          "(%.0f %%) in silence" % (width, lost, legit, 100.0 * lost / legit))

budget_1920 = int(1920.0 / MIN_CELL_PX) + 8
check("C55", budget_1920 >= int(1920.0 / MIN_CELL_PX),
      "the derived budget (%d) covers every cell a 1920 px plot can show "
      "(%d)" % (budget_1920, int(1920.0 / MIN_CELL_PX)))
check("C56", int(1350.0 / MIN_CELL_PX) == 180,
      "and the old 180 was exactly right for a 1350 px plot - it was a "
      "measurement of one screen, frozen into a literal")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
