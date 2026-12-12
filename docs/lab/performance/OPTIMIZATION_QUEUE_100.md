# Performance investigation queue — 100 source candidates

Owner result before this phase: Circuit Laboratory 3076 passed / 0 failed; 80 of 369 core cases ran, 289 core + 7 external skipped. Not a master run.

Exactly 100 distinct method locations below, split 50 Core / 50 rendering. This is a SOURCE-INSPECTION candidate queue, not a measured list of 100 bottlenecks and not 100 completed optimizations. Selection uses loop-bearing methods; loop counts are only navigation aids and do not rank runtime. No profiler, benchmark, build or executable test was run by the agent.

## First implementation batch

- DenseLu.Factor: independent-column scaled row updates and pivot row swaps use hardware-dispatched Vector<double>, scalar short-row/tail/fallback. Pivot selection, multiplier order and horizontal summations remain unchanged. No FMA intrinsic, approximate reciprocal, fast-math or epsilon change.
- LabScene3D.CreateTubePath: bounded cached circular trig samples instead of repeated sin/cos per ring; reserve positions/normals/index capacities before filling. Path transport, vertex order, winding and frozen output remain unchanged. This is CPU mesh construction work, not a claim of higher GPU frame rate.
- Added unexecuted scalar-vs-SIMD row slice/tail/guard regressions and known-solution wide LU/pivot/residual regressions. WPF geometry parity and Windows CPU/GC/frame timings remain required.

No speedup factor is claimed. The other entries remain pending; do not count existing SIMD in acquisition as new work. SIMD may be inappropriate for branch-heavy geometry and small systems. Prefer allocation/rebuild/caching fixes when profiling supports them.

## Queue

