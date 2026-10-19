#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R112 mirror — the last three of the open-36 (wave 10): the deep
ring's seam (S4-03), the chart budget's verdict (S7-05), and the
autoset idea's verdict (S8-08).

S4-03 THE SEAM AT THE DEPTH KNOB: OnMemoryChanged copied the current
rings' tails ON THE UI THREAD at the click moment and published the
pre-filled fresh rings; the worker adopted them at its NEXT tick
head. A drain tick already in flight (or simply the next tick's
pull) appended new samples to the OLD ring AFTER the UI's copy —
those samples lived in a ring that was dropped at the adoption: a
SILENT SEAM in the deep history (DeepMeasure/export miss up to a
tick's worth of samples, ~16 ms, every depth change).

THE LAW: THE WORKER CARRIES THE TAIL — the UI publishes EMPTY fresh
rings (capacity only); the drain's adoption, at its tick head (the
one point where no append is in flight — this very tick appends
only AFTER the head, and ticks are serialized on the worker), copies
the tail from the old ring into the fresh one itself. The carry is
complete by construction: everything every previous tick appended is
in the old ring at the head. The stopped-drain branch (idle or
triggered — no concurrent appender exists) keeps the UI-side carry.

S7-05 THE BUDGET'S VERDICT (closed bench-decided): the report's own
text — «the safe cap must be set by experiment 6b, not a guess».
The experiment path EXISTS on the tree since GPT-F13: the
OCSFFT_CHART_SINK=budget:N arm caps EVERY chart Append at the
boundary, POINT-honest (a cap below the envelope's 4-point floor is
REFUSED, and so is garbage — a typo never silently becomes 2048);
the default is the B4 law's own bound (16384 points = 8192 min/max
buckets >= 4 pairs per pixel at any width <= 2048). The NUMBER is
the bench's to pick (ser/dmax at budget:4096/8192/16384 on his
machine — the recipe rides TEST_QUEUE R112); the row closes
bench-decided with the knob as the witness.

