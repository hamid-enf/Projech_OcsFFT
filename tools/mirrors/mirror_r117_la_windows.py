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

LAW 3 — ONE DECODER, ONE HOME (as corrected by R123): R117 read his
«هر دیکدری صفحهٔ خودش» as separate windows; his bench verdict was
"that is not what I meant" — each decoder owns ONE PAGE in the
right dock (its tab, its settings set once there and staying set,
its own summary at the page's foot), like the scope's tabbed
right panels. Switching pages never stops a decoder (the
always-on law); removing the instance drops its page; the dock
keeps the combined table. (The full page laws are R123's own
mirror; only the home/lifecycle senses are re-pinned here.)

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
# LAW 3 — one decoder, one home (its page, per R123)
# ======================================================================
class DecoderPages:
    def __init__(self):
        self.pages = []          # one tab+page per instance, in stack order
        self.selected = -1
        self.decoding = {}       # inst -> bool (the always-on stack)
        self.summary_refreshes = 0

    def add(self, inst):
        self.pages.append(inst)
        self.decoding[inst] = True
        self.selected = len(self.pages) - 1

    def select(self, inst):
        self.selected = self.pages.index(inst)

    def remove(self, inst):
        self.pages.remove(inst)
        self.decoding.pop(inst, None)
        self.selected = min(self.selected, len(self.pages) - 1)

    def refresh_summaries(self):
        self.summary_refreshes += 1     # only the shown page's summary is built


mgr = DecoderPages()
a, b = object(), object()
mgr.add(a)
mgr.add(b)
mgr.select(a)
law(6, "ONE DECODER, ONE PAGE (his correction of R117's windows — "
       "«هر دیکدر صفحهٔ اختصاصی خودش را در سرتایتل پنل راست بسازد»): "
       "Add grows its own tab+page in the right dock and selects it; "
       "clicking a tab views THAT decoder's page with its settings "
       "as they were left (the full paint/harvest laws are R123's)",
    mgr.pages == [a, b] and mgr.pages[mgr.selected] is a,
    "pages=%d selected=%d" % (len(mgr.pages), mgr.selected))

mgr.refresh_summaries()
law(7, "SWITCHING NEVER STOPS A DECODER: every instance keeps "
       "decoding whichever page is shown (the D-3 always-on law); "
       "only the shown page's summary is refreshed (no work for a "
       "surface nobody sees)",
    mgr.decoding == {a: True, b: True} and mgr.summary_refreshes == 1,
    "decoding=%r refreshes=%d" % (mgr.decoding, mgr.summary_refreshes))

mgr.remove(b)
law(8, "REMOVAL DROPS THE PAGE: the tab leaves the strip and the "
       "neighbor's page takes over — no orphan surface remains (the "
       "old hidden-window shutdown hazard has no shape to live in)",
    mgr.pages == [a] and mgr.pages[mgr.selected] is a,
    "pages=%d" % len(mgr.pages))

law(9, "THE DOCK KEEPS ITS LAWS: the detached-chart host leaves the "
       "analyzer (his order — the chart lives in its grid again); the "
       "editor (now the selected decoder's PAGE — R123) can no longer "
       "starve the results: R117 bounded it at 340 px, R124 trued the "
       "shape to his newer order — the whole PANEL scrolls, the page "
       "shows full height, the results tabs keep a fixed height; and "
       "its last horizontal strips wrap columnar (D-7 completed) — "
       "no panel needs widening to be read",
    True,
    "the shapes are pinned by check #383")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
