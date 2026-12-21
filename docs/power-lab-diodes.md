# Power Lab — diode families (run-3 infrastructure)

Round-30f builds the DIODE INFRASTRUCTURE: the physics and behaviour
shared by ≥95 % of the catalog's diode rows, with no specific part
numbers (the LED run goes into optics next). The census is
`external/chila_db.csv`: `diode.SchLib` 135 rows (schottky 80,
zener 35, bridge 19, fast 14), `led(diode).SchLib` 78,
`protect_tvs_esd_fuse` TVS rows.

## The device (engine)

`StampDiode` linearizes exactly like `StampBjt` — from the previous
solution, as a Norton equivalent (conductance + history current):

* **Forward:** Shockley `I = Is·(e^(Vd/nVt) − 1)`; the linearization
  exponent is capped at **45** (finite exp, conditioned matrix), and
  the cap scales with `n·Vt` so every family's operating point —
  0.3 V schottky to 2.1 V LED — is reachable by the sub-step walk.
  `nVt = n·kT/q` uses the part's live temperature (the BJT's law).
* **Reverse:** leakage ≈ −Is; **beyond the breakdown knee** a
  piecewise-linear clamp region (slope `1/Rdyn`) is the zener/tvs IV
  — the clamp voltage IS their rating.
* **Bulk Rs** stamps as a real series `ElR` behind an internal node
  (the contact's precedent): the junction law stays pure.
* **Depletion capacitance:** `Cj = Cj0/(1+|Vd|/Vj)^m`, backward-Euler
  companion on the terminal-voltage history (committed with the L's).
  Diffusion capacitance of a strongly conducting junction:
  documented-deferred (with the LED optics of run-4).
* **Emission (LED):** `DiodeLight = clamp(If / IfRating, 0..1)`,
  written live every stamp; 0 when reverse or burned.
* The junction joins the **island graph** like any two-pin element
  (the BJT skips it because its pins are label-wired by the pin law).

## Burn laws (`DetectBurns`)

1. **Reverse overvoltage** — `Vd < −Vr` on a NON-clamp family
   (std/signal/schottky/led/bridge) punctures instantly. Zener/tvs
   are `clamp` kind: breakdown is their function, so they die of
   **heat** instead.
2. **Fuse-style power** on `|If·Vd|` vs `DiodePowerW` (0 = never
   chosen = never burns): 20 ms EMA average held over the rating for
   10 ms, or `1000×` in one instant (the R law's semantics).
3. **Gross overcurrent:** `|If| > 50×IfRating` in one instant.

## Readbacks

`ComponentVoltageV` = pins[0] − pins[1] (A−K; bridge P−N) through
the generic path; `ComponentCurrentA` returns the junction's stamped
current entering pin 1 (a bridge sums its four at the + pin by KCL).

## Families (`ApplyDiodeDefaults`, class values not part numbers)

| Part | Kind | Is / n | Vf @10 mA | Reverse rating | If / P | Cj0 |
|---|---|---|---|---|---|---|
| `diode` | std | 1e-12 / 1 | ≈0.60 V | 600 V (burn) | 1 A / 1.5 W | 25 pF |
| `d-signal` | signal | 1e-14 / 1 | ≈0.72 V | 100 V (burn) | 0.2 A / 0.5 W | 4 pF |
| `d-schottky` | schottky | 1e-7 / 1 | ≈0.30 V | 40 V (burn) | 0.3 A / 1 W | 50 pF |
| `d-zener` | zener | 1e-12 / 1 | ≈0.60 V | **5.1 V knee, clamp** | 0.05 A / 0.5 W | 50 pF |
| `d-tvs` | tvs | 1e-12 / 1 | ≈0.60 V | **5.0 V knee, ≈1 Ω** | 0.1 A / 5 W | 100 pF |
| `d-led` | led | 1e-19 / 2 | ≈1.90 V | 5 V (burn) | 0.02 A / 0.1 W | 30 pF |
| `d-bridge` | bridge | ×4 std | ≈0.65 V | 600 V (burn) | 1 A / 1.5 W each | 25 pF each |

Pins: `[A, K]` for junctions; the bridge is `[P, N, AC1, AC2]` and
stamps four junctions (`AC1/AC2 → P`, `N → AC1/AC2`). Netlist: the
two-pin template `D{ref} A K {value}`; the bridge's first junction
rides `{n3} → {n1}` and NetlistBuilder appends the other three
(`D…b/c/d`, unique ref suffixes). `ComponentCurrentA` on a bridge
reads the + pin's KCL sum (negative while it supplies the load).

## Symbols

Standard triangle+bar; the zener's bent cathode, the TVS's
double-hooked cathode, the schottky's S-serif, the LED's two emission
arrows, and the bridge's diamond with four drawn junctions.

## Tests (`DiodeFamiliesBehave`)

Forward drop ≈0.65 V (9.3 mA load) · reverse isolation < 1 µA ·
zener clamp −5.1 V feeding 6.9 mA without burning · LED lit at
24 mA (`DiodeLight > 0.5`) · 60 V reverse punctures the 40 V
schottky · the bridge feeds its load through two parallel junctions
· family parameters land per family.

## Round-4: performance physics + LED optics (landed)

**Quantitative laws (emergent, no fudge factors):**

* **Is(T)** — the saturation current carries its own temperature
  law `Is(T) = Is25·(T/298.15)³·exp[−Eg/k·(1/T − 1/298.15)]` with
  the family's bandgap `DiodeEgEv` (silicon 1.12, schottky barrier
  0.7, the LED colours ≈ their photon energy: red 1.95 … blue
  2.65). The Vf coefficient (≈ −2 mV/°C) and the reverse-leakage
  doubling every ~10 K follow from the junction law itself.
* **Is-scaled exponent ceiling** — the linearization cap is
  `ln(1e6/Is)` in exponent units: silicon walks ~nVt per sub-step
  from its ≈1.1 V ceiling, while a blue LED's 3.1 V point
  (Is 2e-28) sits under its own ~4 V ceiling. A fixed-voltage cap
  would strand any drop above it.
* **Knee tempco** `DiodeBvTempcoVC` (V/°C): **−1 mV/°C zener**
  (field emission, knee falls with heat) vs **+2 mV/°C TVS**
  (avalanche, clamp rises) — the qualitative zener/avalanche split.

**Switching behaviour (qualitative):**

* **Reverse recovery** — the diffusion capacitance
  `Cd = τrev·GLast` (the PREVIOUS stamp's conductance, so the flip
  that collapses the instant g still finds the stored charge)
  discharges as a real reverse current, then the junction blocks.
  `DiodeTauRevS`: std/bridge 20 µs (soft rectifier), signal 4 ns,
  **schottky/LED/zener/tvs 0 — no minority storage** (the
  schottky's snap-clean flip is asserted in the test).

**LED optics:**

* Colour families with fitted Is at 25 °C (class Vf at 20 mA):

  | Part | Vf @20 mA | Is | Eg | hue |
  |---|---|---|---|---|
  | `d-led` (green) | ≈2.06 V | 1e-19 | 2.4 | green |
  | `d-led-red` | ≈1.95 V | 9.1e-19 | 1.95 | red |
  | `d-led-yellow` | ≈2.05 V | 1.2e-19 | 2.17 | yellow |
  | `d-led-amber` | ≈2.00 V | 3.5e-19 | 2.1 | amber |
  | `d-led-blue` | ≈3.10 V | 2.0e-28 | 2.65 | blue |
  | `d-led-white` | ≈3.10 V | 2.0e-28 | 2.7 | white |

* `DiodeLight = clamp(If/IfRating, 0..1)` drives a **coloured halo
  on the canvas** (hue from `DiodeColor`, alpha from the light)
  and the panel's dot + live line (`Vd … V · I … mA · light … % ·
  in breakdown`), refreshed every sim tick.
* The **DiodeRow** properties panel carries the family name, the
  colour dot, editable `Vr / If / P` ratings and the live junction
  line.

## Round-5: baked STEP bodies (landed)

The families now carry real geometry, baked from the ChilaBoard
`DIODE.PCBLIB` (49 models) and `LED.PCBLIB` (51) through the
switches' pipeline (OLE → zlib → STEP → cascadio → `PLM1`). The
LED library's TOC order does **not** align with its stream order —
every family pins a content-verified stream index (FILE_NAME, and
for the colour-less `led_0402` quartet the glTF material colour);
the bake script is idempotent and stays untracked
(`external/bake_diode3d.py`, report `external/diode_mesh_report.json`).

| Key | Family | Body (extent mm) |
|---|---|---|
| `DIODE-DO41` | `diode` | DO-41 glass axial (11.4 × 5.2 × 2.7) |
| `DIODE-DO35` | `d-signal` | DO-35 glass axial (3.6 × 6.5 × 1.7) |
| `DIODE-SCHOTTKY` | `d-schottky` | 1N5822-class rectifier (5.0 × 8.6 × 19.0) |
| `DIODE-ZENER` | `d-zener` | 1 W zener bead (8.4 × 2.7 × 4.3) |
| `DIODE-TVS` | `d-tvs` | TO-277A / SMPC (4.8 × 6.7 × 1.2) |
| `DIODE-BRIDGE` | `d-bridge` | bridge package (8.1 × 8.1 × 7.1) |
| `LED-D5R/G/Y` | red/green/yellow | 5 mm THT lens (colored material) |
| `LED-D3Y` | `d-led-amber` | 3 mm THT lens |
| `LED-0402B` | `d-led-blue` | 0402 chip (blue emissive material) |
| `LED-1006W` | `d-led-white` | 1006 chip (white material) |

`ApplyDiodeDefaults` sets `Model3D` per family, the meshKey chain
resolves `comp.IsDiode` → `Model3D`, and the bin carries **78
models** (60 round-23 + 6 switches + 12 diode/LED).

## Round-6: the ordinary family by datasheet (landed)

Popular part numbers, one physics block each — the seven-part
`1N400x` ladder (Vishay 88503 / Diodes DS28002) and the 3 A
`1N5408` workhorse (Vishay 88516); base `diode` untouched.

| parameter | 1N4001…1N4007 | 1N5408 | model |
|---|---|---|---|
| VRRM | 50/100/200/400/600/800/1000 V | 1000 V | `DiodeBreakdownV`/`MaxReverseV` = ladder step |
| IF(AV) | 1.0 A @ 75 °C | 3.0 A @ 100 °C | `DiodeMaxCurrentA` |
| VF | ≤ 1.0 V @ 1 A (fit ≈ 0.91 V typ) | ≤ 1.2 V @ 3 A (fit ≈ 1.1 V) | `Is` 7.02767e-9, `N` 1.80803, `Rs` 0.034/0.046 Ω (MODPEX-card class) |
| IR @ rating | 5.0 µA @ 25 °C | 5 µA @ 25 °C | **`DiodeLeakA`** → smooth `gleak = IR/VRRM` companion (new, run-6): continuous at 0 V, negligible forward (nS slopes), exact at the rating |
| trr | 2.0 µs typ @ 0.5 A/−1 A | not specified (slow diffused) | `DiodeTauRevS` 2 µs / 20 µs class |
| CJ | 8 pF @ 4 V, 1 MHz (→ Cj0 ≈ 15 pF, Vj 0.7, m 0.333) | 30 pF @ 4 V (→ ≈ 56 pF) | `DiodeCj0F`/`VjV`/`CjExp` |
| PD / body | 1.25 W ((150−25)/100) · DO-41 | ≈ 5 W ((150−25)/25) · DO-201AD | `DiodePowerW`, `Model3D` `DIODE-DO41`/`DIODE-DO201` |
| IFSM | 30 A (8.3 ms), I²t 3.7 A²s | 200 A (8.3 ms) | EMA surge law (round-4) |

`d-1n4001` … `d-1n4007` + `d-1n5408` (8 parts, category Power);
79 baked bodies after the round-5 set (added `DIODE-DO201`).
Test `OrdinaryDiodesBehave`: VF ≈ 0.91 V @ 1 A inside the datasheet
envelope, ladder Vf equality (only VRRM differs), 100 V reverse
punctures the 50 V part while the 400/1000 V parts hold, leakage
≈ 0.5 µA at 100 V (5 µA × 100/1000), trr flip discharges then
blocks, and both bodies/ratings land on the defaults.

## Round-7: the bridge family by datasheet (landed)

The GBU8xx 8 A ladder (SMC N1890 — VRRM by part number) + the
MB10S SMD workhorse (Diodes DS39045); base `d-bridge` untouched.
Four-pin parts (P N AC1 AC2) stamp the four junctions directly —
the bridge convention holds Rs = 0 (package lead resistance rides
in the junction law), so the VF fits are pure-Shockley dual-point
fits inside the datasheet envelope.

| parameter | GBU801…GBU810 (6 parts) | MB10S | model |
|---|---|---|---|
| VRRM | 100/200/400/600/800/1000 V | 1000 V | `DiodeBreakdownV`/`MaxReverseV` = ladder step |
| IO | 8.0 A @ 40 °C | 0.8 A @ 40 °C (0.5 A small pad) | `DiodeMaxCurrentA` |
| VF (per element) | ≤ 1.0 V @ 4 A, ≤ 1.1 V @ 8 A → fit 0.981/1.013 V | typ 0.93 V @ 0.8 A (max 1.1) → fit 0.931 V | `Is` 2.8e-9 / 1.649e-9, `N` 1.8, `Rs` 0 |
| IR @ rating | 5.0 µA @ 25 °C | 5 µA (typ 0.2) | `DiodeLeakA` → gleak companion (run-6 law) |
| trr | not specified (mains standard recovery) | 1.5 µs typ (Vishay MB2S..MB10S) | `DiodeTauRevS` 20 µs class / 1.5 µs |
| CJ | 75 pF @ 4 V, 1 MHz per leg (SMC → Cj0 ≈ 140 pF) | 8 pF (→ Cj0 ≈ 15 pF) | `DiodeCj0F`/`VjV`/`CjExp` |
| PD | 5.95 W per leg ((150−25)/21, RθJA 21 K/W) | 1.67 W ((150−25)/75) | `DiodePowerW` (per-junction fuse, `DetectBurns`) |
| IFSM | 200 A (8.3 ms), I²t 166 A²s | 30 A, I²t 3.74 A²s | EMA surge law (round-4) |
| body | GBU inline 4-pin → `DIODE-BRIDGE` | MBS / TO-269AA → `DIODE-MBS` (baked stream 47) | `Model3D` |

`d-gbu801`, `d-gbu802`, `d-gbu804`, `d-gbu806`, `d-gbu808`,
`d-gbu810`, `d-mb10s` (7 parts, Power); 80 baked bodies.
Test `BridgePartsBehave`: GBU810 rectifies 10 V → 8.61 mA into
1 kΩ (two legs, VF fit), 150 V reverse punctures GBU801 while the
600/1000 V parts hold, MB10S rectifies 83.5 mA into 100 Ω, and
every rating/body lands on the defaults.

## Round-8: the zener family by datasheet (landed)

The `1N47xxA` 1 W ladder (Central R2 / onsemi / Fairchild /
Diodes — Vz 3.3…100 V ±5 %, DO-41), popular values only; base
`d-zener` untouched. Every part number carries its own table row
through `ApplyZener1N(vz, Izt, Zzt, VR, IR, TC)`:

| part | Vz @ Izt | Izt | Zzt | bv (model) | VR / IR | TC mid | MaxA = 1 W/Vz |
|---|---|---|---|---|---|---|---|
| 1N4728A | 3.3 V | 76 mA | 10 Ω | 2.540 V | 1 V / 100 µA | −0.065 %/°C → −2.15 mV/K | 303 mA |
| 1N4733A | 5.1 V | 49 mA | 7 Ω | 4.757 V | 1 V / 10 µA | +0.015 %/°C | 196 mA |
| 1N4735A | 6.2 V | 41 mA | 2 Ω | 6.118 V | 3 V / 10 µA | +0.0325 %/°C | 161 mA |
| 1N4739A | 9.1 V | 28 mA | 5 Ω | 8.960 V | 7 V / 10 µA | +0.055 %/°C | 110 mA |
| 1N4742A | 12 V | 21 mA | 9 Ω | 11.811 V | 9.1 V / 5 µA | +0.065 %/°C | 83 mA |
| 1N4749A | 24 V | 10.5 mA | 25 Ω | 23.738 V | 18.2 V / 5 µA | +0.0775 %/°C | 42 mA |
| 1N4764A | 100 V | 2.5 mA | 350 Ω | 99.125 V | 76 V / 5 µA | +0.0775 %/°C | 10 mA |

* **Knee anchor:** the clamp law reads `Vd = bv + i·(Zzt + Rs)`,
  so `bv = Vz@Izt − Izt·Zzt` puts the datasheet Vz EXACTLY at its
  test current (the base `d-zener`'s class value keeps the old
  zero-current anchor — class value, not a part number).
* **Temperature coefficient:** the table's %/°C range (mid-point)
  converted to V/°C — the SIGN flips across the series (zener
  effect below ~4.7 V, avalanche above), fed to the existing
  `DiodeBvTempcoVC` law; no new physics.
* **IR @ VR:** the run-6 gleak companion with `MaxReverseV = VR`
  and `LeakA = IR` — the datasheet point is the anchor.
* **PD = 1 W** → the fuse; `MaxCurrentA = PD/Vz` (continuous DC
  limit); VF ≤ 1.2 V @ 200 mA → Is 3.1e-17 fit (≈ 0.96 V);
  Cj kept at the family 50 pF (no per-part capacitance table in
  the captured datasheets — documented, not invented).
* Body: `DIODE-ZENER` (stream 26 = `Zener 1W.STEP`); 80 baked
  bodies unchanged.

Test `ZenerPartsBehave`: both rows land on the defaults, 1N4742
clamps at 12.0 V ≈ 20.5 mA ≈ Izt (inside the 11.40…12.60 V
window), +0.47 V/60 K vs −0.13 V/60 K temperature drift (the sign
flip), and 9.1 V reverse leaks ≈ 5 µA at VR.

## Round-9: the fast family by datasheet (landed)

The `UF4001…UF4007` ultrafast rectifier ladder (Vishay 88755 /
onsemi / Fairchild — VRRM 50…1000 V) + the `1N4148` (Diodes
DS12019 / Vishay 81857), the most-used signal switch; base
`d-signal`/`diode` untouched.

| parameter | UF4001…UF4007 (7 parts) | 1N4148 | model |
|---|---|---|---|
| VRRM | 50/100/200/400/600/800/1000 V | 75 V working (100 V non-rep. peak) | `DiodeBreakdownV`/`MaxReverseV` |
| IF | 1.0 A avg @ 55 °C | 300 mA cont / 150 mA avg | `DiodeMaxCurrentA` 1.0 / 0.3 |
| VF | typ 1.0 V, max 1.7 V @ 1 A → fit **1.000 V** | ≤ 1.0 V @ 10 mA → fit ≈ 0.71 V | `Is` 5.2e-15 / 1e-14, `N` 1, `Rs` 0.15 / 0.1 |
| trr | **50 ns** (4001–4003), **75 ns** (4004–4007) | **4 ns** | `DiodeTauRevS` → the run-4 recovery law |
| IR @ rating | 10 µA @ 25 °C | 5 µA @ 75 V | `DiodeLeakA` → gleak companion |
| CJ | 17 pF @ 4 V → Cj0 ≈ 32 pF | 4 pF **@ 0 V** → Cj0 = 4 pF | `DiodeCj0F` (Vj 0.7, m 0.333) |
| PD | 2.08 W ((150−25)/60, RθJA 60 K/W) | 0.5 W (RθJA 300 K/W) | `DiodePowerW` |
| IFSM | 30 A (8.3 ms) | 2 A @ 1 µs | EMA surge law (round-4) |
| body | DO-41 → `DIODE-DO41` | DO-35 → `DIODE-DO35` (the lib's exact `1N4148_Stand` STEP) | `Model3D` |

`d-uf4001` … `d-uf4007` + `d-1n4148` (8 parts, Power); 80 baked
bodies unchanged. Test `FastDiodesBehave`: UF4007 forward
0.75 A @ 0.96 V, the 75 ns flip discharges ≈ −0.93 mA then
blocks at ≈ 100 nA, 1N4148 9.3 mA @ 0.71 V, 90 V kills the 75 V
part / 60 V kills UF4001 / UF4007 holds 90 V leaking 0.9 µA,
and all three default sets land on the datasheet rows.

## Round-10: the schottky family by datasheet (landed)

The `1N5817/1N5818/1N5819` (1 A, DO-41) and `1N5820/1N5821/
1N5822` (3 A, DO-201AD) ladders (Vishay 88525 / Diodes ds23001 /
onsemi / Taiwan / ST / SMC); base `d-schottky` untouched.

| parameter | 1N5817/18/19 | 1N5820/21/22 | model |
|---|---|---|---|
| VRRM | 20 / 30 / 40 V | 20 / 30 / 40 V | `DiodeBreakdownV`/`MaxReverseV` |
| IF(AV) | 1.0 A @ TL 90 °C | 3.0 A | `DiodeMaxCurrentA` |
| VF (two points) | ≤0.450/0.550/0.600 V @ 1 A AND ≤0.750/0.875/0.900 V @ 3 A → **exact two-point fit** (N=1) | ≤0.475/0.500/0.525 V @ 3 A AND ≤0.850/0.900/0.950 V @ 9.4 A | `Is`/`Rs` per part (5817: 5.268e-6/0.1358 … 5822: 5.912e-6/0.0618) |
| IR @ rating | **1.0 mA** @ 25 °C | **2.0 mA** @ 25 °C | `DiodeLeakA` → gleak (the mA-class schottky leakage) |
| trr | none (majority carrier) | none | `DiodeTauRevS = 0` — no storage spike |
| CJ @ 4 V | 110 pF → Cj0 ≈ 207 pF | 200 pF → Cj0 ≈ 377 pF | `DiodeCj0F` (Vj 0.7, m 0.333) |
| PD | 2.0 W ((125−25)/50, Vishay RθJA) | 2.5 W ((125−25)/40, Taiwan RθJA) | `DiodePowerW` (TJ 125 °C) |
| IFSM | 25 A (8.3 ms) | 80 A (8.3 ms) | EMA surge law (round-4) |
| body | DO-41 → `DIODE-DO41` | DO-201AD → `DIODE-SCHOTTKY` (the lib's exact `1N5822` STEP) | `Model3D` |

`d-1n5817`, `d-1n5818`, `d-1n5819`, `d-1n5820`, `d-1n5821`,
`d-1n5822` (6 parts, Power); 80 baked bodies unchanged.
Test `SchottkyPartsBehave`: 1N5819 forward 0.79 A @ 0.57 V (the
schottky drop vs the 1N4007's 0.91 V), the τ = 0 flip shows only
the 0.25 mA leakage floor (no recovery spike), 30 V punctures
the 20 V part while the 40 V parts hold leaking 0.73 / 1.43 mA
(datasheet IR scaled through gleak), and both default sets land
on the tables.

## Round-11: the TVS family by part number (landed)

The `P6KE6.8A/P6KE12A/P6KE24A` (600 W, DO-15) and
`1.5KE6.8CA/1.5KE24CA` (1500 W, DO-201) clamps (Littelfuse /
Vishay 88369 / onsemi / Rectron); base `d-tvs` untouched.
Unidirectional "A" / bidirectional "CA" popular values only.

| parameter | P6KE6.8A / 12A / 24A | 1.5KE6.8CA / 24CA | model |
|---|---|---|---|
| VWM (standoff) | 5.8 / 10.2 / 20.5 V | 5.8 / 20.5 V | `DiodeMaxReverseV` → gleak anchor |
| VBR min @ IT | 6.45 (10 mA) / 11.4 (1 mA) / 22.8 (1 mA) | 6.45 (10 mA) / 22.8 (1 mA) | clamp knee **bv = VBR − IT·slope** |
| VC @ Ipp | 10.5 V @ 57.1 A / 16.7 @ 35.9 / 33.2 @ 18.1 | 10.5 @ 144.8 A / 33.2 @ 45.8 | clamp slope **Rdyn = (VC−VBR)/(Ipp−IT) − Rs** |
| IR @ VWM | 1000 / 5 / 1 µA | 1000 / 1 µA | `DiodeLeakA` → gleak (mA class on the 6.8 V parts) |
| PPPM | 600 W (10/1000 µs) | 1500 W | (pulse rating → Ipp column) |
| PD (steady) | 5.0 W | 5.0 W (Littelfuse 6.5) | `DiodePowerW` — sustained overstress dies of heat |
| VBR tempco | +0.057 / +0.078 / +0.094 %/°C → 0.003876 / 0.00936 / 0.02256 V/°C | same pairs | `DiodeBvTempcoVC` (run-8 law) |
| CJ | 100 pF family (no per-part table captured) | 100 pF | `DiodeCj0F` |
| body | DO-15 ≈ DO-201 envelope → `DIODE-DO201` | DO-201 exact → `DIODE-DO201` | `Model3D` |

The clamp law's terminal line `|Vd| = bv + i·(Rdyn + Rs)` is
anchored on BOTH table points, so V(IT) = VBR min and
V(Ipp) = VC hold exactly (Rs = 0.01 Ω bulk, all slopes exceed
it). `d-p6ke6-8a`, `d-p6ke12a`, `d-p6ke24a`, `d-1-5ke6-8ca`,
`d-1-5ke24ca` (5 parts, Power); 80 baked bodies unchanged.
Test `TvsPartsBehave`: 15 V standoff leaks 0.7 µA (no
conduction, no burn — clamp kind), 30 V / 47 Ω into P6KE24A
clamps at 0.151 A / 22.89 V under the 5 W heat limit, the
6.8 V class leaks its 1 mA at VWM, and every default lands on
the two-anchor computation.

## Round-12: LED part numbers — the Kingbright WP7113 trio (landed)

The `WP7113ID` (high-efficiency red, 627 nm) / `WP7113YD`
(yellow, 590 nm) / `WP7113GD` (green GaP, 565 nm) 5 mm
(T-1 3/4) indicator LEDs — Kingbright datasheets; base `d-led`
and the round-4 colour class parts untouched.

| parameter | WP7113ID | WP7113YD | WP7113GD | model |
|---|---|---|---|---|
| VF typ (max) @ test | 1.9 (2.3) V @ 10 mA | 1.95 (2.4) V @ 10 mA | 2.0 (2.4) V @ 10 mA | `Is` 2.381e-18 / 9.051e-19 / 3.441e-19 (fit, N 2, Rs 4) |
| λ peak / dom | 627 / 617 nm | 590 nm | 565 nm | `DiodeEgEv` = hc/λ → 1.98 / 2.10 / 2.19 eV |
| IF DC / peak | 30 / 160 mA | 30 mA class | **25 mA** / class | `DiodeMaxCurrentA` 0.030 / 0.030 / 0.025 |
| VR / IR | 5 V / ≤10 µA | 5 V / 10 µA class | 5 V / 10 µA class | `MaxReverseV` + `DiodeLeakA` → gleak |
| PD | 100 mW family (no per-part PD row captured) | same | same | `DiodePowerW` |
| CJ | 30 pF family | 30 pF | 30 pF | `DiodeCj0F` (Vj 1.5 LED) |
| TC VF | −1.9 mV/°C (datasheet) — matches the emergent Is(T) slope | — | — | (no fudge; run-4 law) |
| body | `LED-D5R` | `LED-D5Y` | `LED-D5G` | `Model3D` (baked 5 mm lenses) |

`d-wp7113id`, `d-wp7113yd`, `d-wp7113gd` (3 parts, Power); 80
baked bodies unchanged. **Documented gap:** the ChilaBoard
LED.PcbLib census carries no blue or white 5 mm THT lens (blue/
white exist only as 0402/1006 chips), so blue/white part
numbers stay the round-4 class parts `d-led-blue` /
`d-led-white` rather than growing a wrong-package body.
Test `LedPartsBehave`: ID at 5 V/150 Ω → 20.15 mA @ 1.98 V
with the red halo on, GD at 5 V/220 Ω → 13.5 mA @ 2.03 V,
6 V reverse punctures the 5 V rating, and all three default
sets land on the datasheet rows.

## Round-13: the LAST diode batch — SMD survivors (landed)

Three families in one round, closing the diode roadmap: the
SS14/SS34 SMD schottkys (Vishay 88746 / onsemi SS32–SS310), the
SA5.0A/SA12A/SA24A 500 W + SMCJ24A 1500 W clamps (Littelfuse),
and the LTST-C190KGKT 0603 green SMD LED (Lite-On). Two new
baked bodies: `DIODE-SOD128` (SMA-class, 4.8 × 2.5 mm) and
`LED-C190G` (the exact C190 lens) — **bin 80 → 82 models**.

### SMD schottkys

| parameter | SS14 (SMA) | SS34 (SMC) | model |
|---|---|---|---|
| VRRM / IF | 40 V / 1.0 A | 40 V / 3.0 A | `MaxReverseV` / `MaxCurrentA` |
| VF row | ≤ 0.50 V @ 1 A → Is 7.616e-7 | ≤ 0.50 V @ 3 A → Is 1.556e-5 | single row → Rs from the like-current run-10 class (0.1358 / 0.0618), N 1 |
| IR @ rating | 0.2 mA | 0.5 mA | `DiodeLeakA` → gleak (mA class) |
| PD | 1.42 W ((150−25)/88) | 2.27 W (RθJA 55) | `DiodePowerW` |
| IFSM | 40 A | 100 A | EMA surge law |
| CJ | 207 pF class (no row captured) | 377 pF class (distributor 200 pF agrees) | `DiodeCj0F` |
| body | `DIODE-SOD128` (new bake) | `DIODE-TVS` (TO-277A nearest — no DO-214AB body in the census) | `Model3D` |

### SA + SMCJ clamps (same two-anchor `ApplyTvs`, PD now a parameter)

| part | VWM | VBR @ IT | VC @ Ipp | IR | PD | tempco | body |
|---|---|---|---|---|---|---|---|
| SA5.0A | 5.0 V | 6.40 V @ 10 mA | 9.2 V @ 55.4 A | 600 µA | 3.0 W | +5 mV/°C | `DIODE-DO201` |
| SA12A | 12 V | 13.30 V @ 1 mA | 19.9 V @ 25.6 A | 1 µA | 3.0 W | +12 mV/°C | `DIODE-DO201` |
| SA24A | 24 V | 26.70 V @ 1 mA | 38.9 V @ 13.1 A | 1 µA | 3.0 W | +28 mV/°C | `DIODE-DO201` |
| SMCJ24A | 24 V | 26.70 V @ 1 mA | 38.9 V @ 38.6 A | 1 µA | 6.5 W | +28 mV/°C (αT 0.1 %) | `DIODE-TVS` (SMC-nearest) |

### SMD LED

| parameter | LTST-C190KGKT (0603 green) | model |
|---|---|---|
| VF | 1.90–2.40 V bins @ 20 mA → fit the bin midpoint 2.15 V (N 2, Rs 4 → Is 8.2e-20) | `Is` |
| λd / λp | 571 / 574 nm → Eg = hc/λ = 2.17 eV | `DiodeEgEv` |
| IF DC / peak | 30 / 80 mA | `DiodeMaxCurrentA` |
| PD / VR / IR | 75 mW / 5 V / 10 µA @ 5 V | `PowerW` / `MaxReverseV` / `LeakA` |
| body | `LED-C190G` — the exact LTST-C190GKT lens (new bake) | `Model3D` |

**Documented gaps:** LTST-C190KRKT (red) has a full datasheet
but the census carries no red 0603/0805 lens (green-only bodies);
blue/white SMD part numbers have neither a captured row nor a
body — they stay the class parts. `d-ss14`, `d-ss34`,
`d-sa5-0a`, `d-sa12a`, `d-sa24a`, `d-smcj24a`,
`d-ltst-c190kgkt` (7 parts, Power); bases untouched.
Tests `SsSchottkyBehave` (0.46 A @ 0.41 V, 0.44 A @ 0.29 V,
leaks 149/370 µA at 30 V, 60 V kills), `SaTvsBehave` (4 V
standoff 0.43 mA no-burn, SA24A clamps 0.083 A @ 26.78 V under
3.0 W, SMCJ24A 0.182 A @ 26.76 V under 6.5 W, all four
defaults), `SmdLedBehave` (19 mA @ 2.14 V + halo, 6 V
puncture, defaults).

## Documented-deferred (later)

* Brightness-vs-current droop curves, wavelength spectra and
  junction-temperature quenching of the emission (the linear
  `If/IfRating` normalization stands).
* RGB / bicolor packages (multi-die: the census's 54 RGB rows —
  a package of 2–3 junctions, like the bridge's four).
* Surge-current ratings (Ifsm half-sine) — the power law covers the
  thermal side; the sub-cycle surge envelope is not modelled.
* Tunnel / varactor / photodiode rows (2 + 1 + 0 rows in the
  census) and MOV/ESD arrays — < 5 % of the diode rows.
