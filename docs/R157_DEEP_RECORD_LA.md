# R157 — the build fixed, and the Logic Analyzer's deep record

Two things: **his one compile error**, and the first industrial round on the
Logic Analyzer — deep records + a record navigator, the thing he named
(«عمق رکورد دیتا رو داشته باشیم که چارت عقب رو کنیم … کنترلش خیلی راحت باشه»).

---

## 1. `CS0029` — one line, one law

```
SelfTestCases.cs(40498): cannot convert MotorWireAction[] to MotorWireAction
```

`MotorWire.Dc` returns **two** actions — the PWM one and the DIR one (a DC
motor needs both lines). The card took the array as if it were one action.
It now pins the pair's shape *and* reads the duty off the PWM action:

```csharp
MotorWireAction[] dcActions = MotorWire.Dc(dcSlot, 54 %, forward, …);
SelfTest.Check(dcActions.Length == 2 && dcActions[1].Ccr == dcActions[1].Arr + 1,
    "R157: a DC run sends two actions — 54 % PWM and a FULL DIR line");
```

---

## 2. Deep records

| Depth | Memory (4 B/sample) | Duration at 1 MS/s |
| --- | --- | --- |
| 1,000 | 0.004 MB | 1 ms |
| 10,000 | 0.04 MB | 10 ms |
| 100,000 | 0.4 MB | 100 ms |
| **1,000,000** | 3.8 MB | **1 s** |
| **5,000,000** | 19.1 MB | **5 s** |

The line beside the depth combo says all three numbers **before** he presses
Capture — no surprise allocation, no silent truncation. The chart itself
already emits only *edges* (two points per transition), so a deep capture
costs memory, not a slow paint.

---

## 3. The RECORD NAVIGATOR — the whole capture, always in sight

A new strip under the chart (a `RecordNavigator`, ~46 px) draws:

* **the density profile of the entire record** — how many lane transitions
  land in each pixel column, drawn **log-scaled** so a quiet half of the
  record is as readable as a busy one;
* **the live view window** as a bright glass with two edge handles;
* one caption line: `record 5 ms · window 250 µs · 5 % of the record`.

Control (the same idioms as Saleae / sigrok):

| Action | Result |
| --- | --- |
| click outside the glass | centre the view there |
| drag the glass | pan (clamped to the record) |
| drag its left/right edge | zoom, the other edge stays put |
| mouse wheel | zoom around the pointer |
| double-click | fit the whole record |

It is **two-way**: every pan/zoom of the chart moves the glass, and every
drag of the glass moves the chart. The profile is one `int` per column — a
5 M-sample record adds a few kilobytes here, never megabytes.

## 4. Navigation from the keyboard (and two buttons)

| Key | Action |
| --- | --- |
| `Home` / `End` | the start / the newest sample |
| `F2` | fit the whole record |
| `←` / `→` | pan a tenth (with `Shift`: a full page) |
| `+` / `−` | zoom in / out around the centre |

`Fit` and `End` buttons sit next to `Clear` in the toolbar for the same two
jumps without a keyboard. Every one of them prints a one-line hint so the
state is never a guess.

---

## 5. What this round did NOT do (and the next two, named)

* **Digital Output**: the remaining gap is *persistence* — the rack (8 rows +
  their patterns) has no save/load yet, so a tuned setup dies with the
  window. Next round: a `.rack` file (rows, formulas, pattern tables, motor
  claims) with a version byte and an honest refusal for a foreign file.
* **Logic Analyzer, next**: protocol triggers that ride the decoders (e.g.
  "stop when I²C address 0x50 is written"), and a measurement read-out on
  the navigator's glass (edges-per-pixel in the visible window).

---

## 6. Battery

* static checks **423/423**
* `mirror_r157_record_navigator` **16/16** (the density profile, the click /
  drag / edge / wheel laws, the depth arithmetic — and one of the sixteen was
  *my own* wrong assertion about the wheel law, corrected: the production
  code was right; the honest note stays here)
* `mirror_r156_percent_law` **14/14** · `mirror_r155_decoder_roundtrip` **13/13**
* censuses `mirror_r282v` **6/6**, `mirror_r282w` **5/5**
* app version **0.1.259**
