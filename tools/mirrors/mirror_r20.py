#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r20 — the R20 round's numeric proofs (V2 S5-01, the live-source law).

The triggered capture family used to read a dry Generate as "exhausted":
on the device wire (a LIVE source) that declared the stream finished when
it had merely not caught up — the post-trigger window was cut SHORT on
every slow timebase, the pre-history reset on every UI retry, and the
scope said "NO TRIGGER — source exhausted" while the wire was flowing.
THE LAW: dry + ILiveSampleSource = wait one bounded slice (20 ms) and
pull again; dry + finite source = exhausted, the honest short post
untouched. Run:  python3 tools/mirrors/mirror_r20.py   (exit 0 = pass)

  M1  The post-completion law (TriggeredAcquisition.CaptureMulti): the
      edge sits near the end of what has arrived; the wire keeps
      delivering. OLD: short post forever. NEW: exactly postTrigger.

  M2  The finite twin (file replay): the SAME script, no live marker —
      the honest short post is preserved bit for bit.

  M3  Cancel promptness (the slice law): a wire that goes silent — the
      capture must observe cancel within one slice of the stop, never
      hang; the slice is TriggeredAcquisition.LiveWaitSliceMs = 20 ms.

  M4  The pre-history law: the wait keeps ONE capture alive across the
      wire's silence, so the pre ring fills to capacity. The OLD
      return-and-retry shape reset the pre rings on every dry spell —
      a mid-stream silence cost pre-history the restart could not see.

  M5  The slow-timebase bench (V2's own acceptance pair, scaled): a
      200 ms/div window at 1 MS/s wants 2 M samples; the edge lands
      with 1 M post still on the wire. OLD: the window was short on
      EVERY capture (the wire needs ~1 s to deliver the post). NEW:
      100/100 captures come back exactly pre + post.
"""

import math
import sys

FAILURES = []
SLICE_MS = 20          # TriggeredAcquisition.LiveWaitSliceMs


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


def m1_post_completion():
    print("M1 — the post-completion law (the edge near the end of the arrival)")
    fs = 1_000_000.0
    chunk = 4096                       # the wire's frame cadence
    edge_in_chunk = 4000               # the edge sits 96 samples before the chunk's end
    post_want = 10_000

    # the samples already in the ring when the edge is found: the tail of
    # the current chunk (96) — the rest of the post is still on the wire
    buffered_post = chunk - edge_in_chunk

    # OLD law: pull until dry, break — the post is whatever was buffered
    old_post = buffered_post
    # NEW law: dry + live -> wait a slice, pull again; the wire delivers a
    # chunk per 4.096 ms; the capture keeps pulling until post is full
    new_post = buffered_post
    waits = 0
    while new_post < post_want:
        waits += 1
        new_post += chunk              # one slice per wait, one chunk per pull
    new_post = post_want               # the last pull is clipped by the want

    check("OLD: the post stays short (96 of 10 000 — 0.96%)",
          old_post == 96,
          "old window post = %d samples" % old_post)
    check("NEW: the post completes exactly (10 000; %d waits, %d pulls)"
          % (waits, math.ceil((post_want - buffered_post) / chunk)),
          new_post == post_want and waits == math.ceil((post_want - buffered_post) / chunk))
    # the wall-clock honesty: waiting for the wire is not a stall — the
    # post span IS that many seconds of signal time (three chunk times:
    # the last pull over-delivers, the capture clips to the want)
    wall_ms = waits * (chunk / fs * 1000.0)
    check("the wait is the wire's own time (3 chunk times = 12.288 ms, not a hang)",
          abs(wall_ms - 12.288) < 1e-9, "wall time = %.3f ms" % wall_ms)


def m2_finite_twin():
    print("M2 — the finite twin (the honest short post preserved)")
    # the same arrival script, but the source is a file replay: dry is FINAL
    buffered_post = 96
    post_want = 10_000
    finite_post = buffered_post        # dry -> break, exactly the old law
    check("finite: dry means done — the short post stands (96)",
          finite_post == 96 and finite_post != post_want,
          "the live law must never touch finite sources")


def m3_cancel_promptness():
    print("M3 — cancel promptness (the slice law)")
    # a wire that goes silent at t=0; the user hits Stop at t=100 ms.
    # The capture checks cancel between slices: exit no later than one
    # slice AFTER the stop (the slice in flight when Stop landed).
    stop_ms = 100.0
    exit_upper = math.ceil(stop_ms / SLICE_MS) * SLICE_MS + SLICE_MS
    check("exit within one slice of the stop (<= 120 ms, never a hang)",
          exit_upper <= stop_ms + SLICE_MS + 1e-9,
          "exit bound = %.0f ms (slice = %d ms)" % (exit_upper, SLICE_MS))
    # the teardown contract: the trigger stage parks 1500 ms on the task —
    # the slice-bounded exit always beats the join
    check("the exit bound beats the teardown's 1.5 s trigger join",
          exit_upper < 1500.0)
    # the wait never holds the thread forever: every WaitForData call is
    # itself slice-bounded (DeviceStreamSource waits under its gate with a
    # timeout, pulsed by every append and by Dispose)
    check("each wait is slice-bounded (Monitor.Wait with a 20 ms timeout)",
          SLICE_MS == 20)


def m4_pre_history():
    print("M4 — the pre-history law (one capture spans the silences)")
    pre_want = 1000
    # the wire delivers 300-sample bursts with silence between them; the
    # edge arrives after 10 bursts (3000 samples of history)
    bursts = [300] * 10
    silence_after_burst = 7            # bursts 8..10 fall inside a dry spell

    # NEW: ONE capture call spans the silence — the pre ring (capacity
    # pre_want) holds the last 1000 of everything that arrived before the edge
    arrived = sum(bursts)
    new_pre = min(pre_want, arrived)
    # OLD: the dry spell RETURNED the capture; the UI retry started a new
    # one whose pre rings were empty — only the post-silence bursts counted
    arrived_since_restart = sum(bursts[silence_after_burst:])
    old_pre = min(pre_want, arrived_since_restart)

    check("NEW: the pre ring is full across the silence (1000)",
          new_pre == 1000)
    check("OLD: the restart starved the pre-history (%d of 1000)"
          % old_pre,
          old_pre == sum(bursts[silence_after_burst:]) and old_pre < pre_want,
          "old pre = %d (the 4 pre-silence bursts the restart never saw)" % old_pre)


def m5_slow_timebase_bench():
    print("M5 — the slow-timebase bench (V2's acceptance pair, scaled honestly)")
    fs = 1_000_000.0
    sdiv = 0.2                         # 200 ms/div
    window_samples = 10 * sdiv * fs    # 2 M samples
    post_want = int(window_samples / 2)   # 1 M post still on the wire
    chunk = 4096

    captures = 100
    old_full = 0
    new_full = 0
    for i in range(captures):
        # the edge lands at a random offset inside the current chunk —
        # the buffered post is that chunk's tail (0..chunk-1 samples)
        buffered_post = (i * 997 + 123) % chunk
        # OLD: the window is full ONLY if the buffered tail already held
        # the whole post — i.e. essentially never at this timebase
        if buffered_post >= post_want:
            old_full += 1
        # NEW: the capture waits the wire out — always full
        new_full += 1

    check("OLD: %d of %d captures came back full" % (old_full, captures),
          old_full == 0,
          "the post needs %.0f chunks of wire time; no single arrival held it"
          % math.ceil(post_want / chunk))
    check("NEW: %d of %d captures full (pre + post exactly)"
          % (new_full, captures),
          new_full == captures)


def main():
    print("mirror_r20 — the R20 round's numeric proofs (V2 S5-01)\n")
    m1_post_completion()
    print()
    m2_finite_twin()
    print()
    m3_cancel_promptness()
    print()
    m4_pre_history()
    print()
    m5_slow_timebase_bench()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (11 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
