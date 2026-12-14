# Retained physical constructions on the main CircuitGraph

This round connects the earlier expanded-family constitutive laws and independent packages to the **main project**, rather than adding another standalone fixture. It is a source implementation checkpoint, not an execution/manufacturer/readiness certificate. No build, CI, executable tests or `tools/static_checks.py` was run.

## Main-workspace workflow

The main Component Library dock now offers:

1. **Place physical part on MAIN graph**: searchable catalog covering the previously implemented analog variants, all instrumented and coupled families, and explicit lumped R/C/L/finite-resistance sources. It also imports/exports one data-defined complete construction without a Core edit.
2. **Edit selected MAIN physical part**: actual electrical/package/boundary record and placement; replacing a model requires compatible external pin identities.
3. **Analyze MAIN physical graph**: compiles the authoritative main graph into the common nodal/state solver, with original-main-net and original-main-pin result identities, staged explicit wiring, initial conditions, undo/redo, differential/current/power/internal probes, evidence and work exports.
4. **Import complete physical network into MAIN project**: explicit whole-workspace replacement from the existing assembly JSON, with confirmation. This is not a destructive implicit merge. Save the resulting workspace as an ordinary `.ocslab` project.

The original standalone model/assembly authoring windows remain available. Their documents can now be explicitly imported into the main graph with every package, law, source timeline, environment, pose and actual terminal-node connection retained.

## Ownership and persistence

- `CircuitGraph` remains the single connectivity authority.
- `PlacementMap` remains the pose authority.
- `ProjectPhysicalPartMap` owns independent retained construction values; it does **not** put a dummy primary or source into `ValueMap`.
- Construction prototypes use explicit `unbound` markers and neutral poses. Those are non-executable definition records, not a second network or hidden ground. The strict physical-record reader refuses non-neutral prototype topology/pose. The compiler always binds actual main graph pins to actual main nets.
- Main project schema is now **45**, accepting the previous **44** migration path without creating new components, wiring or manufacturer specifications. `physicalNetwork` has its own versioned strict codec, duplicate/unknown/incomplete field checks, source inventories and size limits.
- Saved physical records must match actual main component definitions and pins. Missing records, orphan records and dual physical/legacy value ownership are refused.
- Snapshot/save/load/adoption/deletion paths preserve or remove physical records consistently. Physical projects do not automatically acquire the legacy virtual probe component during adoption.

Stable solver-local aliases (`part…`, `n…`) are compilation outputs only. `ProjectPhysicalCompilation` retains the complete reverse map to original main IDs. Voltage/current CSV and main probes return those main identities, not fixture names. Reference markers may explicitly name the sole datum; magnetic coupling and visual board placement are not hidden grounding.

## Graphics and routing

The main scene now calls the same independent analog/instrumented/isolated physical visual builders used by the earlier retained models. Each actual mesh is registered against its main component identity. Each physical exposed endpoint has its own actual main `PinId` picking target; wire endpoint calculations use the same package coordinates and pose, not generic inline fallback pins.

Accepted endpoint publication can show retained lamp temperature, relay/connector/contact state and other supported family visuals in the main scene. Publication is initially checked against the full immutable project fingerprint. Runtime/model rebuilds invalidate it; scene rebuilds also detect changed main graph/value/physical pose signatures before reusing accepted state. Changing a route is still presentation, never connectivity.

Physical construction bodies/actuator envelopes now participate in the existing cable router's obstacle and clearance snapshots. A separate transformed AABB review reports conservative potential body/actuator conflicts without changing equations. This is **not** CAD collision, creepage, conductor safety, mechanical insertion or manufacturer geometry certification. Newly retained parts are free-wired; actual breadboard contact seating remains unsupported by this shared adapter and is refused, not drawn as an invented ideal seat.

Physical scene adoption preflights the complete typed body inventory, copies the candidate document and attempts restoration of the previous document if scene publication fails. A failed restoration is explicitly reported as potentially partial, never described as a successful atomic rollback.

## Actual solver support and refusal boundaries

Every earlier retained analog, instrumented and coupled construction can be represented as a real main-graph component and passed through the same common nodal/state stamps. Original package sharing does not share electrical coefficients or replace IGBT, digital-pot or instrumentation laws.

