# Performance investigation queue — 100 source candidates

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
041. Current total: **31/100 source-touched; 69 pending; zero measured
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

## Queue

| ID | Area | Method and current source location | Loop nodes | Status / investigation |
|---|---|---|---:|---|
| 001 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BenchCableRouter.cs:102` — `Route` | 21 | Source changed: direct-path bypass of A* scratch setup; Array.Fill for grids; unmeasured |
| 002 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:89` — `ToCsv` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 003 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:940` — `ReadBody` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 004 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:196` — `ToJson` | 16 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 005 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationValidation.cs:19` — `Validate` | 15 | Source changed: fresh per-validation equilibrium plan reused across expected frequency responses; all comparisons retained; unmeasured |
| 006 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BreadboardPhysicalNetwork.cs:478` — `Build` | 15 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 007 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationReport.cs:94` — `ToCsv` | 13 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 008 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:162` — `FromTransient` | 12 | Source changed: single timestep validation maximum, binary crop, portable SIMD relative times; unmeasured |
| 009 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:127` — `ToCsv` | 11 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 010 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/CircuitAcAudit.cs:93` — `Analyze` | 10 | Source changed: owner-to-all-original-positions map for endpoint corner replacement, preserving order; unmeasured |
| 011 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiffusionNoiseSpectrum.cs:36` — `Integrate` | 10 | Source changed: reuse transfer element template, indexed bias readbacks, hoisted grid logs; unmeasured |
| 012 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalDcAnalysis.cs:36` — `Solve` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 013 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationPorts.cs:34` — `HeatPorts` | 10 | Source changed: preindexed per-state heat drives, output capacities; unmeasured |
| 014 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalPulseEvolution.cs:103` — `Run` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 015 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/BreadboardAssembly.cs:56` — `Move` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 016 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DcSupplyNetwork.cs:48` — `Solve` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 017 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcPowerAudit.cs:145` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 018 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAc.cs:90` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 019 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcReport.cs:102` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 020 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapCircuit.cs:92` — `AtTemperatures` | 8 | Source changed: owner-to-index lookups replace repeated primitive/diode scans; unmeasured |
| 021 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseReadbackReport.cs:7` — `ReadbackToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 022 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:64` — `Evaluate` | 8 | Source changed: owner-to-index lookup replaces repeated primitive scans; unmeasured |
| 023 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:137` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 024 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearizationReport.cs:83` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 025 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchTransientPlan.cs:23` — `Create` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 026 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:109` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 027 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTraceDiagnostics.cs:36` — `Analyze` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 028 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeThermalEquilibrium.cs:119` — `Solve` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 029 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapSnapshot.cs:15` — `Create` | 8 | Source changed: diode membership set replaces repeated specification scans; unmeasured |
| 030 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseReport.cs:96` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 031 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseValidation.cs:40` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 032 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedElectrothermalDc.cs:155` — `Solve` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 033 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapValidation.cs:59` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 034 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/TransientSession.cs:125` — `Advance` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 035 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcAnalysis.cs:81` — `Assemble` | 7 | Source changed: indexed independent sources and first-reference branch rows; unmeasured |
| 036 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/BiasedAcAnalysis.cs:41` — `Create` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 037 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapDiagnostics.cs:61` — `Extrema` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 038 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:29` — `ToText` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 039 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionAudit.cs:23` — `AuditConduction` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 040 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionReport.cs:55` — `ConductionToCsv` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 041 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationBalance.cs:22` — `Point` | 7 | Source changed: per-sweep equilibrium plan reuses surface derivatives, conduction matrix and mappings; unmeasured |
| 042 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/CableClearanceAudit.cs:48` — `Add` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 043 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:107` — `Run` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 044 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:28` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 045 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTwoPort.cs:181` — `Run` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 046 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcValidation.cs:18` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 047 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMap.cs:163` — `Run` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 048 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapValidation.cs:20` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 049 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:25` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 050 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DenseLu.cs:197` — `Factor` | 5 | Implemented first batch; correctness/performance unmeasured |
| 051 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Finish.cs:9` — `InstrumentShell` | 4 | Source changed: shared frozen shell indices; no per-face index arrays; unmeasured |
| 052 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:309` — `AddCircuitWires` | 9 | Source changed: one pin-index map per explicit routed net instead of repeated pin scans; unmeasured |
| 053 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:81` — `CreateBoardModel` | 6 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 054 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.PassiveFinish.cs:13` — `ProfileBody` | 6 | Source changed: cached circular samples and hoisted ring parameters; reserved mesh buffers; unmeasured |
| 055 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Scope.cs:73` — `AddScopeScreen` | 6 | Source changed: skip unused quad mesh construction on material-only display refresh; unmeasured |
| 056 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:17` — `AddBreadboardInstances` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 057 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:62` — `AddDcSupply` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 058 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:37` — `AddSignalGenerator` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 059 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Studio.cs:54` — `AddStudioSurface` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 060 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:186` — `AddBoardLegends` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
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
| 086 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:44` — `RefreshSupplyDisplays` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 087 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:16` — `RefreshGeneratorDisplays` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 088 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:66` — `AddContactRing` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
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
