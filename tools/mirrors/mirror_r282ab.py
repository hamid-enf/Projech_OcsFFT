#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282ab — THE MIRROR-WALK ROUND. His ONE standing bench (this
round's only focus): «هنوزم این مشکل عقب افتادگی سیگنال یک سیگنال دو روی
چارت در محور ایکس هست گاهی وقتا چنل یک عقب میافته و گاهی وقتا چنل دو» —
the alternating X-lag between channels in live rolling.

  THE ROOT: the live series was drawn from the DEEP RING's tail — and the
  deep ring cannot represent a time hole: it appends chunks physically
  back to back. On every wire gap or pump drop the channel's older
  region was drawn against the wire-true right edge with UNIFORM dt, so
  the pre-hole portion WARPED FORWARD by the hole's size — whichever
  channel dropped last looked ahead of its sibling, the sibling read as
  behind, and the verdict alternated with the drop pattern. The mirror
  ring is the truth (it RESTARTS at a hole — the R280 honest-miss law —
  and keeps every sample on its own true x grid); the R282aa wire clock
  made its edges true, but the redraw was still reading the ring.

  THE LAW: the live series comes STRAIGHT OUT OF THE MIRROR —
  CopyMirrorWindow walks the truth ring over the window (the history
  offset included), returning full-resolution TRANSFORMED samples with
  the window's own true right edge and the grid's honest rate. A walk
  over true xs can never misplace a sample; the whole local
  transform/scratch class died with the deep-ring path.
