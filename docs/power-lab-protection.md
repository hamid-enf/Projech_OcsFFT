# Power Lab — protection & thermistor resistor families

Run-14 (round-14): the three resistor families that are **not**
ohmic — varistor (MOV), PTC resettable fuse, NTC thermistor — each
by part number, each on its datasheet. The laws live in
`PowerLabSimulationEngine` (`MovCurrentG`, `ResEffectiveOhm`), the
per-part numbers in `SchematicSheet.ApplyProtectionDefaults`, the
parts in `PowerLabLibrary`, the behavior in
`MovPartsBehave` / `PtcPartsBehave` / `NtcPartsBehave`.

## Parts (5, PowerLab library)

| Part id | Datasheet rows |
|---|---|
| `mov-14d471k` | Bourns **MOV-14D471K**, 14 mm disc: 300 VAC / 385 VDC continuous; **470 V @ 1 mA DC** (423–517, ±10 %); **775 V clamp @ 50 A** (8/20 µs); 4500 A peak; 125 J (10/1000 µs); **Pw 0.6 W**; C 430 pF @ 1 kHz; **IR ≤ 50 µA @ 83 %·V1mA** (390 V); VTC +0.05 %/°C; Tr 10–25 ns; −40…+85 °C |
| `mov-07d201k` | Bourns **MOV-07D201K**, 7 mm disc: 130 VAC / 170 VDC; **200 V @ 1 mA** (185–225); **340 V clamp @ 10 A**; 1200 A peak; 13 J; **Pw 0.25 W**; C 300 pF; IR ≤ 50 µA @ 83 %·V1mA (166 V); −40…+105 °C |
| `ptc-mf-r050` | Bourns **MF-R050** polymer PTC: **Ihold 0.50 A / Itrip 1.00 A** @ 23 °C still air; R25 0.41 / 0.77 / 1.17 Ω (min/nom/max); post-trip R1 ≤ 2.5 Ω; time-to-trip 2.5 s @ 4.0 A typ; Vmax 60 V; Imax 40 A; tripped power 0.75 W typ; −40…+85 °C |
| `ptc-mf-r110` | Bourns **MF-R110**: **Ihold 1.10 A / Itrip 2.20 A**; R25 0.10 / 0.18 / 0.27 Ω; time-to-trip 5.5 s @ 6.6 A typ; Vmax 30 V; Imax 40 A; tripped power 0.70 W typ |
| `ntc-ntcle100e3103` | Vishay **NTCLE100E3103JB0** radial bead: **R25 10 kΩ ±5 %**; **B25/85 3977 K ±0.75 %**; R/T table 32.554 k @ 0 °C, 10 k @ 25 °C, 3.605 k @ 50 °C, 1070 Ω @ 85 °C, 677 Ω @ 100 °C; **Ptot 0.5 W**; α −4.38 %/K @ 25 °C; −40…+125 °C |

## Laws

**MOV (ZnO power law).** `i(V) = sign(V)·(IRef·(|V|/VRef)^α +
gleak·|V|)` — two-point fit of α through the datasheet's
**(V1mA, 1 mA)** and **(VC @ IPP)** rows:

* 14D471K: α = ln(50/0.001)/ln(775/470) = **21.633917270782096**
* 07D201K: α = ln(10/0.001)/ln(340/200) = **17.357425567786187**

`gleak` is **budgeted**, not borrowed: at 83 %·VRef the power law
already carries `IRef·0.83^α` (17.8 µA / 39.4 µA), the ohmic
companion carries the rest of the 50 µA spec so the **total lands
on the datasheet row exactly** (49.9 µA @ 390 V, 50.0 µA @ 166 V)
— and `g ≥ gleak > 0` at every voltage, so the matrix never sees a
zero pivot. Stamped as a one-shot Newton companion linearized at
the last operating point (the explicit style `StampDiode` uses);
the same `MovCurrentG` helper serves the stamp, the state commit
(heat = |V·i|), `DetectBurns` (pInst = |V·i|) and the readback —
one math, every path. The disc's junction C (430 / 300 pF) stamps
through `ElR.CpF`; lead-L and Johnson hiss are linear luxuries a
clamping disc doesn't take (skipped, by design). Burn: the
existing EMA/hold fuse law at the **continuous Pw** (0.6 / 0.25 W)
— sustained overvoltage cooks it, spikes pass; there is no
separate energy counter (documented below).

