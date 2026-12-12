# Circuit Laboratory — Workbench UX, Wiring and Multi-Board Architecture

**Status:** Active design contract, 2026-12-12  
**Scope:** Workbench presentation, workspace composition, physical board identity, component placement, editable wiring, instruments and quality gates.  
**Existing contracts retained:** `docs/lab/LAB_ARCHITECTURE.md`, `docs/lab/RENDERING_DECISION.md`, and the one-authoritative-`CircuitGraph` rule.

This document is an implementation addendum, not a claim that the features below already exist. It converts the owner's latest UX and visual-quality review into an ordered engineering target.

---

## 1. Product outcome

The current Circuit Laboratory is a functional foundation, not a finished EDA workbench. Its next quality target is a substantial move from a prototype-like scene to a coherent engineering workspace that can be used to construct, inspect, simulate and measure non-trivial circuits.

The target is not "more polygons". It is a combined improvement in:

1. Visual quality and visual hierarchy.
2. Placement precision and physical plausibility.
3. Wiring control and readability.
4. Workspace composition, including multiple independent boards.
5. Instrument interaction and electrical meaning.
6. Persistence, undoability and validation.

The owner rates the current experience approximately 2/10. The next acceptance target is 6–7/10, with 8/10 as the direction after visual review. That score is not considered achieved by a code-only checklist; it requires a human visual review of the running application.

## 2. Binding architectural rules

### 2.1 One electrical graph remains authoritative

There is exactly one `CircuitGraph`. Two pins are electrically connected if and only if the graph places them on the same `Net`. Neither the 3D scene, a wire mesh, a route handle, a board transform nor a mouse gesture may create a second topology.

The view may propose an edit. The edit is validated and committed to the one graph. The scene then renders the accepted result.

### 2.2 Visual wire routes are presentation data, not topology

A user-editable wire path is required, but a route is not an electrical connection by itself.

- `CircuitGraph` decides connectivity.
- `WireRoute` decides how an already-connected pair of terminals is represented in the workspace.
- Route endpoints must resolve to real `PinId` values.
- Both endpoints of an ordinary wire route must resolve to the same current `NetId`.
- Editing a bend point, colour, radius or routing mode must not alter the graph.
- Creating a new wire gesture first commits the graph connection; only after that succeeds may a route be committed.
- If a merge, split, pin deletion or component deletion invalidates a route, the route is reconciled explicitly. It must not be silently reassigned to an unrelated net.

A multi-terminal net may be displayed as a deliberate route tree or as multiple pairwise routes. The data model must support both; it must not assume that one net has exactly two terminals.

### 2.3 Physical coordinates never imply electrical connectivity

A lead aligned over a hole is a placement result, not an electrical seat. Electrical seating remains an explicit operation, or an opt-in "auto-seat after valid snap" mode with a clear preview and confirmation policy.

This is essential for preventing accidental shorts. It also permits the same component to be freely arranged on the bench without changing the circuit.

### 2.4 Domain must not depend on WPF

Board identity, board-local coordinates, route points, endpoint ids, routing modes, colours, instrument configuration and saved workspace placement belong in Core domain types. WPF types such as `Point3D`, `Color`, `Model3D` and controls must stay in the App layer. The Core model stores plain numeric coordinates and ARGB values.

### 2.5 A board is an independent physical object

No fixed single-board assumption may remain in the document or scene model. Each board has a stable id, definition, transform, geometry/layout profile and electrical profile.

There is no arbitrary product-level limit such as "one board" or "two boards". The workspace must support the user's 10–20-board layouts. Practical solver limits, geometry budgets and supported board dimensions must be reported honestly and measured; they must not be confused with a hard-coded UI count.

---

## 3. Multi-board physical model

### 3.1 Stable board identity is mandatory

Current contact identifiers such as `bb.tl.00` describe a strip within a board but do not identify which board owns it. Duplicating the 3D board mesh without fixing this would let identical local contacts on two boards collide in the physical-network model.

The domain model must therefore introduce a stable `BoardId` (or equivalent strongly typed id), and every physical contact identity must include it:

```text
BreadboardContactLocation
    BoardId
    StripId
    Position
    ContactKind
```

Equality, hashing, sorting, serialization, occupancy checks and copper-node generation must include `BoardId`.

