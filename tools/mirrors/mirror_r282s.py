#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282s — the twin of the render-contract round (his bench's
display family: «یکی از چنل ها انگار سیگنالش قطع و وصل میشه ... چنل دو
هاید شده ولی وی‌پی‌پی و فرکانسش اوکیه ... حتی توی اوورویو هم هست» —
the meters read the drain, the overview reads the mirror, and only the
SERIES went sick; stop/run was the only cure).

  A. THE HEAL LAW — the chart's RebuildStreamFromMirror: a streaming
     line's series is rebuilt from its own mirror ring at the SAME
     offset (the ReanchorStream law with delta = 0); the stream
     counters are untouched; a non-coherent mirror grid is named
     honestly (nothing to rebuild from).
  B. THE CONTRACT — once a second, every shown rolling channel is
     checked against the run's live edge: no drawable window while its
     data advanced, a drawn edge >75% of the window behind the live
     edge, or a window fully outside the visible axis -> heal. The
     census prints heal= (0 = healthy) so the bench sees every
     recovery with its own number.
  C. THE AWG AWARENESS (his «یه هشداری داده بشه ... که الان ورودی
     جدید اومده») — the editor publishes the RUNNING verdict (the
     channel, the plan's own f, exact-or-not); the scope announces each
     report ONCE on its hint line; the trace honestly follows from the
     right edge (one window-width of old signal is physics, not lag).
"""
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def src(rel):
    path = os.path.join(ROOT, rel)
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8", errors="replace")


def law_a_heal_api():
    chart = src("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    check("A1: the heal API exists — RebuildStreamFromMirror(line)",
          "public void RebuildStreamFromMirror(int line)" in chart)
    # R282ac evolution: the rebuild walks the EPOCHS at their own true xs
    # (the offset is already inside each epoch's grid — the skew law)
    # R282at A2 evolution: the rebuild walks the SNAPSHOT's pool (the
    # epoch's own true x, outside the gate) — the same law, the new shape
    check("A2: it rebuilds from the MIRROR ring at the SAME offset "
          "(the retired re-anchor's law, delta = 0 — the counters untouched; "
          "epoch-aware; R282at-B17: the display X-position rides the window)",
          "xs[j] = ep.X0 + (g - ep.Start) * ep.Dx;" in chart
          and "_streamPosition[line] +=" in chart)
    check("A3: a non-coherent mirror grid is named honestly (no fake "
          "rebuild) — the guard (the R282at A2 snapshot's own shape)",
          "if (!TrySnapshotMirrorAll(line, view))" in chart)


def law_b_contract():
    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("B1: the once-a-second contract — rolling, unlocked, not triggered",
          "int renderHeals = 0;" in scope
          and "if (DisplayMode == 0 && !_viewLocked && !_triggerMode)" in scope)
    check("B2: the three sickness signatures (no drawable window while "
          "data advanced · edge >75% of the window behind the live edge · "
          "the span fully outside the view)",
          "bool sick = !drawnOk;" in scope
          and "liveEdgeX - chLatest > 0.75 * followWidth" in scope
          and "chLatest < drawnAxisMin" in scope)
    check("B3: the heal rides the mirror and the census names it "
          "(heal= — 0 is the health verdict)",
          "ScopeChart.RebuildStreamFromMirror(ch);" in scope
          and '" heal=" + renderHeals.ToString' in scope)
    # R282at A5 evolution: the totals ride the structural block now
    check("B4: hidden channels and stalled data never heal (no fake work; "
          "the gate reads the contract's OWN base — R282t's ordering fix)",
          "&& !_chanVisible[ch]) continue;" in scope
          # (R282at-B11 evolution: the bare continue became the STALL LAW — a
          # stalled channel's frozen line leaves the live view and the heal
          # fires on the first LIVE pull, never while stalled)
          and "if (stats.PulledTotal[ch] <= _healPulledBase[ch])" in scope)


def law_c_awg_awareness():
    hub = src("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs")
    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    editor = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    check("C1: the hub carries the report (channel, f, exact) with a "
          "sequence id and a freshness window",
          "public static void ReportAwgLive(int channel, double foutHz, bool exact)" in hub
          and "out long seq, double maxAgeSeconds)" in hub)
    check("C2: the editor publishes on the board's OWN RUNNING verdict "
          "(the plan's f, exact-or-not)",
          "ScopeTapHub.ReportAwgLive(" in editor
          and "plan.Fout, plan.Path == \"exact\")" in editor)
    check("C3: the scope announces each report ONCE (the seq compare) "
          "with the pin's number",
          "awgSeq != _announcedAwgSeq" in scope
          and "Hz on the pin" in scope
          and "the trace follows from the right edge" in scope)


def main():
    law_a_heal_api()
    law_b_contract()
    law_c_awg_awareness()

    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
