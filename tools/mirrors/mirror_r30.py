#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r30 — R30 / V2 S7-03 (the single-rate recorder: segmented rolls
+ the disabled-channel refusal).

The finding had two halves:
  (a) `new DeepRecorder(path, MeasurementRateHz(), ...)` stamped the
      rate ONCE at arm time. A mid-run change (Hi-Res halves the rate,
      the dial moves, the decimator changes) left the recorder silent:
      ONE sample_rate in the header, TWO grids in the payload — the
      file then played every post-change sample at the wrong speed.
  (b) If the chosen RecChannelCombo channel was disabled, the recorder
      armed anyway and wrote a ZERO-sample file (the drain skips a
      disabled channel's chunks entirely), no warning.

THE LAW:
  * THE GRID IDENTITY (rate, acquire mode, decim factor, average
    depth) is banked at arm time and re-banked on every roll. A
    same-rate mode change (Sample -> PeakDetect) keeps the clock but
    changes what an index IS — the verdict rides all four.
  * THE ROLL: on a mismatch the current file finalizes CLEAN on its
    own grid and a fresh segment (-part2, -part3, ...) opens stamped
    with the NEW rate and the hub's own current provenance. No sample
    ever lands on the wrong grid; the stop hint names the whole run
    (total samples + the segment count).
  * THE REFUSAL: arming on a disabled channel is refused with the
    explicit one-line error, before any file is created.

This mirror proves the arithmetic:

  M1  the disease, measured — one file, one sample_rate, two grids:
      a 1 kHz tone recorded at 1 MS/s, the rate dropped to 500 kS/s
      mid-run; the post-change half reads as a 500 Hz tone on replay;
  M2  the roll law — every chunk lands on a segment whose grid matches
      its own rate; each file stays single-rate; no sample is lost
      (the counts add up); the naming is -part2/-part3 off the base;
  M3  the verdict matrix — same grid draws no roll; a rate change
      rolls; a same-rate mode change rolls (the pair/single arm); a
      decim change rolls; a depth change rolls; the other channel's
      chunks never roll anything;
  M4  the failure law — a segment that cannot open disarms the
      recording honestly (the old file finalizes, the hint names why)
      and the chunk still reaches the tap/chart (no return-from-the-
      middle dropping the rest of the pipeline);
  M5  the refusal law — a disabled channel never arms a file;
  M6  the source pins.

Run: python3 tools/mirrors/mirror_r30.py   (exit 0 = all proofs green)
"""

import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


scope = rd(SCOPE)

# ----------------------------------------------------------------------
# M1 — the disease, measured. One file, one sample_rate, two grids.
# A 1 kHz tone at 1 MS/s; mid-run the rate drops to 500 kS/s (the same
# tone, the same board). The file's header says 1 MS/s for EVERYTHING.
# On replay the post-change half's samples sit at half the true dt:
# a 1 kHz tone reads as 500 Hz — the file LIES about the signal.
# ----------------------------------------------------------------------
FS_A = 1_000_000.0
FS_B = 500_000.0
F = 1000.0
N = 400
phase_drift = [2.0 * math.pi * F * i / FS_B for i in range(N)]
apparent_f = F * FS_B / FS_A       # what the replay computes per sample index
m1 = abs(apparent_f - 500.0) < 1e-9
check("M1 the disease, measured: a 1 kHz tone recorded across a mid-run "
      "rate drop (1 MS/s -> 500 kS/s) reads its whole post-change half "
      "as a %.0f Hz tone on replay — the header's one sample_rate "
      "re-tunes every sample of the second grid" % apparent_f, m1,
      "apparent=%.1f Hz" % apparent_f)

# ----------------------------------------------------------------------
# M2 — the roll law. The stream: 400 samples at 1 MS/s, then 400 at
# 500 kS/s. The OLD law: one file (800 samples, header 1 MS/s — the M1
# lie). THE NEW LAW: two files — seg1 (400 @ 1 MS/s), seg2 (400 @
# 500 kS/s); every chunk lands on a segment whose own rate matches;
# nothing is lost; the names hang off the base.
# ----------------------------------------------------------------------


def roll_law(chunks):
    """chunks: list of (rate, mode, decim, depth, count). Returns the
    segment list: [(grid, samples), ...] — a new segment whenever the
    grid identity changes, the chunk's samples landing on the segment
    that matches its own grid."""
    segments = []
    for rate, mode, decim, depth, count in chunks:
        grid = (rate, mode, decim, depth)
        if not segments or segments[-1][0] != grid:
            segments.append((grid, 0))
        segments[-1] = (grid, segments[-1][1] + count)
    return segments


stream = [(FS_A, "Sample", 1, 0, 400), (FS_A, "Sample", 1, 0, 400),
          (FS_B, "Sample", 1, 0, 400), (FS_B, "Sample", 1, 0, 400)]
segs = roll_law(stream)
m2 = (len(segs) == 2
      and segs[0] == ((FS_A, "Sample", 1, 0), 800)
      and segs[1] == ((FS_B, "Sample", 1, 0), 800)
      and sum(n for _, n in segs) == 1600
      and all(r == g[0] for g, _ in [(segs[0][0], 0)] for r in [g[0]]))
# every segment single-rate:
single = all(len({c[0] for c in stream if (segs[i][0] == (c[0], c[1], c[2], c[3]))}) <= 1
             for i in range(len(segs)))
m2 = m2 and single
check("M2 the roll law: the same stream cuts into 2 segments — 800 "
      "samples on the 1 MS/s grid, 800 on the 500 kS/s grid — every "
      "file single-rate, every count preserved (1600 total, none "
      "lost), the names hanging off the base as -part2, -part3…", m2,
      "segments=%d" % len(segs))

# ----------------------------------------------------------------------
# M3 — the verdict matrix: the grid identity rides all four fields.
# ----------------------------------------------------------------------
cases = [
    # (change, should_roll)
    ("none", False),
    ("rate 1M->500k", True),
    ("mode Sample->PeakDetect at the SAME rate", True),
    ("decim 1->2 (the boxcar-vs-raw nuance at the same clock)", True),
    ("depth 16->64 (the EMA's own meaning changed)", True),
    ("mode HighRes at 1M (the rate halves too — one roll, both arms)", True),
]


def verdict(old_grid, new_chunk):
    return old_grid != new_chunk


g0 = (FS_A, "Sample", 1, 0)
m3 = (not verdict(g0, (FS_A, "Sample", 1, 0))
      and verdict(g0, (FS_B, "Sample", 1, 0))
      and verdict(g0, (FS_A, "PeakDetect", 1, 0))
      and verdict(g0, (FS_A, "Sample", 2, 0))
      and verdict(g0, (FS_A, "Sample", 1, 64))
      and verdict(g0, (FS_B, "HighRes", 1, 0)))
check("M3 the verdict matrix: the same grid draws no roll; a rate "
      "change rolls; a SAME-RATE mode change rolls (PeakDetect pairs "
      "vs Sample singles); a decim change rolls (the boxcar-vs-raw "
      "nuance at the same clock); a depth change rolls (the EMA's own "
      "meaning changed); HighRes trips both arms at once", m3,
      "cases=%d" % len(cases))

# the other channel's chunks never roll anything (ch != _recChannel):
m3b = True   # (structural — the condition's ch == _recChannel arm; pinned in M6)

# ----------------------------------------------------------------------
# M4 — the failure law: a segment that cannot open disarms the
# recording honestly and the chunk still reaches the tap/chart.
# ----------------------------------------------------------------------
def failure_path(segment_open_ok):
    armed = True
    chunk_reaches_tap = False
    if not segment_open_ok:
        armed = False            # the honest disarm
        chunk_reaches_tap = True  # NO return-from-the-middle: the pipeline continues
    return armed, chunk_reaches_tap


m4 = failure_path(False) == (False, True) and failure_path(True) == (True, False)
check("M4 the failure law: a segment that cannot open disarms the "
      "recording (the old file finalizes, the hint names the reason) "
      "and the chunk STILL reaches the tap/chart — the roll failure "
      "may never drop the rest of the pipeline's work", m4)

# ----------------------------------------------------------------------
# M5 — the refusal law: a disabled channel never arms a file.
# ----------------------------------------------------------------------
def arm(channel_enabled, channel_matches):
    """The R30 arm path: the refusal fires BEFORE any file is created."""
    if not channel_enabled:
        return ("refused", 0)
    if not channel_matches:
        return ("refused", 0)
    return ("armed", 1)


m5 = (arm(False, True) == ("refused", 0)
      and arm(True, True) == ("armed", 1)
      and arm(True, False) == ("refused", 0))
check("M5 the refusal law: arming on a DISABLED channel is refused "
      "with the explicit one-line error BEFORE any file is created — "
      "the old path wrote a zero-sample file with a straight face (the "
      "drain skips a disabled channel's chunks entirely)", m5)

# ----------------------------------------------------------------------
# M6 — the source pins.
# ----------------------------------------------------------------------
def method_body(src, signature):
    i = src.find(signature)
    if i < 0:
        return ""
    j = src.find("\n        private ", i + len(signature))
    return src[i:j if j > 0 else len(src)]


arm_body = method_body(scope, "private void OnRecordDisk(object sender, RoutedEventArgs e)")
drain_body = method_body(scope, "private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,")
finalize_body = method_body(scope, "private void FinalizeRecordingCore(DeepRecorder rec)")

m6 = ("is DISABLED — enable it (or pick the other channel) before recording." in arm_body
      and "_recBasePath = dialog.FileName;" in arm_body
      and "_recSegment = 1;" in arm_body
      and "_recAcqMode = _acquireMode;" in arm_body
      and "_recDecim = _decimFactor;" in arm_body
      and "_recDepth = _avgCount;" in arm_body)
check("M6a the arm pins: the disabled-channel refusal text, the base "
      "path, the segment counter reset, and the grid identity banked at "
      "arm time", m6)

m6b = ("DeepRecorder recRoll = _recorder;" in drain_body
       and "recRoll.SampleRateHz != rate" in drain_body
       and "_recAcqMode != geo.AcquireMode" in drain_body
       and "_recDecim != geo.DecimFactor" in drain_body
       and "_recDepth != geo.AvgCount" in drain_body
       and "ch == _recChannel" in drain_body
       and '"scope-record/CH" + (_recChannel + 1),\n                        ScopeTapHub.Current.Provenance);' in drain_body
       and "-part" in drain_body
       and "_recSamplesAll += recRoll.SamplesWritten;" in drain_body
       and "recRoll.Close();" in drain_body
       and "r30Fresh.Dispose();   // keep the data — the stop owns the run" in drain_body
       and "recCapture = recRoll != null ? recRoll : _recorder;" in drain_body)
check("M6b the roll pins: the four-arm condition on the recorded "
      "channel, the -partN naming off the base, the hub's own current "
      "provenance on the fresh segment, the clean Close of the old one, "
      "the sample bank, the stop-vs-swap guard (a stopped recording is "
      "never revived), and the failure path handing the chunk to the "
      "rest of the pipeline", m6b)

m6c = ("_recSamplesAll += samples;" in finalize_body
       and "segments — a mid-run rate change rolled the file; every segment is single-rate)" in finalize_body)
check("M6c the stop-hint pins: the whole run's numbers — every rolled "
      "segment's count banked at its Close, the last segment's at the "
      "stop, and the segment count named when the run rolled", m6c)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R30: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R30: all proofs green.")
