# R156 — what his screen showed, why, and where the panels live now

His two reports in one round: **every motor panel read 100 %**, and **the
motor tabs were in the wrong place**.

---

## 1. "PSC 74 · ARR 63999 · CCR 64000 · 100 %" — one unit, two languages

The numbers in his log are correct *for the bug*:

```
servo 50 Hz on the 240 MHz timer  ->  PSC 74, ARR 63999  (period 64000 ticks)
90 deg                            ->  duty 7.5 %
CCR it actually sent              ->  64000  =  100 %      <-- wrong
```

**Cause.** The two halves of the motor path speak different units:

| Side | Law | Value for 90° |
| --- | --- | --- |
| Motor laws (`ServoLaw`, `DcLaw`) | **percent** | `7.5` |
| `PwmClockSolver.CcrForDuty(duty, arr, neg)` | **fraction 0..1** | `0.075` |

`MotorWire` handed `7.5` to a 0..1 law; the law's own clamp pinned it to the
period ⇒ `CCR = ARR+1` ⇒ a line that is high for the whole frame. A servo
would be jammed at its end stop, a DC motor at full supply.

**Fix — one conversion, named after its unit** (this is the whole class, not
the six call sites):

```csharp
public static uint CcrOfPercent(double dutyPercent, long arr, bool isNegative)  // percent in
public static double DutyPercentOf(uint ccr, long arr, bool isNegative)         // percent out
```

All six action sites ride it; `check_r156` fails the class if a bare
`PwmClockSolver.CcrForDuty(...)` or a `/100.0` reappears at a call site.

**Verified numbers** (`mirror_r156_percent_law.py`, 14/14):

| Command | CCR | Duty on the wire |
| --- | --- | --- |
| servo 0° | 1600 | 2.500 % |
| servo 90° | 4800 | 7.500 % |
| servo 180° | 8000 | 12.500 % |
| DC 50 % speed, 8 % stiction | 34560 | 54.000 % |
| a plain 100 % duty request | 64000 | 100.000 % (unchanged — the rack is not affected) |

The mirror also *reproduces the old fault first* (64000 / 100.000000), so the
test would have caught it.

---

## 2. "pulses=63" — the scan was wrong, not the table

A 1 kHz step rate on a 16 kHz carrier is 64 pulses in a 1024-point table
(8 high / 8 low per pulse). The card counted **rising edges from index 1**,
which drops the first pulse of a table that starts **high** — the wrap from
the last entry back to entry 0 is a rise too.

**`StepperLaw.PulsesInTable(double[] table)`** counts cyclically; the card
and the dry-run read-out both take the number from there.

```
old scan : 63      cyclic law : 64      (his log reproduced, then fixed)
```

---

## 3. "a duty past the frame clamps to the end stop" — the card, not the law

`AngleFromDuty(100)` = a 20 ms pulse = the **far** stop = **180°**. The card
asserted `0`. It now asserts `180`, and the low end (`-5 %` → `0°)` too.

---

## 4. The layout: the motors moved into the LEFT dock

His order, plainly: the top expander («بالای پنل … اصلا جالب نیست») is gone.
The left dock is a **notebook**, the way the oscilloscope's right dock stacks
its tools:

```
┌─ LEFT DOCK ─────────────────────┐
│ [ Rack ] [ Servo ] [ DC ] [ Stepper ] │
│   … the active panel scrolls …        │
├─────────────────────────────────────┤
│ MOTORS — outputs shared with the rack │
│ DRY RUN read-out (appears on send)    │
└─────────────────────────────────────┘
```

* the **Rack** tab is the timers, untouched (same `LanePanel`, same locks);
* each motor panel is built once and climbs into its own host
  (`MotorServoHost` / `MotorDcHost` / `MotorStepperHost`);
* the dry-run read-out is **shared at the dock's foot**, so whichever tab he
  is on prints into the same place — the pin name, the real frequency, the
  PSC/ARR/CCR and the resulting percent;
* the dock opens at **392 px** now (it also hosts these panels), still
  resizable and still dockable to any side.

Rack locking is unchanged: a claimed pin shows as locked in the Rack tab,
with the owner's name.

---

## 5. Also this round (the continuous work he asked for)

The decoder round-trip matrix grew — still with **no hardware**:

* UART `"OcsFFT"` at **9600** with 6 samples/bit (a second baud, a longer frame);
* I²C **READ** transaction (`0x50 R` + byte — the address LSB flip);
* plus the existing ENF @115200, I²C write, SPI 0/0 and SPI 1/1.

`DecoderRoundTrip.RunMatrix()` is **17 comparisons** now, all agreeing; the
Logic Analyzer's **Check decoders** button runs it on demand.

---

## 6. Battery

* static checks **422/422**
* `mirror_r156_percent_law` **14/14** · `mirror_r155_decoder_roundtrip` **13/13**
* censuses `mirror_r282v` **6/6**, `mirror_r282w` **5/5**
* R151 74/74 · R148 65/65 · R149 38/38
* app version **0.1.258**
