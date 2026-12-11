# Phase 0 — Audit of the OcsFFT Analog & Digital Electronics Laboratory

**Date:** 2026-12-06
**Commit audited:** `6d2c59b` (branch `arena/53376ff1-projech-ocsfft`, handbook added in this commit)
**Governing document:** `OcsFFT_Analog_Digital_Laboratory_Physics_Memory_Modeling_Handbook_v3.md`
**Phase 0 rule obeyed:** no file was deleted, moved or rewritten. Every claim below is
from reading the tree at that commit, with file and line cited, so a later agent can
re-check it rather than trust it.

---

## 0. The answer first

The repository does **not** have a circuit simulator. It has **thirteen independent
solver-shaped fragments** and several of them are named after physics they do not
implement. The distance to the handbook is not "add features" — it is "there is no
single circuit model, no state, and no honest solver to build on".

Three things are genuinely good and must be reused, not rewritten:

1. **`CircuitLabEngine.cs`** — an exact ZOH state-space solver for RC/RL/RLC, with a
   real 3×3 matrix exponential (`MatrixExp3x3`, line 693). This is the only correct
   linear sampler in the tree.
2. **`DspPhaseAH1ZeroGapEngine.cs`** — a real N×N MNA with Newton-Raphson on the
   assembled matrix (lines 148–220), Shockley diode and Ebers-Moll companion stamps,
   Gmin, and 0.65 damping. Small (≤12 nodes) and DC-only, but it is a real solver.
3. **`Native3DSceneViewport.cs`** — a working CPU 3D rasteriser: perspective-less
   camera rotation, triangle rasterisation with a **real Z-buffer** (line 480) and
   Lambert shading. Already live in the Robotics and RF labs.

Everything else in the "circuit" space is arithmetic dressed as simulation.

---

## 1. Subsystems found, with real status

### 1.1 The solver fragments (all under `OcsFFT_Solution/src/OcsFFT.Core/Signals/`)

| File | What it claims | What it does | Verdict |
|---|---|---|---|
| `CircuitLabEngine.cs` (1130) | Exact ZOH state-space, RC/RL/RLC | Real 3×3 matrix exponential, real A matrix, exact step | **Correct, narrow.** 4 hard-coded topologies only |
| `DspPhaseAH1ZeroGapEngine.cs` (230+) | "True N×N SPICE matrix MNA" | Real MNA + Newton on the matrix. ≤12 nodes, DC only, no C/L transient | **Correct, narrow.** Honest name |
| `DspPhaseT2StandardEngine.cs` (16) | "Free-Form Node-to-Node MNA Solver (DC/AC/Transient)" | Solves DC, then **fabricates** transient as `vIdeal*(1-exp(-t/tau))` (line 148) and AC as `-10·log10(1+(f/fc)²)` (line 159). `V` stamped as a 1 MΩ Norton (line 120). C **collected into one scalar** (line 131) | **Wrong, not just misleading.** See §1.1a |
| `DspPhaseW2Engine.SolveCustomSchematicMna` | "Custom schematic MNA" | Real Newton with per-part stamps; node 1 **pinned** to supply (line 160); ≤12 nodes; DC only | **Half-real.** Cannot represent a floating source |
| `DspFrontierEngine.cs` | "Nonlinear SPICE Newton-Raphson (Shockley/Shichman-Hodges/Ebers-Moll)" | Three **hand-coded one-variable** Newton loops for three fixed circuits (lines 150–210). The BJT branch is a linear `0.004*(vin-0.72)` guarded by `if` (line 199) | **Misleading.** No matrix, no network |
| `DspPhaseAD1DeepEngine.cs` | "Jiles-Atherton Core B-H Hysteresis Loop" | `B = 1.45*tanh((H + 45·cos(θ))/140)` — a **tanh with a cos injected** to look like a loop (line 145) | **Violates handbook §28.** See §1.1b |

### 1.1a — The "Free-Form MNA" is numerically wrong, with the arithmetic

This matters more than the naming, because a wrong number is worse than a missing
feature: the user believes it. The engine computes

```csharp
double tau = Math.Max(1e-5, (rTotal * 0.25) * Math.Max(1e-9, cTotal));   // line 140
```

where `rTotal` is the **sum of every resistor in the circuit** (line 122) and `cTotal`
is the **sum of every capacitor** (line 131). The real time constant of a resistive
divider loaded by one capacitor is the parallel combination, not the sum. Measured on a
plain divider, source → R1 → node → R2 → ground, with C from node to ground:

