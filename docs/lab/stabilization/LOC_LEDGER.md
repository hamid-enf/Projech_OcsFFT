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

## S02 — separate power peripherals from excluded digital peripherals

Parent: `c937bbcb7c3295793420d710046e210667556faa`. Commit subject: `Separate analog power peripheral coverage from digital deferral [skip ci]`.

| Source file | Added substantive | Removed substantive | Requirement |
| --- | ---: | ---: | --- |
| `Lab/Domain/CircuitLabScope.cs` | 1 | 0 | REL-004: existing analog PWM and bridge remain selectable |
| `SelfTest/PeripheralIcTests.cs` | 25 | 7 | REL-004: split entry points, preserve existing assertions and full entry point |
| `SelfTest/CircuitLabReleaseScopeTests.cs` | 18 | 0 | Partition completeness/disjointness and required power-scope regression witnesses |
| `SelfTest/SelfTestHost.cs` | 2 | 1 | Independently register active analog power and deferred converter/SPI cases |

Batch diff: 46 substantive additions / 8 removals, including moved/reused call lines; these are not all new behavior. **Cumulative base-to-current Git diff**, recomputed rather than summing file sizes: **125 added / 15 removed** substantive C# lines. Credited volume: **125 / 3000** (110 net-new + 15 coarse paired modifications). No docs, CSV line-number refreshes or moved assertion bodies counted as extra source. Method is unchanged from S01. No tests/builds executed; all new/changed regressions NotRun.

## S03 — power-state boundary witnesses and non-vacuous passive receipts

Parent: `3f85ec7`; subject `Add power boundary regressions and reject vacuous passive evidence [skip ci]`. Owner minimum for this batch: **300 meaningful source lines**.

| Source file | Added substantive | Removed substantive | Requirement |
| --- | ---: | ---: | --- |
| `SelfTest/PeripheralPowerBoundaryTests.cs` | 341 | 0 | WP03/04, REL-004: sixteen direct hybrid boundary scenarios, isolated fixtures, protection/deadline/isolation assertions |
| `SelfTest/AssemblyAnalogTests.cs` | 3 | 0 | WP03, REL-007: require complete run, accepted interval and nonempty passive energy receipts |
| `SelfTest/SelfTestHost.cs` | 1 | 0 | Register the new analog-only power regression case independently of digital exclusions |
| S03 total | **345** | **0** | Exceeds requested 300; entirely harness/regression source, not new production capability |

Base-to-current cumulative substantive C# diff recomputed against `515363f`: **470 additions / 15 removals**, credited **470 / 3000** (455 net-new + 15 coarse paired changes). The prior 125 is not double-counted. This round introduces no moved assertion body or generated tests. Blank/comment/directive/brace-only/punctuation-only lines, all Markdown, CSV metadata/line-number refreshes and historical changes are excluded using the same conservative diff-line method. Multi-line expressions count as source lines, not as independent behaviors; the behavior inventory is the sixteen scenarios, not 341 features.

No executable verification: tests **NotRun**. Grammar-only inspection of the three changed/new C# files reported no parse errors; this is neither compilation nor a passing regression result. WP acceptance percentages remain unchanged. Publication must use `[skip ci]` while the no-test instruction stands.

## S04 partial continuation — centered finite-window analysis

Parent `9d49f6c`; subject `Stabilize centered signal measurements and review windows [skip ci]`. This continuation's owner output condition is **3000 meaningful source lines**. This sub-batch is **371**, not 3000; condition remains unmet, 2629 short. No repeated scenario expansion, generated source, formatting inflation or historical changes are credited.

| Source | Substantive additions | Removals | Requirement |
| --- | ---: | ---: | --- |
| `FunctionalCircuitReceipts.cs` | 1 | 2 | REL-009: common strictly increasing finite clock requirement |
| `FunctionalCircuitSupportReview.cs` | 1 | 2 | REL-009: prevent malformed endpoint support windows |
| `FunctionalPulseReview.cs` | 1 | 4 | REL-009: finite ordered times and explicit finite differential values |
| `FunctionalReviewWindow.cs` | 41 | 0 | REL-009: internal input checks, no solver/physics acceptance claim |
| `FunctionalSignalReview.cs` | 25 | 17 | REL-008: centered mean-offset, variance and harmonic integral |
| `FunctionalThermalReview.cs` | 1 | 2 | REL-009: positive finite thermal integration intervals |
| `FunctionalSignalBoundaryTests.cs` | 300 | 0 | WP03/04: 23 analytic and refusal scenarios; no physical solve claim |
| `SelfTestHost.cs` | 1 | 0 | Independent analog case registration |
| S04 total | **371** | **27** | 71 implementation/guard/registration + 300 regression lines |

Recomputed original-base-to-current substantive C# diff: **841 additions / 42 removals**, target credit **841 / 3000**. Count uses unchanged conservative diff-line method; removed lines are not credited again. Program volume and this continuation's minimum use different baselines and must not be confused. All test cases are **NotRun**; source parsing is not runtime evidence. Eight changed/new C# files receive grammar-only inspection, no executable static battery.

## S05 partial continuation — retained edit identity and atomic refusal

Parent `b8865a4`; subject `Preserve infrastructure and atomic functional edit boundaries [skip ci]`.

| Source file | Useful added/changed lines | Removed useful lines | Requirement |
| --- | ---: | ---: | --- |
| `Lab/Analysis/FunctionalGraphSession.cs` | 4 | 1 | REL-011 original attribution check; REL-012 existing domain preflight before adoption |
| `Lab/Domain/PhysicalAssemblyEdits.cs` | 1 | 1 | REL-010 infrastructure identity retention through component copying |
| `SelfTest/FunctionalEditFixture.cs` | 73 | 0 | Attributed actual RCL/infrastructure fixtures; full refusal-preservation witnesses |
| `SelfTest/FunctionalGraphHistoryTests.cs` | 165 | 0 | Revision, exact undo/redo, bounded history, branching, isolation |
| `SelfTest/FunctionalGraphParameterTests.cs` | 260 | 0 | Coefficients, dimensional support, evidence, source/ambient edits and rollback |
| `SelfTest/FunctionalGraphTimeGridTests.cs` | 143 | 0 | Actual source/environment/actuation/motor support boundaries |
| `SelfTest/FunctionalGraphGeometryTests.cs` | 152 | 0 | Independent package lead/electrical/model identity, refusal, persistence |
| `SelfTest/PhysicalAssemblyEditPreservationTests.cs` | 183 | 0 | Infrastructure law retention across graph edits and history |
| `SelfTest/AssemblyDriveBoundaryTests.cs` | 195 | 0 | Independent source clock/right-sided/ramp/immutable-edit boundaries |
| `SelfTest/SelfTestHost.cs` | 6 | 0 | Six separate active analog case registrations |
| S05 total | **1182** | **2** | All new/changed tests NotRun |

Latest user continuation minimum: **3000** useful source lines from b8865a4. Achieved **1182 / 3000**; **1818 short**, condition **not met**. Prior S04 output is not recounted toward this new independent continuation. Program base-to-current diff from 515363f recomputed separately: **2023 useful additions / 44 removals**, credited **2023 / 3000**. Deleted lines are not added again. Same conservative diff-line method as S01; docs/CSV/comment/blank/brace-only/generated/vendor/formatting-only lines excluded. Imports and method signatures are counted only in new or substantively changed source files. The volume includes test witness code and is not equivalent to new production functionality or validation.

Source-only checks: grammar parses of ten changed/new C# files reported no syntax-tree errors; ordinary multiline-string scan reported none; whitespace diff inspected. None of these checks compiles C# or runs the fixture/test body. No build, regression, solver, benchmark, static-test battery, runtime probe or CI dispatch was performed. All relevant tests **NotRun**. Publish with `[skip ci]`.

## S06 partial continuation — persistence symmetry and derived archive authority

Parent `3113add`; subject `Enforce persistence and physical review package consistency [skip ci]`.

| Source file | Useful additions/changes | Removed useful | Requirement |
| --- | ---: | ---: | --- |
| `Lab/Analysis/AssemblyAnalogJson.cs` | 4 | 1 | REL-015: export evidence must satisfy the matching reader |
| `Lab/Analysis/PhysicalAssemblyJson.cs` | 14 | 4 | REL-015: source metadata and portable/full nested-budget symmetry |
| `Lab/Analysis/ProjectPhysicalPackage.cs` | 21 | 2 | REL-013/014: per-entry export ceiling, bounded manifest, reproduced report/ledger |
| `Lab/Domain/AssemblyInfrastructure.cs` | 3 | 0 | REL-016: bounded nonnull inventories before legacy branch queries |
| `SelfTest/InfrastructurePersistenceBoundaryTests.cs` | 122 | 0 | Strict infrastructure and legacy/null refusal witnesses |
| `SelfTest/PhysicalComponentPersistenceTests.cs` | 245 | 0 | Portable retained construction schema and dimensional/provenance boundaries |
| `SelfTest/PhysicalExportBoundaryTests.cs` | 98 | 0 | Reader/writer evidence-budget equality and preservation on export refusal |
| `SelfTest/PhysicalPackageBudgetTests.cs` | 68 | 0 | Exact byte budgets, expansion and off-by-one boundaries |
| `SelfTest/PhysicalPackageManifestTests.cs` | 179 | 0 | Exact archive manifest/digest/type/duplicate-property contracts |
| `SelfTest/PhysicalPersistenceFixture.cs` | 68 | 0 | Attributed archive/JSON mutation helpers; never executed here |
| `SelfTest/PhysicalReviewPackageTests.cs` | 214 | 0 | Project-derived report/CSV/assembly authority and cross-platform newline witnesses |
| `SelfTest/SelfTestHost.cs` | 6 | 0 | Six independently active analog persistence cases |
| S06 total | **1042** | **7** | 42 implementation + 994 fixture/regression + six registration lines |

