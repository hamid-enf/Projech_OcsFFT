# Power Lab — Transistors (round-65)

BJT and MOSFET support completed in round-65: an exact-part-number
catalogue (23 parts), per-part datasheet behaviour in the engine,
wired examples for every stage topology, and a 3-D package beside
every placed transistor.

## Catalogue (library ids `q-*` / `m-*`)

| Id | Part | Type | Headline ratings | Package (3-D) |
|---|---|---|---|---|
| `q-2n3904` | 2N3904 | NPN | 40 V / 200 mA, PD 625 mW | TO-92 (baked STEP) |
| `q-2n3906` | 2N3906 | PNP | −40 V / −200 mA, PD 625 mW | TO-92 (baked STEP) |
| `q-bc547` | BC547 | NPN | 45 V / 100 mA, PD 500 mW | TO-92 (baked STEP) |
| `q-bc557` | BC557 | PNP | −45 V / −100 mA, PD 500 mW | TO-92 (baked STEP) |
| `q-bc337` | BC337 | NPN | 50 V / 800 mA, PD 625 mW | TO-92 (baked STEP) |
| `q-bc327` | BC327 | PNP | −50 V / −800 mA, PD 625 mW | TO-92 (baked STEP) |
| `q-2n2222` | 2N2222 | NPN | 40 V / 800 mA, PD 500 mW | TO-92 (baked STEP) |
| `q-2n2907` | 2N2907 | PNP | −60 V / −600 mA, PD 625 mW | TO-92 (baked STEP) |
| `q-tip31c` | TIP31C | NPN | 100 V / 3 A, PD 40 W | TO-220 (procedural) |
| `q-tip32c` | TIP32C | PNP | −100 V / −3 A, PD 40 W | TO-220 (procedural) |
| `q-tip120` | TIP120 | NPN Darlington | 60 V / 5 A, PD 65 W, hFE ≥ 1000 | TO-220 (procedural) |
| `q-bd139` | BD139 | NPN | 80 V / 1.5 A, PD 12.5 W | TO-126 (procedural) |
| `q-bd140` | BD140 | PNP | −80 V / −1.5 A, PD 12.5 W | TO-126 (procedural) |
| `m-2n7000` | 2N7000 | NMOS | 60 V / 200 mA, Rds(on) ≤ 5 Ω @10 V | TO-92 (baked STEP) |
| `m-ao3400` | AO3400 | NMOS | 30 V / 5.7 A, Rds(on) ≤ 28 mΩ @4.5 V | SOT-23 (procedural) |
| `m-irfz44n` | IRFZ44N | NMOS | 55 V / 49 A, Rds(on) ≤ 17.5 mΩ @10 V | TO-220 (procedural) |
| `m-irlz44n` | IRLZ44N | NMOS | 55 V / 47 A logic, Rds(on) ≤ 25 mΩ @5 V | TO-220 (procedural) |
| `m-irf540n` | IRF540N | NMOS | 100 V / 33 A, Rds(on) ≤ 44 mΩ @10 V | TO-220 (procedural) |
| `m-irl540n` | IRL540N | NMOS | 55 V / 36 A logic, Rds(on) ≤ 44 mΩ @5 V | TO-220 (procedural) |
| `m-irf3205` | IRF3205 | NMOS | 55 V / 110 A, Rds(on) ≤ 8 mΩ @10 V | TO-220 (procedural) |
| `m-ao3401` | AO3401 | PMOS | −30 V / −4 A, Rds(on) ≤ 60 mΩ @−4.5 V | SOT-23 (procedural) |
| `m-irf4905` | IRF4905 | PMOS | −55 V / −74 A, Rds(on) ≤ 74 mΩ @−10 V | TO-220 (procedural) |
| `m-irf9530n` | IRF9530N | PMOS | −100 V / −14 A, Rds(on) ≤ 117 mΩ @−10 V | TO-220 (procedural) |

The four generic parts (`npn`, `pnp`, `nmos`, `pmos`) stay as the
editable defaults; the exact ids carry their datasheet behaviour.
Behaviour lives in `ApplyTransistorDefaults`
(`SchematicSheet.cs`), applied at placement; the engine reads the
live component fields every stamp.