| R1 | R2 | C | true τ = (R1‖R2)·C | engine τ | error |
|---|---|---|---|---|---|
| 1 kΩ | 1 kΩ | 100 nF | 50.0 µs | 50.0 µs | 1.00× (coincidence) |
| 1 kΩ | 3 kΩ | 100 nF | 75.0 µs | 100.0 µs | **1.33×** |
| 100 Ω | 10 kΩ | 100 nF | 9.90 µs | 252.5 µs | **25.5×** |

The first row agreeing is the trap: equal resistors make `(R1+R2)·0.25` equal `R1‖R2`,
so a spot check on a symmetric circuit passes and hides the defect. The third row is a
perfectly ordinary divider and the answer is wrong by a factor of twenty-five.

Two further errors in the same function:

- The transient asymptote is `vIdeal` for **every** node. There is one waveform for the
  whole circuit, so a multi-node circuit cannot show two different node voltages.
- The AC response is real-only: `-10·log10(1+(f/fc)²)` has magnitude but **no phase**,
  and every node shares one curve. A first-order network has a −45° point at fc that
  this cannot represent.

**Consequence for this project:** `DspPhaseT2StandardEngine` may not be used as a
laboratory solver, and its name should be corrected in a later round (not in Phase 0,
which forbids touching files). The laboratory's own RC test — τ from the parallel
combination, 63.21 % at one τ — is designed to catch exactly this class of error.



### 1.1b — The "Jiles-Atherton" has no state, therefore no hysteresis

The line labelled *Jiles-Atherton Core B-H Hysteresis Loop* is:

```csharp
res.CoreFluxB[i] = 1.45 * Math.Tanh((hVal + 45.0 * Math.Cos(theta)) / 140.0);   // line 145
```

`B` is a **pure function of `(H, theta)`**. It has no state variable and reads nothing
from the previous sample, so it cannot have remanence, cannot form a minor loop, and
cannot depend on the path by which the core arrived. Evaluate it at `H = 0`:

| theta | B at H = 0 |
|---|---|
| 0 | +0.4507 |
| pi | -0.4507 |

The two differ only because theta differs. That is the tell: a real B-H loop has **two
distinct B values at H = 0 for the same material state**, the ascending and descending
branches, and that separation IS the remanence. Here the separation comes from an
externally supplied phase, not from stored magnetism. Remove `cos(theta)` and the
function straightens into a single-valued saturation curve.

**What a correct model needs**, per handbook section 9.3 and 28: a state variable
(magnetisation or flux) evolved by a differential law, so that the two branches are the
same function evaluated at different stored states. Jiles-Atherton does this with an
effective field and a differential equation for the irreversible magnetisation;
Preisach does it with a distribution of hysteretic relays. Either satisfies the red
line; neither is a `tanh`.

**Consequence:** the laboratory implements hysteresis as a state-carrying differential
model in `Core/Lab/Physics/Hysteresis.cs`, and a self-test drives a triangle wave and
asserts that `B` at `H = 0` takes two distinct values on the two branches. That test
cannot pass with a `tanh`.

### 1.2 What does not exist anywhere in the tree


| Capability the handbook requires | Occurrences | Meaning |
|---|---|---|
| Dielectric absorption (any form) | **0** | §6.2 memory model absent |
| Remanence / Preisach | **0** / **0** | §9.3 magnetic memory absent |
| Reverse recovery | **0** | §7.1 absent |
| Thermal network / self-heating | **0** / 3 mentions | §9.1 electrothermal absent |
| `EbersMoll` / `GummelPoon` as named models | **0** / **0** | only the label in a comment |
| Transmission line / S-parameter in a circuit | 0 in circuit context | §10.1 absent |
| Persistent state across runs | 0 | §5 absent |
| Circuit project file (save/load a lab) | **0** | §21 absent |
| Probe loading model | 0 | §16.3 absent |
| Schematic symbol editor | 0 (canvas only) | §15 absent |

### 1.3 The visual / lab side

- `NativeBreadboardCanvas.cs` (App/Controls) — a **fixed 14-column breadboard**,
  painted in WPF `Canvas`, with hard-coded parts (line 39: one resistor, one LED).
  Probes are columns, not terminals. It calls `SolveCustomSchematicMna` per probe.
