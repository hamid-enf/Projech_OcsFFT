# Power Lab — Inductor Reality (round-25)

Owner requirement: the inductor (سلف) gets the same treatment as the
capacitor — ~95 % of the physics that matters on a bench, with real
ChilaBoard graphics.

## Electrical model (engine)

Each `ind` instance is one **series branch**
`DCR + L_eff·di/dt`, discretised backward-Euler:

```
L_eff = L / (1 + (|i_prev| / Isat)²)          soft saturation
g     = 1 / (DCR + h / L_eff)                 (g = h/L, k = 1 when
k     = 1 − g·DCR                              DCR=0, Isat off —
i     = g · v_ab + k · i_prev                  bit-for-bit old math)
```

`LCompanion` is the **single** implementation shared by the stamp
and the state commit — duplicated math is how the two drift apart.

| Reality | Where | Behaviour |
|---|---|---|
| DCR | series resistance in the branch | sets the real DC current (`V/DCR`), `i²·DCR` heats the body |
| Saturation | `L_eff` in `LCompanion` | past `IndIsatA` the core saturates, L collapses toward air-core (floor `1e-4·L`), current rushes up like the real part |
| Copper tempco | `IndTempcoPpm` (default +3900 ppm/°C) | DCR grows with heat — the positive feedback of a real winding |
| Thermal memory | shared `Rth = 60 °C/W`, `τ = 8 s` | `P = i²·DCR(T)` → `T += Ambient + P·Rth`; survives Pause, resets on Stop |
| Max temperature | `DetectBurns` | `T > IndMaxTempC` → **fails OPEN** (`Burned`), repairable |
| Step size | `ChooseStep` | `h ≤ τ/4` with `τ = L / max(minR, DCR)` — a DCR-only coil's fast time constant is honoured |
| Repair | window Repair | clears `Burned` (generic loop, all parts) |

Rated current (`IndIratedA`) is the continuous datasheet number —
the thermal law is what actually burns the part.

## Live readbacks

- `ComponentCurrentA` → winding branch current (companion history;
  DCR and saturation already in it).
- `ComponentInductanceH` → the **effective** inductance at the last
  sub-step (collapsed past Isat) — not the nameplate.
- `ComponentPowerW` → dissipated watts `i²·DCR(T)` — never the
  reactive V·I.
- `ComponentVoltageV` → terminal voltage (generic pins).

## Panel (live, no restart)

`IndRow` (Properties, next to CapRow): **DCR Ω**, **Isat**,
**Irated**, **Tmax** — typed edits apply to the running solver.
`Value` is the inductance (`10m`, `10u`, `470u` — human spellings
accepted, see the capacitor doc's parsing section).

## Graphics + parameter families (ChilaBoard, round-28)

Every inductor STEP in the ChilaBoard shelf is extracted (zlib
streams matched by `FILE_NAME`), converted with cascadio and baked
by `tools/powerlab_bake_v4.py` — the shelf is **38 models**: the
whole PASSIVE_THD through-hole set and the whole PASSIVE_SMD
inductor set. Nothing in either library is left behind.

**The consistency law (owner, round-28):** a model's physical
parameters MUST match the graphic you see — a bigger package on the
sheet really carries more copper. The single source of truth is
`PowerLabInductorModels` (Core): the window's model lists, the
parameter application on every model change, and the self-test all
read the same table. Class-typical datasheet engineering values
(documented ranges — not one part's PDF):

| Family | Keys | DCR | Isat | Irated | MaxT | winding C |
|---|---|---|---|---|---|---|
| THT drum/can | `L6-8-3` | 0.10 Ω | 2.0 A | 1.0 A | 125 °C | 8 pF |
| | `IND10x12` | 0.055 Ω | 3.5 A | 2.0 A | 125 °C | 15 pF |
| | `IND7x3` | 0.28 Ω | 0.9 A | 0.55 A | 125 °C | 3 pF |
| Chip | `IND0402` → `IND1210` | 0.35 → 0.10 Ω | 0.35 → 1.3 A | 0.28 → 1.0 A | 125 °C | 0.3 → 1 pF |
| | `IND4532` | 0.08 Ω | 2.2 A | 1.6 A | 125 °C | 1.5 pF |
| SMD power | `DR0608` / `DR73` / `PulseRR` / `IND10x10` | 0.09 / 0.04 / 0.02 / 0.03 Ω | 2.6 / 6 / 10 / 8 A | 1.8 / 4 / 6.5 / 5 A | 130 °C | 3 / 6 / 10 / 8 pF |
| | `LPD3015` / `LPD5030` / `LPS4018` / `SLC1175` | 0.13 / 0.047 / 0.12 / 0.075 Ω | 2.6 / 4.5 / 2.4 / 3.2 A | 2.0 / 3.5 / 1.8 / 2.2 A | 130 °C | 2 / 4 / 2.5 / 4 pF |
| Coilcraft XAL | `XAL4014`…`XAL8080` (21 models) | 0.085 → 0.005 Ω by package | 5 → 36 A | 3 → 20 A | 155 °C | 3 → 26 pF |

Copper's tempco (+3900 ppm/°C) is the SAME for every winding — that
is physics, not an oversight; Isat, Irated, MaxT, DCR and the
winding capacitance all differ per model.

Model pickers honour only shelf keys (the shared default `0207`
would preview a resistor); a fresh inductor adopts the shelf's
first key the moment it is selected, so graphic and parameters
always agree. The winding self-capacitance is stamped every
sub-step (parallel `CpF` companion — the coil's self-resonance:
above SRF it behaves like a capacitor) and reads back through
`ComponentShuntFarad`.

## Tests

`PowerLabSelfTest.InductorReality()` (registered in `RunAll`):

1. **RL rise** — 10 V / 10 Ω / 10 mH, `Step(1 ms)` → `i ≈ 0.632 A`
   (one time constant).
2. **DCR owns DC** — 10 V into a 2 Ω winding → 5 A, and
   `ComponentPowerW ≈ 50 W`.
3. **Saturation** — 1 H, `Isat = 1 A`, driven toward 2 A → at
   `t = 0.15 s` the current rushes past the linear curve
   (`i > 1.05 A` vs ideal 1.04 A) and `L_eff < 0.9 H`.
4. **Thermal burn** — 10 Ω winding at 1 A = 10 W → over
   `IndMaxTempC` the winding opens (`Burned`), current reads 0,
   Repair clears the flag.

`PowerLabSelfTest.InductorFamiliesAreReal()` (round-28):

1. every shelf key carries a full family (DCR, Isat, Irated ≤ Isat,
   MaxT ≥ 100 °C, winding C > 0);
2. the families genuinely differ (≥ 20 distinct DCR/Isat values,
   ≥ 3 MaxT values — the «همه یکی هن» complaint is pinned);
3. chip DCR falls monotonically as the package grows (the
   graphics/parameters law);
4. `Apply()` stamps `XAL8080` onto a component and the engine reads
   the winding capacitance back.

Fixtures use **net labels** (the round-24/25 law): every label sits
on the pin cell, same-name labels bridge through the probe bus.
