#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282y — THE ROLLING/RESCUE/WALL ROUND. His three benches:

  A. THE TRIGGERED-LEARNED ROLLING LAW (his order: «از حالت تریگر یاد بگیر و
     حالت رولینگ رو درست کن — دست به حالت تریگر نزن»): the triggered mode
     never drifts and reacts within one window BECAUSE it draws every
     refresh from one bounded snapshot (SetLineData — no per-channel append
     state). The rolling run now draws the SAME way: the drain feeds ONLY
     the mirror (FeedStreamMirror), and every display tick REWRITES each
     visible channel's series from the deep ring's tail (SetStreamWindow —
     cleared, refilled, min/max pairs per bucket). The per-channel append
     state machine (each line's own stream position and FIFO history — the
     drift, the vanish and the stale-offset classes of the whole R282
     bench family) is retired from the oscilloscope path BY CONSTRUCTION.
     The math line keeps its anchored path; the triggered mode is
     untouched.
  B. THE AUTO-SET RESCUE LAW (his final order: a VISIBLE trace is NEVER
     touched — his DC channel stays at its true place; Auto-set only
     rescues the invisible, position-first, V/div only when the span
     cannot fit).
  C. THE DAC CEILING LIFTED (his bench: 20,833 Hz was the editor's own
     wall at fs > 1 Msps; his 48-point 21 kHz program needs 1.0084 MHz —
     the pacing is exact, the slew is the physics, and the verdict now
     NAMES it instead of refusing).