- `NativeCircuitCanvas.cs` — a second, separate canvas drawing.
- `Native3DSceneViewport.cs` — the real CPU 3D renderer (Z-buffer, Lambert). Used by
  Robotics and RF only. **Not connected to any circuit model.**
- `NativeMesh3D.cs` (Charting.Native) — orthographic mesh, display-only, no Z-buffer.
  Different thing; do not confuse the two.
- The 3D scene and the breadboard **share no data**. Handbook §1.1 and §28 forbid
  exactly this: two sources of connectivity.

### 1.4 Registration and test infrastructure (the constraints to respect)

- `WorkbenchInstruments.All` (Core/Workbench.cs) is **pinned to 29 entries** by a
  self-test (`SelfTestCases.cs:8794`). Adding a lab **will** break that check; the
  count must be updated deliberately, in the same commit, with a comment.
- Lab navigation goes through `DspLabBridge.RequestOpenInstrument(id)`
  (App/Services/DspLabBridge.cs:94).
- Self-test batteries live in `Core/SelfTest/*Tests.cs` and register into one master
  list. The current total is **9956 cases, 0 failed** (his run, 2026-12-06).
- Static battery: `tools/static_checks.py`, 383 checks, baseline 28 known failures.
- **There is no compiler in the agent sandbox.** Verification is
  `tools/static_checks.py` + a parse check + hand arithmetic. Any code must be
  provable by inspection.

---

## 2. The five defects in the handbook itself

The handbook is the governing document. It has five internal gaps that will cause a
future agent to build the wrong thing. Each is resolved here, and the resolution is
binding for this project.

### D1 — §14.6 asks for a 3D renderer decision, and the answer changed

**Superseded 2026-12-06 by owner order.** See `docs/lab/RENDERING_DECISION.md`.

The first version of this audit proposed extending `Native3DSceneViewport.cs`, the
existing CPU rasteriser. That was wrong for a reason the owner stated directly: a CPU
rasteriser on a WPF `DrawingContext` is a 1990s technology, and a laboratory that has to
look and feel like a real bench cannot be built on it. It also cannot do per-pixel
lighting, reflections or depth-correct transparency at bench resolution and rate.

Two facts decide the replacement, and neither is a matter of taste:

1. **nuget.org is unreachable from the agent sandbox** (`curl` → `000`, only github,
   npm, pypi and files.pythonhosted are reachable). Any third-party 3D package added
   now cannot be restored, compiled or verified by anyone working in this environment.
   It would sit in the `.csproj` as an untested, unbuildable dependency.
2. **WPF already ships a real 3D pipeline**: `Viewport3D`, `PerspectiveCamera`,
   `MeshGeometry3D`, `DiffuseMaterial`/`SpecularMaterial`, `DirectionalLight`/
   `AmbientLight`. It is **already in production in this repository** in
   `Robotics/WpfRobotRenderers.cs` (863 lines, real perspective camera at line 264,
   real lights at 323-324) and `Robotics/RoboticsMesh3DBuilder.cs`. It is GPU-accelerated
   through Direct3D, and it needs no dependency at all.

**Decision:** the workbench is a true 3D `Viewport3D` scene. Camera, lighting, materials
and picking are specified in `RENDERING_DECISION.md`. No third-party renderer.

The one thing the existing robotics code lacks is **picking** — there is no
`VisualTreeHelper.HitTest` / `RayMeshGeometry3DHitTestResult` anywhere in the tree — and a
3D bench where you cannot click a component does not exist. That is Phase 2 work, not a
reason to keep a rasteriser.

### D2 — §12.1/§12.5 demand a DAE solver, but the realistic first step is narrower

The handbook asks for MNA/DAE, sparse solving, Gear/BDF, line search, Gmin/source
stepping and an ngspice adapter, all in one breath. That is a multi-year body of work
and it has already been attempted badly thirteen times in this tree.

**Resolution:** Phase 1 builds **one** solver with a hard boundary and an honest name:

- MNA with **proper branch-current unknowns for voltage sources** (no 1 MΩ Norton
  kludge — see defect 1 above).
- Companion models for R, C, L with **backward Euler and trapezoidal**, adaptive step
  by local truncation error.
- Newton with a **real Jacobian** from per-component stamps, Gmin stepping and source
  stepping, and per-iteration residual reporting.
- **No sparse solver in Phase 1.** Dense LU with partial pivoting covers the node
  counts a breadboard actually has (≤64). Sparse is a Phase 3 decision with a
  benchmark, per handbook §12.5.