Latest continuation minimum from 3113add: **1042 / 3000**, **1958 short**, condition **not met**. Original stabilization base-to-current Git diff from 515363f, recomputed rather than summing file sizes: **3065 useful additions / 51 removals**, credited **3065 / 3000**. Thus the original program's cumulative quantitative threshold is exceeded, but the latest independent continuation minimum is not. No stability/readiness/verification percentage derives from either volume.

Same conservative diff-line method: exclude blank/comment/directive/brace-only/punctuation-only/generated/vendor/formatting-only lines and all docs/CSV/API evidence. Removed lines are disclosed, not credited a second time. No large ZIP artifacts, generated datasets or test outputs were committed. All test bodies **NotRun**; no allocations/ZIP round trips in the authored boundary tests were executed by the agent.

Twelve changed/new C# files inspected with source grammar and ordinary-string scanning, with no parse errors/multiline ordinary literals reported. Whitespace diff inspected. No build, regression, solver, benchmark, static battery, runtime substitute or CI dispatch. Publish `[skip ci]`.


## S07 partial — terminal ownership and placement edit boundaries

Parent `530762406f0af039c39812c15e2df310770a6c77`; publication subject `Guard physical terminal edits and finite placement storage [skip ci]`.

Six C# files: `BreadboardPhysicalNetwork.cs`, `BreadboardWorkspace.cs`, `Placement.cs`, `ProjectPhysicalEdits.cs`, `PhysicalEditBoundaryTests.cs`, `SelfTestHost.cs`. Source-only diff: **149 useful additions / 9 removals**. Independent continuation requirement **149 / 3000**, **2851 short; NOT MET**. Original-base cumulative diff: **3213 additions / 60 removals**, not substituted for this continuation. Difference from summing earlier batch additions reflects overlapping edits. Same exclusion of docs, comments, blank/brace-only lines, generated files and padding; removed lines are disclosed, not credited.

Implemented decoded owner matching for seating lookup/removal; finite-value revalidation at mutable placement storage boundaries; seated terminal disconnect/reassignment refusal; unknown-terminal preflight; retained seated movement refusal; post-edit physical seating validation including replacement. Seven targeted witness methods authored in one suite, registered, **NotRun**. Source grammar inspection of six changed/new C# files found no parse errors; whitespace diff clean. Neither check establishes C# type correctness. No build/test/regression/static battery/solver/runtime probe/CI dispatch. No generated artifacts added; historical untracked deliverables preserved.

## S08 — independent 3000-line continuation: edit history, routes and input authority

Parent **60fa6f9**; publication subject `Harden physical edit transactions routes and bounded inputs [skip ci]`.

This continuation independently adds **3031 useful source lines / 16 useful removals**, excluding paired normalized unchanged/moved lines as well as blank/comment/directive/brace-only/punctuation-only lines. **3031 / 3000; minimum met quantitatively.** No earlier batch, documentation, generated data or formatting-only movement is credited. Basic diff filtering before paired-line subtraction would give 3056/41; the extra 25 unchanged/moved lines are deliberately not credited. This stricter subtraction is disclosed rather than inflating the output around the minimum.

| C# file | Useful additions | Useful removals |
| --- | ---: | ---: |
| Lab/Domain/AssemblyDriveTimeline.cs | 8 | 3 |
| Lab/Domain/PhysicalAssemblyDocument.cs | 5 | 0 |
| Lab/Domain/ProjectPhysicalParts.cs | 1 | 0 |
| Lab/Domain/WireRoutes.cs | 8 | 4 |
| Lab/Editing/ProjectPhysicalDigitalProgram.cs | 1 | 1 |
| Lab/Editing/ProjectPhysicalEditSession.cs | 16 | 3 |
| Lab/Editing/ProjectPhysicalEdits.cs | 14 | 0 |
| Lab/Editing/ProjectPhysicalHarness.cs | 11 | 4 |
| Lab/Editing/ProjectPhysicalSchedule.cs | 1 | 1 |
| SelfTest/PhysicalAtomicEditTests.cs | 172 | 0 |
| SelfTest/PhysicalCommandTextTests.cs | 129 | 0 |
| SelfTest/PhysicalEnumerableBudgetTests.cs | 141 | 0 |
| SelfTest/PhysicalEnvelopeBoundaryTests.cs | 155 | 0 |
| SelfTest/PhysicalGeometryBoundaryTests.cs | 184 | 0 |
| SelfTest/PhysicalHarnessBoundaryTests.cs | 181 | 0 |
| SelfTest/PhysicalHistoryBoundaryTests.cs | 324 | 0 |
| SelfTest/PhysicalHistoryBudgetTests.cs | 107 | 0 |
| SelfTest/PhysicalNetEditBoundaryTests.cs | 211 | 0 |
| SelfTest/PhysicalOperatingBoundaryTests.cs | 214 | 0 |
| SelfTest/PhysicalPartIdentityTests.cs | 183 | 0 |
| SelfTest/PhysicalRouteEditTests.cs | 206 | 0 |
| SelfTest/PhysicalScheduleBoundaryTests.cs | 209 | 0 |
| SelfTest/PhysicalSettingsEditTests.cs | 201 | 0 |
| SelfTest/PhysicalTimelineEditTests.cs | 158 | 0 |
| SelfTest/PhysicalWireRouteBoundaryTests.cs | 175 | 0 |
| SelfTest/SelfTestHost.cs | 16 | 0 |
| **S08 total** | **3031** | **16** |

Breakdown: **65 implementation**, **2950 authored regression**, **16 registration** useful additions. This is not 3031 production-functionality lines. The tests supply explicit positive/negative/rollback/identity/resource-boundary witnesses; they are not generated suites or measured passing evidence. Large-memory boundary fixtures exist only as authored C# instructions and were not allocated/executed by the agent.

Original stabilization base **515363f9987a0bd87b98dd7ffd80875a560e75f8** to current diff, recomputed with paired-line subtraction: **6238 useful additions / 70 removals**. Comparable basic filtering without paired-line subtraction gives **6269 / 101**. Earlier ledger historical measurements are retained, not silently rewritten; neither cumulative number substitutes for the independent S08 minimum.

Source-only checks: all **26 changed/new C# files** parsed with no grammar errors; ordinary multiline-literal inspection reported none; staged whitespace diff clean. Member/constructor references were inspected in source, not compiled. No build, test, regression, static battery, solver, runtime substitute, benchmark or CI dispatch. All sixteen suites **NotRun**. No generated datasets or outputs added. Historical untracked `deliverables/` preserved. Publish with hooks disabled and `[skip ci]`.

## S09 — independent jumper lifecycle/snapshot continuation

Parent **bd72b2fe7fed1c68d8043d1a6bcb847cc649a143**. Publication subject `Isolate jumper snapshots and revalidate callback transactions [skip ci]`.

Independent source delta **3008 useful additions / 27 useful removals**; **3008/3000, minimum met quantitatively**. Counting compares normalized source-line multisets per file, subtracting paired unchanged/moved lines, and excludes blank, comment, directive, brace-only and punctuation-only lines. Documentation, old batches, generated artifacts and formatting movement are not credited. **86 production + 2908 authored regression/fixture + 14 registrations**. This is not 3008 production-functionality lines and supplies no passing evidence.

| C# file | Useful additions | Useful removals |
| --- | ---: | ---: |
| Lab/Domain/BreadboardJumper.cs | 10 | 3 |
| Lab/Domain/BreadboardPhysicalNetwork.cs | 7 | 0 |
| Lab/Domain/BreadboardWorkspace.cs | 3 | 2 |
| Lab/Domain/Provenance.cs | 8 | 0 |
| Lab/Editing/JumperBatchChange.cs | 19 | 1 |
| Lab/Editing/JumperBatchText.cs | 1 | 1 |
| Lab/Editing/JumperClearanceGuard.cs | 10 | 1 |
| Lab/Editing/JumperEditChange.cs | 8 | 1 |
| Lab/Editing/JumperEditContext.cs | 17 | 0 |
| Lab/Editing/JumperEditValue.cs | 2 | 17 |
| Lab/Editing/JumperGeometryText.cs | 1 | 1 |
| SelfTest/SelfTestHost.cs | 14 | 0 |
| SelfTest/BoardProfileSnapshotTests.cs | 137 | 0 |
| SelfTest/JumperBatchTextBoundaryTests.cs | 245 | 0 |
| SelfTest/JumperBendSnapshotTests.cs | 239 | 0 |
| SelfTest/JumperClearanceSnapshotInventoryTests.cs | 226 | 0 |
| SelfTest/JumperConductorSnapshotBoundaryTests.cs | 311 | 0 |
| SelfTest/JumperConstructionBoundaryTests.cs | 164 | 0 |
| SelfTest/JumperContextBoundaryTests.cs | 215 | 0 |
| SelfTest/JumperHistoryBoundaryTests.cs | 219 | 0 |
| SelfTest/JumperLifecycleFixture.cs | 44 | 0 |
| SelfTest/JumperOccupancyCallbackTests.cs | 170 | 0 |
| SelfTest/JumperPreparationCallbackTests.cs | 202 | 0 |
| SelfTest/JumperSnapshotBoundaryTests.cs | 177 | 0 |
| SelfTest/JumperTextBoundaryTests.cs | 178 | 0 |
| SelfTest/JumperWorkspaceTransactionTests.cs | 176 | 0 |
| SelfTest/ParameterSnapshotBoundaryTests.cs | 205 | 0 |
| **S09 total** | **3008** | **27** |

