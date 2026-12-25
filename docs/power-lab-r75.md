# Power Lab — Round 75: soft-start, synchronous stamp, deep UI fields, AC-DC flyback

Round 75 closes the R74 "still missing" list's engine items:
soft-start ramps on the switching classes, a real
synchronous-rectifier stamp, the deep regulator fields in the
UI, and the offline flyback AC-DC family. One new part
(acdc-flyback-12; 32 regulator rows, 194 catalog parts), one
new example (RFLY; 54 total), four new lock-ins (SW-L, SW-M,
RG-Q, one DC-example row). Expected suite: 783/0 (owner-run).

## Soft-start (`RegSoftMs`)

Classes 2/3/9 gain a reference ramp: the loop regulates to
`RegVfbV * softF` where `softF` climbs 0→1 over `RegSoftMs`
from power-up (reset whenever the converter is not alive).
The feedforward/integrator seeds (buck FF, boost 0.35) are
scaled by `softF`, so the rail climbs the ramp instead of
overshooting it — seed once at full duty and the first cycles
would charge the output cap ahead of the ramp. Adopted
datasheet typs: TPS5430 8 ms slow-start, MP1584 2 ms,
MT3608 4 ms, flyback module 30 ms; 0 = instant (LM2596
family, XL6009). SW-L locks the ramp shape (V@2 ms below
2.8 V, settled by 12 ms); SW-H/SW-J runs were lengthened to
clear their ramps.

## Synchronous rectifier (`RegSync`, `RegVsatLsV`)

The MP1584's off interval is no longer the 1.25 µS leakage:
StampSwReg stamps a low-side FET Norton SW→GND with the LS
drop (0.18 V at 3 A adopted) whenever the switch is off and
the part is alive — so a sync buck regulates with NO catch
diode on the bench (SW-M locks this); a diode wired anyway
simply idles above the LS drop. LS conduction loss is not in
the dissipation readback (second-order; noted in code).

## UI deep fields (Round-75 row)

The regulator row gains a second line: Iq (mA), Isc floor
(A), Tc (mV/°C), τ (s) text boxes plus a foldback checkbox,
same sync/parse discipline as the R71 row (`_syncingPanel`
guarded; Tc accepts any sign). All five fields were already
engine-live; they were simply unreachable from the panel.

## Class 9 — isolated AC-DC flyback module (acdc-flyback-12)

A module-level offline flyback (HLK-PM12 class): pins
L/N/OUT/OGND, 85–265 VAC universal input, regulated 12 V/1 A
across the barrier. The stamp is honest about what a module
does at the terminals:

- Below ~60 V instantaneous line voltage the module has not
  started: leakage only. Above it, the output Norton
  (0.5 Ω droop, 1 A cap, 30 ms soft-start) holds the rail and
  the input draws a constant-power conductance `P/V²` from
  the previous commit's output estimate — an SMPS input
  draws roughly constant power over the line cycle (the
  rectified-capacitor pulse crest factor is NOT modeled;
  recorded in the WorldFlag summary).
- During the zero crossings the output stamp rests and the
  user's output cap carries the rail — the visible 100 Hz
  breathing a real module shows, minus its ripple detail.
- Sustained |VAC| past 430 Vpk burns on the 10 ms law;
  thermal latch as class 8.

RG-Q locks 230 VAC → ~11.5 V into 12 Ω. Example RFLY wires
the mains sine source through an ammeter into the module
with VM1 on the floating pair.

## Still missing (honest list)

A controller-level flyback (user-wired MOSFET + custom
transformer + opto feedback) instead of the module pin-out;
the sync stamp's LS loss in the thermal readback; input
crest-factor shaping on the flyback; DCM ringing and
compensation instability (loops stay ideal); editable
soft-start/UVLO/sync fields in the UI (engine fields exist;
the deep row covers Iq/Isc/Tc/τ/foldback).
