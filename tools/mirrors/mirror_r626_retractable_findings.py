# -*- coding: utf-8 -*-
"""R626 mirror -- a window that could not measure must not accuse the capture.

(Updated for MIN-1, the V2 LA audit, 2026-12: the evidence key is now
namespaced per SCK gate -- spi.observed-clock-period:sck<N> -- so the laws
pin EvidenceForGate at the complaint and both evidence sites instead of the
shared const. The merge withdraws by EvidenceKey and needed no change.)

"SPI has no reliable observed clock-period estimate: too few complete
periods" appeared on his 2 MS/s bench run beside a decode holding 44 rows.
Forty-four 8-bit words carry ~352 clock periods and the estimator needs
four, so that sentence cannot be true of his capture. It is true of a
single IDLE decode window -- and R603's deep decode split his sparse
capture into fifteen of them. Absence of evidence in one slice is not
evidence of absence when a sibling slice measured the very thing.
"""
import io, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
IDEC = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "IDecoder.cs")
SPI = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
LA = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
ST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")


def read(p):
    return io.open(p, encoding="utf-8-sig", newline="").read()


def body(text, header):
    i = text.find(header)
    if i < 0:
        return ""
    j = text.find("{", i)
    if j < 0:
        return ""
    depth, k = 0, j
    while k < len(text):
        if text[k] == "{":
            depth += 1
        elif text[k] == "}":
            depth -= 1
            if depth == 0:
                return text[j:k + 1]
        k += 1
    return text[j:]


idec, spi, la, st = (read(p) for p in (IDEC, SPI, LA, ST))
merge = body(la, "private DecoderResult DecodePlanned(")
estimate = body(spi, "private static double EstimateSamplesPerClock(")

laws = []
def law(ok, name):
    laws.append((bool(ok), name))


# --- the mechanism ---
law("public sealed class RetractableWarning" in idec,
    "a negative finding is its own type, not an ordinary warning string")
law("public readonly string EvidenceKey" in idec,
    "it names the measurement it failed to make")
law("a retractable warning must name the measurement it failed to make" in idec,
    "an unnamed negative finding is refused -- nothing could ever withdraw it")
law("public readonly List<RetractableWarning> RetractableWarnings" in idec
    and "public readonly List<string> MeasurementEvidence" in idec,
    "DecoderResult carries both the complaints and the evidence that answers them")
law("RetractableWarnings.Add(new RetractableWarning(evidenceKey, text));" in idec
    and "Warnings.Add(text);" in idec,
    "a retractable finding still renders into Warnings, so an unmerged decode is unchanged")
law("if (!MeasurementEvidence.Contains(evidenceKey)) MeasurementEvidence.Add(evidenceKey);" in idec,
    "evidence is recorded once however often it is noted")

# --- the estimator and why the finding is retractable at all ---
# R717 re-derived this law rather than re-pinning it. The literal it used
# to test (`periodCount < 4 ? 0.0 : shortestPeriod`) is gone because the
# estimator no longer returns the GLOBAL MINIMUM period -- one spurious
# 1-sample spike anywhere in a multi-megasample capture set the answer for
# the whole capture, and the advice derived from it (8*Fs/period) then told
# the user to raise the sample rate, which is the one change that saturates
# the capture pipeline. The LAW, though, is unchanged and still load-bearing:
# below four periods there is no population to measure and the finding must
# be retractable. So the four-period floor is re-stated against the new
# body, and the robust statistic that replaced the minimum gets a law of its
# own -- otherwise a silent return to the minimum would pass this mirror.
law("if (periodCount < 4) return 0.0;" in estimate,
    "the estimator needs four complete periods and returns 0 below that")
law("int rank = periodTotal / 20;" in estimate
    and "if (seen > rank) return period;" in estimate,
    "and above that floor it answers with the 5th percentile of the period "
    "population, so a handful of wire spikes cannot set the verdict for a "
    "whole capture")
law("shortestPeriod" not in estimate,
    "the global-minimum form is gone, not merely bypassed -- it is the form "
    "that produced rate-independent advice on real hardware")
law("int[] periodHistogram = new int[PeriodHistogramMax];" in estimate
    and "private const int PeriodHistogramMax" in spi,
    "and the percentile is taken over a BOUNDED histogram, so a deep capture "
    "cannot turn the robust statistic into unbounded allocation")
