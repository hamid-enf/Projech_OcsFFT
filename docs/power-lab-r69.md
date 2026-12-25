# Power Lab — Round 69: op-amp catalog, magnetics, fuses

R69 closes the three tracks the owner opened after the first clean
722/0 run: (1) a datasheet-based op-amp catalog with the behaviors a
real part shows in-world, (2) transformers and chokes with full
coupled-winding physics (the switching-design-critical track), and
(3) fuses with real protective behavior. Every new part number is
anchored to its datasheet envelope; every new engine law was
python-mirrored before it was stamped.

## Track 1 — op-amps (`OP69-*` self-tests, examples OPF/OPG/OPH)

New catalog parts (all `ApplyOpampDefaults` typ values, all live-
editable in the OP-AMP property row):

| Part | Class | Aol | GBW | SR | SatHi/Lo | Iq | Supply | Vos |
|---|---|---|---|---|---|---|---|---|
| OP07C | precision bipolar | 200k | 0.6 MHz | 0.3 V/µs | 2.5/2.5 V | 1.8 mA | 6–36 V | 75 µV |
| MCP6001 | RRIO CMOS, SOT-23-5 | 100k | 1 MHz | 0.6 V/µs | 0.05/0.05 V | 100 µA | 1.8–6 V | 1 mV |
| LM339 | comparator, open-collector | 200k | 1.3 MHz | 1.0 V/µs | —/0.12 V | 0.8 mA | 2–36 V | 2 mV |
| LM393 | comparator, open-collector | 200k | 1.3 MHz | 1.0 V/µs | —/0.12 V | 0.4 mA | 2–36 V | 2 mV |
| OPA2134 | FET audio, class-AB | 200k | 8 MHz | 20 V/µs | 1.5/1.5 V | 3 mA | 10–36 V | 0.5 mV |
| CA3140 | BiFET MOS-input | 100k | 4.5 MHz | 9 V/µs | 1.5/1.0 V | 4 mA | 5–36 V | 6 mV |

Two engine behaviors land with them:

- **Vos (`OpVosV`)** — the drive law reads `diff − Vos` in both the
  stamp secant and the commit, so a follower sits at `Vin − Vos`
  exactly like the silicon. The R67 parts gain their typ offsets
  (741 2 mV, LM358 2 mV, NE5532 0.5 mV, TL072 3 mV); the R67
  followers stay inside their bands (OP-A reads 2.998 V).
- **Open-collector (`OpOpenCollector`, LM339/LM393)** — when the
  committed drive wants HIGH, the output transistor is OFF: the
  stamp drops `go` to 1 nS instead of pulling the output up
  through Ro. The high state is a true open circuit (fit a
  pull-up); the sunk low state keeps the full Ro to the
  `Vce(sat)` rail (0.12 V). Self-test `OP69-LM339` proves both
  halves against a 10k pull-up on +5 V.

The MCP6001 gets its real SOT-23-5 body in the 3D cube (the other
op-amps keep the DIP-8 procedural package).

## Track 2 — transformers & chokes (`XF-*` self-tests, examples XFA/FXB)

