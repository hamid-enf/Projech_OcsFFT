# R174.9 — the glass card follows the live door too (0.1.286)

His class of bug, the third time: **the picture and the readout disagree.**
A glass card added DURING **Live** read `—` forever — the card only knew the
**capture**, and during Live there is no capture, only the ring.

## The law

A **capture** reads the capture; **LIVE** reads the live **tail** — the
region's absolute time intersected with the window the chart paints this
tick. A region that has fallen behind the ring says so, never a stale `—`.

The card, the table (R174.8) and the chart are now **one law**: the same
window, the same numbers, whichever door the record came through.

## Proof in this tree

* `mirror_r174_9_live_card.py` — **5/5**: a card on a capture measures the
  capture; a card during live measures the live tail; the card's live
  numbers equal the chart's for the same window; a region behind the live
  window reports None (it says so); and a region that starts before the
  window is clipped, not moved.
* Core self-test: one card.
* `static_checks.py`: the card's source door, the shared tail, the clip,
  the live tick's re-measure, and the fallen-behind region's answer.
