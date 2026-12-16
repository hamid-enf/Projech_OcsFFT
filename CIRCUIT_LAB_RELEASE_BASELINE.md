# Circuit Laboratory A → B release baseline

Inventory version: **1**, stabilization batch **S01**. Program base: **515363f9987a0bd87b98dd7ffd80875a560e75f8**. Branch: `arena/53376ff1-projech-ocsfft`.

## Execution boundary

The owner's latest instruction explicitly prohibits executing tests, including regression tests. This overrides the execution steps of the general release plan. No build, test, numerical solve, static-check battery, firmware test, App probe, benchmark or CI rerun was executed in S01. Source inspection, Git inspection, GitHub API reads and grammar-only parsing are not executable validation. Publication uses `[skip ci]` so this batch does not request an automatic test run.

Point B cannot be certified under these constraints without independently supplied execution evidence. No package receives implementation-completion credit merely because a source repair was written. No screenshots or WPF runtime acceptance are claimed.

## Preserved checkout

- Initial branch and HEAD exactly matched the requested baseline.
- Initial working tree contained only historical untracked `deliverables/`; it was not staged, altered or deleted.
- Existing architecture, catalog entries, electrical laws, part numbers and instruments are unchanged by S01.
- The earlier C# 14 `field` accessor rename, ordinary-string newline correction, and net-family search expectation correction remain present in source. Their continued runtime correctness is not re-certified by this inspection.
- Reviewed prior handoffs: unified analog library, friendly parameter/wiring, readable document review, analog families, switched power stages and the main lab handoff. Several are explicitly historical source-only checkpoints, not current acceptance evidence.

## Reconciliation of owner and CI evidence

| Evidence | Commit association | What it establishes | What it does not establish |
| --- | --- | --- | --- |
| Owner-reported 79886 passed / 0 failed; Circuit Laboratory 149 / 443; 294 core + 7 external skipped | Owner associates with baseline 515363f; complete command, binary hash and raw successful log not supplied in this request | A reported successful targeted execution | Full master pass, complete analog coverage, Release/Debug parity, WPF visual quality or CI success |
| Actions run 49591186932, attempt 1 | API `head_sha` exactly 515363f9987a0bd87b98dd7ffd80875a560e75f8 | All three job conclusions are failure | Any compiler/test failure inside those jobs |
| Check annotations for jobs 152708732908, 152708732248, 152708732966 | Same run/SHA | All say the job **was not started** because recent account payments failed or spending limit must be increased | A source, firmware, numerical or planar-shadow regression |

Run: https://github.com/hamid-enf/Projech_OcsFFT/actions/runs/49591186932

Machine-readable API evidence is retained under `docs/lab/stabilization/CI_515363f_*`. Each job has an empty step list. API annotations are the available failure evidence; no executable job log was retrieved. An attempted job-log fetch redirected to an unavailable blob host; it was not evidence of a test execution. API timestamps are retained verbatim rather than used to infer the owner's local test date.

**CI reconciliation:** this run is infrastructure-blocked, not a reproduced software failure and not green. The owner must address GitHub Billing / spending limit. No acquisition/firmware code or workflow gate was weakened to make this status disappear.

## Why 294 skipped does not mean 294 excluded analog cases

Source registration at the base contains 154 Circuit Laboratory cases: 149 eligible and five product-scope deferred. The other 289 core registrations belong to other sections. Thus the reported 294 combines 289 section-filter omissions and five scope omissions. The seven external skips are separately reported. This is a source-derived explanation consistent with the aggregate, not a newly executed result.

The old summary said the master run executes all skipped cases. That was false: a master run removes the section filter but still honors product-scope deferrals. S01 separates those counters in the result and log, preserving the existing aggregate fields and pass/fail counters.

The post-edit source inventory has 155 Circuit Laboratory registrations (one new regression case), three remaining whole-case deferrals and 444 core registrations overall. A source projection would permit 152 Circuit Laboratory cases; **these numbers are registration counts, not an observed successful run**.

## Existing-function trace inventory

Presence is not completion. Each row remains subject to the corresponding release gate.

| Existing function | Source evidence / entry points | Required closure |
| --- | --- | --- |
| Analog discovery, defaults, direct placement | `Lab/Parts/AnalogCatalog*.cs`, `Lab/Editing/AnalogLibraryPlacement.cs`, App `AnalogLibraryWindow*` | Full supported-part workflow and actual preview inspection |
| Retained coefficients and construction | `RetainedParameter*`, `RetainedConstructionRoutes`, `ProjectPhysicalPartWindow` | Boundaries, attribution, native/coupled coverage and owner runtime |
| Graph, terminals, nets | `CircuitGraph`, `Ids`, `ProjectPhysicalHarness`, `FriendlyTerminalWiring` | Independent topology, rollback and movement checks |
| Breadboards, seating and routing | `BreadboardWorkspace`, `ProjectPhysicalSeating`, `PhysicalSeatCandidateSearch`, `WireRoutes`, jumper editing | Realistic multi-board circuits and WPF interaction |
| DC, AC, nonlinear/transient analysis | existing Lab solver/analysis, dense-row operations, registered numerical suites | Independent reference results, complete analog execution and conservation |
| Switching/power | `SwitchedPowerStageTests`, stage recipes, `PeripheralIcTests`, `CircuitLabScope` | Restore analog coverage; split mixed peripheral cases; no threshold relaxation |
| Physical, thermal, magnetic coupling | physical assembly, coupled families, motor/transformer and thermal suites | Supported-domain numerical and physical witnesses |
| Supply/generator/scope/probes | `DcPowerSupply`, `SignalGenerator`, `BenchOscilloscope`, bench transient and scope cases | Accepted-result/readback/cancellation/integration evidence |
| Document inspection | `CircuitReview*`, `ProjectPhysicalTopology` | Review/navigation/export checks; not a solver pass certificate |
| Persistence | `LabProject`, `PhysicalAssemblyJson`, model serializers | Whole-project and historical fixture round trips |
| Rendering | App `LabScene3D*`, package/assembly visual builders, existing viewports | Actual Windows screenshots, themes, shadows, selection and lifecycle |
| Packaging/deployment | solution/project files and existing workflows | Same-SHA Release deployment/startup/shutdown and dependency evidence |

## Test inventory v1 and skip classification

`docs/lab/stabilization/CIRCUIT_LAB_CASE_INVENTORY.csv` records all 155 current Circuit Laboratory registrations, names, delegates, source files and scope expressions. Per-case assertion adequacy and per-case runtime status are deliberately marked unassessed/NotRun where no evidence exists. This is the start of WP-03, not its completion.

| Base deferred registration | Classification | S01 disposition |
| --- | --- | --- |
| `SwitchedPowerStageTests.Run` | Analog tests wrongly deferred | Whole-case `AnalogOnly` exclusion removed. Existing seven topology, independent branch/state/support, conservation, feedback and frozen-response assertions retained unchanged. NotRun. |
| `IcCircuitPhysicalTests.PackageAndCoverage` | Mixed package inventory wrongly deferred wholesale | Filter functions **before** constructing recipes; run every currently active-scope package through the unchanged mesh/topology/field assertions. Default full atlas remains compatible. NotRun. |
| `PeripheralIcTests.Run` | Mixed ADC/DAC/SPI and analog power control | Still open: split PWM/bridge coverage from excluded protocols/converters. Existing `ExternalRampPwm` / `HBridgeDriver` product-scope classification requires reconciliation; not silently declared digital-only. |
| `DifferentialLinkTests.Construction` | Owner-excluded digital serial-link subsystem | Remains explicitly deferred; saved code/records retained. |
| `DifferentialLinkTests.RetainedTrajectory` | Same digital serial-link exclusion | Remains explicitly deferred. |

Other active mixed cases (including general IC hybrid and assembly analog registrations) still require method/assertion-level scope inspection. No claim that the three remaining registration guards are the only internal digital branches or all missing coverage has been discovered. No uninvestigated case is called passed.

## Defect / blocker register

Counts below are known open release blockers, including source-repaired items awaiting verification; not a claim that uninvestigated packages contain no defects.

| ID | Priority | Evidence | State / dependency |
| --- | --- | --- | --- |
| REL-001 | P1 | Three CI jobs never started; exact-SHA account/spending annotations | Owner infrastructure action required; no rerun requested |
| REL-002 | P1 | Whole switched-power analog test guarded by AnalogOnly | Source correction implemented; regression execution pending |
| REL-003 | P1 | Whole mixed package test guarded instead of selecting analog functions | Source correction + regression authored; execution pending |
| REL-004 | P1 | Peripheral case combines ADC/DAC/SPI with PWM/bridge; entire case excluded | Split and scope audit still required |
| REL-005 | P2 | Summary falsely promised master execution of scope-deferred cases | Counters/message corrected; regression authored; execution pending |
| REL-006 | P1 | No same-final-SHA master/Release/WPF visual/deployment evidence | Validation blocker, not a demonstrated physics defect; Windows and owner evidence required |

Known open: **P0 0, P1 5, P2 1, P3 0**. Unknown/uninvestigated defects are not zero defects.

## Progress v1 — fixed WP denominator

Percentages below credit only completed **discovery** milestones. The source edits do not advance any package to 50%, because their effects have not been executed. None reaches 75% or acceptance.

| WP | Weight | Completion credited | Remaining gate |
| --- | ---: | ---: | --- |
| 01 baseline | 8% | 25% | Finish per-function/per-assertion inventory and same-SHA execution mapping |
| 02 build/CI | 10% | 25% | Account unblock; Debug/Release/.NET10/WPF/native/build gates |
| 03 tests | 12% | 25% | Mixed-case split, remaining assertion audit, all active analog + master evidence |
| 04 correctness | 20% | 0% | Numerical/physical reference validation |
| 05 library | 10% | 0% | Full supported-part workflow validation |
| 06 graphics | 12% | 0% | Actual WPF rendered inspection |
| 07 workbench | 10% | 0% | Realistic interaction / rollback validation |
| 08 instruments | 8% | 0% | Accepted measurements and graph integration |
| 09 persistence | 5% | 0% | Complete/historical project round trips |
| 10 performance | 3% | 0% | Measurement and lifecycle evidence |
| 11 release | 2% | 0% | Reproducible final deployment/acceptance |

Weighted A → B discovery-inclusive progress: **7.5%** = 8×.25 + 10×.25 + 12×.25. No denominator changed. Implementation acceptance newly verified in S01: **0%**; runtime/regression verification performed by agent in S01: **0%**. Existing implementation completeness has not been re-measured as a percentage. Two coverage corrections and one reporting correction are **implemented, unverified**, not acceptance-complete.

## Next dependency-ordered work

1. Continue WP-03 method-level audit: extract existing PWM/bridge checks from `PeripheralIcTests` without executing excluded converter/SPI paths or weakening assertions; reconcile analog power scope with the existing selector policy.
2. Inspect active mixed general-IC/assembly/functional cases and finish per-assertion inventory, including fixture bounds and package functions.
3. Inspect existing workflow failure propagation and Debug/Release coverage from source; leave unrelated acquisition/firmware unchanged absent demonstrated shared-code regression.
4. Continue WP-04 reference-circuit/accepted-state source repairs in small batches with authored regression witnesses. Executable closure remains pending owner authorization/evidence.
5. Obtain owner-side Windows build/test/render/deployment evidence and infrastructure unblock before claiming any final acceptance gate. No automatic CI test trigger while the no-test instruction remains active.

Source-only LOC ledger: `docs/lab/stabilization/LOC_LEDGER.md`. The 3000-line cumulative stabilization target starts at this program's base, not at previous 3000-line UI continuations. Reaching it will not establish Point B.

## S02 update — existing analog PWM / bridge coverage

Parent S01: `c937bbcb7c3295793420d710046e210667556faa`. This update supersedes the S01 description of REL-004 as not yet implemented; S01 remains historical baseline evidence.

Source inspection establishes that `ExternalRampPwm` uses actual RAMP/DEMAND/CS inputs, offset/hysteresis and finite gate output; `HBridgeDriver` has actual sense trip, finite output paths and represented break-before-make intervals. These are existing analog power-control functions, not new protocol/logic families. Both now enter the existing `CircuitLabScope.Includes` selector. This intentionally restores their catalog/construction/package visibility as well as assertion coverage. Other digital enum values remain excluded. No laws, coefficient defaults, thresholds, topology or numerical tolerances changed.

`PeripheralIcTests` now has two independently registered paths:

- **RunAnalogPower:** existing bridge dead-time/reversal/fault/reset assertions; existing PWM and bridge solved-network receipt assertions; existing model JSON/coefficient/recipe inventory checks for power peripherals. Transfer-switch/rectifier network assertions remain in the existing switched-power suite rather than being duplicated here.
- **RunDigital:** existing ADC quantizer/aperture/completion/reset, DAC latch/branch, SRAM transaction/wrap/reset, converter/SPI network and coefficient-compatibility assertions. Explicit whole-case owner deferral remains.
- **Run:** retained full-coverage compatibility entry point delegates to both, but the host does not register it in addition to the two paths.

The pre-existing network assertions retain their exact thresholds: completion before acceptance, pin residual <1e-8 A, combined work closure <1e-7 J, state/timing OutsideCount zero, and bridge coast exposure. Extraction does not certify that those assertions pass. New partition regressions require disjointness, exhaustive peripheral coverage, analog inclusion and exactly the existing three deferred converter/SPI peripherals. Required package-selection regressions now explicitly include PWM and bridge.