`StampXfmr` is a coupled-inductor 2-port around **one committed
magnetizing-flux state** (`Imp` — the core's volt-second memory).
No new MNA rows: the magnetizing node is eliminated analytically
(the op-amp `hist` precedent), so `_branches` stays `_vs.Count`.
Per winding the stamp is the `LCompanion` BE pair (`g`, `k`) on the
hot DCR (copper +3900 ppm/°C on the body temperature) and the
leakage inductance; the magnetizing branch carries:

- **Saturation** — lagged soft law `Lm/(1+(Im/Isat)²)`, floored at
  2% of Lm (the air-core residue). Python mirror: EI48 230:12 at
  325 Vpk into 12 Ω reads **16.10 Vpk** (engine band 14–17.5);
  EE16 1:1 at 10 Vpk/1 kHz reads **9.78 Vpk**, and at 60 Vpk the
  ratio sags (54.2 Vpk) while the primary current explodes
  (~60 A — the saturation signature the test asserts through a
  1 Ω sense). Stable from T/240 down to T/12 sub-steps.
- **Core loss** — `Rc` across the magnetizing branch
  (`Pm = Vm²/Rc`; EI48 Rc 66k ≈ 0.8 W no-load at 230 V).
- **Leakage** — `Llk1` primary-referred (secondary `n²·Llk1`):
  load regulation and switch-node ringing live here.
- **Winding capacitance** — `Cp1/Cp2` BE companions across each
  winding (the SRF physics, same stamp as the inductor shelf).
- **Noise** — the primary DCR's Johnson-Nyquist hiss stamped with
  the ElL Norton law (`σ = sqrt(2kT/(h·Rhot))`).
- **Thermals** — winding heat `I1²R1hot + I2²R2hot + Vm²/Rc` into
  the frame's Rth at τ = 120 s; at the insulation-class ceiling
  (A=105/B=130/F=155 °C) the winding **fails open**.
- **Insulation puncture** — sustained primary volts past ~1.75×
  the rating for 10 ms opens the winding (diode-law hold
  semantics; `XF-E` drives 500 V DC into a 230 V EI30).
- **Flyback reality check** — the EE25 mirror on a stiff 310 V DC
  ramp: the core saturates at ~9 µs (Im ≈ 208 A by 49 µs) and the
  current runs to the R1-limited ceiling (344 A). That IS the
  hardware behavior on an ideal source — which is why real
  flyback primaries are current-limited. The test asserts the
  saturation runaway *and* the resistive bound.

Catalog (frame values off each family's datasheet envelope;
`ApplyXfmrDefaults`, all fields live-editable in the TRANSFORMER
row — n, Lm, Isat, R1, R2, Llk, Rc, Cp1, Cp2, Vrated):

| Part | Frame | Ratio | Lm | Isat | R1/R2 | Llk1 | Rc |
|---|---|---|---|---|---|---|---|
| tx-ei30-2va | EI30 2 VA | 230:12 | 1.8 H | 0.30 A | 260 Ω / 3.2 Ω | 18 mH | 150k |
| tx-ei38-3va | EI38 3 VA | 230:24 | 2.8 H | 0.38 A | 150 Ω / 5.5 Ω | 28 mH | 115k |
| tx-ei48-5va | EI48 5 VA | 230:12 | 6 H | 0.22 A | 55 Ω / 0.28 Ω | 91 mH | 66k |
| tx-ei66-20va | EI66 20 VA | 230:24 | 12 H | 0.85 A | 18 Ω / 0.45 Ω | 0.22 H | 40k |
| tx-ei86-50va | EI86 50 VA | 230:24 | 18 H | 1.6 A | 6.5 Ω / 0.16 Ω | 0.35 H | 26k |
| tx-ee16-pulse | EE16 ferrite | 1:1 | 2.2 mH | 1.2 A | 0.8/0.8 Ω | 6 µH | 2.2k |
| tx-ee25-flyback | EE25 gapped | 62:4 | 1.1 mH | 2.5 A | 0.9/0.04 Ω | 15 µH | 250k |
| tx-ee42-flyback | EE42 gapped | 68:6 | 2.4 mH | 5.0 A | 0.3/0.015 Ω | 28 µH | 220k |
| choke-cm-10mh | CMC toroid | 1:1 | 10 mH | 8 A | 0.35/0.35 Ω | 25 µH | 1e9 |

The generic `transformer` part is upgraded from its R67 refusal
(it now stamps the same law at 1:1, Lm 10 mH). The CMC wires
series-aiding (dots p1/s1): common-mode current sees `Lm`,
differential current sees only the 25 µH leakage — the physics
falls out of `Im = i1 + n·i2` with the signs as stamped.

3D: procedural bodies in real frame proportions (EI laminate
stack + copper window + label + 2+2 pins; EE E-halves + bobbin +
gap tape; CMC standing toroid with copper bands). KiCad's
`Transformer_THT.3dshapes` STEPs (CHK_EI30-2VA/EI38-3VA/EI42-5VA)
are the bake source for the cube manifest when the offline bake
pipeline next runs — the envelopes here are the same frames'.

## Track 3 — fuses (`FU-*` self-tests, example FUS)

`StampFuse` + the thermal advance own one law: the element is a
first-order thermal mass driven toward
`Tamb + ΔT_rated·(I/In)²`, sub-stepped at τ/40 (the lamp slice),
melting open at `FuseMeltC` (300 °C). The two IEC 60127 bands:

- **Fast F** — ΔT_rated 150 K, τ₀ 0.9 s·In^0.35
- **Slow T** — ΔT_rated 140 K, τ₀ 12 s·In^0.35

Cold resistance follows the catalog law `Rcold ≈ 0.09·In^-0.9` Ω
(F0.5A → 0.168 Ω, T5A → 0.0211 Ω) with copper's +0.4 %/°C climb
while hot. Python-mirror melt times (In = 1 A):

| | 1.35× | 1.5× | 2× | 3× | 5× | 10× |
|---|---|---|---|---|---|---|
| F | never | 1.52 s | 0.55 s | 0.21 s | 0.07 s | 0.02 s |
| T | never | 24.8 s | 8.1 s | 3.0 s | 1.0 s | 0.24 s |

The 1.35× never-melts threshold is deliberate: at 1.35× In the
steady element rise (140·1.35² = 255 K → 280 °C) stays under the
300 °C melt point, so a fuse *carries* a modest overload forever
and clears a real fault — the protective behavior, not a timer.
Self-tests: `FU-A` F1A at 3× (~0.2 s, then ~0 V across the load),
`FU-B` T1A at 1.5× (intact at 2 s, open by 30 s), `FU-C` T1A at
1.1× (never), `FU-D` F0.5A at 10× (~10 ms).

Catalog: generic fuse (T1A), 5×20 F0.5A/F1A/T1A/T5A (250 V), SMD
1206 F1A (125 V) — In, F/T band, voltage and Rcold override are
live in the FUSE property row. 3D: glass cartridge (pale tube,
nickel caps; a blown element scorches the middle and darkens the
caps) and the 1206 chip block with its black witness scar.

## Examples

OPF (OP07C follower), OPG (MCP6001 single-rail follower), OPH
(LM339 comparator + pull-up + LED), XFA (EI48 mains, secondary
wires gauged 40 mil for its 1.3 A), FXB (EE16 pulse → diode →
100 µF reservoir, primary gauged 40 mil), FUS (T1A on a 24 V rail
into 4 Ω = 6× In, loop gauged 200 mil, 200 W load, VM+AM meters).
XFA/FXB/OPF/OPG join the analytic-peak sweep; FUS joins the
DC-metrology list.

## Honest limits (documented, not hidden)

- Transformer core loss is a constant `Rc` (no Steinmetz
  frequency exponent); Barkhausen noise is not injected (the
  winding Johnson hiss is). Inter-winding capacitance is folded
  into Cp1/Cp2 rather than stamped as a bridging C.
- The saturation law is the inductor shelf's soft
  `Lm/(1+(Im/Isat)²)` — one law everywhere; it does not model
  the sharp B–H knee or remanence/hysteresis loop area.
- Fuse arc behavior at interruption (voltage rating enforcement
  across the open element) is carried as the part's rating text,
  not a dynamic arc model; the melt law is the protection.
- TL431-class shunt references are not in this round (a
  different device class from the op-amp stamp).
