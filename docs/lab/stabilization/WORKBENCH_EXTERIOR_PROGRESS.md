# S22 — closed exterior packages, exact keyboard movement and datum repair

Date: 2026-12-06. Independent baseline: `eeb5313` (published S21 work in progress). This increment does **not** count S20 or S21 additions again.

## User clarification

The requested graphics are the outside of the physical component, not internal cutaways, exploded layers, foils, pores, oxide films, electrodes or die artwork. Internal construction remains in the physics/model and numerical reports. This supersedes the earlier emphasis on illustrative cutaway artwork. Compatible original leads remain available; no new forced adapter or DIP conversion is introduced.

## Owner execution evidence supplied before S22

The owner reported **108068 passed / 2 failed**, with **388 of 680 core cases** executed under the Circuit Laboratory section; 292 core and 7 external skipped, comprising 289 section omissions and 3 product-scope exclusions. The tested binary/SHA was not stated in the supplied excerpt. Both failures are uncaught exceptions during `WorkbenchTopologyCommands.PlaceReference`, before either suite can complete: the seating validator rejects the one-terminal `reference.voltage` definition as lacking a supported native package footprint.

This is useful evidence about the prior checkout, not a successful result for S22. No tests have been executed by the agent in this increment.

## Source changes

### Datum contacts

- `ReferenceMarkerPlacement` defines the single `ref` terminal and exact glyph offset above the actual aperture. The full seating validator dispatches this exact marker definition separately from two-/three-/four-/multi-terminal native packages.
- It still requires the real board, real strip/kind/aperture, saved finite pose and exact aperture alignment. The existing graph validation still requires an actual terminal-side net and prevents duplicate physical contact occupation. Arbitrary package definitions do not inherit an exemption.
- Marker placement uses that same pose function. Removal remains a complete private document operation; no test was disabled or marked scope-deferred to hide the reported failure.
- `ReferenceMarkerMotion` relocates the actual contact and glyph together, preserving the named datum net. All other component contacts, supply/generator/scope tips and jumper endpoints remain protected. Keyboard nudge refuses missing apertures rather than taking a distant snap.
- Transactional-copy failures now include up to eight non-warning object/problem details rather than only the generic instruction to inspect Problems.

### Closed outside graphics

- `PackageExterior` produces bounded, welded, closed opaque shell geometry in physical metres. Disc coating, axial/upright cans, beveled molded boxes and the original explicit carrier styles retain the independent footprint dimensions. Both ends of cylinders/discs are capped.
- Exterior geometry does not consume material/charge state or create electrical connectivity. It is cosmetic and is not substituted for unresolved construction clearance.
- Native capacitor body creation uses this closed shell before reaching legacy internal geometry builders. Capacitor finish dispatch does not append foil, layered electrodes, oxide surfaces, carbon coatings, internal links or tabs after the closed shell.
- Existing outer leads remain on their existing terminal/insertion path. Exterior ink is abstract decoration, not a manufacturer's part number, voltage/power rating, or a new accepted electrical measurement. Family colors include the original X7R disc and electrolytic identities.
- Retained passive previews also use the closed outside even when a caller retains a legacy cutaway flag. The old retained passive internal-mesh routines were removed from that renderer, not from the physical model.
- Four capacitor editor drawing panels now show an outside package silhouette and declared outside dimensions instead of an internal section. Physical construction inputs and numerical field/model reports remain.
- Legacy cutaway checkboxes in dedicated inspection/design windows default off. Fixed editor previews that explicitly requested cutaways now request the exterior. These tools' numerical physics are unchanged; opt-in legacy research cutaway capabilities outside the passive renderer are not deleted.

### Placement and movement

