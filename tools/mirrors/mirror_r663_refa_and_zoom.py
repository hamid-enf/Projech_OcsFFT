#!/usr/bin/env python3
# =====================================================================
# R663 - SCOPE OPTION AUDIT, rows "Reference A (freeze/diff)" and
# "Zoom (A-B window)" (both UNTESTED since R255-a).
#
# What this mirror does NOT claim:
#   * it does not claim the Ref A engine is wrong. The freeze, the
#     sample-aligned difference, the length-pure x scratch and the
#     R29 grid guard are all re-derived below and they hold. The
#     finding is WHICH BUFFER the two ends read.
#   * it does not claim the zoom's window picker is wrong in rolling
#     mode - the offset law is exact there and is pinned as a control.
#   * nothing here is a bench result: no .NET runs in this sandbox.
#     Every law is either a re-derivation in Python or a pin on the
#     shipped C# text.
# =====================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


def body(src, anchor, span):
    i = src.find(anchor)
    assert i >= 0, "anchor not found: " + anchor
    return src[i:i + span]


# ---------------------------------------------------------------------
# MeasurementMath.GateWindow, ported (the one gate law)
# ---------------------------------------------------------------------
def gate_window(fs, count, t_from, t_to):
    if not (t_from < t_to):
        raise ValueError("The gate must be a positive time span (from < to).")
    w0 = math.ceil(t_from * fs)
    w1 = math.floor(t_to * fs)
    if w0 > count - 1:
        raise ValueError("The gate starts after the capture end.")
    if w1 < 0:
        raise ValueError("The gate ends before the first sample.")
    w0 = max(0, w0)
    w1 = min(count - 1, w1)
    if w1 < w0:
        raise ValueError("The gate falls between two samples.")
    return int(w0), int(w1)


