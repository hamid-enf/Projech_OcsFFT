# R174.10 — the LA's rate window, the custom-rate box, and the max-performance toggle (0.1.287)

His order, in three parts, and one standing correction:

> (a) show how the LA sample rate is set — the board's **logic-engine timer**;
> (b) a user-settable rate range like the oscilloscope's sliders, with the
> hardware limits enforced and the high rates blocked
> (**«اجازه نده توی فرکانس‌های بالا اجرا بشه»**);
> (c) a **«حداکثر پرفورمنس لاجیک آنالایزر»** checkbox that disables the
> ADC/DAC/attenuator **only where they really load the board** — never a
> blanket disable (**«به شرطی که واقعاً سربار ایجاد کنه … اگه سربار
> ایجاد نمیکنه اصلاً مهم نیست»**).

The old `RateCombo` (R174.4) picked a preset and said nothing about what the
board would actually accept. The board paces the capture with the logic-engine
timer, so the host's window is the board's window — and the toggle is not a
"turn everything off" switch, it is a hold on the engines that genuinely
compete with the capture.

## The law

**1. The board's window.** `LogicLaws.MinRateHz .. MaxRateHz` is
`1000 .. 10 000 000` Hz and nothing else. `AcceptRate` refuses below and
above; the window's edges are accepted. Nothing is clamped silently — the
panel names the window in its own units (`1.000 kHz .. 10.000 MHz`) and the
hint says which rate was kept.

**2. The combo and the box are ONE control.** A preset pick fills the box
with the rate it picked. A typed **whole number** inside the window is
committed — the capture rate becomes it — and the combo moves to the
**nearest preset**. A typed rate outside the window is refused, the rate is
untouched, and the hint fires (only once the number is a plausible attempt,
`wanted >= 1000.0`, so a small number still being typed nags nothing). A rate
between presets keeps the box as the truth: the combo shows the closest
preset, the box the typed number.

**3. Busy is not held.** `WorkbenchHub` grows a held-down state distinct from
busy. `SetDisabled` fires `DisabledChanged` **only on a real change**, is
idempotent, **throws** on an unknown instrument id and on a hold without a
reason. `IsDisabled` answers the state, `DisabledReason` the live reason (null
when free). The rail dot reads **0.3** for held (a dim warning, not the busy
full) and the status names the holder.

**4. Max performance holds down exactly the load-bearing engines.** Tick:
the rate goes to the window maximum and the **oscilloscope's ADC** and
**Digital Output's PWM/DAC** are held down — the two windows that really drive
the board's silicon. The Logic Analyzer itself, the console, the FFT, the STFT
and every other instrument stay free. Untick: both are released and the rate
returns to the default **1 MS/s**.

The first draft held four instruments. Two of them were wrong, and his own law
says why (**«به شرطی که واقعاً سربار ایجاد کنه … اگه سربار ایجاد نمیکنه
اصلاً مهم نیست»**): the **CAN Analyzer** decodes files and never touches the
board (there is no CAN engine in the firmware at all), and **Pattern Out** was
retired in R170 — its id survives only so a saved workspace still resolves.
Holding either would put a *held* dot on the rail over an instrument that
blocks nothing at all.

**5. A held instrument refuses its board door.** Held is not busy — it is
blocked from the board, so the door answers with the reason: the scope's
Run/Stop, Digital Output's send, and the analyzer's capture all refuse by
name. The refusal is a warning, never a silent no-op.

**6. The toggle is a rate change.** Ticking max-performance moves the capture
to the window maximum; unticking restores the 1 MS/s default. Both are
refused through the **same door** as the rate combo's while **Live** runs —
the live record keeps the rate it was armed with. The checkbox is reverted,
and a `_maxPerfGuard` stops that revert from re-entering the handler.

## The R282i pin

R282i guards the rail dot's open state with the exact line
`dot.Opacity = busy ? 1.0 : (isOpen ? 0.6 : 0.25);`. Adding a held branch to
that expression would have rewritten a prior round's pin. The held branch is
a **separate** `if (held) dot.Opacity = 0.3;` **after** the pinned line, so the
R282i law is unchanged and the new state is added to it, never substituted
for it.

## Proof in this tree

* `mirror_r174_10_rate_range.py` — **48/48**: the window's edges and refusals;
  the preset pick filling the box; the typed whole number committed; the
  typed rate between presets kept by the box; the combo's nearest-preset
  move; the above-window refusal with its hint; the still-being-typed cases;
  the one preset table and its exact inverse; the held-down state (event once,
  idempotent, unknown id and hold-without-reason both throw, release clears
  and fires); the max-performance toggle holding exactly the two
  load-bearing engines and *not* the CAN Analyzer or Pattern Out; the release;
  the toggle refused while Live runs and the record's rate kept; and the
  capture door's refusal.
* Core self-test: one card.
* `static_checks.py`: `check_r174_10_rate_range` — the board window on
  screen, the box's commit door, the held-down state that is not busy, the
  toggle's hold list, its refusal while Live runs, both capture refusals
  (the scope's Run/Stop and Digital Output's send), and a **negative** pin:
  holding the CAN Analyzer or Pattern Out fails the check.
* `tools/verify_checkout.py`: five R174.10 markers — the window readout, the
  box's handler, the toggle's handler, the held-down door in `Workbench.cs`,
  and the rail's held-down read.
* Same round, a repair: the patch that inserted the R174.10 check had split
  `check_r174_9_live_card`'s tail, which made that check return `None` — a
  silently always-passing check. Its version pin is back and its body ends in
  `return problems` again; the tree is swept for any check function without a
  final `return` and `check_r282aj_round` is the only one (pre-existing at
  HEAD, untouched by this round).
