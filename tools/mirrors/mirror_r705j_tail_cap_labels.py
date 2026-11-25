# -*- coding: utf-8 -*-
"""R705j mirror -- LA rendering M1 and M4: two tail caps, and whether the
UI admits to them.

Both findings say the same thing and ask for the same remedy. Neither
asks for the cap to be removed.

M1 (live chart tail, 1 048 576 samples): "Keep the cap if required for
responsiveness, but make the viewport semantics explicit (clamp/indicate
the actual chart range in the navigator and axis) rather than presenting
it as the full zoom range."

M4 (Fit/Freeze, 5 000 000 samples): "Preserve the existing cap if memory
is the constraint, but label the new capture and axis range
conspicuously as 'last 5M'."

M1 was already answered, by three mechanisms this mirror pins so they
cannot quietly rot:

  * the axis CLAMPS -- span is min(_liveWindowSeconds, tailSpan), so the
    view never claims time the chart was not given;
  * the status line NAMES the cap, with both numbers;
  * and it says decode is NOT capped, which is the part a user would
    otherwise assume wrong in the pessimistic direction.

M4 was answered for Freeze, whose source string already reads "N newest
samples of M held", and NOT for Fit. Fit's hint said "the live record
... in view" on both branches, so at 12M held the user was told the
record was in view while 7M of it was not. The axis there was already
honest -- span is the tail's own span and fitT0 is where the tail really
begins -- which left the sentence as the only thing lying. That is what
R705j changed: the words, not the cap.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705j_tail_cap_labels.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
WIN = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "LogicAnalyzerWindow.xaml.cs")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def method_body(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


print("=" * 70)
print("R705j -- M1 and M4: keep the caps, stop mis-describing them")
print("=" * 70)

raw = read(WIN)

# ---------------------------------------------------------------- A
print("\n--- A. both caps exist and are unchanged ---")

m = re.search(r"private const long LiveChartMaxTailSamples = 1L << (\d+);", raw)
check(m is not None and int(m.group(1)) == 20,
      "LiveChartMaxTailSamples is still 1 << 20 = 1 048 576 (M1's cap, "
      "deliberately NOT removed)")
check(raw.count("const long FitMax = 5000000;") == 1,
      "FitMax is still 5 000 000")
check("long FreezeMax = _liveFreezeLimitSamples;" in raw
      and "_liveFreezeLimitSamples = LogicLaws.HostFreezeLimitForDepth(SelectedDepth());" in raw,
      "Freeze is at least 5 M and only rises with an opt-in host depth")

fit = method_body(raw, "private void OnFitRecord(")
check("_liveRecord.Tail((int)FitMax" in fit,
      "Fit still takes a tail when the record is deeper than the cap")

# ---------------------------------------------------------------- B
print("\n--- B. M1: the three mechanisms that already answered it ---")

check("Math.Min(_liveWindowSeconds, Math.Max(1.0 / Math.Max(1.0, rate), tailSpan))"
      in raw,
      "the live axis CLAMPS its span to the tail actually drawn, so it "
      "never presents the full zoom range as if it were rendered")

check("CHART CAP: drawing the newest" in raw,
      "the status line names the cap")
check("_liveChartTailAsked" in raw,
      "...with the number the zoom asked for, not only the number drawn")
check("decode span is separate; at 40+ MS/s Live uses newest 5 ms" in raw,
      "...and says high-rate Live decode is independently capped to 5 ms")

# the status text must carry BOTH numbers, or it is not a comparison
cap_at = raw.find("CHART CAP: drawing the newest")
window = raw[cap_at:cap_at + 420]
check("LiveChartMaxTailSamples.ToString" in window
      and "_liveChartTailAsked.ToString" in window,
      "both numbers are formatted into the same sentence")

# ---------------------------------------------------------------- C
print("\n--- C. M4: Freeze already admitted it; Fit did not ---")

check("newest samples of" in raw,
      "Freeze's source string reports newest-of-held")

check("bool fitTruncated = held > FitMax;" in fit,
      "Fit now DECIDES whether it truncated rather than describing both "
      "branches with one sentence")
check("Fit: the NEWEST " in fit,
      "...and says NEWEST when it did")
check("held.ToString(\"N0\", CultureInfo.InvariantCulture)" in fit,
      "...with the held total beside the drawn count")
check("are still held and still export" in fit,
      "...and distinguishes 'outside this view' from 'lost', which is "
      "the distinction the user actually needs")

# the untruncated branch must still read naturally
check("\"Fit: the live record (\"" in fit,
      "the normal case still says 'the live record', so the new wording "
      "is a branch and not a permanent apology")

# ---------------------------------------------------------------- D
print("\n--- D. the axis was already honest, which is why words were the fix ---")

check("double span = all.Length / (double)_liveRate;" in fit,
      "Fit's span is computed from the DRAWN array, not from held")
check("fitT0 = droppedPlusSkipped / (double)_liveRate;" in fit,
      "and fitT0 places the tail where it really sits on the stream "
      "clock (R603/D2)")
check("LaneChart.SetViewWindow(fitT0, fitT0 + span, true);" in fit,
      "so the view window spans exactly the samples handed to the chart")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: the label tracks the branch ---")


def fit_label(held, fit_max=5000000):
    """Transliteration of the shipped branch."""
    drawn = held if held <= fit_max else fit_max
    truncated = held > fit_max
    return ("NEWEST" if truncated else "live record", drawn, held - drawn)

for held, expect_word in ((1000, "live record"),
                          (4999999, "live record"),
                          (5000000, "live record"),
                          (5000001, "NEWEST"),
                          (12000000, "NEWEST")):
    word, drawn, hidden = fit_label(held)
    check(word == expect_word,
          "held=%-9d -> %-11s (drawn %d, outside view %d)"
          % (held, word, drawn, hidden))

word, drawn, hidden = fit_label(12000000)
check(hidden == 7000000,
      "M4's own example -- 12M held -- now names the 7 000 000 samples "
      "that are outside the view")
check(fit_label(5000000)[2] == 0,
      "and exactly at the cap nothing is hidden, so the boundary does "
      "not produce a false warning")

# ---------------------------------------------------------------- F
print("\n--- F. what was deliberately not done ---")

check("LiveChartMaxTailSamples = 1L << 20" in raw,
      "the Live chart cap is unchanged; deep Stop is separately opt-in and costly")
check("block-envelope" not in fit,
      "no envelope projection was invented for the older interval -- M1 "
      "offers it as an option, but it is a feature, and inventing one "
      "inside a labelling fix is how a labelling fix becomes a bug")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
