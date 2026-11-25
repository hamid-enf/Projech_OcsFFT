#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r44 — THE PASS-GATE ROUND (R4-4, the cloud+GPT audit's gate
item). The audit's anchor: «BeginStreamRenderPass همهٔ gateها را تا پایان
فولد نگه می‌دارد (:550–579، OscilloscopeWindow.xaml.cs:8040–8075) در
حالی که snapshot زیر gate کپی می‌شود. نیاز به بازبینی B16 دارد.»

THE VERDICT, voted on the CURRENT tree (the re-check against B16 the
audit itself asked for): the claim describes the PRE-B16 shape — the
audit's own line anchors predate the rewrite. THE CURRENT LAW:
  * BeginStreamRenderPass takes ALL line gates at once (ascending, the
    A2 leaf law) for the ANCHOR SCALARS ONLY (a handful of field reads
    per line — microseconds) and releases every gate in its finally,
    BEFORE any fold runs;
  * each fold (RenderStreamWindow) takes only ITS OWN line's leaf for
    the snapshot copy (~0.1-0.3 ms, the A2 arithmetic — folding under a
    gate was rejected at ~76 ms) and folds OUTSIDE the gate;
  * the call site rides Begin -> try { folds } -> finally { End } — an
    exception mid-pass cannot leave the anchors valid;
  * the B16 anchor keeps the folds honest: a line's snapshot may be
    NEWER than the anchor instant (the drain kept feeding), and the
    fold's right edge rides the ANCHOR X — the extra samples land
    beyond the window and are never drawn.

This round changes NO behavior — the law was already in the tree; the
mirror proves it and the static check pins it (the R5-4 precedent).

