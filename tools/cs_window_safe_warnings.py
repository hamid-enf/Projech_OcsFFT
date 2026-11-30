# -*- coding: utf-8 -*-
"""R627 - a warning that embeds a runtime value must survive window merging.

R603's deep decode slices a capture into planner windows, decodes each
one and merges the results. Warnings are folded by exact string
equality, so a sentence carrying a per-window number does not fold: the
owner sees it once per window with a different number in it and cannot
read the whole-capture answer. That is not hypothetical -- it is what
his 2 MS/s bench run showed, twice over (R625, R626).

A runtime value inside a warning must therefore be one of:

  COUNT       -> DecoderResult.AddCountedWarning      (merges by SUM)
  MEASUREMENT -> DecoderResult.AddMeasuredWarning     (merges by MIN/MAX)
  NEGATIVE    -> DecoderResult.AddRetractableWarning  (withdrawn by evidence)

or else be provably window-invariant, which is what ALLOWED records --
each entry carries the reason it is safe, and the reason is the point.
A bare Warnings.Add with a varying value is a defect by construction.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

# file -> {expression: why merging cannot distort it}
ALLOWED = {
    "LogicAnalyzerWindow.xaml.cs": {
        "guardLengthFrames":
            "accumulated BY the merge loop and added to the merged result "
            "once, after every window has been seen -- it is the total",
        "plan.Guard":
            "one plan governs every window, so the guard is the same number "
            "in all of them",
        "LiveDecodeMaxRowsPerInstance":
            "a compile-time cap, identical in every window",
        # R713 (v2 audit B/MIN-4)
        "countedShapeRefusals":
            "counted BY the merge loop and added to the MERGED result once, "
            "after every window has been folded -- exactly the "
            "guardLengthFrames shape above. There is no per-window rendering "
            "of this sentence for a merge to distort, because DecodePlanned "
            "is the outermost merge and its result is never itself a window. "
            "It also cannot ride AddCountedWarning: it reports that the "
            "counted channel REFUSED to add, so routing it through that same "
            "channel would be the one case where it cannot be trusted",
        "mergedRowsCap":
            "computed once after the R603 merge loop in DecodePlanned and "
            "appended to the final merged DecoderResult, never per window",
        "mergedGuidesCap":
            "computed once after the R603 merge loop in DecodePlanned and "
            "appended to the final merged DecoderResult, never per window",
        "omittedRows":
            "total across all merged windows accumulated in DecodePlanned and "
            "added once after the merge loop completes",
        "omittedAnnotations":
            "total across all merged windows accumulated in DecodePlanned and "
            "added once after the merge loop completes",
        "omittedBits":
            "total across all merged windows accumulated in DecodePlanned and "
            "added once after the merge loop completes",
        "omitted":
            "single-pass frozen capture display cap outside DecodePlanned; "
            "there is no multi-window merge on this path",
    },
    "CurrentAnalysis.cs": {
        "pShunt":
            "Shunt power/burden analysis helper (not a DecoderResult; never "
            "passes through R603 decoder window merging)",
        "opt.ShuntRatedWatts":
            "Shunt power/burden analysis helper (not a DecoderResult; never "
            "passes through R603 decoder window merging)",
        "dropPct":
            "Shunt power/burden analysis helper (not a DecoderResult; never "
            "passes through R603 decoder window merging)",
    },
    "ChannelQuantity.cs": {
        "expectedMaxAmps":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
        "maxA":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
        "adcSpanVolts":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
        "power":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
        "ShuntRatedWatts":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
        "burden":
            "Shunt range validation result (not a DecoderResult; never passes "
            "through R603 decoder window merging)",
    },
    "JtagDecoder.cs": {
        "MaxShiftBits":
            "a compile-time threshold; summing or extremising a cap would "
            "print a limit the code does not enforce",
        # R655 (R-06)
        "ObservedClockBitGuide.MaxAnnotations":
            "a compile-time cap on drawn bit cells, identical in every "
            "window; the COUNT of cells actually omitted rides "
            "AddCountedWarning beside it, which is the quantity that adds",
    },
    "UartBytes.cs": {
        "MaxBitAnnotations":
            "a compile-time cap, as above",
    },
    "SpiDecoder.cs": {
        "lane":
            "the lane NAMES the condition rather than measuring it; every "
            "window reports the same lane number, so the rendered sentences "
            "are identical and ordinary de-duplication folds them correctly",
    },
    "RackFile.cs": {
        "lineNo":
            "a rack file is parsed once, never sliced into decode windows; "
            "these warnings are not merged by anything",
        "row.Timer":
            "same -- rack parsing is not windowed",
        "index":
            "same -- rack parsing is not windowed",
        "doc.Rows.Count":
            "same -- rack parsing is not windowed",
        "MaxRows":
            "a compile-time cap",
    },
}


def arguments_of(text, start):
    """Paren-walk one call's argument list, honouring string literals."""
    depth, k, instr, esc = 0, start, False, False
    while k < len(text):
        c = text[k]
        if instr:
            if esc:
                esc = False
            elif c == "\\":
                esc = True
            elif c == '"':
                instr = False
        elif c == '"':
            instr = True
        elif c == "(":
            depth += 1
        elif c == ")":
            depth -= 1
            if depth == 0:
                return text[start:k + 1]
        k += 1
    return text[start:]


def strip_literals(arg):
    return re.sub(r'"(?:[^"\\]|\\.)*"', '""', arg)


def main():
    problems, scanned, allowed_hits = [], 0, 0
    for dirpath, dirnames, filenames in os.walk(SRC):
        dirnames[:] = [d for d in dirnames if d not in ("obj", "bin")]
        for name in sorted(filenames):
            if not name.endswith(".cs"):
                continue
            path = os.path.join(dirpath, name)
            text = io.open(path, encoding="utf-8-sig", newline="").read()
            for m in re.finditer(r"\w+\.Warnings\.Add\(", text):
                scanned += 1
                arg = arguments_of(text, m.end() - 1)
                code = strip_literals(arg)
                values = re.findall(r"([A-Za-z_][\w.]*)\.ToString\(", code)
                if not values:
                    continue
                line = text[:m.start()].count("\n") + 1
                for value in values:
                    reason = ALLOWED.get(name, {}).get(value)
                    if reason:
                        allowed_hits += 1
                        continue
                    problems.append(
                        "%s:%d embeds the runtime value '%s' in a plain "
                        "Warnings.Add. Under R603 window merging each window "
                        "renders its own number and nothing folds. Use "
                        "AddCountedWarning (sums), AddMeasuredWarning "
                        "(min/max) or AddRetractableWarning (withdrawn by "
                        "evidence) -- or add it to ALLOWED in %s with the "
                        "reason it is window-invariant."
                        % (name, line, value, os.path.basename(__file__)))
    for p in problems:
        print("  [FAIL] " + p)
    print("cs_window_safe_warnings: %d Warnings.Add sites scanned, "
          "%d allowed runtime values, %d unsafe"
          % (scanned, allowed_hits, len(problems)))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