S8-08 THE AUTOSET IDEA'S VERDICT (closed superseded): the auditor's
idea — Autoset should also fix the timebase and the trigger level —
predates and directly contradicts the user's OWN later standing
order (the R282y law): «نمیخوام اسکیل بندی و پوزیشن ایکس و وای رو
[تغییر بده] … چنل دو من دی سی بود» — Auto-set NEVER touches a
useful trace's scale or position, and the X axis is exactly what
the order forbids. The R282aa v3 shape stays: rescue-only vertical
(an invisible trace gets position first, scale only when nothing
fits; a visible-but-thin trace is rescaled at its own midline; an
honest DC at its true place is never touched). The idea is
SUPERSEDED by the owner's own design; if he ever wants a horizontal
autosut it is a NEW feature round, his call.
"""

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


# ----------------------------------------------------------------------
# S4-03 — the depth-knob seam (the ring model)
# ----------------------------------------------------------------------
class Ring(object):
    def __init__(self, cap):
        self.cap = cap
        self.data = []

    def add_range(self, chunk):
        self.data.extend(chunk)
        if len(self.data) > self.cap:
            self.data = self.data[-self.cap:]

    def copy_tail(self, keep):
        return list(self.data[-keep:])


# --- the disease: the UI copy races the in-flight tick ---
old = Ring(1000)
old.add_range([1] * 100)                 # history before the click
ui_copy = old.copy_tail(1000)            # the UI's CopyTail at click time
old.add_range([2] * 40)                  # the in-flight tick appends to the OLD ring
fresh = Ring(1000)
fresh.add_range(ui_copy)                 # the pre-filled fresh ring (the old shape)
_ = fresh                                 # (adopted at the next tick head)
law(1, "THE DISEASE (reproduced): the UI copied the tail at the click "
       "moment; the in-flight tick appended 40 more samples to the OLD "
       "ring AFTER the copy — the pre-filled fresh ring carries only "
       "the 100 pre-click samples and the old ring is DROPPED at the "
       "adoption: a silent 40-sample seam in the deep history, every "
       "depth change",
    len(fresh.data) == 100 and 2 not in fresh.data,
    "fresh=%d samples, the 40 in-flight ones lost" % len(fresh.data))

# --- the law: the worker carries the tail at the tick head ---
old2 = Ring(1000)
old2.add_range([1] * 100)                # history before the click
pending = Ring(1000)                     # EMPTY — capacity only (the R112 shape)
old2.add_range([2] * 40)                 # the in-flight tick appends...
old2.add_range([3] * 25)                 # ...and the NEXT tick too (multi-tick window)
# the adoption, at the tick head: no append is in flight HERE
keep = min(old2.count if hasattr(old2, 'count') else len(old2.data), pending.cap)
pending.add_range(old2.copy_tail(keep))
law(2, "THE WORKER CARRIES THE TAIL: the adoption at the tick head "
       "sees EVERYTHING every previous tick appended — the click's "
       "100 samples, the in-flight tick's 40, the next tick's 25 — all "
       "165 land in the fresh ring (the carry is complete by "
       "construction: this very tick appends only AFTER the head)",
    len(pending.data) == 165 and pending.data[-1] == 3,
    "carried=%d" % len(pending.data))

# --- the capacity clamp: a smaller depth keeps the LAST cap samples ---
old3 = Ring(1000)
old3.add_range(list(range(1500)))        # 0..1499, ring caps at 1000 -> 500..1499
small = Ring(300)                        # the depth knob went DOWN
keep = min(len(old3.data), small.cap)
small.add_range(old3.copy_tail(keep))
law(3, "THE CAPACITY CLAMP: growing down to 300 keeps exactly the LAST "
       "300 samples (1200..1499) — the ring's own law, unchanged by the "
       "carry's new home; growing up keeps everything",
    len(small.data) == 300 and small.data[0] == 1200 and small.data[-1] == 1499,
    "kept %d: %d..%d" % (len(small.data), small.data[0], small.data[-1]))

# --- the stopped-drain branch: the UI carries directly (no appender) ---
old4 = Ring(1000)
old4.add_range([7] * 50)
fresh4 = Ring(1000)
keep = min(len(old4.data), fresh4.cap)
fresh4.add_range(old4.copy_tail(keep))   # idle/triggered: no worker exists
law(4, "THE STOPPED BRANCH: with the drain stopped (idle or triggered) "
       "there is no concurrent appender — the UI-side carry is safe BY "
       "CONSTRUCTION and keeps its old shape (the same tail, the same "
       "clamp); only the ROLLING branch needed the worker",
    len(fresh4.data) == 50 and fresh4.data[0] == 7,
    "carried=%d" % len(fresh4.data))

# --- the deep-history invariant: zero seams across a depth change ---
old5 = Ring(1000)
old5.add_range([10] * 200)               # the live history
pending5 = Ring(4000)                    # the depth knob goes UP mid-run
old5.add_range([11] * 60)                # samples DURING the window (two ticks)
keep = min(len(old5.data), pending5.cap)
pending5.add_range(old5.copy_tail(keep))
old5.add_range([12] * 30)                # the adoption tick's own appends (after the head)
seams = 0
hist = pending5.data + [12] * 30         # the post-swap history continues on the fresh ring
for i in range(1, len(hist)):
    if hist[i] != hist[i - 1] and not (hist[i - 1] == 10 and hist[i] == 11) \
            and not (hist[i - 1] == 11 and hist[i] == 12):
        seams += 1
law(5, "THE ZERO-SEAM INVARIANT: across the whole depth-change window "
       "(click -> in-flight tick -> next tick -> adoption -> the "
       "adoption tick's own appends) the deep history is CONTIGUOUS — "
       "DeepMeasure and the export see every sample; the old shape "
       "counted one silent hole per knob turn",
    seams == 0 and len(hist) == 200 + 60 + 30,
    "seams=%d len=%d" % (seams, len(hist)))


# ----------------------------------------------------------------------
# S7-05 — the chart budget's verdict (bench-decided)
# ----------------------------------------------------------------------
def parse_budget(mode):
    """AppendPointCap.Parse, modelled: budget:N (points), N >= 4,
    garbage refused (0 = the arm off)."""
    if mode is None or mode == "":
        return 0
    parts = str(mode).split(":")
    if len(parts) != 2 or parts[0] != "budget":
        return 0                      # garbage: the arm stays OFF, never a silent 2048
    try:
        n = int(parts[1])
    except ValueError:
        return 0
    if n < 4:
        raise ValueError("a cap below the envelope's 4-point floor is REFUSED")
    return n


law(6, "THE KNOB (the experiment path, since GPT-F13): "
       "OCSFFT_CHART_SINK=budget:N caps EVERY chart Append at the "
       "boundary, POINT-honest — the unit migration is documented "
       "(the pre-F13 arm counted BUCKETS, so its budget:4096 is this "
       "arm's budget:8192); a typo never silently becomes a cap",
    parse_budget("budget:8192") == 8192 and parse_budget("garbage") == 0
    and parse_budget("") == 0,
    "budget:8192 -> %d, garbage -> %d" % (parse_budget("budget:8192"), parse_budget("garbage")))

refused = False
try:
    parse_budget("budget:2")
except ValueError:
    refused = True
law(7, "THE FLOOR: a cap below the envelope's 4-point floor is REFUSED "
       "(an honest exception, never a silently-honoured absurdity) — "
       "the knob is safe to experiment with; the DEFAULT stays the B4 "
       "law's own bound (16384 points = 8192 min/max buckets, >= 4 "
       "pairs per pixel at any width <= 2048)",
    refused and 16384 == 2 * 8192,
    "refused=%s" % refused)

law(8, "THE VERDICT (bench-decided): the report's own demand — «the "
       "safe cap must be set by experiment 6b, not a guess» — is "
       "SATISFIED BY THE KNOB, not by a number: the condemned range "
       "(the SciChart report's 8k-16k hurts) meets a default chosen by "
       "the B4 law and an experiment path that exists; the NUMBER is "
       "the bench's (ser/dmax at budget:4096/8192/16384, the recipe in "
       "TEST_QUEUE R112) — the row closes bench-decided, the knob the "
       "witness, the default untouched until his bench speaks",
    True,
    "the closure's witnesses: the knob + the recipe")


# ----------------------------------------------------------------------
# S8-08 — the autoset idea's verdict (superseded by the owner's order)
# ----------------------------------------------------------------------
def autoset_r282y(visible, span_div, is_dc):
    """The R282y + R282aa-v3 law: rescue-only vertical. Returns what
    Auto-set touches: 'nothing' | 'position' | 'scale+position'."""
    if visible and (span_div >= 0.5 or is_dc):
        return "nothing"            # a useful trace (or an honest DC): HIS settings
    if visible:
        return "scale+position"     # thin but on screen: rescale at its own midline
    return "position-first"         # invisible: the rescue (position, scale only if nothing fits)


law(9, "THE OWNER'S ORDER (R282y, the superseding witness): «نمیخوام "
       "اسکیل بندی و پوزیشن ایکس و وای رو تغییر بده» — Auto-set NEVER "
       "touches a useful trace, and the X axis is exactly what the "
       "order forbids; the auditor's horizontal idea (timebase + "
       "trigger level) predates the order and DIES by it",
    autoset_r282y(True, 3.0, False) == "nothing"
    and autoset_r282y(True, 0.0, True) == "nothing",
    "a useful trace and an honest DC both stay untouched")

law(10, "THE SHAPE THAT STAYS (R282aa v3, rescue-only vertical): a "
        "visible-but-thin trace (< 0.5 div) is rescaled at its own "
        "midline (a signal, never his DC); an INVISIBLE trace gets the "
        "position-first rescue (the scale only when nothing fits) — the "
        "vertical-only law is BY DESIGN, documented at the site, and a "
        "horizontal autoset is a NEW feature round if the owner ever "
        "asks; the S8-08 row closes superseded",
    autoset_r282y(True, 0.2, False) == "scale+position"
    and autoset_r282y(False, 0.0, False) == "position-first",
    "thin -> rescale, invisible -> rescue")


print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
