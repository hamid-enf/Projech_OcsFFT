# Virtual workbench — user delivery contract and continuation record

This document records the user's latest requirements. It supersedes any suggestion
that the workbench is nearly finished. Do not equate line count, static checks, or
an attractive mock-up with acceptance. Each numbered task is a substantial delivery;
finish and review that task, rather than substituting small cosmetic increments.

## Standing architecture

- Name: Circuit Laboratory. Keep true WPF Viewport3D, one large workspace, narrow
  scrollable left column. Preserve the external agent's architecture.
- Core owns mechanical definitions, connectivity, parameters and solver elements.
  Scene code consumes those models; inspector fields change the document.
- Never implement a wire as a purely visual tube. Never infer ground or voltage
  from an insulation colour. Explicit physical contacts retain finite resistance.
- Every physical dimension is in metres internally and labelled mm in inspectors.
- No compiler/CI/static_checks.py execution by this agent; the user compiles.
  Static evidence must not be described as a successful build or a visual test.
- Commit and push to the current Arena branch. Do not switch branches.

## Task 1 — environment (external-agent baseline retained)

User asks for a realistic, pleasant desk/workspace, 20 desk finishes, 10 backgrounds,
custom colours and user control. Existing appearance catalogue and settings remain.
This pass does not claim that their visual quality has been accepted by the user.

## Task 2 — boards, navigation and independent wiring (this delivery)

### Implemented in this pass

- Left mouse selects/moves a part or board; empty-space left drag no longer orbits.
- Right drag orbits; Ctrl+left drag dollies; wheel zoom and middle pan remain.
- Board pick models have unique instance identities, including identical boards.
- Board drag uses ray/board-plane projection; no fit-camera jump during dragging.
  The horizontal WPF camera FOV is respected on non-square viewports.
- Existing seated parts follow board transforms. A part spanning multiple boards
  still prevents ambiguous board transforms. Existing seat validation is retained.
- Board collision uses Core oriented-rectangle SAT and each definition's actual
  dimensions, not a fixed standard-board AABB.
- Click a board to populate the inspector. Width, depth, thickness, pitch, terminal
  columns, contacts per strip, rail count and holes per rail are editable.
- Invalid dimensions, overlapping rails/boards, broken seat geometry and rail
  splits beyond the resized rail length are refused, with the old definition kept.
- Rendering consumes the actual immutable definition: apertures in the top sheet,
  recessed bevels, dark wells, contact metal, trench, body thickness, rail legends,
  column numbers, row letters and a selected-board perimeter. Cached batches replace
  the fixed 830-point-only mesh. This is procedural geometry, not downloaded art.
- Jumper toolbar: wire glyph and ground / positive-supply / signal presets.
- Click any two free holes, including holes on different boards, without selecting
  an active board or requiring a component. Empty-space clicks add bends. Esc
  cancels; a click on the start hole cancels. A green marker identifies the start.
- Jumper endpoints store board/strip/position, not guessed global coordinates.
  Bends use the start board's local frame. Ends follow their respective boards.
- Click an existing jumper for colour/resistance inspection; Delete removes its
  electrical branch and geometry. User-entered resistance has UserDefined provenance.
- Core stamps the wire resistor plus both contact resistors and the required copper
  spans. Insulation role does not alter source voltage or the circuit ground.
- Schema v7 persists complete per-board geometry, independent jumpers, roles,
  colours, resistance/provenance and bends. v6 and older files retain their standard
  board fallback. Snapshot cloning retains the independent jumper collection.

### Explicit boundaries — do not quietly declare these complete

- No actual WPF image or interactive visual acceptance was obtained here.
- Existing wire routes between component pins retain their older editor. Independent
  hole jumpers currently support bends while drawing; dragging individual saved
  jumper bend handles and undo/redo are not implemented in this pass.
- Jumper default is an estimated 0.02 ohm ±100% resistive low-frequency model,
  NOT a measured wire, RF transmission line, skin effect or a coupled parasitic model.
