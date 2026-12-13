# Performance investigation queue — 100 source candidates

Latest checkpoint: **51 source-touched / 49 pending / 0 measured acceptances**.

Owner result before this phase: Circuit Laboratory 3076 passed / 0 failed; 80 of 369 core cases ran, 289 core + 7 external skipped. Not a master run.

Exactly 100 distinct method locations below, split 50 Core / 50 rendering. This is a SOURCE-INSPECTION candidate queue, not a measured list of 100 bottlenecks and not 100 completed optimizations. Selection uses loop-bearing methods; loop counts are only navigation aids and do not rank runtime. No profiler, benchmark, build or executable test was run by the agent.

## First implementation batch

- DenseLu.Factor: independent-column scaled row updates and pivot row swaps use hardware-dispatched Vector<double>, scalar short-row/tail/fallback. Pivot selection, multiplier order and horizontal summations remain unchanged. No FMA intrinsic, approximate reciprocal, fast-math or epsilon change.
- LabScene3D.CreateTubePath: bounded cached circular trig samples instead of repeated sin/cos per ring; reserve positions/normals/index capacities before filling. Path transport, vertex order, winding and frozen output remain unchanged. This is CPU mesh construction work, not a claim of higher GPU frame rate.
- Added unexecuted scalar-vs-SIMD row slice/tail/guard regressions and known-solution wide LU/pivot/residual regressions. WPF geometry parity and Windows CPU/GC/frame timings remain required.

No speedup factor is claimed. At the end of the first batch, the other entries were pending; current per-method status is below; do not count existing SIMD in acquisition as new work. SIMD may be inappropriate for branch-heavy geometry and small systems. Prefer allocation/rebuild/caching fixes when profiling supports them.

## Second source batch (still incomplete)

21 additional queue methods have source changes. Six of these are explicitly
capacity-reservation-only changes, not broad algorithmic rewrites. Alongside the
two first-batch callers the second batch reached 23/100 source-touched candidates, NOT 23 measured
bottlenecks resolved or 100 completed optimizations. At that checkpoint 77 queue methods remained
pending. Shared primitive benefits to their callers are not double-counted.

- Route: evaluate visibility before preparing 28,341-cell A* scratch grids; clear
  and fill them only on actual searches. Traffic/height reservations, tie breaks,
  final sampling and fallback policy remain unchanged.
- Thermal evaluation: build per-call identity maps once instead of nested scans.
  No cross-call cache of mutable circuit objects, reordered sums or relaxed
  coefficient/temperature/residual checks. Two additional methods outside this
  queue (ThermalObservableLinearization.Run and ThermalComplexSystem.Inverse)
  precompute state/node indices and reuse a cleared unit-drive vector respectively.
- WPF: bounded sphere/radial trig caches retain original angle expressions;
  immutable box/shell index buffers are shared, never position-dependent geometry.
  Profile ring values are hoisted, tube/cylinder/sphere buffers pre-sized. Scope
  refresh only replaces material rather than constructing an unused screen mesh.
  Handle materials are shared per staging call, and handle removal uses hashing.
  Authored-net connectivity uses a per-net pin index map. Cable reservation reuses
  its already converted Core points for capture, avoiding a second conversion.
- Written, registered, NOT run: Windows external primitive coordinate/topology/
  frozen-sharing parity case; search/direct/search state transitions in all three
  routing modes; repeated inverse unit-drive isolation. Existing thermal/clearance
  regressions remain registered. These checks are expectations, not observed results.

## Acquisition/analysis follow-up batches

The acquisition/noise/heat-port batch reached 26/100 source-touched candidates.
The current batch changes five additional queued methods: 005, 010, 029, 035,
041. At that checkpoint: **31/100 source-touched; 69 pending; zero measured
performance acceptances**. Six earlier methods remain capacity-only changes.

- AC assembly indexes source membership and branch instance rows, preserving
  first-reference behavior for repeated objects and independent rows for
  distinct objects with the same owner. Corner replacement indexes all original
  primitive positions per selected owner, retaining mask/owner/position order.
