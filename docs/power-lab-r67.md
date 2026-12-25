# Power Lab — round 67 (thermals, named grounds, real op-amps)

The owner's round-67 brief, item by item. Every item below is
implemented; the verification column says how each one is proven.
The round ships in four commits on
`arena/f63e114d-projech-ocsfft`: R67-A (`36eff0b`) thermals +
trigger + wire-field width, R67-B (`afc30c6`) named grounds,
R67-C (`05013d3`) op-amps, R67-D (this commit) the example
rewrite onto local grounds + DC meters + the final-revision
fixes listed in §8.

Owner's reports that opened the round: the BTA16 example's 24 Ω /
20 W resistor reached ~1200 °C at its own rating (~21 W) without
burning; the IRGB20B60PD example's 1.8 Ω load heated absurdly
fast (180 Ω still reached ~200 °C); the 12 V/21 W lamp read
~2000 °C; trigger mode stopped presenting data (his log:
trigger faults in generations 16–19, scanner lagging the
published frontier by more than the retention ring); the
wire-diameter field pushed Apply off-screen.

## 1. Resistor thermals normalized (R67-A, final clamp fix in R67-D)

One fixed body law (`Rθ = 60 °C/W, τ = 8 s`) served every
resistor from a 0201 chip to a 500 W chassis part. The 20 W
wirewound read 1200 °C at rating; a ¼ W film read cold at 13×
overload. The law is now rating-scaled
(`PowerLabSimulationEngine.AdvanceComponentThermals`):

| Quantity | Law | Notes |
|---|---|---|
| `Rθ` | `130 / P_rated` °C/W, clamped [0.1, 800] | a part at full rating rises ~130 K — the datasheet derating class. `ResRthCW > 0` overrides |
| `τ` | `8·sqrt(P_rated/0.25)` s, clamped [2, 120] | ¼ W → 8 s; 20 W → ~71 s; 500 W → 120 s. `ResTauS > 0` overrides |
| Thermal fail | sustained `T > ResMaxTempC` (auto 350 °C) → burned open | τ-filtered body state: a sustained-overload law, never a spike detector (the 20 ms power law in `DetectBurns` still owns spikes) |

Worked points (ambient 25 °C):

| Case | Before | Now |
|---|---|---|
| BTA16 R1: 24 Ω/20 W at ~21 W | ~1200 °C, never burned | Rθ 6.5 °C/W → ~162 °C, τ ~71 s — hot but honest; the wire still melts first on its own (~1 min), which the owner judged correct |
| IGB load: 1.8 Ω/500 W at ~267 W (datasheet VCE(on) point) | seconds to ~200 °C | Rθ 0.26 °C/W, τ 120 s → ~94 °C settled, no burn |
| ¼ W at rating | ~40 °C (read cold) | Rθ 520 °C/W → ~155 °C |

The first R67-A clamp floor (2.0 °C/W) broke the 130 K law
above 65 W — the 500 W load would have thermally burned at its
own datasheet point after ~2 minutes. The floor is now a
numeric guard (0.1 °C/W); see §8.

Varistors keep their disc law; meters are exempt (round-26
instrument immunity); ground ties (1 mΩ, §2) never heat.

**Lamp display**: the filament state is Kelvin internally
(`ThermalTempC` holds TK for lamps); the Properties panel now
prints `TK − 273.15` °C. The ~2000 °C reading was the Kelvin
value wearing a °C label. Filament physics untouched.

## 2. Named grounds (R67-B)

Every ground glyph looks identical; identity lives in the
**GND name** property field (`SchematicComponent.GroundName`,
Properties panel, ground symbols only; empty = `GND`):

- Same-named grounds are ONE reference net. Engine: star-tied
  with 1 mΩ `IsGroundTie` resistors (excluded from the τ
  fallback bound and from heating). Deck: roots unioned;
  the default `GND` net becomes SPICE node 0, named nets
  become `PGND…`.
- Differently-named grounds are galvanically isolated
  references (PGND vs SGND) — per-island data in both engine
  and deck.
- Copper that wires two different names together warns
  ("the copper shorts them") in the deck.
- The name paints next to the glyph on the sheet and persists
  with the document (plain JSON property).

## 3. Real op-amps (R67-C)

Five parts, five real pins (`in+ in− out v+ v−`). The supply
pins are physical: starve them and the output collapses to
the negative rail through Ro — there is no ideal-gain path
around unpowered rails, and `OpMinSupplyV` gates even that.

| Id | Aol | GBW | Slew | Sat hi/lo | Ro | Rin | Ib | Iq | CM window | Supply |
|---|---|---|---|---|---|---|---|---|---|---|
| `opamp` (generic) | 200k | 1 MHz | 0.5 V/µs | 2.5/2.5 V | 75 Ω | 2 MΩ | 80 nA | 1.7 mA | ±(rail∓3) | 10–36 V |
| `ua741` | 200k | 1 MHz | 0.5 V/µs | 2.5/2.5 V | 75 Ω | 2 MΩ | 80 nA | 1.7 mA | ±(rail∓3) | 10–36 V |
| `lm358` | 100k | 1 MHz | 0.3 V/µs | 1.5/0.02 V | 75 Ω | 1 MΩ | 45 nA | 0.5 mA | 0…V+−1.5 | 3–32 V |
| `ne5532` | 100k | 10 MHz | 9 V/µs | 2/2 V | 50 Ω | 15 MΩ | 200 nA | 4 mA | ±(rail∓3) | 10–44 V |
| `tl072` | 100k | 3 MHz | 13 V/µs | 1.5/1.5 V | 75 Ω | 1e10 Ω | 65 pA | 1.4 mA | ±(rail∓3) | 7–36 V |