| ID | Area | Method and current source location | Loop nodes | Status / investigation |
|---|---|---|---:|---|
| 001 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BenchCableRouter.cs:102` — `Route` | 23 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 002 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:89` — `ToCsv` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 003 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:940` — `ReadBody` | 19 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 004 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/LabProject.cs:196` — `ToJson` | 16 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 005 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationValidation.cs:19` — `Validate` | 15 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 006 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/BreadboardPhysicalNetwork.cs:478` — `Build` | 15 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 007 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationReport.cs:94` — `ToCsv` | 13 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 008 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:162` — `FromTransient` | 12 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 009 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:127` — `ToCsv` | 11 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 010 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/CircuitAcAudit.cs:93` — `Analyze` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 011 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiffusionNoiseSpectrum.cs:36` — `Integrate` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 012 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalDcAnalysis.cs:36` — `Solve` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 013 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationPorts.cs:34` — `HeatPorts` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 014 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalPulseEvolution.cs:103` — `Run` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 015 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Editing/BreadboardAssembly.cs:56` — `Move` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 016 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DcSupplyNetwork.cs:48` — `Solve` | 10 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 017 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcPowerAudit.cs:145` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 018 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAc.cs:90` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 019 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcReport.cs:102` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 020 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapCircuit.cs:92` — `AtTemperatures` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 021 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseReadbackReport.cs:7` — `ReadbackToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 022 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:64` — `Evaluate` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 023 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearization.cs:140` — `Run` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 024 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedThermalLinearizationReport.cs:83` — `ToCsv` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 025 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchTransientPlan.cs:23` — `Create` | 9 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 026 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:109` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 027 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTraceDiagnostics.cs:36` — `Analyze` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 028 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeThermalEquilibrium.cs:119` — `Solve` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 029 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapSnapshot.cs:15` — `Create` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 030 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseReport.cs:96` — `ToCsv` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 031 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/JunctionNoiseValidation.cs:40` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 032 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedElectrothermalDc.cs:155` — `Solve` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 033 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapValidation.cs:59` — `Validate` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 034 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/TransientSession.cs:125` — `Advance` | 8 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 035 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcAnalysis.cs:81` — `Assemble` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 036 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/BiasedAcAnalysis.cs:41` — `Create` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 037 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapDiagnostics.cs:61` — `Extrema` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 038 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapReport.cs:29` — `ToText` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 039 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionAudit.cs:23` — `AuditConduction` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 040 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedConductionReport.cs:55` — `ConductionToCsv` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 041 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ThermalModulationBalance.cs:22` — `Point` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 042 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Domain/CableClearanceAudit.cs:48` — `Add` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 043 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/BenchScopeAcquisition.cs:107` — `Run` | 7 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 044 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcBandUncertaintyReport.cs:28` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 045 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTwoPort.cs:181` — `Run` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 046 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/DiodeChargeAcValidation.cs:18` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 047 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMap.cs:163` — `Run` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 048 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/ElectrothermalMapValidation.cs:20` — `Validate` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 049 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/MixedNoiseMapReport.cs:25` — `ToText` | 6 | Pending: profile CPU/allocation; inspect independent contiguous loops before SIMD |
| 050 | Core | `OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DenseLu.cs:197` — `Factor` | 5 | Implemented first batch; correctness/performance unmeasured |
| 051 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Finish.cs:9` — `InstrumentShell` | 8 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 052 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:309` — `AddCircuitWires` | 8 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 053 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:81` — `CreateBoardModel` | 6 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 054 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.PassiveFinish.cs:12` — `ProfileBody` | 6 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 055 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Scope.cs:73` — `AddScopeScreen` | 6 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 056 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:17` — `AddBreadboardInstances` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 057 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:62` — `AddDcSupply` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 058 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:37` — `AddSignalGenerator` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 059 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Studio.cs:54` — `AddStudioSurface` | 5 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 060 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Boards.cs:186` — `AddBoardLegends` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 061 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:21` — `BeginCableRouting` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 062 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Scope.cs:14` — `AddBenchScope` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 063 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:196` — `AddComponentDetails` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 064 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:505` — `BuildWireRoutePath` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 065 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:697` — `CreateTubePath` | 4 | Implemented first batch; correctness/performance unmeasured |
| 066 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:719` — `Sphere` | 4 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 067 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:45` — `ShowJumperBatchPreview` | 3 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 068 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Jumpers.cs:27` — `AddBreadboardJumpers` | 3 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 069 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:845` — `FitWorkbench` | 3 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 070 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:634` — `Cylinder` | 3 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 071 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CandidateWitnesses.cs:34` — `DrawCandidateWitnesses` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 072 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:142` — `AppendMesh` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 073 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:65` — `BuildWorkbench` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 074 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:118` — `CreateMatGridMesh` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 075 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:478` — `FindVisualRoot` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 076 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:602` — `Box` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 077 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:681` — `CylinderZ` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 078 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:219` — `Rebuild` | 2 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 079 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.AuthoredWireBends.cs:28` — `ShowAuthoredWireBends` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 080 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableGeometry.cs:29` — `ShowCableGeometryPreview` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 081 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:99` — `InstrumentCable` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 082 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:72` — `RecordCableClearance` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 083 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:67` — `ReserveCable` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 084 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CableRouting.cs:87` — `RouteCable` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 085 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.CandidateWitnesses.cs:13` — `ClearCandidateWitnessMarkers` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 086 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.DcSupply.cs:44` — `RefreshSupplyDisplays` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 087 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Generator.cs:16` — `RefreshGeneratorDisplays` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 088 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:66` — `AddContactRing` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 089 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:91` — `OnInsertionFeedbackTick` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 090 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Insertion.cs:25` — `ShowInsertionFeedback` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 091 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:11` — `ClearJumperEditHandles` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 092 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:18` — `ShowJumperEditHandles` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 093 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.JumperEdit.cs:77` — `ShowJumperEditPreview` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 094 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:471` — `FindPinIndex` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 095 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:601` — `TryGetPinPosition` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 096 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs:584` — `WireColorForNet` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 097 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:273` — `AddBoard` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 098 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.cs:559` — `Find` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 099 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/WorkbenchAppearanceCatalog.cs:285` — `FindBackground` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |
| 100 | Rendering | `OcsFFT_Solution/src/OcsFFT.App/Lab/WorkbenchAppearanceCatalog.cs:277` — `FindSurface` | 1 | Pending: profile mesh/rebuild/allocation; distinguish UI-thread work from GPU rendering |

## Measurement / acceptance protocol

For each candidate capture the same real fixture, CPU model/ISA availability, .NET/runtime/build configuration, warm-up state, input size, repeat count, elapsed median/tail and allocated bytes. For WPF also record mesh sizes, scene rebuild frequency and UI frame times. Compare scalar and accelerated paths on identical inputs; retain numerical residual and failure semantics. Avoid attributing summed work or tree-sitter loop counts to elapsed speed. Keep the current no-agent-build/no-agent-test rule; owner-provided timing or an explicitly authorized profiling run is needed before performance acceptance.