- `BreadboardPlacementSearch` owns deterministic four-orientation candidate enumeration, complete original insertion planning, selected-board enforcement, unique-pose review and rejection continuation.
- Attempt, body-review and diagnostic-memory budgets are explicit. Cancellation, missing board, unsupported package, attempt exhaustion, review exhaustion and exhaustive enumeration have distinct outcomes. An incomplete search is not reported as proof of physical no-fit.
- `WorkbenchNativePlacement` uses that search and exposes its bounded report. Known-body conflicts cause continued discovery. Final insertion, strict document reopen and mixed-body review are retained. Unsupported compound-body coverage remains unresolved rather than gaining acceptance from cosmetic graphics.
- Fully seated native keyboard movement uses `NativeKeyboardMotion`: the accepted pose must equal the requested board-lattice pose, preserving body height, orientation, board and named nets. A different snapped pose is refused rather than silently adopted. Off-board free movement keeps the existing bench/drop path.
- Actual occupancy, native/retained body clearance and intentional-shunt refusal are not relaxed. No-op keyboard requests do not publish or rebuild the scene. Serialized document history does not claim to restore nonserialized scope hold, chart buffers, camera interaction state or accepted trajectories.

## Independent source accounting

`python tools/count_workbench_exterior.py` compares against `eeb5313`. `WORKBENCH_EXTERIOR_LOC.json` contains all per-file counts.

- **3040 useful C# additions**: **828 production + 2212 regression/fixture/registration**.
- 529 useful removals; 4240 raw additions and 653 raw removals, across 85 C# files.
- Blank, comment-only and brace-only lines are excluded. Documentation, counters, generated patches and pre-existing deliverables do not contribute.
- This meets the requested new 3000-useful-line source increment independently of S21. It is not 3000 net retained lines and is not runtime acceptance.

Thirteen new RunCase suites cover reference validation/motion, closed-shell manifold/topology/bounds/transforms/markings, actual capacitor catalog and physics separation, bounded placement search/continuation/stopping conditions, exact keyboard movement/refusal/recovery and composed Undo/Redo. No existing suite was disabled. Source inventory: 404 lab registrations / 401 scope-eligible; projected total core registrations 693, retaining the three lab product-scope deferrals and existing seven external omissions. Counts are source projections, not execution evidence.

## Validation actually performed

- Changed/new C# tree-sitter grammar parsing, not compilation/type checking.
- CircuitLab XAML well-formed XML parsing, not WPF loading or rendering.
- New RunCase/delegate/file and inventory source crosschecks.
- `git diff --check` and independent source accounting.

No .NET SDK is available in this workspace. No build, test battery, self-test, solver, App/WPF execution, benchmark or CI rerun was performed. Publication uses `[skip ci]`. Simulation engine and Scope implementation files are unchanged. Existing release acceptance, open issues and no-RC status are not upgraded from source-only checks.

## Owner verification checklist

1. Re-run the same scoped self-test, retaining any failure block and tested commit identity. In particular, both original reference-marker suites and the new marker validation/motion suites must complete.
2. Open old and educational X7R, C0G, film, electrolytic, tantalum and supercapacitor packages. Verify opaque outer coating/can/box/module in the bench and editor; no internal layers or spirals should appear by default.
3. Verify closed cap faces from top, bottom and side camera angles, original leads, picking on body/ink, and original compatible native/carrier choices. Check lighting and silhouette visually; no WPF screenshot acceptance exists yet.
4. Move a fully seated X7R, LED and selected potentiometer using placement keys (Ctrl where shaft keys take priority). At rotated board angles, one arrow should move one actual lattice step or give a refusal. Verify no silent snap-back, terminal reorder or camera refit.
5. Confirm a blocked exact keyboard destination refuses while retaining original contacts. Confirm library addition can continue after a known retained-body collision and reports incomplete search honestly when bounded/cancelled.
6. Place/move/delete a datum; check original/root net identity, actual aperture occupation, Undo/Redo and save/reopen.
7. Combine model edit, keyboard move, reference placement and deletion; replay Undo/Redo. A failed/refused edit must not silently reset earlier history.

Remaining limits: no universal native rotation or nearest-drop fix is claimed; unsupported compound solids remain unresolved; cosmetic shell geometry is not manufacturer CAD; legacy opt-in research inspectors still exist; full WPF/camera/publication behavior requires owner execution. The S21 1310-line partial handoff remains historical and is not retroactively described as a completed 3000-line increment.