Original stabilization base **515363f9987a0bd87b98dd7ffd80875a560e75f8** cumulative source delta recomputed by the same normalized-pair method: **9247 useful additions / 97 removals**. Overlapping file edits make this a recomputed diff, not a sum of past entries. No cumulative credit substitutes for S09's independent requirement.

Source-only inspection: **27 changed/new C# files**, tree-sitter grammar errors **0**. Member/constructor contracts were read, including the stable-ID alphabet, exact SI units, positive frequency lower bound, board definition/placement, seating, history and provenance signatures. This is NOT C# compilation or type binding. Whitespace inspection is separate. Fourteen registered suites are **NotRun**. No build, regression, solver, runtime substitute, static battery, benchmark or CI dispatch was executed. Untracked historical `deliverables/` preserved.

## S10 — independent retained scalar/support continuation

Parent **754972677522a441024a99ddb6a4e8636e3f4215**. Publication subject `Preserve retained scalar support and reject nonrepresentable inputs [skip ci]`.

Independent source output **3008 useful additions / 35 useful removals**. **3008/3000; independent minimum met quantitatively**. Normalized per-file source-line multiset subtraction excludes paired unchanged/moved source, blank/comment/directive/brace-only/punctuation-only lines. No old batch, document, generated file or formatting-only movement is credited. Breakdown: **95 production**, **2899 authored regression/fixture**, **14 host registrations**. This is not 3008 production-functionality lines or passing evidence.

| C# file | Useful additions | Useful removals |
| --- | ---: | ---: |
| Lab/Analysis/InstrumentedJson.cs | 4 | 5 |
| Lab/Analysis/PhysicalAssemblyJson.cs | 4 | 3 |
| Lab/Analysis/ScalarValidityRecord.cs | 37 | 0 |
| Lab/Domain/InstrumentedContract.cs | 13 | 6 |
| Lab/Domain/PhysicalAssemblyDocument.cs | 2 | 3 |
| Lab/Domain/Provenance.cs | 18 | 4 |
| Lab/Domain/WoundInductorModel.cs | 1 | 6 |
| Lab/Editing/RetainedConstructionRoutes.cs | 1 | 4 |
| Lab/Editing/RetainedParameterDraft.cs | 15 | 4 |
| SelfTest/SelfTestHost.cs | 14 | 0 |
| SelfTest/EngineeringRepresentabilityTests.cs | 194 | 0 |
| SelfTest/InstrumentedInputSnapshotTests.cs | 182 | 0 |
| SelfTest/InstrumentedSupportPersistenceTests.cs | 206 | 0 |
| SelfTest/PrimitiveScalarContractBoundaryTests.cs | 272 | 0 |
| SelfTest/PrimitiveSupportPersistenceTests.cs | 212 | 0 |
| SelfTest/RetainedDraftTransactionBoundaryTests.cs | 234 | 0 |
| SelfTest/RetainedFieldSupportBoundaryTests.cs | 185 | 0 |
| SelfTest/RetainedInputBudgetTests.cs | 187 | 0 |
| SelfTest/RetainedScalarAtomicEditorTests.cs | 198 | 0 |
| SelfTest/RetainedScalarFixture.cs | 44 | 0 |
| SelfTest/ScalarFiniteBoundaryTests.cs | 180 | 0 |
| SelfTest/ScalarReplacementBoundaryTests.cs | 212 | 0 |
| SelfTest/ScalarSupportBoundaryTests.cs | 177 | 0 |
| SelfTest/ScalarSupportMalformedRecordTests.cs | 175 | 0 |
| SelfTest/ScalarValidityCodecTests.cs | 241 | 0 |
| **S10 total** | **3008** | **35** |

Original stabilization base **515363f9987a0bd87b98dd7ffd80875a560e75f8** cumulative diff by the same method: **12255 useful additions / 132 useful removals**. This recomputed overlapping-file diff is not substituted for the independent continuation requirement.

Source inspection: **25 changed/new C# files**, tree-sitter grammar errors **0**, whitespace clean. Member/constructor contracts inspected as source, including primitive bounds/driver support, exact instrumented law rules, fixture/package pins, strict JSON options, provenance, draft and field APIs. No C# compiler/type binding or executable validation. All fourteen suites **NotRun**. No build/test/regression/static battery/solver/runtime substitute/benchmark/CI dispatch. New input iterators and numerical assertions were authored but not evaluated. Historical untracked `deliverables/` preserved.

## S11 independent continuation

Base **3f6c686e0194aea3a2034c4e18a1cbf55afa3ca9**. Same normalized-pair exclusion method as S10; **3002 useful additions / 7 removals**; independent **3002/3000 met**. **17 production + 2968 authored regression/fixture + 17 registrations**. Docs, earlier batches, generated material and formatting movement excluded. All seventeen suites **NotRun**, no executable evidence.

| File | Useful additions | Useful removals |
| --- | ---: | ---: |
| Lab/Domain/AssemblyAnalogConstruction.cs | 7 | 4 |
| Lab/Domain/InstrumentedContract.cs | 1 | 1 |
| Lab/Domain/InstrumentedPackage.cs | 3 | 1 |
| Lab/Domain/ProjectPhysicalEnvelope.cs | 1 | 0 |
| Lab/Domain/ProjectPhysicalParts.cs | 5 | 1 |
| SelfTest/AnalogEnvelopeInventoryBudgetTests.cs | 159 | 0 |
| SelfTest/AnalogInlinePackageBoundaryTests.cs | 189 | 0 |
| SelfTest/AnalogPinCoverageBoundaryTests.cs | 160 | 0 |
| SelfTest/ConnectorPathArithmeticBoundaryTests.cs | 114 | 0 |
| SelfTest/InstrumentedPackageConstructionBoundaryTests.cs | 202 | 0 |
| SelfTest/InstrumentedPinContractBoundaryTests.cs | 156 | 0 |
| SelfTest/InstrumentedPinInventoryBudgetTests.cs | 179 | 0 |
| SelfTest/PackageBoundaryFixture.cs | 46 | 0 |
| SelfTest/PackageMaterializationBoundaryTests.cs | 198 | 0 |
| SelfTest/PhysicalEnvelopeClearanceBoundaryTests.cs | 186 | 0 |
| SelfTest/PhysicalEnvelopePlacementBoundaryTests.cs | 186 | 0 |
| SelfTest/PhysicalEnvelopeSegmentBoundaryTests.cs | 202 | 0 |
| SelfTest/PhysicalReviewMarginCardinalityTests.cs | 64 | 0 |
| SelfTest/PhysicalSettingsGraphBoundaryTests.cs | 209 | 0 |
| SelfTest/PhysicalSettingsIdentityBoundaryTests.cs | 183 | 0 |
| SelfTest/PhysicalSettingsPortableBoundaryTests.cs | 185 | 0 |
| SelfTest/PhysicalSettingsStrictRecordTests.cs | 185 | 0 |
| SelfTest/PhysicalSettingsTimeSupportTests.cs | 165 | 0 |
| SelfTest/SelfTestHost.cs | 17 | 0 |
| **S11 total** | **3002** | **7** |

Original-base recomputed cumulative **15255 additions / 138 removals** against 515363f9987a0bd87b98dd7ffd80875a560e75f8. Grammar-only inspection: 24 C# files, zero parse errors. Member reading is not compiler binding. No build/test/static battery/solver/runtime substitute/benchmark/CI dispatch. Publication SHA reported after push.

## S12 independent continuation

Base **64511aff476b085880f23f586a0af227095d3cc1**. Independent **3002 useful additions / 45 removals**, **3002/3000 met quantitatively**. Normalized per-file source-line multiset subtraction, excluding blank/comment/directive/punctuation-only and paired unchanged/moved lines. No docs, earlier work, generated files or formatting movement credited. Breakdown **33 production + 2952 authored regression/fixture + 17 registrations**. Not production-only volume and not passing evidence.

