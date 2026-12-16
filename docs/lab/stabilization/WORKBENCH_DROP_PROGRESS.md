# S24 frozen drop consent and transactional glyph movement

Independent baseline: `57f9ace3149dc037468f21c6d6a880eaacd80076` (published S23).

**3020 useful C# additions: 519 production + 2501 authored regression, fixture and
registration lines.** 57 useful removals; 3941 raw additions / 70 removals across
34 C# files. This is a new independent increment; the 3017 S23 useful additions
are not recounted. Blank, comment-only and brace-only additions, documentation,
source-accounting output, pre-existing deliverables and review artifacts are not
included. Reproduce with `python tools/count_workbench_drop.py`; per-file detail
is in `WORKBENCH_DROP_LOC.json`.

The source threshold is met. This does not certify compilation, physical or
visual acceptance, or closure of any previously reported owner failure.

## Problems addressed in source

The previous native mouse-up UI followed separate insertion and off-board
branches. The short warning was displayed between planning and a later insertion
preparation. A no-session drop could re-prepare from an older source after modal
interaction. Native drag already had a stale-source guard, but its off-board
shortcut did not complete the gesture state. The unknown-footprint branch also
changed the live placement map directly, labelling every such owner a measurement
marker and bypassing verified history. Single-contact voltage datum dragging did
not have a dedicated pointer-drop route, despite dedicated keyboard datum motion.

S24 separates three deliberate kinds instead of accepting unknown packages as
measurement glyphs:

1. **Native packages:** `NativeDropDraft` privately freezes one complete proposed
   before/after document, destination board, pose, named terminal-to-aperture
   inventory, original contacts and effective copper. Ordinary drops, bench
   detachment, explicit shunt review, no-travel release and refusal have distinct
   outcomes. A click/no-travel release retains the original document and redo.
2. **Voltage datums:** `ReferenceMarkerDrop` discovers one real aperture within a
   bounded fraction of pitch on one explicitly chosen board. It canonicalizes the
   glyph pose from that aperture, preserves the named reference net/root, and
   retains original contacts on refusal. Occupied nearest holes are refused, not
   silently exchanged for a farther aperture or another board.
3. **Measurement overlays:** `MeasurementOverlayMotion` only accepts the explicit
   passive x10 probe overlay definition with exactly its tip/ref inventory. It
   changes presentation pose through a whole-document publication plan, never
   seating, mounting, rewiring or retuning the probe. An arbitrary unsupported
   electronic package cannot enter this fallback. Movement and centre rotation
   now use ordinary verified adoption/history rather than live-map mutation.

## Consent and gesture behavior

- An intentional short candidate is prepared privately for a precise review, but
  its public initial insertion evidence remains explicitly **unapproved**. The
  draft cannot expose a publishable candidate through ordinary acceptance.
  `ConfirmIntentionalShunt` applies only to a frozen shunt review; it is refused
  for ordinary independent-copper or bench drops rather than acting as generic
  reusable permission. `KeepOriginal` returns a no-change plan only when the
  source is still the reviewed source.
- After a modal decision the UI snapshots the authoritative workspace again.
  Changed placements, values, instrument contacts, boards, ambient inputs or
  unrelated owners invalidate the old complete-document review. The candidate
  is not rediscovered after approval. Authorization still does not publish it;
  existing strict scene preflight, journal publication and readback remain.
- `NativeDragSession.ReviewDrop` / `CompleteDrop` pair a reviewed candidate with
  that gesture's owner, complete source and exact current pointer proposal.
  Bench, seated, cancelled and no-op completion close their lifecycle explicitly.
  Old review objects cannot follow revised pointer events or replacement owners.
- `GlyphDragSession` gives datum/measurement drags frozen whole-document origins,
  absolute offsets, detached preview seats and render-only hover lift. Completed,
  cancelled and refused sessions cannot be reused against another document.
- `DropGestureGuard` checks owner, kind, state, proposal and baseline **before**
  dispatch by the current component type. A native or glyph replacement during a
  drag cannot escape its old guard by entering another mouse-up type branch.
  Unsupported objects now refuse at drag start instead of receiving generic
  measurement-marker treatment.
- Native drop still permits an explicitly displayed nearest-fit mouse placement;
  this is intentionally different from S23 exact keyboard/rotation policy. The
  unsnapped pointer and snapped destination remain separate evidence. All native
  seats are still decided by the existing full insertion/occupancy/body planner.
  No synthetic DIP/carrier or silent two-terminal substitution is introduced.

## Regression source

23 new registered suites cover frozen review/consent, original and proposed named
contact order, complete pot interior terminals, actual copper, partial/invalid
inventory refusal, lifecycle ownership, stale modal/gesture sources, supported
measurement identity, datum nearest-aperture occupancy, transformed and explicit
independent boards, original root preservation, Class2/X7R/LED/manual pot native
variants, exterior lead/contact agreement, unrelated owner preservation, no-op
and cancelled redo retention, verified adoption recovery, and composed
native/measurement/datum/pot history.

Every new assertion is **authored, not agent-executed**. Test fixture and API
assumptions remain subject to a real owner build and run. No existing suite was
disabled or removed. Source inventory is 447 lab rows / 444 scope-eligible, and
736 total core registrations under the previous projection convention.

## Validation actually performed

- 34 changed/new C# files parse without error-bearing tree-sitter syntax trees.
- CircuitLab XAML parses as well-formed XML; no new XAML layout was required.
- New suite/delegate/file/registration/inventory crosschecks, source accounting
  and whitespace diff audit.
- Simulation/Scope implementation paths unchanged.

No .NET SDK is installed. No compiler, C# self-test, solver, Windows/WPF, CI,
visual or performance acceptance is claimed. Existing release WP progress,
severity counts and no-RC gates are unchanged. The two owner-reported pre-S22
reference-marker failures still require a real passing rerun; S24 is not that
execution evidence.

## Owner reproduction checklist

1. Build Core and Windows App under repository .NET 10 instructions. Run the 23
   new suites, followed by the whole scoped Circuit Laboratory section.
2. Drag compatible Class2/X7R, LED and each manual pot onto and off the board.
   Original named wiring must remain; every accepted native terminal must agree
   with its exterior tip and actual aperture. Invalid drops retain the old map.
3. Arrange same-strip insertion. Check the reviewed named terminals and effective
   copper, decline it, then explicitly confirm a deliberate experiment. Mutate a
   workspace input during modal interaction if possible; stale consent must be
   refused rather than reapplied to a new candidate.
4. Move the legacy measurement overlay with mouse and keyboard, then rotate its
   body-centre glyph. Verify unchanged measured nets/loading and working Undo.
   Unknown definitions must not gain measurement-marker movement privileges.
5. Drag a voltage reference near a free actual hole on the active board. Verify
   the exact final aperture and named root. Occupy the nearest hole with each
   instrument or a jumper and confirm refusal rather than a farther silent snap.
6. Rehome a datum to a deliberately selected second board; then test raised,
   rotated and overlapping board frames. Board identity must not disappear merely
   because local/world coordinates coincide.
7. Compose pot shaft adjustment, native drop, measurement movement and datum
   movement. Undo/Redo across all edits; cancel/no-travel gestures must not erase
   redo or earlier history. Camera and zoom should remain unchanged throughout.

Pre-existing `deliverables/` and `review/` remain outside publication.