### Mixed-case assertion audit increment

| Existing case | Source-inspected behavior | Remaining gap |
| --- | --- | --- |
| `GeneralIcHybridTests.Run` | Inventory loop filters through `CircuitLabScope.Includes`; NAND/DFF-specific blocks use `!AnalogOnly`; fixed historical network list filters before solving | New power functions gain inventory checks here, but network execution is supplied by the extracted peripheral case, not this fixed list. Runtime and deeper support assertions remain unverified. |
| `AssemblyAnalogTests.Run` | Existing construction loop uses `Includes(part)` before processing excluded parts | Full per-assertion adequacy and actual workflow evidence pending. |
| `FunctionalCircuitTests` | Existing kind loops filter with `Includes(kind)` | Detailed method-level assertions and internally composed recipes still need audit. |
| `IcCircuitPhysicalTests.PackageAndCoverage` | Selection now includes eight active functions; existing mesh/OBJ/SVG/field checks unchanged | No actual WPF rendering proof; NotRun. |

Inventory CSV refreshed to **156** Circuit Laboratory registrations. Source-derived current projection: **445** compiled core registrations (446 textual calls include both mutually exclusive CodeDom preprocessor branches), three whole-case scope deferrals, therefore 153 eligible Circuit Laboratory cases. These are not execution counts. Owner's historical 149/443 remains unchanged evidence for the baseline, not a result for S02.

### S02 mandatory status

- Completed implementation: REL-004 split and selector correction; additional partition regressions authored. Implementation verification remains pending. No new independently demonstrated defect added.
- Known open: **P0 0 / P1 5 / P2 1 / P3 0**, including source-repaired blockers awaiting executable evidence. Unknown defects remain unknown.
- WP01 **25%**, WP02 **25%**, WP03 **25%**; WP04 **0%**, WP05 **0%**, WP06 **0%**, WP07 **0%**, WP08 **0%**, WP09 **0%**, WP10 **0%**, WP11 **0%**. Weighted discovery-inclusive completion **7.5%**, unchanged. No package is credited at 50/75/90/100 from unexecuted source changes.
- Newly verified executable acceptance **0%**. Builds/tests/regressions/solver/CI dispatch/runtime substitutes executed **zero** by owner instruction. Changed/new cases **NotRun**, not passed or silently skipped.
- Grammar-only parsing: four changed C# files had no reported syntax-tree errors. Whitespace-only diff inspection is not build validation.
- Files: four C# sources, refreshed inventory CSV, baseline and LOC ledger. S02 substantive diff **46 additions / 8 removals**; cumulative base diff **125 / 3000** credited, not a stability measure.
- CI: prior baseline run remains infrastructure-blocked; no new run requested. Publish with `[skip ci]`; no runtime or green-CI claim.
- Next: finish assertion audit of assembly/functional mixed cases and per-case baseline requirements; inspect workflow failure propagation and Release gate from source; then source-level numerical/reference-state defects with independent authored regression witnesses. Owner-side execution and actual Windows/WPF evidence remain required before acceptance.

## S03 update — power boundary regressions and passive evidence non-vacuity

Parent: `3f85ec7`. Requested batch minimum: 300 useful source lines, excluding documentation/blank/comment/brace-only lines. Source changes are limited to the existing self-test harness; no new product capability, part, physics law or architecture is introduced.

`PeripheralPowerBoundaryTests` authors sixteen distinct low-level state-contract scenarios. They intentionally call the existing `PeripheralIcHybrid` transition layer directly with prescribed pin inputs and independent dictionaries. This isolates state-boundary regressions from solver behavior and from generic delayed-output scheduling; the existing network and full hybrid cases remain separately registered and unchanged. These new tests do **not** demonstrate actual voltage/current/heat, generic output latency, thermal protection, WPF behavior or complete transient correctness.

| Scenario | Independent expected boundary |
| --- | --- |
| PWM thresholds | Strict comparator inequalities; equality holds previous latch on both sides |
| PWM external ramp | Demand-minus-ramp crossing changes request; no invented converter/bridge state |
| PWM held band | Zero error preserves either prior latch value |
| PWM current trip | Equality trips; sense recovery alone cannot clear fault |
| PWM reset | Reset dominates sense, release with sense high retrips, explicit recovery |
| PWM enable | Gate suppression does not falsely implement the bridge fault-reset contract |
| PWM power loss | Volatile latch/fault clear, power-reset counting edge-idempotent |
| PWM isolation | Separate unit memories, receipt counts, faults and power state |
| Bridge deadline | Coast before deadline, release at equality, unchanged command cannot postpone deadline |
| Bridge reversal | Immediate coast clears stale generic pending request; direction releases after fresh wait |
| Bridge retarget | New command gets new deadline; obsolete deadline cannot release it |
| Bridge brake words | Both-low and both-high represented brake commands each pass through coast |
| Bridge sense trip | Equality requests coast/fault; enable-low independently clears fault |
| Bridge disable during wait | Cancelled deadline cannot energize disabled bridge; reenable waits afresh |
| Bridge power loss | Pending wait and target cleared; restored command requires new dead time |
| Bridge isolation | Independent targets, deadlines, current faults and releases |

The assertion audit also identified **REL-007 (P2)**: `AssemblyAnalogTests.PassiveEnergyReceipts` compared receipt count with sample count minus one and iterated receipt assertions without explicitly requiring a complete run or a nonempty interval/receipt inventory. A one-sample trajectory with no receipts could satisfy the count/foreach checks without proving conservation. Added explicit complete-run, accepted-interval and nonempty-receipt assertions. Existing closure tolerance is unchanged. This is an assertion adequacy repair, not a reproduced solver failure, and remains NotRun.

Workflow source audit: current Windows job explicitly builds Debug, then gates core/master and App-planar execution on build outcome. `continue-on-error` is paired with a final `Fail honestly` step checking each outcome; this source pattern does not justify claiming swallowed failures. Linux similarly checks static/verifier/ledger/firmware outcomes. No explicit Release configuration gate was found in the inspected workflow. This missing gate remains WP02 work, not an explanation of the historical billing-blocked jobs. Active workflow and template were left unchanged to avoid enabling any execution during the owner's no-test instruction.

S03 current source inventory: 157 Circuit Laboratory registrations; three remaining whole-case scope exclusions. Source-derived .NET10 projection: 446 compiled core registrations; 447 textual calls include both CodeDom preprocessor alternatives. These are not observed runtime counts.

### S03 mandatory status

- Implementation completed: boundary regression suite authored and registered; passive acceptance non-vacuity assertions added; inventory refreshed. All changes remain executable-verification pending.
- Known open **P0 0 / P1 5 / P2 2 / P3 0**, now including REL-007. Source-repaired items remain open until evidence. No claim of zero unknown defects.
- WP01 25%, WP02 25%, WP03 25%; WP04 0%, WP05 0%, WP06 0%, WP07 0%, WP08 0%, WP09 0%, WP10 0%, WP11 0%. Weighted discovery-inclusive progress remains **7.5%**; newly verified executable acceptance remains **0%**.
- No build/test/regression/solver/static battery/benchmark/CI dispatch/runtime substitute executed. All authored/changed tests **NotRun** by explicit owner instruction. Source grammar inspection is not compilation or physical validation.
- Source files: new `PeripheralPowerBoundaryTests.cs`; changed `SelfTestHost.cs`, `AssemblyAnalogTests.cs`. Documentation: baseline, inventory, LOC ledger. Final source counts are recorded in the ledger.
- CI remains baseline infrastructure-blocked; no fresh green result. Publication uses `[skip ci]`.
- Next: inspect remaining functional retained-solve completion/refusal handling and time-window evidence; finish per-case assertion inventory rather than assuming active registration proves adequacy. Continue source repairs with authored independent regressions. Release build, master/analog/integration execution, actual WPF rendering, persistence, performance and packaging all remain unverified gates requiring authorized owner evidence.

## S04 partial batch — stable centered measurements and retained-window validation

Parent: `9d49f6ca889422cec9e2beb88d73d3338ae8f946`. The owner requested **3000 useful source lines for this continuation**, not 300. This independent repair sub-batch supplies **371** conservative useful added/changed source lines and does **not** satisfy that output-volume condition; **2629** remain toward that continuation's minimum. Historical or documentation lines are not substituted. Program cumulative volume is separately 841 / 3000 against the original program base. Neither target is release acceptance.

### Source findings and repairs

- **REL-008 (P1): numerical cancellation in signal review.** The old AC RMS evaluated E[x²]−E[x]² and harmonic centering subtracted an integrated large DC phasor from the integrated raw waveform. Tiny represented ripple on a large DC level can be lost to cancellation; clamping a negative variance to zero conceals that loss. The repair centers interval values around a represented origin, computes the weighted mean offset, then accumulates centered variance and centered harmonic integrals in a second pass. Total RMS follows mean²+variance. Existing right-held BE convention, interval clipping, thresholds, public API and frequency limits remain unchanged. No solver law or physical model changed. This is source-demonstrated numerical risk, not an executed before/after failure result.
- **REL-009 (P2): incomplete review-window validation.** Existing review constructors checked selected indices, node names and outer window limits but did not explicitly reject duplicate/reversed/nonfinite interior clocks. Signal review also did not enforce that its requested start was at or after the first retained endpoint. Internal malformed fixtures could therefore divide by zero, integrate negative durations or divide a partial integral by an unrepresented full span. A small internal `FunctionalReviewWindow` input guard now verifies ordered finite endpoint times, document horizon and selected differential values. Receipt/support/thermal constructors share the clock guard; pulse and signal reviews additionally validate their requested node potentials. Valid finite accepted prefixes remain inspectable; no requirement to complete the entire experiment is imposed merely to inspect a prefix.

The guard is not a new solver, architecture or acceptance certificate. It does not claim finite currents, thermal states, conservation, node-support compliance or completeness merely from a valid clock. No changes to compiler/solver failure handling, source recipes, coefficients, tolerances, protocol coverage or UI were made.

### Authored analytic regression inventory

New case `FunctionalSignalBoundaryTests.Run` contains 23 scenario methods: DC, right-held square-wave convention and analytic harmonics, nonuniform interval weighting, exactly represented tiny ripple on large DC, offset invariance over nonintegral clipped windows, differential reference, polarity reversal, clipped/single-interval windows, zero frequency, harmonic count/frequency inventory, transfer ratios, vanishing denominator, invalid analysis windows/frequencies/nodes, malformed clocks, nonfinite potentials/differential overflow, valid incomplete windows, pulse threshold equalities, gray-band dwell, pulse periods, pulse refusals and shared thermal/support/receipt guard refusals.

These fixtures construct prescribed mathematical snapshot arrays with **no interval receipt and no solver evaluation**. They are explicitly signal-processing/input-validation witnesses, not evidence that those prescribed voltages solve a physical circuit. No fixture or assertion has been executed. Existing actual-network tests remain independent acceptance requirements.

The source inventory now contains **158** Circuit Laboratory registrations; three whole-case owner scope exclusions remain. Source-only projection: 447 compiled core registrations (448 textual calls, including both mutually exclusive CodeDom branches), 155 eligible Circuit Laboratory cases. These are **not** runtime totals.

### S04 mandatory status

- Completed implementation: numerical centering repair, shared retained-window guards and analytic regressions authored/registered. Source grammar inspected only. Runtime effects remain unverified.
- Remaining: per-case assertion inventory is incomplete; independent numerical and physical reference runs, full analog/master/integration execution, Debug/Release, actual WPF graphics, interaction workflows, persistence/performance and packaging evidence remain outstanding. The continuation's 3000-line output condition is also outstanding.
- Known open **P0 0 / P1 6 / P2 3 / P3 0**. Two newly identified items above are source-repaired but remain open pending verification. Unknown defects are not counted as zero.
- WP01 **25%**, WP02 **25%**, WP03 **25%**; WP04 **0%**, WP05 **0%**, WP06 **0%**, WP07 **0%**, WP08 **0%**, WP09 **0%**, WP10 **0%**, WP11 **0%**. Weighted discovery-inclusive completion **7.5%**, unchanged; newly verified executable acceptance **0%**. No acceptance percentage awarded for unexecuted code.
- Build/test/regression/solver/static battery/benchmark/runtime substitute/CI dispatch executed: **zero**, by owner instruction. Authored/changed cases **NotRun**. Source grammar and whitespace inspection cannot establish compilation, numerical correctness, performance or rendered quality.
- Files: eight C# files (five existing functional review files, one new internal guard, one new regression suite, host registration) and three baseline/inventory/ledger artifacts. S04 conservative useful source additions **371**, removals **27**; documentation/CSV refreshes excluded. Ledger contains per-file counts.
- SHA: use the commit containing this S04 ledger update, subject `Stabilize centered signal measurements and review windows [skip ci]`; exact published SHA is reported separately to avoid a self-referential document hash.
- CI: historical baseline billing/spending-limit blockage remains the only recorded outcome, not a compiler failure or a green run. This publication uses `[skip ci]` and requests no test execution.
- Next: continue small substantive stabilization batches toward the still-unmet 3000-line continuation target; audit functional graph-edit rollback/time-grid/support boundaries and remaining actual-network assertion gaps. Keep independent physics and actual Windows evidence explicitly pending rather than substituting prescribed-signal fixtures or source assertions.

## S05 partial continuation — atomic functional edits and retained infrastructure

