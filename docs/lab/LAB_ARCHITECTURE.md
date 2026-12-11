# OcsFFT Circuit Laboratory — Architecture

> **Name decision (2026-12-06).** The laboratory is **"Circuit Laboratory"**, rail label
> **"Circuit Lab"**, stable instrument id **`circuit-lab`**. The owner's reason: *"لزوما هم
> قرار نیست اونجا آنالوگ باشه، آنالوگ خام، پس بهتره صرفا فوکوس آنالوگ نباشه."* The scope
> is circuits — analog, digital and mixed-signal — so neither the name nor the taxonomy is
> pinned to "analog". The handbook's title keeps "Analog & Digital" because it is his
> document and is not edited; this file is the technical contract and its name is
> technology-neutral on purpose.

**Status:** Phase 0 baseline, frozen 2026-12-06 at commit `6d2c59b` + this commit.
**Governing document:** `OcsFFT_Analog_Digital_Laboratory_Physics_Memory_Modeling_Handbook_v3.md`
**Companion:** `docs/lab/PHASE0_AUDIT_2026-12-06.md` (what exists today and why it is not enough)

This file is the technical contract for the laboratory. Where it disagrees with the
handbook, it does not — it *resolves* the handbook's gaps, and every such resolution
cites the section it resolves.

---

## 1. The four laws of this laboratory

**Law 1 — One graph.** There is exactly one `CircuitGraph`. The breadboard view, the
3D workbench and the simulation kernel all read it. No view may invent an edge, and no
view may hold a second copy of the topology. A wire drawn on the board is a wire in
the netlist. (Handbook §1.1, §3.3, §28.)

**Law 2 — Physics before pixels.** A model is credited only for phenomena it actually
implements with state, not for phenomena named in a comment. If it has no state
variable, it has no memory, and it may not be called memory. (Handbook §2.1, §5, §28.)

**Law 3 — Nothing is Verified unless provenance says so.** A quality tier is computed
from the worst provenance record among a model's parameters. A human cannot type
"Datasheet-calibrated" onto a model built from three typicals. (Resolves handbook D5.)

**Law 4 — Model everything, report what dominated.** Every phenomenon in the
completeness register is modelled by default and its contribution is reported per run.
Nothing is omitted, and nothing that is omitted is hidden. (Owner order; see
`docs/lab/PHYSICS_COMPLETENESS.md`.)

---

## 2. Project layout

```
OcsFFT_Solution/src/OcsFFT.Core/Lab/            ← NEW, no WPF, no UI
    Domain/
        CircuitGraph.cs          nets, pins, instances, stable ids
        LabProject.cs            versioned document + migration chain
        Provenance.cs            parameter record, quality tier computation
    Model/
        ComponentModel.cs        the contract every device implements
        StateVector.cs           per-instance state, save/restore/reset
        Stamps.cs                Jacobian + RHS contributions
    Solver/
        MnaAssembler.cs          matrix build with branch-current unknowns
        NewtonSolver.cs          NR + Gmin stepping + source stepping
        Transient.cs             BE / trapezoidal, adaptive step
        DenseLu.cs               pivoted LU (≤64 nodes, honest bound)
    Physics/
        ThermalNetwork.cs        Foster/Cauer RC ladder, coupling
        Hysteresis.cs            state-carrying B-H, minor loops
        DielectricAbsorption.cs  multi-branch RC relaxation
        NoiseSources.cs          Johnson, shot, flicker
    Analysis/
        DcOperatingPoint.cs  DcSweep.cs  AcSmallSignal.cs  TransientRun.cs
        NoiseAnalysis.cs
    Adapters/
        ProbeModel.cs            Ideal / Realistic, loading stamp
        MeasurementAdapter.cs    → existing Scope / FFT / STFT
        SpiceAdapter.cs          seam only; not implemented in Phase 1
```

**Why `Core/Lab` and not inside `Signals`.** `Signals/` already holds 200 files and
88 600 lines of solver-shaped fragments. Adding a fourteenth fragment there would
repeat the mistake this round exists to stop. The new laboratory gets its own
namespace, `Enf.OcsFFT.Core.Lab`, with its own tests, and nothing in it may depend on
`Signals/`.

**What may depend on what:**

```
Lab.Domain        depends on nothing
Lab.Model         depends on Domain
Lab.Solver        depends on Model
Lab.Physics       depends on Model
Lab.Analysis      depends on Solver
Lab.Adapters      depends on Analysis
App/Views/Lab     depends on Adapters   ← the only WPF layer
```

A dependency pointing the other way is a defect, and the static checks should grow a
rule for it once the namespace exists.

---

## 3. The domain model

### 3.1 Identity

Everything that can be referenced has a stable string id, generated once and never
recycled:

| Type | Id example | Lifetime |
|---|---|---|
| `ComponentDefinitionId` | `resistor.metal-film.1e4` | library, shared |
| `ComponentInstanceId` | `r3` | project, unique |
| `PinId` | `r3.1` | instance + pin number |
| `NetId` | `n$vdiv_mid` | project, unique |
| `ProbeId` | `prb1` | project, unique |
| `StateVariableId` | `r3.Tj` | instance + variable |

Ids are **never array indices**. A state snapshot stores states by
`StateVariableId`, so re-ordering a model's state array cannot silently load the wrong
value. (Resolves handbook D3.)

### 3.2 Graph

```csharp
public sealed class CircuitGraph
{
    public IReadOnlyList<ComponentInstance> Components;
    public IReadOnlyList<Net> Nets;
    // A Net is the ONLY definition of connectivity:
    //   nets[i].Pins = { "r3.1", "r4.2", "n$vdiv_mid" }
    // Two pins are connected iff one Net names both.
}
```

There is no `Wire` type in the graph that carries connectivity. A wire **is** a
membership in a net. The board stores where the copper is drawn; the graph stores what
is electrically joined. Moving a drawn wire without changing the net changes nothing;
changing the net changes everything. (Resolves handbook §3.3 and §15.)

### 3.3 Project document

Versioned JSON. Every document carries:

```json
{
  "schemaVersion": 1,
  "appVersion": "…",
  "graph":  { … },
  "layout": { … },
  "environment": { … },
  "probes": [ … ],
  "state": { "r3.Tj": 41.2, "c1.da1": 0.003 },   // by StateVariableId
  "runHeader": { "probeLoading": "Realistic", "seed": 12345 }
}
```

Migration is a chain of `Migrate_1_to_2`, `Migrate_2_to_3`, each pure. A document
newer than the code is **refused with a clear message**, never partially loaded.
(Handbook §21, §24.)

---

## 4. The component model contract

Every device implements one interface. This is the contract from handbook §4.2, made
concrete enough to compile.

```csharp
public interface IComponentModel
{
    string ModelId { get; }              // "diode.shockley.1"
    int    ModelVersion { get; }
    IReadOnlyList<Terminal> Terminals { get; }   // pin name + domain
    IReadOnlyList<ParameterSpec> Parameters { get; } // name, unit, min/typ/max, provenance
    ValidityRange Validity { get; }      // T, V, I, f limits

    // State: allocated per instance, saved by id, never by index.
    StateVector CreateState(ComponentInstance instance);
    void        Reset(StateVector state, ResetKind kind);

    // Physics. Stamps into the matrix; never returns a finished answer.
    void Stamp(StampContext ctx, ComponentInstance instance, StateVector state);

    // Optional analyses; a model that does not support one says so by returning null.
    double? SmallSignalGain(double freqHz, …);
}
```

**`StampContext` carries the temperature and the timestep**, so a model cannot quietly
use a global room temperature. `Reset(ResetKind)` distinguishes the six start modes
from handbook §5.2: `ColdStart`, `OperatingPoint`, `TransientFromInitial`,
`WarmRestart`, `PowerCycle`, `ResetSelected`.

### 4.1 Provenance and the computed tier

```csharp
public sealed class ParameterSpec
{
    public string Name, Unit;
    public double Min, Typ, Max;      // min/typ/max kept SEPARATE, never merged
    public Provenance Provenance;     // where each number came from
}

public sealed class Provenance
{
    public SourceKind Source;         // ManufacturerModel | Datasheet | CurveExtracted
                                      // | Estimated | GenericFamily | UserDefined
    public string Url, Revision;
    public string PageOrFigure;       // "p.7 fig.9"
    public double? UncertaintyPct;    // required when CurveExtracted or Estimated
}
```

`QualityTier` is computed: the **worst** `SourceKind` among the model's parameters.
A model cannot display a tier better than its weakest parameter. (Resolves D5.)

---

## 5. The solver, and what it refuses to be

### 5.1 Assembly

MNA with **explicit branch-current unknowns** for voltage sources and inductors. No
Norton resistor substitutes a voltage source — that is the defect in
`DspPhaseT2StandardEngine` line 120, where a 1 MΩ "bigG" stands in for an ideal source.

Matrix dimension = `nodes − 1 + voltageSources + inductors`. Node 0 is ground and is
never a row.

### 5.2 Companion models

| Element | Backward Euler | Trapezoidal |
|---|---|---|
| C | `Geq = C/h`, `Ieq = Geq·v(t)` | `Geq = 2C/h`, `Ieq = Geq·v(t) + i(t)` |
| L | `Req = L/h`, `Veq = Req·i(t)` | `Req = 2L/h`, `Veq = Req·i(t) + v(t)` |

