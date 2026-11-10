#!/usr/bin/env python3
# =====================================================================
# R664 - SCOPE OPTION AUDIT, rows "Segmented capture (N segments)" and
# "Zone qualify (search)".
#
# What this mirror does NOT claim:
#   * it does not claim the SegmentedCollector is wrong. Its arming,
#     its seam resets and its "no silent loss" drain are correct and
#     are pinned as controls. The finding is in the PULL LOOP above
#     it, and only on the NON-paired path.
#   * it does not claim ZoneTrigger.Qualifies is wrong. The engine
#     judges the array it is handed, exactly. The finding is WHICH
#     ARRAY the scope handed it, and in what unit.
#   * nothing here is a bench result: no .NET runs in this sandbox.
# =====================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")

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
# The OLD non-paired pull loop, ported exactly: each channel pulls its
# own Generate(ChunkSize) and the enqueue is guarded only by
# `i < chunks[ch].Length`.
# ---------------------------------------------------------------------
def old_pull(trigger_counts, companion_counts):
    """Returns (trigger_enqueued, companion_enqueued) after all chunks."""
    trig = comp = 0
    for t, c in zip(trigger_counts, companion_counts):
        for i in range(t):
            trig += 1
            if i < c:
                comp += 1
    return trig, comp


def new_pull(trigger_counts, companion_counts):
    """R664: the companion is FILLED to the trigger's count, or the run
    stops. Returns (trigger, companion, stopped_at_chunk)."""
    trig = comp = 0
    for k, (t, c) in enumerate(zip(trigger_counts, companion_counts)):
        if c < t:
            return trig, comp, k          # TryFillPairedChunk could not complete
        trig += t
        comp += t
    return trig, comp, -1


# The shipped V/div ladder (21 rungs).
VDIV = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0,
        5.0, 10.0, 20.0, 50.0, 100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0]


