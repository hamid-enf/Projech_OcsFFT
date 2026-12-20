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

## Graphics (ChilaBoard)

Extracted from `PASSIVE_THD.PCBLIB` (zlib STEP streams matched by
`FILE_NAME`), converted with cascadio, baked by
`tools/powerlab_bake_v4.py`:

| Key | Source STEP | Use |
|---|---|---|
| `L6-8-3` | `User Library-L6-8-3.STEP` | THT drum core (default) |
| `IND10x12` | `User Library-Inductor 10x12 (200 mils).STEP` | THT power can |
| `IND7x3` | `Inductor.STEP` (round-27 bake) | THT mini drum, 6.9 × 3.3 mm |
| `DR0608` | `Coilcraft-DR0608-DEFAULT.STEP` | SMD shielded power slug |

SMD chip inductors reuse the chip bodies (`0402`/`0603`/`0805`/
`1206`/`1210`) — a chip is a chip. `Model3D` is only honoured when
it comes from the inductor lists (the shared default `0207` would
preview a resistor).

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

Fixtures use **net labels** (the round-24/25 law): every label sits
on the pin cell, same-name labels bridge through the probe bus.