- AC solve (outside this queue) builds the equivalent real block directly into
  LU-owned storage instead of allocating/copying a temporary double[,] of
  (2n)^2 doubles. This removes one 32*n*n-byte matrix payload by source analysis,
  not a measured process-memory or speedup claim. Negated imaginary rows use
  hardware-dispatched sign-bit XOR with scalar fallback/tails, preserving +/-0.
  LU pivots, arithmetic reduction order and residual policy are not relaxed.
- Harmonic balance prepares fixed equilibrium surface derivatives, conduction
  Laplacian, drive vector and identity maps once per sweep. Validate builds a
  separate fresh plan and still recomputes every frequency and compares retained
  values. No report-wide/global memoization or skipped validation.
- Written/registered, NOT executed: indexed matrix/RHS/label parity including
  duplicate branch objects/owners; 64 analytic corner combinations; direct
  complex-block scalar/SIMD/old-copy parity including signed zeros; repeated
  reverse-order harmonic balance; absent/duplicate diode specification refusals.
- Source inspections only; no build, CI, executable tests or profiling. This
  batch does not meet the outstanding 10000 useful net production-line minimum.

## Repeated-trial and repeated-RHS batch

Six more queued methods have source changes: 012, 014, 018, 023, 036, 045.
At that checkpoint: **37/100 source-touched; 63 pending; zero measured performance
acceptances**. Earlier entries 011/022 were further integrated, not counted again.

- Local mixed-thermal derivatives and pulse evolution prepare primitive/node/
  diode positions once per run, while rebuilding temperature-specific models
  and performing every scheduled electrical solve. No frozen-temperature or
  approximate power substitution. Topology validation may now reject malformed
  duplicate/missing identities before trial-value validation; accepted-input
  parity is the regression target, not a universal exception-order claim.
- Pulse evolution reuses private trial/update/outgoing/residual buffers and swaps
  accepted/trial temperatures only after copying retained scalar observations.
  Rejected attempts restart from the last accepted state. Initial heat balances
  are computed once rather than once per node. No step skipping or altered
  convergence, energy arithmetic, clipping, relaxation or work budgets.
- Independent resistor equilibrium prepares first-owner primitive positions once
  across Jacobian and line-search trials, retaining first-match replacement.
- Two-port, Johnson/cross-Johnson and diode diffusion transfers reuse LU only
  after exact bitwise coefficient comparison. Owned coefficient snapshots prevent
  mutable assembly aliases from hiding changes. Changed matrices refactor; a
  singular replacement never installs partial factors. Reuse is call-local (or
  one frequency inside a call), not a global frequency/circuit cache. Numerical
  budgets remain conservative and unchanged; no new larger circuits admitted.
  Johnson/cross-Johnson local injection list storage is reused, never shared
  between calls. Existing measurement validation, singular refusal and per-path
  residual policies remain; no new residual guarantee claimed for legacy noise.
- Charge AC reuses a read-only conduction template across its paired sweeps and
  indexes solved bias readbacks; original model/bias order retained.
- Tests added/registered but NOT run: old-vs-prepared thermal power/residual
  trials, full pre-scratch vs reused-scratch trajectories including non-grid
  pulse edges, exact repeated-RHS cold-solve parity and cache invalidation on
  coefficient/sign-bit change or singular replacement. Existing analytic DC,
  two-port and charge/noise/cross-noise tests remain registered.
- Source checks only, NOT compilation/runtime/performance evidence. This batch
  does not satisfy the outstanding 10000 useful net production-line minimum;
  reference test copies/moved code are not counted as useful production growth.

## Diagnostic history and scene allocation batch

Eight additional queue methods have source changes: 037, 039, 042, 053, 056,
060, 086, 088. At that checkpoint: **45/100 source-touched; 55 pending; zero measured performance
acceptances.** This is not 45 proven bottlenecks resolved. Supply label helper
extraction and display-key initialization in AddDcSupply are supporting changes,
not additional queue credits. Six earlier capacity-only entries remain so.

- Clearance retains only completely built spatial grids for copied immutable
  cable geometry. Reuse charges the same logical cell work as original rebuilds;
  ComparisonCount, candidate order, exact witnesses and budget exhaustion policy
  are intentionally unchanged. No broader safety/DRC claim or larger budget.
  Retained grid memory is additional to route geometry, bounded by the existing
  session work budget; no net-memory-reduction claim is made for this tradeoff.