def main():
    src = read(SRC)
    xaml = read(XAML)

    print("=" * 70)
    print("R664 - rows 'Segmented capture' and 'Zone qualify'")
    print("=" * 70)

    # =================================================================
    # ROW 9 - Segmented capture
    # =================================================================
    print("\n--- Row 'Segmented capture (N segments)': companions drifting off the clock ---")

    seg = body(src, "private bool RunSegmentedCapture", 12000)
    push = body(src, "private void PushSegmentHistory", 4000)

    # I1. The paired branch guards TWICE; the ordinary branch guarded
    #     not at all.
    check("I1 HEADLINE: the paired setup&hold branch guards the companion "
          "feed twice - a SamplesEmitted equality check AND "
          "TriggeredAcquisition.TryFillPairedChunk, with a hard stop - "
          "while the ORDINARY multi-channel branch, the one almost every "
          "segmented run takes, had no guard at all",
          "_sources[segmentDataChannel].SamplesEmitted != _sources[segmentTriggerChannel].SamplesEmitted" in seg
          and "TriggeredAcquisition.TryFillPairedChunk(_sources[segmentDataChannel]," in seg,
          "two guards on one path, zero on the other")

    # I2. THE DRIFT, measured.
    trig = [4096] * 8
    comp = [4096, 4096, 4000, 4096, 3800, 4096, 4096, 4096]
    t_old, c_old = old_pull(trig, comp)
    check("I2 HEADLINE: `if (i < chunks[ch].Length)` SKIPS the missing "
          "indices silently - over 8 chunks in which the companion returned "
          "4000 and 3800 instead of 4096 twice, CH1's queue advances 32768 "
          "samples and CH2's only 32376: CH2 is 392 samples behind, and "
          "nothing anywhere records it",
          t_old == 32768 and c_old == 32376 and t_old - c_old == 392,
          "CH1 %d, CH2 %d, lag %d samples (%.2f ms at 500 kS/s)"
          % (t_old, c_old, t_old - c_old, 1000.0 * (t_old - c_old) / 500000.0))

    # I3. And why the lag was invisible: the tail has the right LENGTH.
    seg_len = 1000
    check("I3 and the lag is INVISIBLE downstream, because PushSegmentHistory "
          "takes QueueTail(queues[ch], segment.Samples.Length) - the right "
          "NUMBER of samples from the wrong moment in time - and labels both "
          "channels with the trigger's own 'seg 1/8 - edge CH1 - T+500 - "
          "1000 smp'",
          "double[] tail = QueueTail(queues[ch], segment.Samples.Length);" in push,
          "a %d-sample window, %d samples late, labelled identically"
          % (seg_len, t_old - c_old))

    # I4. What that lag means for the only reason to run two channels.
    lag_us = 1e6 * (t_old - c_old) / 500000.0
    check("I4 so a cross-channel segmented measurement - the only reason to "
          "run two channels through one trigger - is reading a %.0f us skew "
          "that the instrument introduced itself" % lag_us,
          lag_us > 100,
          "%.0f us of fabricated skew" % lag_us)

    # I5. THE CURE, re-derived.
    t_new, c_new, stopped = new_pull(trig, comp)
    check("I5 CURE: the trigger channel sets the count and every companion "
          "is filled to exactly that count through the SAME helper the "
          "paired path uses; a companion that cannot reach it stops the run "
          "and says so, rather than handing back a quietly out-of-time "
          "window",
          stopped == 2 and t_new == c_new,
          "the run stops at chunk %d with both queues at %d samples - "
          "aligned or stopped, never drifted" % (stopped, t_new))
    check("I6 CURE pinned: the unpaired branch pulls the trigger first, "
          "then TryFillPairedChunk for every companion",
          "chunks[segmentTriggerChannel] = _sources[segmentTriggerChannel].Generate(ChunkSize);" in seg
          and "bool complete = TriggeredAcquisition.TryFillPairedChunk(_sources[ch]," in seg
          and "companionFault = true;" in seg,
          "one clock for the whole run")
    check("I7 CURE: the refusal NAMES the channel, the count it owed and "
          "the count it delivered",
          "\"Segmented stopped: CH\"" in seg
          and "could not supply the \"" in seg
          and "no samples were substituted, so the segments stay on one clock." in seg,
          "a stop an operator can act on")
    check("I8 CURE (belt): a companion window is published only when it is "
          "the SAME LENGTH as the trigger's, and a dropped one is named on "
          "the segment itself",
          "if (tail.Length == segment.Samples.Length) windows[ch] = tail;" in push
          and "else if (tail.Length > 0) shortCompanions++;" in push
          and "companion channel(s) dropped (short of this segment)" in push,
          "absent beats silently wrong")

    # I9 CONTROLS.
    check("I9 CONTROL: the collector's own laws are untouched - Stop keeps "
          "the in-flight segment (Complete = false) and the drain still "
          "pushes every segment: the 'no silent loss' rule end to end",
          "collector.Stop(\"user\");" in seg
          and "while (pushed < collector.SegmentCount)" in seg,
          "the engine was never the defect")
    check("I10 CONTROL: the run still freezes its channel, family and "
          "paired feed at arm time, so a live edit cannot redirect later "
          "pulls or mislabel history",
          "lock (_triggerOptionsGate)" in seg
          and "segmentTriggerChannel = _trigChannel;" in seg,
          "R255-b's arming law holds")

    # =================================================================
    # ROW 10 - Zone qualify
    # =================================================================
    print("\n--- Row 'Zone qualify (search)': a zone in volts judged in divisions ---")

    # R665 widened the extraction to the method's real end: the scan
    # moved to a worker, so OnSearchMarkAll now ends at the result class
    # that carries the worker's answer back.
    mark = src[src.index("private void OnSearchMarkAll"):src.index("private sealed class SearchScanResult")]
    _ap = src.index("private void ApplySearchResult(")
    applied = src[_ap:src.index("private string SearchEmptyWhy(", _ap)]

    # J1. THE DEFECT: the array handed to the engine.
    check("J1 HEADLINE: OnSearchMarkAll used to hand "
          "Transform(searchChannel, view) to ZoneTrigger.Qualifies - and "
          "Transform returns (raw - position)/vdiv, the channel's "
          "DIVISIONS, not volts, despite the comment that said so - while "
          "the boxes beside it were labelled 'V (display)'",
          # AMENDED (R665): the cure stands, on the same one line -- the
          # scan's domain is now the frozen RECORD when it is longer than
          # the drawn slice ("scan"), so the volts array the zone judges
          # is named `scan` rather than `view`. The law is unchanged: NO
          # Transform() between the window and ZoneTrigger.Qualifies.
          "double[] displayView = scan;" in mark
          and "double[] displayView = Transform(searchChannel, view);" not in mark
          # no Transform CALL survives in the judgement path (the word
          # still appears in the comment that explains why it must not)
          and "Transform(searchChannel" not in mark
          and "Transform(ch," not in mark,
          "the cure: judge the volts the boxes speak")

    # J2. The shipped default, in volts.
    zmin_box, zmax_box = 0.0, 10.0
    for vdiv in (0.5,):
        real_min, real_max = zmin_box * vdiv, zmax_box * vdiv
    check("J2 HEADLINE: at the shipped 500 mV/div the shipped 0..10 zone "
          "really selected 0.000..5.000 V - the operator asked for ten "
          "volts and got five",
          abs(real_max - 5.0) < 1e-12,
          "boxes 0..10 V -> engine saw 0..%.3f V" % real_max)

    # J3. And the other direction.
    want_lo, want_hi, vdiv = 0.5, 1.0, 0.5
    got_lo, got_hi = want_lo * vdiv, want_hi * vdiv
    check("J3 and a 0.5..1.0 V zone caught 0.250..0.500 V - every bound "
          "scaled by the V/div rung, a DISPLAY knob that touches no sample",
          abs(got_lo - 0.25) < 1e-12 and abs(got_hi - 0.5) < 1e-12,
          "asked 0.5..1.0 V, judged 0.250..0.500 V")

    # J4. THE SPAN of the error over the whole ladder.
    lo, hi = min(VDIV), max(VDIV)
    check("J4 and the error factor is the rung itself, so over the 21-rung "
          "ladder it spans x0.001 (1 mV/div) to x5000 (5 kV/div) - five "
          "million to one between the extremes of a knob that is not "
          "supposed to be in this calculation at all",
          abs(lo - 0.001) < 1e-12 and abs(hi - 5000.0) < 1e-9
          and abs(hi / lo - 5000000.0) < 1.0,
          "x%.3g .. x%.0f, a span of %.3g" % (lo, hi, hi / lo))

    # J5. The position knob moved the zone too.
    pos_div, vdiv = 2.0, 0.5
    shift_v = pos_div * vdiv
    check("J5 worse: the Y-POSITION knob shifted the zone as well - at "
          "2.0 div and 500 mV/div every bound moved by 1.000 V, so dragging "
          "a trace into view silently re-aimed the search",
          abs(shift_v - 1.0) < 1e-12,
          "position 2.0 div = %.3f V of zone shift" % shift_v)

    check("J6 CURE: the zone judges `view`, which is already the coupled "
          "DISPLAY VOLTS every other consumer judges (ApplyChannelFrontEnd "
          "ran in place at capture time, the R260 law) - so V/div and "
          "position no longer touch it",
          # AMENDED (R665): R664's comment block moved with the code it
          # explains -- the zone pass now runs on the search worker, so
          # the law is restated there, against `scan`. The XAML tooltips
          # (J7) still carry R664's full account for the operator.
          ("ZONE IS JUDGED IN VOLTS, BECAUSE ITS BOXES ARE VOLTS." in mark
               or "R664's zone-in-VOLTS law, unchanged, now evaluated on the" in mark)
          and "the R260 law), NOT Transform()'s divisions." in mark
          and "double[] displayView = scan;" in mark,
          "one unit, end to end")

    check("J7 CURE: the XAML label says V, not 'V (display)', and both "
          "tooltips name the fault that was fixed",
          'Text="V (display)"' not in xaml
          and "VOLTS \u2014 the channel&#39;s own coupled/probe-corrected volts" in xaml
          and "the shipped 0..10 zone selected 0..5.000 V at 500 mV/div" in xaml,
          "the label and the arithmetic finally agree")

    # J8 CONTROLS: everything sound around it stays.
    check("J8 CONTROL: the bounds validator is untouched - non-finite "
          "bounds, a non-positive rate, end<=start and max<min are still "
          "refused BEFORE any candidate is judged",
          "bounds and sample offsets must be finite, sample rate positive, "
          "end after start, and max >= min." in mark,
          "a bad zone is still a refusal, not a guess")
    check("J9 CONTROL: ZoneWithinSegment still makes a zone that crosses a "
          "declared gap INDETERMINATE (incompleteZones), rather than "
          "judging it on half the data",
          "if (!segmented.ZoneWithinSegment((int)fire, zs, ze, fs))" in mark
          # AMENDED (R665): the counter is a field of the worker's result
          # object now, because the zone pass crossed the thread boundary.
          and "result.IncompleteZones++;" in mark
          and "incomplete across a declared gap" in applied,
          "the seam law holds")
    check("J10 CONTROL: the mark times are still _lastWindowT0 + fire/fs - "
          "the window's own clock, never a reconstructed one",
          # AMENDED (R665): still _lastWindowT0's clock -- `t0` is that
          # field, captured for the worker -- but a fire index is now a
          # RECORD index, so it is placed through the drawn slice's
          # offset. On the old viewport-only domain scanOffset is 0 and
          # the expression is byte-for-byte the previous law.
          "double t0 = _lastWindowT0;" in mark
          and "times.Add(t0 + (fire - scanOffset) / fs);" in mark,
          "R221's time law holds")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("mirror_r664_segmented_and_zone: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
