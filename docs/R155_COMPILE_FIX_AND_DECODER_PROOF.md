# R155 — the build fixed, and the decoders proved without a wire

Two things this round: **the six compile errors** from his `dotnet build`,
and the work he asked for next — with **no motor hardware on the bench**
(his rule), so the motor path is exercised **dry**, and the protocols are
proved through the **decoders the logic analyzer already runs**.

---

## 1. The build (six × CS0266)

```
MotorWire.cs(61,23): error CS0266: Cannot implicitly convert 'long' to 'uint'
```

The PWM solver speaks `long` for ARR (`PwmClockPlan.Arr` — a 32-bit timer can
reach 2³²), while the wire plan carries `uint` (`EnfPwmPatternRequest` field
layout). Six action sites assigned it directly.

**The fix is one converter pair, not six casts:**

```csharp
public static uint ArrOf(long arr)                                  // clamp 1..uint.MaxValue
public static uint CcrOfPercent(double dutyPercent, long arr, bool isNegative)  // see R156
```

Every action site now rides them (`Arr = ArrOf(plan.Arr)`, `Ccr = CcrOfPercent(…)` — renamed in R156,
which also gave the converter its unit — percent in, not fraction), and
**`check_r155` fails the whole class**: a raw `Arr = plan.Arr`, a bare
`CcrForDuty` call or a bare cast anywhere in `MotorWire.cs` turns the battery
red. A truncating cast is exactly the kind of bug that would surface as a
*wrong frequency* on the bench, months later.

> Compile status: this sandbox has no .NET/WPF. The fix is verified by the
> static battery plus a line-by-line review of the two types involved — the
> real verdict is your `dotnet build`, which is one command away.

---

## 2. Motor debugging without hardware (his rule)

His words: the servo/stepper/DC hardware is **not** being wired yet (current
risk), so only debug and a general functional check.

**`SendMotorActions` now DRY-RUNS when no board is connected.** Nothing stops
being computed: the panel builds the same plan the wire would carry and prints
it into the motor panel's own read-out box:

```
DRY RUN (no board) — Servo PB8 → 90°
  TIM16 CH1 · PB8 · 50 Hz · PSC 95 ARR 47999 · CCR 3600 (7.5 %)
```

and for a stepper, with the table's own shape:

```
  TIM17 CH1 · PB9 · 16000 Hz · PSC 0 ARR 14999 · CCR 7500 (50 %)
  · TABLE 1024 points, 512 high, loop 0.064 s
```

So the whole path — planner, clock solver, duty law, table builder — is
testable before one wire exists, and a wrong number is visible as a number,
not as smoke.

`MotorWire.Describe` / `DescribePlan` are pinned by self-test cards (the pin
name, the 50 Hz frame and the 7.5 % duty must all appear).

---

## 3. The decoders proved with no capture at all (his plan)

His plan: the protocols are verified on the **logic analyzer**, later, with an
ESP32/STM32 peer in UART/SPI/I2C modes. The first half of that is doable
**today**: our generators and our decoders are two independent pieces of
code, so they can check each other.

**`Decoders/DecoderRoundTrip.cs`** — build → decode → compare:

| Bus | Built by | Read back by | Asserted |
| --- | --- | --- | --- |
| UART | `PwmPatterns.UartDuties` (8N1, idle high) | `UartDecoder` @ 115200 | `0x45 0x4E 0x46` for "ENF" |
| I2C | `I2cPattern.ToWords` (addr + data, ACK low) | `I2cDecoder` (the R105 walk) | `START`, `0x50 W`, `0x41`, `0x42`, `STOP` |
| SPI 0/0 | `SpiPattern.ToWords` | `SpiDecoder` | `0xA5 0x5A` on the rising edge |
| SPI 1/1 | the same builder, CPOL=1/CPHA=1 | `SpiDecoder` | `0x3C` on the falling edge |

**A real bug was caught by the mirror on the first run:** the UART harness fed
**one sample per bit** while capturing at `baud × spb` — a compressed frame
that decodes to nothing. Both the C# harness and the Python mirror now expand
each bit to `spb` samples, and `mirror_r155` pins it (11 laws).

**In the app:** the Logic Analyzer's toolbar has **Check decoders** — it runs
the same matrix on demand and reports every row it read back (no capture, no
probe). Use it after any decoder change and before trusting a bench capture.

---

## 4. Where this leaves the plan

| Phase | State |
| --- | --- |
| Digital Output rack (PWM, patterns, formula, UART) | built, bench-approved by him |
| Motors (servo / DC / stepper) | built, **dry-run verified**; bench day = when he decides to wire |
| Protocols (I2C / SPI / I2S on real pins) | built, **format-verified by round trip**; electrical test = LA + peer board |
| Logic Analyzer | works (capture, decode, export); the upgrade to the "standard" bench is the next phase |
| Bench peer test (ESP32/STM32 in UART/SPI/I2C) | the closing phase he described |

**Honest gaps, unchanged:** I²C needs the open-drain output stage to be a real
master (the generator drives the master's frame with the ACK slot low); SPI/I2S
here are transmit-only; 4-wire stepper microstepping needs the per-channel DMA
burst (next firmware phase) — until then it is host-clocked and says so.

---

## 5. Battery

* static checks: **421/421**
* censuses: `mirror_r282v` **6/6**, `mirror_r282w` **5/5**
  (the two new files pass the dead-code and orphan sweeps unchanged —
  one name had to move: `DescribeAll` is on the census's "stays removed"
  tombstone list, so the new helper is `DescribePlan`)
* `mirror_r155_decoder_roundtrip` **11/11**
* mirrors: R151 74/74 · R148 65/65 · R149 38/38 · hw_proto 154/154
* app version **0.1.257**