The synthetic MNA copper node id must be derived from the full stable board id plus the local strip id and position. Two boards containing `bb.tl.00[0]` must produce different copper nodes.

### 3.2 Board definitions and instances

Separate the catalogue definition from the placed board instance:

- `BreadboardDefinition`: hole grid, pitch, terminal fields, rails, trench, board dimensions and visual package.
- `BreadboardInstance`: stable `BoardId`, definition id, world placement/orientation, per-instance electrical profile and optional display name.
- `BreadboardSeat`: component `PinId` + board-aware contact location.

A board instance's local coordinate frame is authoritative for hole geometry. Placement and snapping use:

```text
worldPoint = BoardTransform(localPoint)
localPoint = Inverse(BoardTransform)(worldPoint)
```

All hole lookup and snapping happens in board-local coordinates. Only rendering and pointer projection use workspace/world coordinates.

### 3.3 Multiple board electrical networks

Each board compiles its own contact and copper resistance elements. The builder receives all board instances and their seat assignments, or a deterministic per-board input collection. A wire joining pins on separate boards connects their logical circuit nets through the one `CircuitGraph`; it does not merge the boards' local copper identities.

Each board owns its own electrical profile. Two physical boards may have different estimated or measured contact resistance, copper resistance, rail segmentation and calibration provenance.

### 3.4 Power rail topology

The current single split-column integer is only a first profile. The target board definition must represent rail sections explicitly, including:

- continuous rails;
- one central split;
- multiple independently segmented rails;
- top/bottom and positive/negative rails with independent section identity.

A split changes the board's copper topology and must change the compiled electrical network. It is not a painted line.

### 3.5 Schema migration

Current project schema is v4. The board-aware model will require a new schema version.

The v4 → v5 migration must:
1. Create exactly one legacy board instance with a stable id such as `board.main`.
2. Assign every saved v4 seat to that board while preserving its strip, position and contact kind.
3. Preserve placements, component values, graph topology, state and profile provenance.
4. Never infer additional boards or move components to "make the layout prettier".
5. Never merge existing graph nets because two coordinates happen to overlap.
6. Round-trip deterministically.

Documents from a newer schema remain rejected by older code rather than partially loaded.

---

## 4. Editable wiring model

### 4.1 Domain representation

Introduce stable, serializable presentation types in Core:

```text
WireRouteId
WireRoute
    RouteId
    StartPinId
    EndPinId
    RoutingMode       // AutoOrthogonal, ManualOrthogonal, Freeform, Curved
    BendPoints[]      // workspace-space or board-relative numeric points
    Gauge / Radius
    InsulationColour  // ARGB, not a WPF Color
    DisplayStyle      // optional jacket / exposed jumper style

NetPresentation
    NetId
    DefaultColour     // ARGB
    Label
    Visibility
```

The exact final type names may change during implementation, but stable ids, endpoint identity and deterministic persistence are required.

Do not store only a mesh or a list of screen pixels. Viewport size, camera angle and DPI must never change a saved route.

### 4.2 Routing modes

**AutoOrthogonal**  
The router proposes a clean route around board and component obstacles using a controlled set of horizontal/vertical segments. It can add clearance and a small number of bends. The route is generated once and then persisted so it does not jump on each rebuild.

**ManualOrthogonal**  
The user chooses bend points. Segments remain orthogonal unless the user explicitly changes the routing style.

**Freeform / Curved**  
The user edits control points or bend handles. Curved routes use a stable curve representation (for example cubic Bézier control points) and are tessellated only by the renderer.

Route generation must be deterministic for the same workspace geometry and routing settings. A route that cannot be found must be visibly reported; the tool must not draw through a component and claim success.

### 4.3 Wire editing interaction

Required interaction flow:

1. Activate the Wire tool.
2. Pick a source terminal. A live 3D preview follows the pointer.
3. Click on the work surface to insert a bend point, or use auto-routing.
4. Pick a destination terminal.
5. The graph connection is validated and committed.
6. The final route appears with handles that can be selected and dragged.
7. Escape cancels an uncommitted route; undo reverts a committed connection or route edit.