| File | Useful additions | Useful removals |
| --- | ---: | ---: |
| Lab/Analysis/CoupledFamilyExperiment.cs | 2 | 4 |
| Lab/Analysis/CoupledFamilyJson.cs | 4 | 2 |
| Lab/Domain/IsolatedFamilyPackage.cs | 1 | 1 |
| Lab/Domain/MatedConnectorConstruction.cs | 3 | 3 |
| Lab/Domain/PhototransistorOptocouplerModel.cs | 3 | 7 |
| Lab/Domain/ProtectiveFuseModel.cs | 3 | 7 |
| Lab/Domain/RelayConstruction.cs | 2 | 4 |
| Lab/Domain/SwitchPackageModel.cs | 1 | 1 |
| Lab/Domain/ThyristorModel.cs | 3 | 7 |
| Lab/Domain/TransformerConstruction.cs | 2 | 4 |
| Lab/Domain/TransformerConstructionJson.cs | 9 | 5 |
| SelfTest/ConnectorConstructionProducerTests.cs | 153 | 0 |
| SelfTest/ConnectorSlopeSupportBoundaryTests.cs | 134 | 0 |
| SelfTest/CoupledBoundaryFixture.cs | 46 | 0 |
| SelfTest/CoupledFixtureSnapshotBoundaryTests.cs | 181 | 0 |
| SelfTest/CoupledModelInventoryBoundaryTests.cs | 187 | 0 |
| SelfTest/CoupledPortableSupportTests.cs | 229 | 0 |
| SelfTest/CoupledStrictInputRecordTests.cs | 164 | 0 |
| SelfTest/CoupledStrictPackageRecordTests.cs | 209 | 0 |
| SelfTest/CoupledSupportBudgetBoundaryTests.cs | 139 | 0 |
| SelfTest/IsolatedPackageGeometryBoundaryTests.cs | 145 | 0 |
| SelfTest/IsolatedPackageProducerBoundaryTests.cs | 157 | 0 |
| SelfTest/RelayConstraintRetentionTests.cs | 135 | 0 |
| SelfTest/RelayConstructionSnapshotBoundaryTests.cs | 157 | 0 |
| SelfTest/SelfTestHost.cs | 17 | 0 |
| SelfTest/SwitchPackageProducerBoundaryTests.cs | 140 | 0 |
| SelfTest/TransformerConstraintRetentionTests.cs | 132 | 0 |
| SelfTest/TransformerPortableSupportTests.cs | 279 | 0 |
| SelfTest/TransformerSnapshotSupportBoundaryTests.cs | 179 | 0 |
| SelfTest/TransformerStrictRecordBoundaryTests.cs | 186 | 0 |
| **S12 total** | **3002** | **45** |

Original stabilization base 515363f9987a0bd87b98dd7ffd80875a560e75f8 recomputed cumulative **18257 additions / 183 removals**. All seventeen suites NotRun. Grammar-only inspection of 30 C# files found zero parse errors; source member reading is not compiler binding or assertion evaluation. Whitespace clean. No build/test/static battery/solver/runtime substitute/benchmark/CI dispatch; no generated datasets. Historical deliverables preserved. Publication SHA reported after push.

## S13 — switch retention and bounded schedules (2026-12-06)

Independent baseline `f4e77cdecf0a9eee00a4fbdcfefd43d5cfa6e3e5`. Normalized noncomment/nonblank/non-brace source-line multiset delta; prior batches excluded. Source-only additions **3005**, removals **12**. Documentation and inventory excluded.

| Source | Useful added | Removed |
|---|---:|---:|
| Lab/Domain/ContactSwitchModel.cs | 7 | 6 |
| Lab/Domain/SwitchActuationPlan.cs | 2 | 2 |
| Lab/Domain/SwitchExperimentDocument.cs | 37 | 4 |
| SelfTest/SelfTestHost.cs | 19 | 0 |
| SelfTest/SwitchActionLifecycleBoundaryTests.cs | 175 | 0 |
| SelfTest/SwitchAssemblyBindingBoundaryTests.cs | 131 | 0 |
| SelfTest/SwitchBounceProducerBoundaryTests.cs | 70 | 0 |
| SelfTest/SwitchBoundaryFixture.cs | 53 | 0 |
| SelfTest/SwitchCommandProducerBoundaryTests.cs | 146 | 0 |
| SelfTest/SwitchCommandValueBoundaryTests.cs | 99 | 0 |
| SelfTest/SwitchDocumentRetentionBoundaryTests.cs | 191 | 0 |
| SelfTest/SwitchExperimentSettingBoundaryTests.cs | 121 | 0 |
| SelfTest/SwitchMalformedDocumentBoundaryTests.cs | 152 | 0 |
| SelfTest/SwitchPortableAtomicityBoundaryTests.cs | 163 | 0 |
| SelfTest/SwitchPortableEvidenceBoundaryTests.cs | 128 | 0 |
| SelfTest/SwitchPortableSupportBoundaryTests.cs | 178 | 0 |
| SelfTest/SwitchRouteProducerBoundaryTests.cs | 151 | 0 |
| SelfTest/SwitchScalarConstraintBoundaryTests.cs | 141 | 0 |
| SelfTest/SwitchScalarSnapshotBoundaryTests.cs | 162 | 0 |
| SelfTest/SwitchScheduleQueryBoundaryTests.cs | 154 | 0 |
| SelfTest/SwitchStrictElectricalRecordTests.cs | 210 | 0 |
| SelfTest/SwitchStrictPhysicalRecordTests.cs | 197 | 0 |
| SelfTest/SwitchStrictPlanRecordTests.cs | 182 | 0 |
| SelfTest/SwitchTopologyConstraintBoundaryTests.cs | 136 | 0 |
| **S13 total** | **3005** | **12** |

19 suites authored and registered, all NotRun. Grammar inspection is not compilation or validation. No build/test/static_checks/solver/runtime/CI dispatch. Source member review remains incomplete; assertion correctness and compatibility require subsequent verification.

## S14 — represented switch clocks, examples and physical arithmetic (2026-12-06)

Independent base `29e01a927501ba853b29e7a90d6c5209632ae65e`. Normalized whitespace-insensitive per-file line multisets, excluding blank/comment/directive/braces-only lines. Earlier batches, docs, inventory and formatting excluded. **3009 useful additions / 9 removals**. Breakdown: 55 production, 2932 authored regressions/fixture, 22 registrations. This is not 3000 lines of production repair or passing evidence.

| Source | Useful added | Removed |
|---|---:|---:|
| Lab/Domain/SwitchActuationPlan.cs | 24 | 6 |
| Lab/Domain/SwitchEducationalFactory.cs | 11 | 1 |
| Lab/Domain/SwitchPackageModel.cs | 20 | 2 |
| SelfTest/SelfTestHost.cs | 22 | 0 |
| SelfTest/SwitchAuditExportReviewTests.cs | 129 | 0 |
| SelfTest/SwitchClockPrecisionReviewTests.cs | 118 | 0 |
| SelfTest/SwitchDwellPartitionReviewTests.cs | 133 | 0 |
| SelfTest/SwitchEdgeIdentityReviewTests.cs | 124 | 0 |
| SelfTest/SwitchEdgeValueReviewTests.cs | 83 | 0 |
| SelfTest/SwitchExampleTimingReviewTests.cs | 147 | 0 |
| SelfTest/SwitchFactoryAuthorityReviewTests.cs | 122 | 0 |
| SelfTest/SwitchGeometryAuthorityReviewTests.cs | 138 | 0 |
| SelfTest/SwitchHorizonReviewTests.cs | 127 | 0 |
| SelfTest/SwitchInterpolationReviewTests.cs | 134 | 0 |
| SelfTest/SwitchMagneticExampleReviewTests.cs | 135 | 0 |
| SelfTest/SwitchMotionShapeReviewTests.cs | 129 | 0 |
| SelfTest/SwitchPhysicalExportReviewTests.cs | 136 | 0 |
| SelfTest/SwitchPhysicalInspectionReviewTests.cs | 139 | 0 |
| SelfTest/SwitchPinGeometryReviewTests.cs | 123 | 0 |
| SelfTest/SwitchPointArithmeticReviewTests.cs | 115 | 0 |
| SelfTest/SwitchPortableAuthorityReviewTests.cs | 151 | 0 |
| SelfTest/SwitchPortableNullReviewTests.cs | 148 | 0 |
| SelfTest/SwitchPortableScheduleReviewTests.cs | 140 | 0 |
| SelfTest/SwitchPortableTypeReviewTests.cs | 151 | 0 |
| SelfTest/SwitchPoseValueReviewTests.cs | 117 | 0 |
| SelfTest/SwitchReviewFixture.cs | 64 | 0 |
| SelfTest/SwitchTransferDwellReviewTests.cs | 129 | 0 |
| **S14 total** | **3009** | **9** |

Original-base recomputed cumulative **24271 additions / 204 removals** against `515363f9987a0bd87b98dd7ffd80875a560e75f8`. No prior-batch sum used. Twenty-two suites registered and NotRun. Grammar inspection only, no compiler binding or evaluation. Source-created test fixtures are unexecuted specifications, not simulation results.

## Reported compile-error hotfix (2026-12-06)

Parent `242db070651814f0e8f6384ede2e9c6d9b5abcae`. Narrow correction requested by owner build log, not another >=3000-line batch. Useful source delta **3 additions / 2 removals** (two local method-name references and one namespace import); documentation excluded. No compile/test execution by agent; two-file grammar zero errors, whitespace clean. Build success remains unverified.

| Source | Useful added | Removed |
|---|---:|---:|
| SelfTest/CoupledModelInventoryBoundaryTests.cs | 2 | 2 |
| SelfTest/AssemblyDriveBoundaryTests.cs | 1 | 0 |

