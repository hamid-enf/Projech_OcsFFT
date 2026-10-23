# R174.5 — the lanes are measured with real numbers (0.1.282)

His order, verbatim: «اینا را هم بایستی وقت داده بشن با داده واقعی».

## What was wrong

The Lane stats tab printed **sample counts** (`min/max H` in samples) and ran
over **every** lane — including the ones the Lanes page had switched off. The
rich, honest report (`LaneMeasurements`, R154) existed in Core and was only
ever used by the self-test.

## What it is now

A **measurement table**, one row per lane that is actually read:

| column | meaning |
|---|---|
| lane | `D3 · PH11` — the MCU pin, from the one map |
| edges | every transition in the record |
| f | rise-to-rise frequency, in the unit that fits (Hz/kHz/MHz) |
| duty | the span-ratio duty, with its one-sample resolution |
| high min/mean/max | complete high pulses, in µs/ms/s |
| low min/mean/max | complete low pulses |
| period mean | rise-to-rise period |

Three laws ride with it, all inherited from R154 and now visible:

* **only complete pulses** — the leading level and any pulse the capture cuts
  off are never invented;
* **`n/a`, never 0** — a lane that never toggles, or a pulse that does not
  exist, says so;
* **seconds, not counts** — a sample count is a property of the rate, and the
  rate is the user's (R174.4).

**Measure lanes** runs it over the whole record; **Save CSV** writes the same
table: twenty named columns (`LaneMeasurementExport.Columns`), the rate and
each lane's pin in the header, `n/a` for anything that cannot be measured, and
only the lanes the analyzer reads.

## Proof in this tree

* `mirror_r174_5_lane_measure.py` — **9/9**: a clean 1 kHz square reads
  1 kHz / 50 % / 500 µs; the edges sit at 0.5 ms and 1.5 ms; a record cut
  mid-pulse does not invent the trailing pulse; a flat lane is `n/a`; the same
  shape at 100 kS/s and 1 MS/s reads the same **seconds**; two lanes of one
  record measure independently; the mask decides who is in the table; the
  file's twenty columns and its pin map.
* Core self-test: three cards.
* `static_checks.py`: the law, the mask, the unit formatting, the two buttons
  and the status line.
