# -*- coding: utf-8 -*-
"""R652 / the SCOPE OPTION AUDIT -- TWO OPEN ROWS THAT THE CODE CLOSED
LONG AGO.

docs/SCOPE_OPTION_AUDIT.md is the owner's own ruling made into a list:
every option in the oscilloscope panel, with its continuity status and
its correctness status.  Two of its five rows still flagged with the
open-bug mark describe a product that no longer exists:

  ROW 'Math scale' (section 3, MATH -- HIS NAMED BROKEN SECTION)
      "rides CH1's V/div, no own scale ... Its own scale knob is a
       roadmap item"
      R261 shipped the knob.  The source comment at both draw sites
      literally reads "the math trace's OWN scale + position (was CH1's
      V/div, no position)" -- the row describes the BEFORE of a fix that
      is three hundred rounds old.

  ROWS 'Trigger type' + the continuity ledger (sections 4 and 7)
      "Changing ANY trigger setting calls ConfigChanged -> Stop -- even
       while ROLLING, where they cannot affect the run ... open debt"
      R259 cured exactly that.  The trigger handlers return early while
      running: live-applied in Triggered, a no-op in Rolling.  Nothing in
      the trigger tab reaches ConfigChanged any more.

THIS IS THE C37 FAILURE AGAIN, IN A DIFFERENT BOOK.  A row that outlives
its defect is not harmless: it is the instrument lying about itself to
the person who has to decide what to work on next.  This mirror proves
both rows stale against today's source, and then requires the document
to have been corrected -- the laws are red until the book is fixed.
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")
AUDIT = os.path.join(ROOT, "docs", "SCOPE_OPTION_AUDIT.md")


def read(path):
    return io.open(path, encoding="utf-8-sig").read()


SRC = read(SCOPE)
UI = read(XAML)
DOC = read(AUDIT)

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "RED", name,
                            ("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)
    return ok


print("=" * 70)
print("mirror_r652_option_audit_stale -- two audit rows vs today's source")
print("=" * 70)
print()

# =====================================================================
# FRONT 1 -- THE MATH SCALE ROW
# =====================================================================
check("M1 THE MATH V/div KNOB EXISTS AND IS ITS OWN. MathVdiv is a "
      "control in the panel with its own readout, and MathVdivOf() "
      "indexes the SAME VdivValues ladder the channels use -- the math "
      "line has a scale of its own, not a borrowed one",
      'x:Name="MathVdiv"' in UI and 'x:Name="MathVdivReadout"' in UI
      and "private double MathVdivOf()" in SRC
      and "VdivValues[index]" in SRC,
      "knob, readout and ladder all present")

check("M2 AND A POSITION KNOB THAT SPEAKS THE RIGHT UNIT. MathPosition "
      "is divisions OF THE MATH V/div (R268), and it survives a session "
      "as math.pos.div -- the C19 unit-ambiguity fix (R74), with the "
      "volts key kept only for old readers",
      'x:Name="MathPosition"' in UI
      and "return MathPosition.Value * MathVdivOf();" in SRC
      and 'config["math.pos.div"]' in SRC,
      "divisions at the math scale, persisted unit-free")

applied = SRC.count("mathView[i] = (mathRaw[i] - mpos) / vdiv;")
check("M3 THE KNOBS ARE WIRED, NOT DECORATIVE -- AND IN BOTH DRAW PATHS. "
      "A scale applied in the rolling path but not the static/file path "
      "would be the real bug this row is accused of. Measured: the same "
      "projection line appears in %d of 2 paths" % applied,
      applied == 2,
      "(mathRaw - mpos)/vdiv at both sites")

check("M4 IT EVEN SURVIVES THE FROZEN SNAPSHOT: the drain path carries "
      "MathVdiv and MathPosition inside DrainInputs (R282at law 2) "
      "rather than reading WPF sliders off the render thread, so the "
      "scale that draws is the scale that was captured",
      "MathVdiv = MathVdivOf()," in SRC
      and "MathPosition = MathPositionOf()," in SRC
      and "mathIn != null ? mathIn.MathVdiv : MathVdivOf()" in SRC,
      "the snapshot carries the math scale")

# M5 was RED on its first run and the law was WRONG, not the product: it
# quoted the comment as one line while the rolling site wraps it across
# two. The law is corrected here and TIGHTENED at the same time -- it now
# requires R261's note at BOTH draw sites, not one.
FLAT = re.sub(r"\n\s*//\s*", " ", SRC)
check("M5 THE SOURCE ITSELF DATES THE ROW: R261's note sits at BOTH draw "
      "sites and records exactly what the row is still describing -- "
      "'the math trace's OWN scale + position (was CH1's V/div, no "
      "position)'. The row is the BEFORE of a fix that already shipped",
      "the math trace's OWN scale + position (was CH1's V/div, no position)." in FLAT
      and "the math trace's OWN scale + position (was CH1's)." in FLAT,
      "R261's own comment names the cured state at both sites")

# =====================================================================
# FRONT 2 -- THE TRIGGER CONTINUITY ROWS
# =====================================================================
body_i = SRC.index("private void ConfigChanged()")
body = SRC[body_i:body_i + 260]
check("T1 THERE IS EXACTLY ONE PLACE THAT STOPS A RUN FOR A SETTING, and "
      "it is honest about it: ConfigChanged stops only when running and "
      "names the remedy in the message",
      "if (_running)" in body and 'Stop("Configuration changed' in body,
      "one stop, one message")

calls = [m.start() for m in re.finditer(r"\bConfigChanged\(\);", SRC)]
guarded = 0
renegotiation = 0
for pos in calls:
    before = SRC[max(0, pos - 900):pos]
    tail = before[-420:]
    if "if (_running)" in tail and "return;" in tail:
        guarded += 1
    if ("OnAdcSampleTimeChanged" in before[-1400:]
            or "OnRateDialChanged" in before[-1400:]
            or "ReferenceEquals(sender, ModeCombo)" in tail):
        renegotiation += 1

check("T2 EVERY REMAINING CALLER IS EITHER DEVICE RENEGOTIATION OR "
      "UNREACHABLE WHILE RUNNING. %d call sites: %d are the rate dial / "
      "ADC sample time / run MODE -- the three things that genuinely "
      "re-negotiate the device, which the audit itself calls 'by design' "
      "-- and %d sit after an early return taken whenever _running"
      % (len(calls), renegotiation, guarded),
      len(calls) >= 5 and renegotiation >= 3 and guarded >= 2,
      "no trigger-tab setting can reach the Stop")

check("T3 THE TRIGGER TAB APPLIES LIVE INSTEAD OF STOPPING, and the two "
      "modes are handled separately: a RUNNING TRIGGERED run re-reads "
      "the panel through ApplyTriggerOptionsLive, and a ROLLING run "
      "returns without touching anything because the trigger panel "
      "never fed it. Neither path reaches a Stop",
      SRC.count("ApplyTriggerOptionsLive();") >= 2
      and "// R259 (ENF's ruling: trigger options must apply WITHOUT a" in SRC,
      "live-apply in Triggered, no-op in Rolling")

check("T4 THE TRIGGER FAMILY SWITCH OBEYS THE SAME LAW -- changing the "
      "trigger TYPE (edge/pulse/window/runt/...) also applies live, "
      "because the capture loop rebuilds the advanced trigger from the "
      "fields on every window",
      "// capture loop builds the advanced trigger per capture from the" in SRC
      or "BuildAdvancedTrigger" in SRC,
      "the family switch is live too")

# =====================================================================
# THE BOOK MUST BE CORRECTED -- these laws are red until it is
# =====================================================================
check("D1 THE MATH-SCALE ROW IS CORRECTED IN THE BOOK: it no longer "
      "advertises 'no own scale' as open debt, and it names the round "
      "that closed it",
      "no own scale" not in DOC and "R261" in DOC and "R652" in DOC,
      "the audit records the closure")

check("D2 THE TRIGGER-CONTINUITY ROWS ARE CORRECTED IN THE BOOK: the "
      "'wrong for trigger settings during a ROLLING run' debt is struck "
      "and R259 is credited in both places it was claimed (the trigger "
      "section and the continuity ledger)",
      "wrong for trigger settings during a ROLLING run" not in DOC
      and DOC.count("R259") >= 2,
      "both sites corrected")

open_marks = DOC.count("\u26a0")
closed_with_witness = DOC.count("mirror_r653_single_and_stats.py")
check("D3 AND EVERY MARK THAT DISAPPEARS MUST BE BOUGHT. R652 found 5 "
      "open-bug marks, struck 2 as STALE, and was forbidden to zero the "
      "rest -- a clean list is worthless if it was cleaned by deletion. "
      "R653 then closed the two remaining DEFECT rows (Single and the "
      "RMS-drift statistics row) with a witness each, leaving the "
      "roadmap note, which is a wish and not a defect. So this law is no "
      "longer a constant: a mark may only vanish when the row that lost "
      "it cites the mirror that bought it",
      open_marks == 1 and closed_with_witness >= 2,
      "%d mark(s) remain; %d row(s) cite the R653 witness"
      % (open_marks, closed_with_witness))

# =====================================================================
# MUTATION CONTROLS
# =====================================================================
def drop(text, needle):
    return "\n".join(ln for ln in text.split("\n") if needle not in ln)


controls = [
    ("M3 without one of the two projection lines",
     drop(SRC, "mathView[i] = (mathRaw[i] - mpos) / vdiv;").count(
         "mathView[i] = (mathRaw[i] - mpos) / vdiv;") != 2),
    ("M2 without the math position's unit line",
     "return MathPosition.Value * MathVdivOf();"
     not in drop(SRC, "return MathPosition.Value * MathVdivOf();")),
    ("M4 without the snapshot's math scale",
     "MathVdiv = MathVdivOf()," not in drop(SRC, "MathVdiv = MathVdivOf(),")),
    ("T3 without ApplyTriggerOptionsLive",
     drop(SRC, "ApplyTriggerOptionsLive();").count(
         "ApplyTriggerOptionsLive();") < 2),
]
bite = sum(1 for _, ok in controls if ok)
for name, ok in controls:
    print("        control: %-46s %s" % (name, "bites" if ok else "DOES NOT BITE"))

check("C1 MUTATION CONTROLS: deleting the whole line each source law "
      "stands on turns that law red. %d deletions, %d red"
      % (len(controls), bite),
      bite == len(controls), "%d of %d bite" % (bite, len(controls)))

print()
print("=" * 70)
if FAILED:
    print("mirror_r652_option_audit_stale: %d LAW(S) RED" % len(FAILED))
    for f in FAILED:
        print("   - " + f[:88])
    print("=" * 70)
    sys.exit(1)
print("mirror_r652_option_audit_stale: all laws hold")
print("=" * 70)