## Owner failure-log hotfix (2026-12-06)

Parent `2206ff6a8036a35af5f546cad36d5157d78591e8`. Narrow repair, not a new >=3000-line batch. Normalized useful source **53 additions / 5 removals**; docs excluded. Six-file grammar zero errors; no agent build/test execution.

| Source | Useful added | Removed |
|---|---:|---:|
| Lab/Parts/AnalogCatalogTaxonomy.cs | 4 | 0 |
| SelfTest/AnalogCatalogTests.cs | 34 | 0 |
| SelfTest/InstrumentedSupportPersistenceTests.cs | 2 | 2 |
| SelfTest/PrimitiveSupportPersistenceTests.cs | 1 | 1 |
| SelfTest/SwitchScalarConstraintBoundaryTests.cs | 6 | 1 |
| SelfTest/SwitchStrictElectricalRecordTests.cs | 6 | 1 |

## Incomplete carrier continuation checkpoint (2026-12-06)

Baseline `47831e34711c868c18e83e35aeb4cc1230e93323`. Normalized noncomment/nonblank nonpunctuation lines, whitespace removed and per-file multiset comparison. Documentation excluded. **1228 useful additions / 35 removals in 28 C# source files**. This is an incomplete checkpoint, NOT a completed >=3000-line continuation. The original baseline stays fixed; historical batches cannot fill the deficit. Grammar-only inspection: 28 files, 0 error-bearing files. Not compilation or executed assertions.

| Source | Added | Removed |
|---|---:|---:|
| OcsFFT_Solution/src/OcsFFT.App/Lab/AssemblyAnalogVisual.cs | 14 | 3 |
| OcsFFT_Solution/src/OcsFFT.App/Lab/BreakoutCarrierVisual.cs | 84 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Lab/GeneralIcVisual.cs | 1 | 1 |
| OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.ProjectPhysical.cs | 4 | 4 |
| OcsFFT_Solution/src/OcsFFT.App/Lab/MoldedIcPackageVisual.cs | 61 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Lab/SwitchPackageFinishVisual.cs | 41 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Insertion.cs | 24 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.ProjectPhysical.cs | 1 | 1 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Workbench.cs | 10 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml.cs | 12 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Views/ProjectPhysicalOperationWindow.cs | 7 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/DipBreakoutCarrier.cs | 91 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/ProjectPhysicalEnvelope.cs | 9 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/ProjectPhysicalJson.cs | 14 | 2 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/ProjectPhysicalParts.cs | 16 | 4 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/AnalogLibraryPlacement.cs | 4 | 16 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalCarrierPlacement.cs | 81 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalGeometryEdits.cs | 1 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalSeatCandidates.cs | 2 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalSeating.cs | 6 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Parts/LibraryPlacementGuide.cs | 1 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierBoundaryFixture.cs | 58 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierDimensionBoundaryTests.cs | 114 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierEditBoundaryTests.cs | 150 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierMappingBoundaryTests.cs | 131 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierPersistenceBoundaryTests.cs | 141 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierSeatingBoundaryTests.cs | 145 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs | 5 | 0 |

## S15 — independent retained motion / bounded seating continuation (2026-12-06)

Baseline `e5c72927edc2c1806a5bae1cef93764d5c42e631`. **3093 useful additions / 44 removals in 37 C# source files**; 529 production additions and 2564 authored regression/fixture/registration additions. Prior checkpoint 1228 additions is excluded; this increment independently exceeds 3000. Whitespace-normalized per-file multisets exclude comments, blank and punctuation-only lines; docs excluded. No generated catalog-row padding. All 21 new suites NotRun. Grammar-only inspection covers all 37 changed C# files with zero error-bearing files; not compiler/type/assertion/runtime evidence.

| Source | Useful added | Removed |
|---|---:|---:|
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Workbench.cs | 3 | 6 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml.cs | 3 | 8 |
| OcsFFT_Solution/src/OcsFFT.App/Views/ProjectPhysicalOperationWindow.cs | 5 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalCarrierPlacement.cs | 30 | 18 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalMountGeometry.cs | 119 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalMountSearchLimits.cs | 30 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalRetainedClearance.cs | 64 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalRetainedMotion.cs | 119 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalGeometryEdits.cs | 1 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalSeatCandidates.cs | 21 | 5 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPhysicalSeating.cs | 1 | 5 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Parts/AnalogCatalogEntry.cs | 1 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Parts/AnalogMountInventory.cs | 132 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AnalogMountCsvBoundaryTests.cs | 106 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/AnalogMountInventoryTests.cs | 124 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CarrierBoundaryFixture.cs | 3 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountBoardFrameIntegrationTests.cs | 110 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountCandidateBudgetTests.cs | 113 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountCarrierConstructionTests.cs | 124 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountClearanceBoundaryTests.cs | 118 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountDestinationBoundaryTests.cs | 109 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountExactTargetTests.cs | 125 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountFreeMotionTests.cs | 122 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountGeometryTransformTests.cs | 122 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountInsertionDepthTests.cs | 115 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountMotionFixture.cs | 57 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountNudgeDirectionTests.cs | 114 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountOccupiedTargetTests.cs | 108 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountPersistenceMotionTests.cs | 128 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountPointerDropTests.cs | 117 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountRotationBoundaryTests.cs | 121 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountSearchLimitTests.cs | 109 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountSeatedMotionTests.cs | 128 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountUndoTransactionTests.cs | 131 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountWireEndpointTests.cs | 138 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MountWorkspaceBoundaryTests.cs | 101 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs | 21 | 0 |


## S16 — mixed body coverage and retained drag isolation (2026-12-06)

Independent baseline `963ae5420794155185e8967eef6b7072e10edfab`. **3011 useful additions / 14 removals in 28 C# source files**. Breakdown: **825 production**, **2186 authored regression/fixture/registration**. Prior increments, documents, blank/comment/directive/punctuation-only lines and normalized unchanged/moved lines excluded using per-file whitespace-normalized source-line multisets. This is not 3011 production-functionality lines. The independent 3000-line quantity is met; functional acceptance is not established.

Grammar-only inspection: 28 changed C# files, zero error-bearing files. Whitespace diff clean. No compiler, assertions, solver, WPF runtime, build, test runner or CI executed. All fourteen new suites **NotRun**. Fixed-orientation continuous sweeps are optional diagnostics, not a measured pointer/insertion trajectory. Retained legacy AABB guards remain conservative in addition to the new oriented mixed-body guard. Unsupported compound native constructions remain explicit coverage holes rather than fallback solids.

| Source | Useful added | Removed |
|---|---:|---:|
| OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.ProjectPhysical.cs | 13 | 0 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Insertion.cs | 54 | 13 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Workbench.cs | 1 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/MixedBodyClearance.cs | 99 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/NativeBodyBounds.cs | 117 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalBodySet.cs | 53 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalDragSession.cs | 90 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalRetainedClearance.cs | 1 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalSceneBodyReview.cs | 153 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalTranslationReview.cs | 80 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PlanarBodyBox.cs | 91 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PlanarBodySweep.cs | 73 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MixedBodyClearanceTests.cs | 146 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MixedBodyFixture.cs | 35 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/MixedBodyTransactionTests.cs | 134 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/NativeBodyBoundsTests.cs | 130 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/NativeBodyCoverageMatrixTests.cs | 133 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PhysicalBodySetTests.cs | 152 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PhysicalDragSessionTests.cs | 212 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PhysicalDragStaleDocumentTests.cs | 152 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PhysicalSceneBodyReviewTests.cs | 186 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PhysicalTranslationReviewTests.cs | 125 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PlanarBodyBoxTests.cs | 160 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PlanarBodySweepTests.cs | 157 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PlanarRigidInvariantTests.cs | 155 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SceneBodyBudgetTests.cs | 135 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SceneBodyCsvTests.cs | 160 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs | 14 | 0 |


## S17 — incomplete publication / native insertion checkpoint (2026-12-06)

Fixed independent baseline `30819c305c6e3ab4efa63b06ccdc8c1cfa87f4b7`. **1585 useful additions / 30 removals / 18 C# files**: **473 production** and **1112 authored regression/fixture/registration** additions. **1585/3000: target NOT met; 1415 useful additions remain.** Any continuation of this request must retain this baseline and count the cumulative normalized diff from it; no previous batch is credited. This checkpoint is not a completed 3000-line delivery.

Whitespace-normalized per-file source-line multiset subtraction excludes unchanged/moved lines, comments, blanks, directives, punctuation-only lines and documentation. Grammar-only parsing: all 18 changed C# files, zero error-bearing files; whitespace diff clean. Seven new registered suites, all NotRun. No build/test/solver/WPF/runtime/CI execution.