Parent: `b8865a40717c911b4cfeeff32d40783fcaf4a8b6`. The latest continuation again requires **3000 useful source lines**. This independent sub-batch contributes **1182**, not 3000; **1818** remain against this continuation's condition. The original stabilization program cumulative diff is **2023**, separately measured from 515363f. Neither the previous 371-line partial continuation nor documentation is credited toward this continuation's independent minimum. This is a partial delivery, not fulfillment of the requested volume or Point B.

### Source-demonstrated findings

| ID | Priority | Existing defect | Source repair | Execution status |
| --- | --- | --- | --- | --- |
| REL-010 | P1 | `PhysicalAssemblyEdits.Copy` omitted the `Infrastructure` constructor argument. Move/rewire/split/merge could reconstruct infrastructure-backed components with none of the required law choices. | Preserve the exact existing infrastructure reference through the common copy helper, alongside existing model/material/evidence/drive fields. No branch is regenerated or inferred. | NotRun |
| REL-011 | P2 | `AmplifierCoefficient` appended its explanatory disclaimer before checking attribution; null/empty/whitespace owner input therefore became a nonempty evidence string. | Check original owner attribution before appending disclaimer. Existing bounds, disclaimer, coefficient validity and non-manufacturer limitations retained. | NotRun |
| REL-012 | P1 | `TimeGrid` checked source/environment edges and general IC step but could adopt a duration excluding the switch actuation plan, or a step exceeding motor support; the existing layout guard would reject that graph later. | Build candidate graph, invoke existing `AssemblyAnalogStates.RequireDocument`, then adopt. No history/revision mutation occurs before validation. This calls an existing construction-domain guard, not a solver or new physics. | NotRun |

All three changes are local repairs in existing paths, not architecture replacement or feature expansion. Copy preservation also benefits node merge, whose implementation reconstructs every component. Existing construction/serialization laws and digital compatibility remain present. No owner-excluded digital test path is activated.

### Authored regression / fixture coverage

Six new independently registered analog cases, sharing an attributed construction fixture:

- `FunctionalGraphHistoryTests`: initial history, exact snapshot undo/redo, refusal atomicity with pending redo, divergent history, 32-entry bound, adoption, session isolation, mixed geometry/wiring/value edits and initial-condition refusal.
- `PhysicalAssemblyEditPreservationTests`: actual infrastructure R/C/internal-node identity through move/rewire/split/merge and session history; unrelated component preservation; add/remove; interface/node/pose refusal; deterministic graph persistence. No infrastructure solve is performed by the authored suite.
- `FunctionalGraphParameterTests`: R/C/L dimensional/provenance/immutability boundaries; signed finite source editing and loading; explicit timeline edits/refusals; complete op-amp coefficient map; the blank-attribution defect witness; general IC and signed pass coefficient edits; explicit ambient support; refusal preserves exact graph/revision/stacks/serialization.
- `FunctionalGraphTimeGridTests`: basic clock/budget refusals; source ramp tail, timeline and environment edge preservation; general IC equality; switch plan exclusion and motor step boundaries; redo preservation after unsupported requests.
- `AssemblyDriveBoundaryTests`: right-sided event equality, held plateaus, binary-search partitions, caller-array isolation, immutable replace/append/remove, malformed edge/timeline/sample clocks, signed finite ramps, constant source semantics and persistence.
- `FunctionalGraphGeometryTests`: actual named lead endpoints, independent package/model identity, electrical mappings and pose; op-amp and negative-pass construction; unknown/remote/degenerate leads, radius/evidence bounds, undo/redo and roundtrip.

These are **authored, not executed** cases. No runtime substitutes were run. The fixture graphs do not establish convergence or physical conservation merely by being constructible in source. `Refuse` records an expected exception plus preservation of graph reference, revision, undo/redo availability and serialized bytes; that witness itself remains NotRun. The motor and switch cases call only existing graph/model construction and edit methods when the owner eventually executes them, not `Solve` or a session advance.

Source inventory: **164 Circuit Laboratory registrations**, three whole-case owner scope exclusions, **161 eligible** lab registrations. Source-derived .NET10 projection: **453 compiled core cases**, 454 textual calls including both mutually exclusive CodeDom branches. These are not observed case counts or pass totals.

### S05 mandatory status

- Completed implementation: three local source repairs and six regression suites plus shared fixtures authored; source-only grammar/member/whitespace inspection. Validation is pending for every changed path.
- Known open **P0 0 / P1 8 / P2 4 / P3 0**. Three newly inventoried defects above remain open after source repair until executable evidence. Uninvestigated packages can still contain unknown defects.
- WP01 **25%**, WP02 **25%**, WP03 **25%**; WP04 **0%**, WP05 **0%**, WP06 **0%**, WP07 **0%**, WP08 **0%**, WP09 **0%**, WP10 **0%**, WP11 **0%**. Weighted discovery-inclusive progress **7.5%**, unchanged. Newly verified executable acceptance **0%**; no 50/75/90/100% milestone awarded for unexecuted edits.
- Tests/builds/regressions/solver/static battery/benchmarks/CI dispatch/runtime substitutes executed: **zero**, per owner instruction. All six new cases and affected existing tests **NotRun**. Source grammar checks do not establish successful compilation or rendering.
- Files: ten C# source files (two production repairs, shared fixture, six suites, host registration), plus baseline, CSV inventory and LOC ledger. Useful source diff **1182 additions / 2 removals**, excluding docs/comments/blanks/brace-only/formatting/generated code. Original-base cumulative **2023 additions / 44 removals**, target credit 2023, not a readiness score.
- Publication commit subject `Preserve infrastructure and atomic functional edit boundaries [skip ci]`; the exact resulting SHA is reported after publication, not inserted self-referentially.
- CI: baseline run remains infrastructure-blocked by billing/spending limit; no new run requested and no green claim. Publish with `[skip ci]`.
- Remaining / next: current continuation's 3000-line minimum remains unmet by 1818 lines. Continue substantive repairs rather than duplicating assertions to fill volume. Remaining release work includes incomplete assertion-by-assertion inventory, supported physical graph workflow integration, numerical reference evidence, whole-project persistence/compatibility, same-SHA Debug/Release/master/analog/integration, actual WPF rendering, performance and packaging. Owner-side authorized execution remains necessary for acceptance.

## S06 partial continuation — persisted construction and review-archive consistency

Parent: `3113addf75e244f25f72aa092e88265118bb397a`. Latest continuation minimum: **3000 useful source lines** measured independently from this parent. S06 supplies **1042**, leaving **1958**; that output condition is **not met**. The original stabilization program cumulative base-to-current diff is now **3065** useful additions from 515363f, so the original program's quantitative 3000-line threshold is exceeded. These are different denominators. Neither volume establishes stability, acceptance, test success or Point B.

### Concrete source defects and repairs

| ID | Priority | Source finding | Implemented correction / remaining evidence |
| --- | --- | --- | --- |
| REL-013 | P1 | Archive writer checked aggregate 16 MiB but not reader's per-entry 8 MiB ceiling; it could emit an archive its own reader refuses. | Existing per-entry and aggregate byte ceilings now enforced before ZIP creation. Internal budget helper shares exact limits for authored boundary witnesses. Tests NotRun. |
| REL-014 | P1 | Reader verified listed SHA/length and recompiled solver graph, but did not compare stored compilation report or construction CSV with independently regenerated artifacts. A rewritten report/CSV plus rewritten self-consistent manifest could retain misleading derived evidence. | Verify report for both complete/refused compilations and ledger for complete ones against authoritative project-derived content. Normalize CRLF/LF only to avoid rejecting ordinary cross-platform line endings. No trimming or arbitrary whitespace relaxation. Tests NotRun. |
| REL-015 | P1 | Assembly/analog export could serialize source metadata (long reference/page/revision, invalid source enum or uncertainty) which matching import explicitly rejects. Portable component export also did not invoke the shared nested-budget check. | Reuse existing source/evidence input checks when producing export DTOs; apply embedded-record budgets consistently to portable and complete exports. Unsupported metadata is refused, never silently truncated or downgraded. Tests NotRun. |
| REL-016 | P2 | Infrastructure reader queried version-dependent branch properties before checking explicit null branch/node arrays and null array entries. Valid JSON with null inventories could escape as NullReferenceException rather than controlled refusal. | Check complete bounded inventories before compatibility queries. Basic legacy schema remains supported; nested state cannot be silently dropped. Tests NotRun. |

No schema versions, physical laws, part families, protocols, source coefficients or solver tolerances changed. Package digests remain **integrity checks, not authenticated signatures or proof of author identity**. An independently consistent changed project is not prohibited by this format. Source-level artifact comparison prevents unrelated derived evidence being accepted as a reproduction of the included authoritative project; it does not qualify manufacturer claims or certify the project is physically correct.

Compatibility limitations remain explicit: CRLF/LF comparison has authored tests but has not been executed on Windows/Linux. Historical packages with genuinely different regenerated diagnostics/ledger formatting have not been validated; real historical fixture acceptance remains an outstanding WP09 gate. No importer test executed here.

### Authored cases

Six new active analog cases and one shared fixture:

- `PhysicalReviewPackageTests`: deterministic complete/refused review inventories, independent restoration, original-project isolation, malformed/truncated/duplicate/path-bearing/unknown archive entries, missing mandatory files, digest changes, capability inconsistencies, strict UTF8, independently rehashed misleading report/CSV/assembly, refused diagnostics and cross-platform line endings.
- `PhysicalPackageManifestTests`: schema/version/kind/status, missing/unknown/null fields, exact digest records and names, duplicate/unlisted/absent/self records, lengths/hashes, duplicate JSON properties, root grammar and explicit property types.
- `PhysicalComponentPersistenceTests`: portable primitive/infrastructure/analog round trips; required fields; exact body/pose tuples; terminal and law inventories; dimensional values/validity; drive/timeline ambiguity; physical/electrical provenance; nested duplicates and malformed roots.
- `PhysicalExportBoundaryTests`: matching import/export metadata boundaries, preservation on refusal, package/coefficient/drive evidence, exact source enum, uncertainty, page/revision budgets and portable/full consistency.
- `PhysicalPackageBudgetTests`: exact 8/16 MiB boundaries, one-byte overflow, per-entry versus aggregate budgets, null/inventory handling, compressed input cap and highly compressible oversized entry. Large byte arrays exist **only in authored code**; none were allocated/executed by a test in this round or written into Git.
- `InfrastructurePersistenceBoundaryTests`: deterministic internal-node/branch/interface inventory; null/empty/missing arrays/records; legacy compatibility; duplicate identities/properties; missing incidence; unknown laws and malformed documents.

The shared fixture edits ZIP/JSON bytes only when owner-run tests are eventually executed. It is not an external fuzzer, runtime substitute or newly executed validation. It does not invoke the solver. Review archive code recompiles the included graph to a retained assembly, which is construction compilation, not solving, and is exercised only by the unexecuted test bodies.

Source inventory: **170 Circuit Laboratory registrations**; three whole-case owner scope exclusions; **167 eligible** Lab registrations. Source-derived .NET10 projection: **459 compiled core cases**, 460 textual calls including mutually exclusive CodeDom alternatives. These are not observed pass totals.

### S06 mandatory status

- Completed implementation: four local persistence/packaging input/output consistency repairs; six regression suites plus fixture authored and registered; baseline/inventory/LOC ledger updated. No executable effect verified.
- Known open **P0 0 / P1 11 / P2 5 / P3 0**. Four new findings above remain open after source repair pending evidence. Uninvestigated defects remain unknown.
- WP01 **25%**, WP02 **25%**, WP03 **25%**; WP04 **0%**, WP05 **0%**, WP06 **0%**, WP07 **0%**, WP08 **0%**, WP09 **0%**, WP10 **0%**, WP11 **0%**. Weighted discovery-inclusive progress **7.5%**, unchanged; newly verified executable acceptance **0%**. Source repair and line-volume milestones do not advance runtime acceptance.
- Builds/tests/regressions/solver/static battery/benchmarks/runtime substitutes/CI dispatch executed: **zero** by explicit owner instruction. All new/changed cases **NotRun**. Grammar/ordinary-string/whitespace source inspection is not compilation, numerical validation, rendered WPF evidence or actual archive roundtrip execution.
- Files: **12 C#** (four production files, six suites, shared fixture, host registration) and three baseline/inventory/ledger artifacts. Source useful diff **1042 additions / 7 removals**: 42 implementation lines, 994 fixture/regression lines, six registrations. Original-base cumulative **3065 additions / 51 removals**, credited 3065; docs/blanks/comments/generated/padding excluded.
- SHA: commit containing this S06 ledger entry, subject `Enforce persistence and physical review package consistency [skip ci]`; exact published SHA reported after commit.
- CI remains the historical infrastructure-blocked baseline result, not a demonstrated compiler failure or a green gate. No rerun requested. Publish with `[skip ci]`.
- Remaining/next: the latest continuation's independent 3000-line output minimum remains short by 1958. Continue requirement-driven persistence/workflow repairs without inventing volume. Finish method-level inventory, independent physical/numerical witnesses and supported graph workflows. Full same-SHA Debug/Release/analog/master/integration, real Windows/WPF visuals, historical project/archive fixtures, cancellation/lifecycle/performance and packaging still require authorized owner evidence; no 100% release claim is possible from current source-only work.


## S07 partial continuation — physical edit storage and terminal boundaries

New source findings, repaired in source but still open pending authorized execution:

