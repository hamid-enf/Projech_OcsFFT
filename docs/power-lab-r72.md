# Power Lab — Round 72: LM2596 switching stamp (real PWM buck)

Branch `arena/f63e114d-projech-ocsfft`. Builds on R71 (`a689db2`).
Owner's Windows build + self-test is the criterion — no long CI here.

## What landed

The LM2596 family (`lm2596-3.3/-5.0/-12/-adj`, class 2) replaces the
R71 linear stand-in with a cycle-by-cycle switching stamp driven by
committed control state (`StampSwReg` / `CommitSwReg`), following
the op-amp discipline: the stamp is a pure function of the committed
state and the previous solve; the control state advances once per
sub-step in the commit.

### Datasheet anchors (TI LM2596 SNVS124G, read this round)

- **Switch saturation** (Fig 7-4, VIN=12 V): 0.65 V at 0 A →
  1.05 V at 3 A → 1.20 V at 4 A. Modeled as `Vsat(I) = 0.56·Vsat_typ
  + I·(0.44·Vsat_typ/3)` — exact at the 1.16 V/3 A typ point.
- **Current limit** (§7.9 ICL 4.5 A typ peak): cycle-by-cycle peak
  trip; the second stage ("the switching frequency is reduced when
  the second stage current limit is activated", §7.9 note 3) folds
  the oscillator frequency down toward 0.07× by overload severity
  (output-collapse ratio, governed by the FREQ SHIFT block in Fig
  8-2), recovering over a few clean cycles.
- **Feedback** (§8.2 block diagram): fixed versions carry an
  internal divider — R1 = 2.5 kΩ, R2 = 4.2 kΩ (3.3 V) / 7.6 kΩ (5 V)
  / 21.8 kΩ (12 V) — so the FB pin *is* the output node when tied to
  it, and the loop senses it scaled by `VFB/Vout`. The adjustable
  version (R2 = 0, R1 open) senses the external divider midpoint
  directly against the 1.23 V reference.
- **Quiescent current** (Fig 7-7): ~17.5 mA typ switching (ON) at
  25 °C vs 5 mA OFF — the operating draw in the thermal/readback law.
- **Max duty 100%** (§7.9): dropout emerges naturally — at
  `Vin < Vout + Vsat(I) + I·DCR` the duty pins at 1 and the output
  follows the input down (Fig 7-6 behavior).
- **Test circuit** (Fig 9-10 / Table 9-3): CIN 470 µF, COUT 220 µF,
  catch diode 1N5825-class Schottky, L = 33–68 µH by load/voltage.

### Control law

- Voltage-mode **PI** on the sensed FB (gain-scheduled
  `Ki = 1600/Vin` so the crossover stays put across the input
  range), integrator seeded with the `Vout/Vin` feedforward at
  first commit — clean startup ramp with no soft-start (the real
  part has none).
- Oscillator phase advances in the commit at
  `fsw × FreqScale`; the stamp ties SW to `VIN − Vsat(I)` through
  the slope resistance while `phase < duty` and no trip is latched,
  else opens to the leakage conductance (~1.25 µS, §7.9 IL) and
  lets the user's catch diode commutate the inductor current.
  CCM/DCM emerges from the external L/D network — discontinuous
  operation needs no mode logic.
- **Thermal**: conduction loss `Isw·Vsat(Isw)` while on + operating
  quiescent into the same junction march as the linear parts;
  thermal-shutdown latch with restart hysteresis; VIN past the
  45 V abs-max burns open after the 10 ms hold.
- **March**: `ChooseStep` now honours a live switching regulator —
  24 steps per effective period (278 ns at 150 kHz), loosening as
  the frequency folds back. Cycle-skip is **denied** on switching
  benches (the round-66 precedent: a skipped span cannot carry
  latch/oscillator state).
- DeviceDebug gains `duty=`, `sw=`, `isw=`, `fscale=` on the ElReg
  line; the REGULATOR panel row's live junction line picks them up.

### Example — RBUCK (49 examples total)

LM2596-5.0 on the Fig 9-10 bench: 12 V in, CIN 470 µF, catch
1N5822, 47 µH (DCR 0.05 Ω), COUT 220 µF, 5 Ω load (1 A). FB is
routed over the top away from the switch node, per the datasheet's
layout warning. VM1 reads the calm 5 V rail — scope the SW pin (or
just pull VM1's lead) to see the 150 kHz pulsing node. Drag VIN
below ~7 V for dropout; swap the load toward 1 Ω for the
current-limit foldback.

### Self-tests (SW-A…D, in `SwRegWorks`)

- **SW-A**: 12 V → 5.0 V at 1 A (band 4.7–5.3), SW pin sampled
  swinging > 9.5 V / < 0.3 V, duty in the 0.x range, not burned.
- **SW-B**: dropout at 5.5 V in — output sags below 4.85 V with
  duty pinned at 1.
- **SW-C**: 1 Ω load — peak limit trips, frequency folds
  (`fscale=0.…`), output collapses (0.2–3.6 V), part survives.
- **SW-D**: adjustable version on a 3k/1k divider regulates
  1.23·(1+3) ≈ 4.92 V (band 4.65–5.2).

Expected suite total: ~759/0 (754 after R71 + 4 SW checks + RBUCK
in the DC-instrumentation list).

## Known simplifications (deliberate)

- **No ON/OFF (shutdown) pin** — the part keeps its R71 4-pin
  footprint (`in/fb/gnd/sw`). Adding the fifth pin + standby
  current (80 µA) + 1.3 V threshold is a clean follow-up that
  changes the footprint; deferred so R71 benches don't break.
- **No DCM switch-node ringing** — §8.4.1's damped oscillation
  needs the switch/diode parasitic capacitance, which the bench
  model doesn't carry; during the idle interval SW sits at Vout.
- **Adjustable-version foldback severity** uses the peak ratio
  only (its voltage-collapse target isn't knowable from the FB
  pin alone); fixed versions use the datasheet-shaped collapse
  ratio.
- **Switching loss** beyond conduction + drive quiescent is
  lumped into the Fig 7-7 operating current (no Eon/Eoff curves
  exist in the datasheet).
- Leaving FB unwired on a fixed version rails the duty (the real
  part regulates through its internal divider) — tie FB to the
  output, as every datasheet circuit does.