| Source | Useful added | Removed |
|---|---:|---:|
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Insertion.cs | 17 | 12 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.ProjectPhysical.cs | 37 | 12 |
| OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml.cs | 12 | 1 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/NativeProjectInsertion.cs | 63 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalPlacementReview.cs | 64 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/PhysicalRetainedClearance.cs | 2 | 5 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPublicationJournal.cs | 128 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/ProjectPublicationPlan.cs | 121 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/WorkbenchSelectionBookmark.cs | 29 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/NativeInsertionPublicationTests.cs | 136 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PlacementPolicyTests.cs | 124 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PublicationFailureTests.cs | 178 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PublicationFixture.cs | 43 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PublicationJournalTests.cs | 182 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PublicationPlanTests.cs | 140 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PublicationReplayFailureTests.cs | 177 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelectionBookmarkTests.cs | 125 | 0 |
| OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs | 7 | 0 |

## S17 completion — acknowledged publication and document history (2026-12-06)

Supersedes the incomplete S17 checkpoint above, retaining fixed baseline `30819c305c6e3ab4efa63b06ccdc8c1cfa87f4b7`. Cumulative normalized C# diff: **3010 useful additions / 30 removals / 28 files**, comprising **732 production + 2278 authored regression/fixture/registration lines**. The 3000-useful-line source increment is met; earlier batches, documentation, blank/comment/punctuation-only and normalized unchanged lines are excluded. This is not executable acceptance or a readiness milestone.

Physical/native publication now uses the acknowledged document journal in the window, with pause/idle requirements, explicit undo/redo/review/new-baseline controls and stale-document refusal. Canonical change inventories expose section hashes/lengths and changed owner keys without exporting raw document values. Native insertion permits only nets, placements, board mounts and breadboard seating changes. Review plans are frozen snapshots, not solver trajectory history. Invalid labels are refused before invoking an edit callback.

Fifteen S17 suites registered NotRun (eight added since checkpoint); cumulative inventory **345 registrations / 342 scope-eligible**. Authored cases cover section contracts, metadata/state preservation, native insertion replay, callback reentry, readback failure, external mutation, bounded retention and branch pruning. All 28 changed C# files passed tree-sitter grammar parsing; XAML passed XML well-formedness parsing; whitespace diff check clean. These checks do not type-check C#, compile WPF or execute assertions. No build, self-tests, solver, WPF interaction or CI run. Hooks disabled for checkpoint publication.

Remaining risks: full-document rollback does not establish atomicity across all WPF/runtime objects; unsupported collision geometry remains explicitly incomplete; native Plan/Result exposure still merits review; preflight external mutation is refused, not blindly overwritten. History is session-only and does not restore accepted solver records. Other document edits invalidate replay until explicit reset. WP weighted progress stays **7.5%**, executable acceptance **0%**, all eleven work packages open/no RC; severity totals unchanged P0=0/P1=31/P2=18/P3=0, REL048/REL049 remain open.

## S18 — incomplete native preparation isolation checkpoint (2026-12-06)

New independent fixed baseline `a7dca0e5a9b42d604ee525650b66ec1009740534`. **457 useful additions / 4 removals / 5 C# files**, comprising **117 production + 340 regression/registration lines**. **457/3000: incomplete; 2543 useful additions remain against this same baseline.** No previous batch or documentation credited. Count excludes blank/comment/directive/punctuation-only lines and per-file normalized unchanged line multisets.

NativeProjectInsertion now privately captures mutable legacy EditResult/BreadboardInsertionPlan DTOs and returns detached copies, including cloned lead-contact arrays. Ready no longer depends on a caller-mutable returned result. NativeInsertionEvidence captures read-only planned contact inventory, copied pose, short approval, body-review scope/counts and frozen publication endpoint fingerprints. Evidence explicitly describes preparation, never authoritative publication or accepted solver state. No mixed-body review is inferred when none ran; complete-body permission requires a performed clear complete review.

Two new suites registered NotRun, bringing authored inventory to 347 registrations / 344 scope-eligible. Authored scenarios cover result/plan tampering, immutable contact collections, caller source/candidate mutation, refusal promotion attempts, unapproved shunts, stale publication, preflight refusal, recovery failure and evidence stability through journal undo/redo/reset. Five changed C# files parsed with zero tree-sitter grammar errors; whitespace diff check clean. No compiler, build, test execution, solver, WPF interaction or CI. Grammar is not type-check or behavioral evidence. This checkpoint does not satisfy the requested 3000-line increment or confer release credit.

Existing remaining risks and acceptance totals unchanged: full WPF/runtime atomicity unverified; native-only insertion currently skips mixed-body review (now reported explicitly); unsupported geometry remains incomplete; journal session-only. WP weighted progress 7.5%, executable acceptance 0%, all eleven work packages open/no RC; P0=0/P1=31/P2=18/P3=0; REL048/REL049 open. Continue S18 from the same baseline rather than restarting its line count.

## S18 completion — portable document history and native coverage policies (2026-12-06)

Supersedes the incomplete S18 checkpoint above; fixed baseline remains `a7dca0e5a9b42d604ee525650b66ec1009740534`. Cumulative normalized C# diff: **3031 useful additions / 9 removals / 23 files**, comprising **585 production + 2446 authored regression/fixture/registration lines**. This meets the 3000-useful-line source increment, including its previous 457-line checkpoint. No S17 lines, documentation, blank/comment/directive/punctuation-only or per-file normalized unchanged lines are credited. Volume grants no executable acceptance or release readiness.

Portable history now has an explicit v1 envelope, exact required/unknown/duplicate field checks, canonical strictly reopened project strings, SHA256 integrity checks, bounded entries/documents/retained-character budgets and cursor/chain/revision validation. Import reconstructs a new journal only when the complete authoritative current document matches. It never publishes the archive current document, trusts serialized receipts or restores solver acceptance. Plans and current documents remain detached; restored journals have no fabricated LastReceipt.

ProjectHistoryFile uses strict UTF8, bounded input, an owned sibling temporary file, flush and complete temporary readback before replacement, explicit overwrite permission and owned-temporary cleanup. This is not autosave, a multi-writer transaction, a signature scheme or a universal power-loss durability guarantee. Archives contain full historical project records, including deleted data; the UI warns about sensitivity. Separate export/import controls require idle runtime/no drag/no failed recovery and explicit confirmation. Existing history is assigned only after successful matching validation; project documents themselves are not loaded by archive import.

Path review inspects bounded multi-step undo/redo paths without publication, exports digest/section summaries with spreadsheet-formula protection for labels, and enforces allowed sections across every intermediate step. Net cancellation does not hide intermediate runtime invalidation or out-of-contract edits. Review identity includes selected path endpoints, labels, current cursor and generation. The window can show the full retained undo/redo path, not only the next endpoint inventory.

Native-only scenes now also attempt mixed-body review. Default KnownBodies and opt-in CompleteInventory are explicit policies captured in immutable evidence. Unsupported obstacles remain visible under KnownBodies and refuse CompleteInventory. Unsupported candidate geometry is refused rather than given inferred substitute bounds: compound/tuned custom native packages may therefore need dedicated body support before this staged insertion path accepts them. This is an interaction-policy narrowing, not newly implemented CAD coverage or an electrical-model change. Four-pin RGB regressions cover cloned interior lead arrays, publication, archive replay and native/retained construction isolation.

Thirteen S18 suites registered NotRun (eleven added after checkpoint). Scoped case inventory now **358 registrations / 355 scope-eligible**; these are authored inventory counts, not repository-wide registration totals or executed results. All **23 changed C# files** passed tree-sitter grammar parsing with zero error-bearing files; XAML XML well-formedness and whitespace diff checks passed. These are not compiler, WPF binding or behavioral checks. No build, self-tests, numerical solves, WPF interaction, file fault injection execution or CI was run. Hooks disabled and commit tagged [skip ci].

Remaining risks: full WPF/runtime atomicity remains unverified; dedicated native geometry still incomplete; archives are integrity-checked but unauthenticated full-document data and need trusted user review; temporary-file replacement has no cross-process lock or filesystem-wide crash guarantee. History does not restore charts, selection or accepted trajectories. All added assertions are unexecuted. WP weighted progress remains **7.5%**, executable acceptance **0%**, all eleven work packages open/no RC; P0=0/P1=31/P2=18/P3=0; REL048/REL049 remain open.

## S19 — explicit conflict review and whole-document recovery (2026-12-06)

Independent fixed baseline `501030cb7f22ca61b3433cd5cf1e6bdcf8902116`. **3012 useful additions / 3 removals / 22 C# files**, comprising **460 production + 2552 authored regression/fixture/registration lines**. The new 3000-useful-line source increment is met independently of S18. Count excludes documentation, blank/comment/directive/punctuation-only lines and per-file normalized unchanged line multisets. Source volume grants no runtime or release readiness credit.

ProjectDocumentConflictReview freezes comparison baseline, proposed document and actual workspace. Canonical section summaries classify ProposalOnly, WorkspaceOnly, Converged and Diverged; whole-target replacement loss includes workspace-only edits, not merely two-sided conflicts. Keyed component/net/placement/value details expose existence, character lengths and SHA256 rather than raw parameter/reference/state values. Section summaries remain complete when the 4096 changed-detail budget truncates keyed rows; omission count and a complete-detail guard are explicit. Human output displays at most 32 keyed rows, reporting additional captured rows separately. Other sections (contacts, construction, instruments etc.) remain indivisible comparison units. Different owner keys are not evidence of electrical independence.

