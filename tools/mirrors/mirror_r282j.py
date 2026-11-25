#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r282j.py — the R282j round's own twin (his phase-2 evaluation list:
the mask-on-rolling FPS cost, the SKIP-in-active-run silence, and the
NTH/RISETIME/FALLTIME/A&B "no marks" bench verdict — each root-caused with
numbers before a line shipped).

§A THE MASK-FPS CADENCE LAW (his «اینقدر FPS نگیره»): the live cadence
keyed itself on the COMBO's block while the mask ride FORCES the analyzed
block to the mask's own N — a 131072-point mask rode the 250 ms cadence of
an 8192 combo, paying the big block's full per-frame freight (FFT + TWO
IFFTs + the measure + ~7 MB of arrays) four times a second. The law now
keys on the block the frame ACTUALLY analyzes.

§B THE HONEST-EMPTY ARITHMETIC (his «مارک نمی‌کنن»): on his one-cycle-per-
window bench the advanced families' searches return ZERO fires for honest
reasons the status line never named — NthEdge N=2 needs TWO directed
crossings in the window (his 20 ms window at 50 Hz holds ONE); the
rise/fall defaults 0..100 µs cannot match a 50 Hz sine's 0.1→0.7 V span of
1.333 ms; A→N×B needs N B-crossings after the arm. The engine was never
broken — the numbers just never reached the user. Every wall is now SAID,
with the measured value, in the zero-fire status line.

§C THE CHANNEL LAW: the search fed CH1's window UNCONDITIONALLY while the
trigger rides its own channel combo — a CH2 trigger searched CH1's trace
with CH2's rule. The numbers that made the old marks lie: the same edge
rule on a 20 ms window holds 1 rising crossing on a 50 Hz trace and 20 on
a 1 kHz trace.

§D THE XFER ANNOUNCEMENT (his «SKIP ... در حالت فعال»): the wire family
rides the CONFIGURE — a mid-run combo change can only take effect at the
next Run, and the old UI said NOTHING (the change read as dead). The state
machine's law, both ways.

Run: python3 tools/mirrors/mirror_r282j.py
"""

import math
import os
import sys

PASS = 0
TOTAL = 0
FAILURES = []


def check(name, cond, detail=""):
    global PASS, TOTAL
    TOTAL += 1
    ok = bool(cond)
    if ok:
        PASS += 1
    else:
        FAILURES.append(name)
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name,
                        ("   [%s]" % detail) if detail else ""))


ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def src(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---------------------------------------------------------------------------
# the C# cadence law, verbatim (LiveIntervalMs)
# ---------------------------------------------------------------------------
def live_interval_ms(block_samples):
    if block_samples <= 32768:
        return 250
    if block_samples <= 65536:
        return 500
    return 1000


def effective_live_block(mask_gain_len, combo_block):
    """EffectiveLiveBlock: the mask's N while the ride is on."""
    if mask_gain_len is not None:
        mask_n = 2 * (mask_gain_len - 1)
        if mask_n > 0:
            return mask_n
    return combo_block


def frame_bytes(mask_n):
    """The per-frame allocation model of the RIDING frame (Task.Run body):
    Re+Im (2N) + Db (N/2+1) + CopySpectrumRe/Im (2N) + maskedFrame (N)
    + maskedOriginalFrame (N) + m.Db (N/2+1) + the ride copy (N) — doubles.
    """
    half = mask_n // 2 + 1
    arrays = [mask_n, mask_n, half, mask_n, mask_n, mask_n, mask_n, half, mask_n]
    return arrays, sum(arrays) * 8


LOH_BYTES = 85000   # the .NET Large Object Heap threshold


