# S23 exact native rotation, contact diagnostics and exterior leads

Independent baseline: `d16219a783b4a61675f23b34c09f41fdf64123fc` (published S22).

Source accounting: **3017 useful C# additions**, **668 production** and **2349
authored regression/fixture/registration** lines; 52 useful removals. Raw source:
3948 additions / 70 removals across 32 C# files. Blank, comment-only, brace-only
lines, documentation and accounting output are excluded. Reproduce with
`python tools/count_native_rotation.py` and inspect `NATIVE_ROTATION_LOC.json`.

The published `871a711` checkpoint contained 645 useful additions. This continuation
adds 2372 useful additions against that checkpoint to finish the same S23 batch;
it does not claim a separate new 3000-line batch on top of that checkpoint. The
S22 implementation is not counted again. The requested S23 minimum is now met.
This is source delivery, not compiled or behavioral acceptance.

## Behavior implemented in source

- Native rotation prepares a private exact-pose draft instead of using nearest-fit
  drop adoption. Centre rotation preserves XYZ; different destination centre,
  height, heading, board, or terminal ordering is refused. Original occupancy,
  mixed-body, strict reopen and shunt-confirmation rules remain authoritative.
- **Space/R** rotates around the body centre. **Ctrl+Space/R** rotates around an
  explicitly selected native terminal. **Shift** reverses. No selected terminal,
  a terminal from another owner or a retained-carrier terminal is refused rather
  than silently falling back to another pivot. Compatible native packages remain
  native: no carrier or DIP substitute is fabricated by a rotation.
- Some midpoint quarter-turns cannot land on the lattice because of half-pitch
  parity. That is a legitimate refusal, not a promise that all families rotate in
  place. An explicit terminal pivot can help for some spans, but all destination
  terminals, body clearance and actual copper checks still apply. A pivot mode
  is not an override for an occupied or incompatible aperture.
- **I** opens a read-only exact-pose explanation for a selected seated native
  package. Findings distinguish off-aperture axes, wrong altitude, legacy ideal
  wiring, occupied component/jumper/instrument holes, shared copper, planner
  refusal, changed board/pose and mixed-body coverage. It records every selected
  terminal in original named order. Findings are capped at 64, each detail at
  512 characters, with explicit omission notices. Explanation never creates seats.
- Exact-hole diagnostics use a tighter numerical pose comparison than ordinary
  mechanical aperture tolerance. They explain why an approximate hole resolver
  or a successful nearby snap is not permission to replace an exact request.
- Rotation preview sessions hold a frozen whole-document baseline. Angles are
  absolute relative to that baseline, temporary lift stays render-only, preview
  seats are detached copies, and stale whole-document readback refuses commit.
  Sessions do not publish; callers still use verified history. This core preview
  API is authored and tested in source; the UI uses immediate transactional turns,
  not a new continuous pointer-rotation tool.
- Exterior native leads start at package exits, include axial horizontal stubs,
  and stay package-relative when free or raised rather than stretching to global
  board Z. Actual-seat graphics require the saved board, exact aperture XY and
  supported body height. Legacy bb.* visuals are explicit ideal compatibility,
  never actual-seat evidence, and cannot stretch a raised package to the board.
  Shaft and tip meshes carry exact named-terminal pick identities.
- Zero/full turns retain the original document and redo. UI rotation refuses
  during an active component drag and publishes with the expected-before document
  through existing atomic adoption/history. No camera fit or zoom reset was added.
- Selected manual pot Left/Right or A/D shaft control remains intact; Shift is
  fine adjustment and Ctrl+arrows remains package movement. New composed history
  regressions cover shaft/body/move ordering without resetting earlier Undo.

## Authored regression scope

20 new S23 suites are registered, including the three from checkpoint `871a711`.
Coverage includes coordinate transforms, numerical tolerances, original terminal
identity, report bounds/culture, instrument and jumper occupancy, explicit copper
sharing approval, raised/rotated/missing board frames, legacy visual modes,
Class2/X7R ceramic/LED/pot native variants, preview lifecycle/stale readback,
multiple owners, no-op/redo retention, verified publication recovery and composed
pot shaft/body history. A bounded fixture searches for a genuinely accepted
terminal-pivot half-turn rather than accepting any refusal as proof of success.

All are **authored, not agent-executed**. Physical and API assumptions remain
subject to the owner's real build/self-test run. Source inventory rows retain
that status. Existing suites were not disabled or removed.

## Checks actually performed

- 32 changed/new C# files parse without error-bearing tree-sitter syntax trees.
- CircuitLab XAML is well-formed XML.
- New registration/delegate/file/inventory crosschecks and whitespace diff audit.
- Independent source counter passes its 3000-useful-addition threshold.
- No simulation engine or Scope implementation source changes.

No .NET SDK is installed. No compilation, C# self-test, Windows/WPF interaction,
solver, CI, visual appearance or performance acceptance is claimed. Existing
release work-package, severity and no-RC gates remain unchanged.

## Owner reproduction checklist

1. Build Core and App using the repository's .NET 10/Windows instructions. Run
   all new S23 suites, then the complete scoped Circuit Laboratory section.
2. Place X7R/Class2 ceramic, ordinary LED and each manual pot natively. Use R and
   Shift+R; a successful turn must not move the camera, silently change centre,
   reverse terminal labels or drop/recreate unrelated wiring.
3. Select a native lead, use Ctrl+R and Ctrl+Shift+R. Verify that the selected
   actual aperture remains fixed when the destination is accepted. Occupy another
   destination with a scope/supply/generator tip or jumper and confirm refusal.
4. Press I and compare typed terminal and copper findings with the visible holes.
   A same-strip experiment must still require explicit confirmation through the
   ordinary insertion route. Diagnostic approval does not publish contacts.
5. Drag a package off-board and raise a preview. Free leads must remain local;
   dragging must not draw stretched connections to an unrelated board plane.
6. Adjust selected pot shaft with Left/Right/A/D, rotate/move the body, then Undo
   and Redo through all edits. Other owners, values, seats, camera and zoom must
   retain their intended states. Inspect both seated and unseated variants.
7. Re-run the two owner-reported pre-S22 reference-marker failures. S23 does not
   claim that the prior S22 source repair has received an executed passing rerun.

Pre-existing `deliverables/` and `review/` are not part of publication.
