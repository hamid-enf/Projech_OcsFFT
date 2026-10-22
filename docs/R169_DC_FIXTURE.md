# R169 — the self-test's one failure: the fixture was impossible

**Version:** 0.1.271
**From:** his core self-test — `Passed: 3370   Failed: 1`

```
[FAIL] UNCAUGHT in The lock meter (GPT-F15)
  System.ArgumentException: A DC motor needs a PWM pin and a direction pin.
     at MotorWire.Dc(...) MotorWire.cs:line 129
     at LockMeterTests.Run() SelfTestCases.cs:line 40500
```

---

## 1. What actually happened

`MotorWire.Dc` was **right**. The card handed it a DC slot with **one** pin and
then expected **two** actions back:

```csharp
var dcSlot = new MotorSlot();
dcSlot.Pins.Add(dcPin);                     // one pin
MotorWireAction[] dcActions = MotorWire.Dc(dcSlot, ...);
SelfTest.Check(dcActions.Length == 2 ...)   // and expected PWM + DIR
```

A DC motor is PWM + DIR — the planner claims two outputs, and the panel's own
tooltip says "Claim two outputs: PWM (speed) + DIR (direction)". The card
could never have passed: it was written in R157 against a slot the planner
never produces. It has been failing since then; his run is simply the first
time the self-test reached it.

So: **the fixture was wrong, not the law.** Both halves are now addressed.

## 2. The fixture, corrected

A real two-pin slot on **one** timer, the way `MotorPlanner` builds one
(TIM1 owns three channels on this board: PA8 / PB14 / PB1):

```csharp
var dcPin    = new MotorPin { Timer = 1, Channel = 1, PinName = "PA8",  Role = "PWM" };
var dcDirPin = new MotorPin { Timer = 1, Channel = 2, PinName = "PB14", Role = "DIR" };
var dcSlot   = new MotorSlot { Kind = MotorKind.Dc, Name = "DC dry run" };
dcSlot.Pins.Add(dcPin);
dcSlot.Pins.Add(dcDirPin);
```

Its numbers, replayed outside the compiler (`mirror_r169_dc_wire.py`, 22/22):

| quantity | value |
|---|---|
| 50 % speed with 8 % stiction | **54 %** duty |
| 240 MHz → 20 kHz | PSC 0, **ARR 11999** |
| PWM compare | **CCR 6480** (= 54 %) |
| DIR line | **CCR 12000** = ARR + 1 (full) |
| read back | 54.0 % / 100.0 % |

`round-half-up` is mirrored explicitly — Python's `round()` is banker's and
would have quietly disagreed with the C#.

## 3. The law, hardened

A refusal that arrives as an uncaught exception is a crash; a refusal that
names what is missing is a diagnostic. `MotorWire.Dc` now:

* `null` slot → `ArgumentNullException`;
* fewer than two pins → **names the count**: "…this slot carries **1**
  (MotorPlanner claims two outputs: PWM + DIR)";
* a `null` pin entry → its own message, not an `NullReferenceException`;
* **two pins on two timers → refused**: the DIR line is programmed with the
  PWM timer's `ARR` (a static 0 or full), so a second timer would silently get
  another period:

```
A DC motor's DIR pin must share the PWM timer: the plan is TIM1's, and a DIR
line on TIM17 would be programmed with another timer's period.
```

The panel's own send path stays inside its `try/catch` (checked), so a refusal
is a message on the bench, never a closed window.

## 4. The failure, turned into three cards

| card | asserts |
|---|---|
| R157 (trued) | two actions: 54 % PWM and a full DIR line |
| R169 | the DIR action rides the **DIR pin** with the PWM timer's plan |
| R169 | a **one-pin** slot refuses **by name**, message read out of the exception |
| R169 | a DIR pin on **another timer** refuses by name, both timers named |

The one-pin card is his exact failure — as a passing check that would fail if
the refusal ever became silent or the fixture ever went back to one pin.

## 5. Batteries

| battery | result |
|---|---|
| `tools/static_checks.py` | **435 / 435** |
| `firmware/enf` host tests | 232 / 232 |
| FFTA parity | 27 / 27 |
| port stub | 144 / 144 |
| `mirror_r169_dc_wire.py` | **22 / 22** |
| core self-test (his side) | expected **3373 / 3373** — 3370 passed + the 3 new cards; the one failure is gone |

## 6. The honest limit

`dotnet` is not in this sandbox, so the C# is reasoned, brace-balanced and
mirror-pinned, not compiler-run. The self-test total on his machine is the
proof: if anything in this round were wrong it would appear as a red card, not
as a silent pass.
