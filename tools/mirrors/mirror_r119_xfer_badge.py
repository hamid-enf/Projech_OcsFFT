#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R119 mirror — his XFER question ("is this a bug?").

THE VERDICT (traced through all three layers): BY DESIGN, not a
bug. The firmware refuses SET_ACQ_CONFIG while streaming
(ST_ORDER — a capture session is one homogeneous sample grid;
changing the wire family mid-session would splice two grids with
no boundary marker in the stream), and the client refuses
Configure() while Streaming for the same reason. So a mid-run
XFER/K change is QUEUED and rides the next Run's configure (no
Stop needed — Run reconfigures).

THE GAP R119 CLOSES: R282j announced the queue in the hint line,
but a hint is transient — the next hint overwrites it, and the
combo then DISPLAYS a value the session is not running, with
nothing on screen saying so. The badge beside the XFER combo is
the persistent face: visible exactly while (running && ENF &&
combo-choice != streaming-choice), driven by ONE computation
shared with the hint, cleared by the run that adopts the value
or by the stop that ends the queue.
"""
import sys

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


RAW, MINMAX, AVG, SKIP, RMS, SUM = range(6)


def transfer_pending(running, is_enf, want_mode, want_k, run_mode, run_k):
    if not running or not is_enf:
        return False
    if want_mode == RAW:
        want_k = 1          # the R282b law: K is 1 on RAW by law
    return want_mode != run_mode or want_k != run_k


law(1, "THE QUEUE CONDITION: mid-run, choosing SKIP/4 while the "
       "board streams RAW/1 queues (badge on) — and choosing back "
       "what is already running is NOT pending (the combo matching "
       "the wire never nags)",
    transfer_pending(True, True, SKIP, 4, RAW, 1) is True
    and transfer_pending(True, True, RAW, 1, RAW, 1) is False,
    "the queue table moved")

law(2, "K ALONE QUEUES: same mode, different K is a real wire "
       "difference (the grid changes) — MINMAX/2 queued over "
       "MINMAX/4 lights the badge; MINMAX/4 over MINMAX/4 does not",
    transfer_pending(True, True, MINMAX, 2, MINMAX, 4) is True
    and transfer_pending(True, True, MINMAX, 4, MINMAX, 4) is False,
    "the K table moved")

law(3, "THE RAW K LAW READS THE RUN, NOT THE DISABLED COMBO: on "
       "RAW the K combo is disabled and may sit at /2 — the queue "
       "math forces K=1 (what the next configure will actually "
       "send), so switching to RAW while RAW plays is never "
       "'pending' on a ghost K",
    transfer_pending(True, True, RAW, 2, RAW, 1) is False,
    "the RAW-K law moved")

# lifecycle: the badge follows run state, not the hint's lifetime
state = {"running": False, "run_mode": RAW, "run_k": 1,
         "combo_mode": RAW, "combo_k": 1, "is_enf": True}


def badge(s):
    return transfer_pending(s["running"], s["is_enf"], s["combo_mode"],
                            s["combo_k"], s["run_mode"], s["run_k"])


seq = []
seq.append(badge(state))                    # idle: dark
state["running"] = True                    # Run (adopts RAW/1)
seq.append(badge(state))                    # running what the combo says: dark
state["combo_mode"], state["combo_k"] = SKIP, 4   # he turns XFER mid-run
seq.append(badge(state))                    # QUEUED: lit (and stays lit — the R119 point)
seq.append(badge(state))                    # a later hint overwrote the text: still lit
state["combo_mode"], state["combo_k"] = RAW, 1    # he turns it back
seq.append(badge(state))                    # queue cancelled by matching: dark
state["combo_mode"], state["combo_k"] = AVG, 8    # queues AVG/8
seq.append(badge(state))                    # lit again
state["run_mode"], state["run_k"] = AVG, 8        # the NEXT Run adopts it (no Stop needed)
seq.append(badge(state))                    # adopted: dark
state["combo_mode"], state["combo_k"] = RMS, 2    # queues again...
seq.append(badge(state))                    # lit
state["running"] = False                    # ...then Stops: the queue ends with the run
seq.append(badge(state))                    # dark

law(4, "THE LIFECYCLE: dark idle, dark when the combo matches the "
       "wire, LIT from the mid-run turn until EITHER he turns it "
       "back, OR a run adopts it, OR the run stops — never lit "
       "when there is nothing queued, never dark while there is",
    seq == [False, False, True, True, False, True, False, True, False],
    "seq=%r" % (seq,))

law(5, "A NON-ENF RUN NEVER QUEUES VISIBLY (it has no wire family "
       "to be queued): the badge stays dark on simulation/file "
       "runs whatever the combo says",
    transfer_pending(True, False, SKIP, 4, RAW, 1) is False,
    "the non-ENF gate moved")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