- ngspice adapter: **deferred, not refused.** It is an *adapter seam*, designed in
  Phase 1, implemented when there is something to compare against.

### D3 — §5 and §2.3 require state validity ranges, but no persistence format is specified

§5.3 says snapshots must carry model version and parameter ids and detect migration
need; §21 says the project file must be versioned and migratable. Neither says how.

**Resolution:** the project format is defined in `LAB_ARCHITECTURE.md` §6 as versioned
JSON with an explicit `schemaVersion` and a `migrate(from, to)` chain. Model state is
stored **by parameter id**, never by array index, so a re-ordered model cannot silently
load the wrong state.

### D4 — §16.3 requires probe loading but does not say who owns the load

If a probe's 10 MΩ and 15 pF are stamped into the matrix, then two probes on one node
change the answer, and a probe placed "just to look" changes the circuit. That is
physically true and pedagogically valuable, but it must not silently invalidate a run
the user already trusts.

**Resolution:** a probe has an explicit `LoadingModel` with three values — `Ideal`
(zero load), `Realistic` (R/C stamped into the matrix), `RealisticButExcluded` (load
computed and **reported** but not stamped). The default is `Realistic`. The run header
records which was used, and a self-test pins that the ideal and realistic results
differ by the predicted amount.

### D5 — §22.4 requires per-model acceptance but gives no honest floor for "no data"

§18.4 allows an "estimated" model when data is missing, and §22.4 says such a model
must ship at low confidence, not "Verified". But nothing stops an agent from stamping
"Datasheet-calibrated" on a model built from three typical values.

**Resolution:** quality tier is a **computed** field, not a label a human types. It is
derived from the provenance record: the worst tier among the model's parameters wins.
A model whose every parameter carries `source: "estimated"` cannot display a tier
better than `Estimated`. This is enforced in code and pinned by a self-test.

---

## 3. Target architecture

One model, three views, one solver. No layer may own another layer's truth.

```
                    ┌──────────────────────────────┐
                    │  LabProject (versioned JSON) │
                    └───────────────┬──────────────┘
                                    │
        ┌───────────────────────────┼───────────────────────────┐
        │                           │                           │
┌───────▼────────┐        ┌─────────▼─────────┐       ┌─────────▼──────────┐
│ CircuitGraph   │        │  BoardLayout      │       │ Environment        │
│ nets, pins,    │◄──────►│  placement, wires │       │ temp, airflow,     │
│ topology ONLY  │  ids   │  to the same ids  │       │ heatsink           │
└───────┬────────┘        └─────────┬─────────┘       └─────────┬──────────┘
        │                           │                           │
        │        ONE source of connectivity. Neither the 3D      │
        │        scene nor the breadboard may invent an edge.    │
        │                           │                           │
        ▼                           ▼                           ▼
┌──────────────────────────────────────────────────────────────────────┐
│  SimulationKernel                                                    │
│  netlist compile → MNA + branch unknowns → Newton → transient        │
│  stamps: R/C/L companion, diode, BJT, MOSFET    state: per-instance  │
└───────────────────────┬──────────────────────────────────────────────┘
                        │
        ┌───────────────┼────────────────┬──────────────────┐
        ▼               ▼                ▼                  ▼
┌──────────────┐ ┌────────────┐ ┌────────────────┐ ┌────────────────┐
│ Physics      │ │ Analysis   │ │ ProbeModel     │ │ StateStore     │
│ thermal,     │ │ DC/AC/TR/  │ │ Ideal/Real     │ │ snapshot,      │
│ magnetics,   │ │ noise/FFT  │ │ loading        │ │ warm restart   │
│ noise        │ │            │ │                │ │                │
└──────────────┘ └─────┬──────┘ └───────┬────────┘ └────────────────┘
                       │                │
                       ▼                ▼
              ┌────────────────────────────────┐
              │ MeasurementAdapter             │
              │ → existing Scope / FFT / STFT  │
              └────────────────────────────────┘
```

**The rule that makes this different from what exists:** there is exactly one
`CircuitGraph`. The breadboard, the 3D workbench and the solver all read it. If a wire
is added on the board, the solver sees an edge; if a node is renamed in the schematic,
the board shows the new name. There is no second copy of the topology anywhere.

---

## 4. Rendering decision (resolves D1)