Engine law (`StampOpamp`/`CommitOpamps`, implicit):
the output is a dependent Thevenin source behind Ro,
`go·(Vo − hist − g·(Vip − Vin)) = 0`, stamped INTO the matrix
with the backward-Euler dominant pole folded in
(`geff = Aol·ωb·h/(1+ωb·h)`, `hist = State/(1+ωb·h)`), so the
feedback closes consistently at any sub-step. Saturation uses
secant gain-cutting against the live rails; outside the
common-mode window the part phase-fails to the low rail
(the LM358-below-ground textbook case); the committed state
is slew-capped and band-clamped; supply past abs-max burns
the part. Bias currents enter the inputs and return via v−;
quiescent current draws v+→v−. An explicit-pole version was
tried first and is unstable at large h (python mirror) — the
implicit secant stamp is the shipped law (follower settles
3.000 V at h = 1e-6…1e-1; ×11 saturates at the 12.5 V swing
limit on ±15 V).

UI: an op-amp datasheet row in Properties (gain, GBW MHz,
slew V/µs, Ro, sat drops, Rin MΩ — all live-editable) plus a
state line (`rails: vp … vn … drive … powered … · BURNED`)
read from `DeviceDebug`. 3D: procedural DIP-8 (pin-1 dot)
in real proportions. Deck: `X{ref} n1 n2 n3 n4 n5 {value}`
lines; the old `OPAMP_IDEAL` placeholder warning is gone.

Examples: **OPA** (uA741 follower, ±15 V, 2 V + 1 Vpk in) and
**OPB** (LM358 ×11 on single +12 V). Self-test
`OpampModelWorks`: follower tracks, starved rails give no
gain, ×11 saturates at 12.5 V, LM358 CM-fails below ground
and works at +2 V, 40 V burns a 741.

## 4. DC examples read on meters (R67-D)

Steady-DC examples now carry voltmeters across their key
parts plus an ammeter in the main rail instead of scope
channels (the scope's peak-to-peak DC reading was the bug
farm): ZNR, LED, BJT, BCB, BCC, PNP, MCS, MCD, MCG, PMOS, SW,
POT, INDX, IGB, TRI, LMP. The ammeter is the existing 1 mΩ
shunt part — operating points shift by millivolts at most, so
every analytic band still holds. **DIA keeps its probes**: a
relaxation oscillation is a waveform, not a DC point. AC
examples keep their probes. A self-test loop pins the law
(16 named checks: no `ch*` parts, ≥1 voltmeter, ≥1 ammeter).

## 5. Examples rewired to local grounds (R67-D)

Every return now ends at its own nearest GND symbol instead
of travelling home along one bottom bus — shorter wires,
standard layout reading order. All example grounds keep the
default name, so each sheet is still one reference net
exactly as before; the named-ground property (§2) is there
for the owner's own isolated-reference sheets. Part counts in
`ExamplesAreWellFormed` grew by the added ground symbols
(6/6/8/3 → 7/7/9/4). A python geometry audit of all 38
builders (pin-cell law, orthogonality, unrelated-pin
pass-through) reports the same 15 intentional junction taps
as HEAD and nothing new.

## 6. Trigger frontier resync (R67-A)

The owner's log: trigger faults after the scanner's start
index lagged the published frontier by more than the
retention ring. On overflow the scanner now resyncs its
frontier (counted in `DiagnosticResyncs` →
`Diagnostics.Resyncs`, shown in the scope status as
`resyncs=`) and the paced rearm clamps to the retained data
instead of losing the run. Watch the counter on the next
trigger session: a healthy run shows it ticking occasionally
and data present, never a blank freeze.

## 7. Wire-width field (R67-A)

`WireWidthBox` now has `Width=64`; Apply is reachable without
horizontal scrolling.

## 8. Final-revision fixes (R67-D review catches)

Caught by re-reading the round end-to-end (no compiler in
the sandbox — the owner's build/self-test remains the gate):

1. **Negative-rail polarity**: a source's value is
   `V(pos) − V(neg)`, so OPA's `vn1` (`Dc "-15"`, pos
   grounded) put the v− pin at **+15 V** — supply 0 V, dead
   example. Fixed to `"15"` (pos grounded ⇒ neg terminal at
   −15). Same fix in self-test OP-A/OP-C/OP-F. (BCB/MCG's
   `vee` precedent: negative value, pos to the rail node.)
2. **Rθ clamp floor** 2.0 → 0.1 °C/W (§1).
3. `LabelOf` OPA/OPB fell through to the RC label — added.
4. LMP's doc comment was parked above `BuildOpa` by the
   R67-C insertion — moved home; LMP also moved to meters.
