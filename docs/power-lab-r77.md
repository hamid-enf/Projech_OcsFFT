# Power Lab — Round 77: optocoupler feedback, UVLO hysteresis

Round 77 closes the R76 remainder list's isolatable items:
the PC817 optocoupler as a modeled component (so isolated
feedback crosses the barrier the way hardware does) and
UVLO hysteresis on the switching classes. One new part
(pc817-opto; 196 catalog parts, still 33 regulator rows,
8 categories), two new lock-ins (RG-S, RG-T). Expected
suite: 787/0 (owner-run).

## PC817 optocoupler (ElOpto)

Intercepted like the regulators (before the template
dispatch), pins a/k/c/e:

- LED input: exponential diode companion (Is 1e-13, n=2 —
  Vf ≈ 1.2 V at a few mA), walking-limited like StampDiode.
- Output transistor: controlled sink C→E, IcolDes = CTR·Iled
  (OptoCtr field, typ 1.0; edit for the 50–600% rank spread),
  saturation knee at 0.3 V — soft current source above it
  (1e-4 S around the previous point), ohmic line through
  (0.3 V, IcolDes) below.
- LED abs-max 50 mA burns on the sustained-10 ms law.
- ComponentVoltageV reads Vce; DeviceDebug gains an
  `|ElOpto vled= if= vce= ic=` line.

RG-T locks the transfer (9.7 mA LED drive saturates the
output into a 1 kΩ pull-up). RG-S closes a real isolated
loop: UC3843 primary (12 V VCC rail, CS sense) → transformer
→ 12 V secondary → TL431 divider → LED → PC817 → FB
pull-down. The RFLYC example keeps its direct-wired divider
(bench convenience, documented there); RG-S is the honest
topology.

## UVLO hysteresis (`RegUvloHysV`, `ElReg.UvloOn`)

The alive gate is now a two-threshold latch: on at the start
threshold, off only below start − hysteresis (0 = the old
single-threshold behaviour bit-for-bit). Datasheet typs
adopted: TPS5430 5.3 V/330 mV, UC3843 8.5 V/0.9 V (the
8.5-on/7.6-off pair). Applied in classes 2/3/10 commits; the
controller's gate stamp reads the same latch. A rail that
sags into the hysteresis band now holds its state instead
of chattering the converter — the classic brown-out
behaviour the single threshold got wrong.

## Still missing (honest list)

Burst-mode light-load behaviour and DCM ringing (cosmetic
at the terminals); compensation-network instability (loops
stay ideal — rejected as fake physics in R76); hiccup
restart timing (datasheet periods vary and were not in the
recon set — needs its own datasheet pass); opto CTR
temperature/ageing drift.
