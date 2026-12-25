# Power Lab — Round 74: regulator families expanded (boost, negative, shunt, isolated, pump)

Round 74 answers the R73 weakness audit's second half: the
families the catalog did not have at all. Fifteen new parts
(16 → 31 regulator rows, 178 → 193 catalog parts), five new
engine classes (3 boost, 4 inverting pump, 7 shunt reference,
8 isolated DC-DC, plus the negative-linear mirror), four new
examples (53 total), and sixteen new lock-ins (RG-I…P,
SW-G…K, four DC-example rows). Expected suite: 779/0
(owner-run).

## The `lm317` bug (fixed)

`IsRegPartId` never contained `lm317`, so every lm317 placed
skipped `ApplyRegDefaults` (the early return) and the engine
intercept — the part was selectable but electrically inert,
and RG-D's assertion was the only thing keeping the suite
green on paper. `IsRegPartId` now lists every regulator the
library ships (the full 31, including prefixes `lm79` and
`lm2576-`).

## Class 3 — boost (MT3608, XL6009)

A MOSFET switch to the return node with the drop `I*RDS(on)`
(80 mΩ typ on the MT3608 → `RegVsatV` 0.24 V at 3 A; the
buck's saturation-offset model is bypassed for class 3 in
`SwVsatModel`). The user wires L (VIN→SW) and the catch diode
(SW→OUT) exactly as on a buck bench. Commit law mirrors the
buck: cycle peak limit with frequency foldback (severity
from the FB collapse ratio — the only output sense a boost
has), voltage-mode PI on the raw FB (boost parts regulate
through an external divider, so FB is always sensed
unscaled), 92% duty ceiling (MT3608 typ max). At VIN ≥ the
target the duty falls to zero and the input passes through
L+diode, as real silicon does. `ChooseStep` bounds class 3
the same way as class 2; cycle-skip stays denied with either
present. Readback honesty note: in pass-through the input
current under-reads (the switch-side estimate), while
dissipation stays honest — recorded in `CommitBoostReg`'s
summary.

## Negative linear (LM7905, LM7912, LM337)

`RegNegative` mirrors the whole StampReg/CommitReg law about
the return node: input, output and ADJ magnitudes flip, the
Norton history is un-mirrored at the stamp, readbacks store
positive magnitudes, and `P = (Vout−Vin)·Iout + Iq` is the
mirrored pass dissipation. Deep reverse takes `StampRegOff`
in mirrored space, which is the correct body-diode direction.
The negative adjustable (LM337) is the LM317 divider law
mirrored: `VOUT = −VREF·(1+R2/R1) − Iadj·R2`.

## Class 7 — shunt reference (TL431)

Sink-only: the cathode current is held by the REF error,
`Ik = clamp(Iknee + 0.5·(Vref−VREF), 0, 100 mA)`, realized as
a Norton branch K→A with the typ 0.25 Ω dynamic impedance;
below ~2 V cathode-anode only leakage speaks; the reference
pin draws its ~4 µA. `ComponentVoltageV` reads Vk for the
class. It never sources — a TL431 wired as a supply stays
dark, which is the honest behaviour.

## Class 8 — isolated DC-DC (B0505S-1W)

The output Norton references the part's own COM pin (the
Adj slot), so no stamp crosses the barrier and neither
output node needs the primary ground. Below the 4 V UVLO
the output is off. Input readback goes through η = 0.80
plus quiescent; losses are the in−out gap. (A fully floating
output pair is singular for any nodal solver; benches give
the pair a faint DC reference — the self-test bleeds ISO0
to ground through 10 MΩ — while the differential regulation
law is unaffected.)

## Class 4 — inverting charge pump (ICL7660)

No PWM state: the datasheet average — an ideal `−(VIN−GND)`
source behind the typ 55 Ω switched-capacitor output
resistance, current-capped, ~170 µA quiescent, input current
by charge conservation (`IIN ≈ |IOUT| + IQ`), 10.5 V
abs-max burn law. The ~5 kHz ripple is not modeled.

## Switching generalization

The LM2596-only adjustable path (`PartId == "lm2596-adj"`)
became `adjSw` (lm2596-adj, tps5430, mp1584): raw-FB sensing
with the ×4 feedforward seed. Per-part operating quiescent
(`RegIqOpA`, 0 = legacy 17.5 mA) and per-part UVLO
(`RegVuvloV`, 0 = class default 3.5 V buck / 2.0 V boost)
replace the hardcoded constants; the four LM2596s now carry
their datasheet 17.5 mA explicitly.

New bucks on the class-2 stamp: LM2576-5.0 (52 kHz),
TPS5430 (500 kHz, 1.221 V VSENSE, 5.3 V UVLO), MP1584EN
(1.4 MHz synchronous on the async stamp with a low Vsat —
the sync rectifier is lumped into the drop).

## Example wiring bug (R5V/R12V/RLDO/RADJ/RBUCK)

The load in all five regulator examples was wired from the
output cap's pin "2" — its grounded minus — to the load, so
the load sat ground-to-ground and drew nothing (AM2 read
only cap charging current). The load now routes from the
cap's "+" pin over the top to the load's first pin, in all
five benches. The R5V/R12V descriptions ("AM2 the load")
were always right in intent; they are right in fact now.

## New examples

- **R2576** — LM2576-5.0 bench (12 V → 5 V/1 A, 68 µH),
  `BuildBuck` parameterized by part and inductor.
- **R317I** — LM317 as a ~1.0 A constant-current source
  (the battery-charger topology): load OUT–ADJ, 1.25 Ω
  sense ADJ–GND; VM1 reads the compliance voltage.
- **R15V** — the new LM7815 from 18 V into 47 Ω.
- **RBOOST** — MT3608 5 V → 12 V/0.5 A (10 µH, 1N5822,
  22.8k/1.2k divider). The inductor runs over the top of
  the part and the FB sense exits left, under the part —
  the in/gnd pins sandwich FB on the left column.

## Lock-ins

- RG-I LM337 −9.1 V · RG-J AMS1117-5.0 dropout · RG-K
  LM7905 −5 V · RG-L LM7806 6 V · RG-M TL431 Vk = 4.99 V ·
  RG-N ICL7660 −3.2 V into 100 Ω · RG-O B0505S across the
  barrier · RG-P B0505S below UVLO.
- SW-G LM2576 · SW-H TPS5430 (3k/1k → 4.88 V) · SW-I
  MP1584EN (3k/1k → 3.2 V) · SW-J MT3608 boost 5→12 V ·
  SW-K boost pass-through.
- RG-G roster extended to 31 ids; catalog pin 178 → 193.

## Still missing (honest list)

Offline flyback AC-DC, a real synchronous-rectifier stamp,
soft-start ramps, DCM ringing, compensation-network
instability (the PI loop is ideal), and UI exposure of the
deeper regulator fields (only Vout/RθJA/Ilim/Vdrop are
editable today). The switching benches at 500 kHz–1.4 MHz
are slow by construction (the `1/(24·fsw)` step bound).