Both are implemented because stiff circuits need BE and accurate circuits need
trapezoidal. Which one ran is recorded in the run header — a result without its
integration method is not a result.

### 5.3 Nonlinear solution

Newton-Raphson on the assembled matrix, with:

- **the real Jacobian** from per-component stamps (never a numeric approximation for
  a model that can supply its derivative);
- **voltage limiting** on pn junctions (the standard `vcrit` clamp);
- **Gmin stepping** when the cold-start Newton diverges;
- **source stepping** after Gmin stepping fails;
- **per-iteration residual logging** so a failure reports *where* it stopped.

A convergence failure is a first-class result: it names the node, the iteration, the
residual, and a suggested cause. Never the string "Simulation Failed" alone. (Handbook
§20.4.)

### 5.4 What Phase 1 does not build

- No sparse solver. Dense pivoted LU, ≤64 nodes, with the bound asserted.
- No Gear/BDF. BE and trapezoidal, with adaptive step by local truncation error.
- No ngspice adapter implementation — only the seam.

These are Phase 3 decisions carrying a benchmark, per handbook §12.5, and Phase 1 says
so in the code rather than pretending the capability is there.

---

## 6. State, memory and the six start modes

### 6.1 What is stored

A `StateVector` is a map from `StateVariableId` to `(double value, string unit)`. Every
variable declares: unit, initial value, valid range, evolution law, and **behaviour at
power-off**. The last one is what makes power-cycle meaningful: body temperature and
remanent flux survive, junction charge does not.

### 6.2 The six modes (handbook §5.2), implemented as an enum, not a checkbox

`ColdStart` clears everything. `WarmRestart` restores the snapshot exactly.
`PowerCycle` clears only the variables whose power-off behaviour is `Clears`.
`ResetSelected` takes a list of ids and touches nothing else. A self-test pins that
`PowerCycle` preserves `Tj` and `da1` and clears `qj`.

### 6.3 History

History is stored as **state, not as a buffer.** Dielectric absorption is N parallel RC
branches, each with its own state variable — not a log of past voltages. Hysteresis is
a state-carrying differential model with a manifold, not a lookup of the last 100
points. (Handbook §5.4 forbids the unbounded buffer, and §28 forbids the single-valued
curve.)

---

## 7. Rendering — true 3D

**Authoritative specification: `docs/lab/RENDERING_DECISION.md`.**

The workbench is a real 3D scene in WPF `Viewport3D` — perspective camera, light rig,
lit meshes, picking — with no external dependency. Every component, the board, the wires,
the instruments and the probes are 3D objects at **1:1 metre scale**.

The earlier proposal to extend the CPU rasteriser `Native3DSceneViewport.cs` is withdrawn.
A rasteriser on a `DrawingContext` cannot give the bench look the product depends on. That
file stays in service for the RF radiation-sphere view and is not extended.

Three consequences for the architecture:

1. **`ComponentInstanceId` → `GeometryModel3D`** binding lives in a registry in the App
   layer. The domain never knows a mesh exists.
2. **No coordinate is connectivity.** A click resolves geometry → instance id → pin id
   through the registry. The graph is never derived from position.
3. **The 2D HUD stays 2D.** Measurement numbers and menus are a crisp overlay; only
   objects are 3D.

## 8. Performance rules

- The kernel never runs on the UI thread. Cancellation is a token, checked between
  timesteps, never between Newton iterations (cancelling mid-Newton leaves no valid
  state).
- A transient run publishes **downsampled** samples to the UI; the full series stays
  in the run store. The UI must never be asked to draw a million points — this lesson
  was paid for in R296c/4 of this same repository.
- Probe data crosses to the scope through a bounded buffer with backpressure, never a
  growing queue.

---

## 9. Constraints inherited from the existing repository

These are not optional and a future agent must not break them:

| Constraint | Where | Consequence |
|---|---|---|
| `WorkbenchInstruments.All` pinned to 29 | `SelfTestCases.cs:8794` | Adding the lab updates this to 30 in the same commit, with a comment |
| Navigation via `DspLabBridge.RequestOpenInstrument(id)` | `App/Services/DspLabBridge.cs:94` | New lab registers a stable id |
| No compiler in the agent sandbox | environment | Every change provable by inspection + `tools/static_checks.py` |
| Static baseline: 28 known failures of 383 | `tools/static_checks.py` | Do not add a 29th; diff against the baseline |
| Persian writing rules | `docs/PERSIAN_WRITING_RULES.md` | RLM at every Persian↔Latin boundary in new Persian docs |
| C# language level | `LangVersion=latest`, `net10.0` | The `// C# 7.3` comments in old files are stale; new code may use modern C# but should stay plain for readability |
