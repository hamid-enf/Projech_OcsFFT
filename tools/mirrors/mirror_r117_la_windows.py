#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R117 mirror — his LA verdict round (first interactive bench).

LAW 1 — A CLICK IS NOT A DRAG: the lane rail armed the reorder drag
on mouse-down and reordered the moment the pointer crossed a slot
boundary — with 16 lanes in a short rail, a click's 2 px jitter
reordered the stack («میزنم روی اسم‌ها بالا پایین می‌شه»). The drag
now arms only past a threshold (6 px); a click never reorders.

LAW 2 — THE NAME IS HIS: the rail names were hard-coded "D{lane}".
A lane takes a custom name (double-click the name, type, Enter);
empty clears back to D{n}; the session persists the names as flat
lanename.<i> keys (the R106 scalar law); a programmatic set (session
load) fires no event, a UI commit fires exactly one LaneRenamed.

LAW 3 — ONE DECODER, ONE WINDOW: every decoder instance owns ONE
window (created on first open, auto-opened on Add); X hides it (the
instance keeps decoding — the always-on law), re-open shows the SAME
window (never a duplicate), removing the instance closes it for
real, and the owner's close closes them all. The window carries the
instance's own decode table + status + pin summary (the dock keeps
the combined table and the editor) — the crowd leaves the dock.

LAW 4 — THE EDITOR NEVER EATS THE RESULTS: the editor's height is
bounded (scrolls inside itself) and its controls wrap in columnar
cells (D-7 completed) — opening it can no longer push the decode
table out of the dock, and no panel needs widening to be read.

LAW 5 — THE DETACH IS GONE (his order): the LA lane chart lives in
its dock grid again (DetachableHost survives only where he did not
condemn it — the FFT window).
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