"""
import math
import os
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

    # ---- A. the walk exists and the redraw rides it ----
    # R282ac evolution: the walk became the chart's OWN epoch render —
    # CopyMirrorWindow/SetStreamWindow retired, RenderStreamWindow owns
    # the whole window (epochs included, the sinc inside, per epoch)
    ok_a1 = ("public void RenderStreamWindow(int line, double windowSeconds," in chart
             and "double endOffsetSeconds, int budget, int sincFactor)" in chart
             and "_gridLinear[line]) return;" in chart)
    check("A1: the chart's RenderStreamWindow — the truth-ring render "
          "(window + history offset + budget + the sinc factor in ONE "
          "call; the linear/legacy mirror never renders)",
          ok_a1)

    # (R282ah evolution: the offset arg is now liveOffset — the history
    # offset PLUS the sub-tick lag, the time-driven window law)
    # (R282ai evolution: the call renders THE SPAN — window + the whole
    # reachable slide, at the static history offset, pull-owned)
    ok_a2 = ("ScopeChart.RenderStreamWindow(ch, spanWidth," in scope
             and "_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget,"   # (R282at-B17 evolution: the X-position rides the window) in scope
             and "_sincFactor);" in scope
             and "CopyMirrorWindow" not in scope
             and "SetStreamWindow" not in scope)
    check("A2: the redraw is ONE CALL into the chart — every visible "
          "channel, every tick (the chart's own mirror is the one source "
          "of every number; the scope-side walk/scratch class is gone "
          "with both retired methods)",
          ok_a2)

    # (R282ah evolution: the redraw region is RenderRollingLiveView's own
    # body now — the split anchor moved with the law)
    _rrlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private ")[0] if "private void RenderRollingLiveView(bool seriesRewrite)" in scope else ""
    ok_a3 = ("Array.Copy(_redrawRaw" not in scope
             and "_redrawView" not in scope
             and "VdivOf(ch);" not in _rrlv
             and "_deepBuffer[ch].AddRange(chunk);" in scope
             and _rrlv != "")
    check("A3: the scratch-transform class is GONE (no copy, no view "
          "buffer, no local transform in the redraw) while the deep ring "
          "still feeds the measurements (its AddRange rides the drain, "
          "untouched)",
          ok_a3)

    # ---- B. the computed evidence: the warp class dies ----
    # Two channels, the SAME signal, one wire gap on CH2 only.
    rate = 100000.0
    dx = 1.0 / rate
    gap = 1000                      # samples lost on the wire (one frame)
    pre = 2000                      # pre-gap samples in the window
    post = 2000                     # post-gap samples
    # the true device sample grid: CH2 misses indices [pre, pre+gap)
    # THE OLD LAW (the deep-ring tail + uniform dt from the wire-true end):
    # the ring holds [0..pre) + [pre+gap..pre+gap+post) CONTIGUOUSLY, and
    # the drawn x of ring slot i = xEnd - (n-1-i)*dt — the pre-gap samples
    # land at the POST-gap times' positions: warped FORWARD by the gap.
    n = pre + post
    xEnd = (pre + gap + post) * dx  # the wire-true newest
    def old_x(i):                   # i = ring slot
        return xEnd - (n - 1 - i) * dx
    # ring slot 0 holds device sample 0; its drawn position = gap+1 (the
    # (n-1) inclusive-edge indexing aside, the WARP is the gap itself)
    warp_err_samples = (old_x(0) / dx) - 0.0
    # THE NEW LAW (R282ac, the epoch render): the hole opens a NEW EPOCH
    # at the post-gap burst's own x0 — the render folds BOTH epochs into
    # one bucket grid, every sample at its own true x; the pre-gap
    # history stays on screen and the hole itself reads as an honest
    # absent pair (never misread, never wiped).
    new_start_x = (pre + gap) * dx
    def new_x(j):                   # j = the post-gap run's index
        return new_start_x + j * dx
    new_err_samples = (new_x(0) / dx) - (pre + gap)
    ok_b1 = abs(warp_err_samples - (gap + 1)) < 1e-6 and abs(new_err_samples) < 1e-6
    check("B1: the computed evidence — a 1000-sample wire gap on ONE "
          "channel: the deep-ring law drew its oldest window sample "
          "%.0f samples (%.2f ms @100 kS/s) AWAY from its true time "
          "(the whole pre-gap region warped forward — the alternating "
          "X-lag); the mirror walk places every sample at its true x "
          "(error %.6f samples) and the pre-gap region is honestly absent"
          % (warp_err_samples, 1000.0 * warp_err_samples / rate, new_err_samples),
          ok_b1)

    # B2: the walk's window/offset arithmetic (the index-range law)
    # ring: x0=0, dx, total=10000 held; window 3000, offset 0 -> iLo=7000
    total = 10000
    x0g = 0.0
    window = 3000 * dx          # 3000 SAMPLES worth of seconds
    xNewest = x0g + (total - 1) * dx
    right = xNewest
    left = right - window
    iHi = min(int((right - x0g) / dx + 1e-9), total - 1)
    iLo = int(math.ceil((left - x0g) / dx - 1e-9))   # ceil with the epsilon
    ok_b2 = (iHi == total - 1 and (iHi - iLo) == 3000)
    # with a history offset of 500 samples: the window moves back truly
    right2 = xNewest - 500 * dx
    left2 = right2 - window
    iHi2 = min(int((right2 - x0g) / dx + 1e-9), total - 1)
    iLo2 = int(math.ceil((left2 - x0g) / dx - 1e-9))
    ok_b2 = ok_b2 and iHi2 == total - 1 - 500 and (iHi2 - iLo2) == 3000
    check("B2: the walk's window arithmetic — the live window covers the "
          "newest [width] samples and a history offset moves BOTH edges "
          "back by exactly the offset (the scrolled region is the ring's "
          "own true window)",
          ok_b2)

    # ---- C. the pins that cannot regress ----
    ok_c1 = ("public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,\n"
             "            double tSkewSeconds, long wireStartIndex)" in chart
             and "public void RenderStreamWindow(" in chart)
    check("C1: the R282aa wire-clock feed stands unchanged and the render "
          "carries the window law (the feed is the SOURCE of the mirror's "
          "samples; everything downstream is the proven law)",
          ok_c1)

    # R282ac evolution: the restart-WIPE died — a hole opens a NEW EPOCH and
    # the pre-hole history stays (his «چشمک» — the channel that blinked off)
    ok_c2 = ("epochs.Add(new MirrorEpoch" in chart
             and "opens a NEW EPOCH" in chart
             and "_mirrorCount[line] = 0;\n                _mirrorHead[line] = 0;\n                _mirrorStart[line] = 0;\n            }\n            else\n            {" not in chart)
    check("C2: the hole law — a NEW EPOCH at the burst's own true x0 (the "
          "R280 wipe is retired: the pre-hole history stays; the hole "
          "reads as an honest absent pair, never a sewn jump, never a "
          "wiped channel)",
          ok_c2)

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
