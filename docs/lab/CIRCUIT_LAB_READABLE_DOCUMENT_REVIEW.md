# Readable review of an existing Circuit Lab document

## Scope of this continuation

The existing physical harness window now has a **Circuit review / find objects** tab. It presents saved components, terminals, nets, authored routes and structured review items. It complements the existing topology text and named-terminal editor; it does not introduce a solver, constitutive model, digital protocol, automatic circuit repair or mandatory pre-placement checklist.

Direct analog library placement remains unchanged. Review is optional. A finding is not a manufacturer qualification, operating-point acceptance, galvanic-isolation proof, conductor rating or release-readiness certificate.

## Main workflow

1. Open the existing main-project physical harness window.
2. Select **Circuit review / find objects**.
3. Search by human reference, part/family, terminal, net label, state or finding class.
4. Select a row to inspect its retained facts and remedy, if any.
5. Follow typed related-object links to the actual component, pin, net or authored route. Back/Forward keeps a bounded inspection history.
6. Use **Open selected terminal choices** to locate a retained physical terminal in the existing named-terminal tab. This retains queued choices and makes no electrical edit. Native/instrument terminals without that retained editing route receive an explicit limitation rather than a guessed adapter.
7. Selecting a net/component for existing operations only populates those controls. It does not execute their merge, routing, duplication, movement or adoption actions.

Every successful staged harness edit and undo/redo refreshes the review. The old snapshot is replaced atomically after preparation. A stable row identity can remain selected after refresh, but removed/filtered objects are not replaced by an arbitrary neighboring selection. Old-document navigation history is cleared on reload.

## What is inspected

- **Components:** actual definition, human reference, native/retained distinction, retained family, saved pose, explicit pin inventory, available simple-editor coefficients and their existing attribution. Lack of a simple-editor adapter does not delete the retained model.
- **Terminals:** actual `PinId`, decoded owner and pin label, current graph-net membership, actual breadboard-seat flag and touching authored routes. No string splitting of dotted owners or `IN+` labels is used.
- **Nets:** actual members, owner count, explicit datum flag, prescribed initial potential, existing authored-route count and visible-route group count. A name such as Return is not treated as ground. Initial potential is explicitly not a solved voltage.
- **Routes:** actual endpoints and graph backing, saved mode/control-point inventory, and existing retained endpoint/polyline measurements where available. An appearance radius is not promoted to a verified conductor gauge. Native endpoints can lack retained geometry while still having real electrical connectivity.
- **Review items:** disconnected terminals, empty/singleton nets, presentation gaps, unbacked routes, unavailable retained endpoints, shared terminals on one component, duplicate display labels, absent retained placement and existing graph-validator messages. Deliberate unused pins and intentional shorts are not automatically repaired or treated as universally forbidden physics.
- Existing topology warning strings remain available verbatim in a separate detail tab; structured targets are built from authoritative objects, not recovered by parsing warning prose.

A route-backing error classification describes a misleading saved drawing. It is not a claim that a new solver check executed. Invalid projects that fail the existing strict loader are still refused; this review does not bypass corruption checks to manufacture a readable snapshot.

## Search and exports

Search is bounded literal matching, not regex, scripting or fuzzy electrical inference. All positive terms must match; `-word` excludes a literal. Quoted phrases and fields are supported:

- `kind:Terminal ref:R2`
- `kind:Finding code:unconnected-terminal`
- `net:Signal -tag:seated`
- `state:"Backed by common net"`

Known fields are `kind`, `severity`, `ref`, `name`, `family`, `state`, `net`, `tag`, and `code`. Input is limited to 400 characters and 24 terms. Unknown fields and incomplete quotes produce actionable messages while retaining the last successfully applied view. Type/category, findings-only, attention-only, relationship and deterministic sort controls compose explicitly; an empty filter result is not a pass claim.

Text/CSV export contains only the visible selection, not an implicit full-project assessment. Text reports disclose selected versus total row counts, active selection description and inspection limitations. CSV contains typed identity columns as well as readable labels, quotes multiline cells, doubles embedded quotes and neutralizes spreadsheet-formula-leading text. Exports are bounded to 12000 rows and four megacharacters, reject duplicate rows and refuse rows from another snapshot. Export is not project serialization, solver-netlist creation or owner-document adoption.

## Source-level performance choices

- Search/filter/sort uses one immutable prepared review snapshot, rather than rebuilding the topology on every keystroke.
- WPF literal search is debounced; inventory grids use row/column virtualization.
- Touching routes are indexed by actual terminal once during snapshot preparation, and route identities are indexed for route-row construction, avoiding repeated full scans in these projections.
- Navigation history is bounded to 64 selections; reselecting the current row does not append duplicates.

No benchmark was executed and no measured latency, allocation reduction or speedup is claimed. Snapshot preparation still reuses the existing strict copy/topology pipeline, including its own validation and copying costs.

## Independent line accounting

Relative to parent `be3fe14`, this continuation adds **3006 nonempty, non-comment C# lines**:

| Category | Added lines |
| --- | ---: |
| Implementation/UI | 1480 |
| Authored tests, shared fixture and registrations | 1526 |
| Total | 3006 |

These counts exclude this document, blank lines and comment-only lines. They include added lines in modified files and new authored C# files; they are not a claim of 3006 production-only lines or 3006 executable statements. No generated dataset or padding artifact is counted.

## Validation status

**Build: NotRun. Tests: NotRun. CI: NotRun.** No application execution, simulation, benchmark, `tools/static_checks.py` or runtime substitute was used. Source/member inspection, grammar-only C# parsing and whitespace checks do not establish compilation or runtime correctness.

Six authored suites are registered for later owner execution:

1. `CircuitReviewSnapshotTests`: inventory, retained facts, typed relationships, immutable snapshots and prescribed-value labeling.
2. `CircuitReviewQueryTests`: literal query grammar, field/negative/quoted filters, culture, budgets and deterministic ordering.
3. `CircuitReviewFindingTests`: navigable document conditions, visual/electrical distinction, explicit datum and original validator messages.
4. `CircuitReviewExportTests`: filtered scope, quoting, spreadsheet literals, exact snapshot membership, input/output limits and source isolation.
5. `CircuitReviewWorkspaceTests`: selection, filtering, Back/Forward, bounded branching history, atomic reload and visible reports.
6. `CircuitReviewBoundaryTests`: native/retained boundaries, unavailable native physical endpoints, Unicode/blank/duplicate labels, typed target contracts and persistence.

The historical owner result **31404 passed / 0 failed** belongs to `cde5326`, before this work and earlier UI continuations. It is not evidence for these new changes. WPF usability, compilation and runtime behavior remain for owner testing.
