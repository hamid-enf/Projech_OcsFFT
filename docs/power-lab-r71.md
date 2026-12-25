# Power Lab — Round 71: voltage regulators (linear, datasheet-modeled)

Branch `arena/f63e114d-projech-ocsfft`. Builds on R70 (`1f0d968`,
owner-verified). Owner's Windows build + self-test is the criterion —
no long CI here.

## What landed

### Catalog — new "Regulators" category, 16 parts (178 total)

Datasheet-typical parameters extracted per part (TI/ST/Microchip/AMS
datasheets read this round):

| Part | Class | Vout | Vdrop0 + Rseries | Ilimit → Isc floor | Iq | Imin load | Vdmax | RθJA |
|---|---|---|---|---|---|---|---|---|
| `regulator` (generic) | fixed | 5 V | 1.7 V + 0.30 Ω | 1.5 A → 0.30 A | 5 mA | — | 35 V | 50 °C/W |
| `regulator-adj` (generic) | adjustable | 1.25 V ref | 1.9 V + 0.35 Ω | 2.2 A flat | 5 mA | 3.5 mA | 40 V | 50 |
| `lm7805` | fixed | 5 V | 1.7 V + 0.30 Ω | 1.6 A pk → 0.23 A @35 V | 5 mA | — | 35 V | 50 |
| `lm7809` | fixed | 9 V | same | same | 5 mA | — | 27 V | 50 |
| `lm7812` | fixed | 12 V | same | same | 5 mA | — | 27 V | 50 |
| `lm317` | adjustable | 1.25 V ref, Iadj 50 µA | 1.9 V + 0.35 Ω | 2.2 A flat | 5 mA | 3.5 mA | 40 V | 50 |
| `lm1117-3.3` / `-5.0` | LDO fixed | 3.3 / 5.0 V | 1.0 V + 0.25 Ω | 1.2 A → 0.80 A | 5 mA | — | 40 V | 61.6 (SOT-223) |
| `lm1117-adj` | LDO adjustable | 1.25 V ref | 1.0 V + 0.25 Ω | 1.2 A → 0.80 A | 5 mA | 1.7 mA | 40 V | 61.6 |
| `ams1117-3.3` | LDO fixed | 3.3 V | 0.95 V + 0.20 Ω | 1.1 A → 0.90 A | 5 mA | — | 15 V | 61.6 |
| `mcp1700-33` / `-50` | CMOS LDO | 3.3 / 5.0 V | 0.10 V + 0.30 Ω | 0.30 A → 0.408 A* | 1.6 µA | — | 6 V | 230 (SOT-23) |
| `lm2596-3.3/-5.0/-12/-adj` | **switching infrastructure** | 3.3/5/12 V, FB 1.23 V | — | 4.5 A peak (datasheet) | 5 mA | — | 45 V | 50 (TO-220) |

\* MCP1700's specified short-circuit current (408 mA) sits above its
250 mA rating — the foldback floor is set to the datasheet figure.

Pins: linear parts `in`(−3,−2) `adj`(−3,+2) `out`(3,0); the LM2596
parts `in`(−3,−2) `fb`(−3,0) `gnd`(−3,+2) `sw`(3,0) — the real
TO-220-5 pinout order from the TI datasheet. Whole-cell offsets (the
catalog self-test law).

### Engine — `StampReg` law (linear, previous-solve Norton)

One law for all linear parts, evaluated at the previous solve (the
op-amp/xfmr elimination discipline — no extra MNA row):

- **Target rail**: fixed `Vout`, or the floating reference
  `Vadj + VREF` for the adjustable class; the 50 µA adjust bias is
  stamped OUT→ADJ so the divider law `VREF(1+R2/R1) + Iadj·R2` falls
  out of the matrix.
- **Dropout**: target capped at `Vin − (Vdrop0 + I·Rseries)` — the
  knee plus the pass-device slope (LM1117: 1.0 V + 0.25 Ω·I).
- **Current limit**: Norton bent through `(VoutPrev, Ilim)`; fixed
  parts fold constant-power style from the peak limit to the
  short-circuit floor across the differential (the 78xx shape);
  adjustable parts hold flat (LM317).
- **Minimum load** (adjustable): a starved divider floats the output
  up, per the LM317 requirement.
