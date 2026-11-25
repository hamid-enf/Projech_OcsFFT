# -*- coding: utf-8 -*-
"""R625 mirror -- a warning that reports a COUNT must survive window merging.

His 2 MS/s bench run showed the same D1 sentence several times with counts
2, 3 and 4: one per planner window, folded by nothing, because a number
inside the text defeats the Contains() de-duplication the merge relied on.
He could not read a total from it. These laws pin the structural channel
that fixes it and the merge that uses it.
"""
import re
import io, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
IDEC = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "IDecoder.cs")
SPI = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
MAN = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "ManchesterDecoder.cs")
JTAG = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "JtagDecoder.cs")
LA = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
ST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")


def read(p):
    return io.open(p, encoding="utf-8-sig", newline="").read()


def body(text, header):
    """Return the brace-balanced body that follows `header` (never a regex:
    warning prose is full of braces-free text but method bodies nest)."""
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


idec, spi, man, jtag, la, st = (read(p) for p in (IDEC, SPI, MAN, JTAG, LA, ST))
merge = body(la, "private DecoderResult DecodePlanned(")

laws = []
def law(ok, name):
    laws.append((bool(ok), name))


# --- the structural channel exists and is shaped so it cannot lie ---
law("public sealed class CountedWarning" in idec,
    "a warning's invariant text and its counts are separable types, not prose")
law("public readonly string[] Segments" in idec and "public readonly long[] Counts" in idec,
    "segments and counts are stored apart")
law("segments.Length != counts.Length + 1" in idec,
    "the shape is checked: one more text segment than counts")
law("throw new ArgumentException" in idec,
    "a malformed counted warning is refused rather than rendered wrong")
law("public string Identity" in idec and 'string.Join("' + chr(92) + 'u0001"' in idec,
    "identity is the invariant text joined by a control char that cannot occur in prose")
law("public CountedWarning Plus(" in idec and "sum[i] = Counts[i] + other.Counts[i]" in idec,
    "merging ADDS counts elementwise")
law("other.Counts.Length != Counts.Length" in idec,
    "warnings of different arity are never summed together")
law("public readonly List<CountedWarning> CountedWarnings" in idec,
    "DecoderResult carries the structured twin of its counted warnings")
law("CountedWarnings.Add(warning);" in idec and "Warnings.Add(warning.Render());" in idec,
    "a counted warning lands in BOTH lists, so every existing reader still sees text")
law("public void AddCountedWarning(string prefix, long count, string suffix)" in idec,
    "the one-count convenience overload exists")

# --- the decoders he is actually running use it ---
law(spi.count("AddCountedWarning(") >= 5,
    "SPI routes its counted warnings through the structured channel")
law('" sampling edge(s) share a sample interval with a data transition; "' in spi
    and "samplingTransitions," in spi,
    "the D1 sampling/transition warning he saw repeated is counted")
law('" bit-cell guide(s) omitted because a start or end boundary was not observed; "' in spi
    and "omittedBitAnnotations," in spi,
    "the omitted-bit-cell-guide warning he saw is counted")
law("new long[] { gapResumesWithoutCs, unframedWordsSuppressed }" in spi,
    "the gap warning carries BOTH of its counts, summed independently")
law("AddCountedWarning(" in man,
    "Manchester's seam count is counted too")

# --- and constants are NOT counted: summing a cap would be a lie ---
# R655 (R-06) SUPERSESSION of the PROXY, not of the law. This read
# "JtagDecoder.cs contains no AddCountedWarning at all", which was a
# faithful proxy while JTAG had nothing worth counting. R655 gave it
# something: the number of bit cells the guide REFUSED, which genuinely
# adds across decode windows -- three refused in one window and five in
# the next is eight -- and R627's guard requires exactly that channel
# for it. The law being protected is narrower and is now stated
# directly: the CAP must never be passed as a count.
_jtag_counted = re.findall(r"AddCountedWarning\((?:[^()]|\([^()]*\))*\)", jtag)
law("MaxShiftBits.ToString(CultureInfo.InvariantCulture)" in jtag
    and all("MaxShiftBits" not in call for call in _jtag_counted),
    "a THRESHOLD constant (JTAG MaxShiftBits) is never turned into a summable count")
law("AddCountedWarning(\"JTAG bit guides omitted for \", omittedGuides," in jtag,
    "...while a real count in the same file DOES ride the counted channel "
    "(R655/R-06: cells the guide refused, which add across windows)")
law("MaxBitCellAnnotationsPerLane.ToString(CultureInfo.InvariantCulture)" in spi
    and "MaxBitCellAnnotationsPerLane," not in spi,
    "SPI's per-lane guide CAP stays inside the invariant text, never a count")

# --- the merge ---
law("part.CountedWarnings" in merge,
    "the window merge reads the structured channel")
law("countedTotals" in merge and ".Plus(cw)" in merge,
    "windows reporting one condition have their counts added")
law("perWindowCounted" in merge,
    "a window's own rendered count-text is tracked so it cannot leak into the plain list")
law("if (perWindowCounted.ContainsKey(part.Warnings[i])) continue;" in merge,
    "and it is actually skipped when the plain warnings are merged")
law("countedSlot[cw.Identity] = merged.Warnings.Count;" in merge,
    "a counted warning RESERVES its position the first time it is seen")
law("merged.Warnings[countedSlot[countedOrder[i]]] = total.Render();" in merge,
    "the total is written back into that reserved slot -- order is preserved, only numbers change")
law("merged.CountedWarnings.Add(total);" in merge,
    "the merged result carries its own structured totals for any further merge")
law("StringComparer.Ordinal" in merge,
    "warning identity is compared ordinally, never by culture")

# --- the behaviour is asserted in the battery, both directions ---
law('"R625: 2 + 3 + 4 merged windows report 9' in st,
    "his exact 2/3/4 case is a self-test and the answer is 9")
law('"R625: a counted warning still renders into Warnings exactly as before' in st,
    "the unmerged rendering is pinned byte-for-byte")
law('"R625: and their rendered texts differ' in st,
    "the self-test states WHY equality could not merge them")
law('"R625: a different lane keeps its own identity' in st,
    "a different lane is a different total, not a fold")
law('"R625: a two-count warning sums each count on its own' in st,
    "the two-count case is covered")
law('"R625: a malformed counted warning is refused' in st,
    "the shape check is exercised")

bad = [n for ok, n in laws if not ok]
for n in bad:
    print("  [FAIL] " + n)
print("mirror_r625_counted_warnings: %d/%d laws hold" % (len(laws) - len(bad), len(laws)))
sys.exit(1 if bad else 0)
