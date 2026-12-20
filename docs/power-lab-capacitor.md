# Power Lab — Capacitor Reality (round-24)

Owner requirement: the capacitor must behave like a real part —
ESR/ESL, leakage, rated voltage, temperature, memory, and honest
failure — with complete graphics taken from the ChilaBoard library,
same pipeline as the resistors.

## Electrical model (engine)

Each `cap` / `cap-pol` instance is one **series branch**
`ESR + ESL·di/dt + C·dv/dt` in parallel with a **leakage resistance**,
discretised backward-Euler:

```
lh  = ESL / h
g   = 1 / (ESR + lh + h / C_eff)          C_eff = C·(1 + tempco·(T−25)·1e-6)
i   = g · (v_ab − (V_cap − lh·i_prev))     (state updated after each solve)
```

With `ESR = ESL = 0` and `tempco = 0` this is **bit-for-bit the old
ideal-cap companion**, so every pre-round-24 fixture keeps its result.

| Reality | Where | Behaviour |
|---|---|---|
| ESR | series resistor in the branch | limits inrush, `i²·ESR` heats the body |
| ESL | series inductor in the branch | opposes fast changes (same companion as L) |
| Leakage | parallel `1/R` conductance | keeps a real DC current (µA…mA) |
| Rated voltage | `DetectBurns` | `\|V\| > RatedVoltageV` (either polarity) → **puncture: honest SHORT** (`FailedShort`, ~0.5 Ω), repairable |
| Temperature coefficient | `C_eff` in stamp + state | body heat changes capacitance |
| Thermal memory | shared `Rth = 60 °C/W`, `τ = 8 s` | `P = i²·ESR + V²/Rleak` → `T += Ambient + P·Rth`; survives Pause, resets on Stop |
| Max temperature | `DetectBurns` | `T > CapMaxTempC` → **fails OPEN** (`Burned`), repairable |
| Switching | state (`V_cap`, `i`) every sub-step | charge/discharge/ripple follow the solve |
| Repair | window Repair | clears `Burned` **and** `FailedShort` |

Live readbacks: `ComponentCurrentA` returns the **total** branch
current — last sub-step series companion current (ESR/ESL included)
**plus** the parallel leakage conductance (at DC steady the series
term is 0 and the leak IS the current); `ComponentVoltageV` returns
the terminal voltage; `ComponentPowerW` returns the **dissipated**
watts (`i²·ESR + V²/leak + tanδ·|v·i|`) — never the reactive V·I.

## Families (round-25)

The **CAP** dropdown carries five real families. Each preset is a
datasheet-typical behaviour set (ESR, ESL, leakage, rated voltage,
tempco, max temperature, tan δ) applied live — the solver reads the
fields every sub-step, so pros and cons play out in real time. The
user's capacitance (`Value`) and `Vmax` are never overwritten by a
family switch.

| Family | ESR | ESL | Leak | Vmax | tempco | Tmax | tan δ | Character |
|---|---|---|---|---|---|---|---|---|
| Ceramic (عدسی) | 0.05 Ω | 1 nH | 1 GΩ | 50 V | +150 ppm/°C | 125 °C | 0.025 | cheap, fast, GΩ insulation; C drifts with bias/temperature (X7R) |
| Film (پلیستری, polyester) | 0.20 Ω | 5 nH | 5 GΩ | 63 V | −200 ppm/°C | 85 °C | 0.005 | non-polar, self-healing, best insulation; larger per µF |
| Polymer (پلیمری) | 0.01 Ω | 3 nH | 20 MΩ | 16 V | −400 ppm/°C | 105 °C | 0.02 | lowest ESR (mΩ) → almost no ripple heat; costly, low voltage, leakier |
| Electrolytic (الکترولیتی) | 0.15 Ω | 20 nH | 1 MΩ | 25 V | −2000 ppm/°C | 105 °C | 0.10 | cheapest big C; leakiest, dries out, strongest drift |
| Tantalum solid (جامد) | 0.10 Ω | 1 nH | 10 MΩ | 16 V | −100 ppm/°C | 125 °C | 0.05 | stable, compact, low ESR; surge-sensitive, fails SHORT |

`tanδ` heat is `tanδ·|v·i|` in the state loop (0 = off for legacy
fixtures); new capacitors default to the ceramic value (0.025).

### Value parsing (round-25)

`ParseSpiceValue` accepts human spellings: `µ`/`μ` (micro sign and
Greek mu), a trailing `F` after a scale suffix (`10uF`, `100nF`),
and `Ω`/`ohm`. Each of these used to fall through to `NaN` and the
caller kept **0 F** — an open circuit: zero current, zero heat,
voltage just follows the source (the live-run complaint). Bare
`10f` stays femto (SPICE law).

## Panel (live, no restart)

`CAP` row (capacitors only): **Type** preset — Ceramic / Electrolytic /
Tantalum — writes ESR, ESL, leakage, rating, tempco and max
temperature in one pick; then `ESR Ω`, `Vmax`, `Leak Ω`, `Tmax` are
editable live while the solver runs (same contract as `hFE`).

| Type | ESR | ESL | Leakage | Vmax | tempco | Tmax |
|---|---|---|---|---|---|---|
| Ceramic (default) | 0.05 Ω | 1 nH | 1 GΩ | 50 V | +150 ppm/°C | 125 °C |
| Electrolytic | 0.15 Ω | 20 nH | 1 MΩ | 25 V | −2000 ppm/°C | 105 °C |
| Tantalum | 0.10 Ω | 1 nH | 10 MΩ | 16 V | −100 ppm/°C | 125 °C |

## Graphics (ChilaBoard, same pipeline as resistors)

`tools/powerlab_bake_v4.py` extracts the capacitor STEPs from
`external/PASSIVE_THD.PCBLIB` (zlib STEP streams located through the
`MODEL.NAME=` records), converts them with `cascadio` (STEP → glTF)
and bakes them into the embedded `powerlab_meshes.bin` (PLM1, now
22 models):

| UI model | ChilaBoard STEP | family |
|---|---|---|
| `D5`, `D6`, `D8` | Ceramic Capacitor 5×3.75 / Disc d6 / Disc 0.2″ | THT ceramic disc |
| `EL5x7`, `EL6x7`, `EL10x16`, `EL10x25` | radial electrolytic 5×7 … 10×25 | THT electrolytic can |
| `0402`…`1206` | chip bodies shared with resistors | SMD (a chip cap looks identical to a chip resistor) |

The cube picks the model from `Mount` + `Model3D` (default `D5` THT /
`0603` SMD) and renders the STEP in its **own colours** — polarity
stripe and can markings included; value bands are never repainted on
capacitors (they are not a colour code).

## Tests

`CapacitorModelsReality` (SelfTest, +7 checks):

1. ESR limits the inrush — 10 V / 5 Ω / ESR 5 Ω draws ~1 A at t=0+
   (an ideal cap would draw 2 A).
2. Leakage keeps a real DC current — µA, not zero.
3. Over-rated voltage punctures the dielectric — honest short, reads
   ~0 V, never an open.
4. Over-temperature fails open (thermal runaway) — conducts nothing.
5. Repair reseals — both flags clear.