- **Reverse diode**: `Vout > Vin + 0.7` conducts back through the pass
  body diode (the datasheet's reverse-protection note).
- **Iq**: ground-pin draw stamped from IN; readbacks `Iin = Iout + Iq
  (+ Iadj)` in the commit.

### Memory / state physics

- **Thermal shutdown latch with hysteresis**: pass opens at
  `RegTshutdownC` (150 °C), restarts at `RegTstartC` (trip − 20 K) —
  the latch is committed state, so the output visibly cycles under
  sustained overload.
- **Junction thermal march**: `P = (Vin−Vout)·Iout + Vin·Iq` into the
  package `RθJA` at the part's τ (TO-220 50 °C/W/8 s, SOT-223 61.6,
  SOT-23 230 °C/W/3 s). Sustained past 175 °C the junction burns open.
- **Over-differential puncture**: `Vin−Vout` past the datasheet
  absolute maximum (or `Vin` past its abs-max) for >10 ms burns the
  part open (78xx 35 V, LDOs 40 V, MCP1700/AMS1117 6/15 V).

### Switching infrastructure (this round) / stamp (next round)

The LM2596 family exists now with full field set (`RegFswHz` 150 kHz,
`RegVfbV` 1.23 V, `RegVsatV` 1.16 V, peak limit 4.5 A, `RegTopologyClass`
2) and rides the linear law as a stiff stand-in (pins resolved
`in/fb/sw/gnd`, fixed parts regulate from ground, `-adj` from
`Vfb + 1.23 V`) so benches power up today. The real 150 kHz PWM buck
stamp — switch node, catch-diode commutation, inductor ripple,
frequency foldback in current limit (datasheet §7.9 note 3), soft
start — lands next round once the linear behavior is owner-verified.

### UI

A `REGULATOR` datasheet row (same pattern as the fuse row): Vout,
RθJA °C/W, Ilimit A, Vdrop0 V editable; live junction line from
`DeviceDebug` (`|ElReg vin=… vout=… iout=… iin=… p=… trip=…`),
"· BURNED (pass open)" when dead.

### Examples (48 total)

- **R5V** — LM7805, 12 V → 5 V into 24 Ω (~1.5 W, junction ~100 °C).
  Drag the source below ~6.8 V to watch the dropout knee; 1 Ω load
  shows the foldback floor.
- **R12V** — LM7812, 18 V → 12 V into 47 Ω.
- **RLDO** — LM1117-3.3, 5 V → 3.3 V at 0.33 A; drag Vin toward
  4.4 V for the low-dropout knee.
- **RADJ** — LM317 divider 240 Ω / 1.5 kΩ → 9.1 V from 15 V.

Straight-rail layouts in the R70 style; all four are DC-meter
examples (voltmeter + ammeters, no scope probes) and joined the
round-67 DC-instrumentation self-check list.

### Self-tests

- Catalog counts updated: **178 parts**, **8 categories**.
- New `RegModelWorks` (RG-A…G): 7805 regulation at 5.00 V; dropout
  sag at 6 V in (~4.24 V expected, band 3.9–4.55); short-circuit
  foldback into 1 Ω (< 0.8 V); LM317 divider ≈ 9.1 V (8.8–9.5);
  thermal-shutdown trip + restart cycle on a 20 V/4.7 Ω abuse sheet
  (maxT ≥ 140 °C, trip seen, **not** burned); 45 V in burns the part
  (past the 35 V abs-max differential); all 16 rows catalogued.

## Deliberately not done this round

- **Switching stamp detail** (above) — next round, after linear is
  verified on the bench.
- **Log pipeline** (`ocsfft-2026-12-17.log` review): the run was
  healthy — no errors, `planarFail=0` throughout, clean exit. What
  was found: 5 UI freezes of 283–387 ms, 87 `[ui-gap]` warnings
  (worst dt 217.5 ms) and 30 `ph2` phase peaks >100 ms during
  3-channel MS/s feeding, plus one designed run-stop at 17:30:38
  ("Bench planar session epoch changed … stopping the run", with
  `drop=798944` during the rate-change/restart window — the planar
  frames themselves were fault-free). The scope feed/render pipeline
  was judged too regression-prone to patch blind in the regulator
  round; recorded here as the known watch item for a dedicated pass.