Additional requirements:
- Add/remove/reorder bend points.
- Drag an existing bend point without altering electrical connectivity.
- Snap bends to a configurable grid, with an explicit freeform modifier.
- Route around component body envelopes and instrument bodies.
- Highlight all pins/wires in the same net on hover or selection.
- Display a clear conflict state when a route crosses a forbidden obstacle.
- Allow a branch point for 3+ terminal nets without creating duplicate electrical edges.

### 4.4 Colour and wire appearance

Colours must be stable and user-editable.

- Ground has a deliberate reserved style.
- Power rails may use semantic defaults, but users may override display colour.
- Other nets use a deterministic palette fallback based on stable ids, not list order.
- Custom ARGB colours persist in the project.
- A visual style change never changes electrical properties.
- Wire gauge/radius and insulation colour are separate properties.
- Colour is not the only signal: selection, hover, route state and net identity must also be communicated through labels or highlighting.

### 4.5 Electrical integrity

Changing a route's path or colour is presentation-only. Connecting two previously separate terminals is a graph operation and is subject to graph validation. The editor must never use geometry intersections to infer an electrical join.

A crossing wire is not a junction unless the user explicitly creates a branch/junction operation. A route crossing over a board trace or another wire must not connect it.

---

## 5. Component placement and snapping

### 5.1 Placement preview

Dragging a component shows a translucent placement preview. The preview reports:
- valid/invalid footprint;
- nearest candidate holes;
- board and target row/strip;
- package collision;
- occupied contact holes;
- same-strip shunt risk;
- whether the component is on a board or free on the bench.

Invalid placement is visible before commit; the part does not silently snap to a distant or unexpected position.

### 5.2 Package-aware snapping

Snapping is defined by the component footprint and board definition, not hard-coded assumptions that every part has two pins.

Required capability:
- one-pin, two-pin and multi-pin footprints;
- through-hole and surface-mount package placement modes;
- pin pitch and pad/hole compatibility;
- 0°, 90°, 180° and 270° orientation where supported;
- future arbitrary rotation for packages that are not tied to 2.54 mm holes;
- independent placement and electrical seating state for each pin.

A footprint is accepted only if all required pins have valid pad/hole positions. The user can disable snapping for free placement.

### 5.3 Keyboard and mouse

The primary workbench controls are:

| Input | Action |
|---|---|
| Left drag on empty workspace | Orbit camera |
| Middle drag | Pan camera |
| Wheel | Zoom |
| Drag component | Move / preview snap |
| `Space` | Rotate selected component +90° |
| `Shift+Space` | Rotate selected component −90° |
| `R` | Compatibility alias for +90° rotation |
| Arrow keys | Fine placement nudge |
| `F` | Fit workspace |
| `Delete` | Delete selected object after confirmation |
| `Esc` | Cancel active operation / clear transient selection |

The previous `Space+left-drag` pan gesture is superseded because Space is now the primary component-rotation shortcut. Middle-drag remains the unambiguous pan gesture.

### 5.4 Short-circuit and collision prevention

The editor must distinguish at least four different cases:

1. **Mechanical collision:** two packages or a package and an instrument overlap.
2. **Hole collision:** two component leads occupy the same physical hole.
3. **Same-strip shunt:** two pins of one component sit in one electrically continuous five-hole strip or rail segment.
4. **Graph-level short:** two nets are intentionally or accidentally joined by a wire or board contact.

These are not interchangeable. The UI should identify the exact case and the affected reference designator, board, strip and pins.

Default behaviour:
- refuse duplicate hole occupancy;
- warn and require explicit confirmation before inserting both terminals of one component into the same conductive section;
- permit deliberate fault injection after confirmation;
- report output-to-output shorts and other electrical rule checks separately from mechanical placement;
- never silently change component values or disconnect a graph edge to "fix" a warning.

---

## 6. Workbench and UI composition

### 6.1 Workspace model

The desk is a pannable and zoomable virtual workspace, not a fixed 0.56 m scene that assumes all objects fit around one board.

It contains independently placeable items:
- breadboard instances;
- solderless/prototyping boards of different definitions;
- power supplies;
- signal/function generators;
- oscilloscope units;
- DMMs;
- probes, ground clips and test leads;
- component tray and loose parts.

The user must be able to place 10–20 breadboards side by side, move, rotate, rename, duplicate and delete board instances, and connect boards with explicit jumpers. The number of placed objects is data-driven, not a hard-coded scene count.

