# R154 — motors, protocols, and the chart's end of data

Three orders in one round: finish the Digital Output display bugs, add
DC / servo / stepper control inside the instrument, and implement the
other wire protocols (bench test deferred to the logic-analyzer round).

---

## 1. The display bugs (his «ران پترن‌ها روی چارت آپدیت نمی‌شه»)

Found, and each one had a different cause:

| What he saw | The cause | The fix |
| --- | --- | --- |
| The chart only redraws after moving the period/slider | the render was called ad-hoc from a dozen sites; the pattern **stop** path repainted nothing, and a **refused** upload left the old picture | one owner: `RequestPreview()` — a coalesced, signature-gated repaint. Every mutation requests it |
| Pressing Run pattern sometimes did nothing | `if (_applyBusy) return;` — a Run pressed during a Live burst was **silently dropped** | the action is **queued** (bounded, per row) and runs the moment the wire frees; the hint says so |
| The new design appeared a second late | `PatternDuties` was baked, sent, and only repainted on the echo | the bake repaints **immediately**; the echo repaints again (badge/readout) |
| The lane still looked busy after Stop | Stop never repainted | Stop repaints (`· off` badge, the design stays drawn — the R152 law) |
| The END OF DATA mark came once and vanished | the marker sat exactly **on** the last sample, i.e. under the right axis edge, and the fit ended on that same second | a **NO-DATA zone**: a 6 % pad, a red dashed boundary, a translucent band and a label inside it; every view is clamped to the zone's far edge |
| The view looked like a "discharging capacitor" after the end | AUTO-range was re-deciding the window on every `Clear`+`Append`, so the axis could show a partial extent | the axis now **always** leaves `AutoRange`; `Clear`+`Append` is one `SuspendUpdates` batch; a changed loop length (>20 %) refits |

**The new chart vocabulary** (Digital Output):

* red dashed line = the last second that carries data;
* translucent red band to its right = **no data** (you can zoom there, it stays
  labelled, so the boundary is never guessed);
* the view cannot be panned or zoomed past the band — the void is not a place;
* `Fit` returns to exactly `[0, data end + 6 %]`.

---

## 2. Motors — and the firmware truth that shaped them

The firmware has **one DMA pattern per timer** (`enf_pwm.c`: `pat_by_tim`),
and the frequency (PSC/ARR) is **per timer** too. Any design that ignores
this would "work" in the preview and fail on the bench, so the planner
encodes it:

| Motor | What it needs | Why it fits |
| --- | --- | --- |
| **Servo** (up to 5) | one output, 50 Hz carrier, 0.5–2.5 ms pulse | the pulse **is** a static duty (2.5–12.5 %): no DMA, no CPU, holds by itself |
| **DC** | PWM + DIR (2 outputs) | static duty + a static level; the S-curve ramp is a host sequence |
| **Stepper, driver mode** (STEP/DIR) | 2 outputs, STEP on a DMA-capable pin | a 50 % square **table** on the pattern engine = an exact pulse train with **zero CPU** |
| **Stepper, 4/5-wire** | 4 outputs on one timer | phase rows are four static duties; one pattern per timer means true microstepping is the **next firmware phase**. The app states the ceiling (`400 steps/s`) instead of pretending |

### What the app does now

A **MOTORS** expander inside Digital Output (collapsed by default) with three
tabs:

* **Servo** — *Add servo* claims the next free output; a 0–180° slider sends
  one `SET_PWM` per move; the readout names the pulse in µs, the duty, and the
  timer's real **resolution** (degrees per CCR count). *Centre all* is the safe
  park.
* **DC motor** — *Add DC motor* claims PWM + DIR; the speed slider sends
  duty + direction; the readout shows the effective duty (with the 8 %
  stiction floor), the estimated RPM from Vs/Kv/Ω, and the **stall current**
  the driver must survive. *Coast* = duty 0, *Brake* = full duty on the same
  direction.
* **Stepper** — pick the wiring first, then *Add stepper*. Driver mode uploads
  a pulse table (the RPM box is converted to an exact step rate inside a
  16 kHz / 1024-point carrier; the app rounds to a whole number of pulses and
  says the achieved RPM). Four-wire mode drives the phase rows and refuses
  past the honest ceiling.

**One owner per pin**: a claimed output is **locked in the rack** (its tick,
fader, pattern kind and Run are disabled, and its readout says who owns it).
`Release` gives the pins back. Every motor command rides the R153 FIFO, so a
motor send can never interleave with a rack Apply or a Live burst.

---

## 3. Protocols (implemented; bench test after the logic analyzer)

`Core/Signals/ProtocolWire.cs` bridges the lane builders (I2C, SPI — R196)
to **real pins** through the same DMA pattern engine, and adds the third:

* **I2C** — SCL + SDA; the master's frame with the ACK slot driven low;
* **SPI** — SCLK / MOSI / CS, all four modes;
* **I2S** — BCLK / WS / SD, Philips format, MSB-first, one-bit WS offset.

The law that makes it honest: **every wire of a bus must sit on ONE timer**
(the bit clock is one rate and the frequency is per timer). `ProtocolWire.Build`
refuses otherwise, names the two timers, and the payload ceiling is computed
from the 4096-point table (`MaxPayloadBytes`).

**Honest limits, stated in the file:** I2C's SDA is bidirectional and a
push-pull PWM pin cannot release it — a correct master needs the open-drain
stage (next output phase); SPI/I2S here are unidirectional (a generator can
only push; reading needs a capture channel); I2S is bounded to ~32 samples per
table by the 4096-point ceiling — enough to prove the format, not to stream
audio.

The formats are pinned by self-test cards (bit order, framing, the one-timer
refusal, the payload ceiling) so the bench round verifies **electrical**
behaviour, not our arithmetic.

---

## 4. The self-test crash (his log) — closed

`Points must be 1..1024, got 4096` came from `EnfProtocol.PwmPatternMaxPoints`,
the **sixth** home of the table ceiling and the only one R152 did not compare.
It is `4096` now, `check_r152` compares all six homes, and the device card
still uploads the full 4096-point table.

---

## 5. Battery

* static checks: **420/420**
* censuses: `mirror_r282v` 6/6, `mirror_r282w` 5/5 (the new files are clean —
  no dead member, no orphan)
* mirrors: R151 74/74 · R148 65/65 · hw_proto 154/154 · R149 38/38
* app version **0.1.256**
* **C#/WPF build is not available in this sandbox** — the compile status is
  static checks + line review, never a claim of a build.