Some existing **legacy** main components have lossless adapters:

- retained manual potentiometer track/contact and physical actuator;
- retained two/three-winding transformer construction and actual dot/end/reversed connections;
- explicitly exact bare R/C primitives without discarded series/material state;
- explicitly exact bare inductors with actually supplied positive DCR;
- exact finite-output-resistance bare DC voltage sources, without source-definition network extensions.

The shared adapter deliberately refuses:

- nonideal legacy R/C/L material, parasitic or thermal constructions that have no complete shared-state adapter;
- legacy diode/junction/coupled-inductor state laws lacking a lossless adapter;
- uncertain primary intervals that would otherwise be silently replaced by a typical value;
- ideal sources or ideal inductors that would otherwise acquire fabricated numerical resistance;
- attached breadboard seats, board jumpers/copper and bench supply/generator/scope tips whose complete contact/loading network is not yet adapted;
- missing pins, multiple/absent datums, unsupported family limits or unsupported graph/state budgets.

A single failure refuses the entire compiled network. No partial circuit, skipped expanded device, fake two-terminal equivalent or invisible gmin is published. The legacy builder also refuses the reserved physical-definition prefix, preventing the old main analysis path from accidentally running a reduced circuit.

## Measurements and review packages

`ProjectPhysicalProbe` reads actual main differential nodes, into-pin currents, component terminal power, registered internal states and accepted observations. Current/power/observation traces use accepted-interval holds; voltage/state traces explicitly use joined endpoint representation. Statistics are duration-weighted and integrate the declared representation, not an unlabelled sample average. Initial currents use a clearly labelled representation sentinel, not a solved initial operating point. Component absorbed terminal power is not automatically classified as heat.

The main workbench stages complete graph/settings changes in a bounded immutable undo/redo session. Rewiring removes associated obsolete presentation routes explicitly; undo restores the complete previous document. Any staged electrical/model/settings edit invalidates the matching run, selected trace and publication. Settings and wiring are adopted on close; the main graph remains the final authority.

A reproducible review ZIP contains the authoritative `.ocslab`, named compilation report, and—only for a complete compilation—the derived assembly and construction evidence. Bounded archive import checks the exact fixed entry inventory, lengths and SHA-256 digests, reopens the main project and recompiles to compare the derived assembly. There is no path extraction. Digests provide content integrity, **not manufacturer authenticity, a signature or permission to trust imported assumptions**. Export of refused projects preserves the named refusal instead of a claimed complete solver network.

## Verification in this round

- Authored and registered `ProjectPhysicalTests`: full catalog inventory, ordinary main-project roundtrips, topology authority, actual main-ID mapping, no legacy placeholders, atomic undo/redo, all-or-nothing refusals, measurement representation identities, fingerprint invalidation and archive reopen/recompilation checks. **Not executed.**
- Source-only syntax, XML and member scans are used and explicitly do not prove compilation, WPF rendering, numerical convergence, archive runtime behavior or owner acceptance.
- No new ordering-code/datasheet claims were added. Models retain their earlier educational evidence and operating limitations.

## Remaining acceptance work

This is not an all-scope completion claim. Compilation and combined owner-run numerical/UI verification remain outstanding. Manufacturer datasheet/CAD verification—including original capacitor/inductor/diode part-number acceptance—has not been completed. Full mixed legacy nonideal material/junction integration, physical breadboard contacts/copper, attached bench equipment/loading, and routing/mechanical safety acceptance still require lossless adapters and verification. The newly shared main-graph path refuses these gaps honestly rather than redefining them as implemented.

## Subsequent operating/runtime round

See [MAIN_PHYSICAL_OPERATION_HANDOFF.md](MAIN_PHYSICAL_OPERATION_HANDOFF.md). Main Start/Pause/Reset now dispatches retained physical networks to the common **incremental** accepted-step engine; explicit analysis is no longer their only executable UI path. Finite retained physical settings remain distinct from the legacy transport's continuous/DC/ambient controls. Unsupported bench/contact/material models still refuse the complete network. Operating controls, exact harness/group edits and represented measurement tools are now connected to the actual main document. Execution/manufacturer acceptance remains unverified.
