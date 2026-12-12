# Expanded work: clean routing, placement and passive finish

## Implemented source changes — 2026-12-06

### Clean automatic cable paths

BenchCableRouter now first tests exact segment visibility. A clear XY path is a
straight line between the **exact** endpoints, not a grid-snapped artificial
zigzag. Reserved cable crossings retain the existing vertical separation/ramp
logic rather than forcing gratuitous planar meanders. When blocked, bounded A*
still finds the detour. Whole-path visibility shortening replaces the previous
four-grid-cell shortcut limit. Visibility uses exact segment/expanded-box clipping,
not 3 mm point samples that could miss thin blockers. Each emitted fillet segment
is checked before acceptance. Obstacles are validated and snapshotted, so later
mutation of scene input does not change an existing router's decisions.

This is still a deterministic presentation heuristic with axis-aligned body
obstacles and grid-based crossing reservations, not a cable-mechanics solver or
global multi-route optimum. Existing endpoint-containing-body exemptions and
explicit elevated fallback remain; no universal 3D collision guarantee is made.
Custom saved wire bends/routes were not removed or rewritten. New PCB-style route
modes/plan-view bend workflow are not implemented by this change.

### Placement now uses domain insertion plans

Removed the View's free-placement search. `BreadboardInsertion.FindFreePlacement`
searches full two-hole insertion plans in the selected board frame, trying both
quarter-turn orientations and rejecting occupied contacts, body overlap and
same-copper shunts. A geometrically invalid candidate is skipped, rather than
returned only to fail the actual insertion immediately. Search itself changes no
graph, saved placement or contact state. New component registration is rolled
back if no insertion plan exists.

`BreadboardInsertion.PlacementOccupied` is now the shared domain XY clearance
rule used by the View's drag/rotation preflight. It accounts for actual rotation
and SAT package overlap; **vertical BodyHeightM never becomes planar width**.
The former View rule did exactly that (and used inconsistent frames for old/new
parts on rotated boards), over-reserving space for tall capacitors/LEDs. Existing
seat-map atomic insertion and attachment-preserving board movement remain.

These are identified source defects. They do not prove that the owner's two
unidentified failed parts were these exact cases: their identity and actual WPF
interaction remain unverified until the final consolidated owner test.

### Passive 3D finish and truthful markings

- Resistor mesh is a dimensioned shouldered profile instead of a uniform cylinder.
- Resistor bands encode actual stored nominal resistance/tolerance through Core
  ResistorColourCode; zero-ohm link gets black. Arbitrary exact user values or
  unsupported tolerances stay unmarked rather than receive false fixed bands.
- Inductor finish is a continuous eight-turn helix rather than five disconnected
  rings. Outer winding envelope fits the existing package width.
- LED lens is a full footprint-height dome/flange, no longer a 5 mm sphere standing
  in for an 8 mm body while lead exits assume the full body height.
- Electrolytic finish has metal top, vent, lower bung and a polarity stripe that
  follows component rotation, instead of a world-X-fixed block.
- Lead tube diameter uses the actual footprint diameter, not a universal .4 mm.

These are procedural generic package meshes, not photoreal manufacturer replicas.
No new manufacturer dimensions or redesigned ceramic-disc geometry are claimed.
The mesh generation is presentation only; lead XY/contact identity still comes
from the same authoritative footprint and board transforms.

## Regression source additions (not executed)

Expanded BenchCableRoutingTests: exact straight XY/shortest length on clear desk,
thin blocker visibility, immutable obstacle input and invalid bounds. New registered
WorkbenchGeometryRegressionTests: all library packages obtain a complete plan on
an offset/rotated/elevated board; planning does not mutate state; two-lead commit
agrees with seat validation; second placement skips occupied first candidates;
height-vs-width regression; exact and intentionally unrepresentable markings.

Agent ran targeted C# parsing, member-model/definite-assignment, changed-file
implicit-var multi-declaration scan and diff checks. No build, CI,
`static_checks.py`, executable tests, visual inspection or performance benchmark
was run. Geometry tests are source additions, not a claimed passed suite.

## Remaining full work order

Nonlinear charge/bias and magnetic constitutive laws, aging, capacitor/inductor
thermal behavior, measured technology curves/ranges, equipment output/input
reactance/noise/dynamics and breadboard reactive parasitics are still unfinished.
So are new PCB/angular/plan routing UX, comprehensive package catalogue, full
runtime persistence and actual Windows layout/interaction verification. Do not
request an owner test for this increment; owner requested one final consolidated
run after the complete work order.


## Larger integration follow-up

Physical hole jumpers optionally have an explicit cut-metal conductor model. Its length/diameter are NOT derived from automatic geometry or insulation size, so routing/camera changes cannot silently alter electrical parameters. See `LARGE_INTEGRATION_BATCH.md`.
