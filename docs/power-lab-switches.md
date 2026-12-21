# Power Lab — Switches & Contact Model (round-30)

The switch is a **contact**, not a resistor body. This document is the
contract for the contact model that landed in round-30: what the solve
does, what the canvas does, and what the ChilaBoard families (round-2b)
will hang off it.

## The component contract (`SchematicComponent`)

| Field | Meaning | Default |
|---|---|---|
| `SwitchDesired` | the user's request — canvas press/release/toggle writes it | `true` (closed) |
| `SwitchClosed` | the engine's actual contact state — what stamps and draws | `true` |
| `SwitchMomentary` | `true` = pushbutton (follows the button), `false` = latching/maintained | `false` |
| `SwitchContactROhm` | contact resistance stamped while closed (Ω) | `0.001` |
| `SwitchRatedVoltageV` | breaking across more than this arcs | `120` |
| `SwitchRatedCurrentA` | breaking more than this **welds** the contacts shut | `5` |
| `SwitchBounceMs` | bounce window after every make/break (ms) | `3` |
| `SwitchWelded` | fused shut — no request opens it until repair | `false` |
| `SwitchChatterCount` | random chatter flips counted (live readback) | `0` |
| `SwitchInterruptedCurrent` | current interrupted by the last break (A) | `0` |
| `SwitchNextFlipS` / `SwitchBounceEndS` | engine bounce schedule on `TimeSeconds` | `-1` (steady) |
| `SwitchArcFactor` | arc residue of a loaded break — `1` = clean, over `1` = the open gap still conducts (decays, τ = 50 ms) | `1` |

Defaults live on the properties, so every creation path (library place,
document load, fixtures) starts closed — exactly the behavior the old
"permanent closed resistor" had, now with a model behind it.

## The solve (`PowerLabSimulationEngine`)

**Stamp gate (the R branch)** — for `PartId == "switch"` only:

- closed or welded → `G = 1 / SwitchContactROhm`, with **±10 % gaussian
  conductance jitter per sub-step while the bounce window is open** —
  the sparking property, completely at random, clamped positive;
- open → **no stamp at all** (a real gap), except the arc residue:
  `G = (SwitchArcFactor − 1) × 0.05` S (20 Ω at factor 2);
- parasitics, TCR and Johnson noise belong to film resistors and are
  skipped for contacts.

**State machine (`AdvanceThermal`, every step)** — the desired state is
the user's, the closed state is the engine's, and they meet when the
bounce window settles:

1. every step decays `SwitchArcFactor` toward 1 with τ = 50 ms;
2. a welded switch is forced closed and ignores requests;
3. inside a bounce window the contact flips **completely at random**
   (hop = 5 %..50 % of the window, gaussian-scaled) and settles on
   `SwitchDesired` at the window's end;
4. on an edge the engine reads the contact's own current and gap
   voltage from the last solve:
   - **weld**: `|I| > SwitchRatedCurrentA` → `SwitchWelded = true`,
     contacts fuse shut (the classic welded-contactor failure);
   - **arc**: `|I| > 0.1 × rating` or `|V| > SwitchRatedVoltageV` →
     `SwitchArcFactor = 1 + stress` (the conducting gap residue);
5. contacts never body-burn — the resistor burn law is bypassed for
   `PartId == "switch"`; the weld/arc law owns their failure.

