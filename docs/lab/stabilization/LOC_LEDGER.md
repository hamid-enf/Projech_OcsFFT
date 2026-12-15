# Stabilization source LOC ledger — inventory v1

Program base: `515363f9987a0bd87b98dd7ffd80875a560e75f8`. Previous UI/library continuations are not credited. Target: **3000 cumulative substantive changed/new source lines**, independent of release acceptance.

## S01 — analog test activation and honest skip accounting

Batch identified by the commit containing this ledger, parent program base above, commit subject `Restore analog coverage gates and establish release baseline [skip ci]`.

| File | Engineering purpose / requirement | Added substantive lines | Removed substantive lines | Paired modified lines | Net-new lines |
| --- | --- | ---: | ---: | ---: | ---: |
| `Lab/Analysis/PhysicalIc/IcPhysicalFamilyAtlas.cs` | Select analog functions before recipe construction, preserve default full atlas; WP-03 / REL-003 | 6 | 2 | 2 | 4 |
| `SelfTest/CircuitLabReleaseScopeTests.cs` | Authored selection/refusal/skip-report regressions; WP-03 / REL-003,005 | 48 | 0 | 0 | 48 |
| `SelfTest/IcCircuitPhysicalTests.cs` | Execute unchanged package assertions for all active-scope functions instead of whole-case exclusion; WP-03 / REL-003 | 5 | 2 | 2 | 3 |
| `SelfTest/SelfTestHost.cs` | Restore switched-power registration, activate scoped package test, expose separate skip counters, correct false master-run promise; WP-03 / REL-002,003,005 | 20 | 3 | 3 | 17 |
| Total | | **79** | **7** | **7** | **72** |

Conservative cumulative credited source volume: **79 / 3000** (72 net-new + 7 paired modifications). Meaningful removed lines are disclosed but not added again to the target. Infrastructure/production-facing coverage/host implementation: 26 added lines; regression test bodies/selection changes: 53 added lines. Neither category is executable verification.

Method: added/removed C# diff lines against the batch parent; exclude blank, comment-only, directive and brace-only/punctuation-only lines. Pair at most min(added, removed) per file as a coarse modification measure; do not claim exact semantic one-to-one mapping of every replacement. No formatting-only edits, generated source, vendor files, inventory CSV, API evidence or Markdown are credited. Future batches must recompute from actual diffs, not add previous file totals a second time.

Validation: **all authored/changed tests NotRun**. No compile, solver, benchmark or static-test battery executed. Grammar-only parsing and whitespace inspection are not test results. Source repair does not increase implementation acceptance or verified-runtime completion.