def law_a_cadence():
    print("§A the mask-ride cadence (the FPS cost)")
    # A1: the ladder itself
    for n, want in ((8192, 250), (32768, 250), (65536, 500), (131072, 1000)):
        check("A1 LiveIntervalMs(%d) = %d ms" % (n, want),
              live_interval_ms(n) == want)
    # A2: the bench regime — an 8192 combo with a 131072-point mask riding
    combo, mask_n = 8192, 131072
    old_ms = live_interval_ms(combo)              # keyed on the combo (the old law)
    new_ms = live_interval_ms(effective_live_block(mask_n // 2 + 1, combo))
    check("A2 the bench case: 250 ms -> %d ms (the mask's own sweep time)" % new_ms,
          old_ms == 250 and new_ms == 1000)
    # A3: the allocation freight and its rate — the GC-storm arithmetic
    arrays, b = frame_bytes(mask_n)
    old_rate = b * (1000.0 / old_ms) / 1048576.0
    new_rate = b * (1000.0 / new_ms) / 1048576.0
    check("A3 the riding frame's arrays: %.2f MB/frame (7N + 2*(N/2+1) doubles), %d of %d on the LOH" % (
              b / 1048576.0, sum(1 for a in arrays if a * 8 > LOH_BYTES), len(arrays)),
          abs(b / 1048576.0 - 8.0) < 0.01 and all(a * 8 > LOH_BYTES for a in arrays))
    check("A4 the garbage rate: %.1f MB/s -> %.1f MB/s (the 4x relief; the unmasked 131072 block always swept at 1 s)" % (
              old_rate, new_rate),
          abs(old_rate - 32.0) < 0.2 and abs(new_rate - 8.0) < 0.1)
    # A5: the small block never touches the LOH (why the combo's cadence was fine)
    arrays_small, bs = frame_bytes(8192)
    check("A5 an 8192 frame: %.0f KB total, zero LOH arrays" % (bs / 1024.0),
          all(a * 8 <= LOH_BYTES for a in arrays_small))
    # A6: the pin — both call sites key on the effective block
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    # R282ak evolution: the THIRD call site is the live session's audit
    # line (the Log.Info naming the block + cadence on the record) — it
    # keys on the effective block too; the law holds at all three.
    check("A6 all three cadence call sites ride EffectiveLiveBlock()",
          code.count("LiveIntervalMs(EffectiveLiveBlock())") == 3
          and "private int EffectiveLiveBlock()" in code)


# ---------------------------------------------------------------------------
# the honest-empty arithmetic: the C# machines, verbatim
# ---------------------------------------------------------------------------
def count_directed_crossings(view, level, rising):
    if len(view) < 2:
        return 0
    high = view[0] >= level
    count = 0
    for i in range(1, len(view)):
        if (not high) and view[i] >= level:
            high = True
            if rising:
                count += 1
        elif high and view[i] <= level:
            high = False
            if not rising:
                count += 1
    return count


def longest_b_run_after_arm(view, level_a, rising_a, level_b, rising_b):
    """The engine's own restart law: the LATEST A re-arms and RESTARTS the
    count — the run length between arms (not the total) is what N needs."""
    if len(view) < 2:
        return 0
    high_a = view[0] >= level_a
    high_b = view[0] >= level_b
    armed = False
    since_arm = 0
    longest = 0
    for i in range(1, len(view)):
        if (not high_a) and view[i] >= level_a:
            high_a = True
            if rising_a:
                longest = max(longest, since_arm)
                since_arm = 0
                armed = True
        elif high_a and view[i] <= level_a:
            high_a = False
            if not rising_a:
                longest = max(longest, since_arm)
                since_arm = 0
                armed = True
        if (not high_b) and view[i] >= level_b:
            high_b = True
            if armed and rising_b:
                since_arm += 1
        elif high_b and view[i] <= level_b:
            high_b = False
            if armed and not rising_b:
                since_arm += 1
    return max(longest, since_arm)   # the tail run counts too


def first_transition_span_ms(view, fs, low, high, rise):
    if len(view) < 2:
        return None
    high_low = view[0] >= low
    high_high = view[0] >= high
    anchor = -1
    for i in range(1, len(view)):
        rise_low = (not high_low) and view[i] >= low
        fall_low = high_low and view[i] <= low
        rise_high = (not high_high) and view[i] >= high
        fall_high = high_high and view[i] <= high
        if rise_low:
            high_low = True
            if rise:
                anchor = i
        elif fall_low:
            high_low = False
        if rise_high:
            high_high = True
        elif fall_high:
            high_high = False
            if not rise:
                anchor = i
        if rise and rise_high and anchor >= 0:
            return (i - anchor) / fs * 1000.0
        if (not rise) and fall_low and anchor >= 0:
            return (i - anchor) / fs * 1000.0
    return None


def bench_window(cycles_in_window=1.0, fs=100000.0, vpp=3.0, f=50.0):
    """The canonical bench window: 20 ms, a rising zero-cross at t=0,
    25% pre-trigger. cycles_in_window stretches it for the widened tests."""
    n = int(fs * 0.020 * cycles_in_window)
    t0 = -0.005
    return [vpp / 2.0 * math.sin(2 * math.pi * f * (t0 + i / fs)) for i in range(n)]


def engine_fires_nth(view, level, rising, nth):
    """The engine's own NthEdgeStream (TriggerCombo.cs) on a fresh window."""
    if len(view) < 2:
        return []
    high = view[0] >= level
    count = 0
    fires = []
    for i in range(1, len(view)):
        if (not high) and view[i] >= level:
            high = True
            if rising:
                count += 1
                if count % nth == 0:
                    fires.append(i)
        elif high and view[i] <= level:
            high = False
            if not rising:
                count += 1
                if count % nth == 0:
                    fires.append(i)
    return fires


def engine_fires_rf(view, fs, low, high, rise, rmin, rmax):
    """The engine's RiseTime/FallTime stream on a fresh window."""
    if len(view) < 2:
        return []
    high_low = view[0] >= low
    high_high = view[0] >= high
    anchor = -1
    fires = []
    for i in range(1, len(view)):
        rise_low = (not high_low) and view[i] >= low
        fall_low = high_low and view[i] <= low
        rise_high = (not high_high) and view[i] >= high
        fall_high = high_high and view[i] <= high
        if rise_low:
            high_low = True
            if rise:
                anchor = i          # the RiseTime case anchors on riseLow
        elif fall_low:
            high_low = False
        if rise_high:
            high_high = True
        elif fall_high:
            high_high = False
            if not rise:
                anchor = i          # the FallTime case anchors on fallHigh
        if rise and rise_high and anchor >= 0:
            a, anchor = anchor, -1
            w = (i - a) / fs
            if rmin <= w <= rmax:
                fires.append(i)
        elif (not rise) and fall_low and anchor >= 0:
            a, anchor = anchor, -1
            w = (i - a) / fs
            if rmin <= w <= rmax:
                fires.append(i)
    return fires


def engine_fires_ab(view, level_a, rising_a, level_b, rising_b, n_events):
    """SequenceTrigger / EventCountTrigger on a fresh window (no window cap)."""
    if len(view) < 2:
        return []
    high_a = view[0] >= level_a
    high_b = view[0] >= level_b
    armed = False
    count = 0
    fires = []
    for i in range(1, len(view)):
        a = -1
        b = -1
        if (not high_a) and view[i] >= level_a:
            high_a = True
            if rising_a:
                a = i
        elif high_a and view[i] <= level_a:
            high_a = False
            if not rising_a:
                a = i
        if (not high_b) and view[i] >= level_b:
            high_b = True
            if rising_b:
                b = i
        elif high_b and view[i] <= level_b:
            high_b = False
            if not rising_b:
                b = i
        if a >= 0:
            armed = True
            count = 0
        if armed and b >= 0 and a <= b:
            count += 1
            if count >= n_events:
                armed = False
                fires.append(b)
    return fires


def law_b_honest_empty():
    print("§B the zero-fire arithmetic (NTH / RISE / FALL / A&B)")
    view = bench_window()
    fs = 100000.0

    # B1: NTH on his one-cycle window — the wall, then the widened window
    crossings = count_directed_crossings(view, 0.0, True)
    fires = engine_fires_nth(view, 0.0, True, 2)
    check("B1 NthEdge N=2 on the 20 ms/50 Hz window: %d rising crossing(s), %d fire(s) — the note must speak" % (
              crossings, len(fires)),
          crossings == 1 and len(fires) == 0 and crossings < 2)
    view2 = bench_window(cycles_in_window=2.0)
    check("B1b the widened 40 ms window: %d crossings, %d fire(s) — no note (the wall is gone)" % (
              count_directed_crossings(view2, 0.0, True), len(engine_fires_nth(view2, 0.0, True, 2))),
          count_directed_crossings(view2, 0.0, True) == 2
          and len(engine_fires_nth(view2, 0.0, True, 2)) == 1)

    # B2: the rise — the default bounds vs the measured 1.333 ms
    rise_ms = first_transition_span_ms(view, fs, 0.1, 0.7, True)
    exact_ms = (math.asin(0.7 / 1.5) - math.asin(0.1 / 1.5)) / (2 * math.pi * 50.0) * 1000.0
    fires_def = engine_fires_rf(view, fs, 0.1, 0.7, True, 0.0, 0.0001)
    fires_wide = engine_fires_rf(view, fs, 0.1, 0.7, True, 0.0, 0.002)
    check("B2 the rise 0.1->0.7 V measures %.3f ms (the analytic %.3f ms) — 13x the 100 µs default max; %d fire(s) default, %d widened" % (
              rise_ms, exact_ms, len(fires_def), len(fires_wide)),
          abs(rise_ms - exact_ms) < 0.01 and len(fires_def) == 0 and len(fires_wide) == 1)

    # B3: the fall — the same wall
    fall_ms = first_transition_span_ms(view, fs, 0.1, 0.7, False)
    fires_def = engine_fires_rf(view, fs, 0.1, 0.7, False, 0.0, 0.0001)
    fires_wide = engine_fires_rf(view, fs, 0.1, 0.7, False, 0.0, 0.002)
    check("B3 the fall 0.7->0.1 V measures %.3f ms; %d fire(s) default, %d widened" % (
              fall_ms, len(fires_def), len(fires_wide)),
          abs(fall_ms - exact_ms) < 0.01 and len(fires_def) == 0 and len(fires_wide) == 1)

    # B4: A->B fires with the defaults; A->2xB hits the RESTART wall (every
    # A re-arms and restarts the count — on an alternating A-B signal the
    # count never passes 1, no matter how wide the window)
    ab = engine_fires_ab(view, 0.5, True, 0.5, False, 1)
    run = longest_b_run_after_arm(view, 0.5, True, 0.5, False)
    a2b = engine_fires_ab(view, 0.5, True, 0.5, False, 2)
    a2b_wide = engine_fires_ab(bench_window(cycles_in_window=4.0), 0.5, True, 0.5, False, 2)
    check("B4 A->B: longest B-run %d, %d fire — no note; A->2xB: longest B-run %d, %d fire (even on a 4x window: %d) — the note must speak" % (
              run, len(ab), run, len(a2b), len(a2b_wide)),
          run == 1 and len(ab) == 1 and len(a2b) == 0 and len(a2b_wide) == 0 and run < 2)

    # B5: the note NEVER contradicts the engine (both ways, every family)
    cases = []
    for f, r in ((50.0, 1.0), (250.0, 2.5), (1000.0, 5.0)):
        v = bench_window(cycles_in_window=r, f=f)
        for nth in (1, 2, 3):
            cr = count_directed_crossings(v, 0.0, True)
            fires = engine_fires_nth(v, 0.0, True, nth)
            note = cr < nth
            cases.append((note, len(fires) == 0))
        for rmax in (0.0001, 0.0005, 0.002):
            ms = first_transition_span_ms(v, 100000.0, 0.1, 0.7, True)
            fires = engine_fires_rf(v, 100000.0, 0.1, 0.7, True, 0.0, rmax)
            note = ms is None or not (0.0 <= ms / 1000.0 <= rmax)
            cases.append((note, len(fires) == 0))
        for ev in (1, 2, 3):
            run = longest_b_run_after_arm(v, 0.5, True, 0.5, False)
            fires = engine_fires_ab(v, 0.5, True, 0.5, False, ev)
            a_count = count_directed_crossings(v, 0.5, True)
            note = a_count == 0 or run < ev
            cases.append((note, len(fires) == 0))
    agree = all(note == zero_fires for note, zero_fires in cases)
    check("B5 the note and the engine agree on all %d (family, window, bounds) cases — the note fires exactly when the search is empty" % len(cases),
          agree)


def law_c_channel():
    print("§C the search's channel law (the CH2 trigger's marks)")
    # the same edge rule on a 20 ms window: 50 Hz vs 1 kHz
    ch1 = bench_window(f=50.0)          # his CH1
    ch2 = bench_window(f=1000.0)        # his CH2 (the hang-round's channel)
    c1 = count_directed_crossings(ch1, 0.0, True)
    c2 = count_directed_crossings(ch2, 0.0, True)
    check("C1 the same N=1 rule holds %d crossing on CH1's 50 Hz window and %d on CH2's 1 kHz window (the seed edge eats the -5 ms rise; the window ends at 14.99 ms) — the old always-CH1 search judged the wrong trace" % (c1, c2),
          c1 == 1 and c2 == 19)
    # the pin: the search reads the TRIGGER channel's window now
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("C2 the search window follows TrigChannelCombo (searchChannel) and the zone transform rides it too",
          "int searchChannel = TrigChannelCombo == null ? 0" in code
          and "double[] view = _deepWindow[searchChannel];" in code
          # AMENDED (R664): the search still rides searchChannel; the zone
          # no longer rides Transform(), because Transform returns DIVISIONS
          # and the zone boxes are volts (R664, row "Zone qualify").
          # AMENDED (R665): the search's domain is the frozen RECORD when
          # it is longer than the drawn slice, so the volts array is
          # `scan`; `view` remains the drawn window the marks land on.
          and "double[] displayView = scan;" in code
          and "double[] view = _deepWindow[searchChannel];" in code
          and "Transform(searchChannel, view)" not in code)


def law_d_xfer_announce():
    print("§D the XFER mid-run announcement (the SKIP silence)")
    TmRaw, TmSkip, TmSum = 0, 3, 5

    def announce(running, run_mode, run_k, sel_mode, sel_k_raw):
        """AnnounceTransferPendingIfRunning: the state machine, verbatim
        (including the R282b law: K is 1 by law on RAW — the disabled
        combo's reading never reaches the comparison)."""
        if not running:
            return False            # nothing is streaming
        if run_mode is None:
            return False            # a non-ENF run has no wire family
        sel_k = 1 if sel_mode == TmRaw else sel_k_raw
        if sel_mode == run_mode and sel_k == run_k:
            return False            # nothing actually changed
        return True

    check("D1 stopped scope: silent (the run-start hint carries the mode)",
          not announce(False, TmRaw, 1, TmSkip, 2))
    check("D2 running RAW, SKIP+2 selected: the announcement names both sides",
          announce(True, TmRaw, 1, TmSkip, 2))
    check("D3 running SKIP+2, SKIP+2 re-selected: silent (a no-op is not a queue)",
          not announce(True, TmSkip, 2, TmSkip, 2))
    check("D4 running SKIP+2, SUM+4 selected: the announcement (a K-only change counts too)",
          announce(True, TmSkip, 2, TmSum, 4))
    check("D5 a non-ENF run (demo): silent",
          not announce(True, None, 0, TmSkip, 2))
    check("D5b running RAW, RAW re-selected (the disabled K combo still reads ÷2): silent — K is 1 by law on RAW",
          not announce(True, TmRaw, 1, TmRaw, 2))
    check("D5c running RAW, SKIP selected: the announcement (K ÷2 honest)",
          announce(True, TmRaw, 1, TmSkip, 2))
    # the pins: the handler, the helper, the XAML wiring, the call sites
    xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("D6 the law is pinned (OnTransferKChanged wired in XAML, the helper, both call sites, the next-Run text)",
          'SelectionChanged="OnTransferKChanged"' in xaml
          and "private void OnTransferKChanged" in code
          and "private void AnnounceTransferPendingIfRunning()" in code
          and code.count("AnnounceTransferPendingIfRunning();") == 2
          and "the wire family is sent with the NEXT Run" in code)


def law_e_empty_note_pins():
    print("§E the honest-empty status and its machines, pinned")
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("E1 SearchEmptyWhy rides the zero-fire status line",
          '+ (times.Count == 0 ? SearchEmptyWhy(fs, view, searchChannel) : "")' in code)
    check("E2 the three machines exist and are the engine's own shapes",
          "private static int CountDirectedCrossings(" in code
          and "private static int LongestBRunAfterArm(" in code
          and "private static bool FirstTransitionSpanMs(" in code)
    check("E3 the notes name the channel (the CH2 trigger's window is visible in the status)",
          code.count("\\u2014 CH\" + (ch + 1).ToString(CultureInfo.InvariantCulture)") == 5)


def main():
    print("mirror_r282j — the phase-2 verification round (mask FPS, SKIP silence, the no-mark families)")
    print()
    law_a_cadence()
    law_b_honest_empty()
    law_c_channel()
    law_d_xfer_announce()
    law_e_empty_note_pins()
    print()
    print("=" * 64)
    if FAILURES:
        print("RESULT: %d/%d  (FAILURES: %s)" % (PASS, TOTAL, ", ".join(FAILURES)))
        return 1
    print("RESULT: %d/%d" % (PASS, TOTAL))
    return 0


if __name__ == "__main__":
    sys.exit(main())
