# -*- coding: utf-8 -*-
"""R627 mirror -- a measurement takes its extreme, never its sum.

R625 taught the merge to ADD counts across decode windows. Applying that
to the sparse-sampling warning would be a new lie: "the shortest observed
SCLK period has about N samples per full clock" is a MEASUREMENT, and
four windows observing 6, 4, 11 and 5 describe a capture whose shortest
is 4 -- summing gives 26, a bus six and a half times faster than reality.
The derived rate target moves the other way and takes the maximum; the
two stay consistent because every window shares one SampleRateHz, so
max(8*Fs/p) is exactly 8*Fs/min(p).

The last law here is the general one: no plain Warnings.Add anywhere may
embed a runtime value unless it is recorded as window-invariant.
"""
import io, os, re, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
IDEC = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "IDecoder.cs")
SPI = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
LA = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
ST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
GUARD = os.path.join(ROOT, "tools", "cs_window_safe_warnings.py")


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

laws = []
def law(ok, name):
    laws.append((bool(ok), name))


# --- the type, and what it refuses to be ---
law("public sealed class MeasuredWarning" in idec,
    "a measurement-bearing warning is its own type")
law("public enum MeasurementMerge" in idec,
    "how a measurement combines is named, not implied")
law("Min = 0" in idec and "Max = 1" in idec,
    "the only combining rules are the extremes")
law(not re.search(r"\bSum\b\s*=\s*\d", idec.split("public enum MeasurementMerge")[1][:400])
    if "public enum MeasurementMerge" in idec else False,
    "there is deliberately NO Sum: a quantity that adds is a count and belongs in CountedWarning")
law("public readonly MeasurementMerge[] Rules" in idec
    and "public readonly string[] Formats" in idec,
    "each value carries its own rule and its own format")
law("rules.Length != values.Length || formats.Length != values.Length" in idec,
    "a value without its own rule or format is refused")
law("segments.Length != values.Length + 1" in idec,
    "the text/value shape is checked like CountedWarning's")
law("Math.Max(Values[i], other.Values[i])" in idec
    and "Math.Min(Values[i], other.Values[i])" in idec,
    "combining takes the extreme per value")
law("sb.Append('" + chr(92) + "u0002');" in idec,
    "the rules are folded into Identity with a control char of their own")
law("public readonly List<MeasuredWarning> MeasuredWarnings" in idec
    and "MeasuredWarnings.Add(warning);" in idec
    and "Warnings.Add(warning.Render());" in idec,
    "a measured warning lands in both lists, so an unmerged decode is unchanged")

# --- the site his bench run will hit ---
law("result.AddMeasuredWarning(" in spi,
    "SPI's sparse-sampling warning uses the measured channel")
law("MeasurementMerge.Min, MeasurementMerge.Max" in spi,
    "the period takes the minimum and the derived rate target the maximum")
law('"SPI sampling is sparse' in spi and "string head =" in spi,
    "the invariant opening text is lifted out so only the measurements vary")
law("capture.SampleRateHz.ToString(" in spi
    and 'new double[] { samplesPerClock, rateTarget }' in spi,
    "the capture's own sample rate stays INSIDE the invariant text -- it is "
    "the same in every window and must not be extremised")
law('result.Warnings.Add("SPI sampling is sparse' not in spi,
    "the old unmergeable form is gone, not merely bypassed")

# --- the merge ---
law("part.MeasuredWarnings" in merge and ".Combine(mw)" in merge,
    "the window merge combines measurements")
law("measuredSlot[mw.Identity] = merged.Warnings.Count;" in merge,
    "a measured warning reserves its slot like the others")
law("merged.Warnings[measuredSlot[measuredOrder[i]]] = extreme.Render();" in merge,
    "and the extreme is written back in place, preserving order")
law("if (perWindowMeasured.ContainsKey(part.Warnings[i])) continue;" in merge,
    "its per-window renderings cannot leak into the plain list")
law("merged.MeasuredWarnings.Add(extreme);" in merge,
    "the merged result stays mergeable")
law(merge.find("measuredSlot[measuredOrder[i]]") < merge.find("merged.Warnings.RemoveAt("),
    "measured write-backs run BEFORE the retraction removals, whose "
    "RemoveAt would otherwise shift a slot index")

# --- the guard that stops this class of defect returning ---
law(os.path.exists(GUARD),
    "a static guard exists for the whole class, not just this instance")
if os.path.exists(GUARD):
    guard = io.open(GUARD, encoding="utf-8").read()
    law("ALLOWED" in guard and "window-invariant" in guard,
        "a plain Warnings.Add with a runtime value must be justified, not merely tolerated")
    run = subprocess.run([sys.executable, GUARD], capture_output=True, text=True)
    law(run.returncode == 0,
        "and the tree passes it today: " + (run.stdout.strip().splitlines() or [""])[-1])
else:
    law(False, "guard reason recorded")
    law(False, "guard passes")

# --- asserted in the battery ---
law('"R627: four windows seeing 6, 4, 11 and 5 report the capture\'s worst, 4' in st,
    "the worked case is a self-test")
law('"R627: and min of the period agrees with max of the rate' in st,
    "the two rules are shown to stay consistent")
law('"R627: the merge rules are part of a measured warning\'s identity' in st,
    "the same sentence merged two ways is two claims")
law('"R627: a measured value with no merge rule of its own is refused' in st,
    "the shape check is exercised")
law('"R627: a measured warning renders immediately' in st,
    "the unmerged rendering is pinned")

bad = [n for ok, n in laws if not ok]
for n in bad:
    print("  [FAIL] " + n)
print("mirror_r627_measured_warnings: %d/%d laws hold" % (len(laws) - len(bad), len(laws)))
sys.exit(1 if bad else 0)
