# Power Lab — Transistors (rounds 65 / 65.2)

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
live component fields every stamp. Round-65.2 added the
full-physics layer (series resistances, transit-time charges,
high-injection rolloff, velocity saturation, subthreshold,
temperature laws, per-part junction thermals) — the four
headline parts (2N3904, BC547/BC337, TIP120, 2N7000, AO3400/
AO3401, IRFZ44N) carry fitted values; the rest carry
family-typical ones. The new fields are not yet in the
Properties panel (engine/docs first, panel follows).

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
- **Series resistances rb/rc/re** — the internal junction
  voltages are solved from the terminal voltages by an inner
  Newton iteration (the eval point pnjlim'd from the stored
  state); the terminal Jacobian is the exact transform
  `(I + Fp·R)⁻¹·Fp`. Terminal Vbe therefore rises ~0.16 V
  between 1 mA and 100 mA on a 2N3904 (log pair + drops).
- **High injection (Ikf)** — β collapses as `1/(1+Ic/Ikf)`
  past the knee (the Gummel–Poon qb factor, with its
  derivative in the Jacobian).
- **β temperature coefficient** — `β(T) = β·(1 + tc·(T−25))`
  with tc ≈ +0.5 %/°C per part.
- **Cje/Cjc** — the nonlinear SPICE depletion-charge law
  (φ 0.75, m 0.5, fc 0.95) as charge companions on committed
  internal junction voltages.
- **Diffusion charge** — `Qf = τF·Icf`, `Qr = τR·Icr` with the
  per-part transit times (from fT): saturation storage delay
  is modelled (2N3904 ≈ 20 ns at Ic 48 mA / Ib 0.9 mA).
- Burn: `|Vce·Ic|` over the derated rating → failed open,
  reads 0 A (round-23 law, now per-part ratings) — judged
  only on converged march points; plus the junction trip:
  body temperature over **TjMax** (per part, 150 °C) burns
  the part. Self-heating follows the per-part **Rth**
  (`Tj = Tamb + P·Rth`, τ = 8 s body constant).
- TIP120 Darlington: one compound-gain junction pair
  (Is 1e-23, β 1000) so the terminal Vbe reads the two-junction
  ~1.27 V at 20 mA.

## MOSFET model (StampMosfet, level-1)

Shichman–Hodges square law in equivalent-drain coordinates (one
stamp serves both polarities):

- Triode: `Id = Kp·[a·Vds − Vds²/2]·(1+λVds) / (1+θ·a)`
- Saturation: `Id = ½·Kp·a²·(1+λVds) / (1+θ·a)`
- The overdrive `a` is the softplus-smoothed `Vgs−Vth`,
  compressed by velocity saturation to `a = vov/(1+vov/vc)`
  (vc per part; the fitted Kp values absorb it at the
  datasheet Rds(on) point).
- Below Vth an additive windowed subthreshold term carries
  the leakage (2N7000: ≈ 0.9 µA at Vgs 1.9 V, pA at 1.3 V).
- **θ** mobility degradation, **rd/rs** series resistances
  (3 fixed-point iterations inside the stamp), and the
  temperature laws `Vth(T)` (−2 mV/°C) and `Kp(T)`
  (−0.45 %/°C) — a hot AO3400 triode point reads ~0.78× its
  cold current.
