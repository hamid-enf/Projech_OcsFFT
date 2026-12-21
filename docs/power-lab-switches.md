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

## Round-2b (next): ChilaBoard families & ratings

The ChilaBoard library (`chilaboard/Altium-Library`, cached at
`external/chila_db.csv`) supplies the families and their datasheet
ratings: tactile pushbuttons, toggles (`SWTOG_SPDT_S_7101SY` 20 VAC/5 A,
`SWTOG_SPDT_R_M2012` 3 A 125 VAC), slides (`SWSLIDT_SPDT_MSS3`
24 VDC/25 mA), DIP, rocker, microswitches (`SW_MICROSWITCH` SPDT) —
each family gets its `SwitchRatedVoltageV` / `SwitchRatedCurrentA` /
`SwitchContactROhm` / `SwitchBounceMs` defaults, its 2D symbol from the
SchLib, and its 3D body baked from the PcbLib (STEP → `PLM1` bin).
Signal-level (25 mA) and power (5 A) switches both work off the same
model — only the ratings differ.
