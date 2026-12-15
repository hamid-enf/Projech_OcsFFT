# Existing analog model parameter and terminal editing

## Scope

This continuation adds optional input controls to the retained-part editor and a named-terminal tab to the existing main-project harness editor. It does not add constitutive laws, solvers, digital devices, protocols, converter support, simulation claims or manufacturer qualification. Direct selection/placement still uses retained defaults without opening these controls.

### Optional parameters

- The physical preview remains the first tab. The second tab exposes existing law coefficients with original keys, units, meanings, numerical limits and source labels. Complete JSON remains available in an explicitly advanced tab.
- Adapters cover retained primitives (except bench voltage drivers), instrumented device law inputs, bipolar/MOS/IGBT devices, potentiometers, transformers, legacy lamps/op amps, instrumentation, linear-pass/general analog ICs, charge pumps, optical couplers, mux/track-hold, thermoelectric/moving-coil/shunt/PV/cell/piezo/electrostatic models, and motor law/shaft-load inputs.
- This is not universal geometry editing. Existing switch and coupled-family constructions without an adapter retain their defaults and an explicit advanced-only message. Instrumented fixtures and motor bodies are not exposed as ordinary placed-device coefficients.
- SI entry accepts plain invariant numbers or a case-sensitive SI prefix, optionally followed by the original unit. Examples: `4.7k`, `100nF`, `2.5mA`. Decimal commas, expressions, embedded resistor spelling (`4k7`), unknown units and nonfinite values are refused rather than guessed.
- Applied numerical changes require a user-entered source/assumption. They are attributed as UserDefined. Unchanged coefficients retain their evidence. Older lamp/op-amp records have one shared block attribution; editing a coefficient replaces that block's attribution, not a fictional per-coefficient manufacturer record. Primitive series loss similarly uses the existing shared body evidence slot, disclosed in its field description.
- Coefficients carrying retained value/frequency validity metadata are read-only in this simple editor. Their original values remain usable. Explicit advanced editing is required to change them; existing `With` methods that do not preserve such metadata are never allowed to silently discard it here.
- Edits are staged on isolated serialized copies and strictly reopened. All local bounds are checked before mutation. Existing typed model constructors still enforce coupled constraints. Some coordinated edits can be refused because an intermediate typed model is invalid; this editor does not bypass the model's contract to make them succeed. The complete advanced record remains available for explicit whole-record changes.
- Pending numeric entries must be applied or reset before preview/export/placement. Applying a stale parameter view over a changed advanced record is refused; reload is explicit. Discarding pending entries on library selection/import requires confirmation.

### Named terminal wiring

- Choose a real retained terminal by reference, pin name and part name, then an existing main-graph net. Identity objects travel with the choices; labels are never split or parsed back into pins.
- Duplicate references and net names remain distinguishable by a displayed identity suffix. Dotted owners and `IN+` pin labels use `PinId.Owner`/`PinName`, not string splitting.
- Search, unconnected-only filtering and seat-aware filtering are available. Breadboard-seated terminals cannot be reassigned through this free-wire interface.
- Queue multiple choices, review changes, then apply one existing atomic harness transaction. Review reports authored routes affected by rewiring and deduplicates aggregate route-removal counts.
- The existing harness removes routes touching electrically changed terminals and preserves other routes. This tab does not draw routes, create nets, infer ground, equate package numbers or infer connectivity from crossing wires. Advanced net creation/merge/split and routing operations remain separate and explicit.
- A complete-document fingerprint refuses stale choices after another staged edit. Applying creates an existing undo/redo receipt; owner adoption still requires Adopt. Undo/redo, other harness operations and adoption request confirmation before discarding queued choices.

## New code accounting

Relative to parent `84d60aa`, the staged C# additions total **3037 nonempty, non-comment lines**:

| Category | Added lines |
| --- | ---: |
| Implementation and UI | 1533 |
| Authored test source and registrations | 1504 |
| Total | 3037 |

Count includes new C# files and added lines in modified C# files. It excludes documentation, blank lines and comment-only lines. These are additions, not a claim of 3037 net executable statements or 3037 production-only lines. No generated test matrix or data artifact is counted.

## Validation status

**Build: NotRun. Tests: NotRun. CI: NotRun.** No `tools/static_checks.py`, application execution, simulation, benchmark or runtime substitute was used. Grammar-only C# parsing and source/member/serialization inspection are not compilation or runtime proof.

Six authored suites are registered for later owner execution:

1. RetainedEngineeringNumberTests — SI prefixes, unit refusal, culture, finite numeric round trips.
2. RetainedParameterEditorTests — inventories, no-op evidence, bounds, transactions, typed edits, package/pin persistence.
3. RetainedParameterDraftTests — isolated text drafts, reset/filter/recovery, attribution, uncertainty, whole-model refusal.
4. RetainedParameterRestrictionTests — retained validity, passive loss evidence, motor/load independence, instrumented inventories.
5. FriendlyTerminalWiringTests — typed choices, stale documents, duplicated labels, encoded identities, batches, undo/redo and persistence.
6. FriendlyTerminalRouteTests — affected-route removal, unaffected geometry, cancelled assignments, deterministic review and real net counts.

No new pass count is claimed. Owner evidence of 31404 passed / 0 failed belongs to older `cde5326`, before both the unified library and this continuation. WPF layout/usability, compilation and runtime correctness still require owner execution. This document is not a release-readiness assertion.