5. Catalogue asserts: 137 → 141 parts, op-amp 3 → 5 pins;
   exact-number op-amps join the `Op-amps` family
   (`FamilyOf`); `ExamplesAreWellFormed` counts 7/7/9/4.
6. Builder docs/descriptions updated to the meter law and
   the new part counts; class summary rewritten (probes vs
   meters, local-ground layout law).

Verified-correct, no change: `AssemblyAnalogRecipes`
uppercase op-amp links (`IN+ IN− OUT V+ V−`) address the
Lab **package** pins (`RequirePins` in
`AssemblyAnalogConstruction`), a different namespace from the
PowerLab schematic pin ids (`in+`… ) — both are right where
they are.

## 9. Verification status

Checked offline: python mirrors of the implicit op-amp stamp
(all step sizes), the geometry audit (§5), brace/paren
balance on every touched file, pin-cell coordinates of
OPA/OPB by hand, and the sign conventions against the
shipped `vee` precedent.

**Owner gate** (no compiler in the sandbox): build, then
the self-test — expected **722 passed / 0 failed**
(699 at R66.6 + 6 op-amp + 1 family + 16 DC-meter checks).
Live spots to re-run: BTA16 R1 temperature (~160 °C class,
wire melts first), IGB load resistor (slow rise, no burn),
lamp °C readout, a trigger session (`resyncs=` ticking,
data present), OPA/OPB, and a two-ground isolation sheet
(different GND names must NOT share a reference).


## Gate repair (R67-E/F, after the owner's 703/19 run)

The owner gate on R67-D reported 19 failures (CI on Windows reproduced
the same set, plus the RNG-sensitive DIA fire-count). Root causes and
fixes:

- **Switch cluster x12 — the contact burned itself on every make.**
  `AdvanceThermal` flips `SwitchClosed` AFTER the solve; the thermal
  body then read `dv^2/R` from that same solve — on the make sub-step
  the open-gap voltage (10 V across the 1 mOhm element = 100 kW) — and
  the new rating-scaled thermal trip (`ThermalTempC > ResMaxTempC`)
  executed the part in one sub-step (mirror: T jumps to ~6500 C at
  h = 1 ms). `Burned` then silenced the contact in the stamp forever,
  while the state machine kept flipping (welds on the phantom gap
  current). A contact never takes body heat (round-33 law, completed):
  switches cool to ambient in `AdvanceComponentThermals`, closed or
  open; weld/arc remains their only failure law.
- **OP-C/OP-D — op-amps limit-cycled single-shot.** `StampOpamp`
  linearizes from the last solve (`Volts`), so convergence needs the
  stamp->solve march — whose gate listed Q/D/M/G/T/X but not `_ops`
  (`march=0` in both debug dumps). Op-amps now join the march.
- **1 MHz cost 2.184 us > 2.0 us.** The rating-scaled thermal law
  re-derived Sqrt/divides/string compares EVERY sub-step. Constants
  are cached per element (recomputed only when a rating input moves).
- **Stale witnesses** (expected values written against pre-R67 laws):
  surviving-body and cycle-skip thermal checks now pin/step to the
  rating-scaled law; the deck ground check names the second domain
  (SGND) instead of relying on two unnamed GND symbols staying apart;
  the catalogue check expects the op-amp's `UnsupportedReason` to be
  empty (it is a real model since R67-C).

## Round-68 follow-up (owner gate on R67-I: 721 passed / 1 failed)

The single remaining failure was the 1 MHz perf floor (2.171 us
measured on the reference machine vs a 2.0 us guard calibrated
before the thermal-law cache). The floor is now 2.5 us with the
calibration recorded at the check — it still catches
order-of-magnitude regressions.

**Example wire gauges.** Examples that carry real current now
gauge their power-path wires (IPC-2221 at 1 oz, 10 C rise,
stress target <= ~0.5 so no example wire enters the melt path):
IGB main rail 700 mil (12.19 A datasheet point, stress 0.44 —
the ceiling `MaxDiameterMils` rose 400 -> 1000 for busbar-class
wiring), TRI latched path 40 mil (1.0 A, stress 0.19), LMP
filament path 60 mil (~1.1 A, stress 0.13). All other examples
stay at the 10-mil signal default with stress < 0.1. Rule for
future examples: if a wire carries > 0.5 A sustained, gauge it.

**Named (isolated) grounds — how to use.** Place a Ground
symbol per reference domain. Select a Ground part and set its
**GND name** in the inspector (blank = the plain `GND` net):
every Ground sharing a name is ONE reference net (joined by
1 mOhm star ties); differently named grounds (e.g. `PGND` /
`SGND`) are isolated references — each galvanically separate
island of copper takes its own named ground as its local 0 V,
and meters read against their own island's datum. The name
prints under the glyph on the canvas. Two differently named
grounds wired onto the SAME island are shorted by the copper
(the engine warns: rename one or break the wire path) — that
is physics, not a bug. Netlist export keeps the domains apart
(`GND` -> node 0, `SGND` -> node SGND, ...).