### 6.2 UI layout

Target structure:

```text
┌──────────────────────────────────────────────────────────────────────┐
│ Document / Undo / Redo / Run / Stop / Zoom / Workspace status        │
├───────────────┬───────────────────────────────────┬──────────────────┤
│ Part Library  │                                   │ Inspector        │
│ Search/filter │       3D WORKBENCH                │ Selection        │
│ Categories    │       boards + parts + wires      │ Part parameters  │
│ Favorites      │       instruments + probes       │ Wire properties  │
│ Instruments   │                                   │ Board properties │
├───────────────┴───────────────────────────────────┴──────────────────┤
│ OcsFFT native chart dock / measurements / run report                 │
└──────────────────────────────────────────────────────────────────────┘
```

The exact WPF grid can vary, but the centre workbench must dominate. Library and inspector docks should be resizable/collapsible. Important actions belong in a compact tool strip, not buried in long vertical cards.

### 6.3 Tools, not collections of buttons

First-class tool modes:
- Select / Move
- Component placement
- Wire
- Board placement
- Probe / measurement
- Pan
- Delete / inspect context actions

Each tool has a cursor, preview, status hint, cancel behaviour and undo semantics. Tools may not capture the mouse without clear visual state.

### 6.4 Visual quality

The scene must read as an engineering workbench rather than a game scene or a collection of generic boxes.

Visual priorities:
- realistic proportions at the existing metre scale;
- recognizable package silhouettes, leads, pin-1 markers, polarity marks and reference designators;
- breadboard trench, holes, rail colours, row/column references, board edge, clips and rubber feet;
- instrument faceplates with readable labels, screens, knobs, terminals and physical connectors;
- distinct wire insulation, connectors and clearance from the surface;
- clean materials: matte ESD surface, plastic, epoxy, ceramic, copper/brass and metal;
- controlled key/fill lighting and grounded shadows;
- selection/hover/placement-preview states that are obvious but not neon-heavy;
- readable typography and uncluttered controls;
- top, isometric and close-up camera presets; Fit Workspace frames every placed object.

Visual detail must not be faked with text-only labels where actual geometry is required. Conversely, dense data such as instrument readouts should stay in a crisp 2D HUD rather than text meshes at oblique angles.

### 6.5 Rendering performance

The renderer should not rebuild every mesh on every mouse move.

Target implementation:
- one shared geometry per part definition where feasible;
- instance-specific transforms for movement and rotation;
- separate dynamic layers for wires, handles, previews and selection;
- frozen materials and static meshes;
- spatial picking registry from visuals to stable domain ids;
- incremental updates on object changes;
- camera changes do not rebuild geometry;
- a measured frame-time budget with 10–20 boards and a representative component/wire count.

---

## 7. Instruments must be functional

Decorative 3D instrument shells are not enough. Each instrument must have a domain model and an explicit connection to the circuit.

### 7.1 DC bench power supply

Minimum initial model:
- positive, negative and optional earth terminals;
- set voltage;
- output enable;
- nonzero output resistance;
- current limit and overload state;
- actual terminal voltage/current derived from the circuit solution;
- state and settings survive project save/load.

A current limit may not be represented as a plain ideal voltage source with a decorative red LED. It needs a documented nonlinear/limited source model.

### 7.2 Function generator

Minimum initial model:
- sine, square, triangle and DC waveforms;
- amplitude, offset and frequency;
- output impedance;
- enable and output terminal;
- phase continuity in transient simulation;
- actual configured waveform used by the solver.

### 7.3 Oscilloscope

Minimum initial model:
- two channels initially, with an extensible channel model;
- each channel has probe attenuation, input resistance and capacitance;
- sample rate, timebase, vertical scale and trigger configuration;
- measurement trace is routed through the existing OcsFFT measurement/chart architecture;
- no second unrelated chart or fabricated trace;
- channel connection state and acquired data provenance are visible.

### 7.4 DMM

Minimum initial model:
- voltage, current and resistance modes only when a valid measurement topology is available;
- finite input impedance and burden voltage where applicable;
- range, overload and lead socket state;
- no displayed value is invented from the visual position of the probe.

---

## 8. Undo, redo and document integrity

