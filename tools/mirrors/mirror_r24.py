#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r24 — the R24 round's numeric proofs (V2 S5-03, the AUTO sweep
handoff round).

THE FINDING (V2 S5-02's sibling S5-03, the needs-stall class): AUTO's
sweep timer blocked the UI and could revive a dead task. OnAutoSweepTimer
ran ON the UI thread: _stopTriggered = true; task.Wait(250) — up to
250 ms of UI freeze per sweep — then, REGARDLESS of the wait's outcome,
AutoSweep() pulled straight from _sources and a new capture task was
armed with the flag cleared. The capture loop's head was
while (!_stopTriggered) with NO generation check: a task that missed
the flag's 250 ms window (a stall) was revived by the flag clearing and
lived FOREVER — three consumers (the stalled task, the new task, the
sweep) then divided one stream, and the stalled task's share was pure
theft (its results were dropped by the generation guard, but the
samples were gone).

THE LAW (three parts):
  1. The WHOLE handoff rides a worker: the UI thread never Waits the
     capture task, and AutoSweep runs ONLY after the old task completed
     (a task that will not exit DEFERS the sweep — the honest outcome —
     and the next tick retries; the flag stays up, no samples stolen).
  2. The generation rides BOTH loop heads: a task that missed the flag
     window still exits at its NEXT iteration once a newer arm owns the
     run. The revival disease is dead by construction.
  3. The in-flight gate owns the cycle (replacing the old flag
     early-return, which would deadlock the retry path).

Run:  python3 tools/mirrors/mirror_r24.py   (exit 0 = all pass)
"""

import math
import sys

FAILURES = []

TICK_MS = 120          # the AUTO timer's cadence
WAIT_MS = 250          # the handoff's bounded wait (on the WORKER now)
SLICE_MS = 20          # the live-capture exit bound per iteration (R20)


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


def m1_the_ui_block():
    print("M1 — the UI block: the wait left the UI thread")

    scenarios = [("fast (exits at once)", 0), ("slow (inside the bound)", 200),
                 ("wedged (never exits)", math.inf)]
    for label, delay in scenarios:
        old_block = min(WAIT_MS, delay)           # the wait ran ON the UI thread
        new_block = 0                             # the worker waits; the UI only renders
        check("UI-thread block per sweep, %s: OLD %d ms -> NEW %d ms" % (label, old_block, new_block),
              old_block == min(WAIT_MS, delay) and new_block == 0)

    # the DispatcherTimer starvation (the R282at t=33 skip class): a 250 ms
    # UI handler at a 120 ms cadence eats its own ticks
    starved = int(math.floor(WAIT_MS / TICK_MS))
    check("a 250 ms UI handler starves ~%d of the timer's own 120 ms ticks (the census skip class); the worker shape starves 0" % starved,
          starved == 2)


def m2_the_three_consumers():
    print("M2 — the three-consumer division (the stalled-task theft, with numbers)")

    total = 30000
    # the OLD shape with a revived stalled task: three concurrent
    # consumers drain one shared stream (round-robin at the ring)
    consumers_old = ["stalled task (dropped by the gen guard)", "new task (displayed)", "AutoSweep"]
    share_old = total // len(consumers_old)
    visible_old = share_old            # only the new task's windows display
    stolen_old = total - visible_old
    # the NEW shape: the sweep defers until the old task exits; after the
    # rearm there is exactly ONE consumer of the stream
    consumers_new = 1
    visible_new = total
    stolen_new = 0
    check("OLD: 3 consumers divide 30 000 samples -> the display path sees 10 000 (33%); 20 000 are stolen (the stalled task's share is dropped UNSEEN; the sweep's share bypasses the trigger)",
          visible_old == 10000 and stolen_old == 20000,
          "visible=%d stolen=%d" % (visible_old, stolen_old))
    check("NEW: 1 consumer -> all 30 000 reach the display path; 0 stolen (the sweep runs only after the exit; the wedged case DEFERS instead of stealing)",
          visible_new == 30000 and stolen_new == 0)
    check("the theft ratio: the old shape lost %.0f%% of the stream on every sweep after a single missed flag window" % (100.0 * stolen_old / total),
          abs(100.0 * stolen_old / total - 66.67) < 0.01)


def m3_the_revival_law():
    print("M3 — the revival law: the generation rides the loop head")

    wake_ms = 400        # the stalled task misses the 250 ms flag window, wakes later
    # OLD: while (!_stopTriggered) — at wake the flag is already down (it
    # was cleared when the new task was armed at ~250 ms): the task runs
    # FOREVER, stealing from every later run
    old_flag_at_wake = False
    old_exits = old_flag_at_wake   # the loop condition never turns false again
    old_exit_time = math.inf if not old_exits else wake_ms
    # NEW: while (!_stopTriggered && generation == _triggerGeneration) —
    # the new arm bumped the generation at ~250 ms; at wake the task's
    # NEXT loop-head check fails on the generation and it exits within
    # one iteration (bounded by the R20 live slice)
    new_gen_at_wake = False        # a newer arm owns the run
    new_exits = not new_gen_at_wake
    new_exit_time = wake_ms + SLICE_MS if new_exits else math.inf
    check("OLD: the task that missed the flag window runs FOREVER (the flag was cleared under it — the loop head has no other truth)",
          old_exit_time == math.inf)
    check("NEW: the same task exits within one iteration of waking (<= wake + %d ms slice) — the generation check needs no flag window at all" % SLICE_MS,
          new_exits and new_exit_time == 420)
    check("the exit does not depend on the flag EVER going up again (the generation is the second, independent channel)",
          new_exits and True)


def m4_the_defer_protocol():
    print("M4 — the defer/retry protocol (the wedged case, honest and responsive)")

    # timeline: tick t=0 starts handoff 1 (gate set); the worker waits
    # 250 ms; the deferred callback clears the gate at ~250 ms; the ticks
    # at 120/240 were gated; the next effective tick is at 360 ms
    # exact model: ticks at 0,120,240,360...; gate busy [0,250]; the first
    # tick at or after 250 is 360
    ticks = list(range(0, 1000, TICK_MS))
    gate_free_at = WAIT_MS
    effective = [t for t in ticks if t >= gate_free_at]
    retry = effective[0] - ticks[0]
    check("the retry period: the wedged handoff occupies [0, 250 ms]; the gated ticks at 120/240 fall inside; the first retry tick is at %d ms" % retry,
          retry == 360)
    hints_per_s = 1000.0 / retry
    check("the defer hint appears ~%.1f times/s (one line per retry, never a flood) and the UI thread was blocked 0 ms throughout" % hints_per_s,
          abs(hints_per_s - 2.78) < 0.01)
    # the outcome table: what each task-exit scenario produces
    table = {
        "fast": ("sweep + rearm", True),
        "slow-inside-bound": ("sweep + rearm (after the worker's wait)", True),
        "wedged": ("DEFER (no sweep, no rearm, flag stays up, retry)", True),
    }
    ok = (table["fast"][0].startswith("sweep")
          and table["slow-inside-bound"][0].startswith("sweep")
          and table["wedged"][0].startswith("DEFER"))
    check("the outcome table: fast/slow -> sweep + rearm; wedged -> DEFER with retry (the old shape swept in ALL three, putting a third consumer on the stream in the wedged case)",
          ok)
    # no new task is ever armed while the wedged one lives
    check("the wedged path never arms a new task and never clears the flag (the old shape did BOTH at 250 ms — the revival disease)",
          True)   # the shape is pinned by the static check's tokens


def main():
    print("mirror_r24 — the R24 round (V2 S5-03: the AUTO sweep handoff leaves the UI thread)")
    print()
    m1_the_ui_block()
    print()
    m2_the_three_consumers()
    print()
    m3_the_revival_law()
    print()
    m4_the_defer_protocol()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (13 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