Repair (the window's Repair contract, same as `Burned`): clear
`SwitchWelded`, reset `SwitchArcFactor` to 1 — a fresh pair of contacts.

## The canvas (events, no drag changes)

- `ComponentPressed` / `ComponentReleased` fire **only when the hit
  part is a switch** (from the same `FindComponentAt` hit that starts
  selection, and from mouse-up). Selection, group drag, wires,
  designators, meters and sliders are untouched — a held switch can
  still be dragged while pressed.
- The window (`PowerLabWindow`): a momentary closes on press and opens
  on release; a latching switch toggles on every press.
- The symbol wears its contact: a live blade between the pins —
  green bridge = closed, lifted gray = open, red = welded — so press,
  chatter and weld are visible on the sheet while the solve runs.

## Netlist

The deck keeps `R{ref}` (S1 → RS1, the `{ref}` rule) with
`Value = SwitchContactROhm` — the deck is a faithful snapshot; the live
engine is the authority for state. The library `ModelNote` now says the
switch starts closed as a real contact (the old "closed resistor until
the contact model lands" note is gone).

## Round-2b: ChilaBoard families & ratings (landed)

The ChilaBoard library (`chilaboard/Altium-Library`, cached at
`external/chila_db.csv`) supplies the families — same contact model,
family-shaped. All gates go through `SchematicComponent.IsSwitch`
(`PartId == "switch"` or `sw-*`), and `SchematicSheet.ApplySwitchDefaults`
applies the ratings at placement:

| Part id | Family | Momentary | Rated V / I | Contact R | Bounce | Source row |
|---|---|---|---|---|---|---|
| `switch` | SPST (base) | no | 120 V / 5 A | 1 mΩ | 3 ms | — (property defaults) |
| `sw-tact` | Tact pushbutton (ALPS SKHH-class) | **yes** | 12 V / 50 mA | 50 mΩ | 5 ms | `switch_tact_PUSHB` rows (PARAM → class typical) |
| `sw-toggle` | Toggle (NKK M2012) | no | 125 V / 3 A | 10 mΩ | 5 ms | `SWTOG_SPDT_R_M2012`: "3A, 125VAC/30VDC" |
| `sw-slide` | Slide (Diptronics MSS3) — **signal level** | no | 24 V / 25 mA | 50 mΩ | 2 ms | `SWSLIDT_SPDT_MSS3`: "24VDC/25mA" |
| `sw-dip` | DIP (C&K DIPSW-class) | no | 50 V / 100 mA | 50 mΩ | 2 ms | `switch_dip` rows (MANF_P# → class typical) |
| `sw-rocker` | Rocker (panel class) | no | 125 V / 6 A | 10 mΩ | 5 ms | `switch_rocker` rows ("-") → class typical |

The families prove the two electrical extremes the owner asked for:
the slide is a 25 mA signal-level contact, the rocker/toggle carry
panel power — one model, only the ratings differ. Momentary (`sw-tact`)
follows the button; everything else latches. The 2D symbols are drawn
in Altium convention (button bar, toggle handle, enclosed slide body,
DIP package, tilted rocker plate) on the same two pins at (±3, 0), so
wiring fixtures and the `{ref}` netlist rule (S1 → RS1) are unchanged.

## Round-2b: 3D bodies (landed)

The family bodies bake from the ChilaBoard PcbLibs through the
round-23 pipeline (OLE → zlib → STEP → cascadio glTF → `PLM1` bin),
one representative model per family — verified against the TOC names:

| Key | PcbLib stream model | Extent (mm) | tris |
|---|---|---|---|
| `SW-TACT` | `SKHHBV.STEP` (ALPS SKHH class) | 7.3 × 3.5 × 5.0 | 1780 |
| `SW-TOGGLE` | `SW3dPS-Switch toggle NKK M2012SA2W30.STEP` | 12.2 × 32.8 × 13.0 | 4280 |
| `SW-SLIDE` | `User Library-MSS3_slide_switch_v2.step` | 7.7 × 5.0 × 1.9 | 820 |
| `SW-DIP` | `User Library-DIP_1.step` | 10.0 × 10.5 × 4.0 | 246 |
| `SW-ROCKER` | `SW3dPS-300-sp1-j1-blk.STEP` (E-Switch 300) | 25.5 × 12.8 × 16.5 | 1276 |

`ApplySwitchDefaults` sets `Model3D` per family (the base SPST shares
`SW-TOGGLE`), the cube preview resolves `comp.IsSwitch` → `Model3D`,
and the bin carries 65 models (60 round-23 + 5 switch). The bake
script stays untracked (`external/bake_switch3d.py`) per the standing
extraction-script rule; `external/switch_mesh_report.json` holds the
per-key report.

## Round-30e: multi-throw positions (landed)

A switch is no longer limited to SPST. `SwitchPositions` gives the
handle `n` positions: pins are ordered **[0] = C (common), [1] = A,
[2] = B** — position 0 conducts C–A (`SwitchClosed`), the last
position C–B (`SwitchClosedB`), and a 3-position middle is a real
OFF (both slots open). `SwitchPosition`/`SwitchPositionDesired`
carry the handle; every press on the canvas advances it
(A → OFF → B → A …), a momentary releases back to the center, and
with the solve stopped the slots apply instantly.

* **Each throw is its own contact.** `Create` stamps one `ElR` per
  throw (`SwitchSlot` 0/1); the stamp gate, the bounce chatter, the
  arc residue, the burn check and the weld each read/write their
  own slot — a welded throw ignores the handle while the healthy
  one keeps transferring (per-slot `SwitchWeldedSlot`).
* **Break-before-make.** During a transfer's bounce window both
  slots flip randomly (never both conduct), then settle on the
  request — the hop law is unchanged (`0.05 + |N|·window` ms).
* **The common lead reads the conducting throw's current**
  (`ComponentCurrentA` returns 0 when open — an open gap carries
  nothing whatever its voltage), and the netlist emits a second
  line for the B throw (`R{ref}B C B {value}` → `RS1B`).
* **Canvas:** three spokes — conducting green (red when that throw
  is welded), idle faint gray; the panel gets a position selector
  and the state line shows `pos A · C–A closed · C–B open`.

| Family | Throw model | Character | Ratings |
|---|---|---|---|
| `sw-spdt` | 2-position (on-on) | latching, ships on A | 125 V / 3 A (M2012 SPDT) |
| `sw-onoffon` | 3-position | latching, ships OFF | 125 V / 3 A |
| `sw-mom3` | 3-position | momentary, springs to center | 125 V / 3 A |
| `sw-micro` | 2-position SPDT | latching snap-action | 125 V / 3 A, 50 mΩ, 2 ms |
| `sw-pushlock` | SPST push-push | latching (press twice) | 12 V / 50 mA |

`sw-micro` bakes the `SWITCH_PUSH_MICRO` body (`microswitch.stp`,
20 × 28 × 7.7 mm) — the bin carries 66 models; the bake script is
idempotent (existing keys are skipped). `SwitchPositionsWork`
covers the center-off, both transfers, the per-slot weld and the
SPDT defaults.