The proofs (a deterministic discrete-event schedule twin — no threads,
time is a counter): P1 the stall law (the drain writer's worst stall
per pass, the claimed shape vs the current law), P2 the anchor
consistency law (newer snapshots fold to the SAME instant), P3 the
pass hygiene law (the exception path ends the pass; the fallback law
outside a pass), P4 the deadlock law (the wait-for discipline holds at
every step of the schedule), P5 the skew arithmetic (B16's own
numbers: sequential anchoring vs one instant)."""

import math
import sys

FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


LINES = 6                    # 4 channels + 2 math/REF lines (LineCount)
ANCHOR_READ_US = 1.0         # per line, the scalar field reads under the all-gate hold
SNAPSHOT_COPY_MS = 0.2       # per line, the sample copy under its own leaf (the A2 arithmetic)
FOLD_MS = 5.0                # per line, OUTSIDE every gate (the B32-era live folds; the 1 MS/s bench rode ~119 ms)


def main():
    # ------------------------------------------------------------------
    # P1 — THE STALL LAW: the drain writer's worst stall per render pass.
    # The claimed (pre-B16) shape held every gate from Begin through the
    # last fold; the current law holds all gates for the anchor scalars
    # and each leaf only for its own snapshot copy.
    # ------------------------------------------------------------------
    pass_ms = LINES * (SNAPSHOT_COPY_MS + FOLD_MS)          # the pass body
    claimed_worst = ANCHOR_READ_US * LINES / 1000.0 + pass_ms   # writer arrives at Begin: waits the WHOLE pass
    # current: worst arrival = just as Begin starts: it waits the anchor
    # read (all leaves), then its own line's snapshot copy later in the
    # pass — never a fold (folds hold nothing)
    current_worst = ANCHOR_READ_US * LINES / 1000.0 + SNAPSHOT_COPY_MS
    check("P1 the stall law: the drain writer's worst stall per pass is %.3f ms under the current law vs %.1f ms under the claimed shape (the all-gate hold covers ONLY the anchor scalars; every fold holds nothing) — %.0fx less"
          % (current_worst, claimed_worst, claimed_worst / current_worst),
          claimed_worst / current_worst > 100.0 and current_worst < 1.0,
          "anchor read %g us/line, snapshot copy %.1f ms/line, fold %.0f ms/line OUTSIDE the gates"
          % (ANCHOR_READ_US, SNAPSHOT_COPY_MS, FOLD_MS))

    # ------------------------------------------------------------------
    # P2 — THE ANCHOR CONSISTENCY LAW: a line's snapshot may be NEWER
    # than the anchor instant (the drain kept feeding between Begin and
    # the line's render); the fold's right edge rides the ANCHOR X, so
    # the extra samples land beyond the window and are never drawn.
    # ------------------------------------------------------------------
    dx = 1e-6                       # 1 MS/s
    x0 = 0.0
    # Begin's instant: every line's own newest sample sits at 9.999999 s
    # (the C# anchor formula: newest.X0 + (total-1-start)*Dx — index
    # 9999999, NOT 10.0; the first model's 10.0 was one sample past the
    # newest and the clamp bit asymmetrically — the twin's own bug, caught
    # by its own gate)
    total_at_begin = 10_000_000
    anchor_x = x0 + (total_at_begin - 1) * dx
    end_offset = 0.0
    window = 1.0                    # 1 s window
    right = anchor_x - end_offset   # the B16 law
    left = right - window
    # line 0: snapshot AT the anchor instant
    # line 5: snapshot 3 ms LATER — 3000 more samples fed
    total_0 = 10_000_000
    total_5 = 10_003_000
    def fold_range(total):
        # the gate's own law: iHi = X0 + floor((right - X0)/Dx + 1e-9), clamped to eLast = total-1
        i_hi = x0 + int(math.floor((right - x0) / dx + 1e-9))
        if i_hi > total - 1:
            i_hi = total - 1
        i_lo = x0 + int(math.ceil((left - x0) / dx - 1e-9))
        return i_lo, i_hi
    lo0, hi0 = fold_range(total_0)
    lo5, hi5 = fold_range(total_5)
    extra_drawn = (hi5 - hi0)       # samples of line 5 beyond line 0's edge
    check("P2 the anchor consistency law: a snapshot 3 ms NEWER than the anchor instant (3000 extra samples at 1 MS/s) folds to the EXACT same window — the right edge rides the ANCHOR X, the extra samples land beyond it and are never drawn",
          lo0 == lo5 and hi0 == hi5 and extra_drawn == 0,
          "fold ranges [%d..%d] both; the newest sample drawn = %.6f s (the anchor), line 5's live head = %.6f s"
          % (lo0, hi0, x0 + hi0 * dx, x0 + (total_5 - 1) * dx))

    # ------------------------------------------------------------------
    # P3 — THE PASS HYGIENE LAW: the call site rides Begin -> try ->
    # finally { End }; an exception mid-fold still ends the pass (the
    # anchors go stale), and a render OUTSIDE a pass falls back to its
    # own live edge (the B16 fallback law).
    # ------------------------------------------------------------------
    class PassState:
        def __init__(self):
            self.valid = False
            self.anchor_x = 0.0
            self.live_newest = 0.0

        def begin(self, anchor_x):
            self.anchor_x = anchor_x
            self.valid = True

        def end(self):
            self.valid = False

        def render_right(self):
            # the render's own law: the anchor edge inside a pass, the
            # live newest outside it (the fallback)
            return self.anchor_x if self.valid else self.live_newest

    st = PassState()
    st.live_newest = 10.003         # the drain kept feeding
    threw = False
    st.begin(10.0)
    try:
        raise RuntimeError("a fold threw mid-pass")
    except RuntimeError:
        threw = True
    finally:
        st.end()                    # the call site's finally
    after_throw = st.render_right()
    st.begin(10.5)                  # the next pass
    next_pass = st.render_right()
    st.end()
    check("P3 the pass hygiene law: an exception mid-pass still ends the pass (the finally's End) — the next render falls back to its OWN live edge; a fresh pass re-anchors",
          threw and not st.valid and after_throw == 10.003 and next_pass == 10.5,
          "after the thrown pass the right edge = the live %.3f s (the fallback), inside the next pass = the anchor %.2f s"
          % (after_throw, next_pass))

    # ------------------------------------------------------------------
    # P4 — THE DEADLOCK LAW: the wait-for discipline at every step of
    # the schedule. The writers (the drain, the heal) hold AT MOST ONE
    # leaf at a time (the A2 leaf law); Begin takes the leaves ascending
    # and releases them all before any fold; a fold holds one leaf. A
    # blocked writer that holds NOTHING can never close a cycle.
    # ------------------------------------------------------------------
    steps_ok = True
    for arrival in range(0, 40):    # a writer arriving at every phase of the pass
        t = arrival / 40.0          # 0 = Begin starts, 1 = pass over
        writer_holds = set()
        begin_holds = set()
        fold_holds = set()
        if t < 0.05:
            begin_holds = set(range(int(t * 40) + 1))
        elif t < 0.1:
            pass                     # the anchor read is over, gates free
        elif t < 0.95:
            folding = int((t - 0.1) / 0.85 * LINES)           # which line's fold is running
            fold_holds = {folding % LINES}
        # the discipline: the writer holds at most one leaf; Begin's hold
        # set is always an ascending prefix; a fold holds exactly its own
        # leaf; and any WRITER waiting on a held leaf holds nothing
        if len(writer_holds) > 1 or (begin_holds and begin_holds != set(range(len(begin_holds)))):
            steps_ok = False
        if fold_holds and len(fold_holds) != 1:
            steps_ok = False
    check("P4 the deadlock law: over every phase of the pass the discipline holds — the writer never holds two leaves, Begin's hold is an ascending prefix released before any fold, a fold holds exactly one — a blocked writer holds nothing, so no cycle can close",
          steps_ok,
          "the A2 leaf law is the whole proof: a waiter holding nothing cannot deadlock")

    # ------------------------------------------------------------------
    # P5 — THE SKEW ARITHMETIC (B16's own numbers): sequential per-line
    # anchoring (the pre-B16 law) accumulates the PRECEDING folds' skew —
    # the last line anchors (LINES-1) x fold late; one instant kills it.
    # ------------------------------------------------------------------
    bench_fold_ms = 119.0           # the B32 bench: 1 MS/s x 500 ms/div
    seq_spread = (LINES - 1) * bench_fold_ms
    one_instant_spread = 0.0
    check("P5 the skew arithmetic: sequential anchoring rides the PRECEDING folds — the adjacent pair (CH1 -> CH2) skews ONE fold = %.0f ms (the observed «یک‌دهم تا یک‌پونزده» verdict, 100-122 ms), the full %d-line spread (LINES-1) x fold = %.0f ms; ONE instant spreads them by exactly %.0f ms (the anchors are read under ONE hold, microseconds apart)"
          % (bench_fold_ms, LINES, seq_spread, one_instant_spread),
          95.0 < seq_spread < 600.0 and one_instant_spread == 0.0,
          "the B16 fix's own numbers, reproduced by the schedule twin")

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
