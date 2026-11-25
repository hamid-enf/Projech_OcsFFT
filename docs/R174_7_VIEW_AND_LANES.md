# R174.7 — the two named open items, proven rather than assumed (0.1.284)

Two things this session kept naming as "next". Both turned out to be laws of
the chart already — so this round **pins** them instead of rebuilding them.

## 1. The X-axis window is the record's own span

A window that was a fixed number of seconds did not survive a depth or a
rate change (R174.1's root: "any depth gives 32 ms"). The chart's window is
now the retained capture's own span, and the time-axis **unit** follows the
visible span (s / ms / µs / ns) — so a 512-sample record at 1 MS/s opens as
512 µs and a 262 144-sample record at 100 kS/s opens as 2.62 s.

## 2. A view change re-emits EVERY lane

`EmitLanesForRange(w0, w1)` walks `for (int lane = 0; lane < LaneCount;
lane++)` — every lane's edge list is rebuilt from the NEW window on every
zoom/pan, so no lane is left painting the previous window's edges (the
"the picture and the readout disagree" bug). A flat lane still gets its own
(empty) edge list — it is never skipped.

The live follow rides the same wiring: a **user** view change releases the
follow (the frame stands still, the record keeps filling); **End** re-arms
it; the follow's own programmatic push does **not** release it (R239).

## Proof in this tree

* `mirror_r174_7_view_and_lanes.py` — **12/12**: the span law across
  depths and rates; the axis unit follows the span; a zoom re-emits all
  fourteen lanes; lane 0's edges after a zoom are exactly the transitions in
  the new window; a flat lane gets its own edge list; the live follow
  releases on a user view change, re-arms on End, and is NOT released by its
  own push.
* Core self-test: two cards (`LogicLaws.SecondsFor`).
* `static_checks.py`: the emit's all-lane walk, the view-change re-derive,
  the record-span window, the data-end, and the follow's release/re-arm.