law("lastRise = -1;" in estimate,
    "and it restarts at every seam and CS deassertion, which is what makes a sparse window fail")
law('public const string ObservedClockPeriodEvidence = "spi.observed-clock-period";' in spi,
    "the measurement has a stable name both sides of the merge agree on")
law("result.AddRetractableWarning(EvidenceForGate(sclk.Value)," in spi,
    "SPI files its no-estimate complaint as retractable")
law(spi.count("result.NoteEvidence(EvidenceForGate(sclk.Value));") == 2,
    "and BOTH success branches (sparse and healthy) record the evidence -- "
    "a measurement that merely warns is still a measurement")
# MIN-1 (V2 LA audit, 2026-12): the key is namespaced per SCK gate, because a
# single capture-wide key let one gate's measurement withdraw ANOTHER gate's
# complaint. The merge itself is key-generic (it withdraws by EvidenceKey), so
# per-gate keys withdraw within a gate and never across one.
law('internal static string EvidenceForGate(int sckLane)' in spi
    and 'return ObservedClockPeriodEvidence + ":sck" + sckLane.ToString(CultureInfo.InvariantCulture);' in spi,
    "and the key is namespaced per SCK gate, so one gate's measurement "
    "cannot withdraw another gate's complaint (MIN-1)")
# The merge withdraws by EvidenceKey, so namespaced keys flow through it
# unchanged; pin that mechanically rather than asserting a tautology the
# corpus guard (mirror_integrity.py, or-True) would flag.
law("if (evidenceSeen.ContainsKey(key))" in merge and "merged.Warnings.RemoveAt(retractSlot[key])" in merge,
    "the merge withdraws by EvidenceKey, not by the base const, so the "
    "namespaced keys flow through it unchanged")
law("result.Warnings.Add(\"SPI has no reliable observed clock-period estimate" not in spi,
    "the old unretractable form is gone, not merely bypassed")

# --- the merge ---
law("part.MeasurementEvidence" in merge and "evidenceSeen[" in merge,
    "the merge gathers evidence from every window")
law("part.RetractableWarnings" in merge,
    "and reads the complaints structurally")
law("if (perWindowRetractable.ContainsKey(part.Warnings[i])) continue;" in merge,
    "a complaint's rendered text cannot leak into the plain warning list")
law("if (retractText.ContainsKey(rw.EvidenceKey)) continue;" in merge,
    "fifteen idle windows file one complaint between them, not fifteen")
law("retractSlot[rw.EvidenceKey] = merged.Warnings.Count;" in merge,
    "a complaint reserves its position so withdrawing it cannot reorder the rest")
law("if (evidenceSeen.ContainsKey(key))" in merge and "merged.Warnings.RemoveAt(retractSlot[key]);" in merge,
    "evidence from ANY window withdraws the complaint from EVERY window")
law("for (int i = retractOrder.Count - 1; i >= 0; i--)" in merge,
    "removals walk backwards so one slot's removal cannot invalidate another's")
law(merge.find("merged.Warnings[countedSlot[countedOrder[i]]]")
    < merge.find("merged.Warnings.RemoveAt(retractSlot[key])"),
    "and they run AFTER the counted write-backs, whose slots they would otherwise shift")
law("merged.RetractableWarnings.Add(new RetractableWarning(key, retractText[key]));" in merge,
    "a complaint that survives stays retractable for any further merge")

# --- asserted in the battery ---
law('"R626: a retractable finding still renders immediately' in st,
    "the unmerged rendering is pinned")
law('"R626: and it NAMES the measurement it failed to make' in st,
    "the key is asserted, not assumed")
law('"R626: the busy window\'s evidence answers the idle window\'s complaint' in st,
    "the two halves are shown to meet")
law('"R626: evidence is recorded once however often it is noted' in st,
    "idempotence of evidence is asserted")
law('"R626: noting evidence is silent' in st,
    "recording a success must not itself print anything")
law('"R626: a retractable warning with no measurement name is refused' in st,
    "the refusal is exercised")
law('"R626: SPI either measures the clock period or files a retractable complaint -- never both, never neither' in st,
    "the decoder is driven end to end and the two outcomes are proven exclusive")

bad = [n for ok, n in laws if not ok]
for n in bad:
    print("  [FAIL] " + n)
print("mirror_r626_retractable_findings: %d/%d laws hold" % (len(laws) - len(bad), len(laws)))
sys.exit(1 if bad else 0)