- **REL-017 / P1**: seat owner lookup/removal used raw textual prefixes although PinId.Of encodes dotted/reserved-prefix owners. Compare decoded owner identities, preserving dotted terminal labels and sibling owners. Particularly relevant to imported `assembly.*` identities and explicit detach.
- **REL-018 / P1**: direct physical edit APIs could disconnect/reassign seated terminals, move a seated retained body, or replace its geometry without validating resulting contacts. Require existing terminal identities, explicit detach for free-wire reassignment/movement, and validate resulting actual seating before returning edits. Exact same-net connection remains idempotent. Replacement may retain seating only if the actual retained endpoint/envelope validator accepts it.
- **REL-019 / P2**: public mutable Placement fields could bypass constructor finite checks at map/board storage boundaries. Reconstruct the value before changing storage; failed overwrites retain prior state. This does not impose a new workspace range or silently clamp valid coordinates.

Authored `PhysicalEditBoundaryTests`: encoded owner discovery/removal, parent/dotted-pin/sibling isolation, all four mutable placement fields with NaN/+Infinity/-Infinity for map insert/overwrite and board constructor/setter, actual legacy breadboard insertion fixture for seated disconnect/reassignment refusal and same-net identity, transactional free-terminal reassignment/disconnect, unknown owner/pin refusals. **NotRun**; fixture, insertion, serialization and exception expectations were not executed. All new executable claims await owner evidence.

### S07 mandatory status

- Completed: four production file repairs and one registered regression suite; source grammar/whitespace inspection only. Remaining: independent 3000 useful-line requirement is **NOT MET: 149/3000, short 2851**. Prior cumulative work is not recounted. No acceptance increase claimed.
- Open severity inventory: **P0=0 / P1=13 / P2=6 / P3=0**. Three new findings remain open after source repair. Unknown/uninvestigated defects are not implied absent.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weighted progress **7.5%**, unchanged; newly executable-verified acceptance **0%**.
- Source inventory: **171 Lab registrations / 168 eligible after three owner whole-case exclusions**; projected compiled core **460**, textual calls **461** including mutually exclusive CodeDom branches. Not pass counts. Assertion-level inventory remains incomplete.
- Six C# files changed; three tracking artifacts updated. Useful source **149 additions / 9 removals**; original base cumulative **3213 additions / 60 removals**. These are quantitative source deltas, not production-only volume or stability evidence.
- Executed: source grammar parse and whitespace inspection. Skipped by explicit owner prohibition: all builds, tests, regressions, static battery, solver, runtime substitutes, benchmarks and CI dispatch. Actual Windows/WPF screenshots, same-SHA runtime/numerical validation, packaging and performance gates remain outstanding.
- SHA: commit containing this entry, subject `Guard physical terminal edits and finite placement storage [skip ci]`; exact pushed SHA in response. CI not dispatched; prior billing-blocked baseline does not establish current compilation or passing tests.
- Next: continue requirement-driven edit/route/history repairs and independent regression witnesses without padding; complete assertion inventory. Full same-SHA acceptance remains pending authorized execution and real WPF evidence.

## S08 — edit transaction, route and explicit input authority

Parent `60fa6f9`; independent continuation from that SHA. **3031 useful source additions / 16 useful removals**, with normalized paired unchanged/moved lines excluded. The latest independent **3000-line condition is met quantitatively**. Of these additions, **65 implement repairs, 2950 are authored regression source, 16 register cases**. This is not a readiness milestone or an assertion of passing tests.

### Newly identified findings (source repaired; executable evidence pending)

| Finding | Severity | Observed source path and local repair |
| --- | --- | --- |
| REL-020 | P1 | An edit callback could recursively Apply/Undo/Redo the same edit session, changing committed cursor/history before outer adoption. Refuse recursive mutation, release the guard in finally, compute revision before state mutation; independent snapshots remain readable. No cross-thread safety guarantee added. |
| REL-021 | P1 | Schedule/harness/frame parsers deleted CR characters, potentially concatenating numeric or identity fragments or swallowing commands after comments. Normalize CRLF and lone CR into row boundaries. Preserve deferred digital parser compatibility only; no digital simulation scope added. |
| REL-022 | P2 | Direct single-part movement or construction replacement retained obsolete workspace bendpoints despite changed actual endpoints. Clear controls only on routes touching changed endpoints; retain route identity, style and graph topology. Electrical-only replacement with unchanged endpoints retains authored controls. Existing rigid group transformation behavior is preserved. |
| REL-023 | P2 | Route color checked only integer zero, allowing other alpha-zero invisible colors. Check actual alpha channel. RouteNet also skipped appearance validation when existing routes already covered edges; share the same appearance preflight regardless of route creation. No new route style introduced. |
| REL-024 | P2 | Advertised iterable inventory limits were checked only after full materialization/enumeration. Reject at first excess point/assignment/net/route/timeline edge/initial record; dispose producer normally and retain existing immutable input-copy behavior. No runtime performance numbers claimed. |
| REL-025 | P1 | Primitive LocalEnd treated every unknown terminal as N. Require exact declared PinIds before geometry resolution for all existing construction kinds, retaining legitimate derived infrastructure origin behavior for declared pins without physical lead records. |
| REL-026 | P1 | Declared voltage-driver support could be lowered below an already-retained boundary via construction/coefficient/import paths, bypassing the operating boundary editor's check. Enforce support against initial and every prescribed plateau at the complete component construction boundary. This is input consistency, not source clipping or a changed electrical law. |

Compatibility risk requiring owner evidence: historical documents containing alpha-zero routes or contradictory declared driver support are now explicitly refused rather than silently retaining invisible/unsupported content. Valid same-net edits, partial-alpha colors, boundary-equal amplitudes, declared terminal identities, ordinary LF/CRLF input and existing digital frame formats remain covered by authored source witnesses only. No historical fixture migration or runtime acceptance is claimed.

### Authored regression coverage — all NotRun

Sixteen independently registered suites cover:

- History: source/snapshot/return-value isolation; exact before/after navigation; redo branching; callback invocation count; no-op/failure/invalid-result behavior; reentrant Apply/Undo/Redo; recovered guard; 48-receipt eviction; four-megacharacter document and eight-megacharacter receipt boundaries; byte-independent character-budget and aggregate eviction witnesses.
- Routing: actual-endpoint translation/rotation/replacement reconciliation; electrical-only and unrelated edit preservation; group control transformations; route removal on explicit disconnection/reassignment/removal; appearance, point, ID, mode and insulation-radius boundaries; warning-only stale-route inventory and graph authority.
- Text and boundary schedules: LF/CRLF/CR, comments and split-token refusal; dimensional invariant numeric grammar; explicit initial boundary; right-continuous edges; pulse/ramp/time-zero export distinctions; square generation, shift, attribution and bounds; mechanical command field/action semantics; deferred frame parser compatibility without digital execution.
- Bounded iterable inputs: exact maximum, first-excess stopping, one-pass consumption, disposal, caller-array/list isolation and producer exceptions. None of the authored iterators were executed here.
- Main edit workflow: explicit harness creation/application/route collisions; atomic later-row failure; merge/split reference and initial-potential rules; duplication with/without explicit connections; group selection/coordinate bounds; actual graph-backed route trees and idempotence.
- Physical authority: normalized retained identity, exact external pin inventory, unknown endpoint refusal, bind pose/topology, model map capacity and cloning, independently attributed body edits, actual terminal coordinates, plane support/clearance, analytic rectangular envelope transforms/separation and initial-setting persistence boundaries.
- Driver consistency: finite output resistance retained; declared support distinct from current EMF; existing and future timeline plateaus; coefficient support reduction; portable and full-document import refusal for contradictory support; boundary-equal positive cases. No solved response or physics conservation result asserted from execution.

### S08 mandatory status

- Completed implementation: nine existing production files repaired; sixteen regression files authored and registered; three tracking artifacts updated. No new families, PNs, instruments, physics or architecture rewrite.
- Latest independent output **3031/3000 met**; original-base cumulative (strict normalized-pair filtering) **6238 additions / 70 removals**. Full file-by-file ledger and difference from the earlier basic counting method are in `docs/lab/stabilization/LOC_LEDGER.md`. Documentation and line movement are not credited.
- Open severity inventory **P0=0 / P1=17 / P2=9 / P3=0**. All seven new source findings remain open pending authorized executable evidence, as do the previously source-repaired findings. Unknown defects are not implied absent.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weighted progress **7.5%**, unchanged. Newly executable-verified acceptance **0%**. Authored volume does not advance the 75/90/100 verification gates.
- Source inventory **187 Lab registrations / 184 eligible after three owner whole-case exclusions**; projected compiled core **476**, textual calls **477** with mutually exclusive CodeDom alternatives. These are source-derived inventories, not observed pass counts. Method/assertion-level adequacy inventory remains unfinished.
- Executed source inspection only: grammar for 26 C# files, ordinary-string scan and staged whitespace check. No C# compilation/member binding, test bodies, regression runs, `tools/static_checks.py`, solver, benchmark, runtime substitutes or CI dispatch, per explicit prohibition. All authored suites **NotRun**; actual Windows/WPF evidence still unavailable.
- Files: **26 C#** (nine production, sixteen suites, one host registration) plus baseline/CSV/ledger. No generated archives/datasets/test artifacts added; existing untracked deliverables preserved.
- Publication: commit containing this entry, subject `Harden physical edit transactions routes and bounded inputs [skip ci]`; exact pushed SHA reported after publication. Hooks disabled. No green-CI assertion; historical baseline CI billing block is not same-SHA build evidence, and no current rerun dispatched.
- Remaining/next: finish assertion-level inventory and continue requirement-driven lifecycle/route/contact workflow defects. Full same-SHA Debug/Release/analog/master/integration, independent numerical/reference/conservation witnesses, actual WPF interaction/screenshots, compatibility fixtures, performance/cancellation and packaging gates still require authorized owner execution. No RC-ready or 100% acceptance claim.

## S09 — jumper lifecycle snapshots and callback-safe contact adoption

Parent **bd72b2fe7fed1c68d8043d1a6bcb847cc649a143**. Independent continuation **3008 useful additions / 27 removals**, excluding comments, documents, generated output, formatting and normalized paired unchanged/moved source. **3008/3000 met quantitatively**: 86 production repair lines, 2908 authored regression/fixture lines, 14 registrations. No claim that these are production-only lines or passing evidence.

### Source findings and implemented repairs (all still open for executable verification)

| Finding | Severity | Source repair and residual boundary |
| --- | --- | --- |
| REL-027 | P1 | Workspace clones shared jumper parameter objects; board clones shared mutable electrical profile metadata. Introduced a domain-owned ParameterSpec.Clone contract, independent domain jumper/profile copies, and routed editing snapshots through it. Preserve immutable provenance, exact dimensions, support quantity/unit, optional bounds, frequency range, role, RGB, contacts, explicit cut dimensions and path intent. Clearance guards compare isolated profile values while retaining original-profile-reference replacement detection. No physics model or evidence-tier change. |
| REL-028 | P1 | Occupancy callbacks could alter expected sources or supporting frames during preparation/apply/undo, after initial validation. Capture before invoking providers; revalidate complete expected source values and frames afterward. Callback-free final contact pass detects part seats and peer wires introduced into an already-checked target by a later query. Batch private input snapshots precede callbacks; no partial candidate adoption on refusal. Independent callback mutations are not rolled back. This remains synchronous validation, not cross-thread isolation or a new architecture. External provider state that is not represented in workspace/seats remains provider authority. |
| REL-029 | P2 | ReplaceJumper dereferenced null before its controlled argument boundary. Explicitly reject null without modifying inventory. |
| REL-021 extension | P1, existing | Single/batch jumper geometry parsers also deleted lone CR. Normalize CRLF and CR into LF row boundaries; retain comment, token, field and budget grammar. No duplicate new finding counted. |
| REL-024 extension | P2, existing | Domain jumper bend constructor materialized an iterable before enforcing 256 controls. Consume incrementally, refuse at item 257 and dispose producer; retain finite local 10 m envelope. No benchmark claim or duplicate finding counted. |

Compatibility risk: callers that intentionally relied on shared profile/parameter object identity across clones must now edit the live authority explicitly. Valid copied values, attribution, legacy missing path mode and explicit direct polyline intent remain supported by authored source witnesses. Over-budget/nonfinite domain geometry is now refused earlier. No historical document migration or runtime compatibility acceptance is claimed.

### Coverage authored, not executed

Fourteen registered suites plus one shared fixture cover domain/workspace snapshots; all conductor inputs and support metadata; scalar/frequency evidence equality; profile clone/clearance invalidation; bounded/disposed input enumeration; single/batch text LF/CRLF/CR, comments, split tokens and block framing; final-state contact swaps and conflicts; apply/undo/redo cursor retention, branch/capacity/no-op boundaries; source deletion, frame movement, caller-candidate mutation, peer insertion and late seating during callbacks; coordinate transforms, functional bend operations and explicit cut-length independence. Test bodies include retained-model analytic assertions but **none were evaluated here**; they are not solver/reference/visual evidence.

### S09 mandatory status