Every committed user operation must be undoable:
- place, move, rotate, duplicate and delete;
- connect, disconnect and merge nets;
- insert/unseat a pin;
- create, edit, colour and delete a route;
- add, move, configure and delete a board or instrument.

Transient previews are not document edits. Cancel restores the pre-gesture state.

The project document persists:
- board definitions/instance ids and transforms;
- board-specific physical seats and electrical profiles;
- component placement and values;
- routes and net presentation;
- instrument identities, placement and settings;
- graph and simulation state as currently supported.

Save/load must be deterministic. A corrupt or unsupported file must not partially replace the active project.

---

## 9. Ordered implementation phases

The phases are ordered to minimise architectural rework. A later phase must not be started by drawing around a missing domain model.

### Phase A — Immediate interaction corrections
- Space / Shift+Space rotation.
- Explicit same-strip shunt warning.
- Stable default net colours independent of collection order.
- Correct interaction hints and cancellation semantics.

### Phase B — Workspace and multi-board domain
- Board ids and board instances.
- Board-local geometry and world transforms.
- Per-board seats and electrical profiles.
- Board-aware copper-node ids.
- v4 → v5 migration to one `board.main`.
- deterministic save/load and numerical isolation tests.

### Phase C — Editable wire routes
- Stable route ids and endpoint pin ids.
- bendpoint and route-style model.
- custom ARGB and gauge/radius.
- schema migration for route and net presentation data.
- render from route data, not a guessed first-pin star.
- undo/redo and graph consistency checks.

### Phase D — Professional editing workspace
- resizable docks and tool strip;
- route editing handles, previews and snapping;
- package-aware multi-pin placement;
- electrical rule-check panel;
- multiple boards visible and manageable;
- incremental scene updates.

### Phase E — Functional instruments
- source models for the PSU and signal generator;
- finite loading model for scope inputs;
- actual measurement adapters using the existing OcsFFT chart;
- DMM model and instrument state.

### Phase F — Visual polish and benchmark
- geometry/material refinement;
- readable board/instrument markings;
- obstacle-aware route refinement;
- perf and memory profiling;
- visual review at representative workspace sizes.

---

## 10. Acceptance criteria

A phase is complete only when its behavioural checks pass. Screenshots alone do not prove topology; a passing solver test alone does not prove usability.

### Multi-board
- Two boards can be placed at different workspace transforms.
- The same local strip and position on two boards creates different copper node ids.
- A component can be seated on either board.
- A jumper can connect two board nets through the one `CircuitGraph`.
- Moving one board moves its geometry and local pin previews but does not mutate graph connectivity.
- v4 projects load as one `board.main` with all old pins and values preserved.
- Save → load → save is byte-stable for v5 documents.

### Wire routes
- A route can have zero, one or many bend points.
- Custom route, colour and gauge survive save/load.
- Moving a bend point does not change `CircuitGraph` or solver results.
- Deleting a route does not disconnect its net.
- Disconnecting/deleting an endpoint leaves no ghost route.
- A crossing does not connect two nets unless an explicit junction operation is performed.
- Colour changes do not alter any simulation result.

### Placement and safety
- Space rotates +90° and Shift+Space rotates −90°.
- Both terminals of a supported through-hole part snap to valid holes.
- Unsupported or colliding placement is refused with a specific reason.
- Duplicate hole occupancy is rejected.
- Same-strip dual-pin insertion warns by default and can be deliberately overridden.
- Split rail sections remain electrically independent.

### Instruments
- Changing PSU/generator settings changes the actual simulation.
- Scope traces represent actual simulated/acquired nodes and feed the existing OcsFFT chart.
- Scope loading changes the circuit result according to its model.
- DMM overload and loading behaviour is testable.
- No instrument shows a decorative value that is not backed by a model/result.

### Visual / interaction quality
- 10–20 board instances can be laid out without a one-board coordinate assumption.
- Fit Workspace includes all visible boards, instruments and routes.
- Tool mode, current selection and invalid placement are visually unmistakable.
- A representative scene with multiple boards, components and wires remains interactive at the measured frame-time target.
- Owner review rates the running workbench at least 6/10 before calling this redesign accepted.

---

## 11. Reference products and interaction patterns

These references are used as behavioural benchmarks, not as assets to copy.