## BJT model (StampBjt)

Ebers–Moll transport pair linearized per step (Norton companion,
the diode's exponent-cap limiting `ln(1e6/Is)` so a Darlington's
~1.3 V Vbe is reachable), in equivalent-NPN voltages with the
terminal currents folded back by polarity (exact PNP mirror —
the pre-65 negation made a PNP read identically zero).

Per part:

- **Is** — fitted to the datasheet Vbe(on) point
  (`Is = Ic·exp(−Vbe/Vt)`); carries the round-62 Is(T) law
  (Eg 1.12 eV, factor exactly 1 at 298.15 K).
- **βf** — hFE table midpoint (`BetaHfe` field, live in the
  Properties panel, ≥ 1 honoured exactly). Reverse gain βr = 1
  (terminal law; saturation behaviour is carried by the
  transport pair, not a fitted βr).
- **Early** — forward transfer scaled by `(1 + Vce/VA)` plus its
  dIc/dVce conductance, VA per part.
- **BVceo** — smooth avalanche conductance past the knee.
- **Cje/Cjc** — constant junction capacitances as backward-Euler
  companions on committed junction histories (no voltage
  dependence — honest simplification).
- Burn: `|Vce·Ic|` over the derated rating → failed open,
  reads 0 A (round-23 law, now per-part ratings).
- TIP120 Darlington: one compound-gain junction pair
  (Is 1e-23, β 1000) so the terminal Vbe reads the two-junction
  ~1.27 V at 20 mA.

## MOSFET model (StampMosfet, level-1)

Shichman–Hodges square law in equivalent-drain coordinates (one
stamp serves both polarities):

- Triode: `Id = Kp·[(Vgs−Vth)Vds − Vds²/2]·(1+λVds)`
- Saturation: `Id = ½·Kp·(Vgs−Vth)²·(1+λVds)`
- Cutoff below Vth (no subthreshold — honest level-1 limit).

Per part: **Vth** typical; **Kp fitted to the datasheet
Rds(on) maximum** (`Kp ≈ 1/(Rds(on)·(Vgs−Vth))` deep-triode);
**λ** small per family; **Cgs ≈ Ciss − Crss**, **Cgd ≈ Crss**,
**Cbd ≈ Coss − Crss** from the headline capacitances;
**body diode** Is per die size with the diode exponent cap;
**BVdss** avalanche past the knee; bulk effect available
(`MosGamma`, 0 for discrete parts whose bulk is the source
terminal). Burn: `|Vds·Id|` over the derated rating.

Level-1 honesty: no velocity saturation, no subthreshold slope,
no gate voltage dependence of the capacitances. Square-law
points match hand analysis exactly (the self-test pins them);
large-signal switching edges are estimates, not waveforms.

## Examples (wired, ready to test)

| Id | Circuit | Analytic point |
|---|---|---|
| `BJT` | NPN switch (round-23) | saturated, Vce ≈ 0.11 V |
| `PNP` | PNP switch, emitter rail | Vec ≈ 0.10 V, Ic −21.8 mA |
| `BCB` | BC547 CE, divider + Re to −5 V | Vb 5.81 / Ve 5.11 / Vc 7.27, Ic 10.1 mA |
| `BCC` | BC337 emitter follower | Vb 3.68 / Ve 2.99, Ic 2.98 mA |
| `MCS` | 2N7000 common-source | Id 46.9 mA, Vd 5.31 V |
| `MCD` | IRFZ44N common-drain follower | Vs 4.95 V, Id 10.5 mA |
| `MCG` | 2N7000 common-gate | Id 0.28 mA, Vs −2.24 V, Vd 9.72 V |
| `PMOS` | AO3401 common-source (high-side) | Vd 4.03 V, Id −85.7 mA |

## 3-D

TO-92 is the baked ChilaBoard STEP. TO-220 / TO-126 / SOT-23 are
modelled procedurally in the window (`AddTransistorProcedural`)
in real proportions — black epoxy body, tinned tab/legs — until
their STEPs are baked into `powerlab_meshes.bin`. The package is
selectable in the Properties model picker, and every placed
transistor shows its package (never the placeholder block).
