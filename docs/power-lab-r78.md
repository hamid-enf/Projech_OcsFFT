# Power Lab — Round 78: fault behaviour under load, light-load PFM, hot-junction UI warning

Branch: arena/f63e114d-projech-ocsfft
Scope: hiccup-mode restart for switching classes, burst/pulse-skip
PFM at light load, and a hot-but-alive junction warning in the
regulator UI panel. Suite: **789/0** (owner-run; +2 tests).
Catalog unchanged at **196 parts / 33 regulator rows**.

## Hiccup restart (`RegHiccupOffMs`, `ElReg.FaultT/HiccupT`)

TPS5430 datasheet (TI SLVS632): on persistent overload or short,
the part hiccups — reference grounded, power FET off, and the
restart climbs the slow-start ramp again. Hiccup time 16 ms typ
(13–20 ms). Adopted for the class-2 buck path as
`RegHiccupOffMs`; **TPS5430 = 16.0** (all other regulators keep 0 =
no hiccup, matching parts whose recon did not ground a hiccup
period).

Implementation:

- The arm condition (`faultNow`) is persistent foldback pinned at
  the frequency floor (`FreqScale <= 0.08`) **or** duty pinned at
  the clamp with the feedback below half the reference. A sustained
  fault arms a 10 ms timer (`FaultT`, decays at 0.5x rate otherwise).
  On expiry: `HiccupT = RegHiccupOffMs`, `FaultT = 0`, soft-start
  and oscillator state reset (`SoftT = 0`, `SwInit = false`).
- While `HiccupT > 0`: the power stamp opens (HS off / boost switch
  open / sync LS-FET also idles), the controller gate stamp holds
  the gate low (class 10), input quiescent is 80 µA, and the
  soft-start stays at zero — so the restart after hiccup re-climbs
  the 8 ms ramp, like the silicon.
- Class coverage: 2 (buck), 3 (boost), 10 (flyback controller).
- Cycling is fault–hiccup–soft-start–fault; a healthy converter
  never enters it (foldback not engaged, duty not pinned).

## Burst / PFM pulse-skip at light load (`RegBurstDuty`)

MP1584 truth: the original MPS part is a **non-synchronous**
1.4 MHz buck with pulse-skip at light load (frequency scales down
with load) — the ubiquitous "MP1584" modules are synchronous
clones with different behaviour; the class-2 model here follows
the sync clone (documented in the library note). The clone-class
behaviour actually wanted at the bench is pulse-skip PFM, so the
model implements that rather than nothing. MT3608 likewise enters
PFM at light load in silicon.

- Engagement: below `RegBurstDuty × Ilimit` of load current
  (buck: average switch current; boost: output-side inductor
  current `iL·(1−D)`). MP1584 = **0.02** (~76 mA at its 3.8 A
  limit), MT3608 = **0.02** (~80 mA at 4 A).
- Behaviour: hysteretic bang-bang across a ±0.6–1% band around the
  reference (disengage at ≥1.002×ref while light, re-engage at
  ≤0.99×ref); while resting, duty = 0 (switch idles, LS freewheel
  stays) and quiescent draw is ×0.3. Re-engage reseeds the
  integrator (buck: feedforward duty; boost: 0.3) so the first
  pulse is useful instead of integration-from-zero.
- Load above the threshold forces `BurstOn = true` transparently —
  regulation is unchanged at rated load.

## Hot-junction UI warning

`SyncRegStateText` now appends `· HOT — near thermal shutdown,
heatsink it or drop the dissipation` when not burned and
`ThermalTempC > 125 °C` (below the TPS5430 162 °C typ trip, above
normal lab temperatures). BURNED suffix unchanged and wins.

## Debug and tests

- DeviceDebug `|ElReg` line gains `burst=` (1/0) and `hic=`
  (seconds remaining, G3).
- **SW-N**: TPS5430 into a 50 mΩ short — output collapses,
  part does not burn, hiccup observed (`hic=` sampled > 1e-3 s)
  across 80 × 1 ms steps.
- **SW-O**: MP1584 into 220 Ω (~15 mA) — holds ~3.2 V,
  burst latch observed across 200 × 0.1 ms steps.
- Catalog asserts unchanged (196); regulator roster unchanged (33).

## Still missing (honest list)

DCM ringing; compensation-network instability (loops stay ideal —
fake-oscillation rejected in R76); hiccup on classes other than
the three stamped (no datasheet-grounded period in the recon set);
true charge-pump PFM staircase (the burst is hysteretic
bang-bang, not a quantized charge model); boost burst reseed fixed
at 0.3 (not feedforward); opto CTR temperature/ageing drift; UI
rows for `RegHiccupOffMs` / `RegBurstDuty` (engine fields only,
like the R77 fields).
