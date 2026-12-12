# Breadboard reactive network

Continuation dated 2026-12-06. Project schema 20; schema 19 and earlier remain loadable.

## Implemented

The per-board electrical profile optionally stores `copperInductancePerPitch` (H/pitch)
and `adjacentContactCapacitance` (F), including ParameterSpec provenance and validity.
Missing or zero coefficients disable that contribution. No new generic measured value
is invented. The board editor explicitly marks entered values UserDefined.

Every active copper pitch segment gets a real inductor in series with its resistance,
using a private synthetic intermediate node. Existing AC/transient element handling
therefore sees the reactance; this is not display-only geometry. Synthetic nodes are
removed on subsequent rebuilds when no longer used. Synthetic component identities
are collision checked.

Coupling capacitors connect pairs of occupied contact nodes at nonzero distance no
larger than 1.005 physical hole pitches, on different effective strips of the same
board. Geometry comes from that board's definition, not strip-name heuristics. All
accepted component, jumper and instrument-tip contacts participate. Same-strip pairs
are excluded, as are pairs on separate boards. There is no ground reference added.
A split rail is electrically separate; an adjacent occupied pair across its split can
therefore have displacement-current coupling, never a resistive short.

## Deliberate limits

This is a sparse occupied-contact approximation, NOT distributed full-strip capacitance.
Unused copper segments do not contribute coupling to occupied neighbours. Coupling
capacitances in parallel add naturally if multiple occupied pairs span the same strips.
There is no mutual inductance, dielectric loss, field extraction, skin effect, or
transmission-line model. Positive L/C can make networks stiffer; no automatic stable
step-size guarantee is claimed. Defaults stay resistive until coefficients are entered.

`BreadboardReactiveTests` is registered for element counts, synthetic-node lifecycle,
disabled legacy behaviour and coefficient persistence. It has NOT been executed.
Source member/definite-assignment scans, C# syntax parsing, XAML XML parsing and
`git diff --check` are source checks only, not compilation or solver/runtime proof.
Builds, CI and static_checks.py were not run, per owner instruction. Full requested
laboratory/material/equipment/graphics scope remains unfinished.
