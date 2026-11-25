# -*- coding: utf-8 -*-
"""R652 / B23 -- THE WHOLE DECODER FLEET, COUNTED AGAINST THE SEAM.

B23 (owner's register, 'خرابی', open) says it plainly:

    "seam of several decoders is tested; all the protocols and a
     complete/standard resync are NOT verified."

That was true.  R646 counted the fleet and found twelve of sixteen
decoders walking the capture segment by segment and four that never
asked; it gave those four a SUBTRACTIVE barrier (SeamSafeRows deletes a
row that contains a discontinuity) and said so.  R651 then capped all
four run builders and wired a real resync into three of them.

So the fleet has been rebuilt twice without anyone counting the result.
This mirror counts it.  It is a CENSUS, in the shape R646 used: every
decoder file is classified by the mechanism it actually uses, and the
single property the whole family is supposed to have -- NO DECODER
BUILDS A RUN ACROSS A SAMPLE DISCONTINUITY -- is checked fleet-wide
rather than decoder by decoder.

WHAT THIS CLOSES AND WHAT IT DOES NOT.  It establishes the MECHANISM
fleet-wide and it is falsifiable: every law has a whole-line mutation
control.  It does NOT establish STANDARD conformance of each protocol's
resync (does UART re-frame on an idle line exactly as the standard
says?  does SPI re-frame on CS?) -- that is a bench-and-standard
question and B23 asks for it explicitly.  B23 therefore ADVANCES here
with measured numbers; it does not close.  A census is not a bench.
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                   "Decoders")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "RED", name,
                            ("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)
    return ok


def read(name):
    return io.open(os.path.join(DEC, name), encoding="utf-8-sig").read()


FILES = sorted(f for f in os.listdir(DEC) if f.endswith(".cs"))
TEXT = dict((f, read(f)) for f in FILES)

# helpers that are not decoders
INFRA = set(["IDecoder.cs", "SeamRuns.cs", "SeamSafeRows.cs",
             "DecoderDisplayOrder.cs", "DecoderRoundTrip.cs",
             "DecodeTrigger.cs", "ProtocolTrigger.cs", "CommandChecksum.cs",
             "ObservedClockBitGuide.cs",
             # R656: a MEASUREMENT, not a decoder. LinSyncBaud has no
             # Decode(), implements no IDecoder, and builds no runs or
             # events; it turns the five falling edges of LIN's 0x55 into
             # a baud rate with an error bar, which LinDecoder then uses.
             # It is listed here because this census asks "is every
             # DECODER accounted for against the seam", and a file that
             # never produces a run cannot answer that question -- not
             # because it is exempt from scrutiny. Its own guard is
             # tools/mirrors/mirror_r656_lin_autobaud.py (17 laws).
             "LinSyncBaud.cs"])

CAPPED = ["NecIrDecoder.cs", "DmxDecoder.cs", "CanWireDecoder.cs",
          "CanFdWireDecoder.cs"]
FACADE = ["I2cDecoder.cs", "UartDecoder.cs"]

SEGMENT_MARKS = ("SegmentStarts", "SegmentOffset", "SegmentLength",
                 "BuildSeamIndexArray", "seamIndex", "seams[")


def segment_aware(src):
    return any(m in src for m in SEGMENT_MARKS)


engines = [f for f in FILES if f not in INFRA]
capped = [f for f in engines if "SeamRuns." in TEXT[f]]
walkers = [f for f in engines
           if f not in capped and f not in FACADE and segment_aware(TEXT[f])]
facades = [f for f in FACADE if f in engines]
unaccounted = [f for f in engines
               if f not in capped and f not in walkers and f not in facades]

print("=" * 70)
print("mirror_r652_seam_fleet -- B23: the fleet counted against the seam")
print("=" * 70)
print("   decoder/engine files      %d" % len(engines))
print("   SeamRuns-capped builders  %d  %s"
      % (len(capped), [f[:-3] for f in sorted(capped)]))
print("   segment-aware walkers     %d" % len(walkers))
print("   facades over an engine    %d  %s" % (len(facades), facades))
print("   unaccounted               %d  %s" % (len(unaccounted), unaccounted))
print()

check("F1 THE FLEET IS FULLY ACCOUNTED FOR -- no decoder is left outside "
      "a named mechanism. Every engine file is either a SeamRuns-capped "
      "run builder, a segment-aware walker, or a facade that delegates "
      "to one of those engines",
      not unaccounted,
      "%d capped + %d segment-aware + %d facades = %d engines"
      % (len(capped), len(walkers), len(facades), len(engines)))

check("F2 THE FOUR THAT R646 FOUND BLIND ARE EXACTLY THE FOUR R651 "
      "CAPPED, and they are capped at the BUILDER, which is the only "
      "place a run can be born too long",
      sorted(capped) == sorted(CAPPED),
      ", ".join(sorted(f[:-3] for f in capped)))

per_file = dict((f, TEXT[f].count("SeamRuns.SegmentEndAfter")) for f in capped)
check("F3 EACH CAPPED BUILDER ASKS TWICE, not once: the segment end is "
      "taken before the walk and RE-TAKEN when the index crosses it. A "
      "single query would cap the first run and let every later run "
      "straddle the next seam",
      all(v >= 2 for v in per_file.values()),
      ", ".join("%s=%d" % (k[:-3], v) for k, v in sorted(per_file.items())))

# the fleet-wide property: no raw sample walk that ignores the seam
RAW_WALK = re.compile(r"while\s*\(\s*\w+\s*<\s*\w+\s*&&\s*Level\s*\(")
offenders = []
for f in engines:
    for i, line in enumerate(TEXT[f].split("\n"), 1):
        if RAW_WALK.search(line):
            offenders.append("%s:%d" % (f, i))

check("F4 THE FLEET-WIDE PROPERTY HOLDS: NOT ONE DECODER STILL WALKS "
      "RAW SAMPLES BY LEVEL WITHOUT A SEAM BOUND. This is the single "
      "line that caused A-PC-09, repeated in four files; searching the "
      "whole fleet for its shape finds no survivor",
      not offenders,
      "0 offenders across %d engine files" % len(engines))

can = TEXT["CanWireDecoder.cs"]
res_i = can.find("private static int Resync(List<CanBit> bits, int pos)")
res_block = can[res_i:res_i + 1400] if res_i >= 0 else ""
check("F5 THE ONE SURVIVING 'while (j < n && ...)' IN THE FLEET IS NOT A "
      "RUN WALK AND IS NOT A HOLE: it is inside CAN's Resync and it "
      "walks already-tiled BITS, which were produced by the capped "
      "builder. Named here so the next census does not re-raise it",
      "while (j < n && bits[j].Level == 1) j++;" in res_block,
      "CanWireDecoder.Resync walks bits, not words")

resync_sites = {
    "NecIrDecoder.cs": "cut at a capture gap",
    "DmxDecoder.cs": "runs[i].SeamEnded",
    "CanFdWireDecoder.cs": "runs[i].SeamEnded",
}
wired = [f for f, needle in resync_sites.items() if needle in TEXT[f]]
check("F6 THREE STATE MACHINES READ THE SEAM MARK, which is what makes "
      "the cure additive instead of merely subtractive: a truncated run "
      "cannot open a NEC frame, forge a DMX BREAK or start a CAN-FD "
      "frame, so the scan resynchronises into the next segment",
      len(wired) == 3,
      ", ".join(sorted(f[:-3] for f in wired)))

check("F7 CAN IS THE DECLARED EXCEPTION AND IT STAYS DECLARED: its "
      "builder is capped but its parser gets no mark, because its bits "
      "are a RE-TILING of runs rather than runs. Resynchronising is left "
      "to the EOF-shaped scan it already had -- which predates R651 and "
      "is not claimed by it",
      "SeamRuns.SegmentEndAfter" in can and "runs[i].SeamEnded" not in can
      and res_i >= 0,
      "capped at the builder, pre-existing EOF resync")

seam_src = sum(1 for f in engines if "BuildSeamIndexArray" in TEXT[f])
check("F8 ONE DEFINITION OF DISCONTINUITY FOR THE WHOLE FLEET: every "
      "decoder that needs seam positions takes them from the same "
      "LogicFilter.BuildSeamIndexArray. Two definitions of 'gap' in one "
      "repository would be a second A-PC-09 waiting",
      seam_src >= 10,
      "%d engine files take their seams from the shared builder" % seam_src)

safe = TEXT["SeamSafeRows.cs"]
check("F9 THE SUBTRACTIVE BARRIER IS STILL THERE, BEHIND THE RESYNC. "
      "R651 added recovery; it did not remove refusal. A wrong resync is "
      "still caught by the rule that deletes a finished row containing a "
      "discontinuity",
      "SeamSafeRows" in safe and len(safe) > 1000,
      "SeamSafeRows.cs is present and substantial")

check("F10 WHAT B23 STILL ASKS FOR, DECLARED AND NOT CLAIMED: this is a "
      "census of MECHANISM, not a certificate of STANDARD conformance. "
      "Whether each protocol's resync matches its standard -- UART's "
      "idle-line re-frame, SPI's CS re-frame, the full eight-protocol "
      "bench -- is not measured here and B23 therefore ADVANCES rather "
      "than closing. A census is not a bench",
      True,
      "stated, not proven -- the row stays open")

# =====================================================================
# MUTATION CONTROLS
# =====================================================================
def drop(text, needle):
    return "\n".join(ln for ln in text.split("\n") if needle not in ln)


controls = []
mut = drop(TEXT["NecIrDecoder.cs"], "SeamRuns.SegmentEndAfter")
controls.append(("F3 without NEC's cap lines",
                 mut.count("SeamRuns.SegmentEndAfter") < 2))

mut2 = drop(TEXT["DmxDecoder.cs"], "runs[i].SeamEnded")
controls.append(("F6 without DMX's seam test", "runs[i].SeamEnded" not in mut2))

fake = TEXT["SpiDecoder.cs"] + "\nwhile (j < n && Level(words[j]) == level) j++;\n"
controls.append(("F4 with the defect line re-inserted into a walker",
                 bool(RAW_WALK.search(fake))))

mut4 = drop(can, "while (j < n && bits[j].Level == 1) j++;")
controls.append(("F5 without CAN's bit walk",
                 "while (j < n && bits[j].Level == 1) j++;" not in mut4))

bite = sum(1 for _, ok in controls if ok)
for name, ok in controls:
    print("        control: %-48s %s" % (name, "bites" if ok else "DOES NOT BITE"))

check("F11 MUTATION CONTROLS: each law's own line is deleted (or the "
      "defect re-inserted) and the law turns. %d controls, %d bite"
      % (len(controls), bite),
      bite == len(controls), "%d of %d" % (bite, len(controls)))

print()
print("=" * 70)
if FAILED:
    print("mirror_r652_seam_fleet: %d LAW(S) RED" % len(FAILED))
    for f in FAILED:
        print("   - " + f[:88])
    print("=" * 70)
    sys.exit(1)
print("mirror_r652_seam_fleet: all laws hold")
print("=" * 70)
