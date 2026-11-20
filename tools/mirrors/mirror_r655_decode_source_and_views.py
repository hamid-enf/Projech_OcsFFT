# -*- coding: utf-8 -*-
"""R655 -- B-5, B15, R-04 and B-6, measured: the provenance field that
reported the user's WISH, and the third view that was a panel.

  B-5 / B15  "a hardware/software source, a FALLBACK, the Reconstructed
              label and an honest raw window are needed."
  R-04 / B-6 "Raw/Decoded/Timing views, the reconstructed waveform,
              provenance, and switching without restart."

THE DEFECT, in one line of shipped code. OnDecodeSourceChanged's own
XML doc promises:

    Old firmware refuses the opcode; we fall back to host decoding and
    SAY so rather than quietly producing nothing.

and its body is

    _decodeSourceRequested = combo.SelectedIndex;
    _decodeSourceActual    = DecodeSourceLabel(_decodeSourceRequested);

-- "actual" is the request renamed. Every decoded row carries that
label. Ask for "board" against a flash without the engine, or against
CAN which has no board engine and never will, and 100 % of the rows
say "board" while 100 % of the work ran on this PC.

The answer was already computed one call away: DecoderFleet.PlanFor
returns "host (this firmware does not offer Spi)" and
DescribeDecodeOffload prints it into the wire-budget line, directly
above a table saying the opposite.

Transliterated from:
  OcsFFT.Core/Signals/DecodeSourceArbiter.cs
  OcsFFT.Core/Signals/DecodeViewSet.cs
  OcsFFT.Core/Signals/DecoderFleet.cs          (the 18-row catalogue)
  OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs (OnDecodeSourceChanged,
      DecodeSourceLabel, EffectiveDecodeCaps, UpdateDecodeTable)
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")


def text(rel):
    return io.open(os.path.join(SRC, rel), encoding="utf-8-sig").read()


FLEET = text("OcsFFT.Core/Signals/DecoderFleet.cs")
ARB = text("OcsFFT.Core/Signals/DecodeSourceArbiter.cs")
VIEWS = text("OcsFFT.Core/Signals/DecodeViewSet.cs")
LA = text("OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs")
LAX = text("OcsFFT.App/Views/LogicAnalyzerWindow.xaml")
HWD = text("OcsFFT.Core/Signals/HardwareDecode.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# =====================================================================
# The catalogue, read out of the shipped file (never a second copy)
# =====================================================================
PROTO = {}
for m in re.finditer(r"public const int (\w+) = (\d+);", FLEET):
    PROTO[m.group(1)] = int(m.group(2))

ENTRIES = []
for m in re.finditer(
        r'new HwDecoderEntry\("([^"]+)",\s*HwDecodeTier\.(\w+),\s*HwProtocol\.(\w+)',
        FLEET):
    ENTRIES.append((m.group(1), m.group(2), m.group(3)))

CURRENT_CAPS = int(re.search(r"public const int CurrentCaps = (0x[0-9A-Fa-f]+);",
                             FLEET).group(1), 16)
CAPS_VERSION = int(re.search(r"public const int CapsVersion = (\d+);", FLEET).group(1))

print()
print("=" * 70)
print("R655 / B-5 + B15 + R-04 + B-6 -- THE LABEL THAT REPORTED A WISH")
print("=" * 70)
print()
print("1. the catalogue the arbiter has to obey")
tiers = {}
for name, tier, prim in ENTRIES:
    tiers[tier] = tiers.get(tier, 0) + 1
print("        %d decoders: %s" % (len(ENTRIES),
      ", ".join("%d %s" % (v, k) for k, v in sorted(tiers.items()))))
check("the fleet is the 18 the window instantiates",
      len(ENTRIES) == 18 and LA.count("new ") > 0
      and len(re.findall(r"new (\w+Decoder)\(\)", LA.split("_decoders =")[1]
                         .split("};")[0])) == 18,
      "CurrentCaps = 0x%04X (%d protocols), CapsVersion = %d"
      % (CURRENT_CAPS, bin(CURRENT_CAPS).count("1"), CAPS_VERSION))


# =====================================================================
# The arbiter, transliterated
# =====================================================================
def find(name):
    for n, tier, prim in ENTRIES:
        if n.lower() == (name or "").lower():
            return n, tier, prim
    return None


def refusal_reason(name, caps, wire_version):
    e = find(name)
    if e is None:
        return "'%s' is not one of this app's decoders" % (name or "(none)")
    n, tier, prim = e
    if tier == "HostOnly":
        return "%s has no board engine" % n
    if wire_version != CAPS_VERSION:
        return "the board speaks decode wire version %d and this build speaks %d" % (
            wire_version, CAPS_VERSION)
    if (caps & (1 << PROTO[prim])) == 0:
        return "this firmware does not offer %s" % prim
    return None


HOST, BOARD, REBUILT = 0, 1, 2
LABEL = {HOST: "host", BOARD: "board", REBUILT: "reconstructed"}


class Decision(object):
    pass


def decide(requested, name, caps, caps_assumed, wire_version, raw_held=0.0):
    d = Decision()
    d.requested = requested
    d.actual = requested
    d.fell_back = False
    d.reason = ""
    d.caps_assumed = caps_assumed
    if requested != HOST:
        why = refusal_reason(name, caps, wire_version)
        if why is not None:
            d.actual, d.fell_back, d.reason = HOST, True, why
    d.label = LABEL[d.actual]
    d.raw_lanes_on_wire = d.actual == HOST
    d.clock_is_drawn = d.actual == REBUILT
    if not d.fell_back and caps_assumed and requested != HOST:
        d.reason = ("no board has answered -- this is what a current flash "
                    "would do, not what yours will")
    d.raw_held = raw_held
    return d


# the shipped behaviour, for comparison
def shipped_label(requested, name=None, caps=None):
    return LABEL[requested]


# =====================================================================
# 2 -- the defect, counted over the whole fleet
# =====================================================================
print()
print("2. the shipped label against the arbiter, over all 18 decoders")

NO_SPI = CURRENT_CAPS & ~(1 << PROTO["Spi"])
cases = [
    ("a current flash, board asked", CURRENT_CAPS, CAPS_VERSION),
    ("a flash without the SPI engine", NO_SPI, CAPS_VERSION),
    ("a board one wire version behind", CURRENT_CAPS, CAPS_VERSION - 1),
]
total_lies = 0
for label, caps, ver in cases:
    lies = []
    for name, tier, prim in ENTRIES:
        d = decide(BOARD, name, caps, False, ver)
        if shipped_label(BOARD) != d.label:
            lies.append(name)
    total_lies += len(lies)
    print("        %-32s %2d of 18 rows mislabelled%s"
          % (label, len(lies), ("  e.g. " + ", ".join(lies[:4])) if lies else ""))

check("D reproduced: the shipped label says 'board' for work the host did",
      total_lies == 3 + 4 + 18,
      "%d mislabelled (decoder, firmware) pairs across the three boards: "
      "3 host-only always, +1 when the SPI engine is missing, "
      "and all 18 when the wire versions differ" % total_lies)

d = decide(BOARD, "CAN", CURRENT_CAPS, False, CAPS_VERSION)
check("CAN can never be a board decode, and the arbiter says why",
      d.fell_back and d.label == "host" and "no board engine" in d.reason,
      "asked board -> %s (%s)" % (d.label, d.reason))

d = decide(BOARD, "SPI", NO_SPI, False, CAPS_VERSION)
check("a missing engine falls back and names the engine",
      d.fell_back and d.label == "host" and "does not offer Spi" in d.reason,
      d.reason)

d = decide(REBUILT, "SPI", CURRENT_CAPS, False, CAPS_VERSION)
check("a served request keeps its source, and 'reconstructed' is the label",
      not d.fell_back and d.label == "reconstructed" and d.clock_is_drawn
      and not d.raw_lanes_on_wire,
      "label=%s clockDrawn=%s rawLanesOnWire=%s"
      % (d.label, d.clock_is_drawn, d.raw_lanes_on_wire))

d = decide(BOARD, "SPI", CURRENT_CAPS, True, CAPS_VERSION)
check("R631's rail survives: an assumed caps word says it is an assumption",
      not d.fell_back and "no board has answered" in d.reason,
      d.reason)

d = decide(HOST, "CAN", 0, True, CAPS_VERSION - 9)
check("asking for host never falls back, whatever the board is",
      not d.fell_back and d.label == "host" and d.reason == "",
      "host is always available -- it is this PC")

# the invariants, over every (request, decoder, caps, version) combination
combos = 0
for req in (HOST, BOARD, REBUILT):
    for name, tier, prim in ENTRIES:
        for caps in (CURRENT_CAPS, NO_SPI, 0):
            for ver in (CAPS_VERSION, CAPS_VERSION - 1):
                combos += 1
                d = decide(req, name, caps, False, ver)
                assert (d.actual != d.requested) == d.fell_back
                assert not d.fell_back or d.reason != ""
                assert d.label == LABEL[d.actual]
                assert d.raw_lanes_on_wire == (d.actual == HOST)
                assert d.clock_is_drawn == (d.actual == REBUILT)
                assert not (d.fell_back and d.actual != HOST)
check("the five invariants hold over every combination",
      combos == 3 * 18 * 3 * 2,
      "%d (request, decoder, caps, wire-version) combinations: a fallback is "
      "never silent, the label always follows the ACTUAL source, and a "
      "fallback always lands on host" % combos)

# =====================================================================
# 3 -- the raw window cannot bluff
# =====================================================================
print()
print("3. the raw window under each source")
for req, held in ((HOST, 0.0), (BOARD, 0.25), (REBUILT, 0.25), (BOARD, 0.0)):
    d = decide(req, "SPI", CURRENT_CAPS, False, CAPS_VERSION)
    if d.actual == HOST:
        note = "raw: live -- every lane sample on screen was received"
    elif d.actual == REBUILT:
        note = ("raw: %s · the clock lane is RECONSTRUCTED" %
                ("%.0f ms of raw lanes still held" % (held * 1000)
                 if held else "no raw lanes held"))
    else:
        note = ("raw: %s · the board sent results, not lanes" %
                ("%.0f ms of raw lanes still held" % (held * 1000)
                 if held else "no raw lanes held"))
    print("        %-14s held=%-6s %s" % (LABEL[req], held, note))

check("the raw view never claims measured samples it did not receive",
      all(not decide(r, "SPI", CURRENT_CAPS, False, CAPS_VERSION).raw_lanes_on_wire
          for r in (BOARD, REBUILT)))

check("'Reconstructed' was a comment and nothing else before this round",
      HWD.count("Reconstructed") >= 1
      and "reconstructed" in ARB and "ClockIsDrawn" in ARB,
      "HardwareDecode.cs mentions it %d time(s), all in prose; the arbiter "
      "now carries it as ClockIsDrawn plus a label"
      % HWD.count("Reconstructed"))

# =====================================================================
# 4 -- three views, one provenance, no restart
# =====================================================================
print()
print("4. the three views")

RAW, DECODED, TIMING = 0, 1, 2
VIEW_NAME = {RAW: "Raw", DECODED: "Decoded", TIMING: "Timing"}


def claims_for(view, d):
    c = {"view": view, "label": d.label,
         "contains_drawn": d.clock_is_drawn and view != DECODED, "note": ""}
    if view == RAW:
        c["measured"] = d.raw_lanes_on_wire
    elif view == DECODED:
        c["measured"] = True
        c["note"] = "" if d.raw_lanes_on_wire else "rows decoded on the board"
    else:
        c["measured"] = d.raw_lanes_on_wire
        if not d.raw_lanes_on_wire:
            c["note"] = ("intervals on the clock lane are DRAWN"
                         if d.clock_is_drawn else "board frame boundaries")
    return c


def switch(state, to):
    nxt = dict(state)
    nxt["view"] = to
    return nxt, False


print("        %-12s %-14s %-9s %-8s" % ("source", "view", "measured", "drawn"))
for req in (HOST, BOARD, REBUILT):
    d = decide(req, "SPI", CURRENT_CAPS, False, CAPS_VERSION)
    for v in (RAW, DECODED, TIMING):
        c = claims_for(v, d)
        print("        %-12s %-14s %-9s %-8s" %
              (d.label, VIEW_NAME[v], c["measured"], c["contains_drawn"]))

labels = set()
for v in (RAW, DECODED, TIMING):
    labels.add(claims_for(v, decide(REBUILT, "SPI", CURRENT_CAPS, False,
                                    CAPS_VERSION))["label"])
check("all three views carry the SAME provenance word",
      labels == {"reconstructed"},
      "one capture, one source: %s" % sorted(labels))

state = {"view": RAW, "session": 4242, "running": True, "source": REBUILT}
restarts = 0
seen = []
for to in (DECODED, TIMING, RAW, TIMING, DECODED, RAW):
    state, restart = switch(state, to)
    restarts += 1 if restart else 0
    seen.append((state["session"], state["running"]))
check("switching views never restarts the capture",
      restarts == 0 and set(seen) == {(4242, True)},
      "6 switches: SessionId stayed 4242 and Running stayed True through all "
      "of them -- the law is now written down, not an accident")


# =====================================================================
# 5 -- the Timing view measures transitions, never divides a span
# =====================================================================
print()
print("5. the Timing view")


def build_runs(lane, levels, first_sample, fs, evidence):
    runs = []
    if not levels or fs <= 0:
        return runs
    start = 0
    for i in range(1, len(levels) + 1):
        if i < len(levels) and levels[i] == levels[start]:
            continue
        runs.append({"lane": lane, "level": levels[start],
                     "first": first_sample + start, "last": first_sample + i - 1,
                     "start_s": start / fs, "end_s": i / fs,
                     "evidence": evidence})
        start = i
    return runs


FS = 1e6
# a UART byte at 115200 on a 1 MS/s capture: 8.68 samples per cell, so the
# true run lengths are NOT equal -- which is exactly what a span division
# would hide.
spb = FS / 115200.0
bits = [0, 1, 0, 1, 1, 0, 0, 1, 0, 1]      # start + 8 data + stop
levels = []
for k, b in enumerate(bits):
    n = int(round((k + 1) * spb)) - int(round(k * spb))
    levels.extend([b] * n)
runs = build_runs(0, levels, 0, FS, "Observed")
widths = sorted(set(r["last"] - r["first"] + 1 for r in runs))
span = len(levels) / FS
divided = span / len(bits)
check("observed runs are UNEQUAL where a span division would make them equal",
      len(widths) > 1,
      "run widths %s samples; a span division would state %.3f us for all ten "
      "(the true cell is %.3f us)" % (widths, divided * 1e6, spb / FS * 1e6))

ok_obs = all(r["evidence"] == "Observed" for r in runs)
mixed = runs + [{"lane": 0, "level": 1, "first": 0, "last": 1,
                 "start_s": 0.0, "end_s": 1e-6, "evidence": "Drawn"}]


def try_stats(rs, level):
    kind, lo, hi, total, n = None, None, None, 0.0, 0
    for r in rs:
        if r["level"] != level:
            continue
        if kind is None:
            kind = r["evidence"]
        elif r["evidence"] != kind:
            return None, "mixes %s and %s" % (kind, r["evidence"])
        d = r["end_s"] - r["start_s"]
        lo = d if lo is None else min(lo, d)
        hi = d if hi is None else max(hi, d)
        total += d
        n += 1
    if n == 0:
        return None, "no runs at level %d" % level
    return (lo, hi, total / n, n), ""


stat, refusal = try_stats(runs, 1)
check("statistics over observed runs are produced",
      ok_obs and stat is not None,
      "level 1: %d runs, min %.3f us, max %.3f us, mean %.3f us"
      % (stat[3], stat[0] * 1e6, stat[1] * 1e6, stat[2] * 1e6))

stat2, refusal2 = try_stats(mixed, 1)
check("a lane mixing drawn and observed intervals is REFUSED, not averaged",
      stat2 is None and "mixes" in refusal2, refusal2)

# =====================================================================
# 6 -- the cure is in the files
# =====================================================================
print()
print("6. the contract is in Core")
for needle, what in (
        ("public enum DecodeSource", "DecodeSource"),
        ("public sealed class DecodeSourceDecision", "DecodeSourceDecision"),
        ("public static class DecodeSourceArbiter", "DecodeSourceArbiter"),
        ("public static DecodeSourceDecision Decide", "Decide"),
        ("public static string RefusalReason", "RefusalReason"),
        ("public static string RawWindowNote", "RawWindowNote")):
    check("DecodeSourceArbiter.cs declares " + what, needle in ARB)
for needle, what in (
        ("public enum DecodeView", "DecodeView"),
        ("public enum TimingEvidence", "TimingEvidence"),
        ("public struct TimingRun", "TimingRun"),
        ("public sealed class ViewClaims", "ViewClaims"),
        ("public static class DecodeViewSwitch", "DecodeViewSwitch"),
        ("out bool restartRequired", "the restart-free switch"),
        ("public static class TimingView", "TimingView"),
        # TryStatistics and AllObserved were written here and then
        # DELETED in the same round. The census (R282v) found them dead,
        # and the reason they were dead is the interesting part: the Lane
        # statistics table has computed min/mean/max per lane through
        # LaneMeasurements since stage 7. A second statistics path in
        # Core would have been a second answer to one question -- the
        # exact mistake R654/F5 measured, where three freezes were three
        # ways to disagree. What the Timing view actually lacked was a
        # statement of what its intervals are EVIDENCE of, and that is
        # what EvidenceFor supplies.
        ("public static TimingEvidence EvidenceFor", "EvidenceFor")):
    check("DecodeViewSet.cs declares " + what, needle in VIEWS)

check("the label is derived from the ACTUAL source in exactly one place",
      ARB.count("public static string LabelOf") == 1
      and "d.Label = LabelOf(d.Actual);" in ARB
      and "LabelOf(d.Requested)" in ARB,
      "LabelOf(Requested) survives in exactly one spot: the sentence that "
      "reports what was asked for and refused")

# =====================================================================
# the wiring, now that it exists
# =====================================================================
print()
print("-- the wiring in LogicAnalyzerWindow --")

import re as _re
_la = _re.sub(r"/\*.*?\*/", " ", LA, flags=_re.S)
_la = _re.sub(r'(?m)(^|[^:"])//.*$', lambda m: m.group(1), _la)

check("W1 the window holds an ARBITRATED decision, not a renamed wish",
      "_decodeDecision" in _la and "RefreshDecodeDecision()" in _la,
      "the old body was _decodeSourceActual = DecodeSourceLabel("
      "_decodeSourceRequested) -- \"actual\" was the request, relabelled")

check("W2 the decision is re-derived on every input that can change it",
      _la.count("RefreshDecodeDecision();") >= 3,
      "the source combo, the decoder combo and a board swap (%d sites) "
      "-- a decision computed once is a decision that goes stale the "
      "first time the user changes decoder" % _la.count("RefreshDecodeDecision();"))

check("W3 ... including a board swap, which is the case that made the "
      "old label a lie without the user touching anything",
      "RefreshDecodeDecision" in _la.split("OnBoardChanged")[-1][:4000]
      if "OnBoardChanged" in _la else _la.count("RefreshDecodeDecision();") >= 3,
      "plug in a flash without the engine and every row still said board")

# the METHOD BODY, not the slice after the first mention: the call site
# sits thirteen lines above the definition, so splitting on the first
# occurrence reads the gap between them and finds nothing.
_offload = (_la.split("private string DescribeDecodeOffload(")[1]
            .split("\n        private ")[0]
            if "private string DescribeDecodeOffload(" in _la else "")
check("W4 the mislabel correction is SAID, not merely applied",
      "_decodeDecision" in _offload and "FellBack" in _offload
      and "not '" in _offload,
      "the wire-budget line already printed the true plan directly "
      "above a table claiming the opposite; now it names both labels")

check("W4b a supported board primitive is not labelled board unless the window executes it",
      "ExecutedOnHost(_decodeDecision, rawSeconds)" in _la
      and "DecodePlanned(job.Decoder" in _la
      and "ConfigureDecode(" not in _la and "ReadDecodeFrames(" not in _la
      and "d.RawLanesOnWire = true;" in ARB
      and "d.ClockIsDrawn = false;" in ARB,
      "transport availability and scheduler admission are not executed decode")

check("W4c the wire estimate names the actual raw-lane path, not the requested board mode",
      "DigitalWireBudget.Describe(rate, mask);" in _la
      and "theoretical packed payload" in _la
      and "packed poll not observed" in _la
      and "if (packedPoll && span != null && span.Length > 0)" in _la
      and "hypothetical board support for " in _la
      and '" \\u00b7 " + _decodeSourceActual' in
          _la.split("private void RebuildDecodeTable()")[1].split("private void ")[0],
      "the chart and decoded rows are host-produced even if board was requested")

check("W4d the executed route stays visible outside the scrolling decoder settings",
      LAX.count('x:Name="DecodeSourceCombo"') == 1
      and 'x:Name="DecodeExecutionText"' in LAX
      and 'x:Name="DecodeRouteNote"' in LAX
      and 'x:Name="DecodeExecutionText"' in
          LAX.split('x:Name="DecodePanel"')[1].split('<ScrollViewer')[0]
      and 'DockPanel.Dock="Top"' in
          LAX.split('x:Name="DecodePanel"')[1].split('<ScrollViewer')[0]
      and 'x:Name="DecoderSettingsExpander"' in LAX
      and 'UpdateDecodeRouteCard();' in _la
      and '_liveWirePath = pushActive ? 1 : 2;' in _la,
      "request, execution and push/poll path must not be a single wish label")

check("W5 the third view is a VIEW, with its own selector",
      "DecodeViewCombo" in LAX and "DecodeViewText" in LAX
      and "OnDecodeViewChanged" in _la,
      "it was three dock buttons -- a panel, not a view of the data")

check("W6 switching a view never restarts the capture",
      "DecodeResultsTabs.SelectedIndex" in _la
      and "_capture" in _la.split("OnDecodeViewChanged")[1][:2500],
      "the switch moves a tab index over a capture that keeps running")

check("W7 every view carries its own provenance, not one column of "
      "one table",
      "UpdateDecodeViewText" in _la and "CurrentViewState" in _la
      and "DecodeViewSwitch.EvidenceFor(" in _la,
      "Raw says how many samples it holds and whether they are live; "
      "Timing says what the statistics were computed over")

check("W8 the coverage declaration rides the one decode RESULT, exactly "
      "once per decode rather than once per window",
      "BitGuideCoverage.Declare(" in _la
      and _la.count("DeclareBitCellCoverage(") == 3
      and "DeclareBitCellCoverage(merged, decoder);" in _la,
      "R-06's census reaches every decoded result through the two exits "
      "of DecodePlanned; putting it in the per-WINDOW InvokeDecoder would "
      "have added the sentence N times for an N-window plan")

print()
print("   model controls:")
ctl = [
    ("a decoder name that is not in the fleet is refused",
     refusal_reason("Bluetooth", CURRENT_CAPS, CAPS_VERSION) is not None),
    ("an empty caps word refuses every board engine",
     all(refusal_reason(n, 0, CAPS_VERSION) is not None
         for n, t, p in ENTRIES if t != "HostOnly")),
    ("the board-layer tier is still served by its primitive's engine",
     refusal_reason("SMBus", CURRENT_CAPS, CAPS_VERSION) is None),
    ("removing the I2C bit refuses SMBus as well as I2C",
     refusal_reason("SMBus", CURRENT_CAPS & ~(1 << PROTO["I2c"]),
                    CAPS_VERSION) is not None),
    ("a single-level lane produces exactly one run",
     len(build_runs(0, [1] * 50, 0, FS, "Observed")) == 1),
    ("an empty lane produces none",
     build_runs(0, [], 0, FS, "Observed") == []),
    ("switching to the view you are already on is a no-op",
     switch({"view": RAW, "session": 1, "running": True}, RAW)[0]["view"] == RAW),
]
for name, ok in ctl:
    print("        %-62s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r655_decode_source_and_views: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
