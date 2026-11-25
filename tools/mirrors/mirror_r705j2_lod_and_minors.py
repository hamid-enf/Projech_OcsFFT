# -*- coding: utf-8 -*-
"""R705j2 mirror -- LA rendering m1, m2, m3: the three minors.

m1 (Native preview refuses above 8 192 visible samples): "Keep the
explicit refusal or add a separate envelope projection for preview. DO
NOT SILENTLY CROP the current view." The refusal is already explicit and
its message already says none are cropped. Kept, and pinned.

m2 (LOD drops sub-block timing): "Label the LOD state or provide a
'zoom for edges' affordance; NEVER PRESENT BLOCK EXTREMA AS EXACT
TRANSITIONS." The second half was already law: the cursor, readouts and
measurements never read block extrema -- only the LINE is approximate.
That is what reduced m2 to a labelling job.

R715 CORRECTED THE REASON GIVEN HERE. This mirror used to say the law
held because `_laneEdges` is rebuilt from the real words every pass.
The law was true and that evidence was not: nothing ever read that
list, and above FastPoolThreshold an overflowing lane's copy stayed
empty. What actually holds it up is `_retainedWords` -- the hover walk
and the cycle averager index the retained SAMPLES and re-walk them per
query, which is why pooling the drawn line cannot reach them. The
field is deleted; the guarantee is not. What was missing is that nobody could ASK whether
the last emission pooled, so this round added that surface AND a reader
for it in the marker readout, which is precisely where a user would
otherwise mistake an envelope for a transition.

m3 (constant palette, no colour control): "ONLY IF product requirements
call for it, add a persisted palette chooser; this is not a cause of
sample loss." A conditional ask with the condition unmet, and the
finding says so itself. Recorded as a product decision, not patched.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705j2_lod_and_minors.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CHART = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting",
                     "Views", "DigitalLaneChart.xaml.cs")
WIN = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "LogicAnalyzerWindow.xaml.cs")
PREVIEW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                       "LogicAnalyzerWindow.NativePreview.cs")
SLICE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                     "NativeLogicSlice.cs")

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


def strip_cs_comments(text):
    text = re.sub(r"//[^\n]*", "", text)
    return re.sub(r"/\*.*?\*/", "", text, flags=re.S)


print("=" * 70)
print("R705j2 -- m1 kept, m2 labelled, m3 declined with its own condition")
print("=" * 70)

chart = read(CHART)
win = read(WIN)
preview = read(PREVIEW)
sl = read(SLICE)

chart_code = strip_cs_comments(chart)
win_code = strip_cs_comments(win)

# ---------------------------------------------------------------- A
print("\n--- A. m1: the refusal is explicit and says it crops nothing ---")

check("Zoom until at most 8192 capture samples are visible" in sl,
      "the 8 192 admission refuses by message, not by silence")
check("none are cropped" in sl,
      "...and the message says NONE ARE CROPPED, which is the exact "
      "thing m1 asks the code not to do silently")
check("throw new ArgumentException" in sl,
      "it refuses by throwing, so a caller cannot ignore it by accident")
check("catch (Exception ex) when (ex is ArgumentException" in preview,
      "the caller catches that refusal deliberately")
check("The existing chart and capture are unchanged." in preview,
      "...and tells the user nothing was altered, so a refusal is not "
      "mistaken for a failed render")

# the refusal must NOT have been replaced by a crop
check("Crop" not in preview and "Truncate" not in preview,
      "no crop was introduced -- m1's one prohibition")

# ---------------------------------------------------------------- B
print("\n--- B. m2: block extrema are never presented as transitions ---")

# Superseded assertions, kept for the record (see the header):
#   check("_laneEdges[lane].Clear();" in chart_code,
#         "the edge list is rebuilt every pass")
#   check("EXACT, pooled or not" in chart,
#         "...and the code says it is exact whether the drawing pooled")
check("_laneEdges" not in chart_code,
      "R715: the write-only edge list this round once cited is gone from "
      "the code -- it never backed the guarantee it was credited with")
check("index the RETAINED" in chart,
      "...and the comment now credits _retainedWords, which the readouts "
      "really do index per query -- so m2 stays a labelling job, for a "
      "reason that is actually true")
check("USED TO CITE" in chart,
      "...with the withdrawn reason left visible, so the next reader is "
      "not left to rediscover why it went")

check("LogicAnalyzer.SnapToEdge(edges," in win_code,
      "the marker readout snaps to that exact edge list")
check("EdgeList edges = LaneEdges(lane);" in win_code,
      "...fetched per lane, not from the drawn series")

# ---------------------------------------------------------------- C
print("\n--- C. m2: the LOD state can now be ASKED and IS read ---")

check("public bool LastEmitWasPooled { get; private set; }" in chart,
      "DigitalLaneChart exposes whether the last emit pooled")
check("public int LastEmitPooledLanes { get; private set; }" in chart,
      "...and how many lanes did")

# the counter must be reset before the pass and published after it
reset_at = chart_code.find("int pooledLanesThisEmit = 0;")
bump_at = chart_code.find("pooledLanesThisEmit++;")
pub_at = chart_code.find("LastEmitPooledLanes = pooledLanesThisEmit;")
check(reset_at > 0 and bump_at > reset_at and pub_at > bump_at,
      "zeroed, incremented, then published -- in that order, so the "
      "flag always describes the emission a reader just saw",
      "reset=%d bump=%d publish=%d" % (reset_at, bump_at, pub_at))

check("LastEmitWasPooled = pooledLanesThisEmit > 0;" in chart_code,
      "the boolean is derived from the count, so the two cannot disagree")

# A WRITER WITHOUT A READER IS DEAD SURFACE -- this project's own lesson.
check("LaneChart.LastEmitWasPooled" in win_code,
      "and the window READS it: a property with a writer and no reader "
      "is dead surface, which this project has shipped before")
check("TRACE IS AN ENVELOPE" in win,
      "...to label the trace in the marker readout")
check("not one" in win and "both levels occurred there" in win,
      "...saying what a mixed block MEANS, rather than only that LOD is on")
check("Zoom in to separate them." in win,
      "...and giving the affordance m2 asks for")
check("these readings snap to EXACT edges" in win,
      "...while stating that the numbers themselves are exact, so the "
      "label does not make the user distrust a correct measurement")

# the label must be conditional, not permanent
pooled_at = win.find("TRACE IS AN ENVELOPE")
window = win[max(0, pooled_at - 420):pooled_at]
check("LastEmitWasPooled" in window and "?" in window,
      "the note is a ternary on the pooled flag, so an exact trace says "
      "nothing extra")

# ---------------------------------------------------------------- D
print("\n--- D. m3: a conditional ask whose condition is unmet ---")

check("OverviewLaneColors" in chart_code,
      "the fixed palette m3 names is still the palette")
check("ColorPicker" not in chart_code and "PaletteChooser" not in chart_code,
      "no palette chooser was added")
report = read(os.path.join(ROOT, "ReportLaFFT_v1.txt"))
m3_at = report.find("### m3 — Constant palette")
m3_text = report[m3_at:m3_at + 900] if m3_at > 0 else ""
check("Only if product requirements call for it" in m3_text,
      "m3's own ask is CONDITIONAL -- 'Only if product requirements "
      "call for it' -- and the condition is unmet")
check("this is not a cause of sample loss" in m3_text,
      "...and m3 itself rules out the harm that would override that, so "
      "declining is following the finding, not ignoring it")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: the label tracks the pooled count ---")


def marker_suffix(pooled_lanes):
    """Transliteration of the shipped ternary."""
    if pooled_lanes <= 0:
        return ""
    plural = "" if pooled_lanes == 1 else "s"
    return "TRACE IS AN ENVELOPE (%d lane%s pooled)" % (pooled_lanes, plural)


check(marker_suffix(0) == "",
      "0 pooled lanes -> no note at all")
check("1 lane pooled" in marker_suffix(1),
      "1 pooled lane -> singular")
check("7 lanes pooled" in marker_suffix(7),
      "7 pooled lanes -> plural")
check(marker_suffix(0) == "" and marker_suffix(1) != "",
      "the boundary between silence and the note is exactly one pooled "
      "lane, which is also when the drawn line first stops being exact")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