- **Fritzing — Getting Started:** drag/drop, rotation, inspector, multiple views and editable bend points.  
  https://fritzing.org/learning/get-started
- **Fritzing breadboard view documentation:** wire creation, bendpoints, curved routes, highlighting and inspector behaviour.  
  https://github.com/fritzing/fritzing-docs/blob/master/01_quickstart/03_breadboardview.md
- **Fritzing keyboard/mouse reference:** rotation, bendpoint editing and wire-colour operations.  
  https://github.com/fritzing/fritzing-docs/blob/master/01_quickstart/02_keyboard_mouse.md
- **EveryCircuit:** live current/voltage presentation and interactive circuit feedback.  
  https://everycircuit.com/
- **EveryCircuit help:** editor interaction and auto-routing behaviour.  
  https://everycircuit.com/help
- **NI Multisim:** professional EDA workflow patterns around continuous placement and wiring.  
  https://www.ni.com/en/support/documentation/supplemental/06/placing-components-and-connecting-them-in-ni-multisim.html

The design deliberately combines the strongest applicable patterns: Fritzing-like physical wiring control, EveryCircuit-like live feedback, and EDA-grade separation of the electrical model from its visual presentation.

---

## 12. Current implementation status — updated 2026-12-12

Implemented in the current branch:
- board-aware contact identities and board-isolated MNA copper-node ids;
- a persisted multi-board workspace with per-board transforms and electrical profiles;
- v4 → v5 migration to one `board.main`, and schema v6 for persistent wire routes;
- 830-hole board geometry rendered as a shared frozen model with per-instance transforms;
- board selector, Add Board action, 10 mm translation controls and 90° board rotation;
- package-aware placement and snapping in the selected board's local frame;
- seated components follow an active board's transform; ambiguous cross-board seating is refused;
- fitted camera framing based on all board instances and component placements;
- Space / Shift+Space component rotation;
- same-continuous-strip dual-terminal insertion warning with explicit override;
- persistent wire route ids, endpoint pins, workspace-space control points, smooth/polyline mode, ARGB colour and radius;
- Wire tool: click source pin → click empty workspace to add bends → click destination pin;
- wire inspector for appearance, clearing bends and deleting the custom route without disconnecting the graph;
- Bend Edit mode: append bend points by clicking the work surface; Backspace removes the last point;
- explicit routes render as a visual graph; automatic links are added only between disconnected visual components to avoid redundant star loops;
- deterministic default net colour derived from stable net ids;
- virtual workbench appearance layer: 20 desk/ESD finishes, 10 viewport backdrops, visual preset swatches, optional HEX overrides, and application-config persistence; ConfigStore round-trip self-test cases are added. This remains pending local build/runtime validation.

Not yet implemented:
- direct dragging of individual bendpoint handles, obstacle-aware autorouting and branch/junction handles;
- board duplication, deletion, rename and freehand drag placement;
- multiple breadboard definitions and multi-pin/SMD footprints;
- robust command-based undo/redo across graph, board, route and instrument changes;
- functional PSU, signal generator, oscilloscope channel loading and DMM models;
- a full resizable dock/layout redesign and catalogue-grade component/instrument visuals;
- measured performance budgets and a human visual review of 10–20 board scenes.

The current state is a substantial structural and interaction increment, not a finished 6–8/10 visual experience. The owner must review the running application before the visual acceptance score is considered achieved.

The first appearance increment adds configurable desk/ESD finishes and viewport backdrops; it does not yet introduce HDRI lighting, physically based material rendering, ray-traced reflections or photographic surface textures.

**Do not describe the redesign as finished until the missing items are implemented and the acceptance criteria are exercised.**

## 13. Owner-directed phase ordering

The owner's explicit task order and the detailed Task 1 acceptance procedure are maintained in
`docs/lab/PHASED_VIRTUAL_WORKBENCH_DELIVERY.md`. That document is the continuation contract for new chats:
Task 1 is workbench appearance; Task 2 is breadboards/workspace manipulation/wiring; Task 3 is physical
component placement; Tasks 4–6 are, separately, the DC supply, four-channel signal generator and
four-channel embedded oscilloscope.

The appearance source has been committed, but no local build or visual acceptance has been claimed.
Resolve Task 1 build/runtime feedback before beginning Task 2.
