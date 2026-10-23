# R174.3 — the lane page reaches the files, and a pattern states its own numbers (0.1.280)

## 1. The lane page is not just a picture

His two asks from R174.2 had a third half he did not have to say out loud:
**a lane that is switched off must not reappear in the outputs.**

* **CSV** (`LogicCsvExport`): the header says how many of how many lanes are
  written and names each one's MCU pin (`D3 · PH11`); an off lane is not a
  column. Both writers (lossless run-length and the uniform grid) take the
  mask.
* **VCD** (`VcdExport`): an off lane is not a net — no `$var`, no initial
  value, no change line.
* **Decoders**: an instance whose **pins** are switched off is not run, and
  the summary counts the skips: `N skipped (its pins are switched off on the
  Lanes page)`. Decoding a lane nobody reads would be a green tick on a
  fiction.
* The **trigger** already skips them (R174.2).

The pin map itself has **one home** now — `LogicLaws.PinName / LaneName` — so
the rail, the Lanes page, the CSV header and the VCD cannot drift apart.

## 2. His doubt: is the frequency on the pin the frequency on the screen?

`PatternTruth` answers it with arithmetic instead of reassurance:

```
carrier = timerClock / ((PSC+1) · (ARR+1))     the pin's frequency
update  = carrier                              one table entry per carrier period
loop    = points / carrier                     the table's length IS a time
perPoint= 1 / carrier                          the smallest shape the carrier can paint
```

So a 4096-point table at 20 kHz is a **204.8 ms loop of 50 µs points**, and a
4 kHz shape on a 1 kHz carrier is **impossible** — the carrier is the update
rate, and no table can beat it. The preview's facts line prints all four
numbers (plus the solver's own ppm) beside its window arithmetic, and a
timer with no DMA request (TIM12 on this MCU) is refused **by name** instead
of silently falling back.

## Proof in this tree

* `mirror_r174_3_pattern_truth.py` — **8/8**: carrier == update; 4096 at 20 kHz
  = 204.8 ms / 50 µs; the loop is inversely proportional to the carrier; a
  slow carrier cannot paint a fast shape; the ppm is carried; the divider is
  the solver's `(PSC+1)(ARR+1)`; the preview's design unit and the pattern's
  loop are the same ticks; an empty table or no carrier is a named refusal.
* Core self-test: four cards of the same law.
* `static_checks.py` — the masked CSV/VCD, the decoder skip, the one pin home
  and the facts line are pinned; `verify_checkout` carries three R174.3
  markers.
