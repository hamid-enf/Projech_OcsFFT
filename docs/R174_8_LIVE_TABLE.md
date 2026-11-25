# R174.8 — the measurement table follows the live door (0.1.285)

His standing class of bug, again: **the picture and the readout disagree.**
The measurement table measured the **capture** and went stale the moment
**Live** started — the chart painted the live ring while the table still
showed the last capture (or "no record").

## The law

A **capture** measures the capture; **LIVE** measures the live **tail** — the
SAME window the chart paints this tick, so the table and the picture can
never disagree.

* the live tail is `LiveViewSamples` (32 768) — never a full-ring snapshot
  per tick (a 6 M-sample copy every 80 ms would starve the paint);
* the status line names which door it measured — `… at 1.00 MS/s (live)`;
* the glass cards still read the capture (a region is a window in absolute
  time, and the live ring is not a capture) — the table is the record's
  meter, the card is the window's.

## Proof in this tree

* `mirror_r174_8_live_table.py` — **5/5**: a capture measures the capture;
  live measures the live tail; the table's live numbers equal the chart's
  for the same window; the door is exclusive (a capture reads the capture,
  not the ring); and the tail is the NEWEST samples.
* Core self-test: one card (the record measure and the live-window measure
  agree on the same signal).
* `static_checks.py`: the source door, the shared tail, the live tick's
  re-measure, and the status line's door name.
