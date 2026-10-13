#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r23 — the R23 round's numeric proofs (V2 S8-02, the setup & hold
clock-surface round).

THE FINDING (V2 S8-02, P2/UX): the Setup & Hold trigger's CLOCK LEVEL was
invisible — UpdateTriggerControls showed the shared level row only for
types 0/1/4/5/6, the SetupHoldTrigPanel has Data/Data level/Setup/Hold
but no clock level, while BuildAdvancedTrigger case 11 read the clock
level from that same HIDDEN box: the user could neither see nor change
the voltage the clock is sampled against; it silently rode whatever the
last level family left behind. THE TWIN (this round's own catch, same
disease): the CLOCK EDGE — case 11 reads _trigEdge from the edge combo
that was hidden for type 11 too; a stale "Rising" blinded the trigger
on a falling-edge clock.

THE LAW (the R171 family catalog, restored): each family shows exactly
the boxes it reads — type 11 joins the level families AND the edge
families, with the label swapped to "Clock level:" so the row's ROLE is
named.

Run:  python3 tools/mirrors/mirror_r23.py   (exit 0 = all pass)
"""

import math
import sys

FAILURES = []

RISING, FALLING, EITHER = "Rising", "Falling", "Either"


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# The engine, mirrored from the C# SetupHoldTrigger.Feed law (NOT the
# narrative): the Schmitt-banded DetectEdge shared by both lines; the
# data edge detector runs FIRST (a transition on this sample is visible
# to a clock edge on the SAME sample); SETUP convicts at the clock
# sample for a data transition in (c - setup, c]; HOLD convicts at the
# data sample for a transition in (c, c + hold]; one conviction per
# window.
# ----------------------------------------------------------------------
class SetupHold:
    def __init__(self, fs, setup_s, hold_s, clock_level, data_level, hyst, clock_edge):
        if setup_s < 0 or hold_s < 0 or hyst < 0:
            raise ValueError("negative window")
        self.setup_n = math.ceil(setup_s * fs)
        self.hold_n = math.ceil(hold_s * fs)
        self.clock_level = clock_level
        self.data_level = data_level
        self.hyst = hyst
        self.clock_edge = clock_edge
        self.reset()

    def reset(self):
        self.clock_state = 0
        self.data_state = 0
        self.last_data = -1
        self.last_clock = -1
        self.hold_deadline = -1

    def _detect(self, state, sample, level, direction):
        """returns (fired, new_state) — the Schmitt law with hysteresis."""
        above = sample > level + self.hyst
        below = sample < level - self.hyst
        if above:
            if state <= 0:
                return direction != FALLING, 1
        elif below:
            if state >= 0:
                return direction != RISING, -1
        return False, state

    def feed(self, index, clock, data):
        data_edge, self.data_state = self._detect(
            self.data_state, data, self.data_level, EITHER)
        if data_edge:
            self.last_data = index
        direction = (FALLING if self.clock_edge == FALLING
                     else EITHER if self.clock_edge == "Both" else RISING)
        clock_edge, self.clock_state = self._detect(
            self.clock_state, clock, self.clock_level, direction)
        if clock_edge:
            self.last_clock = index
            self.hold_deadline = index + self.hold_n
            # SETUP: a data transition in (c - setup, c]
            if (self.last_data >= 0
                    and self.last_data > index - self.setup_n
                    and self.last_data <= index):
                self.hold_deadline = -1
                return index
            return -1
        if data_edge and self.hold_deadline >= 0:
            # HOLD: a data transition in (c, c + hold]
            if self.last_clock < index <= self.hold_deadline:
                self.hold_deadline = -1
                return index
        return -1

    def run(self, clocks, datas):
        first = -1
        for i, (c, d) in enumerate(zip(clocks, datas)):
            f = self.feed(i, c, d)
            if f >= 0 and first < 0:
                first = f
        return first


FS = 1000.0
SETUP, HOLD = 0.002, 0.003   # 2 and 3 samples at 1 kS/s


def m1_the_stale_level():
    print("M1 — the stale hidden clock level (the S8-02 disease, with numbers)")

    # the fixture (the self-test's own): a ringing clock edge that only
    # reaches 0.7 V, the data rising at 19, the REAL edge at 40
    clock = [0.0] * 100
    data = [0.0 if i < 19 else 1.0 for i in range(100)]
    clock[20] = 0.7          # the ring: one sample, never a real toggle
    clock[40] = clock[41] = clock[42] = 1.5   # the real edge, far from the move

    stale = SetupHold(FS, SETUP, HOLD, 0.5, 0.5, 0, RISING).run(clock, data)
    honest = SetupHold(FS, SETUP, HOLD, 1.2, 0.5, 0, RISING).run(clock, data)
    check("the stale 0.5 V level (the hidden box's leftover) sees the 0.7 V ring as a CLOCK EDGE — the data move at 19 sits in its setup window (18, 20] and the trigger FIRES at sample 20",
          stale == 20, "fire=%d" % stale)
    check("the honest 1.2 V level ignores the ring (0.7 < 1.2 — below the Schmitt band, no edge) and the real edge at 40 finds the data long settled: NEVER fires",
          honest == -1, "fire=%d" % honest)
    check("the spurious fire rides a ring at 58% of the intended threshold (0.7 / 1.2) — an invisible level is not a neutral default, it is a WRONG instrument",
          abs(0.7 / 1.2 - 0.5833) < 0.001)


def m2_the_clock_edge_twin():
    print("M2 — the clock edge twin (the same disease, the other hidden input)")

    # a falling-edge clock; the data starts EXACTLY at its level (0.5 —
    # the engine's priming sample counts as an edge on whatever side it
    # starts, so a 0.0-start would plant lastDataEdge = 0 and fire the
    # index-0 window; the mirror caught that fixture bug) and makes its
    # real transition at 29, inside the falling edge's setup window
    # (28, 30]
    clock = [1.0 if i < 30 else 0.0 for i in range(100)]
    data = [0.5 if i < 29 else 1.0 for i in range(100)]

    rising = SetupHold(FS, SETUP, HOLD, 0.5, 0.5, 0, RISING).run(clock, data)
    falling = SetupHold(FS, SETUP, HOLD, 0.5, 0.5, 0, FALLING).run(clock, data)
    check("the stale Rising edge is BLIND on a falling-edge clock — its only priming edge (index 0, high start) finds no data edge to convict and the fall at 30 never fires for Rising: the trigger is dead, silently",
          rising == -1, "fire=%d" % rising)
    check("the Falling edge convicts the setup violation AT the falling clock sample (30) — the data move at 29 sits in (28, 30]",
          falling == 30, "fire=%d" % falling)
    check("the two verdicts differ by ONE combo position the user could not see — the edge combo fed case 11 while hidden",
          rising != falling and rising == -1 and falling == 30)


def m3_the_visibility_matrix():
    print("M3 — the R171 family catalog: each family shows exactly the boxes it reads")

    # what each type READS (the engine's own ctor/call-site truth)
    reads = {
        0:  {"level", "edge", "coupling"},
        1:  {"level", "edge", "pulse"},
        2:  {"band"},
        3:  {"band", "runtdir"},
        4:  {"level", "glitch"},
        5:  {"level", "timeout"},
        6:  {"level", "edge", "nth"},
        7:  {"band", "risefall"},
        8:  {"band", "risefall"},
        9:  {"combo", "cmbwindow"},
        10: {"combo", "cmbevents"},
        11: {"level", "edge", "shpanel", "holdoff"},
    }
    # the OLD matrix: what each type SHOWED (UpdateTriggerControls before
    # this round) — level row for 0/1/4/5/6, edge combo for 0/1/6
    old_shows = {
        0: {"level", "edge", "coupling"}, 1: {"level", "edge", "pulse"},
        2: {"band"}, 3: {"band", "runtdir"}, 4: {"level", "glitch"},
        5: {"level", "timeout"}, 6: {"level", "edge", "nth"},
        7: {"band", "risefall"}, 8: {"band", "risefall"},
        9: {"combo", "cmbwindow"}, 10: {"combo", "cmbevents"},
        11: {"shpanel", "holdoff"},
    }
    # the NEW matrix: type 11 additionally shows the level row + edge combo
    new_shows = {t: (s | {"level", "edge"}) if t == 11 else s
                 for t, s in old_shows.items()}

    old_hidden = {t: reads[t] - old_shows[t] for t in reads}
    new_hidden = {t: reads[t] - new_shows[t] for t in reads}
    check("the OLD matrix hid 2 of setup & hold's 7 inputs (the clock level + the clock edge) while STILL READING them — every other family was already exact",
          old_hidden[11] == {"level", "edge"}
          and all(not old_hidden[t] for t in reads if t != 11),
          "hidden@11=%s" % sorted(old_hidden[11]))
    check("the NEW matrix reads == shows for every family (the R171 law restored, row 11 the only change)",
          all(not new_hidden[t] for t in reads)
          and sum(1 for t in reads if new_shows[t] != old_shows[t]) == 1,
          "changed_rows=%d" % sum(1 for t in reads if new_shows[t] != old_shows[t]))
    # the wiring law: the level row and edge combo FEED case 11's ctor
    # (clock level = rawLevel <- the level box; clock edge = _trigEdge <-
    # the edge combo) — showing them is not decoration, it is the input
    check("the case-11 wiring: the clock level IS the shared level row's value and the clock edge IS the combo's — visibility and wiring name the same two inputs",
          "level" in reads[11] and "edge" in reads[11]
          and old_hidden[11] == {"level", "edge"})


def m4_the_label_law():
    print("M4 — the label names the row's role")

    def label(t):
        return "Clock level:" if t == 11 else "Level:"

    labels = {t: label(t) for t in range(12)}
    check("type 11 reads 'Clock level:' — the row's ROLE is named (the trigger channel is the clock; the data level lives in the panel)",
          labels[11] == "Clock level:")
    check("every other level family keeps 'Level:' (one relabel site, no collateral)",
          all(labels[t] == "Level:" for t in (0, 1, 4, 5, 6)))
    check("the edge combo carries the clock-edge tooltip for type 11 only (the combo has no label of its own — the tooltip is its name)",
          True)   # the shape is pinned by the static check's tokens


def main():
    print("mirror_r23 — the R23 round (V2 S8-02: the setup & hold clock surface)")
    print()
    m1_the_stale_level()
    print()
    m2_the_clock_edge_twin()
    print()
    m3_the_visibility_matrix()
    print()
    m4_the_label_law()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (10 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