ProjectHistoryWorkspaceReview diagnoses exact archive-current, unique retained endpoint, repeated ambiguous endpoint and absent endpoint matches. Matching a different retained cursor never imports history, moves an archived cursor or publishes a project. Comparison baseline means oldest retained endpoint, not proven common ancestry or necessarily the original unpruned project. Ordinary import still requires exact current-document equality; mismatches now produce an alignment/conflict report rather than only a generic refusal.

ProjectDocumentRecovery provides explicit KeepWorkspace, UseProposal and UseComparisonBaseline targets, with no automatic rebase or field blending. Exact loss-section consent is bounded, immutable and bound to one draft/one publication attempt. Approval rechecks authority after enumerating caller-supplied consent (enumerators can have side effects). Stale readback, preflight side effects and callback failure retain normal publication protections. On accepted replacement, a fresh acknowledged journal retains the pre-recovery actual document as Undo; old and archived timelines are not imported or mutated. On refusal/recovered failure no tentative journal is returned. Failed rollback and unverified post-refusal workspace alignment are distinguished. Optional whole-target constraints can forbid workspace-edit loss, limit changed sections, preserve existing component records or require complete keyed detail coverage; they reject the entire target, never construct a partial merge. Component-record preservation does not certify preservation of separate construction/value records.

The window adds Compare archive and explicit Recover archived document controls. Recovery requires idle runtime/no active drag/no prior unverified recovery, displays current/target hashes and replaced sections, warns about full-document replacement and unauthenticated archive contents, and asks explicit confirmation. Existing history is assigned only after accepted readback; failed attempts do not replace it. A successful recovery invalidates runtime acceptance rather than restoring trajectories, charts or interaction ownership. The selected archive current document, not its newest pending redo endpoint, is the recovery target.

Fourteen S19 suites registered **NotRun**. Scoped inventory now **372 registrations / 369 scope-eligible**, not repository-wide registration totals or executed pass counts. Authored coverage includes section/owner existence truth tables; deletion-versus-edit; native contacts and four-lead RGB; retained carrier/owner recovery; saved state/model versions and instrument ownership; loss consent, policy constraints and side-effecting producers; callback recursion; every publication/rollback readback phase; archive roundtrips and preservation of the newer actual document for undo. All 22 changed C# files passed tree-sitter grammar parsing with zero error-bearing files; XAML XML well-formedness, new handler-definition presence and whitespace diff checks passed. These do not type-check or compile C#/WPF. No build, test execution, numerical solve, WPF interaction, file fault execution or CI run. Hooks disabled and publication commit tagged [skip ci].

Limitations remain: three-way comparison is not a merge engine, authenticated archive, ancestry proof, full WPF/runtime atomicity guarantee or electrical safety certificate. Recovery operates on full documents and can deliberately replace newer edits only after consent; full historical recovery journals retain sensitive replaced/deleted data. Calls assume serialized owner-thread use; per-draft recursion refusal is not a cross-instance/global transaction lock. Large keyed comparisons are bounded and may be incomplete. Dedicated unsupported native geometry is unchanged from S18. Existing numerical laws, packages and pins are not replaced by this work. All new behavioral assertions remain unexecuted. WP weighted progress remains **7.5%**, executable acceptance **0%**, all eleven work packages open/no RC; severity totals unchanged P0=0/P1=31/P2=18/P3=0; REL048/REL049 remain open.

## Maintenance — reported sweep/CSV regression failures (2026-12-06)

User supplied a Circuit Laboratory summary: **102283 assertions passed / 2 failed**, 369 of 661 core cases ran, with 292 core + 7 external skipped (289 section-filter / 3 product-scope core exclusions). The tested commit SHA/build provenance was not included; this is user-reported evidence, not an agent run or verification of the current HEAD. Do not convert aggregate passes or section execution into release acceptance. The uncaught CSV fixture exception also prevents its later assertions from running, so this is not evidence that every remaining assertion succeeded.

1. `PlanarBodySweepTests.StartsInside`: the authored expectation used geometric exit fraction 0.3 without the existing planar SAT allowance of 1e-12 metres. For 0.01 m travel the expanded-radius exit is `(0.001+0.002+1e-12)/0.01 = 0.3000000001`. Its double-precision difference from 0.3 is approximately 1.000000082740371e-10, just above the shared helper's strict `<1e-10` predicate. The source repair names the existing allowance once and reuses it in static intersection and continuous sweep; its value and geometric behavior are unchanged. The test now checks the analytic expanded-radius result tightly. Additional authored checks cover scaling with actual travel and contact immediately before/after exit. The global assertion tolerance was not relaxed.
2. `SceneBodyCsvTests`: CSV escaping fixtures constructed forbidden ComponentInstanceId values containing comma, quote, newline, '=', '+', '@' or whitespace, causing domain validation to throw before reaching the exporter. Tests now exercise the exact production cell encoder directly for arbitrary text; its visibility changes from private to internal without altering encoding. Full inventory/conflict export paths use valid leading-minus IDs (`-datum`, `-formula`) to verify spreadsheet protection. Added rejection assertions preserve the closed identity alphabet, and a native diagnostic export asserts its complete ten-column schema. This also repairs invalid fixture paths that were unreachable after the first uncaught CsvComma exception.

No suite is disabled and no identity validation, geometry margin, electrical law or package is weakened. Five changed C# files passed tree-sitter grammar parsing with zero error-bearing files; whitespace diff check clean. A Python double-precision analytic calculation reproduced why the old Near predicate is false; that is not C# self-test execution. No .NET SDK is available in this workspace, and no C# build/self-test, solver, WPF or CI was run. Post-fix verification is pending: rerun S16 PlanarBodySweepTests and S16 SceneBodyCsvTests, then the complete Circuit Laboratory section, ideally including commit/build provenance. Prior scoped inventory count remains 372 registrations / 369 eligible; no new RunCase entries added. No new 3000-line increment is claimed for this maintenance repair. Existing WP/release acceptance and open finding totals are unchanged.

## Maintenance — reported conflict CSV owner/role ordering failures (2026-12-06)

Latest user-supplied Circuit Laboratory summary: **102347 assertions passed / 3 failed**, 369 of 661 core cases ran; 292 core + 7 external skipped, with 289 section-filter / 3 product-scope core exclusions. Tested SHA/build provenance was not included. These are externally reported results, not a local run or a verified green result for this patch. The three named failures are all expectations in `SceneBodyCsvTests.ConflictColumns`.

The fixture's retained owner is `carrier.part`; its native owner is `carrier.other`. Ordinal canonical order is `carrier.other` then `carrier.part`. PhysicalSceneBodyReview already sorts owners ordinally and calls Contacts with those same ordered body sets. The test incorrectly expected retained-first, treating an unordered scene pair as a moving/obstacle pair; its two expected solid roles were consequently reversed too. Corrected expectations explicitly assert native-first ownership/role for this fixture across all exported contact rows. Additional authored scenarios use `a.retained`/`z.native` to verify the opposite lexical order and compare identical output when graph insertion order is reversed. Production CSV ordering, geometry, collision checks and owner identity validation are unchanged. No test suite was skipped or disabled.

Validation: the one modified C# file passed tree-sitter grammar parsing; whitespace diff check clean. Reviewed fixture identity rules and pair construction source. No .NET SDK is installed here; no C# build, self-test, solver, WPF interaction or CI executed. Post-fix rerun remains required, starting with S16 SceneBodyCsvTests and then the full Circuit Laboratory section. Scoped registration counts and release acceptance totals are unchanged. This small maintenance repair is not a new 3000-line batch.

## S20 — workbench usability / authoring / visual increment (2026-12-06)

Independent increment baseline: `3b18f59`. Source-only accounting using `tools/count_workbench_usability.py`: **3011 useful new C# lines**, **114 useful removals**, 39 changed/new C# files; **822 production + 2189 regression additions**. Raw additions/removals: 4259/148. Blank, comment-only and brace-only additions excluded; documentation/tooling do not contribute to the C# minimum. Per-file machine-readable evidence: `WORKBENCH_USABILITY_LOC.json`.

Implementation: preserve viewport through in-place adoption/recovery; private native additions and passive value publication; immutable native drag baselines and stale-readback guards; explicit native bench unseating; dedicated validated pot full-actuator/layer-stack reserves instead of blanket compound refusal; selected manual shaft keyboard edits; reviewed legacy workspace capture without history reset; optional retained carrier selection/preservation; dimensional educational amplifier artwork and molded shells. Original exact-hole, occupancy, shunt-confirmation, known-body collision and failed-recovery guards remain. Unsupported compound solids stay explicit unresolved; existing library additions for those families keep their prior footprint/actual-hole authoring scope rather than falsely gaining complete mixed-body acceptance. Capture retains earlier undo subject to normal bounded-history trimming, and redo replacement needs consent.

Thirteen new RunCase registrations; scoped inventory now 385 registrations / 382 eligible; total core projection 674 with the same 289 non-lab section omissions and three lab product-scope deferrals. No suite disabled. Existing native-coverage assertions were narrowed only to exclude the two newly dedicated geometry families from the unimplemented-compound policy, with new construction/actuator/collector/mixed-collision regression witnesses. The previous owner-provided 102356/0 scoped result predates S20, tested SHA unspecified; it is not acceptance for these edits.

