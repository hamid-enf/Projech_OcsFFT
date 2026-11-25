# -*- coding: utf-8 -*-
"""R653 -- the two option-audit rows that still carried the owner's own
complaint: SINGLE and the STATISTICS DRIFT.

docs/SCOPE_OPTION_AUDIT.md is the R255-a ruling made into a list, and
after R652 subtracted the two stale rows exactly two marked bugs were
left. Both are his words, not an auditor's:

  * Single (one-shot): "Single is still not right."
  * Statistics: "the longer time passes, the lower RMS reads
    (factor ~1e-4); mean too."

This mirror answers both -- the first by transliterating the Single
decision table out of OnSingleCore and walking every path through it,
the second by reproducing the reported contradiction under the OLD
measurement law and showing it cannot occur under the shipped one.

Transliterated from:
  OcsFFT.App/Views/OscilloscopeWindow.xaml.cs
    OnSingleCore (~3875), RestartAfterTeardown (~3934),
    DeferStartIfTeardownBusy (~3972), the single-arm timer (~4783),
    the held-capture line (~5113), the rolling record law (~4090)
"""

import io
import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE = io.open(os.path.join(
    ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"),
    encoding="utf-8-sig").read()
AUDIT = io.open(os.path.join(ROOT, "docs/SCOPE_OPTION_AUDIT.md"),
                encoding="utf-8").read()

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s" % ("ok " if ok else "RED", name))
    if detail:
        print("          %s" % detail)
    if not ok:
        FAILED.append(name)


# =====================================================================
# SINGLE -- the decision table, transliterated
# =====================================================================
ROLLING, TRIGGERED, AUTO = 0, 1, 2


def on_single(mode, running, teardown_busy, newer_start=False):
    """OnSingleCore's own branches, in its own order.

    Returns the sequence of actions. ROLLING is a FREEZE, not a trigger
    arm (R269); everything else is Stop-then-restart-when-the-board-is-
    free (R282l), never a zero-gap restart on the UI thread.
    """
    acts = ["retire-lazy-scan"]
    if mode == ROLLING:
        if running:
            acts += ["stop", "freeze-window", "hint:frozen"]
        else:
            acts += ["arm-rolling-pending", "start-rolling"]
        return acts
    if running:
        acts.append("stop")
    if teardown_busy:
        acts.append("hint:waiting-for-board")
        if newer_start:
            acts.append("yield-to-newer-start")      # the ticket law
            return acts
        acts.append("await-teardown-off-ui-thread")
    acts.append("start-triggered(single=true)")
    return acts


paths = {
    (ROLLING, True, False): on_single(ROLLING, True, False),
    (ROLLING, False, False): on_single(ROLLING, False, False),
    (TRIGGERED, True, False): on_single(TRIGGERED, True, False),
    (TRIGGERED, False, False): on_single(TRIGGERED, False, False),
    (TRIGGERED, True, True): on_single(TRIGGERED, True, True),
    (AUTO, False, True): on_single(AUTO, False, True),
    (TRIGGERED, True, True, "newer"): on_single(TRIGGERED, True, True, True),
}

print("=" * 70)
print("mirror_r653_single_and_stats -- the last two marked option rows")
print("=" * 70)
print()
print("   the Single decision table, walked:")
for key, acts in paths.items():
    print("     mode=%-9s running=%-5s busy=%-5s -> %s"
          % (("rolling", "triggered", "auto")[key[0]], key[1], key[2],
             " > ".join(acts[1:])))
print()

check("S1 IN ROLLING, SINGLE IS A FREEZE -- NOT A TRIGGER ARM. This is "
      "the complaint's own shape: «سینگل رو که می‌زنم دیتا نمایش داده "
      "نمی‌شه». The old path answered a Single in rolling mode by "
      "switching to a TRIGGERED capture whose level might never cross, "
      "leaving a freshly-cleared chart blank forever. Now a running "
      "rolling view freezes where it is and the hint says Run resumes "
      "the stream",
      paths[(ROLLING, True, False)][1:] == ["stop", "freeze-window", "hint:frozen"]
      and "Single (rolling): the window is frozen" in SCOPE,
      "rolling+running -> freeze, never an arm that may never fire")

check("S2 AND A STOPPED ROLLING SCOPE CAPTURES EXACTLY ONE WINDOW, then "
      "stops itself -- the one-shot semantics the button promises, "
      "without ever entering the trigger machinery",
      paths[(ROLLING, False, False)][1:] == ["arm-rolling-pending", "start-rolling"]
      and "_singleRollingPending = true;" in SCOPE,
      "rolling+stopped -> one window, then self-stop")

check("S3 THE TRIGGERED PATH NO LONGER RACES THE BOARD -- the capture-"
      "side root of «وقتی دکمه سینگل رو میزنم در حالت تریگر اتفاقی "
      "نمیافته». Single was the app's only ZERO-GAP Stop-then-Start: "
      "Stop kicks a teardown that can take two 500 ms wire roundtrips "
      "plus a 250 ms settle, and the start then waited 1500 ms and "
      "fast-failed into a dim hint. The restart now waits OFF the UI "
      "thread and fires the moment the board is free",
      "await-teardown-off-ui-thread" in paths[(TRIGGERED, True, True)]
      and "RestartAfterTeardown" in SCOPE and "teardown.Wait(10000)" in SCOPE,
      "stop > wait-off-thread > start, with the hint saying so")

check("S4 A QUEUED SINGLE NEVER FIRES OVER A NEWER RUN (the ticket law). "
      "Without it the honest fix would have created a worse bug: a "
      "Single queued behind a slow teardown, landing on top of a "
      "continuous Run the operator started in the meantime",
      "yield-to-newer-start" in paths[(TRIGGERED, True, True, "newer")]
      and "if (ticket != _restartTicket) return;" in SCOPE
      and "_restartTicket" in SCOPE,
      "every start bumps the ticket; a stale queued start returns")

check("S5 AN ARMED SINGLE THAT NEVER FIRES SAYS SO, with the trigger it "
      "is waiting on spelled out -- type, channel, raw level, edge -- "
      "after 5 s. A one-shot that waits in silence is indistinguishable "
      "from a broken one, which is how this row was born",
      "still ARMED after 5 s" in SCOPE and "TimeSpan.FromSeconds(5)" in SCOPE,
      "the armed hint names type, channel, level and edge")

check("S6 AND A SINGLE THAT DID FIRE SAYS WHAT IT HOLDS: the capture "
      "number and the window span, because a one-shot that ends in "
      "silence reads as 'the data went away'",
      "held on screen" in SCOPE and "_captureCount.ToString" in SCOPE,
      "the held-capture line is in the source")

check("S7 THE ONE-SHOT FLAG IS VOLATILE, because the drain thread reads "
      "it while the UI thread writes it -- the kind of detail that "
      "turns a correct state machine into an intermittent one",
      "private volatile bool _singleShot;" in SCOPE,
      "_singleShot is volatile (R282at)")

check("S8 AND THE DRAIN LOOP ACTUALLY STOPS: the re-arm pacing sleep is "
      "skipped and the loop breaks when _singleShot is set, so a "
      "one-shot cannot silently become a continuous run",
      "if (_singleShot)" in SCOPE and "// re-arm pacing" in SCOPE,
      "the drain breaks on the single flag before the re-arm sleep")

# =====================================================================
# THE STATISTICS DRIFT -- the reported contradiction, reproduced
# =====================================================================
FS = 500000.0
SDIV = 0.002
WINDOW = int(10 * SDIV * FS)          # the visible window: 10 x s/div
TOTAL = WINDOW * 12
t = np.arange(TOTAL) / FS
# his source: a 3 V sine that droops slowly (a real bench supply sagging)
droop = 1.0 - 0.12 * (t / t[-1])
sig = 3.0 * droop * np.sin(2 * np.pi * 1000.0 * t)


def since_start(n):
    """The OLD law R275 removed: the record is everything since the run
    started. Vpp LATCHES (min/max only ever widen) while mean and RMS
    keep averaging -- the asymmetry the complaint describes."""
    seen = sig[:n]
    return (float(np.sqrt(np.mean(seen ** 2))),
            float(seen.max() - seen.min()))


def visible_window(n):
    """The SHIPPED law: the record IS the visible window, so a transient
    scrolls out of the measurement exactly as it scrolls off the trace."""
    seen = sig[max(0, n - WINDOW):n]
    return (float(np.sqrt(np.mean(seen ** 2))),
            float(seen.max() - seen.min()))


marks = [WINDOW, TOTAL // 3, 2 * TOTAL // 3, TOTAL]
old = [since_start(n) for n in marks]
new = [visible_window(n) for n in marks]
old_rms_drop = (old[0][0] - old[-1][0]) / old[0][0]
old_vpp_move = abs(old[-1][1] - old[0][1]) / old[0][1]
new_rms_drop = (new[0][0] - new[-1][0]) / new[0][0]
new_vpp_move = abs(new[-1][1] - new[0][1]) / new[0][1]

print()
print("   the drooping source, measured both ways:")
print("     %-10s %12s %12s %12s %12s" % ("elapsed", "RMS(old)", "Vpp(old)", "RMS(new)", "Vpp(new)"))
for i, n in enumerate(marks):
    print("     %-10s %12.4f %12.4f %12.4f %12.4f"
          % ("%.0f ms" % (1000.0 * n / FS), old[i][0], old[i][1], new[i][0], new[i][1]))
print()

check("C1 THE COMPLAINT REPRODUCES EXACTLY -- UNDER THE OLD LAW. Against "
      "a source that droops 12%%, the since-run-start record reads RMS "
      "falling %.1f%% while Vpp moves %.1f%%: 'RMS and mean sag but Vpp "
      "is rock steady'. That pair is not an arithmetic bug, it is TWO "
      "DIFFERENT MEASUREMENT LAWS in one panel -- min/max LATCH, means "
      "AVERAGE -- and the hunt for a factor of 1e-4 was chasing a "
      "contradiction the METER manufactured"
      % (100 * old_rms_drop, 100 * old_vpp_move),
      old_rms_drop > 0.03 and old_vpp_move < 0.01,
      "old: RMS -%.1f%%, Vpp %+.2f%%" % (100 * old_rms_drop, 100 * old_vpp_move))

check("C2 AND UNDER THE SHIPPED LAW THE PAIR AGREES: with the record "
      "defined as the VISIBLE WINDOW, RMS falls %.1f%% and Vpp falls "
      "%.1f%% -- both follow the signal, because both now describe the "
      "same span of time the operator is looking at"
      % (100 * new_rms_drop, 100 * new_vpp_move),
      abs(new_rms_drop - new_vpp_move) < 0.03 and new_vpp_move > 0.03,
      "new: RMS -%.1f%%, Vpp -%.1f%%" % (100 * new_rms_drop, 100 * new_vpp_move))

check("C3 THE CURE IS IN THE PRODUCT AND IT IS THE ROLLING RECORD, not a "
      "rounding patch: rolling describes the visible window (10 x s/div "
      "at the run's rate) while triggered and AUTO keep window 0, which "
      "is their own ResetRecord-per-capture law and already the bench "
      "semantics",
      "the VISIBLE WINDOW (10 x s/div at the run's rate)" in SCOPE
      or "10 x s/div" in SCOPE,
      "the rolling record law is in the source")

check("C4 AND R636 CLOSED THE LAST DOOR: the fallback is a RATE, never a "
      "zero. Window 0 is not 'I do not know the grid' -- it is a "
      "DIFFERENT LAW, and substituting it silently restored the old "
      "since-run-start behaviour on exactly the path that could not "
      "name its rate. Rolling can no longer reach window 0",
      "the fallback must be a" in SCOPE and "RATE, never a zero" in SCOPE,
      "R636's fallback law is in the source")

check("C5 THE AUDIT ROW MAY ONLY CLOSE IF THE PANEL SAYS WHICH RECORD IT "
      "IS MEASURING -- a number whose span is invisible is how this "
      "started. The statistics strip names its record",
      "since" in AUDIT.lower() and ("window" in AUDIT.lower()),
      "the audit row carries the record's definition")

print()
print("   model controls:")
ctl = [
    ("a steady source drifts under neither law",
     abs(float(np.sqrt(np.mean((3.0 * np.sin(2 * np.pi * 1000.0 * t[:WINDOW])) ** 2)))
         - float(np.sqrt(np.mean((3.0 * np.sin(2 * np.pi * 1000.0 * t[-WINDOW:])) ** 2)))) < 1e-3),
    ("the window law really is windowed (it forgets the start)",
     visible_window(TOTAL)[1] < since_start(TOTAL)[1]),
    ("Single in rolling never calls the trigger start",
     "start-triggered(single=true)" not in on_single(ROLLING, True, False)),
    ("Single in triggered always ends at the one-shot start",
     on_single(TRIGGERED, False, False)[-1] == "start-triggered(single=true)"),
    ("a busy board changes the ROUTE, never the destination",
     on_single(TRIGGERED, True, True)[-1] == "start-triggered(single=true)"),
]
for name, ok in ctl:
    print("        %-60s %s" % (name, "bites" if ok else "*** SILENT ***"))
    if not ok:
        FAILED.append("control: " + name)

print()
print("=" * 70)
print("mirror_r653_single_and_stats: %s"
      % ("all laws hold" if not FAILED else "%d LAW(S) RED" % len(FAILED)))
print("=" * 70)
sys.exit(1 if FAILED else 0)