- The eval voltages walk from the last limited point in
  ≤0.75 V trust-region steps (the limiter that keeps the
  common-drain follower's Newton from two-cycling).

Per part: **Vth** typical; **Kp fitted to the datasheet
Rds(on) maximum** (`Kp ≈ 1/(Rds(on)·(Vgs−Vth))` deep-triode);
**λ** small per family; **Cgs ≈ Ciss − Crss**, **Cgd ≈ Crss**,
**Cbd ≈ Coss − Crss** from the headline capacitances;
**body diode** Is per die size with the diode exponent cap;
**BVdss** avalanche past the knee; bulk effect available
(`MosGamma`, 0 for discrete parts whose bulk is the source
terminal). **Cgd/Cbd** are nonlinear junction charges (Cgs
stays a linear companion). Burn: `|Vds·Id|` over the derated
rating on converged points, plus the **TjMax** junction trip
with per-part **Rth** self-heating (the BJT laws).

Remaining level-1 honesty: the capacitances carry no bias
dependence beyond the junction-charge law, and the channel
has no short-channel DIBL. Square-law operating points are
pinned by the self-test; large-signal switching edges are
estimates, not waveforms.

## Examples (wired, ready to test)

| Id | Circuit | Analytic point |
|---|---|---|
| `BJT` | NPN switch (round-23) | saturated, Vce ≈ 0.11 V |
| `PNP` | PNP switch, emitter rail | Vec ≈ 0.08 V, Ic −11.9 mA |
| `BCB` | BC547 CE, divider + Re to −5 V | Vb 5.81 / Ve 5.11 / Vc 7.27, Ic 10.1 mA |
| `BCC` | BC337 emitter follower | Vb 3.68 / Ve 2.99, Ic 2.98 mA |
| `MCS` | 2N7000 common-source | Id 70.5 mA, Vd 2.95 V |
| `MCD` | IRFZ44N common-drain follower | Vs 5.06 V, Id 10.8 mA |
| `MCG` | 2N7000 common-gate | Id 0.28 mA, Vs −2.17 V, Vd 9.72 V |
| `PMOS` | AO3401 common-source (high-side) | V(Rd) 8.50 V, Id −181 mA, Vsd 3.46 V |
| `BCE` | BC547 CE amplifier (AC, round-65.7) | Ic 0.60 mA, gain ≈ −35× (20 mVpk → 0.65 Vpk) |
| `BCF` | BC337 emitter follower (AC) | Ic 3.04 mA, gain ≈ +0.99× |
| `BJCB` | 2N3904 common-base amplifier (AC; input sine offset-preset at the 5.3 V emitter bias so the cold start settles) | Ic 1.13 mA, gain ≈ +63× (non-inverting) |
| `BDAR` | TIP120 Darlington follower (AC) | Ic 2.58 mA, gain ≈ +0.99×, β≈1000 |
| `MCSA` | 2N7000 CS amplifier (AC) | Id 3.63 mA, gain ≈ −21× |
| `MCDA` | IRFZ44N CD follower (AC) | Id 10.8 mA, gain ≈ +0.99× |
| `MCGA` | 2N7000 CG amplifier (AC) | Id 3.41 mA, gain ≈ +20× (non-inverting) |
| `PMOSA` | AO3401 PMOS amplifier (AC) | Id −171 mA, gain ≈ −67× |
| `IGB` | IRGB20B60PD1 IGBT switch (DC, round-66) | Ic 12.19 A, VCE 2.06 V (datasheet typ 2.05 V @ 15 V/13 A) |
| `TRI` | BTA16-600B TRIAC latch (DC, round-66) | latched It ≈ 0.96 A through gate-off; drops out at main-off |
| `DIA` | DB3 DIAC relaxation (round-66) | sawtooth peak 32.0 V, LED flashes |
| `LMP` | Incandescent lamp 12 V/21 W on 6 V (round-66) | I ≈ 1.20 A, glow ≈ 0.34; melts open at 30 V |

## 3-D

TO-92 is the baked ChilaBoard STEP. TO-220 / TO-126 / SOT-23 are
modelled procedurally in the window (`AddTransistorProcedural`)
in real proportions — black epoxy body, tinned tab/legs — until
their STEPs are baked into `powerlab_meshes.bin`. The package is
selectable in the Properties model picker, and every placed
transistor shows its package (never the placeholder block).

## Round-66 power families: IGBT, TRIAC, DIAC, lamp

Four new device families join the engine (each law first validated
in a Python mirror against the datasheet headline points, then
ported stamp-for-stamp):

- **IGBT** (`ig-irgb20b60pd1`, `ig-fgh40n60`, `igbt`; template
  `G`, pins C G E). MOSFET level-1 channel core in eq-drain
  coordinates with a pn-drop offset current (`IgVpV`), `kp` fitted
  on the IRGB20B60PD1 VCE(on) typ point (2.05 V @ 15 V/13 A;
  mirror 12.99 A at exactly that point), the co-pack freewheel
  diode (E anode, C cathode, series-Rs fold) and the 600 V
  avalanche knee. Caps: Cge linear, Cgc Miller junction charge,
  Cce linear. The Properties Vth/Kp boxes drive `IgVthV`/`IgKp`
  live on an IGBT too. Note: the mirror's fitted `kp` belongs to
  this exact formula form (softplus overdrive + velocity
  saturation + mobility theta), so the port keeps the formula.
- **TRIAC** (`tr-bta16-600b`, `tr-bta24-600brg`, `triac`;
  template `T`, pins MT2 G MT1). Four-quadrant gate sensitivity
  (IGT/IL by quadrant pair, datasheet-banded), latching/holding
  currents, on-state `Vak = Dir*(VT0 + rd*I)`, off-state leak +
  Cak companion, dV/dt retrigger (400 V/us class) and the
  breakover trip. Firing is sticky within a sub-step and the
  commit follows the stamp decision — the latch never chatters
  on the linearization point. Burns: main-terminal power + Tj
  trip, and the gate overdrive trip |Ig| > IGM.
- **DIAC** (`diac-db3`, `diac`; rides the `D` template, intercepted
  by `IsDiac` — never a junction diode). Bidirectional breakover
  switch: off at the leak conductance to ±VBO (DB3 typ 32 V),
  on at `V = Dir*(Vo + R*I)` down to IH, 40 pF BE companion.
  Burns on the diode pulse law (20 ms EMA + 10 ms hold): a
  discharge pulse is ~5 W instant but ~6 mW average.
- **Lamp** (`lamp-230v60w`, `lamp-12v21w`, `lamp-24v5w`, `lamp`;
  rides the `R` template, intercepted by `IsLamp`). Filament law
  `R = Rcold*(T/Tamb)^1.2` with the first-order thermal mass sized
  through the rated point (tau 80 ms); glow
  `(T^4-Tamb^4)/(Trated^4-Tamb^4)` rides `DiodeLight` (canvas halo
  + the LED smoothing EMA); sustained >= 3400 K for 30 ms melts
  it open. Exact rated points in both anchors (230 V/60 W and
  12 V/21 W land on the nameplate within 0.1%).

Integration notes: TRIAC/DIAC latch state is fingerprinted into
`SwitchStampSig` (a firing swaps ~1e9 S of leak for tens of S of
on-state — the fast path must never reuse across it), and the
cycle skip denies any sheet carrying a new-family element (the
skip snapshot predates latch/filament state). Thermal bodies:
IGBT/TRIAC junction laws like the MOSFET; the DIAC body like a
diode; the lamp owns its `ThermalTempC` outright (filament kelvin).

Honesty limits: level-1 laws throughout (no IGBT tail current,
no TRIAC commutation dV/dt asymmetry beyond the single class
threshold, lamp spectrum is a glow scalar, not colour temperature).

## Round-66 scope note (trigger scan)

The owner's 2026-12-15 log (segment S5, planar triggered from the
borrowed bench session) showed 192 "trigger scan restarted"
warnings with `held=2000/2000/2000` frozen. Root cause: the
round-64.4 restart belt reset `searchG` to `FirstValidG` — below
the scan's own `minStart` (retainedFirst + preTrigger) — and
discarded the cursor the store had already clamped forward, so
every re-scan re-overflowed the instant the writer's next frame
landed: a livelock holding the store gate (ui-gaps, smeared
display) that never published a triggered capture. The belt now
restarts at `FirstValidG + preTrigger`, never moves the cursor
backwards, and coalesces its warning with restart telemetry
(count/searchG/frontier/firstValid/published/pre/post).