"""
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def read(path):
    b = open(path, "rb").read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    return b.decode("utf-8", errors="replace")


def main():
    chart = read(os.path.join(SRC, "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs"))
    scope = read(os.path.join(SRC, "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs"))
    editor = read(os.path.join(SRC, "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs"))
    dac = read(os.path.join(SRC, "OcsFFT.Core", "Signals", "DacClock.cs"))
    # R282at A3: StreamEnvelope.cs is RETIRED with the math line's move to
    # the mirror law (the decimator's last caller) — the read is gone with
    # the file, D1 below evolved

    # ---- A. the triggered-learned rolling law ----
    # R282ac evolution: SetStreamWindow retired into RenderStreamWindow
    # (the epoch render owns the whole window, inside the chart)
    check("A1: the chart's two new laws exist — FeedStreamMirror (the "
          "mirror-only feed) and RenderStreamWindow (the per-tick render)",
          "public void FeedStreamMirror(" in chart and "public void RenderStreamWindow(" in chart)

    # R282aa: the method is now TWO overloads (the received-count fallback
    # delegates to the wire-anchored one) — the MIRROR-FEEDING body is the
    # one that carries MirrorAppend
    bodies = re.findall(r"public void FeedStreamMirror\(.*?\n        \}", chart, re.S)
    feeding = [x for x in bodies if "MirrorAppend(" in x]
    ok_a2 = len(feeding) >= 1 and all(".Append(" not in x for x in feeding)
    check("A2: FeedStreamMirror feeds ONLY the mirror — MirrorAppend, no "
          "series.Append in any overload (the truth rings stay fed; the "
          "series is not touched here)",
          ok_a2)

    m = re.search(r"public void RenderStreamWindow\(.*?\n        \}", chart, re.S)
    body = m.group(0) if m else ""
    # (GPT-F13 evolution: the handoff rides the AppendCapped boundary now —
    # the ONE wrapper every SciChart Append passes through; the pair-per-
    # bucket discipline it guards is unchanged)
    ok_a3 = ("series.Clear()" in body and 'AppendCapped(series, x, y, false, "rolling")' in body
             and "if (!bHas[b]) { bHas[b] = true; bMin[b] = v; bMax[b] = v; }" in body
             and "y[w] = bHas[b] ? bMin[b] : double.NaN;" in body
             and "y[w] = bHas[b] ? bMax[b] : double.NaN;" in body)
    check("A3: RenderStreamWindow = the triggered discipline — Clear + "
          "refill, ONE min/max PAIR PER BUCKET on the window's own grid "
          "(the R71 canon: nothing can hide between two points); an "
          "ABSENT bucket is an honest NaN pair (the hole reads as a hole)",
          ok_a3)

    m = re.search(r"public void RenderStreamWindow\(.*?\n        \}", chart, re.S)
    ok_a4 = bool(m) and re.search(r"x == null \|\| x\.Length != pts", m.group(0)) is not None
    check("A4: the window scratch is EXACT-SIZED (the SciChart v8 law: "
          "Append takes whole arrays — no count overload; steady-state "
          "allocates nothing — the pair count is fixed by the WINDOW, "
          "holes included)",
          ok_a4)

    # R282at part B evolution (law 2): the branch reads the snapshot-owned
    # displayMode local (the combo is WPF — the worker never touches it);
    # the branch structure + the mirror-only feed are unchanged.
    m = re.search(r"if \(showCh && displayMode == 0\)\s*\{\s*// R282y.*?else if \(showCh && displayMode == 1\)", scope, re.S)
    ok_a5 = bool(m) and "ScopeChart.FeedStreamMirror(ch, view, rate," in m.group(0) \
        and "ScopeChart.AppendStream(" not in m.group(0) \
        and "AppendStreamEnvelopeAnchored" not in m.group(0) \
        and "_envX" not in m.group(0) and "_envY" not in m.group(0) \
        and "_env[ch]" not in m.group(0)
    check("A5: the oscilloscope's DisplayMode==0 drain branch feeds ONLY the "
          "mirror — the per-channel append state machine (AppendStream/"
          "AppendStreamEnvelope/_env) is RETIRED from the rolling path",
          ok_a5)

    # R282ab evolved A6: the redraw rides the MIRROR WALK (the truth ring)
    # — the deep-ring tail could not represent time holes and warped the
    # pre-hole region forward on every drop (his alternating X-lag)
    # R282ac evolution: the rewrite is ONE CALL into the chart's own
    # epoch render (the walk + decimation moved inside the chart)
    # (R282ah evolution: the rewrite pass moved out of the tick into
    # RenderRollingLiveView — the per-FRAME render, gated by the same
    # rolling-live condition, called from BOTH the tick and the composition
    # hook; the offset arg is now liveOffset = the history offset + the
    # sub-tick lag, the time-driven window law)
    # (R282ai evolution: the rewrite is PULL-OWNED — the tick passes true,
    # the composition hook passes false and owns only the viewport pin; the
    # series call renders THE SPAN at the static history offset)
    ok_a6 = ("if (!_running || DisplayMode != 0 || _viewLocked) return;" in scope
             and "private void RenderRollingLiveView(bool seriesRewrite)" in scope
             and "ScopeChart.RenderStreamWindow(ch, spanWidth," in scope
             and "_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,"   # (R282at-B17 evolution: the X-position rides the window) in scope
             and "_sincFactor);" in scope
             and "if (_running) RenderRollingLiveView(false);" in scope
             and "RenderRollingLiveView" not in scope.split("private void OnStreamTick(")[1].split("\n        private ")[0])   # R282at-B6: the tick's rewrite call retired with the priority law — the hook's generation consume is the only rewrite
    check("A6: the REWRITE PASS, PULL-OWNED since R282ai (the frame owns "
          "only the viewport pin) — every visible channel's series redrawn "
          "STRAIGHT OUT OF THE MIRROR (the truth ring: hole-honest, true "
          "xs) from RenderRollingLiveView, called by the composition hook "
          "ALONE (false — the pin pass; the B5 generation consume inside "
          "is the rewrite; R282at-B6 retired the tick's call with the "
          "priority law)",
          ok_a6)

    ok_a7 = ("_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget," in scope
             and "endOffsetSeconds" in chart)
    check("A7: the history offset rides the WALK (the mirror window's right "
          "edge = newest − endOffset; the scrolled-back region is the ring's "
          "own true window — never a longer uniform tail)",
          ok_a7)

    # R282at A3 evolution: the math line rides the MIRROR LAW now — the
    # anchored envelope append pair (its last caller) retired WITH the
    # move; «دست به تریگر نزن» survives as the anchor law's new carrier
    # (FeedStreamMirror's wireStartIndex — a gapped stream never rides its
    # own counter) and the render join beside the channels.
    ok_a8 = ("ScopeChart.FeedStreamMirror(5, mathView, mathRate," in scope
             and "0, mathAnchor);   // R282at-B21: the math line's X-position rides the render's window" in scope
             and "ScopeChart.RenderStreamWindow(5, spanWidth," in scope)
    check("A8: the math line (5) rides the mirror law with the channels (its "
          "anchor is FeedStreamMirror's wireStartIndex, its render joins the "
          "per-tick rewrite — his «دست به تریگر نزن» extends to the math channel)",
          ok_a8)

    # ---- B. the Auto-set rescue law ----
    m = re.search(r"private void OnAutoSet\(.*?\n        \}", scope, re.S)
    body = m.group(0) if m else ""
    # R282aa evolved the gate to v3: a USEFUL trace (visible AND >= 0.5 div
    # of span, or an honest DC) is the never-touched class; a visible but
    # thin trace now RESCALES into readability
    # AMENDED (R664): the gate kept its shape and lost its wrong numbers --
    # +/-4.5 against a +/-4 screen became the real half-height with an
    # INWARD tolerance. The never-touch law this check defends is untouched.
    ok_b1 = ("bool visible = onHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv" in body
             and "&& onLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv;" in body
             and "if (visible && (spanDiv >= 0.5 || spanDiv <= 0.0))" in body
             and body.find("if (visible && (spanDiv >= 0.5 || spanDiv <= 0.0))") < body.find("_position[ch].Value =")
             and "useful (or an honest DC) — HIS trace, HIS settings" in body)
    check("B1: a USEFUL trace is NEVER touched (v3) — the gate (visible AND "
          "a readable span, or an honest DC) sits BEFORE any write and "
          "continues (his DC channel keeps its true place)",
          ok_b1)

    ok_b2 = (body.count("_vdiv[ch].Value = best;") == 2
             and body.find("bool rescuedByPosition = false;")
                 < body.rfind("_vdiv[ch].Value = best;")   # the rescue's verified-position gate precedes its scale write
             # AMENDED (R664): "on screen" was the very claim the +/-4.5
             # test could not make; the sentence now says inside the
             # graticule, which is what the keener gate actually verified.
             and "every trace is already inside the graticule and readable — nothing touched" in body
             and "rescaled into readability" in body
             and "rescued into view (useful traces untouched)" in body)
    check("B2: position-first rescue with the v3 thin-rescale — the V/div "
          "writes live only in the thin-readability and the "
          "span-cannot-fit branches (the R56 fallback); the hint names "
          "every outcome honestly",
          ok_b2)

    ok_b3 = ("Math.Max(Math.Abs(min), Math.Abs(max)) / 4.0" in body)
    check("B3: the scale fallback fits BOTH the span AND the OFFSET (a DC "
          "parked far off the graticule has a tiny span and a huge midline "
          "— span/6 alone can never reach it; the python sim caught this "
          "before shipping)",
          ok_b3)

    # ---- C. the DAC ceiling lifted ----
    ok_c1 = ("REFUSED — the plan needs fs" not in editor
             and "is above the DAC's 1 Msps settle spec: full-scale steps will not settle" in editor
             and "(the pacing is EXACT — the slew is the physics, yours to judge)" in editor)
    check("C1: the editor's fs > 1 Msps HARD REFUSAL is GONE — the plan "
          "proceeds and the verdict carries the honest settle warning with "
          "its own numbers (his 1.0084 MHz program now reaches the pin)",
          ok_c1)

    ok_c2 = ("plan.RateAboveSpec = bestFs > SpecMaxFs;" in dac
             and "is ABOVE the DAC's 1 Msps spec (the buffer settles a full-scale step in ~1.7 \u00b5s typ)" in editor)
    check("C2: the flag itself SURVIVES (DacClock still computes "
          "RateAboveSpec; the Compute report's [!] warning keeps its "
          "numbers — the honesty is the instrument's law, only the wall "
          "fell)",
          ok_c2)

    # ---- E. R282y-a: the flat-zero fix (his rolling bench) ----
    # the LIVE rolling trace was a flat line at zero while the overview
    # (the mirror) and the frozen re-render (its own copy) stayed correct:
    # the non-sinc redraw branch transformed the SCRATCH view buffer
    # WITHOUT copying the raw tail into it first (new double[take] = all
    # zeros; view[i] = (0 - position)/vdiv). The copy is the law.
    # R282ab evolved E1: the R282y-a flat-zero class died WITH the whole
    # scratch-transform path — the mirror walk returns the TRANSFORMED
    # truth directly; no scratch-for-data substitution site exists anymore
    # R282ac evolution: the render lives INSIDE the chart now — the scope
    # holds no window buffer at all (_redrawRaw died with the walk)
    ok_e1 = ("RenderStreamWindow" in scope and "public void RenderStreamWindow(" in chart
             and "_redrawRaw" not in scope
             and "_redrawView" not in scope
             and "_sincScratch" not in scope)
    check("E1: the flat-zero class is dead BY CONSTRUCTION — the render "
          "runs inside the chart over its own transformed mirror (the "
          "scope's whole window-scratch class is gone: _redrawRaw, "
          "_redrawView, _sincScratch)",
          ok_e1)

    # ---- verdict ----
    # ---- D. the fix round: his compiler is the referee ----
    # (his build caught CS0117 twice: the R282y dead-code verdict on
    # AnchorXs was a PARTIAL GREP miss — the console self-test's own
    # corpus calls it at two sites and the census engines (which include
    # that corpus) had never flagged it. THE LESSON, now pinned: liveness
    # is judged over the WHOLE repo, SelfTest included, never a subset)
    # R282at A3 evolution: StreamEnvelope (the pair decimator) is RETIRED
    # — its file, its class and both console self-test callers are gone
    # TOGETHER (the R251e density law rides RenderStreamWindow's own fold
    # now). The D1 LESSON survives verbatim: liveness is judged over the
    # WHOLE repo, SelfTest included — a retirement that leaves a caller
    # behind is exactly the partial-grep hole D1 closed.
    selftest = read(os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs"))
    ok_d1 = ("new StreamEnvelope(" not in selftest
             and "StreamEnvelope.AnchorXs(" not in selftest
             and not os.path.exists(os.path.join(SRC, "OcsFFT.Core", "Signals", "StreamEnvelope.cs")))
    check("D1: StreamEnvelope is retired WHOLE (R282at A3 — the file, the "
          "class and both console self-test callers gone together; the D1 "
          "lesson stands: liveness is judged over the whole repo, a "
          "retirement that leaves a caller behind is the partial-grep hole)",
          ok_d1)

    terminal = read(os.path.join(SRC, "OcsFFT.Core", "TerminalBuffer.cs"))
    codec = read(os.path.join(SRC, "OcsFFT.Core", "Codec.cs"))
    ok_d2 = ("_modified" not in terminal) and ("_pendingBytes" not in codec)
    check("D2: his CS0414x2 closed — the write-only TerminalBuffer."
          "_modified and StreamDecoder._pendingBytes are GONE (his standing "
          "no-dead-code law; the compiler's own list, not a census)",
          ok_d2)

    failed = [c for c in CHECKS if not c[0]]
    for ok, name, detail in CHECKS:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if (detail and not ok) else ""))
    print()
    if failed:
        print("RESULT: %d of %d checks FAILED" % (len(failed), len(CHECKS)))
        return 1
    print("RESULT: all %d checks passed" % len(CHECKS))
    return 0


if __name__ == "__main__":
    sys.exit(main())
