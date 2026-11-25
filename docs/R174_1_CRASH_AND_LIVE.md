# R174.1 — the crash, the frozen preview, and a live record that moves (0.1.278)

His bench, three sentences, three independent roots — and the first one was
mine, introduced by R174.

## 1. The popup: `Data has been Appended … unsorted in the X-Direction`

The R174 pooled paint emitted, for every min/max block, its bar and then its
**exclusive** end:

```
(x_s, lo) (x_s, hi) (w1 * dt, level)     <- w1*dt is one sample PAST the range
…
(w1 - 1) * dt, level                     <- the end anchor: DECREASING
```

SciChart refuses a decreasing append, threw, and `ShowCapture` never finished —
so the chart kept the **previous** picture. A frozen picture that changes only
when some other combination happens to paint is exactly the "the repeats
control depends on the frequency" he then measured.

Fixed twice over:

* every block ends on its **own last sample**, `min(e, w1) - 1`;
* `EmitInto` clamps any future stray x to the previous one (the class cannot
  reach the chart again), and the static check pins both lines.

## 2. The repeats control, for real this time

Two things still lied after R174, both display-side:

* the view kept an old zoom through a span change when the change was under
  20 %. The **view** decides how many loops the eye counts, so a 2× span
  change looked like nothing. A span that moved at all is now fitted;
  the user's zoom still survives an edit that keeps the span (its R148 law).
* the ceiling was a flat 4 000 000 ticks, and one loop of a 4096-entry table
  at 20 kHz is **98 000 000** ticks — so every real pattern was refused and
  the preview fell back to a bare carrier. The ceiling is the **sample
  budget** now (`131 072 × the full-resolution step`) and the refusal is
  reserved for a loop that cannot be drawn at all.

And the preview **says what it drew** (`PreviewFacts`): repeats × design unit =
window, the span, the integer sample step, the point count. A picture that
disagrees with that line is a bug with a name, not an opinion.

## 3. The Logic Analyzer: live means live

| his report | root | the law now |
|---|---|---|
| "the chart doesn't advance; the signal crawls, I have to drag it" | every tick repainted the same 32 768-sample **tail** at t0 = 0 | the paint lands at the samples' **absolute** time and the axis window rides the newest sample |
| "when I pan it should stop, End should bring it back" | no follow state existed | `_liveFollow`: pan/zoom releases it (the frame stands still, the record keeps filling), **End** re-arms it |
| "Fit and End do nothing" | both returned early — the record lives in the **ring**, not in `_capture` | both know the live ring; Fit shows the whole live record and pauses |
| "any depth gives 32 ms" | the live loop armed the board's whole budget (24 576 samples ≈ 24.6 ms, tail 32 768 ≈ 32.8 ms) and ignored the combo | `LogicLaws.LiveChunk(depth, boardBudget)` — the chunk **and** the readout follow the depth |
| "Stop takes 3–4 seconds" | `Join(4000)` over a `Thread.Sleep(settle)` nobody could interrupt | the settle is 20 ms slices that check an abort door; the join is 600 ms |
| "the clock is fixed" | it was 32.8 ms of record, always | the window is the depth's own duration, and the time axis already derives its unit (s/ms/µs/ns) from the visible span |

Also, the lanes **name their MCU pins** — `D0 · PH8` … `D7 · PH15`, `D8 · PD2`
… `D13 · PD7` — and the two lanes this board cannot sample (D14/D15) are
dimmed rather than implied.

## Proof in this tree

* `mirror_r174_1_preview_and_live.py` — **15/15**: the window is exactly
  `periods` design units for 1 kHz … 200 kHz, tables 8/64/4096 and periods
  1/2/4/8/16; the old law's 1-vs-2 collapse is reproduced; the old pooled emit
  is shown to append past its own end anchor while the new one never
  decreases; the live depth/duration/follow/pause/End laws are arithmetic.
* Core self-test: two cards (`LiveChunk`, `SecondsFor`).
* `static_checks.py` — the block end, the guard, the abs-fit, the absolute
  paint, the abortable settle and the facts line are all pinned.

## Still open (said plainly)

* **per-lane enable** — the wire protocol's granularity is the group mask
  (Port H / Port D), so a per-lane tick can save the host's painting and
  decoding but not the board's transfer; it needs the chart's lane mask and
  the decoder scope, which is its own round;
* **the per-lane noise filter** (glitch width / maximum rate, default off) —
  a Core law plus its UI, next.
