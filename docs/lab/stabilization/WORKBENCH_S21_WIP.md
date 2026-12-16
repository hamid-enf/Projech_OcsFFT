# S21 work in progress — not a completed 3000-line increment

Independent baseline: `74073703725aa247f9c38d1e1240d82b8c9a0c2f` (S20).

Current source accounting: **1310 useful C# additions**, comprising 382 production and 928 regression additions; 92 useful removals. Blank, comment-only and brace-only lines excluded using the existing workbench accounting predicate. Details: `WORKBENCH_S21_WIP_LOC.json`. This is below the requested 3000 and must not be presented as a completed increment.

## Implemented source

- Private whole-document native value drafts with parameter identity/unit guards, source-definition digest preservation, detached snapshots and stale-authority protection.
- Typed nominal, diode coefficient and junction-extension commands. Geometry-owned nominal values require their dedicated editors; literal source-network scaling is refused.
- Value, passive and junction UI handlers adopt staged candidates through the existing publication/history boundary instead of directly replacing live values. Modal editors capture the original before opening.
- Private reference-placement and component-removal commands, preserving actual occupancy checks and whole-document Undo/Redo publication.
- Board-frame keyboard lattice quantization shared with retained motion. Ordinary arrow keys select one lattice axis at diagonal board angles; partially seated native owners refuse ambiguous movement.
- Native free-placement search continues after a known-body collision, with bounded clearance reviews and explicit budget-exhaustion diagnostics. Unresolved body coverage is not reclassified as a known solid.
- Six registered authored regression suites covering value drafts, nominal commands, diode/junction edits, reference markers, removal and keyboard lattice geometry.

## Validation performed

- Tree-sitter C# grammar parsing of all 21 changed/new C# files: no grammar errors reported.
- `CircuitLabWindow.xaml` well-formed XML parsing: passed.
- `git diff --check`: clean after normalizing the case inventory's line endings.
- Source/API inspection only, including publication plan/journal, value model, board contact and occupancy contracts.

No compiler, self-test, application, solver, CI or WPF execution. Grammar parsing does not establish type correctness or behavioral acceptance. New regression assertions are authored expectations, not passing evidence. Runtime acceptance of camera preservation, placement, rotation and graphics remains open. Simulation and Scope implementation files are unchanged.

## Remaining work

- Complete the independently counted useful-code increment without padding or recounting S20.
- Add placement-continuation and bounded-search regression witnesses, including supported body collisions, unresolved-body policy and exhausted budgets.
- Expand seated native lattice tests and mixed-operation history/failure-recovery coverage.
- Finish type/API and assertion audits of every new suite; compilation and runtime checks remain outstanding.
- Recount, update the release ledgers only when the increment is complete, and do not claim release acceptance from source checks.

S21 is an incomplete increment published on the existing branch for review at the user’s request. Pre-existing `deliverables/` files and the generated `review/` patch are excluded from the commit. Publishing this work does not establish compilation, runtime acceptance, or completion of the 3000-line increment.