**PTC (polymer knee).** `R(T) = R25` for `T ≤ Ts`, else
`R25·exp(k·(T−Ts))` — `Ts = 60 °C`, `k = 0.184/°C` (≈ one decade
per 12.5 °C, the shape of a real PPTC R/T curve). The knee is
**calibrated against the engine's shared 60 °C/W body self-heat**
(the datasheet's R/T graph is not tabulated): Ihold 0.50 A
dissipates 0.198 W → settles ≈ 36 °C (below Ts → holds); the 1 V
trip fixture starts at 1.27 A (> Itrip) → heats past Ts and
settles at the **current-limiting equilibrium ≈ 0.64 A @ ≈ 64 °C**
— the classic PPTC self-regulation, emergent from R(T) + thermal
feedback, no special-case code. `RatedPowerW = 0`: a PTC never
"burns" — the trip **is** the protection.

**NTC (beta law).** `R(T) = R25·exp(B·(1/T − 1/298.15))`, T in
kelvin, **B = 3977 K** — reproduces the published table's 85 °C
point exactly (1070 Ω) and sits −1.2 % on the 50 °C point
(3563 vs 3605 Ω; the documented beta-vs-table gap). `Ptot 0.5 W`
feeds the same resistor burn law.

All three go through the extended `ResEffectiveOhm` — stamp,
state commit and readback share it (the round-29 contract), so a
hot NTC reads its live resistance, not the cold Value string.

## Fixtures (SelfTest)

* **MovPartsBehave** — defaults (both alphas, budgets, no body);
  V1mA anchor 471 V/1 k → **469.96 V, 1.037 mA**, P 0.49 W
  < 0.6 W, alive after 0.4 s; clamp pulse 600 V/1 k, 5×1 ms →
  **558.4 V, 41.6 mA**, no burn (spike passes); leakage
  390 V direct → **49.9 µA** (the 83 % row, exact); sustained
  600 V direct → P ≈ 110 W → **burns inside 30 ms**; 07D201K
  anchor 201 V/1 k → **199.99 V, 1.012 mA**.
* **PtcPartsBehave** — defaults; hold 0.395 V → **0.500 A @
  35.9 °C**, alive after 20 s; trip 1 V → settles **0.644 A @
  63.7 °C** (limited, `ThermalTempC` in 58…70), never burned;
  R110 hold 0.2035 V → **1.100 A @ 37.3 °C**.
* **NtcPartsBehave** — defaults; 1 V drive at 25 / 50 / 85 °C →
  **100.0 / 280.7 / 934.3 µA** (table points); 100 V direct →
  1 W > 0.5 W → **burns**.

## Documented gaps / decisions

* **No disc-varistor body in the census.** DIODE.PCBLIB carries
  no MOV disc (Ø7/Ø10/Ø14) and no PTC bean — MOVs ship with
  `Model3D = null` (the renderer's procedural fallback, never a
  fabricated mesh); PTC reuses the baked **DO-201** envelope and
  NTC the **DO-35** bead (nearest real envelopes, noted here).
* **PTC knee is a calibrated fit**: Ts 60 °C / k 0.184/°C come
  from the Ihold/Itrip straddle against the engine's 60 °C/W,
  not from a tabulated curve (Bourns publishes the graph only).
  Post-trip R1 residue (partial polymer recovery) is not modelled
  — the model returns to R25 below Ts (R1 remains a max bound).
* **MOV energy (125 J / 13 J) and Imax** are datasheet rows,
  not counters: the burn path is the continuous-rating EMA/hold
  fuse (as for every resistor), surge survival is the short-pulse
  exemption. A per-shot joule integrator would be a new burn law.
* **Beta vs table**: NTC points away from 25/85 °C carry the
  beta-model gap (−1.2 % at 50 °C, +6.5 % at 150 °C per Vishay's
  own comparison) — inside the test windows; a Steinhart–Hart
  mode is not warranted for one part.
* Base `resistor` and every other family untouched; netlist rows
  are `R{ref} {n1} {n2} {value}` (SPICE-shaped, engine-side
  physics from the part id).
