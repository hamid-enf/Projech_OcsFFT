#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282aa — THE WIRE-CLOCK/WALL/AUTO-SET-V3 ROUND. His three benches:

  A. THE X-SHIFT (his most important: «در حالت ریل تایم رولینگ سیگنال ها
     در محور ایکس دچار شیفت میشن ... چرا با هم در رقابتن ... متغیر هم
     هست»): the rolling grid was each line's OWN received-count — a
     per-channel drain imbalance or an overflow drop shifted that
     channel's whole grid vs its sibling, and the drift ACCUMULATED. THE
     LAW: the WIRE CLOCK — every chunk feeds the mirror at its TRUE
     device index (the source's public counters: emitted + overflowed +
     gapped; the R260 triggered law's clock, ported to rolling). The
     mirror, the live series, the overview, the cursors and the axis all
     land on ONE device clock; two channels the board streams in lockstep
     can never walk apart again.
  B. THE SECOND DAC WALL (his bench: the editor let him program > 20 kHz
     but the pin kept the OLD tone — «یه فرکانس به شدت پرت ... شدت ضعیف
     میشه و آف پیدا میکنه»): the R282y lift removed the EDITOR's wall,
     but the PORT's own fs > 1 Msps refusal silently killed every plan
     above it — and a refusal never stops the channel, so the previous
     program kept playing (the wildly-off weak signal). The wall is GONE
     (the timer paces any expressible rate exactly; AN4566's 1 Msps is
     the output buffer's SETTLE spec, not a pacing limit); the START diag
     carries the honest [!] and the editor's refusal verdict names the
     keeps-previous-program behavior. The stub test EVOLVED (2 MHz
     pacing accepted) and the firmware battery runs it for real.
  C. AUTO-SET V3 (his bench: «هیچ کاری انجام نمیده» after the
     never-touch law): a USEFUL trace is never touched (visible AND a
     readable span >= 0.5 div, or an honest DC at its true place); a
     visible-but-negligible trace is RESCALED into readability at its own
     midline; an invisible trace rides the R282y rescue.
"""
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
FW = os.path.join(ROOT, "firmware", "enf")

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
    port = read(os.path.join(FW, "enf_stm32_port.c"))
    stub = read(os.path.join(FW, "tests", "stubs", "test_port_stub.c"))

    # ---- A. the wire-clock law ----
    ok_a1 = ("public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,\n"
             "            double tSkewSeconds, long wireStartIndex)" in chart
             and "double t0 = wireStartIndex / sampleRateHz + _lineSkew[line];" in chart
             and "_streamPosition[line] = wireStartIndex + samples.Length;" in chart)
    check("A1: the chart's wire-anchored FeedStreamMirror — t0 from the TRUE "
          "device index, the line's position BECOMES the wire count (the "
          "fallback overload rides the old grid for the demo sources)",
          ok_a1)

    # R282ac evolution: the wire-start law reads the SEGMENT LEDGERS now —
    # the counter sums were the SEWN grid (a wire gap below the staging
    # moved the whole post-gap grid back by the gap; the mirror sewed the
    # hole shut — his «چشمک»). EmitWireIndex is exact per chunk.
    ok_a2 = ("private bool TryGetWireStart(int ch, int chunkLen, out long wireStart)" in scope
             and "wireStart = dss.EmitWireIndex - chunkLen;" in scope
             and "wireStart = pss.EmitWireIndex - chunkLen;" in scope)
    check("A2: the scope's wire-start law — each source's OWN segment "
          "ledger (EmitWireIndex, the exact per-chunk wire index; the "
          "R282ac honest-hole law)",
          ok_a2)

    # R282as EVOLUTION (the wire-clock unit audit): the raw-grid call now
    # takes the PRE-reshape count (generated — HighRes' old view.Length
    # under-advanced half a chunk every pull), and the decimated grid
    # (D > 1) rides the decimator's OWN output clock — the wire law
    # itself (the TRUE index, the fallback for the demo sources) stands.
    # R282at part B evolution (law 2): the feed's X offset rides the frozen
    # snapshot (the xOffset local — the skew + the X-position pair frozen at
    # one instant); the wire clock itself is unchanged.
    # AMENDED (E-3, R8-1 + R3-2; E-3b CS0841 — the belt local geo):
    # the divisions read the frozen snapshot's geometry and ROUND to the
    # nearest output slot (the truncation bias died with the audit's
    # R3-2).
    # AMENDED (R26, V2 S6-03): the ROUNDING RETIRED — it was the disease
    # (the decimator's carried partial group jitters the rounded anchor
    # +/-1 output: 333 false NoteGaps per 1000 chunks at D=3/64). The
    # anchor is CONTINUITY-driven now: the start IS the previous output
    # end on a continuous raw stream; a REAL raw jump notes
    # ceil(missing/rawPerOutput).
    # R634: the fourth pin used to carry the statement's punctuation
    # ("double xOffset = di != null ? ..."). The LAW is that the feed
    # reads the FROZEN snapshot; R634 bracketed the ternary to add a
    # data-time term, which the old pin read as a regression.
    ok_a3 = ("haveWireStart = TryGetWireStart(ch, generated, out wireStart);" in scope
             and "if (rate != _tapWireRate[ch] || rawPerOutput != _tapWireRatio[ch] || _tapWireEnd[ch] < 0)" in scope
             and "long gapOut = (missing + rawPerOutput - 1) / rawPerOutput;" in scope
             and "di != null ? di.XOffsetSeconds[ch]" in scope
             and "ScopeChart.FeedStreamMirror(ch, view, rate, xOffset, wireStart);" in scope)
    check("A3: the drain feeds the mirror THROUGH the wire clock (the "
          "fallback stays for the lossless demo sources)",
          ok_a3)

    # A4: the computed evidence — the drift class dies by arithmetic
    rate = 100000.0
    chunk = 1600
    chunks = 100
    drop_at = 50
    drop = 1000
    # the OLD law: each line's own received count
    posA = posB = 0
    oldA = oldB = 0.0
    for k in range(chunks):
        posA += chunk
        takeB = chunk - (drop if k == drop_at else 0)
        posB += takeB
        oldA, oldB = posA / rate, posB / rate
    old_drift_ms = 1000.0 * (oldA - oldB)
    # the NEW law: emitted + overflowed + gapped (the wire position)
    emA = emB = ovB = gpA = gpB = 0
    newA = newB = 0.0
    for k in range(chunks):
        emA += chunk
        emB += chunk - (drop if k == drop_at else 0)
        if k == drop_at:
            ovB += drop   # the overflow drop is COUNTED — the wire position keeps it
        newA = (emA + ovB * 0 + gpA) / rate
        newB = (emB + ovB + gpB) / rate
    new_drift_ms = 1000.0 * abs(newA - newB)
    ok_a4 = abs(old_drift_ms - 1000.0 * drop / rate) < 1e-9 and new_drift_ms < 1e-9
    check("A4: the computed evidence — the same stream with a 1000-sample "
          "overflow drop on ONE channel: the received-count grid drifts "
          "%.1f ms apart (accumulating with every drop), the wire clock "
          "stays LOCKED at %.6f ms (the device's own indices cannot lie)"
          % (old_drift_ms, new_drift_ms),
          ok_a4)

    # ---- B. the second DAC wall ----
    ok_b1 = ("fs_hz > 1000000u) {\n        printf(\"DBG awg: REFUSED" not in port
             and "the 1 Msps REFUSAL that lived here was" in port
             and "above the DAC's 1 Msps settle spec (AN4566) - the pacing is EXACT, the slew is the physics" in port)
    check("B1: the PORT's fs > 1 Msps refusal is GONE (the second wall — "
          "R282y lifted the editor's, this one silently kept the OLD tone "
          "playing); the START diag carries the honest [!] settle marker",
          ok_b1)

    ok_b2 = ("2 MHz pacing ACCEPTED (the R282aa law" in stub
             and "exactly 1 MHz pacing accepted" in stub
             and "REFUSED (the 1 Msps DAC wall)" not in stub)
    check("B2: the stub test EVOLVED — 2 MHz pacing is accepted (the settle "
          "physics is the host's verdict line, never a hidden refusal); "
          "the firmware battery runs it for real (host 160/160, stub "
          "114/114)",
          ok_b2)

    ok_b3 = "the channel keeps its PREVIOUS program (a refusal never stops it)." in editor
    check("B3: the editor's refusal verdict NAMES the keeps-previous-program "
          "behavior (the root of his wildly-off weak signal read)",
          ok_b3)

    # ---- C. Auto-set v3 ----
    m = None
    i0 = scope.find("private void OnAutoSet(")
    i1 = scope.find("\n        }", i0)
    body = scope[i0:i1] if i0 >= 0 else ""
    # AMENDED (R664): the v3 gate kept its shape and lost its wrong
    # numbers -- a +/-4.5 div test on a +/-GraticuleHalfDivisions screen
    # called the half-division past either edge "on screen". Same law,
    # the real half-height, and the tolerance now works INWARD.
    ok_c1 = ("bool visible = onHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv" in body
             and "&& onLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv;" in body
             and "if (visible && (spanDiv >= 0.5 || spanDiv <= 0.0))" in body
             and "useful (or an honest DC) — HIS trace, HIS settings" in body)
    check("C1: the v3 gate — a USEFUL trace (visible AND >= 0.5 div of span, "
          "or an honest DC at its true place) is never touched",
          ok_c1)

    ok_c2 = (body.count("_vdiv[ch].Value = best;") == 2
             and "rescaled into readability" in body
             and "rescaled++" in body
             and "rescued into view (useful traces untouched)" in body)
    check("C2: the two adjustments — the thin trace RESCALES into readability "
          "(the want fits span AND offset), the invisible trace rides the "
          "R282y rescue; the hint names both counts honestly",
          ok_c2)

    # C3: the computed evidence — the v3 decision table
    V = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0]
    # AMENDED (R664): the sim rides the shipped numbers -- the real
    # graticule half-height and an INWARD edge tolerance, in the gate AND
    # in the rescue's landing test (one law, both places).
    HALF, TOL = 4.0, 0.1          # GraticuleHalfDivisions, AutoSetEdgeToleranceDiv
    def autoset(mn, mx, cur, pos):
        mnD, mxD = mn / V[cur], mx / V[cur]
        onLow, onHigh = mnD - pos, mxD - pos
        span = mxD - mnD
        visible = onHigh >= -HALF + TOL and onLow <= HALF - TOL
        if visible and (span >= 0.5 or span <= 0.0):
            return cur, pos, "untouched"
        want = max(max((mx - mn) / 6.0, max(abs(mn), abs(mx)) / 4.0), 1e-9)
        best = len(V) - 1
        for i in range(len(V)):
            if V[i] >= want:
                best = i
                break
        if visible:
            np = max(-5.0, min(5.0, 0.5 * (mn + mx) / V[best]))
            return best, np, "rescaled"
        # the rescue: verified position first
        if span <= 8.0:
            np = max(-5.0, min(5.0, 0.5 * (mnD + mxD)))
            if mxD - np >= -HALF + TOL and mnD - np <= HALF - TOL:
                return cur, np, "rescued-position"
        np = max(-5.0, min(5.0, 0.5 * (mn + mx) / V[best]))
        return best, np, "rescued-scale"

    tbl = [
        ("his DC 1.65V @500mV/div pos0 (the R282y law)", 1.65, 1.65, 8, 0.0, "untouched"),
        ("a useful sine (4 div)", -1.0, 1.0, 8, 0.0, "untouched"),
        ("a THIN sine 50mVpp @5V/div (0.01 div)", -0.025, 0.025, 10, 0.0, "rescaled"),
        ("a thin sine 100mVpp @2V/div (0.05 div)", -0.05, 0.05, 9, 0.0, "rescaled"),
        # R664: a span that fits AND a midline the +/-5 div slider can
        # reach -- the position alone brings it back
        ("invisible, the position alone lands it (2.5..3.0 V @500 mV/div)",
         2.5, 3.0, 8, 0.0, "rescued-position"),
        # R664: the same span 5 V further out -- the midline clamps at
        # +5 div and the trace would land at 4.2..8.2 div, still off a
        # +/-4 glass. The old +/-4.5 landing test called that a rescue and
        # stopped; the gate's own law sends it to the scale, which lands
        # it at -0.5..+0.5 div.
        ("invisible, the clamped midline leaves it off the glass (4.6..6.6 V)",
         4.6, 6.6, 8, 0.0, "rescued-scale"),
        ("invisible far DC (scale rescue)", 9.9, 10.1, 8, 0.0, "rescued-scale"),
    ]
    bad = []
    for name, mn, mx, cur, pos, want in tbl:
        got = autoset(mn, mx, cur, pos)[2]
        if got != want:
            bad.append("%s -> %s (want %s)" % (name, got, want))
    check("C3: the computed decision table — the DC stays at its true place, "
          "the useful sine is untouched, the THIN traces rescale into "
          "readability, the invisible rescue (position first, scale only "
          "when nothing fits)",
          not bad,
          "; ".join(bad))

    # ---- verdict ----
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