- Completed implementation: eleven existing production files repaired; fourteen regression suites and one fixture authored; host registration and CSV/baseline/ledger updated. No families, PNs, instruments, physics or architecture rewrite added. Existing switching/power analog scope remains required; digital remains compatible/deferred.
- Independent useful output **3008/3000**; original-base recomputed cumulative **9247 additions / 97 removals**. Full file-by-file accounting: `docs/lab/stabilization/LOC_LEDGER.md`.
- New findings: **2 P1 + 1 P2**, all source-repaired but not closed. Two existing findings extended without double-counting. Open severity inventory **P0=0 / P1=19 / P2=10 / P3=0**. Unknown defects are not implied absent.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights remain 8/10/12/20/10/12/10/8/5/3/2. Weighted progress **7.5%**, unchanged; newly executable-verified acceptance **0%**. No advancement to 75/90/100 evidence gates.
- Source inventory **201 Lab registrations / 198 eligible after three owner whole-case exclusions**; projected compiled core **490**, textual calls **491** with mutually exclusive CodeDom alternatives. Not pass counts. Assertion-level adequacy inventory remains incomplete.
- Executed only source grammar/member inspection and whitespace inspection; grammar errors **0 across 27 C# files**. No C# compilation/type binding. All new regressions **NotRun**. Builds, tests/regressions, `tools/static_checks.py`, solver, runtime substitutes, benchmarks and CI dispatch explicitly skipped by owner instruction. Real WPF interaction/screenshots remain unavailable.
- Files: **27 C#** (eleven production, fourteen suites, one fixture, one host) plus three tracking artifacts. No generated datasets/archives/runtime output added. Existing untracked deliverables preserved.
- Publication: commit containing this entry, subject `Isolate jumper snapshots and revalidate callback transactions [skip ci]`; exact pushed SHA in response. Hooks disabled. CI not dispatched; historical billing-blocked run at 515363f is not same-SHA validation.
- Remaining/next: continue retained construction metadata and physical edit lifecycle source repairs, finish assertion-level adequacy inventory. Same-SHA Debug/Release/analog/master/integration, independent numerical/reference/conservation, actual WPF workflows/screenshots, persistence compatibility, performance/cancellation and packaging still require authorized execution. This batch does not establish stable RC readiness.

## S10 — retained scalar metadata and numeric representability

Parent **754972677522a441024a99ddb6a4e8636e3f4215**. Independent continuation **3008 useful additions / 35 useful removals**; **3008/3000 met quantitatively**. Breakdown **95 production + 2899 authored regression/fixture + 14 registrations**. Documentation, comments, old batches, generated artifacts and normalized paired unchanged/moved source are excluded. This volume does not establish passing behavior.

### Findings and implemented source repairs — executable closure still pending

| Finding | Severity | Repair and boundary |
| --- | --- | --- |
| REL-030 | P1 | ParameterSpec validated only nominal finiteness, allowing NaN/infinite uncertainty endpoints; validity ranges allowed nonfinite endpoints and fully open ranges accepted NaN/infinite queries; frequency maximum could be infinite. Require finite numerical corners/explicit bounds and finite membership queries. Preserve null as the only open-bound encoding, finite signed/extreme/subnormal parameters, scalar singleton support and strictly positive finite frequency intervals. |
| REL-031 | P1 | Primitive and InstrumentedInputs snapshots relabeled retained support quantity/unit through ValidWithin. Their JSON scalar fields could not encode one-sided or explicitly unbounded support losslessly. Use domain Clone and an optional strict validitySupport extension retaining quantity/unit/null bounds; retain legacy paired fields and reject conflicts. Read old complete pairs and absent pairs; continue refusing legacy ambiguous half-pairs. No frequency-dependent scalar law enabled. Writers reject unsupported frequency metadata and over-budget support labels rather than silently losing them. |
| REL-032 | P1 | Engineering-number entry treated underflowed nonzero significands as explicit zero, including after SI prefix multiplication. Refuse a zero result with a nonzero significand; preserve explicit signed zero/exponent-zero and representable nonzero subnormals. Existing dimensional/unit/prefix grammar remains authoritative. No new formula evaluator or physical law added. |
| REL-033 | P2 | Public draft uncertainty text had no character budget before numeric parsing. Apply the existing 120-character numeric-field budget before parsing, retaining finite 0..100 plain percentage semantics. |
| REL-024 extension | P2, existing | InstrumentedInputs materialized arbitrary rule/value sequences before checking 100-item limits; Educational did likewise. Reject at item 101, dispose iterators, copy arrays and retain exact-law validation. Primitive terminal inventory stops at required pin count plus one before existing exact-coverage checks. No benchmark claim or new finding double-count. |
| REL-027 extension | P1, existing | Winding replacement returned the original mutable ParameterSpec on numerical no-op. A shared domain WithExactValue now returns an independent no-op snapshot preserving original uncertainty/evidence, or an explicit exact changed value retaining complete support dimensions/frequency metadata. Existing winding and retained instrumented replacement adapters delegate to it. No-op remains compatible with a null new-evidence argument; changed value requires attribution. |

Compatibility risks requiring owner evidence: global nonfinite parameter/support sentinels now fail at construction; use explicit null open validity bounds rather than infinity. New records with retained support include an additive validitySupport property; old strict readers may reject this extension (forward compatibility is not claimed). Current readers accept old complete/absent pair records; legacy one-sided records without explicit metadata remain refused. No historical fixture migration or executable roundtrip acceptance is claimed. Scalar primitive and instrumented contracts still refuse frequency-dependent inputs. Foreign support annotations retain their existing membership semantics; this repair preserves metadata rather than redefining its physical interpretation.

### Authored regressions — all NotRun

Fourteen registered suites plus a shared fixture cover: all scalar corners/finiteness/order/exactness; signed/extreme/subnormal values; open/closed/singleton support and nonfinite queries; replacement no-op identity/evidence/uncertainty isolation; scalar metadata codec positive/negative/conflict/size/required-member/duplicate-key cases; primitive and instrumented strict persistence; independently retained body, actual pin endpoints, fixture, source drive, node mapping and package evidence; one-pass/infinite/throwing/disposed producer budgets; engineering-number underflow/overflow/SI prefix/unit/culture/error recovery; draft text/reset/search/source/uncertainty/review/commit boundaries; atomic later-row refusal and unchanged-evidence preservation. Existing switching/power instrumented families are included in authored canonical-record witnesses, not silently excluded. No test, numerical assertion or producer fixture was executed.

### S10 mandatory status

- Completed implementation: **nine production C# files** (eight existing plus one narrow scalar validity DTO/helper), **fourteen suites**, **one shared fixture**, host registrations and three tracking artifacts. No new component families, PNs, instruments, physics or architecture rewrite. Existing analog including switching/power remains required; owner-deferred digital scope unchanged.
- Independent useful output **3008/3000**; original-base recomputed cumulative **12255 additions / 132 removals**. File-by-file accounting in `docs/lab/stabilization/LOC_LEDGER.md`.
- New findings **3 P1 + 1 P2**; all source-repaired but remain open pending executable evidence. Two existing findings extended without duplicate counting. Open severity inventory **P0=0 / P1=22 / P2=11 / P3=0**; unknown defects are not implied absent.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights remain 8/10/12/20/10/12/10/8/5/3/2. Weighted progress **7.5%**, unchanged; newly executable-verified acceptance **0%**. No advancement to 75/90/100 evidence gates.
- Source inventory **215 Lab registrations / 212 eligible after three owner whole-case exclusions**; projected compiled core **504**, textual calls **505** with mutually exclusive CodeDom alternatives. These are source inventories, not pass counts. Assertion-level adequacy inventory remains incomplete.
- Executed source inspection only: grammar errors **0 across 25 C# files**, member/constructor reading and whitespace check. Not C# compilation/type binding. Explicitly skipped by owner instruction: builds, tests/regressions, `tools/static_checks.py`, solver, runtime substitutes, benchmarks and CI dispatch. All fourteen new suites **NotRun**. Actual WPF interaction/screenshots remain unavailable.
- Files: **25 C#** (nine production, fourteen suites, fixture and host) plus three tracking artifacts. No generated runtime output, archive or dataset added; existing untracked deliverables preserved.
- Publication: commit containing this entry, subject `Preserve retained scalar support and reject nonrepresentable inputs [skip ci]`; exact pushed SHA reported after publication. Hooks disabled; CI not dispatched. Historical billing-blocked CI at 515363f is not current same-SHA validation.
- Remaining/next: continue source-level parameter/persistence lifecycle defects and complete assertion adequacy inventory. Full same-SHA Debug/Release/analog/master/integration, independent numerical/reference/conservation checks, actual Windows/WPF workflows/screenshots, persistence compatibility fixtures, performance/cancellation and packaging acceptance still require authorized owner execution. No stable-RC or 100% readiness claim.

## S11 — package cardinality, physical identity and review boundaries

Parent **3f6c686e0194aea3a2034c4e18a1cbf55afa3ca9**. Independent continuation **3002 useful additions / 7 useful removals**, **3002/3000 met quantitatively**. Normalized per-file line multisets exclude blank/comment/directive/punctuation-only and paired unchanged/moved lines; all documents and earlier work excluded. Breakdown **17 production + 2968 authored regression/fixture + 17 host registrations**. This is predominantly authored regression code, not 3002 lines of new production behavior or passing evidence.

### Source findings, not executable closure

| Finding | Severity | Implemented repair |
| --- | --- | --- |
| REL-034 | P1 | Analog RequirePins accepted repeated expected names that could conceal a missing physical terminal. Require exact ordinal distinct coverage while permitting reordered complete coverage. Inline names now reject missing/duplicate names before geometry construction. |
| REL-035 | P1 | Main-project initial-condition keys accepted strings that NetId rejects, leaving latent lookup/prune/validation failures. Validate actual NetId at construction, refuse empty typed lookup and null prune graph eagerly, even for empty inventory. Existing 300-character budget and ordinal identity remain. |
| REL-036 | P2 | Envelope report validated margin only inside pair intersection: empty/singleton reviews accepted NaN, infinity or negative margins. Validate finite nonnegative margin before physical inventory traversal at every cardinality. |
| REL-037 | P1 | Educational connector multiplied arbitrary signed path count by two before validating range. Under unchecked arithmetic -2147483647 aliases two endpoints and could become a valid one-path physical package. Validate existing 1..16 connector-path support before multiplication. Fixed nonconnector contracts remain unchanged. |
| REL-024 extension | P2, existing | Reuse bounded materialization for analog package pins/names/coverage and instrumented package pins; stop at item 33, dispose enumerators and retain copied immutable inventories. Existing family contracts remain authoritative; no new family or topology. |

Seventeen registered authored suites plus shared fixture cover package exact coverage, cardinality/budgets, one-pass/infinite/failing producers and disposal, external collection fast-path traps, read-only snapshots, explicit physical anchor/endpoint/material/aperture/motion contracts, existing switching/power package inventory, signed path arithmetic, initial identities/state/time support, graph pruning/reference semantics, strict JSON positive/negative/duplicate/required-member cases, transformed AABB corners/placement/separation and finite-segment/radius boundaries. **All NotRun**. Generic materialization tests inspect internal helper contracts without executing them. No new digital inclusion; owner-deferred scope remains compatible.

### S11 mandatory status

- Completed source implementation: five production files, seventeen suites, one shared fixture, host registration and three tracking artifacts; **24 C# + 3 tracking files**. No generated source, dataset or runtime archive. Historical untracked deliverables preserved.
- Independent useful delta **3002 additions / 7 removals**. Recomputed original stabilization base 515363f9987a0bd87b98dd7ffd80875a560e75f8 cumulative **15255 additions / 138 removals**. Overlapping-file diffs are recomputed, not totals added blindly. File accounting in LOC_LEDGER.md.
- New findings **3 P1 + 1 P2** remain open pending executable evidence, despite implemented guards. Existing bounded-enumeration finding extended without double count. Open inventory **P0=0 / P1=25 / P2=12 / P3=0**; undiscovered defects remain unknown.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights **8/10/12/20/10/12/10/8/5/3/2**; weighted discovery-inclusive progress **7.5%**, unchanged. Newly executable-verified acceptance **0%**; no readiness advancement from source volume.
- Source inventory **232 Lab registrations / 229 eligible after three exclusions**; projected compiled core **521**, textual calls **522** with mutually exclusive CodeDom alternatives. Not pass counts. Assertion adequacy inventory unfinished.
- Source grammar inspection **24 C# files, zero parse errors**; constructor/member source reading and whitespace checks only. No compilation/type binding. Explicitly skipped by owner instruction: build, tests/regressions, tools/static_checks.py, solver/runtime substitutes, benchmarks and CI dispatch. Actual WPF runtime/screenshots unavailable.
- Compatibility risks: malformed previously storable initial keys and overflow-aliased connector counts now fail immediately; callers relying on duplicate expected pin names now fail. Valid reordered complete analog coverage and all existing package-family contracts retained in authored witnesses, not demonstrated by execution. No physics/PN/instrument/family/architecture expansion.
- Publication: commit containing this entry, subject `Bound physical package inventories and validate exact terminal coverage [skip ci]`; exact SHA reported after push. Hooks disabled; no CI dispatch. Historical billing-blocked CI at 515363f is not same-SHA green validation.
- Remaining/next: continue retained package/persistence lifecycle inspection and assertion adequacy inventory. Authorized same-SHA Debug/Release/analog/master/integration, independent numerical/reference/conservation checks, actual Windows/WPF workflows/screenshots, legacy persistence fixtures, performance/cancellation and packaging remain necessary. No stable RC claim.

## S12 — coupled/switch construction budgets and lossless retained support