- Conduction groups existing history references by iteration once, then validates
  identities/link coverage and accumulates in original per-iteration order.
  Cleared row/outward/seen scratch is reused. Map extrema preindexes per-scenario
  thermal owners, keeping every duplicate sample and original tie/sample order.
  Malformed-input exceptions may arise earlier during eager indexing; tests
  target output parity and continued refusal, not universal exception precedence.
- Board bevels use value-type corners rather than two arrays per hole; faces,
  coordinate expressions and winding retained. Split-rail materials and legend
  Typeface instances are shared only within their rebuild calls. Board instance
  pick identities/transforms remain independent.
- Supply screen refresh still formats the current visible text, but unchanged
  text skips DrawingGroup/FormattedText/brush/material reconstruction. New models
  seed the key during rebuild. Font/colour/layout and both material faces retained.
- Contact rings reuse 33 fixed angular samples (32 segments plus independently
  evaluated closing 2*pi angle), not a forced zero endpoint; coordinates and
  winding remain original. No SIMD forced onto tiny trig/branch/metadata loops.
- Added registered, unexecuted pre-change oracle parity cases for clearance
  permutations and budget cutoffs, conduction histories/missing/duplicate rows,
  extrema ties/duplicates/undefined samples, plus App bevel/ring/readout cases.
- Source checks only; no build, CI, executable tests, static_checks.py or profiling.
  Owner's >=10000 useful net production-line minimum remains unmet. Test oracle
  copies, comments and helper extraction do not count toward that requirement.

## Queue