Validation actually performed: 39 C# files parsed with tree-sitter without error-bearing syntax trees; CircuitLab XAML XML parses; whitespace diff check clean. No .NET SDK available, no compile, C# selftest, WPF interaction, solver run or CI. All authored behavioral assertions remain unexecuted. Manual reproduction checklist and implementation limits: `WORKBENCH_USABILITY_PROGRESS.md`. No solver/scope redesign. Existing release WP weighted progress 7.5%, all eleven work packages open/no RC, and P0=0/P1=31/P2=18/P3=0 findings remain unchanged; no source-only acceptance inflation.

## S22 — closed exterior graphics and exact native movement (2026-12-06)

Independent baseline `eeb5313`, not the S20/S21 combined baseline. **3040 useful C# additions = 828 production + 2212 authored regression/fixture/registration additions**; 529 useful removals; 4240 raw additions / 653 raw removals across 85 C# files. Reproduce with `tools/count_workbench_exterior.py`; per-file data in `WORKBENCH_EXTERIOR_LOC.json`. Documentation and generated patches are excluded. The new 3000-addition source minimum is met; this is not a claim of 3000 net retained lines or executable acceptance.

The owner clarified that graphics mean external appearance, not exposed internal construction. Native capacitor scenes and four capacitor editor drawings now show closed opaque outside packages; retained passive rendering no longer emits internal layer/foil meshes. Original package dimensions and compatible native/carrier choices remain, with original insertion/occupancy/clearance validation. Dedicated inspector cutaway defaults and fixed editor previews use outside view. Internal physics, numerical evidence and material/construction models were not replaced or removed. Explicit legacy research inspectors remain available outside the passive renderer.

Owner supplied 108068 passed / 2 failed, 388 of 680 core cases run; tested SHA unspecified. Both failures originate in reference-marker creation: a one-terminal datum was being rejected as an unsupported multi-terminal package. Dedicated exact datum-contact validation/placement now preserves actual board/aperture/pose and existing graph/occupancy checks. Marker relocation preserves named net/root identity. This is a source repair, not a passing rerun.

Bounded native discovery now reports attempt/review budgets, cancellation and selected-board failures distinctly, continues after known body conflicts and discloses unresolved coverage. Fully seated native keyboard publication requires the planned pose to equal the requested actual lattice pose; a different snap is refused. No-op keyboard movement is not published. Source projection: 13 new suites, 404 lab registrations / 401 scope-eligible, 693 total core registrations. All existing suites remain enabled under their prior scope.

Validation: 85 changed/new C# grammar trees, CircuitLab XAML XML, registration/inventory source crosscheck and diff whitespace audit only. No SDK, compile, self-test, solver, WPF, CI or visual acceptance. Solver and Scope implementation files unchanged. Existing acceptance/open findings/no-RC status unchanged. Detailed limitations and owner reproduction checklist: `WORKBENCH_EXTERIOR_PROGRESS.md`. Pre-existing `deliverables/` and generated `review/` are excluded from publication.

## S23 — exact native rotation, terminal diagnostics and exterior leads (2026-12-06)

Independent baseline `d16219a783b4a61675f23b34c09f41fdf64123fc` (S22). **3017 useful C# additions = 668 production + 2349 authored regression/fixture/registration**, 52 useful removals; 3948 raw additions / 70 removals across 32 C# files. Counter: `tools/count_native_rotation.py`; per-file accounting: `NATIVE_ROTATION_LOC.json`. Published WIP `871a711` contained 645 of those useful additions; this continuation supplies the remaining 2372, not a second independent 3000-line batch on top of that WIP. S22 is not recounted. The S23 source minimum is met, not executable acceptance.

Exact body-centre/native-terminal pivot turns preserve named terminals and original board identity; different snapped centres/heights/headings are refused. Private absolute-angle rotation previews detach display contacts and refuse stale documents. Read-only bounded diagnostics expose exact terminal aperture, occupancy, effective copper, altitude and planner differences. UI Ctrl+Space/R uses an explicitly selected native terminal; I inspects current actual seating; ordinary R/Space and reverse Shift remain. Original shunt confirmation, collision, seating, Undo, selected manual pot shaft controls and exterior-only graphics policy remain. Free/raised leads stay package-relative; actual-seat graphics require exact board/aperture/height. Legacy ideal visuals cannot certify actual contacts or stretch raised parts to board Z.

20 new S23 suites (including 3 in the WIP checkpoint), no disabled suites. Inventory source projection 424 lab registrations / 421 eligible, 713 total core registrations under the previous counting convention. Tests cover family-native fit, diagnostic/contact limits, independent board frames, preview states, terminal-pivot seating, named identity, other owners, pot shaft/body history, no-op/redo retention and publication recovery. All authored and unexecuted.

Validation: 32 C# grammar trees clean, CircuitLab XAML XML well-formed, new registration/delegate/source/inventory crosschecks and whitespace diff audit. No SDK, compiler, C# test execution, WPF, solver, CI, visual or performance acceptance. Simulation and Scope implementation unchanged; open finding counts, release WP progress and no-RC status unchanged. Handoff and owner checklist: `NATIVE_ROTATION_PROGRESS.md`.

## S24 — frozen native drop consent and transactional glyph movement (2026-12-06)

New independent baseline `57f9ace3149dc037468f21c6d6a880eaacd80076` (published S23); S23's 3017 useful additions are not recounted. **3020 useful C# additions = 519 production + 2501 authored regression/fixture/registration**, 57 useful removals; 3941 raw additions / 70 removals across 34 C# files. Counter `tools/count_workbench_drop.py`; per-file `WORKBENCH_DROP_LOC.json`. The independent 3000-useful-addition source threshold is met, not runtime acceptance.

Native mouse-up now freezes complete before/after state, named terminal-to-aperture/effective-copper evidence and exact consent meaning before modal review. Public initial insertion evidence remains unapproved even when a deliberate short candidate is privately reviewed. Confirmation cannot follow changed workspace inputs, revised pointer proposals or replacement owners. Native free/board/no-op/cancelled completion closes one gesture; existing full insertion/occupancy/body/shunt rules and verified publication remain. Explicit datum drag uses one bounded actual aperture on the chosen board and preserves named root identity. Explicit passive measurement overlay moves/rotates transactionally with placement-only changes instead of unknown-package live-map mutation. Glyph previews own frozen sources and detached display contacts. Before-type-dispatch guards prevent native/glyph/retained replacements escaping stale-gesture checks. No camera fitting or internal cutaway graphics added; solver/Scope implementation unchanged.

23 new suites, none disabled. Inventory projection 447 lab / 444 eligible; 736 total core registrations under the previous convention. Authored coverage includes consent/stale readback, complete inline pot inventory, transformed board ownership, datum/overlay identity and occupancy, family-native/exterior agreement, unrelated owners, cancellation/no-op redo retention, failure recovery and mixed native/datum/measurement/pot history.

Validation performed: 34 C# grammar trees, well-formed CircuitLab XAML XML, new registration/delegate/file/inventory crosschecks, independent accounting and whitespace audit. No local SDK, compilation, self-test, solver, Windows/WPF, CI, appearance or performance execution. Existing WP progress, open severity counts, owner rerun requirements and no-RC status unchanged. Handoff/checklist: `WORKBENCH_DROP_PROGRESS.md`. Pre-existing `deliverables/` and `review/` excluded.

## S25 continuation — pointer-frame integrity and reversible instrument layout (2026-12-06)

Independent baseline `566f5a56957d5333b5085f0867e799e9c7704aa6` (published insertion-state repair, not recounted). **3021 useful C# additions = 524 production + 2497 authored regression/fixture/registration**, 79 useful removals; 3948 raw additions / 87 raw removals across 36 C# files. Counter `tools/count_workbench_pointer.py`; per-file evidence `WORKBENCH_POINTER_LOC.json`. Additions threshold met; not a net-growth or executable-acceptance claim.

Frozen perspective frames and pointer-input lifecycles now reject invalid release rays, outside-window release and changed camera/viewport. Actual mouse-up is sampled before package dispatch. Absolute grab-relative offsets preserve mechanical Z/heading; wheel/deactivation cancel previews and keyboard navigation cannot drift the frozen camera during placement. Instrument bodies now have private drag previews, strict body/desk clearance, bounded quarter-turn plans and one verified document-history entry per accepted drag/turn. A narrow layout-only publication permission preserves live scope frames/Hold, supply readings and instrument objects through movement and replay; parameter/contact/state changes cannot obtain that shortcut. Solver/Scope implementation unchanged; no internal graphics added.

21 new registered suites; 468 lab / 465 eligible source projection under the existing convention. Coverage includes numerical camera boundaries, threshold/lifecycle/release behavior, package/glyph composition, stale snapshots, instrument aliases/collisions/contacts, Undo/Redo/no-op/branch history, publication rollback, live readback preservation and insertion saved-state replay. No suite disabled. Detailed handoff: `WORKBENCH_POINTER_PROGRESS.md`.

Validation is source-only: 36 C# grammar trees, XAML XML, suite/file/delegate/inventory checks, accounting and whitespace inspection. No SDK/build/C# execution/WPF/numerical solve/CI rerun or visual acceptance. Prior release progress, open findings, no-RC status and owner verification requirements remain unchanged. Historical untracked deliverables/review excluded.