- Automatic component seating and insertion animation are Task 3, not delivered by
  merely rendering wire ends or by changing the board inspector.

## Task 3 — mechanically exact placement

Every supported part lead must land at the exact physical hole centre, with
footprint-aware snapping and intelligent board detection. Placement should commit
all contacts atomically, reject occupancy/invalid geometry and give visible insertion
feedback/animation. A visual snap alone is not electrical seating. Preserve deliberate
fault experiments and short-circuit warnings. Do not hide failed insertion.

## Task 4 — DC power instrument

Professional in-scene DC bench supply. Four independently configurable output
channels, each with positive and negative placeable probe terminals (eight contacts).
Click the instrument to edit each channel. Settings must affect Core's actual run;
include explicit current/voltage limits, output enable and protection/model validity,
not a decorative screen. Do not silently assume all negative leads are common.

## Task 5 — signal generator

Professional four-channel generator, each with positive/negative terminals placed
on the board. Click for per-channel editor. Waveforms, ranges, source impedance and
bandwidth must be real solver inputs. Analog/RF claims need quantitative validity
limits; do not claim unlimited RF support from a sine-wave graphic.

## Task 6 — integrated oscilloscope

A new workbench-local four-channel scope with four probe tips and four ground
contacts, not a second external application window. Click opens an embedded mini
scope with traces and required channel/time/trigger controls. Reuse authoritative
measurement/acquisition facilities; show actual simulated signals, never dummy traces.
Keep probe loading and ground relationships explicit.

## Research evidence / honesty

See WORKBENCH_REFERENCE_REVIEW.md. Several primary product documents were reviewed;
100 independently inspected laboratories have NOT been reviewed. Do not inflate the
count by counting search snippets, circuit examples or repeated pages as laboratories.

## Verification performed in this pass

- Tree-sitter syntax parsing of changed/new C# files: no syntax error nodes.
- Structural, value/null, literal, definite-assignment and XAML-handler checks used;
  these are not compilation and do not prove WPF appearance.
- Added WorkbenchBoardTests to the registered Circuit Laboratory self-tests:
  oriented collisions, 132 exact custom holes under rotation, custom geometry +
  jumper/bend round-trip, workspace clone isolation, invalid endpoints, v6 migration,
  and actual cross-board DC voltage including all four contacts and two copper spans.
  These C# tests are added, NOT executed here.
- Independent seven-node resistor-chain calculation: 9.997780492730532 V vs analytic
  9.997780492730614 V (absolute difference 8.2e-14 V). This validates the expected
  regression number, not execution of the C# implementation.

## Windows acceptance checklist

1. Open Circuit Laboratory; confirm all boards render and camera presets still work.
2. Right-drag orbit, Ctrl+left-drag zoom, middle pan; confirm plain left-empty drag
   never changes the camera. Check wide and tall viewport aspect ratios.
3. Add two identical boards. Click and drag each independently. Check the selected
   outline and inspector refer to the board clicked, not the other instance.
4. Move a board with seated parts; verify contacts remain exact. Bring board edges
   together, rotate a board, and verify overlap is refused without camera jumps.
5. On an unpopulated board edit 17 columns, 3 contacts/strip, 2 rails, 15 holes/rail,
   width 50 mm, depth 45 mm, thickness 8 mm, pitch 2.54 mm. Expect 132 holes.
6. Inspect apertures/trench/labels at oblique and top views. Compare bright and dark
   desk finishes. Record actual screenshots; do not use a concept image as evidence.
7. Wire two free holes without selecting a board; repeat across boards, add bends,
   cancel with Esc, try an occupied hole, click the jumper and change its settings.
8. Save/reopen; verify geometry, endpoint holes, colours, resistance and bends.
   Move each end's board and confirm attachment. Delete jumper and verify DC changes.
9. Try shrinking a populated board and invalid dimensions. Confirm rejection is
   explicit and the original geometry/seat map survives.
10. Run the registered Circuit Laboratory self-tests on the user's Windows build.