Parent **64511aff476b085880f23f586a0af227095d3cc1**. Independent continuation **3002 useful additions / 45 useful removals**, **3002/3000 met quantitatively**. Same normalized per-file source-line multiset method excludes paired unchanged/moved lines, blanks, comments, directives, punctuation-only lines, generated material, docs and previous batches. Breakdown **33 production + 2952 authored regression/fixture + 17 registrations**. The output is predominantly regression witnesses, not 3002 lines of new production functionality or passing evidence.

### Source findings and repairs — not executable closure

| Finding | Severity | Source repair |
| --- | --- | --- |
| REL-024 extension | P2, existing | Isolated family packages, switch package pins, connector paths, relay/transformer coefficients, coupled fixture inputs, thyristor/fuse/phototransistor-opto coefficients materialized arbitrary producers before validating limits. Reuse bounded enumeration with exact existing family/rule budgets (switch 136, connector paths 16), stop at first excess item and dispose iterators. Existing exact inventories and cross-coefficient physics constraints remain authoritative. |
| REL-031 extension | P1, existing | Relay, transformer, thyristor, fuse, optocoupler and coupled fixture snapshots recreated validity with the parameter name/unit, silently losing independently retained support labels. Use domain Clone to retain support dimensions and ownership. Transformer and coupled JSON gain optional strict ScalarValidityRecord metadata, preserving open/singleton/explicit unbounded annotations and rejecting conflicting legacy/explicit authorities. Existing paired/absent legacy fields remain readable. |
| REL-038 | P1 | Connector ResistanceSlope returned zero immediately for an unmated path, bypassing index and insertion-depth validation. Validate through existing Resistance for either state, then return zero for valid open leakage or the existing linear coefficient for engaged metal. No resistance law or hysteresis threshold changed. |
| REL-039 | P2 | Transformer import leaked raw JsonException for malformed/wrong-shaped/required-member input while semantic refusals used ArgumentException. Wrap parse/deserialize failures at the public argument boundary, preserve the original exception and parameter name, and adopt no partial construction. |

Compatibility risks needing owner evidence: new support metadata is an additive property in the existing schema; older strict readers reject it when nonnull, so forward compatibility is not claimed. Legacy absent or complete paired bounds remain readable. Previously accepted legacy half-pairs now require explicit support metadata and are refused rather than ambiguously normalized; no historical migration run is claimed. Source error type for malformed transformer input deliberately becomes ArgumentException with JsonException inner cause. Callers passing invalid open-connector index/depth now receive a refusal instead of a plausible zero. Producers beyond existing documented budgets now fail eagerly. All family/power/switching inventory witnesses remain unexecuted.

### Authored coverage — all NotRun

Seventeen registered suites and a shared fixture cover: isolated and switch pin/cardinality/geometry contracts; all existing coupled family physical pin names, numbers, styles and separate evidence; connector path producer limits, isolation, actual package fit, open/engaged slope support and hysteresis endpoints; relay/transformer/coupled model and fixture producer disposal, exactness, dimensional rules and snapshot isolation; retained support quantity/unit/open/singleton boundaries and per-row evidence; transformer/coupled positive/negative strict JSON, duplicate/required/unknown/type/size/enum conflicts and canonical record witnesses; relay hard-stop/coil/contact constraints and transformer body/core/winding constraints. These tests author algebraic and geometry assertions but the agent did not evaluate them or invoke any solver.

### S12 mandatory status

- Completed source implementation: **eleven production C# files**, **seventeen suites**, **one shared fixture**, host registrations and three tracking artifacts: **30 C# + 3 tracking files**. No new component family, PN, instrument, physical law or architecture rewrite. Existing switching/power remains required; owner-deferred digital scope unchanged.
- Independent useful source output **3002 additions / 45 removals**. Original-base recomputed cumulative **18257 additions / 183 removals** against 515363f9987a0bd87b98dd7ffd80875a560e75f8; overlapping files recomputed, not blindly summed. File accounting in LOC_LEDGER.md.
- New findings **1 P1 + 1 P2**, plus two existing findings extended without double count; all remain open pending executable evidence. Open inventory **P0=0 / P1=26 / P2=13 / P3=0**, undiscovered defects unknown.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights **8/10/12/20/10/12/10/8/5/3/2**. Weighted discovery-inclusive progress **7.5%**, unchanged; newly executable-verified acceptance **0%**. Source volume does not establish RC readiness or advance 75/90/100 gates.
- Source inventory **249 Lab registrations / 246 eligible after three owner exclusions**; projected compiled core **538**, textual calls **539** with mutually exclusive CodeDom alternatives. Not pass counts. Assertion-level adequacy inventory unfinished.
- Source inspection only: **30 C# files, zero tree-sitter grammar errors**, constructor/member source reading and whitespace check. Not compiler/type-binding validation. Explicitly skipped by instruction: builds, tests/regressions, tools/static_checks.py, solver/runtime substitutes, benchmarks and CI dispatch. All seventeen suites **NotRun**. Actual Windows/WPF interaction/screenshots unavailable.
- Publication: commit containing this entry, subject `Preserve coupled construction support and bound retained producers [skip ci]`; pushed SHA reported afterward. Hooks disabled. No CI dispatched; historical billing-blocked CI at 515363f is not current same-SHA evidence.
- Remaining/next: inspect retained switch/construction binding and persistence lifecycle boundaries; finish assertion adequacy audit. Same-SHA Debug/Release/analog/master/integration, numerical/reference/conservation evidence, actual Windows/WPF workflows/screenshots, legacy persistence compatibility/migration, performance/cancellation and packaging still require authorized owner execution. No stable-RC claim. Historical untracked deliverables preserved.

## S13 source increment — 2026-12-06

Baseline `f4e77cdecf0a9eee00a4fbdcfefd43d5cfa6e3e5`; independently useful source delta 3005 additions / 12 removals across 24 C# files. Three production repairs: clone switch scalar inputs/exports and reject nonrepresentable frequency support; bound routes/closed positions/bounce/command producers; preserve optional scalar validity support in switch records and reject malformed document/provenance shapes. Nineteen authored suites registered; inventory 268 entries, all new entries NotRun. No new family, PN, instrument or physics.

REL024 (P2 producer budgets) and REL031 (P1 retained support/portable parity) receive additional source repairs, not closure. No independently confirmed new defect ID; open severity ledger unchanged P0=0/P1=26/P2=13/P3=0. Same-version optional support remains a forward-reader compatibility risk. Member/assertion review incomplete, and grammar does not establish compiler binding.

Progress unchanged: WP01=25%, WP02=25%, WP03=25%, WP04–WP11=0%; weights 8/10/12/20/10/12/10/8/5/3/2, weighted 7.5%, executable verification 0%. No WP completed in this increment; all 11 acceptance packages remain open. Source implementation is distinct from acceptance.

Executed: source reading, normalized LOC accounting, grammar-only parsing, whitespace inspection. Skipped by owner instruction: build, tests, regression/static battery, solver, runtime substitutes, CI dispatch. Actual WPF, analog master/integration, numerical references, workflow/persistence migration, performance and packaging remain unverified. Existing billing-blocked CI is not current-SHA evidence. No RC claim. Next: finish source assertion audit, then owner-authorized same-SHA compilation/targeted/full analog and WPF verification when execution is permitted. Publication SHA recorded in delivery report.

## S14 — represented clocks and bounded switch evidence values

