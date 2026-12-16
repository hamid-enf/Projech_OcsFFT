# Workbench usability increment S20 — source implementation handoff

Independent baseline: `3b18f59`. Scope: placement, document authoring/history, camera preservation, manual potentiometer controls and educational amplifier graphics. This is **not executable acceptance**.

## Diagnosed paths and source changes

1. `AdoptProject` unconditionally fitted the workbench after in-place publication. It now fits only when opening/replacing a workspace, not local-history publication. Publication callbacks additionally bookmark and restore the local camera on success and exceptions. The viewport-only immutable pose has finite-input handling, bounded zoom/pitch and angle normalization; it is not circuit state.
2. Configured manual pots and layered capacitors were rejected by `NativeBodyBounds` before native insertion could publish. Dedicated reserves now use the validated complete potentiometer body/actuator travel or validated layer-stack/collector/enclosure geometry. They remain distinguishable from footprint-only reserves. Unsupported magnetic, winding, tuning and other constructions are still explicitly unresolved; there is no generic replacement cube.
3. Native keyboard movement/rotation previously mutated live placement or refused all seated motion. They now use the same destination-hole/occupancy/intentional-shunt preparation and publication as mouse drop. A native gesture now owns an immutable document baseline, absolute pointer offsets, separate visual lift, detached preview maps and stale-document refusal.
4. Native off-board drops previously always went through insertion and returned to the original position on no-fit. An explicit bench movement path now removes actual seats/mounts while preserving named nets. Complete supported body reserves must fit the existing workspace bounds and pass known-obstacle clearance. Board-centre drops cannot bypass insertion as free-space motion.
5. Native library addition and passive configuration no longer mutate live document maps outside the publication journal. Additions are prepared privately and reopened before adoption; failed scene publication uses full-document verified recovery. Existing compound library additions with unresolved complete solids retain their pre-existing footprint/actual-hole authoring behavior, with an explicit unresolved-coverage notice rather than a new complete-clearance claim. Their unsupported drag/clearance paths are not silently fabricated.
6. Legacy controls not yet migrated to transactional authoring can still produce a history mismatch. A user-reviewed capture records their complete delta as a reversible boundary instead of resetting history. Capture is journal/revision/readback-bound, checks both readbacks before mutation, obeys existing storage limits and never certifies failed recovery. Replacing a redo tail requires explicit approval. Declining capture leaves workspace and history unchanged. A capture is not presented as a verified external-publication receipt.
7. Selected manual potentiometers accept Left/Right or A/D. Shift is fine adjustment; Ctrl keeps placement movement. Navigation is stopped when shaft keys are consumed. Playback must be stopped/paused: this changes the document used by the next Play, not an in-flight solver trajectory. Normal end stops are clamped without creating redundant UI history steps.
8. Amplifier packages use molded closed shells and dimensional functional cutaway artwork with separate differential input, gain, output, compensation and bond-pad roles. Artwork is educational, not manufacturer die CAD or a new electrical topology. Retained part editing exposes an optional separate DIP carrier and preserves an existing carrier's pitch/row spacing by default; the preview includes the selected carrier. Original-lead variants remain available and exact seating still decides fit.

## Accounting and authored regression coverage

Run `python tools/count_workbench_usability.py` for the reproducible source-only count. `WORKBENCH_USABILITY_LOC.json` contains per-file counts against the independent baseline, including new untracked C# sources. Blank, comment-only and brace-only added lines are excluded; removals are reported separately and never counted as new code. Documentation and this Python tool do not contribute to the C# minimum.

Thirteen new registered suites cover shaft stepping/document replay, immutable native gesture state, dedicated construction reserves and safety boundaries, educational artwork, native bench motion, camera bookmarks, private library additions, reported-family relocation, reviewed capture/recovery guards and composed authoring sequences. Existing native coverage tests now continue to require unresolved status for unimplemented compound families while dedicated geometry gets separate regression coverage. No suite is disabled.

Source inventory: 385 Circuit Laboratory registrations, 382 eligible after the existing three product-scope deferrals; 674 total core registrations. These are source projections, not observed execution counts. The earlier owner-provided 102356 passed / 0 failed scoped result predates S20 and has unspecified tested SHA; it does not verify this increment.

## Validation actually performed

- C# tree-sitter grammar parsing of changed/new C# files: no error-bearing syntax trees.
- Existing CircuitLab XAML parses as XML.
- `git diff --check`: clean after normalizing the inventory CSV to LF.
- .NET SDK is unavailable here. No compiler, C# selftests, WPF interactions, solver execution or CI run was performed. Grammar parsing cannot detect type errors or establish behavioral assertions.

## Required Windows/runtime verification

- At close zoom and a non-default orbit/pan, add a part, drag, rotate, configure, undo and redo. Confirm the same view after both successful and refused edits.
- Repeat with Class 2/X7R disc capacitor, LED, rotary pot, slider and trimmer. Test one-column movement, valid quarter turns, deliberate shunt confirmation and occupied destinations. Invalid fits must keep the complete original document and explain the refusal.
- Drag a seated native part off-board and back; verify seats/mounts are removed/restored, named wiring retained and copper contact paths actually change.
- Hold and release shaft keys, try Shift/Ctrl, reach both end stops, then change focus to a text editor. Confirm no camera drift and no shaft handling by ordinary text inputs. Check paused versus running playback behavior.
- Exercise a legacy direct editor after several normal undo steps. Review/decline capture, then approve; verify both earlier undo and captured changes. Inspect the explicit redo-tail warning and recovery guards.
- Compare amplifier closed/cutaway views against the existing educational reference, including tiny packages, carrier/native choices and pin picking. Visual quality requires human WPF review.

Remaining limits: unsupported compound geometry is not solved by this batch; legacy authors are captured with consent rather than all being rewritten; storage trimming still follows the existing disclosed bounded-history policy. No full-scene CAD or electrical safety claim is made. The simulation engine, generator scheduling and scope layout remain unchanged. Existing release WP/severity acceptance is not advanced by source-only work.
