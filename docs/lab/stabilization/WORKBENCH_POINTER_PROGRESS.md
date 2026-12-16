# S25 continuation — frozen pointer input and reversible instrument bodies

## Independent source accounting

Baseline: `566f5a56957d5333b5085f0867e799e9c7704aa6`, the previously published native-insertion saved-state repair. Neither that repair nor S24 is recounted.

- **3021 useful C# additions: 524 production + 2497 authored regression/fixture/registration.**
- 79 useful removals; 3948 raw additions / 87 raw removals; 36 changed/new C# files.
- Blank, comment-only and brace-only additions excluded. This is additions accounting, not net line growth and not executable acceptance.
- Reproduce source accounting: `python tools/count_workbench_pointer.py`.
- Per-file evidence: `WORKBENCH_POINTER_LOC.json`.

## Product changes

`WorkbenchProjectionFrame` freezes the horizontal-FOV perspective basis without WPF dependencies. It rejects invalid viewport/FOV, nonfinite pointers, degenerate bases, parallel/backward intersections and overflowed world coordinates. Scaled vector normalization avoids direction-magnitude overflow/underflow. Pole views use the camera's actual up vector; ordinary views retain the existing world-upright basis. Projection does not clamp rays; drag input separately owns release eligibility.

`WorkbenchDragInput` keeps the grab point, original mechanical pose and viewport immutable. Thresholds use device-independent screen pixels; offsets use absolute projected metres. Repeated events do not integrate drift. Missing projection/outside-window samples retain the visual preview but revoke completion permission. A good later sample can resume an open gesture. Mechanical Z and heading do not inherit preview lift or projection-plane elevation.

Component drag now uses this input path for native packages, retained constructions, datum markers and measurement overlays. Mouse-up explicitly resamples the actual release point before dispatch. Changed camera/viewport refuses the frozen anchor. Wheel zoom cancels dragging first; navigation stops when a placement gesture begins. Escape, lost capture and deactivation restore original contacts. Keyboard edits/navigation are blocked while a placement preview owns input.

`BenchInstrumentMotion` supplies strict movement, displacement and bounded quarter-turn publication plans. Only instrumentLayout may change. Existing complete-body overlap/desk rules remain authoritative; no automatic translation or cable retargeting is introduced.

`BenchInstrumentDragSession` owns the complete baseline and a cloned layout preview. A collision, desk crossing, outside pointer or changed camera cannot publish the last good destination instead of the release coordinate. Source, preview and publication exports cannot rewrite private endpoints. Preparation refuses newer parameter, cable, metadata, saved-state or other-body edits.

The App instrument path now publishes one ordinary journal entry per completed drag and uses the same history for body rotation. Click-to-configure remains; cancelled or no-op motion does not create history. It restores only the temporary layout it installed, rather than overwriting an unrelated newer layout. History labels distinguish instrument movement and rotation.

`BenchInstrumentPresentationUpdate` is deliberately narrow: only equal documents or instrumentLayout-only changes receive permission. The publication callback can therefore replace the layout without cloning live scope/supply/generator objects. This preserves nonserialized Hold, frame and readback state for presentation-only movement, Undo, Redo and rollback. Every other document change still uses full adoption and whole-document readback verification. A changed parameter, contact, state, ambient value or compatibility record cannot acquire that shortcut.

## Authored coverage

21 newly registered suites; none disabled. Inventory: 468 lab registrations / 465 previously scope-eligible under the existing convention; these are source projections, not executed results.

Coverage includes viewport/pointer/threshold boundaries, diagonal dead zones, mechanical-pose preservation, absolute displacement, terminal input states, release coalescing, camera identity, numerical projection limits, aspect/FOV/height/azimuth invariants, native/retained/datum/overlay composition, instrument-body collision/desk bounds, stale documents and export aliases, attached contacts, private previews, journal branching/no-op behavior, whole-document publication recovery, mixed value/body/layout history and native-insertion saved-state Undo/Redo.

The layout-only host witnesses explicitly retain scope-frame/Hold references, live supply readings and protection latches across movement, Undo, Redo and synthetic rendering rollback. These are authored tests, not observed runtime results.

## Validation boundary

Performed: 36 changed/new C# syntax trees parsed with tree-sitter; CircuitLab XAML XML parsing; new suite/file/delegate/inventory registration checks; independent source accounting; `git diff --check`.

No .NET SDK is available locally. No build, C# self-test, numerical solve, WPF interaction, screenshot, performance or CI rerun is claimed. Publication uses `[skip ci]` in keeping with the existing source-only handoff convention. Historical CI summaries refer to other commits and are not evidence for this batch. Solver/analysis and scope implementation files are unchanged. Release progress, severity counts, owner rerun requirements and no-RC status remain unchanged.

## Owner verification checklist (not executed here)

1. Build the complete solution and run the registered suites in the authorized environment.
2. Grab native and retained bodies away from their centres; confirm no centre-to-pointer jump, no persistent lift and no heading change.
3. Release after a coalesced final move; confirm the actual release is used, not the penultimate preview.
4. Release outside the viewport or with a ray parallel to the workbench; confirm original placement/contacts remain.
5. Resize, zoom or deactivate during dragging; confirm safe cancellation/refusal without fitting/resetting the camera.
6. Move/rotate supply, generator and scope; verify one Undo step per accepted gesture, exact Undo/Redo and retained selected-body controls.
7. Drag into another instrument/over the desk boundary; confirm last good preview is not silently committed.
8. Move an instrument with all cables attached; inspect actual aperture identities, settings and values before/after.
9. Hold a scope frame and obtain supply readbacks; move/Undo/Redo only the body layout and confirm those live references/readbacks remain.
10. Insert a native part into a document with saved state; confirm insertion invalidates it, Undo restores it, and unrelated instrument movement cannot resurrect it.

Pre-existing untracked `deliverables/` and `review/` are untouched and excluded from publication.
