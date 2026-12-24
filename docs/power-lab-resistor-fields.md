# Power Lab — resistor & transistor field effects (round-23)

Exit criterion of round-23 (the owner's words): the resistor may leave
the bench only when **graphics are real**, **performance is real**,
**every field demonstrably acts in real time**, and the **capacitive,
inductive and noise effects are in** — plus the transistor is finished
"like the resistor". This document is the evidence map: field → effect →
where it lives → how it is proven.

## 1. Resistor fields — what each one DOES (real time)

| Field | Effect (real, live) | Where | Proof |
|---|---|---|---|
| **Tolerance** | Derates the burn threshold: `limit = RatedPowerW × (1 − Tol/100)` — a 20 % part survives 20 % over-range, a 0.1 % part dies earlier | `PowerLabSimulationEngine.DetectBurns` | `ResistorsBurnOnRealRatings` (threshold contract) |
| **Bands** (4/5 + tol band) | Encode value + multiplier + tolerance **on the 3D body**, recomputed from the live Value/Tolerance | `ResistorBandBrushes` → cube overlay rings on the STEP body | cube redraw on any change (`BuildCube`) |
| **Power rating** (standard 1/20…5 W) | Sets `RatedPowerW` → burn threshold **and** the honest live dissipation readout | `SchematicComponent.RatedPowerW`, `DetectBurns` | `ResistorsBurnOnRealRatings` (¼ W burns at 14.4 W) |
| **Body thermals** (round-67) | Rating-scaled heat law: `Rθ = 130/P_rated` °C/W (a part at rating rises ~130 K), `τ = 8·sqrt(P_rated/0.25)` s, sustained fail at 350 °C auto (`ResRthCW`/`ResTauS`/`ResMaxTempC`, 0 = automatic). The pre-67 fixed 60 °C/W read 1200 °C on a 20 W part at rating | `AdvanceComponentThermals` | IGB example load settles ~94 °C; see `docs/power-lab-r67.md` §1 |
| **Model** (SMD 0201–2512 / THT 0204–0515) | (a) real STEP graphic per model, (b) **real parasitics**: series L and shunt C are computed FROM the model (table below) | cube `BuildCube` + `ElR.LsH/CpF` at `Create` | `ResistorParasiticsAreModelDriven` + cube shows the chosen package |
| **Mount** (DIP↔SMD) | Switches model list, graphic family (axial vs chip) **and** the parasitic regime (10 nH/0.7 pF axial vs 0.5 nH/size-scaled chip) | `SyncPhysicalPanel`, `ElR` parse | same test — chip L ≪ axial L |

All of them are read **every solve / every tick** while the simulation
runs — no rebuild, no restart (memory contract unchanged: Pause keeps,
full Stop resets).

## 2. Parasitics — the physics added in round-23

| Effect | Model | Implementation |
|---|---|---|
| **Series inductance** `Ls` | THT: `1 nH/mm of lead span` (0204 → 6.5 nH, 0207/0207-10 → 10 nH, 0207/13 → 13 nH, 0411 → 15 nH, 0515 → 19 nH); chip: **0.5 nH** | backward-Euler companion `i = (v + (L/h)·i_prev)/(R + L/h)` inside `Stamp` |
| **Shunt capacitance** `Cp` | THT: **0.7 pF**; chips: 0201 0.15, 0402 0.20, 0603 0.25, 0805 0.30, 1206 0.40, 1210 0.50, 2010 0.60, 2512 0.70 pF | same companion as the capacitor branch (`C/h` + history injection) |
| **Noise** (Johnson–Nyquist) | `σ_i = √(2kT/(h·R))` with **T = the body temperature** — a hot resistor hisses louder | Norton injection per sub-step (`NextGaussian`), pA at lab steps, real at MHz sampling |

Readbacks for the panel/tests: `ComponentSeriesHenry(id)`,
`ComponentShuntFarad(id)`.

## 3. Transistor (npn/pnp) — finished like the resistor

- **Model**: Ebers-Moll DC companion, both junctions, SPICE-style
  junction limiting (±0.75 V linearization), `β = comp.BetaHfe` read
  **live every sub-step**; thermal voltage `kT/q` follows the body
  temperature (hot transistor turns on softer).
- **Field**: `hFE` TextBox in Properties (BJT only), clamped 1–1000,
  applies to the running solver instantly (status line confirms).
- **Burn**: dissipation `Vce·Ic` over `RatedPowerW × (1 − Tol/100)` —
  the same law as resistors; burned → open (0 A honest readback),
  scorch ring + ✕ on the sheet, live temperature in Properties.
- **Heat**: per-part junction `Rθ` (`BjtRthCW`, fallback 60 °C/W) with the fixed `τ = 8 s` body law (resistors went rating-scaled in round-67; junction bodies kept their per-part law).
- **Graphics**: real ChilaBoard **TO-92** STEP (`TO-92_line_pin_2_5mm`).
- **Tests**: `BjtSwitchesAndBurns` (saturation, live β, burn, 0 A).

## 4. Graphics — the real ChilaBoard pipeline (round-23)

```
ChilaBoard Altium PcbLib (GPL-3.0)
  → OLE/CFB read (olefile) → Library/Models/* (zlib) → TOC (NAME=…STEP)
  → real STEP files (19 resistor + 8 chip + TO-92 extracted)
  → cascadio/OpenCascade → glTF (materials preserved: body, leads, bands)
  → offline bake → Views/powerlab_meshes.bin (EmbeddedResource, int16, mm)
  → PowerLabCubeMeshes.Load() → per-material WPF meshes in BuildCube
```

- **Selection drives the graphic**: `Model3D` picks the exact baked
  mesh (0204→0204 … 2512→2512, DIP↔SMD swaps family, npn/pnp→TO-92).
- **Colors are the model's own** (tan body, tinned leads, chip
  terminations); **value bands are repainted** on the axial body from
  the live Value/Tolerance (STEP's painted bands are hidden — a mesh
  whose paint doesn't match the entered value would lie).
- **2010 note**: ChilaBoard ships no 2010 STEP in PASSIVE_SMD — the
  2512 mesh is scaled to the real 2010 envelope (5.0×2.5×1.6 mm).
  Every other model is its own unmodified mesh.
- Procedural boxes remain only as a fallback for parts with no baked
  mesh yet.

## 5. Physics contract status (resistor exit gate)

| Item | Status |
|---|---|
| Ohm's law + temperature coefficient of copper wires | ✓ (round-9…14) |
| Real non-ideal sources (Rs, ripple, noise, leak, tempco, CC) | ✓ (round-14/17) |
| Thermal body model, burn, tolerance-derated threshold | ✓ (round-21/22) |
| Memory (Pause keeps / Stop resets) | ✓ (round-21) |
| Series L, shunt C, Johnson noise — model-driven | ✓ **round-23** |
| Temperature coefficient of resistance (TCR — live body heat scales the value the matrix solves) | ✓ **round-29** |
| Standard wattages, model tables, mount switching | ✓ (round-21) |
| Real per-model graphics + value bands | ✓ **round-23** |
| Transistor (switch, live β, burn, heat, TO-92 graphic) | ✓ **round-23** |
| Capacitor/inductor parts (C/L have models; ESR/ESL stamped since round-24) | ✓ |
| SOT-23 SMD transistor package | deferred (TO-92 shipped) |

Resistor: **the exit criterion above is met** — next parts can start.