Independent parent `29e01a927501ba853b29e7a90d6c5209632ae65e`; **3009 useful source additions / 9 removals**, recomputed cumulative **24271/204** against 515363f9987a0bd87b98dd7ffd80875a560e75f8. Three existing production files, 22 authored suites, shared fixture, host and three tracking files (27 C# + 3 tracking). No new family, PN, instrument, physical law or architecture rewrite. Analog switching/power remains mandatory; digital deferral unchanged.

### Source findings (all open; no executable closure)

| Finding | Severity | Repair in source |
|---|---|---|
| REL-040 | P1 | Derived edge IDs concatenated two individually valid 120-character identities, exceeding downstream ID budgets. Use short invariant ordinal IDs while retaining full separate command/route attribution. |
| REL-041 | P1 | Plans could publish unreachable horizons beyond the supported query clock, or collapse positive delays/bounce/motion and distinct bounce fractions into zero/coincident route clocks. Refuse nonrepresentable additions and non-increasing same-route transitions; allow intentional simultaneous distinct-route events and explicit zero intervals. Direct motion queries now share plan clock bounds. |
| REL-042 | P2 | Educational examples used fixed clock spacing despite editable slow settling, and overdrive exceeded the ten-tesla command limit for valid high pickup thresholds. Conservatively extend spacing, bound example field only (not source threshold), validate null model and unknown public default-style queries. |
| REL-043 | P2 | Physical distance squared finite coordinates into infinity/zero, and interpolation overflowed opposite-sign endpoint differences. Use scaled norm and sign-aware convex interpolation with exact endpoint returns; explicitly refuse unrepresentable distances. Standalone edge/pose values now enforce existing ID/time/pole/normalized/angle support. |
| REL-024 extension | P2 existing | Enforce 4096 derived-edge budget during allocation rather than after building the complete list. Not counted as another finding. |

Twenty-two suites cover physical point/segment arithmetic, pin endpoints and binding, public edge/pose constraints, maximum source identity attribution, query/settling clock endpoints and floating precision, all current educational style/action examples, slow timing and magnetic hysteresis endpoints, kinematic shape/snapshot authority, symbolic dwell partitions/duty/transfer/bounce, physical inspection and invariant CSV/report exports, strict portable null/type/required/unknown authority fields and reconstruction. All **NotRun**. Source review corrected the new optional-evidence assertions to respect Provenance's existing null-to-empty normalization. These are authored specifications, not evaluated numerical/reference or WPF evidence. S13 assertion adequacy review remains incomplete.

### Mandatory status

- Completed implementation: three production files repaired; 22 suites registered, fixture and tracking updated. Independent quantitative >=3000 condition met, predominantly authored regression code. No WP accepted or closed; all 11 acceptance packages remain open.
- New source findings: 2 P1 + 2 P2. Open ledger **P0=0 / P1=28 / P2=15 / P3=0**; unknown defects not implied absent. No defect marked verified fixed.
- WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights 8/10/12/20/10/12/10/8/5/3/2. Weighted **7.5% unchanged**, newly executable-verified acceptance **0%**. No movement to 75/90/100 gates.
- Inventory **290 Lab registrations / 287 eligible** after three owner whole-case exclusions; projected compiled core 579/textual 580 including mutually exclusive CodeDom alternatives. Inventories are not passes; assertion adequacy incomplete.
- Executed only source reading, normalized LOC accounting, grammar parsing (27 C# files, zero parse errors) and whitespace inspection (clean). No build, tests/regressions, tools/static_checks.py, solver, runtime substitutes, benchmark or CI dispatch; all skipped per owner instruction. Actual WPF/runtime/screenshots absent. Grammar is not compiler/type-binding validation.
- Compatibility: derived IDs change but remain reconstructed (not persisted authority); consumers must use separate route/command attribution. Malformed direct value objects and positive intervals below clock resolution now refuse rather than silently normalize. Standalone unrepresentable distances now throw ArgumentException instead of publishing infinity. Example timing extends only when required by conservative settling bound. Same-version S13 validity extension forward-reader/migration risk remains open.
- Publication subject `Guard represented switch clocks and preserve bounded geometry arithmetic [skip ci]`; exact pushed SHA in delivery report. Hooks disabled; no CI dispatch or same-SHA green evidence. Historical billing-blocked CI does not validate this change. Existing untracked deliverables preserved.
- Next: continue source/member/assertion adequacy review (including S13), then only with execution authorization obtain same-SHA Debug/Release, analog/master/integration and independent numerical/reference/conservation evidence, actual Windows/WPF workflows/screenshots, persistence/migration compatibility, performance/cancellation and packaging. No stable-RC claim.

## Owner-reported compile blocker correction after S14 (2026-12-06)

Owner supplied a Windows Release build log: restore completed, Charting.Native succeeded, Core failed with four errors (three CS1503 in CoupledModelInventoryBoundaryTests at 126/134/142, one CS0103 in AssemblyDriveBoundaryTests at 222). Exact built SHA was not supplied; do not attribute the log to a specific SHA or treat it as test execution.

REL-044 (P1, open): authored SelfTest source prevented compilation. Local `Evidence()` hid the statically imported CoupledBoundaryFixture.Evidence provenance field, producing method-group arguments; rename the local case and invocation to `EvidenceRetention`. Add missing Lab.Analysis namespace import for PhysicalAssemblyJson.Read. No tests removed or disabled, no new family/physics or runtime behavior. Source repair is not verified compiler closure. Open inventory P0=0/P1=29/P2=15/P3=0.

This is a narrow response to the four reported errors, not a renewed >=3000-line continuation: 3 meaningful source additions / 2 removals against 242db070651814f0e8f6384ede2e9c6d9b5abcae, two C# files plus three tracking artifacts. Source declarations/signatures inspected, two-file grammar parse found zero errors and whitespace inspection clean. No agent build/test/regression/static_checks/solver/runtime substitute/CI dispatch. Suites remain NotRun; owner build failure is separate evidence.

WP01/02/03 each25%, WP04–11 zero; weights8/10/12/20/10/12/10/8/5/3/2, weighted7.5% unchanged, no WP completed, all11 acceptance packages open. No same-SHA green build/CI or RC claim. Next: compiler confirmation when execution is authorized, then remaining source assertion audit and same-SHA analog/master/integration/numerical/WPF/persistence/performance/packaging evidence. Publication uses hooks disabled and [skip ci]; exact pushed SHA in response.

## Owner Circuit Laboratory failure-log correction (2026-12-06)

Owner reported Core self-test **53984 passed assertions / 29 failures**, Circuit Laboratory **287 of 579 core cases ran**, skips **292 core + 7 external** (289 section-filter, 3 product-scope). These are owner-run aggregates, not agent execution, full-master success, or current-SHA CI evidence. Executed SHA not supplied. Twenty-five listed exceptions share catalog initialization root cause, two exceptions concern typed JsonNode fixture reads, and two failures concern incorrect temperature-law refusal expectations. The runtime log demonstrates a runnable binary, but does not establish same-SHA closure of REL-044.

| Finding | Severity | Source correction, pending rerun |
|---|---|---|
| REL-045 | P1 | CircuitLabScope includes ExternalRampPwm/HBridgeDriver, while AnalogCatalogTaxonomy omitted both. Shared Lazy catalog initialization threw, cascading through 25 listed catalog/edit/review cases. Add explicit power-family classifications without changing owner digital exclusion or catching/ignoring classification errors. Extend existing catalog suite to check all actual eligible IC rows, PWM/H-bridge presence/taxonomy, repeated catalog construction and deferred row refusal. |
| REL-046 | P2 | Primitive/instrumented persistence fixtures created JsonValue<int> then demanded GetValue<double>; use double literals for lower and analogous upper conflict mutations. Reader conflict assertions remain unchanged. |
| REL-047 | P2 | Two switch tests incorrectly called alpha=-0.02 nonpositive at 70 C: 1-0.02*(70-25) remains positive. Retain positive acceptance witness at 70 C and refuse zero/negative endpoints at 75/80 C in both direct and JSON paths. No physics or production law changed to satisfy a wrong assertion. |

Narrow failure-log repair, not a renewed >=3000 continuation. Parent 2206ff6a8036a35af5f546cad36d5157d78591e8. Useful source delta **53 additions / 5 removals**: six C# files (one production, five existing test suites), plus three tracking artifacts. No test removed, disabled, scope-skipped or declared passing. No new suite registration; inventory remains290, eligible287. A previous uncaught fixture failure may have hidden later failures, so 29 is not a guarantee of exhaustive defects.

Source grammar: six C# files, zero parse errors; whitespace clean; inspected included scope, actual variant enumeration, parameter law and JsonNode storage types. No agent build/test/regression/static_checks/solver/runtime substitute/CI dispatch. Existing suites have owner failure evidence; new/modified assertions remain NotRun by agent and unverified after repair. Open severity inventory **P0=0/P1=30/P2=17/P3=0**, no source-only closure.

WP01=25%, WP02=25%, WP03=25%, WP04–11=0%; weights8/10/12/20/10/12/10/8/5/3/2; weighted7.5% unchanged. No WP completed, all11 acceptance packages remain open; no RC or same-SHA green CI claim. Remaining: authorized confirmation of these repairs, complete source assertion adequacy and full analog/master/integration/numerical/WPF/persistence/performance/packaging acceptance. Publish with hooks disabled and [skip ci], exact SHA in response; preserve deliverables.

## Incomplete DIP-carrier / retained movement continuation checkpoint (2026-12-06)

**Not a completed >=3000-line continuation.** Baseline remains `47831e34711c868c18e83e35aeb4cc1230e93323`; this checkpoint contains **1228 normalized useful source additions / 35 removals across 28 C# files**, excluding documentation. The shortfall is **1772 useful source additions**; do not reset the baseline or count historical batches toward it. All-library movement/seating and realistic-graphics acceptance remain unfinished. Publication preserves work; it is not a declaration that the user's requested continuation is complete.

### Source changes retained

- Separate immutable DIP carrier with complete, ordered device-pin/header mapping, explicit 2.54 mm default pitch and four-pitch row separation across the standard board trench. Custom actual-board pitch and integral row gap remain explicit. PCB, original-body lift and separate square headers have distinct dimensions; aperture clearance uses the square header's circumscribed radius. Existing original construction, constitutive laws and graph terminal identities remain unchanged. Moving mated connectors are explicitly unsupported by automatic rigid adaptation, not silently deformed.
- Persist carrier separately from original device construction. Validate every ordered mapped pin on load, reject unknown carrier fields and invalid/off-lattice dimensions, omit the extension for bare devices. Older strict readers cannot consume carrier-bearing records; cross-version migration compatibility is not established. Carrier compatibility now checks original package geometry as well as pin names; construction edits cannot silently renumber attached headers.
- Retained insertion tries actual original fixed leads first, then a separate carrier. Automatic candidates require independent copper strips *before* the candidate cap, rather than exhausting the cap with same-strip shunts. Carrier seating checks square-header clearance, exact rigid endpoints and conservative retained-part body overlap. Search is bounded, not a proof that no placement exists. No lead stretching or fallback first-two-pin mapping.
- Pointer preview detaches only its render snapshot; retained drop uses transactional detach/move/reseat. Failed board drops return the original document. Off-board drops explicitly detach seating while retaining named graph nets. Keyboard move and rotation no longer enter native-only template paths for retained parts. Seated free rotation is explicitly refused pending detachment; this is not an implemented rigid seated quarter-turn workflow.
- Wire endpoints and terminal picking use actual carrier headers, including after an accepted solver publication. Render original device raised above a separate green PCB with header spacers, pads, ideal fanout, numbering and pin-one marker. Advanced retained-part editor can attach/remove a carrier and inspect its mapping; its preview and atomic scene-adoption preflight include the carrier.
- Source-authored moulded/bevelled IC bodies, seams, pin-one details and educational markings; switch mounting collars, nuts, bezels, lever fasteners, slide slots and shaped/ribbed actuators. These are WPF geometry changes, **not screenshots or verified realism**. Main retained rendering defaults to external package view; cutaway logic remains available. No manufacturer CAD, ratings or additional electrical physics inferred.

### Authored regression inventory and evidence limits

Five newly registered suites: carrier mapping, dimensions, persistence, editing and seating; shared source fixture exercises existing timer/comparator/PWM/H-bridge constructions and explicit resistor geometry. Suites cover ordered full mapping, exact endpoints, pitch/gap refusals, square-header clearance, canonical persistence, wrong/duplicate maps, immutable edits, rigid movement, transactional refusal, actual-hole seating, independent copper strips, detachment and remounting. **All NotRun.** Source registration inventory is now **295 cases / 292 eligible**, adding five to the previous 290/287 inventory. Historical owner counts do not cover these suites.

Grammar-only C# parsing: **28 changed source files, zero error-bearing files**. Declaration/member and whitespace inspection performed. No build, test, regression, solver, runtime substitute, static-check battery, `tools/static_checks.py`, CI dispatch, WPF probe or benchmark executed. Grammar is not compiler/type correctness or proof that the new assertions pass.

Owner separately reported **94552 passing assertions / zero failures**, Circuit Laboratory **287 of 579**, skips **292 core + 7 external**. Exact tested SHA was not supplied. This is preserved as owner section evidence only; it predates these changes and cannot establish their correctness, master/integration coverage, same-SHA CI, numerical validity, WPF appearance or an RC.

### Open work / no acceptance uplift

- REL-048, P1: requested all-library movement and reliable compatible seating audit remains incomplete. Moving connector adaptation is explicitly refused; native/retained interaction, mixed native-body collision checks, bounded-search exhaustion, seated rotation workflow, snap-distance behavior, multi-board selection and UI drag/cancel/undo require further source work and eventual authorized runtime verification. No claim that all approximately 159 entries seat or move correctly.
- REL-049, P2: carrier and IC/switch visuals have no actual Windows/WPF acceptance evidence. Pin visibility/occlusion, labels, performance, publication playback, selection, full-package fit and persistence reopening remain unverified.
- Complete the remaining **1772 useful source additions** with substantive repairs/adequate regressions, not generated catalog-row padding; continue counting against the same baseline. Revisit collision/candidate policy and connector semantics without changing original laws or inventing pin relocation.
- Existing source assertion audit and all same-SHA analog/master/integration, independent numerical/reference/conservation, persistence/migration, actual WPF workflow/screenshots, performance/cancellation and packaging gates remain open. Open severity inventory becomes **P0=0/P1=31/P2=18/P3=0**, with no source-only closures.

WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights **8/10/12/20/10/12/10/8/5/3/2**; weighted discovery-inclusive progress **7.5%, unchanged**. Newly executable-verified acceptance **0%**. No 50/75/90/100 milestone granted for this incomplete source checkpoint; no WP completed, no stable RC. Publish on the existing branch, hooks disabled and `[skip ci]`; exact pushed SHA in response. Untracked `deliverables/` preserved.

## S15 — retained rigid motion and bounded seating (2026-12-06)

**Independent continuation minimum met in source volume:** baseline `e5c72927edc2c1806a5bae1cef93764d5c42e631`, **3093 normalized useful additions / 44 removals in 37 C# files**. Of the additions, **529 are production** and **2564 are authored regression/fixture/registration source**. The earlier incomplete checkpoint's 1228 additions are excluded from this independent count. Documentation, comments, blanks, punctuation-only lines and whitespace-only rewrites are excluded. This is not executable acceptance and does not close all-library readiness.

### Production repairs

1. Shared rigid geometry validates mutable poses, complete body/header workspace bounds, actual board-local transforms, exact named-hole assignments and consistent insertion depth. Angular difference uses finite trigonometric products rather than overflowing direct subtraction; transformed endpoints follow the same represented trigonometry as existing geometry. Depth review checks the entire terminal depth range, not a chain of adjacent differences.
2. Transactional retained motion supports free translation, board-local lattice stepping, world-direction keyboard nudges, explicit detach-to-bench and exact seated rotation/reseating. Keyboard nudges no longer fall back to native-only footprints or silently snap back to the old column. Tiny directional input chooses an actual lattice axis rather than an unrequested diagonal jump. Seated movement cannot alter insertion depth or assign partial contacts. A quarter-turn that points headers into the trench is refused; a geometrically valid half-turn keeps named pins and adopts their new real holes. Refusal leaves the original document intact.
3. Destination selection uses actual rotated/translated board extents under the drop, not merely the active-board hint. A unique other board can receive the part; overlapping boards require an explicitly selected matching destination. Bench drops detach actual seats and board-motion associations but retain named logical nets. Free motion removes stale board-motion associations too. Failed board drops return the original complete document, not an intermediate detached carrier.
4. Pointer search has explicit planar snap and angular-change limits. Candidates outside those limits or colliding with retained bodies are rejected before the result cap. Pointer orientation cannot silently flip pin one to the other end. Explicit discovery remains broad, but both paths have a bounded anchor-pair work budget, visited-pair accounting and explicit incomplete-search reporting. Budget exhaustion is not reported as proof of no fit. No latency benchmark or UI responsiveness claim follows from the work bound.
5. Retained body/actuator AABB clearance is reused for exact seating, free motion, rotation, explicit carrier attach/remove and primitive body edits. Automatic adaptation validates at fitted destinations rather than rejecting a transient carrier at its old bench pose. Clearance reports enumerate native owners outside this check; clear retained AABBs are not mixed-scene collision, CAD, lead, equipment or electrical-safety certification.
6. Added an existing analog-library mounting-route inventory, exact key lookup and invariant CSV export. It preserves ordered full pin inventories, distinguishes native footprint paths, fixed retained packages, rigid carrier capability and the explicit moving-connector harness boundary. Capability means geometry can be constructed, not that every part is seated, visually accepted or safe. The advanced editor can review this inventory and selected retained-body clearance. No new device family, part number, instrument, constitutive law or electrical impedance inferred from cosmetic carrier routing.
7. MAIN keyboard move and rotate now call these retained transactions; native placement paths remain native. Existing library hints describe the visible separate carrier instead of implying original package pitch changes. Original device bodies/laws remain authoritative. This batch does not add a new graphics-validation claim to the preceding source-only IC/switch/carrier visual work.

### Authored cases, not executed results

**21 new suites**, all registered in Circuit Laboratory and all **NotRun**: geometry transforms, destination boundaries, snap limits, free motion, seated motion, rotation, exact targets, retained clearance, directional nudges, pointer drops, candidate work budgets, insertion depth, workspace boundaries, undo transactions, wire endpoints/routes, persistence/fingerprints, construction/carrier compatibility, occupied targets, board-frame transfer, complete analog mounting inventory and CSV boundaries.

Authored witnesses include actual original timer and resistor geometry, all existing selected analog power catalog entries including PWM/H-bridge, rotated/elevated boards, explicit cross-board transfer, named nets and routes, read-only maps, stale geometry, collision/refusal preservation, missing/partial contacts, stable persistence, undo/redo isolation, square-header clearance and original electrical coefficient/provenance retention. Tests are substantive geometry/edit/persistence regressions, not generated repeated catalog rows or executable evidence. No existing case removed, disabled or newly scope-skipped. Owner digital exclusions remain unchanged.

Source case inventory is **316 registrations / 313 eligible** (previous 295/292 plus 21). Source registration line references refreshed; CSV remains LF. The earlier owner report of 94552 assertions / zero failures at unspecified SHA remains separate historical section evidence and does not cover S15.

### Inspection / execution boundary

Grammar-only parsing of **37 changed C# files: zero error-bearing files**. Source members/signatures, document persistence, framework APIs and whitespace inspected. This is not a compiler, proof that assertions pass, numerical verification or visual evidence. No build/test/regression/solver/runtime substitute, `tools/static_checks.py`, static-check battery, CI dispatch, WPF launch/probe, benchmark or packaging operation executed. No screenshots created. Publish with hooks disabled and `[skip ci]`; exact pushed SHA in delivery response. Existing untracked `deliverables/` preserved.

### Open gates and weighted status

- REL-048 stays **P1/open**: source now addresses seated rigid movement, bounded snap, work truncation and destination selection, but all-library actual seating/movement acceptance remains unverified. Moving connectors still need an explicit independent harness rather than a fictional rigid adapter. Native/mixed-scene body collision and actual equipment/conductor clearance are not certified by retained-only AABBs. Remaining UI drag/cancel, undo integration outside the advanced session, dense-board search, custom-board geometry, very large packages and performance need continued review and eventual authorized execution. A bounded empty search is not exhaustive fit refusal.
- REL-049 stays **P2/open**: actual Windows/WPF realism, labels, pin occlusion, selection, publication playback, reopening and frame-time acceptance remain absent. No source assertion is substituted for visual evidence. Older-reader compatibility of carrier-bearing records remains unestablished.
- The original full analog/master/integration, numerical/reference/conservation, Debug/Release, persistence/migration, actual workflows/screenshots, cancellation/performance and packaging gates remain open. No same-SHA green CI or stable RC. Existing severity inventory remains **P0=0/P1=31/P2=18/P3=0**; no source-only closure.

WP01=25%, WP02=25%, WP03=25%; WP04=0%, WP05=0%, WP06=0%, WP07=0%, WP08=0%, WP09=0%, WP10=0%, WP11=0%. Weights **8/10/12/20/10/12/10/8/5/3/2**. Weighted discovery-inclusive progress **7.5%, unchanged**; newly executable-verified acceptance **0%**. Source volume does not award the 50/75/90/100 acceptance milestones. All 11 packages remain open.


## S16 — mixed body coverage / isolated retained drag (2026-12-06)

Independent parent: `963ae5420794155185e8967eef6b7072e10edfab`. Source delta **3011 useful additions / 14 removals / 28 C# files**, including **825 production** and **2186 regression/fixture/registration** additions. Previous batches and documentation excluded. Fourteen authored suites registered, all **NotRun**; inventory now **330 registrations / 327 scope-eligible**, not 330 executed suites.

Implemented at source level:
- Oriented prism SAT with body-set decomposition: raised original device and separate carrier PCB remain distinct; the empty air between solids is not filled in the new narrow-phase diagnostic. Original retained package/pin definitions are not resized.
- Supported simple native packages receive explicitly labeled declared-footprint reserves. Compound/moving native geometry is unresolved, not silently substituted. Known conflict and complete coverage are independent outcomes; legacy retained AABB refusal remains in addition to mixed checking.
- Retained drag owns a private full-document baseline and captured owner; preview lift is render-only. Stale document, deletion/replacement, cancellation and refused commit cannot replay that session. Snapping no longer takes its height from an unrelated prior drag.
- Temporary scene rebuild suppresses accepted overlays and restores the accepted publication/signature/index in finally; actual document rebuild still performs publication invalidation. This requires Windows/WPF owner validation.
- Bounded deterministic actual-owner body inventory, separate pair/owner omission reporting, quoted invariant CSV with spreadsheet-prefix protection. Reports are API diagnostics, not a newly validated UI workflow.
- Optional continuous fixed-orientation translation SAT detects intermediate body conflicts between clear endpoints. It refuses rotational interpolation; it is not a measured physical insertion trajectory and does not constrain all pointer drops.

Validation performed: source inspection, grammar-only parse of all 28 changed C# files (zero error-bearing files), and whitespace diff review. **No build, test, solver, runtime, WPF interaction or CI execution.** No compiler/type/assertion claim, no new waveform evidence, no RC or readiness claim.

Still open: unsupported native construction/actuator geometry, leads and header/fanout conductor clearance, equipment solids, manufacturer CAD alignment, real drag/cancel/error recovery and accepted-overlay restoration on Windows, native insertion render-failure rollback, selection/history preservation through AdoptProject, all-library seating and carrier migration/older-reader compatibility. A known-clear-only edit is not complete-scene acceptance. Existing REL048/REL049 remain open; this source increment closes no acceptance issue.

WP01/02/03 remain 25%; WP04–11 remain 0%; weighted source progress remains **7.5%**, executable acceptance **0%**, all eleven work packages open. P0=0 / P1=31 / P2=18 / P3=0 unchanged. Historical owner aggregate results are not evidence for this revision.


## S17 — incomplete document publication / native insertion checkpoint (2026-12-06)

Independent fixed base `30819c305c6e3ab4efa63b06ccdc8c1cfa87f4b7`. **1585 useful additions / 30 removals / 18 C# files**: 473 production and 1112 authored regressions/fixture/registrations. **The requested 3000-line increment is incomplete: 1415 useful additions remain against this same base.** Documentation, old batches and formatting are excluded. No source-volume milestone or acceptance credit granted.

Source changes:
- Physical AdoptProject callers now receive scene InvalidOperationException instead of a swallowed failure/normal return. Explicit nonphysical project loading retains its prior UI error behavior.
- Immutable before/after publication plans strictly reopen documents, reject stale authoritative state, preflight isolated copies and verify actual post-publication serialized readback. A publisher that returns without adopting the target is not treated as successful. Recovery is also verified; failed recovery retains both diagnostic messages and blocks subsequent physical publications until explicit project reload. That guard does not disable every unrelated editor command.
- Component/pin/board identity bookmarks resolve surviving exact identities after adoption/recovery; missing identities are cleared without proximity or display-name substitution. Existing route/jumper history records are not cleared during these physical publications; pending preparations are invalidated/cancelled. Their existing stale-replay guards still apply. Camera, charts, instrument/jumper selection and accepted trajectories are not certified restored.
- Native drop preparation now stages complete graph/placements/contacts/instrument state in a private strict project clone. Shunt confirmation remains explicit. The native UI publishes that candidate through the same verified document path with an expected-original snapshot, rather than seating the live maps before a potentially failing rebuild. A post-success visual-feedback failure is not mislabeled as a rejected document publication.
- A bounded document publication journal API advances apply/undo/redo only after external readback acceptance, retains redo after failed/no-op branching, prunes history and requires explicit authoritative reset after unverified recovery. This API is not a new UI undo workflow and does not replace every existing history owner.
- Placement policy explicitly distinguishes oriented-known-body permission, complete-body-inventory permission and optional conservative retained AABB refusal. PhysicalRetainedClearance.RequireClear now uses the named oriented policy rather than silently imposing an additional AABB-only refusal; Inspect remains the conservative diagnostic. Known-clear permission still is not conductor/equipment/mechanical-safety acceptance.

Seven new suites are registered **NotRun**; total inventory **337 registrations / 334 scope-eligible**, not executed results. Source grammar: 18 changed C# files, zero error-bearing files. Whitespace review clean. No compiler, build, tests, numerical solves, WPF interaction, performance measurements, CI or executable acceptance performed.

Open work: finish this independent source increment; real Windows publication/recovery/selection/history fault injection; native and retained insertion across the full supported library; complete conductor/equipment/compound-native geometry; serializer compatibility; numerical/instrument acceptance; performance and deployment. Existing REL048/REL049 and source-only repairs remain open. Known priority inventory unchanged **P0=0 / P1=31 / P2=18 / P3=0**; this is not a claim of zero unknown defects.

WP01/02/03 remain 25%, WP04–11 remain 0%, weighted **7.5%**, newly verified executable acceptance **0%**. All eleven acceptance packages remain open; no RC or readiness claim.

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

## S20 usability source increment — 2026-12-06

Baseline `3b18f59`; 3011 useful C# additions (822 production / 2189 regression), 114 useful removals, 39 C# files. Thirteen new registered workbench regression suites; inventory source projection 385 scoped / 382 eligible, 674 total core. Detailed source handoff: `docs/lab/stabilization/WORKBENCH_USABILITY_PROGRESS.md`; reproducible per-file accounting: `WORKBENCH_USABILITY_LOC.json` and `tools/count_workbench_usability.py`.

Targets camera preservation, native placement/rotation/bench detachment, validated pot/layered body reserves, selected manual shaft keys, reversible legacy authoring capture, private normal additions/passive edits and educational amplifier/carrier visuals. Simulation engine and scope remain unchanged. Earlier owner-reported 102356 passed / 0 failed scoped result has unspecified SHA and predates this increment. Grammar/XML/diff checks only; no local .NET SDK, compilation, C# test execution, WPF/CI validation or release acceptance. Existing WP/severity/RC gates remain unchanged.

## S22 exterior-only graphics clarification and owner failure follow-up

The owner clarified that this phase requests external component appearance, not internal cutaways. S22 supersedes the earlier cutaway emphasis: closed native capacitor shells, outside capacitor editor previews and closed retained passive rendering preserve the independent package and internal physical models. Dedicated inspection cutaways default off and fixed editor previews request outside view; legacy opt-in research inspectors are not globally removed.

Owner-reported pre-S22 execution: **108068 passed / 2 failed**, 388 of 680 core cases ran, 292 core + 7 external omitted; tested SHA unspecified. Both failures trace to single-terminal reference-marker seating being treated as an unsupported native package. S22 adds dedicated exact-aperture datum validation rather than relaxing native seating. A successful rerun is still required.

Independent source increment versus `eeb5313`: **3040 useful C# additions (828 production, 2212 authored regression/fixture/registration)**, 529 useful removals. Thirteen new registered suites; source projection 404 lab / 401 eligible, 693 total core registrations. Grammar/XML/registration/diff checks only; no compilation, test execution, solver, WPF or CI. No release acceptance or issue closure is claimed. Handoff: `docs/lab/stabilization/WORKBENCH_EXTERIOR_PROGRESS.md`; counter: `tools/count_workbench_exterior.py`.

## S23 exact native rotation and contact explanations — source delivery

Independent source increment versus published S22 `d16219a`: **3017 useful C# additions (668 production / 2349 authored regression, fixture and registration)**, 52 useful removals. This completes the S23 batch started by the explicitly incomplete 645-line checkpoint `871a711`; it is not a claim of a new independent 3000 lines on top of that checkpoint. Reproduce with `tools/count_native_rotation.py`; see `docs/lab/stabilization/NATIVE_ROTATION_LOC.json` and `NATIVE_ROTATION_PROGRESS.md`.

Adds exact native terminal-pivot rotation (Ctrl+Space/R after explicit terminal selection), bounded read-only contact diagnostics (I), immutable absolute-angle preview sessions, package-relative free leads and stricter actual-seat visual evidence. Existing exact seating, occupancy, explicit short approval, collision checks, compatible native packages, pot shaft keys, Undo, camera and exterior/internal-physics separation remain. No simulation or Scope implementation changes.

20 S23 suites registered, including three in the WIP checkpoint; source inventory now 424 lab / 421 eligible, 713 total core under the previous projection convention. No suite disabled. Grammar/XML/registration/diff checks only; no local SDK, compilation, C# execution, solver, Windows/WPF, CI or visual acceptance. The prior owner reference-marker failures still require rerun; no passing rerun or issue closure is claimed. Existing release gates and open findings remain unchanged.

## S24 frozen drop consent and transactional glyph authoring — source delivery

Independent baseline published S23 `57f9ace`: **3020 useful new C# additions (519 production / 2501 authored regression, fixture and registration)**, 57 useful removals across 34 C# files. Previous increments are not counted again. Reproduce with `tools/count_workbench_drop.py`; source evidence and owner checklist in `docs/lab/stabilization/WORKBENCH_DROP_PROGRESS.md` and `WORKBENCH_DROP_LOC.json`.

Freezes one native mouse-up candidate before intentional-short confirmation and rechecks the authoritative whole document afterward. Named terminal-to-aperture/copper evidence is retained; private short preparation does not claim public user approval. Native and glyph lifecycle/owner/kind guards prevent old gestures from overwriting replacements or newer inputs. Dedicated bounded datum drops and explicit measurement overlay pose edits use verified whole-document history instead of arbitrary unsupported-package live-map movement. Original native compatibility, occupancy, body/shunt checks, pot shaft keys, Undo and camera behavior remain; no solver or Scope implementation changes.

23 new suites registered, no suite disabled; source inventory 447 lab / 444 eligible, 736 total core under the previous convention. Grammar/XML/registration/diff checks only. No SDK, compilation, C# test execution, solver, Windows/WPF, CI or visual acceptance. Previously owner-reported reference-marker failures still need passing executed reruns. Existing release WP/severity/no-RC gates remain unchanged.

## S25 continuation — pointer input and instrument-layout history (2026-12-06)

Source checkpoint only: independently **3021 useful C# additions** versus published `566f5a5` (524 production / 2497 authored regression); earlier insertion repair and S24 not recounted. Frozen pointer/camera frames, actual-release resampling and explicit invalid-release cancellation now feed existing package/glyph drop paths. Instrument-body dragging/rotation uses verified history, while a layout-only host path preserves live instrument instances/readbacks. 21 new suites; no disabled suites; 468 lab / 465 eligible registration projection. Source syntax/accounting checks only; no .NET/WPF/solver/CI acceptance. Existing release percentages, findings and no-RC status unchanged. See `docs/lab/stabilization/WORKBENCH_POINTER_PROGRESS.md` and `WORKBENCH_POINTER_LOC.json`.