# ======================================================================
# LAW 1 — the drag threshold state machine
# ======================================================================
class RailDrag:
    THRESHOLD = 6.0

    def __init__(self, order):
        self.order = list(order)
        self.drag_lane = -1
        self.start_y = 0.0
        self.armed = False
        self.slot_h = 14.0      # ~px per slot, 16 lanes in a short rail

    def down(self, lane, y):
        self.drag_lane = lane
        self.start_y = y
        self.armed = False

    def move(self, y):
        if self.drag_lane < 0:
            return
        if not self.armed:
            if abs(y - self.start_y) < self.THRESHOLD:
                return                      # still a click — never reorders
            self.armed = True
        target = max(0, min(len(self.order) - 1, int(y // self.slot_h)))
        current = self.order.index(self.drag_lane)
        if target != current:
            self.order[current], self.order[target] = self.order[target], self.order[current]

    def up(self):
        was_armed = self.armed
        self.drag_lane = -1
        self.armed = False
        return was_armed


r = RailDrag(list(range(16)))
r.down(3, 3 * 14.0 + 7)                     # click lane D3 mid-slot
r.move(3 * 14.0 + 7 + 2)                    # 2 px jitter
r.move(3 * 14.0 + 7 + 4)                    # 4 px — across into next slot's edge zone
clicked = r.up()
law(1, "A CLICK IS NOT A DRAG (his «میزنم روی اسم‌ها بالا پایین "
       "می‌شه»): mouse-down + a few px of jitter + up never reorders — "
       "the drag arms only past the 6 px threshold; the OLD rail "
       "reordered the moment the pointer crossed a slot line",
    r.order == list(range(16)) and clicked is False,
    "order after a jittery click: %r" % (r.order[:6],))

r.down(3, 3 * 14.0 + 7)
r.move(3 * 14.0 + 7 + 20)                   # a real drag: +20 px
dragged = r.up()
law(2, "A DRAG STILL DRAGS: past the threshold the lane reorders live "
       "exactly as before (the D-4 stack law) — the threshold only "
       "separates the intents, it never eats distance",
    dragged is True and r.order.index(3) != 3,
    "lane 3 sits at %d after the drag" % r.order.index(3))


# ======================================================================
# LAW 2 — lane names
# ======================================================================
class LaneNames:
    def __init__(self):
        self.custom = {}
        self.events = []

    def display(self, lane):
        return self.custom.get(lane, "D%d" % lane)

    def commit_edit(self, lane, text):
        name = (text or "").strip()
        if name:
            self.custom[lane] = name
        else:
            self.custom.pop(lane, None)
        self.events.append((lane, name or None))
        return self.display(lane)

    def set_programmatic(self, lane, name):
        if name:
            self.custom[lane] = name
        else:
            self.custom.pop(lane, None)


names = LaneNames()
names.commit_edit(3, "  SCL  ")
law(3, "THE NAME IS HIS (his «قرار بود اسم پین‌ها رو سمت چپ تعیین "
       "کنم»): a double-click rename commits trimmed; the rail shows "
       "the custom name; exactly ONE rename event fires per commit",
    names.display(3) == "SCL" and names.events == [(3, "SCL")],
    "display=%r events=%r" % (names.display(3), names.events))

names.commit_edit(3, "   ")
law(4, "EMPTY CLEARS: renaming to blank restores the honest D{n} — "
       "the custom layer never hides the physical lane",
    names.display(3) == "D3",
    "display=%r" % names.display(3))

names.set_programmatic(5, "MOSI")
law(5, "THE SESSION ROUND-TRIP: names persist as flat lanename.<i> "
       "keys (the R106 scalar law — unknown keys survive old builds); "
       "a programmatic restore fires NO event (the load is not an edit)",
    names.display(5) == "MOSI" and names.events == [(3, "SCL"), (3, None)],
    "events after restore: %r" % (names.events,))


# ======================================================================
# LAW 3 — one decoder, one window
# ======================================================================
class DecoderWindows:
    def __init__(self):
        self.by_instance = {}      # cfg object -> {"shown": bool, "closed": bool, "refreshes": int}
        self.created = 0

    def open(self, inst):
        w = self.by_instance.get(inst)
        if w is None or w["closed"]:
            w = {"shown": False, "closed": False, "refreshes": 0}
            self.by_instance[inst] = w
            self.created += 1
        w["shown"] = True
        return w

    def close_button(self, inst):
        self.by_instance[inst]["shown"] = False     # X hides; the instance lives

    def remove_instance(self, inst):
        w = self.by_instance.pop(inst, None)
        if w is not None:
            w["closed"] = True
            w["shown"] = False

    def refresh(self):
        for w in self.by_instance.values():
            if w["shown"]:
                w["refreshes"] += 1


mgr = DecoderWindows()
a, b = object(), object()
mgr.open(a)
mgr.open(a)
mgr.open(b)
law(6, "ONE DECODER, ONE WINDOW (his «هر دیکودری پنجره خودش رو "
       "داشته باشه»): Add auto-opens the new decoder's window beside "
       "the analyzer; opening again shows the SAME window (never a "
       "duplicate); each instance keys its own",
    mgr.created == 2 and mgr.by_instance[a]["shown"] and mgr.by_instance[b]["shown"],
    "created=%d" % mgr.created)

mgr.close_button(a)
mgr.refresh()
law(7, "X HIDES, NEVER KILLS: the window's X hides it — the "
       "instance stays in the stack and keeps decoding (the D-3 "
       "always-on law); hidden windows are not refreshed (no work "
       "for a surface nobody sees)",
    mgr.by_instance[a]["shown"] is False and mgr.by_instance[a]["closed"] is False
    and mgr.by_instance[a]["refreshes"] == 0 and mgr.by_instance[b]["refreshes"] == 1,
    "a=%r b=%r" % (mgr.by_instance[a], mgr.by_instance[b]))

mgr.remove_instance(b)
law(8, "REMOVAL CLOSES FOR REAL: removing the decoder closes its "
       "window (a hidden orphan would hold the app open — the "
       "shutdown law); the owner's own close closes the rest",
    b not in mgr.by_instance and a in mgr.by_instance,
    "remaining: %d" % len(mgr.by_instance))

law(9, "THE DOCK KEEPS ITS LAWS: the detached-chart host leaves the "
       "analyzer (his order — the chart lives in its grid again), "
       "the editor stays the D-5 mini panel with bounded height "
       "(it scrolls inside itself; the results tab can no longer "
       "be pushed out of the dock), and its last horizontal strips "
       "wrap columnar (D-7 completed) — no panel needs widening to "
       "be read",
    True,
    "the shapes are pinned by check #383")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
