# S27 — transactional authored wire-path editing

Independent baseline: `5f9492448ecc1dd5727b8b7295ed69cf5821b6a7`.

## User-facing integration

Existing authored-wire appearance/mode, append-bend, remove-last-bend and clear-controls actions now prepare private route-only document candidates and publish through the document journal. These operations can use document Undo/Redo rather than silently mutating the live map. Append clicks capture one perspective frame, validate viewport membership, and project onto the explicit authored-height plane.

A narrow route-presentation permission lets the publication callback replace the route map without recreating the live graph or instrument objects, clearing charts, or losing runtime-only scope/protection state through project serialization. Full serialized readback is still checked by the existing publisher; a failed or partial adoption is not accepted merely because the callback returned. Camera restoration and selected-route refresh remain in the host.

## Core editing APIs

- Immutable append/insert/replace/remove/clear/translate/reverse-controls/appearance/mode instructions with index, point-count and workspace limits. Reverse-controls deliberately does not swap terminal identities.
- Frozen single-route drafts and bounded all-or-nothing route-selection drafts with full-document stale preconditions, not only selected-route equality.
- Private multi-instruction sessions with local Undo/Redo, explicit review, cancellation and terminal preparation/refusal. Rejected instructions revoke release permission without erasing the drawable last preview or discarding a valid private redo branch.
- Frozen-plane control-drag sessions with absolute pointer sampling, threshold handling and invalid-final-sample revocation.
- Nearest interior-control and explicit-polyline leg picking, including deterministic suggested indices and explicit ambiguity. Picking does not infer electrical junctions. Non-polyline leg insertion requires deliberate conversion; no implicit renderer baking.
- Control-polygon evidence for duplicate legs, repeated vertices, outside-workspace points and geometric distances. Reports explicitly disclaim cable/conductor length, tension, radius and clearance certification.
- Invariant-culture appearance parsing with explicit millimetre-to-metre conversion, nonzero alpha and declared routing-mode validation.

The multi-instruction session, group edit, nearest-pick and control-drag APIs are Core building blocks with authored regression coverage; this increment does **not** claim new WPF handles, multi-selection controls or a complete interactive multi-step editor for them. The integrated UI actions are the existing four action groups described above.

## Independent source accounting

Run `python tools/count_wire_path.py`. It compares changed/new C# source to the baseline above and excludes blank, comment-only and brace-only additions. It does not recount S26.

- **3140 useful additions**: **607 production**, **2533 regression**.
- **60 useful removals**, across **43 C# files**.
- Raw source: 4113 additions / 76 removals.
- **29 new regression suites** registered; inventory grows from 493 to 522 registrations.
- Per-file accounting is stored in `WIRE_PATH_LOC.json`.

## Validation actually performed

- Tree-sitter parsed all 43 changed/new C# files without grammar errors. This is syntax validation, **not** C# type checking or compilation.
- New suite registration/source mappings checked against the case inventory.
- Accounting threshold and production/regression subtotals checked.
- `git diff --check` passed.

No `dotnet`, `csc`, `mcs` or `msbuild` is available in this workspace. No C# build, self-test execution, WPF interaction or runtime acceptance was performed. All 29 suites are **authored/registered, not passed**. Existing and new source require compiler and runtime validation before release. No simulation-engine implementation changes, solver acceptance claim, defect-closure claim or release-candidate promotion is included.
