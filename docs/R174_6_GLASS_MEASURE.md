# R174.6 — the glass box measures with the table's own law (0.1.283)

His rule, all along: **two engines that measure one thing will drift, and the
screen is what he believes.** The «add measurement» card and the Lane stats
table both measured lanes, and they disagreed:

| what the card printed | what the law says |
|---|---|
| `f = (edges / 2) / span` | 20 % wrong on a window holding 2.5 periods (800 Hz instead of 1 kHz), and blind to any duty other than 50 % |
| min/mean/max over runs the region **cut** | a partial pulse is not a pulse — it is not in the min |
| `0` where nothing could be measured | `n/a` (a window with no complete period has no frequency) |
| lane list as bare `D0..D13`, every lane | the board's fourteen lanes, named by MCU pin, only the ones read |

## What changed

`LaneMeasurements.MeasureRange(capture, lane, firstSample, lastSample)` —
the whole-round law, windowed. The card now calls it, so the table and the
card are **bit-identical** for the same window.

Three honesty rules, same as the table:

* **complete pulses only** — a pulse the window cuts is not in the statistics;
* **`n/a`, never 0** — no complete period ⇒ no frequency; no complete high
  pulse ⇒ no high statistics;
* **the duty is the window's own proportion** (high samples ÷ window samples)
  with its resolution (`100 / window samples`) stated, because that is the
  question a window asks. The record's duty keeps the R149 rise-to-rise span
  law, and both carry their own resolution.

A switched-off lane in the card answers honestly — *"is switched off on the
Lanes page — nothing is read there"* — instead of measuring what nobody reads.

## Proof in this tree

* `mirror_r174_6_glass_measure.py` — **8/8**: a window of a clean square reads
  the same frequency and duty as the record; the old estimate is 20 % off on
  a 2.5-period window while the period law is exact; a window that cuts both
  ends reports only the complete pulses it holds; a window with no period has
  **no** frequency; a flat lane is 100 % duty with no pulses; the resolution
  is `100/span`; a 25 % square reads 25 % duty; and the table's row and the
  card's row for one window are identical.
* Core self-test: three cards.
* `static_checks.py`: the windowed law, the `n/a` formatter, the period line,
  the switched-off lane's answer, the bounded lane list — and the old
  `AddRun` accumulator must be gone.