| ID | Area | Method and current source location | Loop nodes | Status / investigation |
|---|---|---|---:|---|
| 001 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BenchCableRouter.cs:102` — `Route` | 21 | Source changed: direct-path bypass of A* scratch setup; Array.Fill for grids; unmeasured |
| 002 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:89` — `ToCsv` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 003 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:940` — `ReadBody` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 004 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:196` — `ToJson` | 16 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 005 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationValidation.cs:19` — `Validate` | 15 | Source changed: fresh per-validation equilibrium plan reused across expected frequency responses; all comparisons retained; unmeasured |
| 006 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BreadboardPhysicalNetwork.cs:478` — `Build` | 15 | Source-touched: ordered X-neighborhood coupling broad phase, cached coordinates/effective strips and immutable strip lookup; frozen builder oracle written, unexecuted; unmeasured |
| 007 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationReport.cs:94` — `ToCsv` | 13 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 008 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:162` — `FromTransient` | 12 | Source changed: single timestep validation maximum, binary crop, portable SIMD relative times; unmeasured |
| 009 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:127` — `ToCsv` | 11 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 010 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/CircuitAcAudit.cs:93` — `Analyze` | 10 | Source changed: owner-to-all-original-positions map for endpoint corner replacement, preserving order; unmeasured |
| 011 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiffusionNoiseSpectrum.cs:36` — `Integrate` | 10 | Source changed: reuse transfer element template, indexed bias readbacks, hoisted grid logs; unmeasured |
| 012 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalDcAnalysis.cs:36` — `Solve` | 10 | Source changed: first-primitive positions reused across thermal Newton/Jacobian/backtracking trials; unmeasured |
| 013 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationPorts.cs:34` — `HeatPorts` | 10 | Source changed: preindexed per-state heat drives, output capacities; unmeasured |
| 014 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalPulseEvolution.cs:103` — `Run` | 10 | Source changed: prepared electrical topology, reusable trial/update/residual buffers, one initial heat-ledger calculation; unmeasured |
| 015 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/BreadboardAssembly.cs:56` — `Move` | 10 | Source-touched: prepare seat-owner board sets once per move; preserve staged refusal/transform semantics; unmeasured |
| 016 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DcSupplyNetwork.cs:48` — `Solve` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 017 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcPowerAudit.cs:145` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 018 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAc.cs:90` — `Run` | 9 | Source changed: indexed bias readbacks and per-run conduction element template reused across frequency pairs; unmeasured |
| 019 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcReport.cs:102` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 020 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapCircuit.cs:92` — `AtTemperatures` | 8 | Source changed: owner-to-index lookups replace repeated primitive/diode scans; unmeasured |
| 021 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseReadbackReport.cs:7` — `ReadbackToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 022 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:64` — `Evaluate` | 8 | Source changed: owner-to-index lookup replaces repeated primitive scans; unmeasured |
| 023 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:137` — `Run` | 9 | Source changed: one prepared electrical topology across baseline and h/h2 derivative trials; unmeasured |
| 024 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearizationReport.cs:83` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 025 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchTransientPlan.cs:23` — `Create` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 026 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:109` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 027 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTraceDiagnostics.cs:36` — `Analyze` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 028 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeThermalEquilibrium.cs:119` — `Solve` | 8 | Source-touched: reuse per-solve diode/readback/final-row scratch; frozen report oracle written, unexecuted; unmeasured |
| 029 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapSnapshot.cs:15` — `Create` | 8 | Source changed: diode membership set replaces repeated specification scans; unmeasured |
| 030 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseReport.cs:96` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 031 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseValidation.cs:40` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 032 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedElectrothermalDc.cs:155` — `Solve` | 8 | Source-touched: prepare resistor positions once, reuse iteration scratch; frozen-history oracle written, unexecuted; unmeasured |
| 033 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapValidation.cs:59` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 034 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/TransientSession.cs:125` — `Advance` | 8 | Source-touched: immutable owner/storage indexes and single-copy source sampling; snapshot oracle written, unexecuted; unmeasured |
| 035 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcAnalysis.cs:81` — `Assemble` | 7 | Source changed: indexed independent sources and first-reference branch rows; unmeasured |
| 036 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/BiasedAcAnalysis.cs:41` — `Create` | 7 | Source changed: diode terminal validation uses existing graph net index instead of full scans; unmeasured |
| 037 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapDiagnostics.cs:61` — `Extrema` | 7 | Source changed: per-scenario thermal observation index preserving duplicate sample/order/tie behavior; unmeasured |
| 038 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:29` — `ToText` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 039 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionAudit.cs:23` — `AuditConduction` | 7 | Source changed: single-pass iteration buckets and cleared audit scratch replace full-history rescans; unmeasured |
| 040 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionReport.cs:55` — `ConductionToCsv` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 041 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationBalance.cs:22` — `Point` | 7 | Source changed: per-sweep equilibrium plan reuses surface derivatives, conduction matrix and mappings; unmeasured |
| 042 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/CableClearanceAudit.cs:48` — `Add` | 7 | Source changed: retain complete per-cable spatial index, replay original logical work charge and cutoffs; unmeasured |
| 043 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:107` — `Run` | 7 | Source-touched: index attached read owners in one element pass; immutable span readers remove downstream frame copies; unmeasured |
| 044 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:28` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 045 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTwoPort.cs:181` — `Run` | 6 | Source changed: exact-coefficient guarded LU reuse between port excitation experiments; unmeasured |
| 046 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcValidation.cs:18` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 047 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMap.cs:163` — `Run` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 048 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapValidation.cs:20` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 049 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:25` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 050 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DenseLu.cs:197` — `Factor` | 5 | Implemented first batch; correctness/performance unmeasured |
| 051 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Finish.cs:9` — `InstrumentShell` | 4 | Source changed: shared frozen shell indices; no per-face index arrays; unmeasured |
| 052 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:309` — `AddCircuitWires` | 9 | Source changed: one pin-index map per explicit routed net instead of repeated pin scans; unmeasured |
| 053 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:81` — `CreateBoardModel` | 6 | Source changed: value-type aperture corners remove two arrays per hole with identical bevel faces; unmeasured |
| 054 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.PassiveFinish.cs:13` — `ProfileBody` | 6 | Source changed: cached circular samples and hoisted ring parameters; reserved mesh buffers; unmeasured |
| 055 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Scope.cs:73` — `AddScopeScreen` | 6 | Source changed: skip unused quad mesh construction on material-only display refresh; unmeasured |
| 056 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:17` — `AddBreadboardInstances` | 5 | Source changed: split rail marker materials shared within one instance rebuild; unmeasured |
| 057 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:62` — `AddDcSupply` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 058 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:37` — `AddSignalGenerator` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 059 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Studio.cs:54` — `AddStudioSurface` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 060 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:186` — `AddBoardLegends` | 4 | Source changed: one Typeface reused across board legend text draws; unmeasured |
| 061 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:21` — `BeginCableRouting` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 062 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Scope.cs:14` — `AddBenchScope` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 063 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:196` — `AddComponentDetails` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 064 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:509` — `BuildWireRoutePath` | 4 | Source changed: exact known control/spline list capacity only; modest allocation target, unmeasured |
| 065 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:701` — `CreateTubePath` | 4 | Implemented first batch; correctness/performance unmeasured |
| 066 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:720` — `Sphere` | 4 | Source changed: bounded angle cache preserving original expressions; reserved mesh buffers; unmeasured |
| 067 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:49` — `ShowJumperBatchPreview` | 3 | Source changed: exact preview vertex list capacity only; modest allocation target, unmeasured |
| 068 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Jumpers.cs:27` — `AddBreadboardJumpers` | 3 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 069 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:844` — `FitWorkbench` | 0 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 070 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:625` — `Cylinder` | 3 | Source changed: cached radial trig and exact mesh buffer capacities; unmeasured |
| 071 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CandidateWitnesses.cs:34` — `DrawCandidateWitnesses` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 072 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:142` — `AppendMesh` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 073 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:65` — `BuildWorkbench` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 074 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:118` — `CreateMatGridMesh` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 075 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:482` — `FindVisualRoot` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 076 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:602` — `Box` | 0 | Source changed: shared frozen box indices and bulk position collection; unmeasured |
| 077 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:677` — `CylinderZ` | 2 | Source changed: cached radial trig and exact mesh buffer capacities; unmeasured |
| 078 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:219` — `Rebuild` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 079 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.AuthoredWireBends.cs:28` — `ShowAuthoredWireBends` | 1 | Source changed: exact preview vertex list capacity only; modest allocation target, unmeasured |
| 080 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableGeometry.cs:29` — `ShowCableGeometryPreview` | 1 | Source changed: exact preview vertex list capacity only; modest allocation target, unmeasured |
| 081 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:104` — `InstrumentCable` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 082 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:72` — `RecordCableClearance` | 1 | Source changed: pre-sized conversion buffer and shared point-based capture helper; unmeasured |
| 083 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:67` — `ReserveCable` | 1 | Source changed: one WPF-to-Core conversion reused by reservation and capture; unmeasured |
| 084 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:92` — `RouteCable` | 1 | Source changed: exact returned-route conversion capacity only; modest allocation target, unmeasured |
| 085 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CandidateWitnesses.cs:13` — `ClearCandidateWitnessMarkers` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 086 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:44` — `RefreshSupplyDisplays` | 1 | Source changed: identical displayed text skips drawing/brush/material rebuild, rebuild reseeds text; unmeasured |
| 087 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:16` — `RefreshGeneratorDisplays` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 088 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:66` — `AddContactRing` | 1 | Source changed: fixed closed-angle samples reused for contact ring meshes, exact endpoint retained; unmeasured |
| 089 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:91` — `OnInsertionFeedbackTick` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 090 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:25` — `ShowInsertionFeedback` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 091 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:11` — `ClearJumperEditHandles` | 1 | Source changed: hash membership for handle pickable removal instead of nested list scans; unmeasured |
| 092 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:22` — `ShowJumperEditHandles` | 1 | Source changed: one shared handle material per call, not per bend; unmeasured |
| 093 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:81` — `ShowJumperEditPreview` | 1 | Source changed: exact preview vertex list capacity only; modest allocation target, unmeasured |
| 094 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:475` — `FindPinIndex` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 095 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:605` — `TryGetPinPosition` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 096 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:588` — `WireColorForNet` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 097 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:273` — `AddBoard` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 098 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:559` — `Find` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 099 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/WorkbenchAppearanceCatalog.cs:285` — `FindBackground` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 100 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/WorkbenchAppearanceCatalog.cs:277` — `FindSurface` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |

## Measurement / acceptance protocol

For each candidate capture the same real fixture, CPU model/ISA availability, .NET/runtime/build configuration, warm-up state, input size, repeat count, elapsed median/tail and allocated bytes. For WPF also record mesh sizes, scene rebuild frequency and UI frame times. Compare scalar and accelerated paths on identical inputs; retain numerical residual and failure semantics. Avoid attributing summed work or tree-sitter loop counts to elapsed speed. Keep the current no-agent-build/no-agent-test rule; owner-provided timing or an explicitly authorized profiling run is needed before performance acceptance.

## Session, equilibrium and board ownership indexes (unmeasured)

Three more queue callers are source-touched (015, 032, 034): 48 touched,
52 pending, zero measured acceptances. Session positions are valid because
AtTime replaces entries in place, DcSupplyNetwork clones the original prefix
and only appends supply primitives, and accepted candidate capture preserves
that order. Storage and thermal bindings retain their original validation.
Source sampling now makes one private list copy, retaining all duplicate-owner
matches, callback order and each entry's parameter provenance.

Mixed equilibrium prepares resistor positions once and reuses diode lookup/final
row scratch; immutable history rows remain retained individually. Board movement
prepares per-owner seated-board sets once and unions the optional mechanical
mount without mutating the index. Existing staged commit/refusal stays intact.

Frozen pre-change session, equilibrium and assembly implementations are test-only
oracles. New registered regressions compare snapshots, rolling history,
thermal/nonlinear storage and energy, invalid-drive refusal, supply trajectories,
iteration/link histories and board/route movement/refusal. Written, not executed.
No build, CI, executable tests, static_checks.py or profiling was run. Source
checks cannot establish compilation or numerical/runtime equivalence. The
10,000 useful net production-line delivery requirement is NOT met; full task
remains incomplete. No speedup or measured completion is claimed.

## Borrowed scope readers and diode equilibrium scratch (unmeasured)

Latest totals: 50 source-touched, 50 pending, zero measured acceptances.
New queue callers: 028 and 043. Existing scope renderer 055 also uses borrowed
read-only buffers; do not count it twice. No claim of SIMD benefit for these
branching/copy-elimination changes.

- ScopeTrace.SampleSpan and ScopeFrame.TimeSpan expose read-only spans over
  privately copied arrays. Existing mutable-array getters still return defensive
  copies. Cached read-only trace wrapper avoids a wrapper allocation per access.
  Frame length validation uses SampleCount rather than cloning every trace.
- Cursor integration binary-searches the clipped interval and only visits its
  samples/segments, preserving chronological arithmetic and interpolation. It
  reads borrowed spans, as do capture export and the 3D texture renderer. The
  mini chart retains mutable copies because it transforms data in place.
- Acquisition pre-indexes attached front-end resistor owners in one element
  pass; exact kind/endpoints and original per-channel stale-network refusal
  order remain checked. Only attached owners' candidate lists are retained.
- Diode equilibrium reuses current diode list, bias dictionary and final-row
  list across iterations. The history still retains distinct immutable rows;
  thermal/electrical equations, residual tolerances and solve counts unchanged.

Frozen measurement/export and diode-equilibrium oracles plus registered tests
were written, not executed. Coverage includes irregular timestamps, clipped,
reversed and coincident cursors, zero/tiny/large/DC levels, snapshot isolation,
byte-for-byte export and thermal reports, and stale front-end kind/endpoints.
Only source syntax/member/definite-assignment/whitespace checks were performed;
no build, CI, executable tests, static_checks.py or profiling. These checks do
not establish compilation, equivalence or speed. The 10,000 useful net
production-line requirement for this delivery remains unmet; full task incomplete.

## Nonlinear solver support paths outside the fixed queue (unmeasured)

The fixed 100-location queue is unchanged: 50 source-touched / 50 pending /
zero measured acceptances. NewtonSolver.Solve and NonlinearStorageSolver.Solve
are supporting paths, not newly invented queue entries. Their changes are not
counted as completing any additional listed caller.

Newton now owns one lazily allocated workspace per Solve. Jacobian, residual,
trial residual, trial state and negated RHS buffers are fully overwritten at
the same points as before and reused across Newton iterations, line-search
backtracks, Gmin retries and source stepping. DenseLu still owns/copies/factors
its matrix independently; no Jacobian-factor reuse across changed iterates.
Diode terminal rows use lazy first-match preparation. The original arithmetic,
limiter order, source scales, tolerances and accepted/refused stage logic remain.
The supplied MNA system and initial guess are not used as writable scratch.

Nonlinear storage prepares candidate-local owner+kind element indexes and
first-match node/branch rows after the original assembler succeeds. Each binding
is resolved lazily in original stamp order; missing inductor branch refusal
remains after that binding's model evaluation. Cached rows remain valid because
all outer iterations assemble the same graph/elements with fixed h, method and
accepted histories. There is no cross-candidate/session/global cache. DC-only,
linear and empty-binding paths do not allocate the index. Storage equations,
previous-state reads, guess clamp, residual threshold and acceptance validation
are unchanged; no reduced-accuracy approximation or forced SIMD was added.

Frozen pre-change solvers and registered regressions were written but NOT run.
Newton cases cover orders from multi-diode networks, cold/hot/negative starts,
short iteration budgets, null/empty diode lists, singular systems, caller input
isolation and full residual/step-fraction histories. Storage cases compare full
stamped matrices, capacitor companions, solutions, residuals, iterations,
reversed terminals, DC/transient intervals, diode coupling, cancellation and
subsequent small-signal tangent. The frozen storage oracle uses the shared
Newton implementation; Newton itself has a separate frozen oracle.

Only source syntax/member/definite-assignment/whitespace checks were performed.
No build, CI, executable tests, static_checks.py or profiling. No compilation,
numerical-equivalence, speedup or measured bottleneck acceptance claim. The
10,000 useful net production-line minimum for this continuation is unmet and
full requested scope remains incomplete; frozen references/tests are excluded
from production-line credit.

## Physical contact coupling neighborhood (unmeasured)

Latest fixed-queue totals: 51 source-touched / 49 pending / zero measured
acceptances. Newly touched caller: 006, BreadboardPhysicalNetworkBuilder.Build.

For enabled adjacent-contact capacitance, prepare per-board local coordinates
and effective (rail-split-aware) strip identities once. Stable X-sorted indexes
restrict candidate pairs using the necessary dx*dx <= pitch*pitch*1.01 condition.
Binary lower bound and monotone upper traversal compare squared differences
directly, not rounded x +/- sqrt(radius) limits. Candidate indices are sorted
back into original j order for each original i before narrow-phase checks.
The original full squared-distance lower/upper predicates, same-strip exclusion,
capacitor serial identities, board order and element emission order remain.
No coupling coefficient, geometric tolerance or electrical topology rule changed.
This is a broad phase, not an approximate nearest-neighbor or dropped-pair cap.
Worst-case dense equal-X neighborhoods still approach quadratic pair enumeration.

If prepared geometry is missing/nonfinite, candidate enumeration falls back to
the original all-pairs order and coordinate lookup remains lazy, preserving the
original same-strip bypass and geometry-refusal behavior. Per-call index storage
is O(contacts); it is not retained across workspace edits. Disabled capacitance
bypasses this preparation entirely. Definition strip lookup now uses an ordinal
first-match immutable index; its read-only strip wrapper is retained once.

Registered frozen-builder comparisons were written for empty/single/sparse/dense
layouts up to 400 contacts, reversed insertion order, two independent boards,
rail splits, disabled/enabled RLC coefficients, custom 1.5/2.54/5 mm pitches,
rebuild and node pruning. Comparisons include ordered element owners/endpoints,
coefficients/provenance, report counters and graph-node ordering. Strip lookup
object identity, case sensitivity and missing identifiers are also covered.
These tests have NOT run. The frozen builder shares the current definition
lookup; independent strip-list assertions cover that lookup separately.

Only source syntax/member/definite-assignment/whitespace checks; no build, CI,
executable tests, static_checks.py or profiling. No compilation, numerical,
speedup or measured acceptance claim. The 10,000 useful net production-line
minimum remains unmet for this delivery; full task remains incomplete.