# ---------------------------------------------------------------------
# DrawZoom's window picker, ported.
#   before=True  -> the shipped-before law (offsets only)
#   before=False -> the R663 law (a triggered window maps the ABSOLUTE
#                   cursor times through the same gate the stats and
#                   DMM panels use)
# ---------------------------------------------------------------------
def zoom_pick(count, fs, cursors_on, offsets_valid, offsets, from_ring,
              win_t0, win_span, cursor_times, before):
    note = None
    span = fromEnd = None
    if cursors_on and not from_ring and not offsets_valid and not before:
        a, b = min(cursor_times), max(cursor_times)
        t1 = win_t0 + win_span
        real = (b - a) >= 1.0 / fs and b > win_t0 and a < t1
        if real:
            try:
                i0, i1 = gate_window(fs, count, a - win_t0, b - win_t0)
                span = i1 - i0 + 1
                fromEnd = count - i0
            except ValueError:
                note = "refused"
        if span is None and note is None:
            note = "no overlap"
    if span is None and cursors_on and offsets_valid:
        older, newer = max(offsets), min(offsets)
        span = int(round((older - newer) * fs))
        fromEnd = int(round(older * fs))
    if span is None:
        span = max(32, count // 8)
        fromEnd = count // 2 + span // 2
    if span < 2:
        return None, None, note
    if fromEnd > count:
        fromEnd = count
    if fromEnd < span:
        span = fromEnd
    if span < 2:
        return None, None, note
    start = count - fromEnd
    return start, span, note


def sine(f, fs, n, amp=1.0, phase=0.0):
    return [amp * math.sin(2.0 * math.pi * f * i / fs + phase) for i in range(n)]


def main():
    print("=" * 70)
    print("R663 - Reference A (freeze/diff) and Zoom A-B")
    print("=" * 70)
    src = read(SRC)

    ref_cycle = body(src, "private void OnRefACycle(object sender, RoutedEventArgs e)", 7000)
    draw_ref = body(src, "private void DrawRefA()", 11000)
    draw_zoom = body(src, "private void DrawZoom()", 11000)

    # =================================================================
    # A. REFERENCE A
    # =================================================================
    # A1. Which buffer is fed in which mode - from the source, not from
    #     a belief. The ring has exactly two feed sites.
    feeds = [ln for ln in src.splitlines() if "_deepBuffer[ch].AddRange(chunk)" in ln]
    reset_in_prepare = "ResetDisplayBuffers();" in body(
        src, "private void PrepareDisplayForRun()", 900)
    check("A1 the deep RING is fed only by the rolling drain and the AUTO "
          "sweep, and every run starts by clearing it -- so in TRIGGERED "
          "mode the ring is empty while _deepWindow holds the window on "
          "screen",
          len(feeds) == 2 and reset_in_prepare
          and "_deepWindow[ch] = window;" in src,
          "%d ring feed sites (RunDrainTick + AutoSweep); PrepareDisplayForRun "
          "clears the ring; the triggered capture fills _deepWindow" % len(feeds))

    # A2. The store's source.
    store_window = ("_refA = (double[])refWindow.Clone();" in ref_cycle
                    and "_refAFromWindow = true;" in ref_cycle)
    store_speaks = "there is nothing to freeze yet" in ref_cycle
    check("A2 Ref A STORES from the window the user is looking at -- in "
          "triggered mode the old store read the empty ring, took n = 0 < "
          "2, reset its own state to 0 and returned: the button did "
          "nothing AND said nothing",
          store_window and store_speaks,
          "the store takes _deepWindow[ch] in triggered mode (%s) and the "
          "nothing-to-freeze refusal is now SPOKEN (%s)"
          % (store_window, store_speaks))

    # A3. The diff's source.
    diff_window = ("bool liveFromWindow = _triggerMode" in draw_ref
                   and "if (liveFromWindow) Array.Copy(_deepWindow[ch], 0, _refALiveScratch, 0, n);" in draw_ref
                   and "else _deepBuffer[ch].CopyTail(_refALiveScratch);" in draw_ref)
    check("A3 the DIFF reads the same ladder as the store (the second half "
          "of the same defect: state 2 drew nothing in triggered mode even "
          "if a reference existed)",
          diff_window,
          "the diff copies the triggered window when there is one and "
          "the ring otherwise: %s" % diff_window)

    # A4. Why a shape guard is mandatory - the measured artefact.
    fs = 100000.0
    ref = sine(1000.0, fs, 1000)            # the frozen window, 10 ms
    live = sine(1000.0, fs, 950)            # the next capture, 50 samples shorter
    tail_aligned = [live[-len(live) + i] for i in range(len(live))]
    n = min(len(ref), len(tail_aligned))
    # the old ring law aligned by the TAIL: index i of the reference met
    # index i of a window that starts half a period later
    artefact = max(abs(tail_aligned[i] - ref[len(ref) - n + i]) for i in range(n))
    guard = "the reference and the live window are different lengths" in draw_ref
    check("A4 a triggered window's length can change between captures, and "
          "TAIL-aligning two different lengths fabricates drift on a signal "
          "that never moved -- so the diff is BARRED and named instead",
          artefact > 1.9 and guard,
          "1 kHz, 1.000 V, a 1000-sample reference vs a 950-sample capture: "
          "tail alignment reads up to %.3f V of 'drift' (the signal is "
          "unchanged); the shape guard bars it" % artefact)

    # A5. The grid guard still rules, now including the source kind.
    check("A5 CONTROL: the R29 grid guard survives and now also refuses to "
          "subtract a ROLLING reference from a TRIGGERED window (same "
          "numbers, different meaning of an index)",
          "Ref A EXPIRED" in draw_ref
          and "_refAExpired" in draw_ref
          and "the reference was frozen on the rolling stream" in draw_ref,
          "rate + acquire mode + source kind all expire the reference")

    # A6. Line 6 is shared, both ways.
    trend_toggle = body(src, "private void OnTrendToggle(object sender, RoutedEventArgs e)", 1200)
    check("A6 CONTROL: line 6 is shared -- the trend turns Ref A off and "
          "Ref A turns the trend off, and leaving either clears the line",
          "_refAState = 0;   // line 6 is shared" in trend_toggle
          and "_trendOn = false;   // line 6 is shared" in ref_cycle
          and "ScopeChart.ClearLine(6);" in ref_cycle,
          "mutual exclusion in both handlers")

    # =================================================================
    # B. ZOOM A-B
    # =================================================================
    # B1. The offsets flag: where it can become true.
    valid_sites = [i for i, ln in enumerate(src.splitlines(), 1)
                   if "_cursorOffsetsValid = true;" in ln]
    slide = body(src, "private void SlideRollingCursors()", 400)
    check("B1 _cursorOffsetsValid becomes true in exactly ONE place, inside "
          "the rolling cursor ride -- and that method returns immediately "
          "in triggered mode",
          len(valid_sites) == 1 and "if (!_running || _triggerMode) return;" in slide,
          "one site (line %d), gated by 'if (!_running || _triggerMode) return;'"
          % valid_sites[0])

    # B2. THE MEASUREMENT: what the panel drew before the cure.
    count, fs = 1000, 1000000.0          # a 1 ms triggered window at 1 MS/s
    win_t0, win_span = 0.0, count / fs
    ctimes = (200e-6, 300e-6)            # A-B over samples 200..300
    want = gate_window(fs, count, ctimes[0] - win_t0, ctimes[1] - win_t0)
    old_start, old_span, _ = zoom_pick(count, fs, True, False, (0.0, 0.0), False,
                                       win_t0, win_span, ctimes, before=True)
    overlap = max(0, min(old_start + old_span, want[1] + 1) - max(old_start, want[0]))
    check("B2 before the cure, Zoom A-B over a TRIGGERED window ignored A "
          "and B entirely and drew the centred eighth -- a window with ZERO "
          "samples in common with the cursors, and no notice that it had "
          "done so",
          overlap == 0,
          "cursors ask for samples [%d..%d] (%d samples); the panel drew "
          "[%d..%d] (%d samples); overlap %d"
          % (want[0], want[1], want[1] - want[0] + 1, old_start,
             old_start + old_span - 1, old_span, overlap))

    new_start, new_span, note = zoom_pick(count, fs, True, False, (0.0, 0.0), False,
                                          win_t0, win_span, ctimes, before=False)
    check("B3 after the cure the triggered zoom draws EXACTLY the gate the "
          "statistics and the DMM read -- one gate law, three panels",
          (new_start, new_span) == (want[0], want[1] - want[0] + 1),
          "drawn [%d..%d] = GateWindow [%d..%d]"
          % (new_start, new_start + new_span - 1, want[0], want[1]))

    # B4. The cure must not touch the rolling arm.
    roll_old = zoom_pick(4000, fs, True, True, (0.0025, 0.0010), True,
                         0.0, 0.004, ctimes, before=True)
    roll_new = zoom_pick(4000, fs, True, True, (0.0025, 0.0010), True,
                         0.0, 0.004, ctimes, before=False)
    check("B4 CONTROL: the ROLLING arm is untouched -- the offset law still "
          "owns the window whenever the ride has adopted the cursors",
          roll_old == roll_new and roll_new[1] == 1500,
          "rolling, offsets 2.5 ms / 1.0 ms at 1 MS/s: start %d, span %d "
          "(unchanged by the cure)" % (roll_new[0], roll_new[1]))

    # B5. A gate that misses the window: fall back AND say so.
    miss = zoom_pick(count, fs, True, False, (0.0, 0.0), False,
                     win_t0, win_span, (5.0, 6.0), before=False)
    check("B5 cursors that miss the triggered window fall back to the "
          "centred window and the fallback is NAMED on the panel (never a "
          "silent substitution)",
          miss[2] == "no overlap"
          and "Zoom A–B: the cursors do not overlap this window" in draw_zoom,
          "no-overlap fallback carries a trace note")

    # B6. The clamp never reads outside the data.
    clamped = zoom_pick(1000, fs, True, True, (0.0030, 0.0005), True,
                        0.0, 0.001, ctimes, before=False)
    check("B6 CONTROL: an A-B that reaches past the oldest sample yields "
          "the INTERSECTION -- the zoom never reads outside the data it "
          "has",
          clamped[0] == 0 and clamped[1] == 1000,
          "offsets 3.0 ms / 0.5 ms over a 1000-sample ring: start %d, span "
          "%d (the whole ring, not a fabricated prefix)"
          % (clamped[0], clamped[1]))

    # B7. The data ladder and the two clocks (R261) stay.
    check("B7 CONTROL: R261's ladder (file -> triggered window -> rolling "
          "ring) and its two clocks survive, and the live zoom is drawn at "
          "FULL rate",
          "if (_triggerMode && _deepWindow[ch] != null && _deepWindow[ch].Length > 32)" in draw_zoom
          and "fs = MeasurementRateHz();" in draw_zoom
          and "ScopeZoomChart.SetLineData(0, view, fs, 0, 250000);   // FULL rate — no decimation" in draw_zoom,
          "three sources, two clocks, no decimation")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