**Final: true 3D via WPF `Viewport3D`, no third-party renderer.** Full specification in
`docs/lab/RENDERING_DECISION.md`.

| Criterion (§14.6) | WPF `Viewport3D` | CPU rasteriser (rejected) | Third-party (rejected) |
|---|---|---|---|
| True 3D, GPU | **yes** | no (2D buffer) | yes |
| Already in this repo | **yes, 863 lines** | yes | no |
| Add a dependency | **none** | none | yes, and **unrestorable here** |
| Per-pixel lighting / materials | with a `DrawingBrush` specular map | no | yes |
| Picking | `RayMeshGeometry3DHitTestResult` | manual colour-id pass | varies |
| Text overlay & labels | trivial (WPF adorner / 2D layer) | manual | needs a toolkit |

The reason the CPU rasteriser is rejected is not performance alone: it cannot produce the
look the product needs, and the product's realism claim rests on looking like a bench.
The reason third-party is rejected is that it cannot be verified in this environment, and
an unverifiable dependency in a build that claims 99.99 % realism is a contradiction.

## 5. Test plan

Three independent levels, as §22 requires. Every test must be provable without a
compiler, because the agent sandbox has none.

**L1 — numerical.** Closed-form checks against circuits whose answer is known by hand:
RC step at one tau = 63.21 %; series RLC damping ratio and ringing period; energy
balance of a capacitor discharge (½CV² in, ½CV² out); residual monotonicity under
Newton; timestep refinement convergence. These are arithmetic, not golden files.

**L2 — model.** Each component model against a hand-computed reference: diode forward
voltage at a known current; BJT beta at a known Ic; DA voltage rebound after a fixed
open-time percentage; capacitor ESR zero frequency; inductor saturation roll-off. Each
model carries min/typ/max and the test uses all three.

**L3 — integration.** Node → probe → adapter → existing scope: a known waveform must
arrive at the scope unchanged. Ideal vs realistic probe must differ by the predicted
amount (D4). Save → load → re-run must reproduce the state.

**Honest floor:** a model with no reference data is tested only for *self-consistency*
and *range clamping*, is labelled `Estimated`, and is never counted as validated.

---

## 6. Phase 1 backlog

Each item has an acceptance test that can be checked by arithmetic.

| # | Deliverable | Depends on | Acceptance |
|---|---|---|---|
| 1 | `CircuitGraph` (nets, pins, instances, stable ids) | — | Two pins connect iff one net names both; ids survive save/load |
| 2 | `LabProject` versioned JSON + migration chain | 1 | Round-trip is byte-identical; unknown field is preserved or refused explicitly |
| 3 | MNA kernel: R/C/L companion, branch-current V/L, BE + trap | 1 | RC step at 1 tau = 63.21 % ± 0.1 %; energy balance ± 1e-9 |
| 4 | Newton with real Jacobian, Gmin + source stepping | 3 | Diode clipper converges from cold start; residual falls every iteration |
| 5 | Analysis: DC op, DC sweep, transient, AC, FFT | 3,4 | Series RLC resonant peak matches Q by hand |
| 6 | Probe model with loading (D4) | 3 | Ideal vs 10 MΩ‖15 pF differs by the predicted divider amount |
| 7 | Measurement adapter → existing scope | 3 | Known sine arrives at the scope with the same amplitude to 1e-9 |
| 8 | Breadboard + 3D on the one graph | 1 | Adding a wire changes the solver's answer; moving a part changes nothing |
| 9 | Register the instrument, update the pinned count | — | 30 entries, self-test updated deliberately with a comment |

**Out of scope for Phase 1, deliberately:** semiconductor models beyond a level-1
diode, magnetic memory, thermal networks, mixed-signal, IBIS, SPICE import.

---

## 7. Open questions that actually block work

Only two, and both are answerable by him in one line. Everything else is a taste
question and is not asked.

1. **Lab name.** The handbook's title says "Analog & Digital Electronics Laboratory".
   An instrument needs a short rail label (the rail already has "RF Lab", "DSP Lab",
   "Parts Vault"). Suggested: **"Analog Lab"** with full name
   "Analog & Mixed-Signal Laboratory". Confirm or replace.
2. **What Phase 1 must *look* like.** The handbook is explicit about the physics and
   vague about the first screen. The proposed first screen is the breadboard plus the
   scope, with a component palette on the left — no 3D table until Phase 2. Confirm
   that this is the right first impression, or say that the 3D table must be first.
