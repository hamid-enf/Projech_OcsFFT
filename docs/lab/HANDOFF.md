# Latest source-only checkpoint — effective oxide storage (schema 40)

Seven aluminium-electrolytic/tantalum identities now retain explicit effective
oxide construction: integrated anode roll or porous pellet envelope/surface,
oxide thickness/permittivity/resistivity, conducting-phase transport parameters,
collector/contact loss and declared low-frequency use ceiling. Shared geometry
supplies cutaway scene/drawing, carrier/axial/radial orientation and separated
contact routing. C, ESR and internal oxide leakage are construction-owned; the
actual leakage primitive is compiled across main C behind ESR/lead branches.

Added strict nested persistence (legacy fixed equivalents not auto-fitted),
reviewed physical editor, imposed field/AC-loss CSVs, independent design changes,
isolated-main-C/oxide-R relaxation table and accepted main/ESR/leakage endpoint
inspection with reverse-polarity warnings, not reverse safety/damage claims.
Relevant right-dock dispatch retains the minimal top transport and wire behavior.
Source inspection: 33 changed/new C# syntax trees parsed without syntax errors;
XAML and event names checked; 844 changed-file assignment expressions inspected
with no readonly-field finding. Member-access scan: 17 repository-wide findings,
none in changed files. More than 1000 useful production additions, excluding
tests/docs/comments/blanks/brace-only lines.
OxideCapacitorTests authored/registered; no build, executable tests, CI or
static_checks.py. Source scans are not compilation/solver/WPF runtime proof.

Effective surface enhancement/density and transport inputs remain educational,
not manufacturer etch/pore calibration. Heating, aging, formation, breakdown,
safe-voltage/ripple ratings and all-family qualification remain incomplete.
See DISCRETE_LIBRARY.md schema40 section for exact approximation boundaries.

---

# Latest source-only checkpoint — layered ceramic/mica construction (schema 39)

Eight generic/educational ceramic-disc, mica-stack and MLCC-carrier definitions
now have shared physical dielectric/electrode inventories and geometry-owned
zero-field C and distributed sheet/contact ESR. Class-two material knees/limits
scale from field times actual gap thickness; existing reversible charge/energy
and imposed ambient laws are retained as explicitly attributed approximations,
not manufacturer qualification. Added strict persistence, package-axis/RC guards,
physical editor/drawing/cutaway scene, independent imposed-field/tangent exports,
integer-gap design alternatives and accepted electrical endpoint inspection.

Critical cross-cutting source correction: pre-39 shared ParameterSpec persistence
omitted value/frequency validity and page/revision attribution. Schema39 now
retains them with dimensional/duplicate/range checks. This cannot recover limits
already absent in an older physical file: such a file may still be refused, not
silently fitted or assigned invented historical validity. See the latest
DISCRETE_LIBRARY.md section for exact semantics and migration caveats.

Relevant right-dock actions are hidden for unrelated selections; jumper selection
still does not open the dock and the minimal top transport is unchanged.
Source inspection: 33 changed/new C# syntax trees parsed, changed-file readonly
assignment scan clean, XAML parsed and event-handler names present. Member-access
scan has 17 repository-wide findings and none in changed files. These checks
are source inspection only, not compilation or execution.
LayeredCapacitorTests authored/registered, including synthetic accepted endpoint
fixtures and metadata round trips; no executable test, build, CI or static_checks.py.
Source-only findings are not runtime, solver or WPF visual evidence. Remaining
families and manufacturer/mechanical qualification are still incomplete; this is
not an all-library readiness claim.

---

# Current checkpoint — Roll, instrument sliders/palette and source clock selection

Owner prior-patch evidence: 5685 passed / 0 failed; Circuit Laboratory 80/369
core, 289 core + 7 external skipped. Owner sees DC voltage and about 2 Vpp on
second generator-fed scope channel. New patch not executed by agent.

New scopes default to appended enum Roll=3; saved modes retain values/meaning.
Roll button changes acquisition without resetting the circuit, anchors newest
sample at zero and does not seek/claim a trigger. Strict source/receiver sampling
is preserved via BenchClockSelection auto-refinement of live maximum timestep.
No source retuning, skipped physics or independent wall-clock simulation claim.

Shared dark instrument templates, exact-text/log/signed-log/zero/integer sliders,
manual display-only live knobs, generator pending preview and tabbed editor.
Compact wire overlay replaces automatic inspector BringIntoView; explicit Edit
opens narrow inspector. Keyboard camera movement now has a timed smooth loop;
board toolbar arrows still perform discrete assembly moves/full scene rebuild.
Scope common-return warning explicitly distinguishes joining from isolation.

BenchRollingClockTests authored/registered under existing core scope case;
BenchInstrumentUiTests authored as an additional Windows external registration.
No build, CI, executable tests or static_checks.py by agent. Source-only checks
are not runtime evidence. Isolated domains and 10k useful production-line floor
remain incomplete. Details: latest BENCH_REFERENCE_AND_PANEL_TRIAGE.md section.

## Previous checkpoint

# Current checkpoint — live scope volts, coarse-clock pacing and control layout

Owner result before patch: 5663 passed / 0 failed; Circuit Laboratory 80/369
core cases, 289 core + 7 external skipped, not master coverage.
Default pace changes from .001 to 1 sim s/wall s, with explicit next-step wait
readout. Native scope now plots actual receiver volts; auto range and Core fit
include electrical zero. Optional live Auto window uses real buffered samples
during warm-up and coarse stepping, without weakening receiver/source guards.
Physical display labels per-channel zero/mean/RMS and actual captured time span.
Controls reorganized into task tabs with labelled channel grid and wider dock.
Registered ScopeLiveDisplayTests and one-second continuous PSU/scope regression;
none executed by the agent. Source checks only, no build/tests/CI/static_checks.py.
Windows runtime and visuals remain unverified; isolated domains and 10k useful
production-line delivery floor remain incomplete. See latest section of
BENCH_REFERENCE_AND_PANEL_TRIAGE.md for semantics and limits.

## Previous checkpoint

# Current checkpoint — instrument-only reference and panel interaction

Owner scoped result before this patch: 5650 passed / 0 failed; 80/369 core
cases, 289 core + 7 external skipped. Not a master run or evidence for new code.
Right-button orbit reverses both axes. Instrument vector panel artwork now matches
physical aspect ratio with fitted typography/contrast/frame; scope text aspect
corrected independently from waveform geometry. Toolbar RET/DC/SIG tools gain
explicit labels and high-contrast surfaces.

BenchReference prepares a private solver graph with an automatic datum at the
first fully connected PSU negative (generator return fallback) only when no
explicit reference exists. No net merges, extra bond/gmin or user-graph mutation.
App compilation chooses datum after physical contacts, before instrument elements;
shared transient plans also prepare reference snapshots. UI resolves reference
from compiled graph and excludes private physical nets from automatic measured
net selection. Actual floating islands and missing returns remain refusals.

Registered unexecuted instrument-only PSU/scope/Play/reference-isolation cases
and App vector panel aspect assertions added. No build, CI, executable tests,
static_checks.py or profiling. Source syntax/XML/member/assignment/whitespace
checks only; owner Windows visual/interaction and circuit experiment pending.
Details: BENCH_REFERENCE_AND_PANEL_TRIAGE.md. Optimization queue unchanged.

## Previous checkpoint

# Current checkpoint — owner regression triage, empty startup and front view

Owner supplied scoped Circuit Laboratory run: 5537 passed / 3 failed; 80 of
369 core cases ran, 289 core + 7 external skipped. Not a master run. The three
uncaught failures originated in added regression fixtures/oracle drivers:
- TransientIndexOptimizationTests and NonlinearPreparedSolverTests used magnetic
  knee .001 A with max 1 A (1000*knee), outside the declared <=100*knee domain.
  Set only their magnetic maximum to .05 A (50*knee); capacitor cases unchanged.
- ThermalElectricalPlanTests applied -.01 K at a resistor's ambient minimum.
  Out-of-domain perturbations now assert matching legacy/prepared refusals;
  in-domain perturbations retain complete power/residual comparisons. Production
  material/temperature validity and acceptance criteria remain unchanged.

Lab now initializes LoadEmptyWorkspace instead of the RC example: no graph
components, values, probe component, placements, seats, routes or jumper wires.
One default board and disconnected bench instruments remain. Saved projects are
still loaded explicitly with their contents; no saved component data is erased.
Shared fit/default/isometric camera yaw is -65 degrees, on negative-Y instrument
panel side, with the existing elevated 34-degree pitch and fit bounds retained.
Cable warning wording now states geometric cable-envelope proximity, not shorts
or an electrical-safety verdict. Zero warnings continue to hide the note.

Added unexecuted empty physical-network compilation and camera-side assertions
in existing registered suites. Source syntax/member/assignment/whitespace checks
only; no build, CI, executable tests or static_checks.py. Owner must confirm
runtime results and visual orientation on Windows. No new optimization work;
fixed queue remains 51 source-touched / 49 pending / 0 measured acceptances.

## Previous checkpoint

# Current checkpoint — owner build triage and lab diagnostic output

Optimization work paused at owner's request. Repaired reported CS0019 in
BoardMoveIndexOptimizationTests: PinId endpoint comparisons use Equals.
Added LOG dock with severity filter and recent-log export; automatic local
per-window session files under LocalAppData/OcsFFT/Logs/CircuitLab. Bounded
thread-safe memory, per-session disk cap, UTC/sequence/build metadata, caught
exception handler/line/stack, report summaries, UI actions, compilation and
runtime lifecycle/fault events. Observe dispatcher failures without marking
handled. No network upload; review paths/report excerpts before sharing.

Details and manual workflow: DIAGNOSTIC_LOGGING.md. Added registered memory-only
logger tests, NOT executed. Source syntax/XML/member/assignment/whitespace checks
only; no build, CI, executable tests or static_checks.py. The reported compiler
repair and new logger still require owner Windows build/runtime verification.
Optimization queue remains 51 source-touched / 49 pending / 0 measured acceptances.
No optimization completion or runtime correctness claim.

## Previous checkpoint

# Current continuation checkpoint — physical coupling neighborhood

Fixed queue: 51/100 source-touched, 49 pending, zero measured acceptances.
Caller 006 now prepares per-board coupling geometry/strip IDs and uses a sorted
X-neighborhood broad phase, restoring original pair order before unchanged
narrow-phase predicates and capacitor identity allocation. Missing/nonfinite
geometry falls back to original all-pairs/lazy-refusal behavior. Immutable
BreadboardDefinition caches ordinal strip lookup and its read-only list wrapper.
No physical coefficient, geometry epsilon or electrical rule changed.

Frozen pre-change builder and registered ordered-output/graph/report comparisons
written, NOT executed: sparse/dense/reversed/two-board layouts, split rails,
RLC enabled/disabled, custom pitches and rebuild pruning. Source syntax/member/
definite-assignment/whitespace checks only, not compilation. No build, CI,
executable tests, static_checks.py or profiling; no speedup/equivalence claim.
10,000 useful net production-line delivery floor unmet; full task incomplete.
See performance/OPTIMIZATION_QUEUE_100.md for details and limitations.

## Previous checkpoint

# Current continuation checkpoint — nonlinear solve workspaces

Fixed queue remains 50/100 source-touched, 50 pending, zero measured acceptances.
New supporting paths are outside that queue; no additional queue credit taken.
Newton reuses lazy per-Solve Jacobian/residual/trial/RHS scratch through its
existing line search/Gmin/source retries and prepares diode terminal rows lazily.
Nonlinear storage uses per-candidate owner+kind and node/branch indexes with lazy
binding preparation after successful assembly. Equations, arithmetic order,
convergence thresholds, guess clamps and refusal paths are intended unchanged.
No LU reuse across changed Newton Jacobians and no global caches.

Frozen pre-change implementations and registered matrix/solution/full-history
parity tests written, NOT executed. Source syntax/member/definite-assignment/
whitespace checks only, not compilation. No build, CI, executable tests,
static_checks.py or profiling. Speed/equivalence remain unverified. The required
10,000 useful net production-line delivery floor is unmet; full task incomplete.
See performance/OPTIMIZATION_QUEUE_100.md for scope and invariants.

## Previous checkpoint

# Current continuation checkpoint — borrowed scope readers

Queue: 50/100 source-touched, 50 pending, zero measured acceptances. New source
callers 028/043; already-touched scope texture renderer uses borrowed buffers.
Read-only span access keeps captured arrays private and old clone getters intact.
Measurement integration bounds scans to cursor interval; export and texture avoid
full-frame read copies. The transforming mini chart still owns mutable copies.
Front-end validation indexes attached read owners once, retaining kind/terminal
checks. Diode-only thermal equilibrium reuses iteration scratch, not history rows.

Registered unexecuted frozen-oracle tests cover measurement/export, snapshot
isolation and diode thermal history/report parity; stale front-end cases added.
Syntax/member/definite-assignment/whitespace source scans only; no build, CI,
executable tests, static_checks.py or profiling. No compilation or speed claim.
The 10,000 useful net production-line delivery floor is NOT met. Full task remains
incomplete. Details in performance/OPTIMIZATION_QUEUE_100.md.

## Previous checkpoint

# Current continuation checkpoint — session/equilibrium/board indexes

Queue: 48/100 source-touched, 52 pending, zero measured acceptances. Added
immutable transient owner/storage lookups, one-copy drive sampling, prepared
mixed-equilibrium resistor positions with scratch reuse, and board seat-owner
sets prepared once per move. Verified by source inspection that supply candidate
construction only appends after the unchanged session element prefix.

Frozen pre-change implementations and registered parity regressions were written
for session snapshots/energy/thermal/storage/refusals, supply trajectories,
complete equilibrium iteration/link histories and board/route move refusals.
They have NOT run. No build, CI, executable tests, static_checks.py or profiling.
Source member/definite-assignment/whitespace scans are not compilation evidence.
The required 10,000 useful net production lines for this delivery are not met;
the full 100-bottleneck task remains incomplete. No runtime speedup claimed.

## Previous checkpoint

## 2026-12-06 — diagnostic indexing, clearance grids and scene allocations

Queue now 45/100 source-touched, 55 pending, zero measured acceptances. New
IDs 037/039/042/053/056/060/086/088. AddDcSupply display-key seeding and
SupplyLabel helper extraction support refresh only, not separate counted work.

Clearance caches full immutable cable spatial grids. Cached use replays the
original logical grid-cell charge, preserving ComparisonCount and INCOMPLETE
cutoffs, ordering and witnesses. Incomplete grids are never cached. Extra retained
grid storage is bounded by session work budget; this is a CPU/retention tradeoff,
not a claim of lower total memory. Conduction history is bucketed by iteration
once, preserving per-iteration input/accumulation order and all audits. Scratch
is cleared between iterations. Map extrema indexes thermal observations per
scenario/owner while preserving duplicate samples, metric/owner order and ties.
Eager indexing may change malformed-input exception precedence; no broad exact
error-order claim, only intended accepted-output parity and continued refusal.

WPF: aperture bevels avoid per-hole corner arrays; split-rail materials and
legend Typeface are reused within rebuilds. Supply display text equality skips
redundant drawing/material rebuild, with keys seeded for new model instances.
Contact ring uses 33 fixed angle samples including the original nonzero-sine
closing endpoint. Geometry/winding/picking/placement intended unchanged.

Tests written/registered NOT run: frozen original clearance/conduction/extrema
oracles versus optimized paths including budget cutoffs, reordered history,
missing/duplicate identities, ties and undefined response ratios; App bevel/ring
geometry parity and unchanged-screen material identity. Test copies are not
production growth credit. Syntax/member/definite-assignment/whitespace checks
only; no compilation, CI, executable tests, static_checks.py or profiling.
>=10000 useful net production lines per continuation remains unmet; full task
incomplete; no measured speedup or GUI frame-rate acceptance claimed.

## 2026-12-06 — repeated thermal trials and exact-matrix LU reuse

Queue now 37/100 source-touched, 63 pending; zero measured acceptances. Six
additional IDs: 012, 014, 018, 023, 036, 045. IDs 011/022 further integrated but
not double-counted. MixedThermalElectricalPlan prepares topology once per local
derivative/evolution run; temperature-specific models and all bias solves,
validity/vcrit/nonnegative-power checks remain. Invalid topology may be rejected
earlier than an invalid temperature, so no universal exception-order claim.
ThermalPulseEvolution reuses private scratch with accepted/trial buffer swaps;
initial FinalHeatBalances is computed once. ElectrothermalDcAnalysis reuses
first-match primitive positions in every candidate/Jacobian/backtracking trial.

AcRepeatedRightHandSides owns coefficient snapshots and factors. Bitwise exact
matches (including signed zero) can reuse LU with a new RHS. Changes refactor;
failed singular changes do not replace accepted factors. Integrated into both
port experiments, Johnson/cross-Johnson transfers and per-frequency diffusion
transfers. Johnson injection list scratch is local, not stored on reusable plan.
No lowered work budget, approximation, skipped measurement validation or global
cache. Existing residual policies preserved, not upgraded by assertion.
Charge AC indexes bias readbacks and reuses its conduction element template.
Biased AC diode terminal checks use existing CircuitGraph.Net dictionary.

Unexecuted registered regressions: original thermal evaluator vs prepared
perturbations; complete original-vs-scratch trajectories for aligned/non-grid
pulses; repeated RHS exact cold-solve parity, independent snapshots, changed
coefficients/signed zero and failed replacement. Frozen legacy implementations
are test-only oracles, not production additions or line-count padding credit.
Only syntax/member/definite-assignment/whitespace source checks performed; no
build, CI, executable tests, tools/static_checks.py or profiling. Owner's
>=10000 useful net production lines per continuation remains unmet; full task
remains incomplete. No measured speedup/memory/frame-rate acceptance claimed.

## 2026-12-06 — indexed AC assembly and prepared harmonic balance

Current queue: 31/100 source-touched, 69 pending, zero measured acceptances.
Five additional queue entries: 005, 010, 029, 035, 041. AC assembly indexes
source membership and first-reference branch rows; endpoint corners map owners
to every original primitive position. Operating-map snapshot uses diode owner
membership for specification validation. Harmonic sweeps reuse only fixed
local equilibrium data within a call; Validate constructs a fresh plan and still
recomputes/checks all retained responses.

Outside queue: SolveComplex now fills owned LU storage directly, removing the
intermediate (2n)^2-double real block matrix. Scalar/SIMD sign-copy preserves
signed zeros via sign-bit XOR; fallback and tails retained. No horizontal
reduction/pivot/physics tolerance change. Claimed allocation removal is from
source structure only, not measured peak memory or runtime improvement.

Regressions written/registered but NOT run: complete indexed assembly parity,
all 64 ordered six-owner analytic divider corners, signed-zero block matrix and
solve parity, repeated/reversed harmonic-plan reuse, snapshot spec refusals.
Member-model, definite-assignment, syntax parsing and whitespace are source
checks only. No build, CI, executable tests, static_checks.py or profiling.
Owner's >=10000 useful net production-code lines per continuation requirement
remains unmet by this batch; full work order remains incomplete.

Workspace metadata at turn start pointed to base 9f79e86 despite files matching
remote 40e802e. Fetched current branch, compared remote file hashes, restored
HEAD/index to fetched commit with mixed reset without overwriting working files;
status was clean before new changes. No branch switch or history rewrite push.

## 2026-12-06 — acquisition and repeated analysis allocation batch

Queue now 26/100 source-touched, 74 pending; zero measured performance
acceptances. Acquisition folds maximum timestep into existing validation,
preserves noise-before-bandwidth refusal order, uses binary window bounds and
portable SIMD subtraction with scalar fallback/tails. Heat-port reconstruction
preindexes validated unique drives without changing summation order. Diffusion
noise reuses a local transfer template and immutable injection elements across
frequencies, preserves last matching bias readback, and hoists frequency logs.
Scope sample regression cases are registered through BenchScopeInstrumentTests;
written only, NOT executed. Source member/definite-assignment and whitespace
checks only; no build, CI, executable tests, profiling or speedup claim.
This delivery does not satisfy the owner's 10000 useful net production-line
minimum; that requirement and the remaining full work order are outstanding.

## 2026-12-06 — Performance phase second source batch; NOT all 100 resolved

Owner asks to address all queued candidates. Work remains incomplete. Current
queue status is 23/100 methods source-touched (including six capacity-only changes),
77 pending; zero measured performance acceptances. Do not relabel source changes
as proven speedups or silently count shared primitive callers as separate fixes.

New changes: direct-route fast path avoids initializing the A* scratch grids;
search paths retain resets, obstacle flags, serial tie breaks and reservations.
Array.Fill replaces row/cost/parent fill loops. Thermal map/derivative evaluation
uses per-call owner indices in place of repeated nested scans; observable state
indices are computed once and inverse unit drives reuse/reset a vector. No global
mutable-circuit cache or reordered reduction. Dictionary overhead vs tiny circuits
is still a measurement question, not an asserted universal speedup.

Renderer: bounded trig caches for cylinders/spheres/profile rings, preserved angle
expressions, shared frozen box/shell topology, reserved mesh/list capacities;
material-only scope refresh skips unused mesh construction; per-call shared handle
material, hash-based handle removal, per-net pin index; reservation/capture share
one WPF-to-Core point conversion. Vertices, pick identities, winding, endpoint
semantics and clearance gates are not intentionally changed. No new SIMD is forced
onto object-heavy WPF methods; the previous LU Vector<double> kernels remain.

Written/registered but NOT run: external Windows mesh parity case under Circuit
Laboratory; router search/direct/search history-vs-reservations checks in smooth,
orthogonal and 45-degree modes; repeated thermal inverse column isolation. The
external case checks cached/uncached resolutions and exact analytic coordinates,
topology, frozen sharing. It is not a WPF frame-time or visual acceptance test.

Only source syntax/member/definite-assignment/whitespace scans run; no builds,
executable tests, CI, benchmark or profiler. Owner's 3076/0 evidence predates all
performance changes. The 77 remaining candidates, scalar/SIMD performance comparison,
GC/frame timing and functional regressions must remain explicitly open.
See performance/OPTIMIZATION_QUEUE_100.md for exact method status and boundaries.

## 2026-12-06 — Optimization phase started; 100 candidates, NOT 100 completed fixes

Owner reports 3076 passed / 0 failed for Circuit Laboratory (80/369 core cases;
289 core + 7 external skipped) after 8bc9e11. That confirms the supplied scoped
run only, not the master suite. Owner now requests 100 computational/rendering
bottlenecks optimized with CPU SIMD where appropriate; feature expansion remains
paused in favor of performance work. No agent build/test/profiling was authorized
or run, so do not call static candidates measured bottlenecks or claim a speedup.

Queue: performance/OPTIMIZATION_QUEUE_100.md contains 100 distinct loop-bearing
method locations, 50 Core and 50 rendering, with pending/implemented status. Static
loop counts guide navigation only; not a timing ranking. Export/report methods in
this initial broad queue also need measured frequency/cost before priority claims.

First source implementation batch edits two callers:
- DenseLu.Factor uses Vector<double> independent-column scaled row updates and
  pivot row swaps with hardware dispatch, scalar small-row/tail/non-SIMD fallback.
  No horizontal reduction reordering, explicit FMA, reciprocal approximation,
  pivot-policy or singularity-tolerance change. No per-row heap allocation.
- CreateTubePath caches bounded circular trig samples (3..128 radial resolutions)
  and reserves mesh positions/normals/index capacities. Same angle expression,
  parallel-transport rule, vertices/winding and frozen result. Unusual resolutions
  are not retained globally. This reduces CPU mesh construction work; GPU/frame
  rate improvement remains unmeasured.

Added DenseRowKernelTests inside existing DenseLuTests case, NOT executed: forced
scalar vs hardware-dispatched slice/tail/guard equivalence, swaps, and known-solution
wide LU with forced row exchanges and original-matrix residuals. Hardware fallback
means passing on a non-SIMD machine alone cannot establish accelerated coverage.
WPF mesh parity, allocations, warm-up/steady-state timing and owner CPU/ISA details
remain open. Only source syntax/member/definite-assignment/whitespace scans done.

The remaining 98 queued callers are NOT optimized by this batch. The request for
100 optimizations is unfinished; no completion or "maximum speed" claim is made.
Previous feature continuation's 10000-line acceptance was not met and is not
silently reset; this is the newly requested performance phase's first checkpoint.

## 2026-12-06 — Owner-reported self-test failures: targeted fixes only

Owner paused new feature work (including noise expansion) and supplied a scoped
Circuit Laboratory run: 3011 passed, 13 failed; 80/369 core cases ran, 289 core
and 7 external skipped. This is NOT a master-run result. No agent test/build/CI
was run to reproduce it; fixes below are source-inspected pending owner execution.

- Frozen physical DC fixture: solver-only seats lacked saved component placements.
  The project reader correctly refused inconsistent physical seating. The fixture
  now derives footprint-aligned placements from each saved seat/pin index/board
  pose and asserts full seat validation before serialization. Production document
  validation is unchanged. This addresses the load failure and consequent uncaught
  exception without dropping the save/reopen regression.
- DiodeChargeAcTests: VoltageSource was given its DC value in Primary, leaving
  Source null. Supply null Primary and explicit Source in the proper argument.
- Nine junction terminal-noise checks: finite-Rs scalar diode iteration at exactly
  zero terminal volts could return a tolerance-sized nonzero current. The local
  noise audit intentionally requires exactly zero junction bias for its equilibrium
  identity; it must not silently relabel near-equilibrium as exact. DiodeModel now
  uses the exact I(0)=0 identity and gj/(1+Rs*gj) tangent at that single point only.
  Nonzero voltages retain the safeguarded solve; carrier PSDs and audit tolerances
  are unchanged. Added explicit zero/nearby-nonzero regressions across Rs and n,
  and useful retained-bias diagnostics to the original terminal-noise assertion.
- Analytic thermal divider: self-heating is about 0.000625 K, smaller than the
  default 0.001 K perturbation. The ambient lower bound selects a first-order
  forward difference, whose finite-step error exceeded the analytic-derivative
  assertion. The analytic fixture now requests a 0.0001 K interior central step
  and asserts that scheme. Original numerical tolerances and production stencil
  policy are unchanged; assertion diagnostics now include scheme/step/derivatives.

Only changed-C# syntax parsing, member-model, definite-assignment and whitespace
source scans are recorded. No claim yet that the 13 failures pass, nor that the
previously interrupted charge/jumper cases have no additional failures farther on.
Previous 10000-line continuation remains incomplete; targeted error repair is the
current user-directed task, not another new-feature Continue delivery.

## 2026-12-06 — Still OPEN: schema-25 captured polylines and draft commands

The open continuation is still below 10000 useful net production lines; NOT an
accepted completed delivery and no reset of the owner's minimum.

Added explicit direct-polyline interpretation alongside unchanged legacy automatic/
rounded paths. Schema 25 saves the mode, migrates absent v24 mode to legacy, and
refuses unknown modes. Actual typed captured centerlines can be staged singly or
as a batch without a second lift/rounding pass, retaining all vertices up to the
258-total-vertex save limit; larger captures refuse rather than simplify. Frame
roundtrip differences are bounded/diagnosed at the existing source coordinate
comparison tolerance. Endpoint/board movement semantics remain local, not world-fixed.
Mode is retained through copies/history/transforms/metadata edits/drafts/renderer/
clearance exports. Indexed draft commands and a local/world vertex listing are wired
into WPF; they never bypass Prepare, current clearance or explicit Apply.

Added unexecuted schema/capture/command regressions and extended the physical DC
network test through freeze, save/reopen and model undo. Checked UI undo to unknown
automatic target remains deliberately refused. No numerical/runtime claim from
source scans. No build, executable tests, CI or tools/static_checks.py run.
See JUMPER_EDITING_IN_PROGRESS.md for current boundaries; older sections below are
historical and their no-direct-polyline statements are superseded, not hidden.

## 2026-12-06 — Further OPEN checkpoint: mandatory jumper clearance / atomic batches

Still an incomplete continuation, NOT an accepted >=10000-useful-net-production-line
package. Previous checkpoint and this change do not reset that requirement.

Typed JumperId now accompanies actual captured paths separately from authored
pin-to-pin identities. Added bounded body/self/peer and candidate-pair ledgers,
strict original exclusion, copied candidate snapshots, incomplete/budget/witness-cap
refusal and original/candidate CSV coordinates. WPF single Apply and history replay
now require current supplied-geometry clearance. Added atomic 1..64-jumper final-state
contact edits, batch draft files/preview/check/apply/history UI, and transactional
workspace replacement. No inferred conductor length or R/L updates.

Automatic DESTINATION paths still refuse, including undo targeting former automatic
geometry. Captured samples become editable anchors, NOT an exact frozen route.
Checks use conservative AABBs/polylines and disclosed terminal/local exclusions,
not physical certification. Exact frozen automatic representation, save/reopen and
solver-topology regressions, richer per-bend controls and Windows interaction review
remain open. Full original laboratory scope is not declared complete.

Two new regression groups registered but NOT executed. Only source syntax,
XAML XML/names/handler declarations, member model, definite assignment and whitespace
scans performed. No build, CI, executable tests or tools/static_checks.py.
See JUMPER_EDITING_IN_PROGRESS.md for details and boundaries.

## 2026-12-06 — OPEN continuation: saved jumper editing, not a 10000-line delivery

Current work is an INCOMPLETE checkpoint, below the owner's 10000 useful net
production-line minimum. Do NOT describe this as a completed Continue delivery or
silently lower/reset the floor. Contract remains unchanged. Continue this same
open package with substantive integration; no padding or generated-code credit.

Implemented Core jumper deep-value snapshots, workspace/board/expected-wire guarded
atomic edit + session history; bend transforms/rebase/retarget/reversal; strict
SI geometry drafts; shared authored presentation centerline/profile. WPF numeric
preview/apply/undo/redo/import/export; physical start/end hole picking; amber bend
handle dragging, release-to-draft only, cancellation and explicit electrical-change
acknowledgement. No body/peer clearance gate or physical certification is claimed.
Automatic-route preview remains explicitly hypothetical. No schema change.
See JUMPER_EDITING_IN_PROGRESS.md for exact implemented/open work and boundaries.

Also fixed a source-discovered prior charge-network defect: derived frequency
range started at forbidden zero. Lower bound now double.Epsilon, intersecting
conduction ranges; empty/non-range intersection refuses. Regression written NOT run.

JumperGeometryEditTests registered NOT run. Source syntax/member/assignment/XAML/
whitespace checks only; NO build/CI/executable tests/static_checks.py. Full original
scope, numerical execution and Windows/master review remain open.

## 2026-12-06 — owner raises future Continue delivery floor to 10000

Owner explicitly superseded the 2000-line minimum with at least 10000 useful net
production-code lines per future Continue delivery. Prior delivered packages do
not count toward this new per-delivery minimum. Review remaining original scope
first; deliver coherent integrated functionality, not arbitrary line expansion.
Tests/docs/comments/blanks/formatting/generated code/pure moves/repetitive padding
remain excluded; write appropriate tests separately. No reduced accuracy or scope.
No agent build/CI/executable tests/static_checks.py authorization was given.
This entry records a requirement update only, not a new implementation delivery.

## 2026-12-06 — junction charge two-channel white carrier / Johnson noise

Continue package: 2042 nonblank/noncomment new production lines in 15 files,
excluding shared integration/tests/docs. One accepted DC bias, expanded internal
Rs + gj||C, paired charge-enabled/memoryless independent-source transfers. Junction
2q(If+Ir) white n=1 shot + internal Rs Johnson at fixed diode T; physical resistor
and source-Rs Johnson at ambient. No tangent Johnson or duplicate internal Rs noise.
Explicit independent-carrier white validity ceiling/user basis, frozen thermal
policy, complete dense/source-retention budgets. No wideband calibration claim.

Two-output auto/cross/differential spectra with complex receivers, PSD/covariance
closure, fine/coarse linear-Hz quadrature, per-source/owner/kind attribution, public
selected-source traces, interpolated closing subbands, 10/50/90% variance frequency
quantiles, local zero-bias 4kT Re(Y) terminal audit. Shared worker/cancel/epoch/cache
invalidation, request load/save, full CSV and source-selectable actual-data WPF
viewer. Schema24 unchanged. Read JUNCTION_CHARGE_NOISE.md. No recovery/avalanche/
thermal fluctuations, deterministic noise excursion or calibrated receiver claim.

JunctionNoiseTests registered NOT run. Changed source syntax/member/assignment,
XAML XML/unique names/new handler declarations/invalidation and diff checks only.
NO build/CI/executable tests/static_checks.py. Owner 2806/0 evidence predates these
packages; full original scope/master/Windows review remain open.

## 2026-12-06 — explicit diode junction charge paired electrical AC

Continue package: 2003 nonblank/noncomment new production lines across 14 files,
excluding shared integration/tests/docs. Explicit Cj0/Vj/M/FC/TT/user voltage and
frequency validity. Fresh common DC bias; exact separate internal Rs + gj||C;
conduction-only paired response. Analytic Q/C with h/h2 derivative audit; n=1 for
TT>0, refuses vcrit continuation. Original MNA/current/complex-power closure,
separate peak/charge-window/conduction-window flags; no clipping or accuracy proof.

Strict request/import/export, same shared worker/cancel/epoch/invalidation model,
actual-data sampled WPF plot, full CSV and sampled band/local-frequency diagnostics,
constitutive curve/replay API, fixed-bias analytic local Y sensitivities. No charge
transient/recovery/avalanche/noise/thermal dynamics or manufacturer calibration.
Schema24 unchanged. Read DIODE_JUNCTION_CHARGE_AC.md for grammar and limitations.

DiodeChargeAcTests registered NOT run. Source syntax/member/assignment/XAML/diff
checks only; NO build/CI/executable tests/static_checks.py. Owner prior 2806/0 run
predates this package. Full original scope/master/Windows review remains open.

## 2026-12-06 — harmonic thermal susceptibility / quasi-static electrical readback

Continue package: 2004 useful nonblank/noncomment new production lines across
15 files, excluding shared integration/tests/docs. Small external heat phasors
solve (K+jwC)deltaT=heat using accepted common thermal local Jacobian and explicit
C/G/surface derivatives. Fresh common DC h/h2 observable derivatives give measured
voltage and owner V/I/P modulation. All unscaled unit-column/actual-drive and
node/global complex heat balances checked. Fixed sinks no state/storage; retain
sink heat. Default computed Gershgorin decay required, explicit formal policy
available without attracting-periodic-state claim. Bounds/peak-budget flags never
clipped. NOT full electrical/thermal AC: electrical dynamics remain quasi-static.

Unit thermal/electrical heat ports, floor-segmented phase/unwrap/secant delay,
computed condition/static/inertial/reciprocity diagnostics, exact linear phase
reconstruction, actual-data WPF phase plot, complete CSV/derivative/equilibrium
history. Shared worker/cancel/epoch/export, strict request and load/save; pending
request edits invalidate. Open viewers historical snapshots, schema24 unchanged.
Read THERMAL_HARMONIC_MODULATION.md. No heater DC offset silently added, no thermal
fluctuation noise/calibration/global nonlinear stability or interval guarantee.

ThermalModulationTests registered NOT run. Changed C# syntax/member/assignment,
XAML XML/unique names/new fields/handlers/invalidation and diff checks only. No
agent build/CI/executable tests/static_checks.py. Owner 2806/0 section checkpoint
does not cover recent packages; full original scope/master/Windows review open.

## 2026-12-06 — mixed thermal/noise maps and factorial source/transfer accounting

Continue package: 2028 useful nonblank/noncomment new production lines across
14 files, excluding shared integration, tests and docs. MixedNoiseMap reuses
complete accepted thermal/AC operating map then builds fresh cold/hot common bias,
owner-temperature Johnson emitters + n=1 bidirectional diode diffusion/internal Rs.
No derivative-resistor Johnson double count; unbound physical/source resistances
remain at scenario ambient. Four source-law/transfer spectra, per-source/frequency/
band signed symmetric allocations with closure, clipped RMS-band limits, emitter/
carrier readbacks, receiver weighting, grid-shape diagnostics, sine/finite-band
noise ratio, mechanism groups, sampled dominance changes and neighbor secants.
Counterfactual accounting is NOT causal or temperature-only physics. No dynamic
thermal fluctuations/flicker/excess/avalanche/quantum/correlated noise/calibration.

Shared worker snapshot/busy/cancel/epoch/export, strict settings/load/save and
read-only per-scenario/source WPF viewer. Settings edits invalidate pending/current
maps. Open windows are historical snapshots. Whole-map thermal/AC/noise dense
schedule and retained four-source grids bounded; all-or-nothing, schema24 unchanged.
Read MIXED_THERMAL_NOISE_MAP.md for models, grammar and restrictions.

MixedNoiseMapTests registered NOT executed. Changed C# syntax/member/assignment,
XAML XML/unique names/new fields/handlers/invalidation, diff checks only. No agent
build/CI/executable tests/tools/static_checks.py. Owner prior 2806/0 does NOT cover
this or preceding operating-map package. Full original scope and master suite open.

## 2026-12-06 — mixed electrothermal operating map / frozen-temperature AC

Coherent >2000 useful-line Continue package: 2033 nonblank/noncomment new
production lines across 11 files, excluding shared integration, tests and docs.
Connects independently accepted mixed resistor/diode equilibrium (with G/surface)
to fresh common bias and frozen-temperature AC, paired against scenario-ambient
clamped reference. Explicit source bias axis and independent peak complex drive;
other AC sources zero. Power/terminal reproduction required before AC. Cartesian
ambient/bias grid, user-attributed limits, floor-qualified ratios/phase/dB, sampled
extrema and adjacent margin secants/sign-transition LINEAR estimates. No interval
certification, warm-start branch search, calibrated accuracy or dynamic thermal AC.

Shared thermal UI worker/busy/cancel/epoch/export; strict request/load/save; request
edits invalidate pending/current map. Read-only sampled-cell WPF viewer with owner/
frequency selection and full thermal/response/limit/adjacency tabs. Viewer is a
historical result snapshot, not live scene. Existing analyses unchanged. Schema24.
Full report validates retained observations and attribution before export; bounded
whole-map dense schedule/retained histories, all-or-nothing on failure/cancellation.

Read ELECTROTHERMAL_OPERATING_MAP.md for grammar, physical restrictions and full
verification boundary. ElectrothermalMapTests registered NOT run. Changed source
syntax/member/assignment, XAML XML/unique names/new handlers and diff checks only.
No agent build/CI/executable tests/static_checks.py. Owner previous 2806/0 section
pass does NOT cover this package; original complete scope and master suite open.

## 2026-12-06 — owner green section and new Continue minimum

Owner rerun: 2806 passed / 0 failed in Circuit Laboratory section; 71/360 core
cases ran, 289 core +7 external skipped. Do not report a full master-run pass.
Owner raised future Continue packages to >=2000 useful production-code lines,
superseding 500. Tests/docs/comments/blanks/generated/padding/moves excluded;
original scope/accuracy/integration unchanged. Contract updated. This checkpoint
records requirements and evidence only, not a completed 2000-line feature package.

## 2026-12-06 — owner section self-test: 2794 passed / 3 failures

Owner ran Circuit Laboratory section: 71/360 core cases ran, 289 core +7 external
skipped; assertion summary 2794 passed, 3 failed. Not a master-run pass. Three
source-level fixture corrections, no production solver change or relaxed tolerance:

- NoiseBandAuditTests illegally constructed ComponentInstanceId("=source"). Valid
  source identity now used; hostile formula prefix moved to unrestricted mechanism
  text (=test), preserving CSV formula-escaping coverage instead of dropping it.
- NonlinearStorageCompanionTests expected AC amplitude sourceVolts (2 V for C),
  but omitted excitation map, invoking documented legacy 1 V AC drive independent
  of DC bias. Explicit sourceVolts AC phasor now matches unchanged analytic oracle;
  failure detail prints expected/observed magnitude. DC bias remains unchanged.
- PassiveEffectAnalysisTests changed DC source to zero but retained legacy unit AC
  drive. Explicit empty AC map now creates the intended unexcited baseline; also
  asserts baseline magnitude exactly zero before checking undefined phase/relative
  metrics. Production AC drive semantics unchanged.

Changed C# syntax, member/definite-assignment and diff checks only. Agent did NOT
build, run tests/CI or static_checks.py. Corrected cases remain unverified at runtime;
the uncaught noise fixture previously prevented subsequent checks in that case.

## 2026-12-06 — owner build checkpoint and targeted App fixes

Owner supplied a Windows Release build log: Core, Core.Tests, Licensing, Transport,
Charting and Charting.Native compiled; App WPF temporary project failed with ten
CS0103 errors and two CS0108 warnings. This establishes compilation only for the
listed projects in that owner run, NOT test execution or runtime/visual/numerical
acceptance. Exact owner build revision was not included in the pasted log.

Source fixes: Scope partial now imports System.Globalization; fixture resets cable
mode to SmoothCurve instead of referencing nonexistent project; AdoptProject now
restores saved AutomaticCableMode. Shared RestoreAutomaticCableMode suppresses
selection-change routing rebuilds during state assignment. AcBandPlotWindow plot
padding constants renamed to avoid Window.Left/Top hiding. Source/member/assignment
checks only, no agent build/CI/tests. Subsequent Windows App build remains unverified.
Owner asked to pause expansion and assess work so far; keep original delivery
scope open, distinguish source implementation from accepted functionality, and do
not claim Core.Tests project compilation means tests ran. No 500-line requirement
applies to this targeted build-error/review request (not a Continue package).

## 2026-12-06 — explicit surface radiation / convection

Owner-bound attributed area/emissivity/constant h add parallel surface heat paths
in mixed equilibrium, analytic local cooling derivative and thermal pulse BE.
Factored fourth-power difference, signed passive heat/entropy, strict request
parser/load/save, complete per-solve surface audits and actual trajectory surface
energy partition. Effective theta double-counting explicitly warned; no inferred
geometry or calibrated coefficients. Empty list preserves previous behavior;
separate diode-only modes unchanged. 500 useful new production lines excluding
integration/tests/docs. Read EXPLICIT_SURFACE_HEAT_LOSSES.md. Tests registered
NOT executed; source checks only, no build/CI/runtime/Windows acceptance. Schema24.
No mutual radiosity/CFD/temperature-dependent emissivity or physical stability
claim. Full original scope remains open.

## 2026-12-06 — quasi-static electrical / thermal pulse trajectory

ThermalPulseEvolution adds implicit thermal BE with repeated common electrical DC
at every nonlinear iterate, explicit heat pulse/owner/basis, capacities and G links.
Fresh accepted mixed equilibrium initial state, exact pulse edge time boundaries,
true BE residual acceptance, uncommitted retry/halving, bounded solve/step/work.
Full temperatures/powers/stored energy and cumulative heat; validated analytic
pulse and node/global energy residual ledgers. Shared thermal UI worker/snapshots/
policies/export reused. 504 useful new production lines excluding integration/
tests/docs. Read THERMAL_PULSE_EVOLUTION.md. Electrical modes remain quasi-static,
NOT full coupled electrical transient or truncation-error control. Tests registered
NOT executed; source checks only, no build/CI/runtime/Windows acceptance. Schema24,
no project mutation or automatic feedback. Full original scope remains open.

## 2026-12-06 — local thermal feedback / dynamic matrix

Optional fresh accepted mixed equilibrium -> baseline reproduction -> actual
h/h2 common-bias temperature perturbations. Explicit per-diode C/basis (no physical
default), configured resistor C/provenance, zero-theta fixed sinks excluded as
states. dP/dT, row-capacity-scaled dynamic matrix, Gershgorin sufficient decay or
positive-trace computed-matrix test; disagreement/failure otherwise INCONCLUSIVE.
Residual-checked static heat-stiffness inverse with unavailable qualification.
Full trial/matrix/capacity CSV and qualified report; same UI worker/epoch/busy/
cancel/snapshots/export. 549 useful new production lines excluding integration/
tests/docs. See LOCAL_THERMAL_LINEARIZATION.md. Tests registered NOT executed;
source checks only, no build/CI/runtime/Windows acceptance. Quasi-static electrical
approximation, NOT physical/global stability proof or calibrated model. Schema24.
Full original scope remains open.

## 2026-12-06 — explicit inter-part thermal conduction

Mixed thermal solver now accepts explicit owner-bound attributed constant-G links,
no geometric inference. Signed pairwise heat enters actual node residual, diagonal
numerical scaling before relaxation; unchanged true residual acceptance. Zero-theta
sink removes received heat too. Full per-iteration link history, energy/entropy/
node aggregation audit, conduction Laplacian, connected groups and CSV. Strict
bounded link request parser + load/save UI integrated in shared mixed worker.
Empty links preserve prior independent sinks. 517 useful new production lines
excluding integration/tests/docs. See EXPLICIT_THERMAL_CONDUCTION.md. Registered
tests NOT executed; source checks only, no build/CI/runtime/Windows acceptance.
No transient/certified thermal G/dynamic stability/automatic noise feedback claim.
Schema24 unchanged. Full original scope remains open.

## 2026-12-06 — common resistor/diode thermal equilibrium

MixedElectrothermalDc now updates all configured resistor TCR/temperature states
and explicit diode temperatures before one shared DC bias each iteration. All-node
actual residual acceptance, bounded steps/validity/work, diagnostic-only exhaustion.
Independent thermal sinks; electrical coupling, NOT direct thermal conduction.
Full model/nominal/TCR/capacity/basis ledger, history, validated iteration summaries
and derived heat-flow balance. Shared existing thermal UI worker/lifecycle/export
reused, no duplicated snapshot machinery or project/schema24 changes. 525 useful
new production lines excluding integration/tests/docs. Read
MIXED_RESISTOR_DIODE_THERMAL_DC.md. Tests registered NOT executed; source checks
only, no build/CI/runtime/Windows acceptance. No automatic AC/noise feedback or
stability/calibration/physical runaway claim. Full original scope remains open.

## 2026-12-06 — accepted thermal bias / paired frozen noise

Explicit combined pipeline solves diode thermal equilibrium, refuses nonaccepted
residuals, clones ambient and actual accepted-temperature diode sets and solves
both full restricted diffusion/Johnson spectra. Frozen hot V/I/g must reproduce
thermal bias. Whole-schedule budgets; stable signed source/frequency/band changes,
source-change and signed-spectrum integral closure; full dual spectra, thermal
ledger and band attribution CSV. UI requires BOTH acknowledgements, existing
thermal/noise fields and equipment/probe/busy/epoch/cancel policies. No automatic
project mutation or dynamic electrothermal fluctuation noise. 500 useful new
production lines excluding tests/docs/integration. Read
DIODE_THERMAL_NOISE_COMPARISON.md. Tests registered NOT executed; source checks
only, no build/CI/runtime/Windows acceptance. Full original scope remains open.

## 2026-12-06 — diode-only lumped electrothermal DC

Added owner-bound explicit theta/temperature range/basis, common electrical rebias
at iterated diode temperatures, true unrelaxed thermal residual acceptance, bounded
relaxation/steps and diagnostic-only iteration exhaustion. Generic XTI3/Eg1.11eV
acknowledged, not manufacturer calibrated. Independent lumps, terminal VI includes
internal Rs; configured resistor thermal bindings refuse, no silent coupled model.
History/path diagnostics, qualified text/CSV, opt-in UI with physical fields empty,
shared epoch/busy/cancel/probe/equipment policies and export clearing. No mutation
or automatic feedback into other analyses. 529 new useful production lines,
excluding integration/tests/docs. See DIODE_ELECTROTHERMAL_DC.md. Tests registered
NOT executed; source checks only, no build/CI/runtime/Windows acceptance. Schema24.
Full original scope remains open; no physical runaway/stability/accuracy claim.

## 2026-12-06 — terminated circuit with recomputed bias

Separate RebiasedTermination path stamps analysis-only explicit source/load RLC
branches before passive expansion and common diode/material DC solve; then four
AC readouts per frequency use that SAME bias. Existing independent source DC
retained, all except added source AC zero. Actual DC currents/voltages and diode
tangents, power/gain and closure reports/CSV. Private name/row guards, whole-band
work cap, cancellation/epoch/busy, generator/PSU/probe policies and export clearing.
BiasedAcCircuit optional required DC preserves old default no-DC linear workflow.
539 useful new production lines excluding tests/docs/integration. Read
RECOMPUTED_TERMINATED_BIAS.md. Tests registered NOT executed; source checks only,
no build/CI/runtime/Windows acceptance. Schema24. Full original scope remains open.

## 2026-12-06 — loaded two-port source/load power

Added explicit series RLC source/load to existing small-signal Z sweep: normalized
2x2 solve, RMS currents/voltages, available source/load/network power, transducer
and operating gain, loaded Zin/reflections, condition estimate and real/reactive
closure checks. Original per-frequency refusals retained. UI fixed-bias and
infinitesimal acknowledgement required; no rebias or actual scene terminations.
Current-sweep identity/epoch/cancellation/busy and export invalidation integrated.
CSV includes original model diagnostics. 502 new useful production lines excluding
integration/tests/docs. See LOADED_TWO_PORT.md. Registered tests NOT executed;
source-only checks, no build/CI/runtime/Windows acceptance. Schema24 unchanged.
Full original scope remains open; do not substitute numerical consistency for
physical calibration or ask owner for intermediate tests.

## 2026-12-06 — actual nested noise-grid solves

NoiseGridRefinement now solves bounded 2N-1 logarithmic grids and checks total,
source, band and band/source variance changes. Two successive passing pairs are
required; max-level exhaustion is NOT met, never silently called convergence.
Checks shared node/source reproducibility and unchanged diode bias. Whole-schedule
work/spectral/band budgets, cancellable atomic UI publication, full comparison
CSV plus finest spectrum/bands. See NOISE_GRID_REFINEMENT.md. Registered tests
NOT executed; no build/CI/runtime/Windows acceptance. Source-only checks. Schema24.
This is numerical sampled-grid stability, not physical calibration or guaranteed
quadrature accuracy. Full original scope is still open; keep substantial useful
production packages and do not ask owner for intermediate tests.

## 2026-12-06 — sampled noise bands and power quantiles

Added NoiseBandAudit snapshot/closure validation, exact piecewise-linear-Hz clipped
band integrals, attributed source partitions, power quantiles, exact first moment,
observed-peak equivalent width, equal-log/equal-power helpers and interval review
heuristics. Diffusion UI computes configurable log bands in the same worker and
publishes/exports with the original qualified report. No new frequency solves;
review flags are NOT convergence evidence. See NOISE_BAND_AUDIT.md. Registered
tests NOT executed; source-only checks, no build/CI/runtime acceptance. Full
original scope remains open. Continue substantial useful production packages and
do not ask owner for intermediate builds/tests.

# Circuit Laboratory — Registration & Handoff

Latest continuation: explicitly acknowledged restricted n=1 diode diffusion shot
noise with internal-Rs thermal/attenuation, shared biased transfer and physical
resistor Johnson noise; complete per-source spectra/attribution ledger, report/CSV
and UI invalidation integrated. Read `DIODE_DIFFUSION_NOISE.md`. 501 new production
C# nonblank/noncomment lines excluding tests/docs/integration; tests registered,
NOT executed. Non-unity ideality and vcrit continuation refuse. No total-noise claim.
Schema 24; source checks only, no build/CI/runtime/visual/performance proof. Full
original delivery remains open. Every future Continue uses >=500 useful production
code lines excluding docs/comments/blanks/tests, not an overall completion percent.

> **Latest workbench continuation:** read `WORKBENCH_DELIVERY_CONTRACT.md` and
> `WORKBENCH_REFERENCE_REVIEW.md` before the older phase table below. Schema is
> now v10 (boards, jumpers, mechanical parents, PSU and generator settings/tips).
> PSU feedback fixes + Task5 implementation are present: read `SIGNAL_GENERATOR_MODEL.md`.
> Direct instrument editor, visible SET/LIM, larger tip picking, click/drag connection
> and target feedback are added. Generator waveform drives use the existing transient
> solver; RF and mixed PSU transient limits are explicit. Task6 scope is next.
> The user compiles; do not execute CI or `tools/static_checks.py`. New tests are
> registered, NOT executed. WPF/Windows visual/input acceptance is pending; the
> requested 100-example research is still incomplete.


**Name:** rail label **"Circuit Lab"**, id **`circuit-lab`**. Deliberately not
"Analog Lab" — the scope is circuits, analog **and** digital. Owner's call, 2026-12-06.

**For the agent that picks this up next.** Read this file first, then
`docs/lab/LAB_ARCHITECTURE.md`, then run the checks. Everything here is a decision
already made; do not re-litigate it without new evidence.

---

## 0. Current position

| Item | Value |
|---|---|
| Branch | `arena/53376ff1-projech-ocsfft` |
| Phase 0 | **complete** — see `docs/lab/PHASE0_AUDIT_2026-12-06.md` |
| Architecture | **frozen** — see `docs/lab/LAB_ARCHITECTURE.md` |
| Phase 1 steps | **1–10 complete** (see §3) |
| Self-test baseline | 9956 / 0 before the lab; the lab adds its own section |
| Static checks | 383 checks, 28 known failures — **do not run them; he tests** |

**The laboratory exists and runs.** `Core/Lab/` holds the domain, the solver and
the analysis; `App/Lab/` and `App/Views/CircuitLabWindow.*` hold the scene and the
window; the instrument is registered as `circuit-lab` and launches from the rail.
Anything below that says "none yet" was written before the code and is wrong now.

The thirteen solver-shaped fragments under `Core/Signals/` are still NOT the
laboratory and are still out of scope. Do not extend them; the lab bypasses them.

---

## 1. Read these before writing a line

1. `docs/lab/PHASE0_AUDIT_2026-12-06.md` — what exists and why it is not enough.
2. `docs/lab/LAB_ARCHITECTURE.md` — the contract. Laws 1–3 are not negotiable.
3. `docs/lab/RENDERING_DECISION.md` — true 3D, `Viewport3D`, no dependencies.
4. `docs/lab/PHYSICS_COMPLETENESS.md` — the 99.99 % doctrine, the completeness register
   and the gap ledger. **This is the file that decides what "done" means.**
5. The handbook, `OcsFFT_Analog_Digital_Laboratory_Physics_Memory_Modeling_Handbook_v3.md`.
   §28 (red lines) and §22 (test levels) matter more than the phase lists.
6. `docs/PERSIAN_WRITING_RULES.md` — mandatory for any Persian doc or message.

---

## 2. The traps in this repository

Every one of these has already cost a round. They are recorded so they cost no more.

**T1 — A file name is not a capability.** `DspPhaseAH1ZeroGapEngine.cs` really is an
N×N MNA. `DspPhaseT2StandardEngine.cs` is named "Free-Form MNA" and its transient is a
single RC closed form (line 148). Before trusting any engine, open it and read the
stamp loop. A class named after a physics phenomenon may compute `tanh(H + cos θ)`.

**T2 — There is no compiler in the sandbox.** Verify with
`tools/static_checks.py` and hand arithmetic. A dead local assigned once is CS0219 and
nothing in the static battery catches it — only the build does. So *remove* variables
you do not use rather than leaving them for the compiler to mention.

**T3 — The self-test count is pinned in several places.** Adding an instrument breaks
`SelfTestCases.cs:8794` (`CheckEqual(29, …)`). Update it deliberately, with a comment
saying why the number changed.

**T4 — Comments are not code.** The audit found a comment that says
"Jiles-Atherton Core B-H Hysteresis Loop" above a `tanh`. A stale comment is how the
next agent fools himself. If the code changes, the comment changes in the same edit.

**T5 — `read_text()` in `tools/static_checks.py` returns `bytes`, not `str`.** Decode
it. Its `_strip_comments_strings()` returns a string and blank comments — use it,
because a mention of a variable in a comment is not a use of that variable.

**T5b — `cs_member_model.py` had a hole that hid a shipped defect, twice.**
His build found `LabProject.cs:350 CS1061 'StateVariableId' does not contain a
definition for 'Owner'` while the guard reported zero problems. Three separate
holes had to be closed, and each was verified by re-injecting the exact defect
and confirming the guard fires on the same line the compiler named:

1. `foreach (T x in ...)` variables were never registered as locals, because
   `LOCAL_DECL` expects `= ; , )` after the name and never `in`. So no member
   on any foreach variable in the whole solution was checked.
2. The loop-body scope search started after `in`, so a `)` belonging to the
   collection expression (`...Values.Keys)`) drove the paren depth to **-1**
   and the first `{` of the body was skipped. The "body" became the inner `if`
   block, and the statement just before it was missed. Depth is now clamped.
3. The body must be clipped to the enclosing block, or a nested loop's closing
   brace becomes the body and an unrelated statement 1 500 lines away is judged
   (that produced 4 false positives on `TestCases.cs`).

If you touch that scanner: the calibration is BOTH directions. Clean tree must
report 0; the injected `id.Owner` with `Owner` removed from `StateVariableId`
must report exactly 1, at `LabProject.cs:350`.

**T6 — Do not run two `static_checks.py` instances at once.** It takes ~23 minutes and
nested mirror subprocesses; parallel runs corrupt each other's output. Run it in the
background to a file and wait.

---

## 2b. T7 — nine existing copies of the linear solver clamp a singular matrix

`SolveLinearSystem` exists privately in at least nine places (RF, robotics ×3,
DSP ×3, health). Every one of them contains this line:

```csharp
double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
```

It converts a singular matrix into a finite, plausible, **wrong** answer — and a
singular matrix is not exotic: a floating node, a current source with no return
path, or two ideal sources in parallel all produce one. `DenseLu` throws
`SingularMatrixException` with the failing unknown and a physical cause to check.

Two further rules the lab solver follows, both learned the hard way in this round:

- **Never index the row scale through the pivot list.** `scale[i]` follows LU
  row `i`; applying the permutation to it *and* reading it via `_pivot` applies
  the swap twice. The first draft did exactly that.
- **The pivot threshold is RELATIVE to the row's own largest entry.** An
  absolute `1e-12` makes the same circuit "singular" in volts but fine in
  millivolts. Measured: over 3,000 deliberately badly-scaled systems, the
  smallest good scaled pivot was 6.8e-9, so the `1e-13` threshold has ~68,000×
  headroom and does not misfire.

And one on testing, which cost two false assertions in this round: an integral
system solved in binary has residual **exactly 0.0**, so a test written as
`bad > 100 × good` is `x > 0`, which is **false**. Compare against the floor,
not against a multiple of zero.

## 2c. T8 — the RC step passes even when the integrator is a lie

Three traps were found while building step 4. Each one produces a solver that
reports the right number for the wrong reason.

**1. Trapezoidal degenerates to backward Euler if the capacitor's current is not
tracked.** The capacitor has no branch row, so its current must be recovered from
its own companion equation `i = Geq·v − Ieq`. Miss that and `i(t)` in
`Ieq = Geq·v(t) + i(t)` is always zero, TR becomes BE, and **every accuracy test
still passes** — BE reaches 63.19 % too. The only test that catches it is one
that asserts BE and TR give *different* answers. At N = 1000 they differ by
1.4e-5 percentage points: tiny, reproducible, and sufficient.

**2. Do not measure the order of an integrator on a step.** At a step
discontinuity both methods are first order and differ by ~0.02 %, so "TR is
second order" is invisible there. Under a *ramp* input the orders separate
cleanly: BE error ratio 2.00 per doubling, TR 4.00. Measured, not recalled.

**3. The energy ledger must use each element's OWN voltage.** Using the
capacitor's voltage to compute the resistor's dissipation overstates it by 18x
and looks like a conservation failure when the solver is perfect. The resistor
sees `V − v`, not `v`.

And one positive result worth keeping: **trapezoidal closes the energy ledger at
machine precision** (|rel| ≤ 6e-14 across five different R/C/V combinations),
because TR is exactly energy-conserving for a linear circuit. Backward Euler's
relative imbalance halves per doubling with a ratio of **1.9091**, identical for
all five circuits — which is tight enough to assert in a band of ±0.06 and
strong enough that a sign error (ratio ≈ 1) fails.

Also settled: `LabElement` refuses a zero or negative R/C/L, a floating terminal,
and a parameter with no provenance. `QualityTier` has no setter — it is
`QualityTierRules.Of(parameters)`, so a model cannot claim a tier its weakest
parameter forbids, and a model with *no* attributed parameters throws rather than
defaulting to Verified.

## 2d. T9 — the diode's sign, and why "it converged" is not "it is right"

**The sign, which cost the whole round.** KCL sums the currents *leaving* a node.
A forward-biased diode carries current from anode to cathode, so it leaves the
anode and enters the cathode: **+I on the anode row, −I on the cathode row**.
Written the other way round, the junction looks like a current *source*, Newton
walks the node voltage away from the answer and it never converges. The symptom
is a solver that stalls at the **first** iteration with a slightly smaller
residual each time — which reads exactly like "needs more damping" and sends you
tuning the damper instead of fixing a minus sign.

**Two things that look like damping problems and are not:**

- *Backtracking a step that violates a linear constraint is hopeless.* With
  `v_vin` fixed at 5 V by a branch equation, a fractional step along the Newton
  direction leaves `v_vin = 5(1−t)`, whose residual is `5t/R > 0` however small
  `t` is. Halving can never help. The fix is to make the direction satisfy the
  linear rows, which it does by construction — the junction limit must be applied
  to the **junction component of the direction**, not by scaling the whole step.
- *The starting point should be the LINEAR operating point*, i.e. the same
  matrix solved with the diodes open. Every linear row is then exactly satisfied
  at the start and a fractional step preserves that. Measured: 6 iterations from
  the linear point versus 9 from a cold start.

**Measured, so the assertions can be tight** (fixture: 5 V → 1 kΩ → node → diode
with Is = 1e-14 A, n = 1, T = 300 K):

| start (node row) | iterations | residual monotone |
|---|---|---|
| linear point | 6 | yes |
| 0 V | 9 | yes |
| 0.7 V | 4 | yes |
| 100 V | 6 | yes |
| −10 V | 9 | yes |

Answer: **v = 0.6925436274935 V**, cross-checked against bisection on the same
equation, with the diode and resistor currents agreeing to 4.2e-13 A.

**And the trap that matters most:** a model with the *wrong* saturation current
converges beautifully. Is = 1e-14 → 0.6925 V, Is = 1e-13 → 0.6334 V,
Is = 1e-12 → 0.5742 V. All three report "Converged", all three pass a residual
test, and one of them is 17 % wrong. **Always assert the answer against an
independent computation, never only the convergence.**

## 2d-bis. T12 — an inductor at DC was stamped as an OPEN, and reported success

Found while writing the editor tests for R297 Phase 1. This is the **twelfth**
trap and the most dangerous kind: the code, the doc comment and the test all
disagreed with each other and only the doc comment was right.

`MnaAssembler.AssembleDc` says, in its own words:

> Capacitors are OPEN at DC, inductors are SHORTS

There was a `!transient` guard for the capacitor. There was **none for the
inductor**, so its branch row was stamped with

```
req = L / h      with h = 0.0      =>  req = +Infinity
```

`StampBranch` then writes `+Inf` on the diagonal and `−Inf` on the off-diagonal,
and the branch equation `vA − vB − req·i = 0` makes `i = vB/Inf = 0`. The
inductor behaves as an **open**.

Measured on 10 V → 100 Ω → node b → 1 mH → ground, which has a one-line hand
answer:

| | v(b) |
|---|---|
| correct (inductor = short) | **0 V** |
| what the code produced (inductor = open) | **10 V** |

The failing circuit reported `Ok = true` with a finite residual, because
elimination produces `Inf − Inf = NaN` and the convergence test is
`norm <= tolerance`, which is **false** for NaN, then `IsNaN` catches it on the
NEXT iteration — but by then the answer had been produced. The failure is silent
in the only sense that matters: nothing about the result says "this is wrong".

**The fix, and the second bug the fix exposed.** The short is stamped as a
conductance, using the same constant a zero-ohm resistor uses. That constant was
a bare `1e12` literal inside `ElementModel.Conductance`, so it is now
`IdealShort.Conductance`, declared once, with the reason recorded. Stamping the
guard exposed a second defect: `branches` was built with a condition that did
not match the stamping switch, so the inductor still got a **row** allocated
at DC while nothing stamped it — an all-zero row, which is singular for a reason
that has nothing to do with the circuit. The branch list now uses exactly the
stamp's condition:

```csharp
if (e.Kind == ElementKind.VoltageSource
    || (e.Kind == ElementKind.Inductor && transient))
    branches.Add(e);
```

**The rule to carry.** When a component has two models (dynamic and
operating-point), the *shape* of the matrix and the *stamping* of the entries
must be decided by the same predicate. Two predicates in two places drift, and
the symptom is a singular matrix or a plausible wrong answer, never a clear one.

**AC was checked and is correct**: it stamps `jωL` and divides by nothing.

## 2e. T10 — "the resonant peak matches Q" is three different claims

The audit's step-6 acceptance is *"series RLC resonant peak matches Q by hand"*.
That sentence conflates three quantities, and one of them is **false**. Measured
for R = 10 Ω, L = 1 mH, C = 1 µF (f0 = 5032.9212 Hz, Q = 3.16227766):

| claim | true? | measured |
|---|---|---|
| `|V_C(f0)| = Q` | **yes, exactly** | 3.162277660168380 vs Q 3.162277660168380, Δ = 4.4e-16 |
| "the PEAK of `|V_C|` is Q" | **no** | peak is 3.202563 at **4905.48 Hz**, 1.27 % above Q |
| "bandwidth is f0/Q" | yes, but for **`|V_R|`** | 1591.5494 for V_R; **not** for V_C |

The closed forms, both checked numerically to 1e-10:

```
f_peak = f0·√(1 − 1/(2Q²))          height = Q/√(1 − 1/(4Q²))
bandwidth = f0/Q   with  fl·fh = f0²  (exactly, for |V_R|)
```

**A test written as "the peak height equals Q" fails against a correct
implementation.** That is the failure mode to avoid here: it trains the next
agent to "fix" the code until a wrong assertion passes.

Other things pinned in this round:

- **AC reuses the same stamping as DC**, with jωC and jωL in place of the
  companion model. The complex system is solved by embedding it in a real system
  of twice the order, so a singular AC circuit fails through the *same*
  `DenseLu` and reports the same way. Checked against the analytic
  `(1/jωC)/(R + jωL + 1/jωC)` at six frequencies: max error 8.9e-16.
- **Phase is asserted, not just magnitude.** Reverse the capacitor and `|H|` is
  unchanged; only the phase moves. `−90.000000000°` at f0, `−0.1812°` at f0/100.
- **A DC sweep uses continuation** (each step starts from the previous answer)
  and a failed step is recorded with the source value that broke it, not
  silently dropped. Diode clipper: 0 V → 0, 1 V → 0.629146854, 2 V → 0.662312171,
  5 V → 0.692543627 (bisection at every point).

## 2f. T11 — a probe test on a 1 kΩ node measures nothing

Measured, 10 V source, divider measured at its midpoint, probe 10 MΩ ∥ 15 pF:

| divider | ideal | with probe | error |
|---|---|---|---|
| 1 kΩ / 1 kΩ | 5.000000000 | 4.999750012 | **−0.0050 %** |
| 100 kΩ / 100 kΩ | 5.000000000 | 4.975124378 | −0.4975 % |
| 1 MΩ / 1 MΩ | 5.000000000 | 4.761904762 | −4.7619 % |
| 4.7 MΩ / 4.7 MΩ | 5.000000000 | 4.048582996 | **−19.0283 %** |

A probe test on the 1 kΩ divider passes on an implementation where the probe's
load is entirely missing. **Choose the fixture so the effect being tested is
larger than the tolerance**, and keep the small-effect case as well — it is what
stops someone "fixing" the solver by making the probe load always-on.

The 15 pF is a second, independent trap. On that same 4.7 MΩ divider its effect
is 19.03 % at DC-equivalent, then **21.55 % at 1 kHz, 80.80 % at 10 kHz,
99.75 % at 100 kHz**, because at 100 kHz 15 pF is 106 kΩ and the 10 MΩ has
become irrelevant. A DC-only probe test cannot see the capacitance at all.

Three modes, and the distinction that makes them real:

- `Ideal` and `RealisticButExcluded` must give the **identical stamped answer**
  (neither stamps a load) while their **reports differ**. If Excluded stamped the
  load it would be Realistic under another name. Both are asserted.
- `LoadElements(ground)` takes the ground net as an **argument**. The first draft
  had a field defaulting to `new NetId("gnd")`, which would attach a probe to a
  net the circuit may not contain.
- The adapter **refuses a sample-rate mismatch** instead of rescaling: the
  buffer's rate *is* the time axis, so accepting it would stretch the waveform
  silently. And a trace finer than the solver's own step is flagged
  `oversampled`, because above that the extra points are interpolation, not
  detail.

## 3. Phase 1 execution order

Follow the order; each step has an acceptance test in `PHASE0_AUDIT` §6.

1. ✅ `Core/Lab/Domain/CircuitGraph.cs` — nets own connectivity, nothing else does.
2. ✅ `Core/Lab/Domain/LabProject.cs` — versioned JSON + `Migrate_n_to_m` chain.
3. ✅ `Core/Lab/Solver/DenseLu.cs` — pivoted LU. Test: solve a 3×3 by hand and match
   (2, 3, −1; det −1), plus a zero-first-pivot system, a singular system that must
   throw, unit-scaling invariance, and a determinant whose sign flips on a row swap.
   See "T7" below for the defect this deliberately does not inherit.
4. ✅ `Core/Lab/Solver/MnaAssembler.cs` + `TransientSolver.cs` + `ElementModel.cs`
   + `Domain/Provenance.cs` — R/C/L companions, **branch-current voltage sources**,
   both integrators, validity ranges. Test: RC step at one tau = 63.21 % (see T8).
5. ✅ `Core/Lab/Solver/NewtonSolver.cs` + `DiodeModel.cs` — analytic Jacobian,
   `pnjlim` junction limiting, backtracking line search, Gmin stepping, source
   stepping. Test: the diode clipper converges from every start and the residual
   falls at every iteration (see T9).
6. ◐ `Core/Lab/Analysis/*` — ✅ DC op + DC sweep (`OperatingPoint.cs`),
   ✅ AC by complex MNA (`AcAnalysis.cs`), ✅ transient (`TransientSolver.cs`,
   step 4). ⬜ FFT view over a transient (deferred: the project already has a
   verified FftEngine, so this is a presentation adapter, not new maths).
7. ✅ `Core/Lab/Analysis/ProbeModel.cs` — the three loading modes from D4, all
   measured (see T11).
8. ✅ `Core/Lab/Analysis/MeasurementAdapter.cs` → the EXISTING `CaptureBuffer`.
   No second scope: the adapter produces `double[]` + `SourceParams` and the
   scope renders it as it renders hardware.
9. ✅ `App/Lab/LabScene3D.cs` + `App/Views/CircuitLabWindow.*` — breadboard +
   palette + one `Viewport3D`, one graph. **Named Circuit, never Analog**
   (his taxonomy rule; the earlier sketch in this file said `AnalogLab` and was
   wrong). Every object in the scene is pickable back to a `ComponentInstanceId`
   through the same mesh list that draws it, so "click the part" and "select the
   component" are the same operation rather than two lookups that can disagree.
   Chart views inside the window (Bode / transient traces) are **⬜ deferred**:
   the analyses run and print their numbers, but they are not yet drawn. That
   keeps this step honest — nothing is drawn from a source other than Core.
9d. ✅ **Values became part of the document** (schema v3), and the palette
    exists. This was the last silent substitution: `LabProject` stored
    components, nets and placements and **no values**, so every load fell back
    to numbers written into the window's source — 1 kΩ, 100 nF, 1 mH, 10 V. A
    board saved with a 4.7 kΩ resistor reopened, simulated, and gave a correct
    answer for a circuit the user had never built. Same shape as the missing
    layout, the missing probe load and the inductor-as-open: **right answer,
    wrong circuit**, and every number internally consistent.

    | new file | what it owns |
    |---|---|
    | `Domain/PartValues.cs` | `PartValue` (primary / source / series) + `ValueMap`, with `Audit` for unvalued parts and ghosts |
    | `Domain/PartLibrary.cs` | the placeable parts: pins, default value, provenance, element kind |
    | `Analysis/CircuitBuilder.cs` | graph + values → elements, and a `BuildReport` naming every fallback and every skip |

    `CircuitBuilder` **refuses** a part whose definition the library does not
    know. It used to be impossible to say so, and an unknown part would have
    become a resistor. Deciding a kind by prefix now returns `null` rather
    than `Resistor`.

    The palette is built from `PartLibrary` (not from XAML, where it would be a
    second copy of the part list that can drift from the solver's). Placing a
    part does all three things or none: component + pins into the graph, value
    into the map, placement onto the board. Two of three is how a part appears
    that cannot be solved, or solves but cannot be seen.

    The value editor fails closed: an unparseable or negative number leaves the
    old value and says why; a zero C or L is refused with the reason (it is an
    open circuit, and the solver would say "disconnect it" much later). A typed
    number is `UserSupplied` and can never be displayed as a datasheet figure.

    **The diode is deliberately absent from the palette**, with the reason in
    the file: the solver models it through `DiodeElement`, which the element
    list cannot carry, so offering it as a template would stamp its saturation
    current as a resistance — 1e-12 Ω, a short — and the answer would be
    plausible and wrong.

9c. ✅ The chart, and the net-naming bug it exposed. `NativeScopeChart` draws
    the Bode magnitude (log10(f) vs 20·log10|H|) and the transient (real
    seconds vs volts). **Writing it found a systematic bug:** the window had
    the fixture's net names — `"mid"`, `"vin"`, `"gnd"` — hardcoded in five
    places, and the component ids `"v1"`/`"c1"` in two more. Invisible while
    the window could only hold the built-in divider; wrong the moment a
    project can be opened, because the loaded circuit may contain none of
    those names and every analysis would refuse with a message about assembly
    that reads like a solver bug.
    The rule now: ground by FLAG, supply from the source's own net, measured
    net = the busiest remaining one. `LabMeasurementTargetTests` runs it on a
    circuit where ground is called `"0"` and nothing is called `"mid"`, and
    checks the answer appears on the chosen net (4.5 V for 9 V across 1k/1k).
    The wiring buttons became a combo filled from the graph, because three
    buttons with fixed captions is the same bug wearing a hat.

9b. ✅ `Core/Lab/Editing/LabEditor.cs` + `SelfTest/LabEditorTests.cs` — the
    editing layer, which is what §4 items 1-3 actually ask for. The editor
    owns wires and parts and NOT placements, and
    `ConnectivityFingerprint()` is the mechanism that makes "moving a part does
    not change the simulation" a test rather than a promise: the fingerprint is
    built from nets, pin memberships and element values, and a placement is not
    in it. The test asserts the fingerprint is **identical** after a move and
    **different** after a wire — one function, both directions, so neither a
    constant nor a random implementation can pass.
    While writing it, T12 (§2d-bis) was found and fixed.

10. ✅ Registered in `Workbench.cs` (`CircuitLab = "circuit-lab"`, label
    "Circuit Laboratory", tier `DevelopmentLab` — a laboratory, not a fake
    instrument), launched from `MainWindow.CreateInstrumentWindow`, and the two
    pinned counts moved: catalogue **29 → 30**, `DevelopmentLab` **3 → 4**. The
    tier law now NAMES `CircuitLab` instead of only pinning the set size, which
    is the fix the R286 comment asked for: a size pin breaks on every addition
    and reports the failure in a section that has nothing to do with the change.

**Do not** start at step 9. A window over a fake solver is exactly what this audit
found nine times over.

---

## 3b. Running ONLY the laboratory's tests

His order: keep the Circuit Lab in its own section so the whole 9,956-case suite
does not have to run every time.

**From the window:** open Self-test → the section combo → **"Circuit Laboratory"**
→ Run. The combo remembers the last section used this session, so it stays on the
lab after the first pick.

**From the command line** (no window needed):

```sh
dotnet run --project OcsFFT_Solution/tests/OcsFFT.Core.Tests -c Release -- --section "Circuit Laboratory"
```

The runner prints one line and exits on that section's own verdict:

```
Targeted section 'Circuit Laboratory' — Passed: 84   Failed: 0
```

**What the filter actually does,** taken from the host's own summary line in a
real run rather than guessed by parsing the file: the suite has **291 core case
blocks plus 7 external**, across 16 sections. With the `Circuit Laboratory`
filter, **2 run and 289 core + 7 external are skipped** — 84 assertions (44 in
the graph battery, 40 in the document battery), all pure arithmetic and
in-memory JSON, with no file, socket, thread or timer anywhere in the lab code.
That is why the section takes tens of milliseconds while the master suite takes
minutes. The in-host line reads:

```
Section 'Circuit Laboratory' — 2 of 291 core cases ran; skipped: 289 core + 7 external
```

(The `--section` CLI path prints a different, one-line form:
`Targeted section 'Circuit Laboratory' — Passed: 84   Failed: 0`.)

**Three properties that make the isolation trustworthy, each pinned:**

| Property | Why it matters | Pinned by |
|---|---|---|
| The section name is a constant, declared once | A typed-at-every-call-site name drifts | `check_r297_circuit_lab_section` |
| It is in the canonical `Sections` array | The combo cannot offer it otherwise, and the unknown-filter guard would refuse the run | same check |
| Every lab case is registered under `Area(CircuitLabSection)` | The failure is silent: the menu offers the section, the run executes zero lab cases and reports a pass | same check, control-verified |
| An unknown filter fails loudly with the valid menu | A filter that matches nothing must never look like a pass | host, `RunAll` |

Nothing else in the project needs to change when a lab case is added: put the
`RunCase` under the same `Area(CircuitLabSection)` line and it joins the section.

## 4. Definition of done for Phase 1

From handbook §25, made checkable:

- [x] A user can place R, C, L and a source on a breadboard, connect them, and see the
      node waveform in the **existing** OcsFFT scope.
      — placing, wiring and solving are done and tested (`LabEditorTests`);
      the drawing is the project's own `NativeScopeChart`, the same control the
      oscilloscope uses. It plots `run.Time` against `run.Voltage(part)` with
      `SetParametricData`, and the Bode plot feeds `log10(f)` so the chart's
      `LogDecade` ticks mean what they say. `LabChartDataTests` reproduces both
      conversions and asserts them against hand arithmetic (0.75 decades per
      step, 20·log10, −3.0103 dB at the 1591.549 Hz corner).
- [x] Moving a component on the board does not change the simulation.
      — `ConnectivityFingerprint` is identical after a move and different
      after a wire, asserted against the same function.
- [x] Adding a wire does change the simulation, and the netlist shows the new net.
- [x] The RC step test passes at 63.21 % ± 0.1 % and the energy balance to 1e-9.
- [x] Ideal and realistic probe differ by the predicted amount, and the run header
      says which was used.
- [x] A model with `Estimated` provenance cannot display a better tier.
      — `QualityTierRules.Of`, asserted in the step-4 case (MnaAssemblerTests).
- [x] Save → load → re-run reproduces the waveform bit-for-bit.
      — schema v2 now carries the **board**, not only the netlist. Save → load
      → save is byte-identical *with* placements, and the netlist is unchanged
      by the layout. A v1 document migrates with an EMPTY placement map: it
      never contained a layout, and inventing one would be a claim the file
      did not make.
- [x] Every part's value is in the document, saved and reloaded exactly, and
      a part with no saved value falls back **by name** rather than silently.
- [ ] Self-test count updated, and no new static-check failure.
      — he runs the checks; not measured in the sandbox.

---

## 5. What not to do

- Do not delete or rewrite anything under `Core/Signals/`. It is out of scope and it is
  load-bearing for existing labs. The audit documents it; the laboratory bypasses it.
- Do not add a 3D library, and do not use the CPU rasteriser for the workbench. The
  workbench is a true 3D WPF `Viewport3D` scene: `docs/lab/RENDERING_DECISION.md`.
- Do not omit a real phenomenon because it is expensive. Model it, pre-enable it, and
  report its dominance. `docs/lab/PHYSICS_COMPLETENESS.md`.
- Do not build a sparse solver, Gear integration or an ngspice adapter in Phase 1
  (handbook D2).
- Do not call a model "memory" unless it has a real state variable (Law 2).
- Do not let a human-typed label set a quality tier (Law 3).

## Task 6 — integrated bench scope (December 2026)

Implementation and registered source regressions: [BENCH_SCOPE_MODEL.md](BENCH_SCOPE_MODEL.md).
Schema11 stores scope settings/eight physical contacts, never stale captures. The
old decorative scope renderer is removed; the new physical LCD and in-workbench
NativeScopeChart show the same solver-derived frame. Four channels have common
returns (can short circuit nodes), explicit reference bonding, estimated passive
×1/×10 loading, real AC coupling, GND input switching, edge trigger, offline Hold/
Single, and sample-window measurements. Existing MeasurementAdapter now provides
a validated native-time window path; uniform CaptureBuffer resampling/export stays
with its existing ToTrace/AppendTo path, not a false uniform-time assertion. No new
solver or separate scope window. PSU transient restrictions remain explicit.

No build, C# regression execution, CI or Windows visual acceptance performed by
the agent. Targeted static checks are not semantic compilation. User must build
and run acceptance steps in the model document. The 100-example study is still
incomplete; do not report it as completed.

## Movable instrument correction and intelligent-phase readiness

Current project schema is **12**, adding presentation-only instrument layout.
Scope/generator/supply now start side by side and support body left-drag with
Esc rollback; connections remain fixed to board holes and cables redraw. The
decorative DMM and parts tray were removed, not promoted to working instruments.
See [INTELLIGENT_PHASE_HANDOFF.md](INTELLIGENT_PHASE_HANDOFF.md) for remaining
acceptance/research/model limits and the proposed inspect/explain/propose/confirm/
execute assistant architecture. The intelligent assistant itself is NOT yet built.

## Pre-stabilization routing/rotation/finish correction — schema13

The user asked to defer the new/intelligent architecture and first improve wires,
instrument rotation, overall graphics and high-zoom navigation. These corrections
are implemented in source; see [WORKBENCH_ROUTING_AND_FINISH.md](WORKBENCH_ROUTING_AND_FINISH.md).
That document supersedes earlier translation-only/no-rotation layout notes.
Shared deterministic bounded A* cable presentation now considers body envelopes,
congestion and prior cable heights; explicit manual bends remain authored state.
Space/Shift+Space rotate the selected instrument by quarter turns, with rotated
footprint guards and schema13 orientation persistence (schema12 rows still load).
WASD/arrows navigate the camera, Shift speeds up, Ctrl+arrows nudge parts.
Chamfered instrument shells, detail hardware, studio lighting, smooth transported
cable normals and board finish are updated without new electrical physics.

Source checks are not compile/runtime/visual validation. The agent did not build,
run C# tests, CI or tools/static_checks.py. Windows acceptance/performance profiling
remain with the user. No global routing optimum or continuous collision-free
mechanical guarantee is claimed; visible elevated fallback marks routing limits.
Do not start the new architecture until the user describes it after stabilization.

## Task1 revisited — Studio / environment refresh

User requested a professional refresh of the original Studio/desk/viewport before
new architecture. See [STUDIO_ENVIRONMENT.md](STUDIO_ENVIRONMENT.md) for changes,
accessibility/lifecycle rules, persistence and Windows acceptance. All existing
controls are preserved in one330px scroll column with a large right Viewport3D;
the toolbar wraps. Studio retains20 finishes/10 backdrops/custom HEX, adds four
light profiles, artistic exposure/accent, detailed textured surfaces and subtle
optional ambience. Motion never drives physics or acquisition and respects OS
animation preferences/window lifetime. Config keys are additive; LabProject is
still schema13. Registered source tests and targeted static checks are not a
Windows build/runtime/visual proof. The100-example study is still incomplete.
No intelligent/new architecture has started.

## Owner's packaged Circuit Laboratory self-test — reflection correction

Owner reported2199 passed/1 failed in the selected Circuit Laboratory section
(20 of309 core cases ran;289 core+7 external not selected). The failure was an
uncaught AmbiguousMatchException in LabRegistrationTests: name-only GetMethod
("Rebuild") became ambiguous after the scene acquired compatibility overloads.
Changed the reflection query to the exact public instance graph/placements
signature and added an assertion for the full five-argument workspace contract
(graph, placements, seats, boards, wire routes). Neither the production overloads
nor test registration were removed; missing contracts still assert failure.
Agent ran targeted source checks only, not a build/self-test. Corrected packaged
Windows self-test and master suite are pending; do not report them as passed.

## 2026-12-06 — persistent runtime / workspace architecture implementation

Owner confirmed the **older** package: Circuit Laboratory 2210 passed/0 failed
(selected 20/309 core cases, not master suite). This supersedes the pending note
above for that older package only.

New code: Core resumable TransientSession, shared batch/session integrator,
per-step quasi-static supply active sets, bounded history/cancellation; App top
transport/worker scheduling, shared generator/scope/transient actions, right
activity rail/on-demand dock with floating/expand/hide, material-only display
refreshes and cable-vs-socket editor hit separation. Registered new trajectory
regressions. Details and remaining full work order:
`docs/lab/PERSISTENT_RUNTIME_AND_DOCKING.md`.

Not built or runtime-tested. Targeted syntax/member/assignment/XAML/diff source
checks only. Full nonideal technology workflow, electrothermal/material memory,
wideband equipment/breadboard parasitics, passive seating/graphics and routing
redesign are **not completed**. Do not call the full user request finished. Next
work should implement evidence-backed passive domain profiles and validation,
not add decorative model settings or claim the existing quasi-static PSU is a
control-loop dynamics model. WPF/runtime/packaged test validation also pending.

## 2026-12-06 — continued passive model implementation, no owner test requested

Owner explicitly wants continuous implementation and one final consolidated test,
not a build/run after each change. Preserve that instruction.

Implemented `PassiveModel` attributed coefficients and `PassiveNetwork` derived
graph compilation; original graph never gains passive internals. R/C/L equivalents
now affect DC/AC/shared transients (ESR/ESL/DCR, shunt C/leakage/linear loss,
one RC dielectric absorption branch, linear ambient resistor TCR). Terminal voltage
retains original component ID via an exact 0 A branch; stored state belongs to
private primitives. Schema14 persists the bundle and preserves legacy ideal
circuits without inventing parasitics. Name-only passive family picker opens
configuration before placement with nonideal default, subtype/package outline,
editable supported coefficients and explicit ideal choice. Existing passive model
can be edited from selection inspector; nominal value editing retains its bundle.
New registered analytic/source regressions: PassiveNetworkTests.

These are **estimated linear equivalent models**, not fitted manufacturer curves.
Per-part thermal/aging, nonlinear dielectric charge/bias, magnetic saturation/core
loss/hysteresis, richer technology/package catalogue, new 3D seating/graphics and
routing redesign and equipment reactive/noise models are still unfinished.
See `PASSIVE_EQUIVALENT_MODELS.md` for exact topology/evidence boundary. No build,
CI or executable tests run; only targeted source checks. Do not ask owner to test
each increment, or claim old2210/0 validates this code.

## 2026-12-06 — continued resistor electrothermal feedback

Added Core ResistorThermalModel/Binding and integrated per-resistor temperature
state into accepted TransientSession steps. Solved primary-body V²/R heats one
thermal mass; next electrical step uses R(T). Exact constant-power exponential
thermal substep, first-order staggered coupling, step<=tau/20 and <=1% resistance
change guards. Cancellation/model-ceiling errors preserve previous electrical,
thermal, clock and supply state. Initial electrical DC at ambient, thermal starts
ambient. Pause/resume preserves thermal state; no wall-time heating. View only
shows snapshots (selected resistor and hottest). Optional thermal parameters in
passive configuration; new UI resistor default is explicitly estimated thermal
example. Schema15 persists settings; legacy files gain no invented thermal model.
Live trajectory/warm-restart persistence still not provided.

New registered ResistorThermalTests cover analytic rise/cooling, integration,
feedback, pause/chunks, cancellation, isolation, ceilings/step refusal and JSON.
No build/CI/executable tests run. Changed-file syntax/member/assignment and XAML
XML/names/handlers and diff checks passed. Do not ask owner for an intermediate
build/test. Details: RESISTOR_ELECTROTHERMAL_RUNTIME.md. This supersedes older
blanket "no resistor self-heating" statements, not the remaining limits on aging,
C/L thermal/nonlinear material models, equipment noise/reactance, graphics/seating
and routing. Primary resistor body only, not a multi-body board thermal model;
all default thermal coefficients are educational estimates, not datasheet fits.

## 2026-12-06 — owner expanded scope; routing, seating and graphics work

Owner: "ادامه، دامنه کار گسترش بده". Continued across geometry/routing/visual
tracks, not just incremental material parameters. Implemented visibility-first
straight automatic XY cables, exact expanded-box clipping and whole-path
shortening; validated obstacle snapshots and checked fillet segments. A* remains
for blocked routes and Z crossing ramps/manual paths remain. No PCB mode yet.

Core insertion now owns full free-placement search and shared rotated package
clearance. Removed view-owned search and fixed concrete BodyHeight-as-XY-width
bug and mixed frame overlap checks. New UI placements use complete two-contact
plans; failures roll back new component registration. Cannot claim these were
owner's exact two unidentified seating failures without final runtime evidence.

Procedural finish: shouldered resistor; actual-value/tolerance colour bands via
Core exact encoder (unsupported values unmarked); continuous wound inductor;
full-height LED dome/flange matching lead exits; rotated electrolytic stripe plus
top vent/bung; footprint lead diameters. No new measured package dimensions.
New registered WorkbenchGeometryRegressionTests plus router assertions. No build,
CI or executable tests run; targeted source checks only. Details and remaining
limits: GEOMETRY_ROUTING_EXPANSION.md. Preserve instruction: no intermediate
owner build/test requests, continue toward full acceptance.

## 2026-12-06 — scope expanded into equipment output loading/noise

GeneratorSettings now carries Cout, additive source noise RMS/knot-rate/uint seed.
GeneratorNetwork stamps actual terminal C even OFF. Stateless SimulationNoise is
indexed solely by physical t/seed: uniform knots with linear interpolation and
continuous-RMS normalization, not Gaussian/Johnson/strictly bandlimited noise.
Noise is before Rout/Cout so circuit load actually filters it. 50-ohm display
scaling does not double separately specified noise; waveform plus conservative
noise bound must fit source headroom. Sampling includes noise knot rate, and
batch/runtime preserve 100 kHz carrier/knot guard. DC remains explicit t0 snapshot;
existing connected-generator AC refusal is retained. UI exposes all new settings,
WithEnabled preserves them, schema16 persists, legacy defaults remain zero.

New registered GeneratorNonidealTests: time/seed reproducibility, statistical
source RMS/mean, actual RC settling and noise load attenuation, OFF capacitance,
settings/JSON and invalid parameters. No build/CI/executable tests run, targeted
source checks only. Details: GENERATOR_OUTPUT_NOISE.md. Full work order is still
unfinished; PSU/scope/breadboard dynamic/reactive/noise models and nonlinear
materials/aging/PCB routing remain. Do not ask owner for intermediate tests.

## 2026-12-06 — continued scope expansion: real input load and receiver chain

ScopeChannelSettings now persists configurable input-referred R/C plus receiver
noise RMS/knot-rate/uint seed and ADC bits/rails. Real R/C are stamped even when
trace hidden. Receiver noise -> clipping/quantization now occurs before trigger,
plot and statistics, indexed by absolute simulation t without waveform-array
mutation. It is receiver uncertainty, not noise injected back into the circuit.
V/div/position and Fit preserve physical/receiver settings through WithDisplay.
Noise sampling guarded in runtime and acquisition. Legacy DC snapshot converts at
t0 and stays honestly static. UI exposes fields; choosing probe factor resets
R/C defaults. Schema17 migration preserves legacy ideal receiver/noise0 behavior.

Added registered ScopeReceiverTests (analytic load/RC, ADC clipping/codes, trigger
ordering, persistence, display isolation and invalid params). No build/CI or
executable test run; changed-source parsing/member/assignment, XAML checks and
diff checks only. Full scope bandwidth/sample-clock/anti-alias/jitter/probe
compensation are not implemented. See SCOPE_RECEIVER_AND_LOADING.md. Preserve
owner instruction: continuous work, no intermediate owner build/test requests.

## 2026-12-06 — expanded PSU output reservoir, noise and live ALL OFF

Added optional supply Cout/noiseRMS/knot-rate/seed; schema18 preserves and migrates
legacy fields with zero Cout/noise. Cout stamped in ALL connected active states,
including OFF/tripped/reverse block. Accepted capacitor history and energy survive
protection re-solves. Active-set stamps/inequalities/OVP/readback consistently use
the physical step's noisy setpoint, with single-quadrant headroom and sampling
guards. It remains quasi-static regulation, not internal loop dynamics.

Live Running/Paused ALL OFF now queues a thread-safe session command and changes
drive at next accepted step without rebuilding/resetting reservoir history.
Paused commands wait for Play; cancellation/failure doesn't commit state. General
settings edits and live ON still reset/not implemented; don't overclaim switching
support. Meter is regulator-branch current incl Cout charging, not external load
current; UI documents it. Terminal voltage may remain after trip/OFF.

New registered DcSupplyTransientOutputTests: initial energy, OCP discharge analytic
recurrence, pause/resume, live OFF retained charge, actual noisy CV/CC behavior,
step/headroom refusal, settings and JSON. Targeted source parsing/member/assignment
and XAML/diff checks only; no build/CI/executable tests. Owner still wants one final
consolidated run, no intermediate requests. Details and limits:
PSU_OUTPUT_RESERVOIR_AND_NOISE.md. Full work order is not yet complete.

## 2026-12-06 — scope expanded to angular wire workflow

Implemented persisted Pcb45 and Orthogonal wire modes plus top-bar automatic
Clean/PCB45/90 selector. Core router tries allowed elbow arrangements, falls back
to bounded direction-constrained A*, constrains endpoint grid corrections and
shortcuts, and disables spline fillets in angular modes. XY direction constraint,
not 3D slope; exact endpoints and Z crossing ramps retained. Manual saved anchors
remain editable/exact; generated elbows are derived. Existing Top camera reused,
not falsely claimed as new. Per-rebuild prepared manual path cache prevents
rerouting around its own reservations and duplicate fallback warning counts.

Schema19 saves global/per-wire mode; older defaults clean. Loading selector is
suppressed during partial-project assignment. Registered AngularCableRoutingTests
for angles, obstacles, endpoints, JSON/anchors and unchanged topology. No build,
CI/executable tests, only targeted source checks. Details:
ANGULAR_ROUTING_WORKFLOW.md. Prior blanket "no PCB-style routing" notes are now
superseded for presentation styles only, NOT an actual PCB/DRC/copper workflow.
Full work order remains incomplete; do not ask owner for intermediate tests.

## Independent reference and physical-time integration — implementation checkpoint

This checkpoint is NOT acceptance evidence for the two exit conditions. No build,
CI, executable test, or static_checks.py was run by the agent.

- Bench reference preparation now carries explicit datum identities and instrument
  return preferences through compiled/passive/session graph copies. MNA and AC
  choose one numerical gauge per constitutive connected domain, without adding
  earth bonds or arbitrary shunts. Capacitors, current sources and diodes remain
  in the connectivity calculation; extra DC singularities must still fail.
- Differential readout refuses cross-domain subtraction. Independent local zeros
  are not a common-mode measurement. Distinct explicit datums in one domain are
  rejected instead of dropping an independent KCL equation.
- Conventional shared-return scope and ideal isolated-pair scope are distinct,
  persisted hardware topologies. The latter is an idealization, not safety-rated
  isolation or a calibrated real-instrument common-mode model.
- GeneratorTimeline snapshots the physical-seconds source law and epoch.
  CreateLive interprets the requested step as a maximum, while Create preserves
  strict fixed-step guards. Partial history is explicitly rolling-only. This
  restores the strict history-budget condition behind the owner's reported
  `shared launch: scope frame must fit actual validated history budget` failure;
  the owner must rerun it before any claim of a confirmed fix.
- Live receiver filter state is retained independently of display ring eviction.
  Candidate receiver states are immutable and committed only with accepted
  circuit steps. Snapshot records include captured receiver settings/topology,
  source timeline and internal step provenance for acquisition/export.
- Registered BenchReferenceDomainTests covers independent sources, a real bond,
  unknown/cross-domain readout, conflicting datums, streaming receiver replay,
  rejected receiver timestamps and source epoch/order/snapshot invariance.
  These regressions are written but NOT executed.

Source-only evidence: changed C# parsed with tree-sitter, changed XAML parsed as
XML; cs_member_model.py and cs_definite_assignment.py completed (1323 C# files,
no out-after-&& hazards); git diff --check clean. None establishes compilation.
Remaining: complete graph-copy/persistence and analysis-path audit; broader
physical shared-clip/isolated-pair transient regressions; owner runtime evidence;
board-toolbar motion; full original acceptance scope. The requested 10,000 useful
production-line floor has NOT been reached by this checkpoint.

## Wire-selection follow-up

Wire selection information now occupies a dedicated auto-height toolbar row,
not an overlay on the 3D scene. Wire properties expands inline below that row
(with bounded scroll height); it no longer calls ShowWorkspaceDock. Selecting
a wire closes a previously open generic properties/wire-settings dock, without
closing an unrelated scope, generator or report dock. Selection changes collapse
the inline editor and refresh ID, role, resistance and endpoints. Delete/dismiss
retain the compact selection actions. Source-only XML/tree-sitter/layout checks
and diff whitespace checks passed; no build or executable UI test was run.

## Owner report: 5710 passed / 7 failed; instrument lead dock follow-up

The earlier selection change covered breadboard jumpers, not instrument lead
identities ($scope:N:p/g, $generator:N:p/n, $supply:N:p/n). Those selectors
unconditionally opened the instrument editor before arming a lead. Arming then
hid the editor content, leaving the wide dock shell blank.

Changes:
- Instrument body/channel-edit hits still explicitly open controls; lead hits
  dismiss the dock and arm the existing attachment gesture without opening it.
- Arming a lead from a front-panel button also dismisses the entire dock shell.
- Ordinary jumper selection dismisses previously open instrument docks too.
- An unmodified left click on empty viewport space is handled before armed
  probe handlers: cancel pending instrument attachment without unplugging,
  dismiss dock/studio/inline selection UI, clear selection, restore viewport
  focus. Active wire-path/bend authoring retains its empty-space editing gesture;
  Ctrl-zoom and orbit/pan retain navigation behavior.

Reported failures addressed in source:
- GeneratorNetwork.Run is again strict fixed-step Create, not CreateLive:
  undersampling is refused. Interactive Runtime still uses CreateLive and
  refines the requested maximum instead of retuning source frequency.
- Two new independent-domain test voltage sources now provide the source
  constructor argument, rather than mistakenly supplying a passive primary.
- Five borrowed-buffer parity checks now retain byte-for-byte waveform and
  measurement CSV parity and compare EVERY legacy metadata property unchanged.
  They separately check the additive topology/timeline/step/time-anchor fields;
  additional provenance is not mistaken for a buffer optimization regression.

No executable evidence was generated. Changed C# syntax parsed; member and
out/definite-assignment source scans completed across 1323 files; whitespace
check passed. Owner results above are the latest runtime evidence, not a pass
claim for these changes. The overall 10,000-useful-line floor and broader exit
conditions remain unmet.

## Owner evidence and playback-clock architecture checkpoint

Owner reported 5727 passed / 0 failed for Circuit Laboratory (80/369 core cases
ran, 289 core + 7 external skipped). This evidence precedes this checkpoint.

Contract changes:
- Toolbar Playback interval and intervals/wall-second now determine requested
  playback speed. Example: 1 microsecond x 1 interval/wall-second requests one
  physical microsecond per wall second. Displayed accepted clock uses the chosen
  unit. It is NOT the integration interval.
- Separate Engine max field defaults to 1 ns. Source/receiver/thermal constraints
  can refine it. This is an integration ceiling, not an accuracy guarantee or an
  RF validity extension. Existing 100 kHz lumped-breadboard source guard remains.
  One second at 1 ns costs one billion accepted solves; real-time completion is
  NOT promised. A finer engine can greatly reduce the retained scope time span.
- Worker uses up to 20 ms per dispatch, with an approximate 33 ms presentation
  cadence, rather than one tiny batch every 100 ms. It still executes every
  physical integration step. Target, accepted time, backlog, actual step are
  distinct; the display never advances to an unsolved target.
- Roll negative x coordinates mean history before newest accepted sample (zero),
  not a backward-running physical clock. Partial-history status is explicit.
- Generator waveform/frequency/amplitude Apply on a running/paused session queues
  a source-law snapshot for the next accepted step. C/L/thermal state and time
  survive; a refined clock starts a new time-grid segment without resetting time.
  Cancellation retains the pending command. Law evaluation uses absolute physical
  time; no phase-continuity synthesis is claimed for arbitrary frequency edits.
  Connections, enable state, output resistance/capacitance and bonds cannot change
  in this live-edit path; they are explicitly refused without stopping the run.
  Dedicated all-outputs-off commands remain available. Apply+run delegates to the
  live path when a session already exists. Export labels latest-law provenance
  rather than claiming a full source-edit event replay.
- Generator Apply is available at the top of its panel and in the fixed dock
  header, so it need not be reached by scrolling to the bottom.
- Pin prevents selection/background-click auto-hide. It pins the CURRENT dock;
  it does not implement multiple simultaneous dock contents. Explicit minimize
  still works. Arming leads does not blank the pinned editor.
- Shared-return confirmation is shorter, retains default Cancel/No, and still
  warns before a physical join. Isolated-pair attachment instructions no longer
  incorrectly describe all returns as shared.

Registered BenchPlaybackClockTests exercises unit/rate separation, invalid
intervals, a queued square-wave change, cancellation, history/clock retention,
refused topology edits and worker target bounds. NOT executed by the agent.
Source syntax/XML parse and member/definite-assignment scans only; 1325 C# files.
No build, CI, executable test, or static_checks.py was run.

Remaining architectural work is substantial: measured throughput and UI evidence,
long-window multi-resolution scope retention without aliasing, source-edit event
replay, more extensive live-edit/phase tests, simultaneous pinned instruments,
linear factorization reuse/validated acceleration, physical error-controlled
integration and the original full scope/production-line floor. This checkpoint
is NOT a claim of a real-time billion-step engine or completion of both exits.

## 1 GHz source contract / limited adaptive integration checkpoint

This supersedes the previous interval-times-rate playback contract. Display unit
selection now ONLY changes labels. Explicit physical sim-seconds/wall-second is
independent of ns/us/ms/s selection. The misleading visible interval multiplier
is removed. Engine default ceiling is 1 us, refined by actual source/receiver
sampling constraints; a fixed 1 ns grid is NOT imposed on all circuits.

Implemented paths (not runtime-verified):
- GeneratorSettings allows 1 mHz..1 GHz carrier/sweep. AM upper sideband and FM
  carrier/deviation/modulation guard the same ceiling. Finite edge/shape sampling
  guards remain; 1 GHz is not a bound on every square-wave harmonic. Waveform
  evaluation refuses exhausted floating-point phase resolution instead of
  returning apparently accurate GHz phase at unrepresentable times.
- BenchFrequencyPolicy separates ConservativeBreadboard (100 kHz conservative
  run guard) from explicitly selected IdealLumpedNetwork (1 GHz source contract).
  The toolbar provides opt-in. It is NOT calibrated RF breadboard/cable physics.
  All existing explicit parameter validity checks remain. Both new launches and
  queued live source edits use the same policy. Snapshot/frame/export include
  model-fidelity provenance, rather than advertising every result as hardware.
- CreateLive enables backward-Euler step-doubling error control for LINEAR
  storage circuits with no connected PSU, diodes, nonlinear storage or thermal
  bindings. A full step is compared with isolated two-half-step trials, using
  capacitor volts and inductor amps with dimensional absolute and relative
  tolerances. Rejected trials do not commit time, receiver, C/L, energy or source
  commands. 32 consecutive rejections/representability exhaustion fail explicitly.
  Accepted full-step histories remain authoritative. Variable intervals use a
  fresh origin rather than ticks multiplied by a changing step.
- This is NOT a universal adaptive/SPICE-equivalent integrator. Unsupported
  coupled/nonlinear/thermal configurations retain their sampling-limited fixed
  path and are labelled accordingly. Backward Euler still has numerical damping;
  this checkpoint does not establish high-Q GHz phase/amplitude accuracy.
- Accepted/rejected/error diagnostics are exposed. Actual last accepted interval
  is separate from proposed next interval; the sample time vector is authoritative.
  Full-record batch work/sample budgets now also stop excessive adaptive runs,
  refusing truncation rather than claiming a complete record.
- ScopeDisplayEnvelope is wired into scope plotting. Time-bucket first/min/max/
  last selection retains only actual original samples in chronological order,
  bounds chart point count, preserves extrema and labels reduced plots PEAK
  ENVELOPE. It never feeds measurements, triggering or receiver filtering.
  It does NOT add a long-duration history store or anti-alias an acquisition;
  the bounded raw history limitation is still explicitly reported.
- Launch diagnostics show minimum full-record step count and initial raw-history
  coverage; expensive numerical records do not imply real-time completion.

BenchGigahertzArchitectureTests is registered through the mixed bench suite:
1/10/100/1000 MHz ideal source phase/sampling, conservative RF refusal, >1 GHz
refusal, phase precision exhaustion, ideal GHz matched load, adaptive RC
rejection/analytic trajectory, and peak-envelope original-sample/immutability
checks. Playback regression now checks unit independence. Tests were WRITTEN,
NOT EXECUTED. Changed C# syntax/XAML XML parsed; member/definite-assignment source
scans completed across 1329 C# files, whitespace check clean. No build/CI/
executable tests/static_checks.py run. Latest owner runtime evidence remains
5727 passed / 0 failed BEFORE these changes.

Outstanding: general adaptive nonlinear/PSU/thermal integration, event-aligned
switching, error-tolerance UI, validated high-Q integration, long-window
multi-resolution acquisition/history, distributed RF models, factorization reuse,
source event replay and animation state transport. The 10,000-useful-production-
line delivery floor is not met. This is not completion of the requested broad
architecture or a claim that an arbitrary physical circuit is valid at 1 GHz.

## Continuation: event boundaries and accepted branch-state transport

Implemented in source, NOT runtime-verified:

- TransientScheduledChange captures an immutable parameter snapshot for a finite
  resistor or independent voltage/current source replacement. Owner/kind/terminal
  identities must stay fixed. Storage replacement, private instrument owners,
  thermal-owned resistors, zero/infinite switch substitutions, duplicate IDs and
  ambiguous same-owner/same-time laws are refused. Value and active generator
  frequency validity remain checked. Event queue/ID/description sizes are bounded.
- TransientSession.ScheduleChange is a SINGLE-OWNER ready/paused API, not a
  concurrent UI mailbox. No interactive switch editor has been added. Schedule
  before Play or only after the worker acknowledges Pause.
- Integration stops exactly at a queued physical boundary, including a boundary
  outside the original fixed grid. Its sample is LEFT-SIDED. The new law governs
  the following interval. No artificial right-hand algebraic sample is inserted.
  A receipt records both boundary and first accepted sample under the new law.
  This is finite-law switching, not an ideal topology-changing switch solver.
- Events are candidate-only during solve/error trials. Cancellation/rejection
  cannot consume them, change the accepted base law, duplicate acknowledgement,
  or reset C/L histories. Fixed-grid origin resets after a clipped interval.
  Snapshot, scope frame and export carry immutable receipts. They are not yet
  used to segment cursor interpolation across algebraic discontinuities.
- Electrical error control now also admits diode/nonlinear-Q/flux circuits with
  storage when no connected PSU/thermal binding exists. Nonlinear half-step
  capacitor currents use integrated charge differences. Full candidate solve
  failure can trigger bounded timestep retry. PSU/thermal coupling remains on
  the prior fixed-step path, explicitly not a universal adaptive solver.
- TransientBranchState publishes immutable ACCEPTED physical seconds, terminal
  orientation, V(A)-V(B), signed current A-to-B, absorbed power and stored energy.
  Resistor currents come from actual accepted conductance; nonlinear capacitor
  currents use accepted charge history; diode current uses the diode law.
  These states are prepared before commit and carried by snapshots. They are
  animation/readout infrastructure, NOT a rendered electron/field animation and
  NOT physical charge-carrier velocity or propagation-delay modelling.
- Live generator validation snapshots base and future scheduled laws under a
  short commit gate, preventing an enumerator race and ensuring a frequency edit
  also checks the models that will be applied by future events.

Registered BenchScheduledEventTests covers non-grid event timing and every BE
RC interval, remaining charge after OFF, pending command cancellation, receipts,
invalid/ambiguous events, metadata capture isolation, adaptive rejection without
command consumption, nonlinear accepted charge/current, branch-current KCL,
resistor absorption and capacitor energy release. These tests were written and
registered, NOT executed. Source-only C# syntax/XML parsing and member/definite-
assignment scans completed (1332 C# files); diff whitespace clean. No build/CI/
executable test/static_checks.py run. Latest owner runtime evidence remains the
5727-pass/0-fail report preceding the newer architecture checkpoints.

Still missing: interactive scheduled-switch controls, ideal-switch topology and
singularity handling, event-aware discontinuity measurement/render segmentation,
full source-law replay, coupled PSU/thermal adaptive acceptance, long-duration
multi-resolution raw/envelope acquisition, high-Q/phase accuracy evidence,
rendered animation, original broad acceptance and the requested 10,000 useful
production lines per Continue. The current continuation does NOT meet that line
floor and is not claimed to complete the full GHz architecture.

## Library balance pass: ceramic/electrolytic, wound inductor, red LED

The owner requested consolidation of existing basics rather than deeper noise/RF
features. This pass stays on that path. It is NOT a 100%-realism or runtime-ready
certification; no application render/build/test was executed by the agent.

Implemented source changes:
- Existing two capacitor template identities remain compatible. Labels no longer
  misleadingly say ideal C when defaults use estimated nonideal models. Technology
  selection remains part of configure-before-placement. Editing an already seated
  package still cannot silently replace pin identities; this constraint is now
  stated directly. The configure Apply action rebuilds the scene after value edits.
- Ceramic disc now has an upright 5 mm diameter / 2.5 mm thickness / 5 mm height
  envelope, rounded epoxy cross-section and disc-colour body. This changes the old
  flat-disc envelope; saved dense placements must pass ordinary clearance checks
  again. No manufacturer outline or dielectric-bias calibration is claimed.
- Generic 5x11 mm polarized can has crimped profile, top vent, insulating base,
  negative-side sleeve patch and repeated minus marks aligned with pin 2 (+local-X).
  Dimensions, selection preview, polarity explanation and electrical pin names
  use the same existing template. Both capacitor types have separate side-view
  package previews with radial leads and explicit polarized/non-polarized labels.
- Generic axial wound inductor retains its existing authoritative footprint and
  estimated DCR/parasitics. Core radius is smaller than the winding so copper is
  actually visible, with a higher-resolution 12-turn helix. This is a generic
  package illustration, not a fabricated manufacturer winding count specification.
- Red LED has a cathode-flat flange and current-driven lens material. DC operating
  point and live transient both update it. Transient brightness uses time-weighted
  positive current evaluated from solved diode-voltage samples, not only the final
  sample or absolute reverse current. Renderer reset clears stale light indication.
  This is a visual mapping, NOT calibrated luminous output, persistence of vision,
  junction heating, rated current, reverse breakdown or burnout simulation.
- PartOperatingText gives nonmodal observations: LED mean forward current, reverse
  bias, peak above the explicit 20 mA DISPLAY reference (not a device rating), and
  reversed electrolytic polarity. These do not invent a damage state or silently
  turn a polarized capacitor into a bipolar part. Bipolar AC LED behavior uses the
  existing nonlinear transient model; phasor analysis is not an optical animation.

Registered BenchPartBalanceTests checks package topology/dimensions/pin names,
finite winding DCR, LED DC/off/reverse/AC time weighting and invalid timestamps.
Existing external BenchInstrumentUiTests now checks package preview dimensions
and positive/negative labels. Tests are WRITTEN, NOT EXECUTED. Changed source
syntax/XAML XML parsed; member and definite-assignment scans completed across
1337 C# files; diff whitespace clean. No build, CI, executable tests or
static_checks.py run. Latest owner evidence remains 5727/0 before recent patches.

Remaining for honest acceptance: owner build/runtime/visual evidence; no claim of
100% detailed physical rendering, LED failure/reverse-capacitor chemistry, full
library balancing or completion of all previous architecture. The per-delivery
10,000 useful production-line floor has not been met; no padding was added.

## Basic-circuit path consolidation: startup, PSU trials, live scope controls

Source implementation checkpoint, NOT a request for owner testing or an
assertion of test readiness. No build/executable tests were run.

- Added explicit DC-equilibrium versus unenergized-storage initialization.
  Toolbar default is now Start C/L unenergized; uncheck for the previous DC-bias
  behavior. The initial algebraic solve constrains C voltage to zero and L current
  to zero, without a fake startup timestep. Parallel capacitors (including probe
  loading) use independent spanning-forest voltage constraints, avoiding redundant
  ideal sources. Existing zero-volt ideal source constraints seed that forest.
  Incompatible ideal imposed voltages fail instead of overwriting initial state.
- Unenergized startup is BE-only: initial capacitor derivative allocation is NOT
  invented. t=0 capacitor branch states expose IsCurrentDetermined=false; storage
  state and energy remain known. Subsequent accepted steps carry determined
  currents. Pause/resume preserves the chosen trajectory and initial-state mode.
  Snapshot/frame/export carry the initial-state contract.
- Adaptive electrical storage trials now use isolated PSU clones and the same
  PSU active-set solve for full/half intervals. The second half uses first-half
  voltage/current history, not the last globally accepted state. Protection-trip
  disagreement forces refinement. Only the accepted full candidate can commit
  readbacks/protection/commands. This remains quasi-static PSU regulation, not a
  hardware control-loop model.
- Thermal split freezes accepted resistance for the electrical trials, advances
  the existing thermal law only in the candidate, and refines instead of committing
  a step with >1% resistance change. This is an electrical error estimate plus a
  thermal change guard, NOT a demonstrated global coupled thermal LTE estimator.
- All attached scope inputs now retain receiver samples even with traces hidden.
  Receiver equality no longer mistakes visibility for an analog front-end change;
  clock and memory budgeting include attached hidden receivers. Probe loading was
  already independent of visibility and remains so.
- Pure presentation/trigger Apply (unchanged hardware/analog front-end/acquisition
  integration-step setting) no longer recompiles or resets the session. It reuses
  the last published snapshot without reading mutable worker queues. Acquire on
  a healthy running session follows its current trajectory. Held captures remain
  held; hidden traces are omitted from plotting; all-hidden state is explicit.

Registered BenchBasicCircuitReadinessTests adds analytic startup/pause RC, RL
current ramp, underdamped RLC step, nonlinear diode RC rectification, PSU-fed
adaptive RC startup, parallel DUT/probe initial constraints, and revealing an
already-acquiring hidden scope channel. These tests are written/registered only.
Changed C# syntax/XAML XML parsed; member/definite-assignment scans completed
across 1339 C# files; diff whitespace clean. These are not compilation/runtime
proof. Owner's last executed report remains 5727/0 before these newer changes.

Not complete: executable evidence, screenshot/interaction evidence, general ideal
switching, long-window acquisition/history, all pending integration paths and
full phase acceptance. The 10,000 useful production-line per Continue requirement
has not been met. No test-ready milestone is declared by this checkpoint.

## 2026-12-06 — bounded scope receiver history integration checkpoint

The latest owner instruction supersedes the prior 10,000-line floor with 1,000
useful production lines per output, without padding. Continue development;
announce completion only when the whole work is balanced. This checkpoint is
not a completion announcement, test-ready milestone, or request for owner tests.

- Accepted session receiver outputs now feed a bounded multiresolution store,
  separate from the recent raw ring. Default retention is 64 buckets per level,
  20 levels. Adjacent oldest pairs compact; top-level eviction is counted in
  represented accepted intervals. There is no unbounded waveform allocation.
- Buckets preserve real accepted extrema/times and time-weighted linear-interval
  mean, central variance, RMS, AC RMS and integral. Normalized moments avoid
  squaring extreme finite voltages directly. Minimum/maximum original accepted
  integration steps survive compaction; a fine recent step cannot hide a coarse
  older receiver interval. Nonrepresentable scalar integrals export empty cells.
- Immutable snapshots select whole intersecting buckets; no fabricated partial
  boundary-bucket statistics. Requested and actual coverage, extra/missing edge
  durations, compaction and eviction are explicit. Display-budget compaction
  preserves extrema and moments, not intermediate waveform shape.
- Roll acquisition can fall back to this separate summary frame when the raw
  ring is too short. Normal and Single remain raw-only. History frames forbid
  mixed raw/summary payloads and invented trigger evidence. Noise/bandwidth
  adequacy checks cover original accepted steps throughout selected buckets.
- 2D rendering routes summaries before raw indexing; shows retained extrema,
  time-weighted summaries, coverage and resolution disclosures. 3D draws bucket
  min/max bands and history RMS. Neither claims reconstructed frequency, edges,
  sample rate or raw cursor interpolation. Cursor-span and measurement refuse
  summary frames. The 2D extrema connection is explicitly a peak envelope, not
  an assertion of original waveform shape between retained points.
- Summary export uses history-buckets.csv, history-statistics.csv, metadata.json,
  never waveform.csv. Metadata includes actual coverage/resolution, limitations,
  source/event/initial-state context and captured display-range occupancy bounds.
  Raw archive naming/schema remains unchanged.
- Voltage-band occupancy is exact for individual linear intervals, conservative
  for compressed crossing buckets. UI clipping duration uses bounds where dwell
  is unknowable; this is not an ADC saturation or analogue intersample guarantee.
- Raw/history auto-fit share legal display limits and preserve electrical zero.
  Finite extreme voltages produce explicit clipping instead of exceptions from
  an illegal volts/div or position. Probe loading and receiver state do not change.

BenchScopeHistoryTests is written and registered, NOT executed. It covers moments,
unequal steps, large voltages, bounded eviction, atomic invalid append, snapshot
isolation, whole boundary buckets, old receiver undersampling, dwell bounds,
archive separation, cursor refusal, legal fitting and raw-only trigger modes.
Source-only checks: changed C# syntax parsing (21 files at the first final scan),
member scan, definite-assignment scan (1,351 C# files), whitespace. A broad syntax
parser sweep also flags five untouched files using pre-existing constructs;
this is not a clean repository-wide parser result. No build, CI, executable tests
or tools/static_checks.py was run. No runtime/UI performance or interaction
success is asserted. Full circuit/equipment/material/routing acceptance and
remaining original architecture work remain open; do not equate this saved
history checkpoint with a balanced final delivery.

## 2026-12-06 — raw scope measurement development (not a test gate)

Owner clarified the two stop conditions: balance/readiness gates asking the owner
to test, NOT ending a development output. Continue working until a real sandbox
or turn/context constraint prevents further execution; a saved commit is not a
reason to stop. Never invent a sandbox limit or label a checkpoint as test-ready.
No executable tests/build/CI/static_checks.py are authorized.

This continuation replaces sample-count-biased ScopeTrace headline mean/RMS with
physical-time-weighted, linear-interval moments. Count-weighted mean is retained
under a separate name. Constant DC is exact; scaled compensated two-pass moments
avoid direct voltage squaring and DC second-moment cancellation. Raw spacing and
uniform-only sample-rate evidence are separate. Trace captures retain their own
time axis and frames reject mismatched interior timestamps, so cached analysis
cannot silently describe another axis.

Raw signal analysis now uses complete hysteretic low/mid/high excursions, not a
count of every crossing of the arithmetic sample mean. Partial boundary edges
and incomplete rail excursions do not form complete pulses. The complete cycle
product carries middle-threshold widths/duty, crossing brackets and accepted gap
resolution. Frequency requires multiple complete, sufficiently resolved and
stationary cycles. Underresolved edge durations are not called resolved rise/fall
times. Observed spread is NOT calibrated jitter/measurement uncertainty; hidden
aliasing cannot be diagnosed from an already undersampled record alone.

Explicit-reference step response supports rising/falling targets, 10–90 and
63.2% crossings, extrema/overshoot, final observed band entry and minimum observed
tail. Initial voltage mismatch and insufficient tail are separate states. The
last sample is not inferred to be the final target; an observed tail is not proof
of future settling; the 63.2% delay is not automatically a component time constant.
The new Raw analysis tab is read-only and does not reset or change circuit state.

Raw export keeps original waveform.csv, measurements.csv and metadata.json schemas
and adds raw-statistics.csv, raw-transitions.csv, raw-cycles.csv, raw-analysis.json,
and optionally step-response.json. Unrepresentable sidecar numbers are null/empty,
not JSON NaN literals. UI explicitly selects full-span measurements (default) or
cursor-window measurements; stale cursor text no longer blocks full-span/history
export. Raw step analysis remains forbidden for compressed history and DC snapshots.

ScopeRawSignalAnalysisTests written/registered, NOT run. Includes unequal/adaptive
interval moments, exact DC/extreme values, repeated/short/coarse periodic inputs,
hysteresis chatter, threshold endpoint equality, exponential rise/fall, ringing,
initial/target reference checks, additive archive schemas and time-axis identity.
Only changed-source C# parsing, XAML XML parsing, member scan, definite-assignment
scan and diff whitespace checks have been performed. No execution/performance/UI
success is asserted. Overall balance/readiness remains unestablished.

### Same continuation — trigger precision follow-through

Continued after saving the raw-analysis commit rather than stopping at the commit.
Raw trigger interpolation now scales voltages before subtraction, avoiding overflow
for individually finite opposite-sign endpoints. Complete-window checks and crop
searches use floating-point endpoint resolution instead of a fixed 1 ps allowance;
that allowance could fabricate pretrigger coverage for very short intervals.
Roll anchors directly to the newest accepted timestamp. Selected raw receiver
records are validated before trigger search. Trigger crossing metadata retains
absolute bracket endpoints and is required to agree with the frame anchor; export
and the raw-analysis readout disclose the bracket, not imaginary timing precision.
ScopeTriggerPrecisionTests is written/registered only. Changed-source syntax,
member and definite-assignment scans passed (1,366 C# paths in the latter scan).
No executable test, compilation or readiness assertion follows from those scans.

### Same continuation — paused ceiling and event-aware pacing

Further source inspection found that resume compared the next adaptive trial
against the requested maximum, which could allow later growth above a newly
reduced maximum. TransientSession now exposes its real ceiling and supports only
exclusive ready/paused monotone refinement. Refinement preserves physical time,
energy, accepted records, receiver state, scheduled events and thermal state;
it resets only the fixed-grid origin needed for the new future interval. A larger
resume request retains the conservative old ceiling, not an unvalidated increase.
Live generator edits use the ceiling rather than freezing the current small
adaptive trial into the permanent ceiling. Scope metadata distinguishes current
ceiling from actual historical sample spacing. Runtime hidden attached receivers
now participate in the same raw-capacity choice as visible receivers.

Pacing now previews the next attempted physical boundary, including a scheduled
law boundary or pending source refinement, rather than always Time+nominalStep.
Advance also rechecks an optional accepted-time work limit internally, so a
concurrent replacement of a pending source law cannot cause the worker to solve
past its requested physical target. A pacing target NEVER clips an electrical
step or creates a sample at the wall-clock target. Invalid/nonadvancing boundaries
still reach the session fault path instead of silently stalling the worker.
TransientCeilingRefinementTests is written/registered, not executed: fixed/adaptive
resume state preservation, maximum growth bound, exclusive ownership, invalid
requests, due event pacing and no synthetic target-time step. Runtime reset text
now names the selected initial-state contract rather than always promising DC
initialization. These remain source-inspected changes, not execution evidence.

## 2026-12-06 — finite event schedule authoring and capture linkage

Owner again requested continuous development until a genuine sandbox limitation;
do not use a commit as a stopping criterion or call a checkpoint test-ready. No
sandbox failure has occurred. Build, CI, executable tests and static_checks.py
remain prohibited. Source inspections/scans and writing tests remain allowed.

The existing single-event kernel is now extended with whole-batch validation and
atomic queue insertion. Any invalid ID, same-owner/same-time conflict, bounded
record violation, private owner, thermal ownership or topology change refuses the
whole batch without reserving IDs. Pending cancellation validates every selected
ID before removing anything. IDs remain reserved after cancellation/application,
with explicit 4,096 pending / 16,384 lifetime ID budgets. Target authoring preserves
ordered terminals and source impedance. Thermal-owned resistors and sources owned
by time-dependent delegates are locked in the scalar UI editor; a scalar baseline
cannot reconstruct a dynamic source law. Low-level explicitly supplied replacement
laws retain the original core scheduling contract.

A header expander, not the right dock, provides acknowledged-Pause-only event
editing. Supports one persistent law change, finite pulse trains restoring the
captured current baseline, and finite staircase ramps. All boundaries are absolute
physical simulation seconds, independent of time display units and playback rate.
A pulse is finite resistance/source-law editing, NOT ideal topology switching.
Queue editing does not advance time, reset storage or rewrite accepted history.
The running view uses immutable published receipt snapshots; pending rows are
explicitly labelled the last paused editor snapshot until Pause/Refresh.

Strict bounded JSON imports are parsed/bound completely before one atomic queue
transaction. Format/version/required fields/duplicates/unknown properties, units,
finite numbers, ordered terminal identities, element kind and source impedance
are validated. Imports/exports are session plans, not project persistence or full
netlists. Reset/recompile discards the session queue, explicitly disclosed in UI.
File writes are atomic temp+move; reads and decode sizes are bounded. Accepted CSV
escapes authored spreadsheet-like text as literal cells.

Accepted event receipts now retain the actual applied scalar law and topology
witness as well as separate boundary/first-new-law-sample times. Raw/history scope
archives include accepted-physical-events.csv. A bounded scope event selector maps
acknowledged absolute boundaries to the current captured-relative axis; an old
selection is revalidated against the latest frame. Compressed/static/out-of-record
boundaries cannot become raw step-reference timestamps. No causal connection to
the selected receiver or initial/target step voltages is inferred. These ordinary
events still do not constitute complete generator/PSU live-edit replay.

TransientScheduleAuthoringTests written and registered only: atomic refusal,
cancellation, ID reuse, pulse/ramp authoring, strict deterministic JSON, topology
witness, dynamic baseline protection, accepted-law receipts and stale scope event
selection. Source-only changed C# syntax and XAML XML/duplicate-name/handler-name
checks completed; member and definite-assignment scans completed (1,378 C# paths).
No compilation, executable tests, timing benchmark or WPF interaction evidence.
Whole-system balance/readiness remains unestablished.

### Same continuation — instantaneous branch balance, distinct from energy accuracy

Continued beyond the event-authoring commit. Accepted branch states now carry
primitive kind, and an immutable accepted-state observer accumulates signed
terminal powers and node KCL contributions. Scaled compensated sums preserve
relative closure even when sums of finite term magnitudes overflow; nonrepresentable
physical sums stay nullable. Undetermined initial capacitor currents remain
explicitly incomplete and do not produce a false power/KCL acceptance result.
Source terminal power, resistor power, diode power and storage power are separate;
C/L absorption is not heat, and internal source losses are not counted again.

The existing integrated current-source energy term had the opposite sign to the
MNA A-to-B branch current convention. It now subtracts absorbed source power, as
for the voltage-source convention. The rest of the legacy waveform-quadrature
ledger is retained and explicitly labelled as a diagnostic: it is not a discrete
energy conservation identity or complete diode/internal-source heat accounting.
No residual threshold from the new observer controls the solver or asserts model
accuracy. Small instantaneous residuals cannot establish integration accuracy,
future settling, calibrated fidelity or whole-project readiness.

Runtime shows the accepted instantaneous observation and can atomically export
accepted-branches.csv, accepted-nodes.csv and balance.json. Export reads a published
immutable result during worker ownership; undetermined branch current/power cells
are blank, not fabricated zeros. Initial and later accepted audit snapshots remain
separate. Snapshot metadata distinguishes stored energy, current terminal power,
legacy integrated diagnostics, initial-state mode and integration ceiling.

TransientInstantaneousBalanceTests written/registered only: current-source sign,
initial unknown capacitor current, accepted storage work, diode terminal power,
extreme finite cancellation, immutable publication and export provenance. Source
syntax/XAML handler checks, member scan and definite-assignment scan completed
(1,383 C# paths). No compilation, executable tests, CI, static_checks.py, benchmark
or Windows UI interaction was performed. This is still not a test-ready gate.

### Live raw event reference identity follow-up

A selected accepted event is now bound by immutable event ID, not by the last
rendered relative-time number. Each raw analysis/export resolves that ID against
its own current frame, updates the relative coordinate and refuses analysis if
that event has left eligible raw coverage. Editing the reference field explicitly
returns to manual mode. Starting/rebuilding a runtime clears the binding, avoiding
accidental reuse of an ID in a different session. Event labels include the applied
law value/unit, and the pattern editor calls the common time field a first
boundary/ramp origin. Invalid capture refresh clears stale event-list items.
An unexecuted source fixture checks that a shifted live anchor changes the same
absolute event's relative coordinate. Changed-six-C# source parse, XAML handler
presence, member/definite-assignment scans and whitespace checks passed. These
checks do not provide compilation/runtime proof.

### 2026-12-06 continuation — truthful compressed ranges and accepted work diagnostics

Continued on arena/53376ff1-projech-ocsfft after 057919e, without executable
validation. Retained-history 2D drawing no longer joins extrema into a waveform.
Core ScopeHistoryBands publishes immutable whole-bucket ranges with safe clipped
normalized projection, including opposite finite voltage limits. NativeScopeChart
has a distinct HistoryBands kind, independent rectangles/constant-range lines,
shared main/overview painting, explicit bounds and no raw trace/mirror samples.
The 3D equipment texture uses the same Core range projection. Removed unused
DisplaySeries extrema-polyline API; snapshot-isolation fixture now checks bands.
Existing history CSV schemas remain, with additive range/projection sidecars.

A history interval inspector pins the immutable current Roll history frame. It
reports whole intersecting bucket moments, exact missing/extra temporal coverage,
coarsening counts, and conservative requested-overlap min/max bounds tightened
only by real retained witnesses inside the query. It never duration-scales partial
bucket moments, reconstructs cursors/edges/frequency, or asserts out-of-request
extrema occurred inside it. Pinned query export validates capture-window identity,
exports provenance, coverage, intersections, complete-bucket statistics, range
bounds and retained witnesses. Endpoint edits require explicit reinspect; runtime
reset/recompile clears the pinned result. Flat bounded report archives use a
same-directory temporary file before replacement.

Accepted step work is now independent of both instantaneous KCL and the legacy
integrated ledger. BE right-endpoint / trapezoidal endpoint-power quadrature is
labelled as quadrature, with per-branch stored-energy change and storage-work
quadrature defect. Immutable cumulative ledger adds individual accepted branch
terms using scaled compensated sums. Rejected attempts, pause/render/playback
clocks and export do not accumulate work. Initial-state preparation is excluded.
Source work is signed terminal absorption; resistor, diode, storage and other
work are separate. Known nonstorage work plus model energy change defines an
explicit residual, not automatically physical heat or an accuracy guarantee.

Crucially PSU active-set CV/CC/OFF and generator OFF can change branch primitive
class, terminal direction or presence. Their union of endpoint owners is retained
with unavailable work rows; the observer does not abort a valid solve or silently
invent missing endpoint power/zero switching work. Initial unknown currents,
unrepresentable work/defects and changed representation have separate counters.
Published initial/prior ledgers remain immutable. Runtime readout and balance ZIP
include latest interval work, cumulative signed work CSV and qualified metadata;
export rejects mismatched accepted endpoint/method pairings.

Static DC report now enumerates node potentials against each actual local datum,
withholds absent/unresolved and cross-domain differences, labels finite ideal-short
substitution, and exports a full local-reference table. This replaces the two
legacy alias readouts that could imply a shared reference or show NaN for another
island. The primary-datum guard uses the compiled graph and explains numerical
gauges separately from physical earth bonds; assembler still requires a primary
datum, and this change does not manufacture one. Recompile invalidates old report.

Tests written/registered, NOT EXECUTED: ScopeHistoryBandTests, TransientStepWorkTests,
extended BenchScopeHistoryTests/BenchReferenceDomainTests and instantaneous balance
publication/export fixtures. No build, CI, executable test, static_checks.py,
benchmark or Windows UI interaction. Source checks are not compile/runtime proof.

Source checkpoint scan: changed 31 C# files parsed without tree-sitter errors;
XAML XML/duplicate-name/handler-presence checks passed; member and definite-
assignment scans passed over 1,397 C# paths; git diff --check passed. Conservative
added-production-C# line audit against 057919e counted 1,017 after omitting tests,
docs, XAML, comments, blank/import/namespace/brace-only lines. This is a transparent
source-size proxy, not a proof of useful behaviour, performance or readiness.

### Continued beyond 5c0623d — absent-net zero and modulation phase guards

Source inspection found legacy OperatingPointResult.LocalPotential returned zero
for any missing row when independent-domain metadata was absent. MnaSystem now
records the actual declared ReferenceNet, and legacy readout returns zero only for
that net; unknown, unused and empty net queries remain NaN/unavailable. The normal
assembler path sets this identity; no additional ground or shunt is stamped.
Added an unexecuted legacy-readback fixture alongside independent-domain checks.

AM/FM modulation trig previously used unbounded 2*pi*f*t directly. A slow carrier
could pass the integrated carrier phase-resolution check while a much faster
modulation had already lost phase precision. New pure GeneratorPhaseMath checks
modulation cycle spacing independently before phase reduction, then uses bounded
trig arguments. FM uses the equivalent squared half-angle integral to avoid
one-minus-cosine cancellation close to zero. Zero modulation depth/deviation does
not impose an irrelevant modulation phase guard. No stateful oscillator or hidden
epoch reset was introduced; owner-visible explicit new epoch is still required
when physical phase precision is exhausted. GeneratorModulationPhaseTests written
and registered only (long-time AM/FM refusal, zero-depth/deviation exception,
analytic quarter-cycle/tiny-phase identities and evaluation-order independence).

### Continued beyond 401434c — fault evidence and residual normalization

Runtime fault path formerly returned before showing the final accepted balance
and left wall pacing running. It now stops the wall timer, shows/export-preserves
the last accepted work/balance and accepted part observations, and explicitly says
the existing scope capture is unchanged and may predate that accepted endpoint.
No failed trial is passed into receiver acquisition and no success flag is forged.
Balance readout labels faulted-trajectory accepted evidence. Cumulative work ledger
now records/enforces its quadrature method and exports the actual absolute-term
normalization for relative energy residual; mismatched method/endpoint export is
refused. Added unexecuted method-mismatch and normalization fixture checks.
Changed seven C# source parses and member/definite-assignment (1,399 C# paths) plus
whitespace scans passed. No executable validation was performed.

### Continued source-law and terminal-readback review

Found a dimensionful log-sweep approximation bug: abs(log(f1/f0)/duration)<1e-12
was treated as constant frequency, even when a long sweep accumulated appreciable
phase difference. GeneratorPhaseMath now integrates using the dimensionless
log-ratio times elapsed fraction and a stable expm1(x)/x series near zero. A
log1p polynomial near equal frequency endpoints avoids first rounding 1+r to one.
Added unexecuted regressions for approximately half-cycle drift of a million-second
near-equal-frequency sweep, reverse endpoint symmetry, equal-frequency limit and
duration scaling. No measured source waveform accuracy or executable proof claimed.

The new explicit MNA datum identity is also used by a shared finite local-potential
lookup. Transient/diode terminal readback helpers no longer assume every missing
row is ground; they refuse unknown terminals, while OperatingPointResult yields
NaN/unavailable. Valid declared local datums still read zero. Added unexecuted
missing-row/truncated-solution helper fixtures. The solver's indexed stamping
paths and reference selection policies are otherwise unchanged.

Range projection CSV follow-up: voltage limits are now explicit columns, and
metadata says geometry uses frame-captured channel settings, not a later live
Auto-fit/current viewport. This avoids conflating captured instrument settings
with UI-only fit edits made after acquisition. Added an unexecuted projection
schema/clipping fixture; no original raw/history statistics schema was changed.

Final cumulative source scan for this continuation (baseline 057919e): all 38
changed C# paths parsed without tree-sitter errors; XAML XML/name/handler-presence
checks passed; member and definite-assignment scan passed over 1,399 C# paths;
whitespace scan passed. Conservative added-production-C# source-size proxy now
1,104 after excluding tests/docs/XAML/comments/blanks/imports/brace-only lines.
This is not an assertion of runtime behaviour or overall project balance. No
build, executable tests, CI or static_checks.py run. Owner-run combined validation,
Windows UI interaction and performance evidence remain absent.

### Numerical scope timebase, distinct from front-end frequency validity

Continued beyond ac4c6b5. ScopeAcquisitionSettings and UI now allow 1 ps..1 s/div
numerical geometry, and the Acquire step editor permits femtosecond numbers.
The previous 100 ns/div / 1 ns-entry floors prevented using already-supported
finer accepted raw clocks. The >=10 samples/div guard, receiver/noise timestep
checks, component/probe frequency validity and explicit ideal-network consent are
NOT relaxed. UI explicitly says numerical timebase is not hardware bandwidth.
The generic scope-front-end frequency assumptions remain unchanged; this does
not establish a working/calibrated GHz probe. Added unexecuted analytic raw
receiver fixture for nanosecond Roll framing and refusal of an under-sampled
picosecond display. This is geometry evidence to be run, not a circuit-model or
hardware bandwidth claim.

### Finite autonomous source boundaries and pinned raw neighborhoods

Continued from 98896e4. Known burst ends and one-shot sweep hold starts now split
the accepted physical solver interval, independently of playback. The endpoint
uses the mathematical left source law, including a ramp's coincident periodic
wrap (no epsilon-time surrogate). Full and adaptive half-step endpoint paths use
the same convention. Accepted-only immutable receipts separately distinguish a
reached boundary, a strictly later unchanged-law sample and a law superseded
before that sample. Rejected/cancelled attempts do not consume boundary clocks.
Output-off leakage replacement skips evaluating disabled generator delegates.
A matching compiled driven voltage primitive is required for timeline channels.
This is not a general discontinuity/impulse/switch-loss or periodic edge solver.

Receipts are captured in ScopeFrame, positioned against raw/history physical
coverage, included in ordinary/raw/history/query/balance report sidecars and shown
in the mixed captured-event selector. Raw step binding requires both the reached
boundary and its acknowledged later sample within retained raw coverage; pending
and superseded laws cannot masquerade as acknowledged right-side response.
Source open-circuit values are never inferred receiver initial/target levels.
Initial/paused source clock plans group simultaneous channel boundaries and
report floating lower-bound interval geometry, not adaptive work/performance.
Runtime ZIP export uses one accepted snapshot and labels latest-law look-ahead as
hypothetical (not accepted future samples or complete edit replay).

Added pinned raw receiver neighborhoods around selected ordinary/source receipts.
Only original samples inside the requested window enter side statistics; no
synthetic boundary/request endpoints are inserted. Nearest full-record witnesses
outside that window are explicitly labelled. Left-inclusive and strictly-later
moments exclude the central gap. Side-duration coverage, sparse/unavailable sides,
missing retained time and competing stored law receipts are reported separately.
Context is not a topology/causality/isolation proof; periodic/nonlinear/protection
transitions and unrecorded edits remain outside the finite inventory. Export
holds the inspected immutable frame instead of silently following live UI fields;
trajectory reset clears the pin. Archive includes original selected receiver
samples, witnesses, receipts, stored law context and coverage, not circuit replay.

Registered GeneratorFiniteBoundaryTests with source-only fixtures for burst/sweep,
coincident channels, left/right acceptance, completed-at-boundary records,
cancellation, pre-later source edits, disabled delegate non-evaluation, capacitor
continuation, raw coverage and neighborhood/archive semantics. These tests were
WRITTEN, NOT RUN. No build, executable tests, CI or static_checks.py was run.
Source-only final scans: 30 changed C# paths tree-sitter parse clean; member scan
passed; definite-assignment scan over 1,411 C# paths found no out-after-&& hazards;
XAML XML/duplicate-name/handler-presence and git whitespace scans passed. These
checks do not prove type correctness, Windows UI behavior, numerical accuracy,
performance, balanced project readiness or manufacturer calibration.

Post-checkpoint source review corrected the sweep fixture's own integration step
to obey its higher end-frequency guard. Sampling-coverage evidence now separates
an acknowledged later-law time merely lying within retained/requested coverage
from an original receiver sample stored at exactly that relative time. Floating
absolute-to-relative conversion or capture geometry must not imply an exact
stored acknowledgement sample from coverage alone. No executable validation.
Conservative production-added C# proxy for this continuation was 1,005 before
these small follow-up changes (tests/docs/XAML/comments/blanks/imports/brace-only
lines excluded); line count is not a correctness/readiness measurement.

### Explicit-target raw receiver decay, sensitivity and declared passive reference

Continued from 1838350. Added a pinned conditional receiver-decay tool, its raw
analysis UI and a bounded-archive writer path using the existing LabTextArchive.
Primary fit uses original samples inside an explicit captured-relative window;
request endpoints are never interpolated. User supplies the final RECEIVER
voltage and positive absolute error floor. The last sample/source open-circuit
voltage is never substituted for that target. Any target crossing/touch, declared
floor violation, insufficient samples, nondecaying slope or unrepresentable error/
model produces a disclosed refusal instead of deleting unfavorable samples.
Refused valid-model requests can be exported, not just favorable fits.

Regression is centered/scaled weighted least squares of log absolute error.
Original irregular samples get normalized trapezoidal nodal time support; this
is a discrete supported objective, not an exact continuous-time fit. Positive
decay tau, log/receiver residuals, selected-span/tau and maximum-step/tau are
observations, not confidence, calibrated error or automatic RC/RL identification.
Exponential underflow/overflow and fitted-error loss when adding the target are
refused. Missing retained time, request-edge sample gaps and excluded original
sample counts are separately exposed. Captured coupling, probe, filtering and
other settings remain provenance; none is silently inverted or removed.

Additional evidence: time-half, drop-first/drop-last and optional explicit ±target
probes; adjacent original-sample conditional log ratios; chronological residual
sign/sample-run/cumulative-support and equal-time display-block summaries. No
statistical independence/significance/white-noise model or automatic acceptance
threshold is claimed. Display blocks assign whole primary nodal weights by sample
timestamp, not clipped partial continuous moments. Probe failures and empty
blocks remain visible. Finite stored ordinary/source law context is positioned
against the actual fit span; absence of rows is NOT causal isolation or complete
source-edit replay. Post-selected-event UI window starts at its acknowledged
later-law sample and explicitly does not infer receiver connectivity/final level.

Optional independent declared ideal reference supports an RC Thevenin source
with optional SHUNT load and a one-inductor SERIES RL loop. Resistances and C/L
are user-entered SI assumptions; tau=(Rs parallel Rload)*C or L/(Rs+Rload).
No hidden generator/probe/winding parasitics, topology inference, value extraction,
manufacturer calibration or agreement tolerance is inserted. Stable parallel
resistance avoids direct-product overflow; unrepresentable ideal tau is withheld.

Pinned ZIP sidecars include original sample residuals, fit/refusal metadata,
sensitivity, adjacent intervals, residual blocks and finite stored law context/
receipts. UI export ignores later acquisition/editor changes; trajectory reset
clears the pin. New ScopeExponentialFitTests are registered and WRITTEN ONLY,
including analytic uniform/irregular rising/falling records, target/floor/overflow/
sparse refusals, pinned archives, declared passive references and accepted RC/RL
solver trajectories compared with their backward-Euler DISCRETE tau, not falsely
required to equal the continuous pole exactly. No executable tests, build, CI or
static_checks.py run. Source scans only: 13 changed C# paths parse clean; member
scan passed; definite-assignment scan 1,422 C# paths no out-after-&& hazards;
XAML XML/unique names/handler-presence and whitespace scans passed. Conservative
production added-C# proxy exceeded 1,000 excluding tests/docs/XAML/comments/blanks/
imports/brace-only lines. None of this proves compilation, numerical/UI behavior,
performance, balanced project readiness or full original scope completion.

Continued after a83e6bd: added captured-receiver evidence for declared AC/GND
coupling, ADC code spacing/rails, original rail witnesses and identical-value
runs, floor/code/noise-setting ratios and the declared receiver bandwidth pole.
These are provenance/descriptive witnesses only: equal-to-rail does not prove
analog clipping, declared noise is not an estimated noise floor, and the fit is
not de-embedded or automatically rejected by an invented pole-ratio threshold.
Metadata/readout/ZIP and an unexecuted source fixture include this evidence.

Source-scan reporting precision: running cs_member_model.py directly only loads
its definitions (it has no CLI entrypoint). After inspecting that implementation,
explicitly called member_access_problems over 1,418 non-bin/obj C# source files:
16 repository-wide findings, ZERO on this continuation's changed paths (at that
scan, baseline 1838350). This narrow result supersedes any reading of the earlier
"member scan passed" wording as a global semantic/type-correctness proof. Final
changed-path parser/XAML/source scans are not compilation or executable tests.

Continued numerical source review: shallow representable changes on a very large
common error magnitude could disappear when subtracting two rounded absolute
logarithms. The regression and log residuals now use stable log ratios relative
to the first original error. The shared close-ratio series subtracts magnitudes
BEFORE normalization; far ratios use log differences. Prediction uses a relative
exponential product with a total-log fallback when only its intermediate factor
under/overflows. Original/fitted relative log columns accompany absolute log
columns so a small residual is not hidden by their displayed common baseline.
This preserves numerical information, NOT physical signal resolution. Added an
unexecuted one-ULP-decrement source fixture; no numerical test was executed.
Final explicit member-function scan before this shallow-log follow-up covered
1,419 source files: 16 global findings, zero changed-path findings. Subsequent
parser/definite-assignment scans covered the follow-up; neither proves compilation.

### Accepted resistor thermal evidence, original history and endpoint plot

Continued from 55be2f8. Resistor single-mass updates now publish immutable thermal
states, latest accepted interval heat terms and persistent per-mass/session heat
ledgers. Input is the solved resistor's nonnegative endpoint V*I held constant
over that thermal interval. The electrical solve uses the PREVIOUS accepted
temperature's resistance; accepted new temperature and its next-solve resistance
are reported separately, not falsely presented as a simultaneous re-solve.
The existing tau/20 splitting guard and 1% per-step TCR guard remain; no fully
coupled thermal LTE/control, radiation, shared-board coupling, burnout or safety
certificate has been added or claimed.

Thermal input energy, analytic held-input storage increment, signed ambient heat,
rounded endpoint-storage change and electrical endpoint quadrature comparison
are separate quantities. A sub-ULP accepted temperature increment may round away
while the conditional analytic energy remains representable; this is counted,
not relabelled as exact accepted endpoint energy or physical heat. Unrepresentable
terms/sums remain nullable with explicit incomplete/overflow counters. Thermal
storage is not added again to electrical C/L storage as an independent loss.
Initial mass starts at binding ambient with no invented preparation work.

Numerical single-pole kernels use cancellation-safe decay/rise series and binary
exponent-scaled products/quotients. Short-time finite heating need not first form
an overflowing hypothetical P*R equilibrium. Heating/cooling small increments
are combined before adding the absolute temperature. This preserves numerical
information but does not turn generic thermal estimates into calibrated physics.
Parameter-sidecar rows preserve nominal R, TCR, Rtheta, Ctheta and model ceiling
min/typ/max, source reference/revision and declared uncertainty; typical values
are still used, without confidence propagation or all-corners temperature claims.

Added bounded recent ORIGINAL accepted thermal history, with explicit 65,536
mass-sample memory budget and capacity also limited by the session record size.
Older endpoint records are dropped rather than compressed into synthetic data.
A separate cumulative ledger retains qualified sums, not discarded trajectories.
Query heat includes only entire retained intervals with both endpoints inside the
requested absolute-time window; partial/unretained-start overlaps are counted,
never prorated. Min/max carry actual retained endpoint time witnesses. Queries,
exports and the temperature plot pin one immutable history snapshot. Failed
query requests and trajectory reset clear stale pins/plots.

New native WPF temperature plot draws accepted points only, with first/last/min/
max REAL witnesses per pixel column when dense. Witness x/y coordinates remain
their actual time/temperature; there is no continuous connecting curve, filled
uncertainty band or reconstructed missing trajectory. Explicit °C and absolute
physical-second axes are separate from voltage scope axes. Display padding is
labelled non-uncertainty. UI thermal evidence is collapsed by default and its
expanded content scrolls within a bounded height rather than swallowing the lab.
Wire-selection/right-dock behavior was not changed.

Accepted balance ZIP includes thermal sidecars; separate thermal state/ledger and
pinned history-query ZIP actions are also wired. Snapshot validation pairs time,
owner/primitive inventory, endpoint temperature and history/ledger record counts.
All evidence/record allocations and refusal checks are prepared before the
accepted circuit commit; canceled/rejected/failed candidate updates cannot append
thermal history or cumulative heat. No-thermal runs carry empty state/history,
not a claim that unmodeled diode/source/wire heat equals zero.

Registered TransientThermalEvidenceTests via existing ResistorThermalTests.Run:
constant-power analytic accounting, previous/new-temperature resistance split,
immutable snapshots, pause/cancellation/fault atomicity, bounded old-record loss,
complete-interval queries, archive provenance/readback validation, extreme
short-time scaled arithmetic, sub-ULP temperature rounding and signed ambient
heating/cooling. Tests were WRITTEN ONLY. No build, executable tests, CI,
static_checks.py or Windows interaction performed.

Source-only checks: 20 changed C# files tree-sitter parse clean; XAML XML/unique
names/handler-presence and whitespace checks passed; definite-assignment scan
1,437 C# paths found no out-after-&& hazards. Explicit member_access_problems scan
1,433 non-bin/obj C# sources: 16 repository-wide findings, zero on changed paths
(at that scan; subsequent small model/validation/UI edits were source-inspected
and parsed). Conservative useful-production-added-C# proxy is 1,000 after
excluding tests/docs/XAML/comments/blanks/imports/brace-only lines. This is not
compilation, runtime/numerical/graphics/performance evidence or original-scope
readiness. Owner-run combined validation remains absent.

Post-fc016ac source review: preserved exact declared constant-power equilibrium
explicitly, avoiding drift or a fake analytic storage increment from independently
rounded heating/cooling terms. Added unexecuted fixtures for that equilibrium and
for a finite temperature/storage update with unrepresentable total input/ambient
heat; nullable sums and counters must not become zero. Final explicit member scan
again covered 1,433 non-bin/obj sources with 16 global findings and zero on all
20 changed C# paths from 55be2f8. Parser and definite-assignment source scans also
passed for the follow-up. No executable validation or readiness claim.

## Explicit physical starters and combined owner-check path (source only)

Owner direction: balance the laboratory for combined simple-circuit checks,
not expand the analysis-tool catalog. Added an opt-in Starter circuits dialog;
startup remains empty. Eight baselines use actual supported footprint insertion,
per-pin logical terminal nets, unique five-hole terminal strips, explicit finite
jumpers, PSU/generator tips and two physically loaded scope channels: divider,
RC charge, RL buildup, RLC ring, generic diode limiter, red LED, PSU CC load,
and slow resistor TCR/thermal memory. Original ideal references are explanatory,
not exact loaded-network pass bounds or manufacturer calibration. Nothing runs
on load. Loading requires replacement confirmation and pauses/waits for a worker
boundary; transport settings are explicit but not a new project-schema field.
The original guide/manifest is separate from the editable current project and
is intentionally not inferred after reopen.

Connections action takes a detached document snapshot and reports invalid or
multiply occupied holes, incomplete source pairs, strip/jumper bypasses,
possible source near-shorts, missing scope returns, coupling/disabled-input
pitfalls, shared-common joining and explicit bonds. This is a continuity-only
inspection, never zero-resistance union for solving. It does not collapse DUT
components or implicit earth paths. Source setpoints are not readbacks. A
read-only launch context explains requested/effective clock constraints, minimum
step counts and raw-window limits without creating a plan, solving or advancing.

Check bundle exports editable current-bench.ocslab, static connection findings,
UI transport text/limited last-frame metadata, readable CSV parts/pin holes,
boards, jumpers, instrument settings and attributed parameter inventories, plus
a blank owner-observation form. Original starter guide/wiring is clearly
historical, not a statement that later edits match it. No raw traces, accepted
state checkpoint, receipts, executed pass/fail results or logs are bundled.
Separate existing evidence exporters remain authoritative for their captures.
Archive writing is temporary-file/replace with cleanup on refusal.

Integration fixes: physical scope projects without an explicit legacy probe no
longer gain a hidden extra legacy R/C probe on adoption/recompile/reopen. A
saved explicit legacy probe remains supported. CircuitBuilder and physical/
passive compilation share one ArgumentException/InvalidOperationException
refusal boundary and clear stale electrical/thermal/storage outputs. Scope
Acquire now observes an existing paused/completed trajectory instead of silently
resuming/restarting it or replacing record duration; only explicit Play/reset
controls time transport. Display/front-end edits retain their existing reset
contracts, so a genuine hardware edit can still invalidate the old run.

Registered LabStarterCircuitTests in SelfTestHost: independent document creation,
unique occupancy, supported value/physical/passive compilation paths, project
roundtrip, missing returns, duplicate holes, source near-short findings, bundle
provenance and immutable historical reports. WRITTEN ONLY, NOT EXECUTED.
No build, CI, executable tests, static_checks.py or Windows UI interaction.
This delivery is an owner-check path, not a claim that the whole lab is ready.

Source-only validation for this change set: 10 changed C# files parsed without
syntax errors; XAML XML/unique-name/handler-presence scan found no duplicate
names or missing handlers. Definite-assignment scan covered 1,444 C# paths with
no out-after-short-circuit hazards. Explicit member scan covered 1,440 non-bin/
obj source files, with 16 global findings. Two appear in the now-touched
CircuitLabWindow.Scope.cs at its existing ScopeMeasurements.Text lines (the
scanner confuses the XAML TextBlock name with the Core ScopeMeasurements type);
both accesses are unchanged from HEAD, confirmed against XAML and git show.
No findings on newly added files or new accesses. Conservative new-production
C# line proxy exceeded 1,000 excluding tests/docs/imports/comments/blanks and
brace-only lines; this is a size accounting aid, never validation of behavior.

Post-starter source review found additional cross-workspace leaks: the selected
component/pin/value editor and main plot were not cleared on adoption; the
chosen source net was static across window instances; and saved ProbeLoading
was written but not restored. Adoption now clears old selection/edit/plot state,
uses an instance-owned source target, and restores the named legacy-probe mode
under a suppressed event so opening a project does not run its automatic probe
comparison. Unknown/numeric/case-mismatched mode names are rejected by document
read/write rather than silently selecting a different load. Explicit user mode
changes invalidate the old trajectory/frame. Probe captions now distinguish
absence of a legacy probe from physical scope inputs, which remain loaded under
their own settings. Added unexecuted named-mode roundtrip and invalid-mode
fixtures. Follow-up parser covered the three changed C# files with no syntax
errors; definite-assignment again covered 1,444 paths without findings; whitespace
check clean. Still no build, executable test or UI validation.

## Accepted V/I graphics foundation and global preferences (source only)

Owner asked to continue balanced combined-test development and start electrical
current/voltage animation with a global enable/disable preference. Added a Lab
graphics tab to the main Settings dialog and equivalent Studio/preferences
controls inside Circuit Laboratory. Master switch defaults OFF (legacy configs
remain off); separate motion/static-direction, current and voltage controls and
explicit visual magnitude references persist in application configuration, not
project electrical fields. Main settings OK notifies open labs; Cancel does not
apply these fields. In-lab changes notify open labs and use the existing config
save path. Windows reduced motion uses static directions. Ambient studio
lighting/motion remains independent and cannot turn electrical evidence on.

Electrical frames read original accepted TransientBranchState inventory and its
matching physical endpoint/balance. No renderer solver, wall timer, interpolated
waveform or propagation/electron-velocity claim. Positive current is conventional
A→B (declared pin 1→2), jumper start→end, or instrument terminal→board endpoint.
Warm upward voltage bars mean positive A−B; cyan downward bars mean negative.
Magnitude geometry is compressed by |value|/(reference+|value|). Arrow phase is
accepted-time modulo a declared symbolic period (2.5 scope seconds/div, four
cycles per ten divisions), not source frequency or transported charge. Sparse
publications can alias/strobe; these graphics cannot measure waveform frequency.
Pause/completion freeze endpoints; reset/model edits clear markers. A runtime
fault can publish the explicitly identified last accepted state, never its failed
trial. DC operating-point display clears transient overlays rather than borrowing
an unrelated transient clock. Numerical/plot/physical/playback clocks unchanged.

Nonideal passives now receive compiler-authored terminal ownership bindings.
Their current sums physical primitives at terminal A with scaled diagnostic
arithmetic, excluding the exact zero-current voltage readout. Missing binding
withholds current instead of showing fake zero. Terminal B and A+B residual are
qualified diagnostics, not acceptance tolerances. Initial undetermined storage
current remains nullable. Jumper voltage is its R plus optional series L drop,
excluding endpoint contacts. Instrument arrows/drop bars use actual accepted
finite lead-resistance branches (including disabled-display load/return current),
not source setpoints or fabricated current on ideal wires. Individual strip and
ideal logical-wire currents are deliberately not invented. Bound: 256 targets,
with missing/omitted and zero/unknown/sign inventories explicitly separated.

Scene uses a non-pickable, separately cleared model group, cached actual rendered
jumper/instrument routes and component-axis hover paths. Bounded immutable
arc-length paths preserve original endpoints and reject invalid/collapsed routes;
markers follow routed segments instead of cutting through straight chords.
Visual transforms do not edit contacts, routing, physics or hit identities. Top
selection readout pairs original accepted V/I and signed terminal power with its
orientation/time; wire selection does not force the right dock open. Rendered
mapping/visible-marker/unavailable-geometry counts remain separate.

Added bounded graphics-publication ledger: monotonic original endpoints,
explicit same-endpoint visual remaps, refusal of changed electrical values at the
same time or backwards time without reset, retained receipt drops and qualified
sign changes BETWEEN publications only (not all solver steps or zero crossings).
The graphics ZIP pins an immutable frame before file selection: CSV/JSON/text,
visual mapping/limitations, publication receipts, optional selected-target
readback and actual renderer route endpoints/marker positions/directions when
that same frame is retained. Hidden/reset renderer geometry is explicitly
unavailable rather than reconstructed. Owner-check bundle transport context also
includes graphics preferences and graphics provenance; separate raw scope and
accepted-physics exporters remain distinct.

Registered BenchElectricalVisualTests: signed/unknown/zero quantities, detached
frames, stale-clock rejection, compiler-owned parallel input currents vs zero
readout, missing binding, publication remaps/conflicts/backwards/bounds, routed
arc-length/endpoint immutability, global config roundtrip/repair and export
qualification. All tests WRITTEN ONLY. No build, CI, executable tests,
static_checks.py or Windows UI interaction performed. No graphics-performance,
rendering, numerical accuracy, full lab readiness or combined-owner-pass claim.

Source-only checks at this delivery: 31 changed C# files parsed with zero syntax
errors. Both touched XAML files parsed as XML with no duplicate names or missing
Click/Checked/Unchecked/SelectionChanged handlers. Definite-assignment source
scan covered 1,454 C# paths with no out-after-short-circuit hazards. Explicit
member scan covered 1,450 non-bin/obj sources, 16 global findings; two occur on
existing ScopeMeasurements.Text accesses in the now-touched Scope partial
(XAML TextBlock/type-name collision already documented above), none on new
files or added accesses. Whitespace check clean. Conservative production-added
C# proxy 1,043 excludes tests/docs/imports/comments/blanks/brace-only lines and
moves; not a compilation/runtime or readiness claim. Numeric selection now also
pairs attached instrument leads and avoids retaining a selected part's numbers
when an instrument body is selected. Global OFF/hidden/reset renderer counters
and geometry availability are explicit, not stale successful rendering evidence.

Post-commit source review: geometry export now reads immutable route start/end
properties directly instead of cloning up to 4,096 vertices per target merely
to export two endpoints. Invalid main-settings graphics references select the
Lab graphics tab before focusing the offending field. Three follow-up C# files
parsed without syntax errors and SettingsDialog XAML XML parsed; no execution.

## Accepted DC electrical graphics and owner display diagnostics — 2026-12-06

Extended the same global V/I overlay path to successful original DC operating
points. Capture pairs the original accepted solution with the exact original
compiled elements and diode laws; finite local terminal differences, original
voltage-source/exact-inductor branch currents and compiler-owned passive input
sums are copied into a detached bounded inventory. Capacitors are DC-open;
legacy DC inductors retain the disclosed finite-short convention when there is
no explicit original current row. Malformed solution dimensions, nonfinite
unknowns and incomplete branch-row identities are refused. Supply regulator
active-set internals are not reconstructed from setpoints: equipment leads use
the actual original physical lead resistors. DC graphics remain stationary and
export null/blank acquisition time, phase and symbolic period. They never enter
the transient publication ledger. Original DC residual/iterations and separate
passive A/B terminal-current residual diagnostics are exported without a
conservation/tolerance/thermal-equilibrium claim.

Global OFF can retain a detached DC observation for later preference remapping
without solving again. Reset/edit/invalidation discards it; any new transient
publication supersedes it even while overlays are OFF. No timer or fabricated
waveform was added. New explicit historical display pin is bounded to one frame,
never rendered back or used as physical restart state. Reset epoch identities
prevent comparing coincident t=0 from different trajectories as one endpoint.
Comparison separates exact nullable V/I, orientation, visual references/phase,
acceptance qualifications, display policy and geometry counts. CSV/JSON/text
preserve absent targets versus unknown values versus exact zero. Same-endpoint
numeric mutations are flagged, not interpreted as a tolerance test. Different
epoch differences are descriptive, not an integrated physical interval.

Added per-target renderer reasons for missing routes/footprints and separate
zero/unknown/disabled quantity explanations. The Studio action "Explain missing
/ stationary V/I markers" combines exact electrical inventory, captured policy,
count-consistency bounds and retained renderer diagnostics. ZIP export includes
these artifacts and optional historical pin comparisons. Geometry CSV now leaves
DC phase blank as well as time. Geometry-count equality is explicitly not exact
geometry equality or proof of visible pixels/occlusion. Selection still stays
in the existing top readout and does not open the wire dock.

Registered BenchElectricalCheckpointTests for detached DC capture, static clock
provenance, refusal of failed DC points/transient ledger insertion, exact pin
comparisons, nullable/absent/zero machine exports, policy changes and marker
bounds. Fixtures WRITTEN ONLY. No build, CI, executable tests, static_checks.py,
Windows UI or owner acceptance was run. Source-only parser checked 19 changed/new
C# files; touched XAML parsed with its electrical handlers present. Explicit
member scan had 16 pre-existing global findings, none in the then-changed files;
subsequent small additions were source-inspected. Definite-assignment scan covered
1,464 C# paths without out-after-short-circuit findings. Whitespace diff clean.
Production-added conservative proxy exceeds 1,000 nonblank, noncomment lines,
excluding tests/docs/imports/namespaces/brace-only lines; this is not compilation,
physics accuracy, rendering proof, full-scope balance or a request to owner-test.

## Selected accepted V/I evolution and symbolic-animation cadence — 2026-12-06

Added a bounded 128-publication immutable electrical display history. It is not
raw scope acquisition or all accepted integration steps. Same-time preference
remaps replace the tail without generating a new physical observation. Global
OFF or mapping refusal marks a display interruption; an equal-time re-enable
remap cannot erase the pending gap. Reset/edit/trajectory invalidation discards
the history and explicit cursors. DC remains static with no timed history row.
Each retained record preserves original physical time, coverage/fault labels,
nullable target data and segment identity; evictions are counted, never filled.

The selected component/jumper/explicit instrument lead now has a top-area
expander with live accepted-publication dots on separate signed linear V/I axes.
Horizontal position uses original physical time, not row order. There are no
connecting waveform lines, interpolation, extrapolation or invented initial
samples. Missing/unknown values are crosses, not zero-axis points. A single
publication is centered without inventing a physical span. Retained extrema are
explicitly observed-subset extrema, not continuous-time peaks/RMS/means. Earliest
tied original extrema can be selected as exact cursors; mixed-orientation ranges
refuse automatic extrema cursor selection. Wire selection still does not open
the right dock.

Added marker-cadence diagnostics using the renderer's shared three-arrow count:
identical marker sets repeat every one-third symbolic cycle. Half a marker
spacing or more between observed publications makes apparent motion ambiguous;
identical sets at different physical times do not prove pause or zero current.
Endpoint sign/orientation changes, unknown/zero current, remaps and gaps remain
separate categories. This is symbolic mapping analysis, NOT electrical frequency,
scope Nyquist/bandwidth, current propagation or accuracy certification. Actual
OFF/hidden/current-hidden/reduced-motion policy is separately labelled; cadence
can be hypothetical under stationary policy. Windows ClientAreaAnimation changes
now refresh motion policy without waiting for another window-state/preferences
event, and the static event handler is unsubscribed on close.

Two clicked original dots/crosses pin explicit publication cursors. Finite
endpoint differences and secants use only those original endpoints; signed
V/I deltas are withheld across segment/orientation gaps. Reversed/equal cursors
have no positive physical interval/secant. No crossing-time estimate, integrated
energy/charge, instantaneous derivative or fitted RC/RL law is inferred. Cursor
pairs are immutable and labelled historical if publications later leave the
rolling history. A first cursor evicted before the second click is refused and
repositioned explicitly, never silently interpolated.

Dedicated selected-history ZIP and ordinary graphics ZIP include detached
CSV/JSON/text, dot-only SVG, observed ranges, symbolic cadence, motion policy and
optional original cursor pair. SVG geometry and labels remain in the SVG XML
namespace and all text is escaped. All artifact strings are pinned before the
save dialog. The existing combined owner-check bundle now optionally includes
these presentation observations plus current frame/geometry/old pin context
under electrical-presentation/. Raw scope waveform and physical balance/thermal
exports remain distinct. Combined presentation attachments have safe relative
names, a 64-artifact cap and bounded per-file/total text budget; no logs are read.

Registered BenchElectricalHistoryTests for remaps/gaps/refusals/DC exclusion,
bounds/evictions, unknown-vs-absent-vs-zero, marker alias/reversal/stationary sets,
period remaps, timestamp-spaced signed dot projections, SVG namespace, literal
export provenance, explicit cursor arithmetic/refusals and observed extrema.
Extended starter/bundle fixtures for detached optional presentation attachments,
unsafe path rejection and attachment count cap. All fixtures WRITTEN ONLY.

Source-only review: 16 changed/new C# files parsed with zero syntax errors;
touched XAML XML parsed with unique names and 17 electrical event handlers found
in source. Definite-assignment scan covered 1,474 C# paths with no short-circuit
out hazards. Explicit member scan had 17 global findings: 16 previously recorded
and one inspected parser limitation at the valid params tuple-array declaration
in BenchElectricalHistoryPlot.Element, not an executable result. Whitespace diff
clean. Conservative production-added proxy 1,071 excludes tests/docs/comments,
imports/namespaces/blanks/brace-only lines. No build, CI, executable tests,
static_checks.py, Windows UI/performance verification or combined owner pass was
run. This is continued development, not full laboratory readiness or a request
for the owner to start fragmented phase testing.

## Part-number evidence catalog and linked native-CAD reference views — 2026-12-06

Owner explicitly extended scope to exact ordering-code parts, extracted pin/
schematic information and accurate graphics, while continuing balanced lab and
accepted V/I graphics development. This delivery adds a separate source-qualified
REFERENCE library, NOT manufacturer-validated electrical parts. Do not describe
these new entries as working op-amp/comparator solver models.

New Lab/Parts core provides immutable evidence sources, exact identities, pads,
symbol gates, gate/pin-to-pad connections, lines/circles, bounded strict JSON
loading, exact identity lookup/search, evidence/release review, one shared 2D
WPF/SVG drawing model, explicit source-pad measurement, reference comparisons,
observed source-row offsets, and detached export artifacts. Unknown/duplicate
JSON properties, missing fields, malformed hashes/links, duplicate/absent pins,
ambiguous maps, unsupported rotated lands and nonfinite/unbounded geometry are
refused. Schema v1 deliberately supports one-to-one pad maps and unrotated CAD
lands only. Loading never fetches URLs or installs a SPICE/model binding. Exact
identity lookup does not strip suffixes, normalize case or substitute a family.
All release/placement/primary-manufacturer-verification flags remain false;
physical body height stays null rather than a fabricated zero/extrusion.

Seed references: Microchip Technology MCP6021T-E/OT (SOT23-5), Texas Instruments
LM339PWR (TSSOP-14), based on exact strings and mapping in SparkFun's native
SparkFun-IC-Amplifiers.lbr, pinned commit
2354daeed58cd6bcfcb97f2669765dce8ef2aaf0. Actual retrieved file SHA-256:
5abb860dde8c2ba38951bf24ac06285062da79a27a23a43a7fbee139205d64b6.
These are SECONDARY CAD identity claims, not independently verified manufacturer
ordering records. Gate/pin maps and pad numeric geometry were source/data-scanned
against that pinned native XML, with matching maps/coordinates/extents and no
unsupported native pad rotations. The manifest is embedded explicitly in Core;
its own loaded UTF-8-text digest is distinct from the upstream CAD digest.

The source LM339 pad rows have a 0.05 mm Y offset. It is preserved, called out and
measurable, not snapped to expected symmetry. PCB lands, placement artwork and
documentation lines are not manufacturer body/lead envelopes. Symbol endpoints
retain source location; unspecified pin lead lengths, internal circuits, source
polygons, variable text and documentation rectangles are not fabricated. Native
CAD-derived data/graphics retain SparkFun attribution and CC BY-SA 4.0 notice;
this does not relicense independent project code. See
parts/REFERENCE_CATALOG.md for source identity, adaptation and remaining gates.

Attempts to obtain readable primary datasheets from GitHub mirrors returned LFS
pointers or a stored HTTP error page, not actual PDF contents. A direct TI fetch
also failed. GitHub code search hit a rate limit; regular pinned contents access
worked. No electrical/thermal/frequency ratings were taken from those unavailable
PDFs, or promoted from an unqualified secondary description. Large temporary
mirror archives and reader packages live only under excluded .cache and are NOT
committed or part of the deliverable. Do not repeat those failed PDF reads as if
they yielded manufacturer evidence.

Library UI now opens a read-only exact-number browser with discovery search,
linked pad highlighting in package/schematic views, explicit source A/B pad
measurements and reference-to-reference comparison. It owns no circuit editor or
runtime session. No generic PartTemplate was renamed; existing placement and
wire-selection/top-readout behavior is unchanged. Browsing does not open URLs,
place a part, add connectivity or advance physics. Reference export pins source
receipts, strict roundtrippable JSON, pad CSV, both SVGs, release state, attribution
and optional measurements/comparison before a save dialog. Similar pin count,
package names or same source-file digest never implies interchangeability.

A separate library-evidence inventory distinguishes supported generic stamps
from staged exact-name references and is included in the combined owner-check
bundle alongside the already bounded accepted V/I presentation history. Catalog
failure produces an explicit unavailable artifact rather than a successful empty
inventory or a replacement model. Physical balance/raw scope exports remain
separate. This continues balance/evidence integration, not a full-ready claim.

Registered PartNumberReferenceTests: exact-code lookup versus family search,
source pin maps, false placement/verification flags, missing 3D height, no solver
registration, manifest roundtrip, attribution, strict source/geometry rejection,
SVG namespace/caption, preserved row offset, explicit-pad measurement and
no-interchangeability reference comparison. Fixtures WRITTEN ONLY. Source-only
checks: 16 changed/new C# files parsed without syntax errors; Core project and
window XAML parsed as XML with unique XAML names and new handlers found in source.
Explicit member scan reported 17 already recorded global findings and none in
changed files. Definite-assignment scan covered 1,488 C# paths without detected
out-after-short-circuit hazards. Diff whitespace clean. Conservative new
production-code proxy 1,007 excludes tests/docs/data/imports/namespaces/blanks/
brace-only lines. No build, CI, executable tests, static_checks.py, Windows UI,
physical accuracy or combined owner acceptance was run.

## 2026-12-06 — local native CAD staging and conditioned evidence (source-only)

Continuation after c825233 on arena/53376ff1-projech-ocsfft. No balanced-lab readiness claim; accepted-state V/I animation and existing solver fidelity boundaries are unchanged.

- Added bounded local EAGLE XML library selection/extraction with exact owner-supplied ordering identity/provenance, original-byte SHA-256, explicitly refused unsupported geometry and disclosed preview omissions. External DTDs/URLs are never fetched. Native parsing does not authenticate manufacturer assertions.
- Added conflict-refusing atomic reference catalog merge, staged linked graphic preview, explicit session-only adoption, strict manifest save/reopen and combined bench-bundle session inventory. Embedded library/circuit/solver/settings are not modified. Last eight adoption receipts only, not a complete audit.
- Added strict conditioned electrical/mechanical evidence dossiers: explicit numeric/null limits, unit/conditions/source quotation/locator/document receipt, exact ordering identity linkage, explicit local document-byte matching, literal searches, same-identity revision differences with deltas withheld for changed contexts, text and attributed/reference-linked evidence exchange ZIP. Dossier content is owner-supplied and unverified, not newly extracted/authenticated manufacturer data. No solver binding or automatic persistence.
- Export text and CSV keep unknown limits separate from zero; CSV textual fields are formula-inhibited, literal strings remain in JSON. Local documents and source paths are not bundled. ZIP deliberately carries no document-byte-match receipt; an explicit text report may carry the current limited receipt.
- Authored and registered PartReferenceImportTests for native subset refusal, exact-reference merge, source conflicts, document-byte mismatch, conditioned limits and context-sensitive revision comparison. Fixtures were NOT executed.
- Source inspection only: 15 changed/new C# syntax trees without parser errors; definite-assignment scan 1496 files, no modeled short-circuit out-variable hazards; member scan 17 existing findings, none in changed files; whitespace diff clean. These are not compilation/runtime proof. Added production logical-line proxy 1013 excluding tests, documentation, comments, usings, blank/braces-only lines; not a performance or completion metric.
- No build, CI, executable tests or tools/static_checks.py run. Windows layout/file dialogs, real-file interoperability, failure paths and combined owner execution remain unverified. See docs/lab/parts/LOCAL_REFERENCE_IMPORT.md for workflow/schema/limits.

## 2026-12-06 — explicit pinned V/I observation checks and owner-bundle evidence

Continuation after 120cb95 on arena/53376ff1-projech-ocsfft. Balanced-lab readiness is NOT claimed. No solver physics, source clocks, integration cadence, persistent global graphics preference or exact-number manufacturer verification was changed.

- Added strict declarative per-target V/A observation rules: explicit signed inclusive limits, owner basis, exact terminal orientation, accepted-time interval, minimum original known publications and maximum publication separation. No inferred tolerances or manufacturer limits. Loading rule JSON populates fields only and requires explicit evaluation.
- Added detached bounded original-publication evaluation with three outcomes: observed violation, retained points within user limits, or inconclusive. Exact endpoint absence, unavailable quantities/targets, changed orientation, sparse publication cadence, interrupted segments, pending publication, fault-marked endpoints and eviction remain explicit. A violation does not hide coverage problems. Retained-point success is NOT a continuous waveform/all-solver-step/whole-run/hardware pass.
- Added original-dot/explicit-limit WPF and SVG plots, exact-row selection, first violation/next issue/extremum navigation, overflow-safe display normalization and guarded access to existing live history cursors. Inspection never rewinds physics or changes wire/circuit selection or the right dock.
- Added separate static DC single-point checking. No transient timestamp, symbolic phase, repeated samples, cadence or dynamic-stability claim is fabricated. Unknown current differs from exact zero; transient endpoints cannot be relabeled DC by this checker.
- Added explicit standalone ZIPs/rule save, source-history/context exports, text-entry digests, numeric/null preservation and formula-inhibited observation CSV text. Latest one transient and one static check may be explicitly pinned to the combined owner bundle; immutable historical pins are labelled separately from current bench/transport state. Clearing pins does not delete files or reset the solver/history. Same local trajectory label does not prove same project/source/probe settings.
- Exact-number CAD references and implemented generic solver parts remain separate; this delivery added no newly authenticated manufacturer datasheet/model facts and no new placeable IC. See docs/lab/OBSERVATION_LIMIT_CHECKS.md.
- Authored/registered BenchObservationTests for inclusive bounds, gaps, missing exact endpoints, missing/unknown data, orientation, faults, eviction, strict rule fields/units, original-point exports, and static/transient separation. NOT executed.
- Source-only checks: 14 changed/new C# syntax trees parsed without errors; XAML parsed and both new handlers resolve to one source declaration each; member scan 17 preexisting findings, none in changed files; definite-assignment scan 1508 C# files, no modeled out-after-short-circuit hazards; whitespace diff clean. Added useful production logical-line proxy 1364 excluding tests/docs/comments/usings/blank/braces-only lines. These inspections are NOT compilation or runtime proof.
- No build, CI, executable tests or tools/static_checks.py run. Windows layout, real data interaction, file-system refusal paths and integrated owner acceptance remain unverified.

## 2026-12-06 — scope correction: discrete families and actual placement/geometry

Owner clarified this phase is resistor, capacitor, inductor, diode/LED families with model/ordering-code subchoices and physical/electrical fidelity, not IC reference expansion. Continued after d77e196 on arena/53376ff1-projech-ocsfft. Do not claim the exact-number/datasheet requirement or whole-lab balance is complete.

- Added family → physical technology → parameter review → normal placement flow, with source modules bypassing the discrete picker. Family/filter changes do not silently choose substitutes; parameter editor no longer requires rechoosing the same technology. Diode/LED placement now explicitly reviews editable forward-junction parameters and a core-law numeric DC preview before returning values to the normal transaction.
- Added 13 placeable GENERIC technology profiles: two resistors (wirewound/cement), four capacitors (class-1 disc/polyester/polypropylene/tantalum), two inductors (drum/toroid), three diodes (rectifier/Schottky/glass switching), two LEDs (green/amber). Existing 10 definitions remain. Coefficients and package dimensions are explicitly educational estimates, NOT extracted manufacturer datasheet models. Never call these exact ordering codes or verified physical standards.
- New model-specific R/C/L parasitic defaults actually reach saved PartValue and compiler; explicit ideal still zeroes parasitics. Added direct nominal equivalent impedance preview with explicit open/short and refusal for implicit thermal/nonlinear linearization; no acquisition or circuit/clock mutation. Zener/TVS/avalanche/recovery not falsely advertised as supported.
- Added actual 3D package styles/finish for axial box, film box, bead, drum and toroid; axial/radial lead/insertion rules agree, cement gets no fabricated bands, winding dimensions are bounded. Rounded disc/toroid lead exits now intersect the curved body underside; bead lead-exit width includes its pins. Illustrative turns/colors are not manufacturer magnetic/mechanical facts.
- LED accepted solved-data observation and renderer registration now cover all supported LED definitions, preserve selected lens color and have zero emission at zero display level. Selected electrical inspection adds family-aware terminal-vs-internal and unknown-vs-zero/polarity interpretation. Polarized warnings cover tantalum as well as electrolytic. Persistent global overlays, original accepted V/I sign/time mapping and no-right-dock-on-wire-selection remain unchanged.
- Added bounded local capacitor .lib subset extraction with explicit native choice, source/permission declaration, original-byte digest and UserDefined provenance, no execution/fetch/expression evaluation. Rser/Lser/C1/Rpar topology only. Imported data is staged into passive editor; generic mechanical package is explicitly NOT relabeled as the selected commercial source model. No manufacturer-qualified exact-number placement claim.
- Added optional inner-primary leakage topology to actual PassiveNetwork and persisted schema26, propagated through AC effect/uncertainty clones. Legacy documents retain external shunt semantics; older builds reject newer schema instead of silently moving the shunt. G17 editor fields preserve literal source precision on unchanged values. Saved imported values/provenance need not be re-extracted on reopen.
- Investigated publisher-owned WurthElektronik LTspice/EAGLE source at pinned revisions; local ATG5 source/metadata and licensing reviewed. Limited non-sublicensable/as-is restrictions prevent treating these files as freely redistributable built-in assets. Original source/PDF/CAD cache files were NOT committed; no extracted commercial coefficients were embedded as generic presets. Detailed receipt/digests and remaining per-number datasheet work: docs/lab/DISCRETE_LIBRARY.md.
- Authored/registered DiscreteLibraryTests for family/default identity, explicit generic evidence boundary, source-subset refusals, actual inner-shunt net mapping, schema/provenance roundtrip, nominal/ideal impedance and accepted polarity/zero cues. NOT executed.
- Source-only inspection: 27 changed/new C# syntax trees without parser errors; XAML XML parsed; definite-assignment scan1519 files no modeled short-circuit out hazards; whitespace clean. Production added logical-line proxy1041 excluding tests/docs/comments/usings/blank/braces-only lines. Source scans are NOT compilation/runtime proof. No build, CI, executable tests or tools/static_checks.py run.
- Still outstanding: primary datasheets and source-qualified per-number physical/electrical binding for these four families; complete manufacturer model validity/tolerance envelopes; required reverse/switching diode support; Windows/runtime/integrated owner verification. This checkpoint is not a request that the owner begin testing and not a readiness claim.

## 2026-12-06 — per-instance discrete source binding (source inspection only)

- Added strict owner-asserted per-ordering-number JSON definitions for supported R/C/L/diode/LED models, coupled electrical/mechanical source receipts, numeric coefficients and nominal geometry. No new commercial coefficients/assets bundled and no manufacturer authentication claimed. See DISCRETE_SOURCE_BINDING.md for exact schema/boundaries.
- Added atomic bounded session shelf import/export, family/identity search, local document-byte digest inspection with explicit LFS pointer rejection, explicit owner acknowledgement before selection, and actual placement from the bound value/footprint rather than a catalog-only view. Documents are not fetched/uploaded; original byte checks do not validate authorship or transcription.
- Instance-aware footprint resolution now reaches placement search/overlap, seating validation, assembly moves, body/leads, cable endpoints and accepted V/I glyph paths. Save/load schema27 binds immutable source records and rejects base/ordered-pin substitution even for unseated parts. Legacy documents gain no fabricated source identity.
- Source binding survives edits and analysis snapshots. Edited coefficients/laws are identified as MODIFIED. Added per-parameter numeric comparison, placed identity/receipt audit with CSV export, explicit project-to-session adoption, and owner-bounded nominal analytic impedance sweep. Preview data never drives electrical animation. Selected accepted electrical inspection includes the placed source context without inferring missing terminal/internal values.
- Package preview uses uniform fit-to-panel scale and explicitly says it is not 1:1, avoiding large cement/box silhouette overflow. Full toleranced/marked manufacturer geometry remains outstanding.
- Authored/registered DiscreteSourceTests for strict parsing, source identity, atomic import conflicts, digest/LFS distinction, modified models, impedance endpoints, geometry resolver and save/load pin/base guards. These tests were NOT executed. No builds, CI, executable tests or tools/static_checks.py run.
- This is NOT whole-lab readiness and NOT a request to start owner testing. Primary-datasheet qualification and model/graphic validity per commercial number, broader diode dynamics, independent-clock fidelity and integrated execution acceptance remain open.
- Final source-only scans for this change: 47 changed/new C# files parsed without syntax-error nodes; XAML parsed as XML; definite-assignment source scan covered1532 files with no modeled short-circuit-out hazards; repository member scan17 findings, none in changed files; git diff whitespace check clean. Added production-line proxy1017 excludes self-tests/docs/comments/usings/blanks/braces-only lines and is not runtime/compile evidence.

## 2026-12-06 — compact workbench transport and library presentation / box placement repair

- Owner changed priority: animations are not the current acceptance gate. Top chrome must not consume vertical workbench space; requested capacitor/inductor/diode family/part-number expansion remains a hard outstanding deliverable, not replaced by UI polish.
- Top transport is a fixed48px card with Start/Pause/Stop and Settings. Document actions, clock/time controls, status, selected V/I/history, thermal evidence and scheduled-event panels moved into the scrollable right Runtime settings card. Opening library/properties does not also show this runtime card. Existing event names/control identities retained. No new top expanders or waveform panels.
- Located a concrete source defect matching reported polypropylene film-box graphics failure: Box() freezes its MeshGeometry3D, while OrientedPackageBox() wrote into its Positions. Rotation now operates on a mutable clone; registered app-side regression covers film/cement box profiles at all quarter turns and repeated calls after freezing the previous result. Source diagnosis only, not confirmation of the owner's exact runtime exception.
- Failed graphical publication now rolls back the newly inserted component, source value, physical seats, board mount, placement and its empty private terminal nets, attempts prior-scene restoration, logs both failures and shows a visible message. No successful placement message for an invisible failed mesh. Failed physical search now explains declared pitch, closest aligned board pitch, non-shunting/occupied pairs and caveats rather than a generic no-fit message.
- Replaced raw English prose pane with Persian rich cards, colored evidence/availability badges, searchable property tables, explicit terminal order, geometry, primary bounds, provenance, actual active thermal/storage parameters and missing-rating warnings. Added nominal impedance dots, actual implemented junction-law dots, explicit family-parameter comparison and a topology diagram. Inputs invalidate old previews. All previews explicitly remain outside accepted circuit results/animation. Junction continuation points are colored/exported; existing reverse-validity refusal is honored. No new manufacturer qualification claim.
- New source fixtures registered, not run: DiscretePresentationTests and DiscretePackageGeometryTests. No build, executable tests, CI or tools/static_checks.py. Source scans:18 changed/new C# syntax trees clean, XAML parsed as XML, definite-assignment scan1544 files no modeled short-circuit-out hazard, member scan17 total findings/0 changed-file findings, whitespace clean. Added production-line proxy1007 excludes self-test files/docs/comments/usings/blanks/braces-only lines (not a build/runtime proof).
- IMPORTANT incomplete acceptance: This change does NOT implement all requested new capacitor/inductor families, SMD placement/adapters, coupled/common-mode multiwinding physics, breakdown/recovery/junction-capacitance/photodiode/varactor/PIN models, or the fifty datasheet-qualified sample diode ordering numbers. No part names were registered with fabricated manufacturer coefficients. Do not call the owner's full new library task complete, and do not request integrated owner testing as if that condition were met.

### 2026-12-06: extended educational family/conduction checkpoint

- Added reverse soft-knee, symmetric clamp and explicit optical DC-drive models,
  attributed schema-28 persistence and a right-dock conduction editor.
- Added extended leaded geometries and explicit SMD-on-carrier assemblies, not
  silently leaded bare SMD parts. Added nonlinear storage/ambient defaults for
  selected educational families.
- Added electrical-power sweep/export and fixtures for extended Jacobians,
  symmetry, electrical power partition, optical sign and carrier declarations.
  Fixtures are registered for owner execution, not executed here.
- Source-only inspection: changed C# parsed without tree-sitter syntax errors;
  XAML XML parsed; definite-assignment scanner clean; member scanner had no
  changed-file findings (17 repository-wide). These do not prove compilation,
  visual correctness, persistence round trips or numerical runtime behavior.
- Missing commercial qualification, specialized charge/recovery and multiport
  families are explicitly recorded in DISCRETE_LIBRARY.md. This is not a
  completion/readiness claim.

### Owner-reported 46-failure regression repair (2026-12-06)

Owner run: 9310 passed / 46 failed, Circuit Laboratory subset (91/380 cases;
remaining cases were not executed in that run). No agent executable rerun.

Source-traced repairs:
- Thermal advance and both thermal evidence endpoints used the generic
  BranchCurrent-derived dictionary. Resistors have no MNA branch unknown and
  that helper returns zero. Restore solved V²/R using the live primitive's
  resistance (previous accepted temperature), consistently for advance, state
  and interval evidence. Keep the legacy transient reference unchanged so its
  exact snapshot comparison can still detect regressions. Add an explicit
  initial 10 V / 100 ohm = 1 W endpoint assertion.
- Step-response JSON reflected over an analysis type whose public constructor
  accepts ReadOnlySpan<double>. Use an explicit value projection retaining all
  public analysis properties; no span-bearing analysis constructor enters JSON
  metadata. Add parsed JSON reference/status/endpoint assertions.
- Commercial ordering code MCP6021T-E/OT was incorrectly constructed as a
  ComponentDefinitionId in a reference-catalog fixture. Compare raw reference
  identity against registered definition strings; do not weaken ID grammar.
- Replace an obsolete exact ten-entry palette expectation with assertions that
  each original stable entry remains present. Existing per-entry uniqueness,
  physical footprint and two-terminal model checks remain.
- Package-preview fixture assumed fixed 8000 pixels/metre after fit-to-panel
  rendering replaced that scale. Check finite positive dimensions, preserved
  physical aspect ratio, canvas containment and existing polarity labels.

Validation is source-only: 8 changed C# syntax trees clean; definite-assignment
scan of 1555 files clean; zero changed-file member findings (17 repository-wide);
diff whitespace check clean. The reported runtime failures are NOT declared
resolved/passing until owner execution. No builds, executable tests or CI run.

### Owner follow-up: exponential archive serialization (2026-12-06)

Owner reported 9498 passed / 1 failed in the same 91-case laboratory subset.
The surviving exception moved beyond the repaired step-response archive to
ScopeExponentialExport.Create: ScopeExponentialFit still entered JSON metadata
directly with a public ReadOnlySpan<double> constructor. The previous fix did
not cover this separate exporter.

Replace that solver object with a complete explicit 39-property value projection.
Also project PassiveReference and ResidualStructure: their public constructors
accept ScopeExponentialFit and can pull the same unsupported type into JSON
constructor metadata even though no public fit property is emitted. Preserve
existing JSON property names, enum representation, optional nulls and sidecars;
no fitting law or accepted trajectory changes. Other direct diagnostic objects
in this exporter have internal constructors rather than the affected public
span/fit constructors.

Extend the existing archive fixture to parse available/refused fit exports,
non-null independent passive reference, residual blocks and numeric/null tau.
These tests are authored, not executed by the agent. Source-only checks: both
changed C# trees parse, 1555-file definite-assignment scan clean, zero changed-file
member findings, diff whitespace clean. No build/test/CI run and no passing
runtime result claimed for this fix.

### Reverse depletion and material-family checkpoint (2026-12-06)

Implemented educational varactor reverse Q(V)/C(V)/integrated field energy in the
actual compiler, transient nonlinear companions and solved-bias AC. Typed charge
primitives keep their required law across automatic binding and reject direct
nominal-C AC use. Internal Rs is explicitly zero; external resistance is supported
without misplacing junction capacitance. Terminal overlays/readback include both
conduction and displacement. Schema 29 persists full attributed depletion data
and accepts schema 28 without inventing charge. Junction editors preserve/edit it.

Added constitutive depletion/material views and conditional explicit-bias
impedance preview; all separate preview assumptions from accepted circuit data.
Added aggregate supercap-module/radial-film geometries, biased X7R-like disc and
saturating ferrite-toroid examples. Coil ends reach lead stubs; box normals rotate.

Authored/registered DepletionStorageTests: analytic charge/energy derivatives,
small-state energy, validity refusal, schema round-trip, defaults, solved DC/AC,
fixed/reverse-ramp transient displacement, terminal ownership and material/bias
previews. These are NOT executed here.

Source-only checks: 42 changed/new C# syntax trees clean; XAML XML clean;
1566-file definite-assignment scan clean; 0 changed member findings (17 elsewhere);
diff whitespace clean. No build, executable tests, CI or static_checks.py.
Commercial qualification, independent bare SMD mounting, coupled/common-mode/
multiwinding magnetics, RGB, PIN carrier dynamics and reverse recovery remain
unfinished. This checkpoint is not full-scope completion or runtime readiness.

## RGB continuation checkpoint (2026-12-06; not full-scope completion)

Implemented four-pin common-anode/common-cathode RGB topology through library,
compiler, insertion/rollback, saved-seat validation, schema-30 attributed values,
3D geometry, independent accepted-current display and right-panel configuration.
Added explicit three-color law/load previews, four-terminal incremental stamps,
accepted endpoint CSV and read-only retained-knot reconstruction/export.

Authored/registered RgbLedTests cover branch orientation and open pins, solved
three-resistor DC fixture, scalar fixture residuals, matrix KCL/gauge invariance,
accepted/stale endpoint evidence, strict nested persistence and all-four-pin
occupancy/atomic physical insertion/seat-map roundtrip. They are NOT executed.
Source checks only: changed C# parse trees and XAML XML inspected, no changed
member-model findings (17 elsewhere), definite-assignment scan clean. No build,
CI, executable tests or tools/static_checks.py was run. These checks do not
establish compilation, WPF appearance or runtime correctness.

Still incomplete: coupled/multiwinding/common-mode magnetics, PIN carrier-lifetime
and reverse-recovery physics, manufacturer-qualified coefficients/examples and
full integrated owner acceptance. RGB optical/thermal calibration is not present.
Do not interpret this checkpoint or the production line count as readiness.

## Coupled magnetics continuation (2026-12-06; not full-scope completion)

Added four-pin coupled/common-mode and six-pin three-winding assemblies, shared
positive-definite L matrix, explicit derived DCR branches, BE/TR mutual history
stamps, AC mutual stamps and aggregate shared-field energy integration. Library,
configuration, schema-31 persistence, all-lead insertion/seat validation, body/
coil/dot geometry and accepted electrical readback/export are integrated in
source. Scalar material/bias previews refuse multiwinding substitution.

Added full matrix/imposed-state, isolated RMS load and open/short fixture
previews. Accepted endpoint binding checks actual physical dot/end and private
DCR paths. Single-step evidence refuses publication gaps and law boundaries;
TR endpoint-power defect is explicitly not assumed zero. Per-winding shared
energy allocation is bookkeeping, not independent stored field energy.

MagneticAssemblyTests authored/registered, NOT executed: reciprocal flux/energy,
modal dot reversal, open/short/loaded RMS power, strict persistence, AC cross
stamp, BE/TR accepted dynamics and flux/work identities, total field energy and
complete four/six-lead placement. Existing catalog/scalar-only fixtures updated
to respect the new topology. No build, CI, executable test or static_checks.py.

Remaining original scope: PIN carrier-lifetime/recovery, qualified commercial
examples/coefficients and integrated owner acceptance. Magnetic nonlinear core
loss/saturation/thermal/insulation qualification is NOT supplied by this linear
educational model. A code checkpoint is not readiness or full-scope completion.

Final source-only checkpoint checks: 43 changed/new C# parse trees clean, XAML
XML clean, 1591-file definite-assignment scan clean, 0 changed member findings
(17 elsewhere), and diff whitespace clean. Production added-line proxy excluding
tests/docs/comments/blanks/brace-only/using lines: 1009. These are source
observations, not compilation/runtime proof or full-scope acceptance.

## PN injection-charge continuation — source-only, not whole-library acceptance

- Added explicit PN switching/rectifier diffusion definitions, attributed charge
  law bound to actual temperature-adjusted conduction, intrinsic nonlinear BE
  compilation, AC differential, terminal current composition, schema 32 strict
  persistence and editor preservation/configuration.
- Added physically sized axial glass/moulded finishes and cathode markers using
  existing footprint-based seating/lead endpoints; no fake recovery animation.
- Right-dock PN inspection provides accepted electrical evidence, original-step
  extraction, exactly-one-step charge/work witness, imposed-bias/periodic
  constitutive tables and local derivatives. No top-dock growth.
- Retained transient snapshots carry original accepted-step adjacency metadata;
  sparse/imported/uncertified histories are refused by reverse-charge analysis.
- Registered DiffusionStorageTests: analytic derivatives, temperature binding,
  compiler/terminal integration, persistence, accepted BE extraction and refusal
  paths. Owner must run with the complete combined suite; none executed here.
- Source parsing, XML parsing, member-name inspection and definite-assignment
  scans are source checks only, not a build, test pass, physics benchmark or
  readiness declaration. No CI/build/executable tests/static_checks.py invoked.
- Remaining original scope explicitly includes actual independent PIN lifetime/
  intrinsic-layer behavior and primary-datasheet manufacturer-qualified examples.
  This work is quasi-static PN injection storage, NOT an implementation of that
  missing PIN transport model or a claim that every requested family is ready.

## Independent PIN carrier round — source implementation, not runtime acceptance

- Added `PinCarrierModel/Law/Binding`: independent nonnegative Q, recombination
  lifetime, low-field width/mobility conductivity modulation, explicit seed,
  extraction cutoff, contact resistance, leakage, field/charge/voltage/frequency
  limits and exact electrical carrier energy/passivity decomposition.
- Full coupled Newton residual/Jacobian and line-search stamping; physical PIN
  terminal current cannot use stateless Shockley fallback. Private numerical
  state is compiler-only, with marker-loss/orphan/duplicate checks.
- Physical electrical branch balances exclude numerical state capacitor; mixed
  dissipative storage work separates carrier energy and physical electrical
  dissipation from BE numerical storage defect.
- BE-only transient, lifetime/20 sampling policy, Qscale-independent physical
  charge error control; accepted evidence verifies current compilation and
  physical topology. Carrier history checks original-step adjacency.
- Full state-pole/cross-coupled biased AC and separate imposed-equilibrium
  characteristic. Zero-bias empty-population cusp and unsupported zero-tangent
  circuit AC are refused explicitly. No scalar frozen-Q fallback.
- Dedicated placement/settings editor and right-dock accepted evidence/export;
  ceramic axial body/end seals/cathode mark with unchanged footprint-led seating.
- Schema 33 strict fourteen-coefficient persistence; old schemas preserve their
  old behavior. Registered PinCarrierTests, not executed.
- No builds, CI, executable tests or tools/static_checks.py invoked.
- Full requested library readiness remains unclaimed. Spatial PIN transport,
  high-field/thermal extensions and primary-datasheet manufacturer qualification
  remain outside this implemented low-field lumped contract.

### Primary model-source reinspection (not datasheet qualification)

Inspected the official Würth Elektronik LTspice repository README and pinned
commit `1bee3b805fbf84138e07315c862fed2d44d68b33` via GitHub API. README attributes
maintenance to the manufacturer's EDA team. `sub/WCAP-ATG5.lib` rev22b,
2022-11-18, explicitly identifies `860020272001_22uF` with Rser 1.44057897855 ohm,
Lser 3.319934374e-9 H, C 22e-6 F and inner parallel R 3333333.33333333 ohm.
These are published equivalent-model facts, NOT measured tolerances or a
primary-datasheet mechanical/electrical qualification. `sub/WE-CAIR.lib` rev22a
2022-05-24 uses multiple distributed R/L sections for `1322_744910016_1.65n`;
it cannot honestly be collapsed to one generic L/DCR/C and called equivalent.
No original library files were redistributed, no redistribution permission was
invented, and no generic geometry was relabeled a qualified manufacturer body.
Existing primary-datasheet and license/evidence requirements remain outstanding.

PIN live clock reporting preserves the user's original requested maximum and
lists lifetime/20 as a separate refining constraint. The fixed-coefficient PIN
law has the same explicit numerical temperature envelope as its preview,
173.15 .. 523.15 K; this is not a manufacturer temperature rating. Additional
source fixtures cover unenergized zero-carrier initialization and clock metadata.

Final source refinements: PIN Newton directions preserve nonnegative population
from a nonnegative iterate before line-search backtracking; accepted histories
are never post-clamped. AC checks the matching fixed-Q terminal conductance and
refuses lost/duplicate carrier markers. Effective reverse-cutoff conductance is
disclosed separately from neutral-region G(Q). Source-only checks found no new
member-name findings (17 unchanged findings elsewhere); no runtime inference is
made from that result.

## Literal passive source network continuation — source only

Project schema 34 / source-definition schema 2 retain exact local multi-branch
R/C/L topology, rather than collapsing distributed native networks to a nominal
main L/C/R. Parser, strict JSON, source-byte matching, private compiler expansion,
terminal readback ownership, persistence, logarithmic impedance integration,
structural DC diagnostics, RMS branch-power/storage preview and source-shelf UI
are added. Native internal `0` is private, not implicitly grounded. Physical
package dimensions, seating and the two package pins remain unchanged. Native
attachment zeroes legacy equivalent coefficients and refuses nominal-label edits,
preventing double stamping or silent scaling. No original manufacturer library
files or synthetic qualified ordering codes are shipped.

Source tests are authored/registered only. Full manufacturer primary-datasheet
and mechanical qualification, spatial/high-field PIN effects and whole-library
runtime/visual readiness remain outstanding. No build/tests/CI/static_checks.py.
See DISCRETE_LIBRARY.md's schema-34 section for workflow and explicit limits.
A dedicated right-dock native-passive endpoint inspector now exports original
accepted physical branch observables after current-topology compatibility checks
(time, branch ownership, Ohm law, C/L energy, KCL/KVL and instantaneous power).
It explicitly does not certify original-trajectory law continuity from one
endpoint. Source tests include intended endpoint/refusal fixtures, not executed.
Final source-only checks for this increment: 25 changed C# parse trees clean;
changed XAML parses as XML; member scan has no changed-file findings (17
unchanged findings elsewhere); definite-assignment source scan covers 1625 C#
files with no reported short-circuit-out hazards; git diff --check clean. These
are textual inspections, not compilation, executable-test or runtime evidence.

## Static mechanical field geometry — source-only continuation

Schema 35 adds prescribed tuning to the educational air variable, ceramic
trimmer and ferrite-slug coil. Sector overlap computes C; a uniform effective
series-reluctance path computes L. Shared SI geometry drives rotor/core position,
electrode inventory/gaps, hollow bobbin and actual configured helix turns, without
moving physical pins. Coil DCR is derived from explicit conductor length, bare
area and resistivity, with separate insulation packing. Invalid fitting geometry
and independent nominal/DCR edits are refused. Native source definitions and
legacy fixed-value saves never receive an inferred generic tuning calibration.

Dedicated review/apply editor uses the existing placement/right-dock flow,
static position slider, advanced SI geometry/material/branch settings, conditional
energy/coenergy/effort sweep, design sensitivities and CSV. Accepted electrical
endpoint inspection is distinct from that conditional preview and explicitly
does not certify accepted mechanical force/motion/work or historical-law
continuity. Applying resets the electrical runtime; there is no time-varying
mechanical actuator model or top-transport expansion.

Source fixtures authored/registered, not executed. Primary-datasheet and
manufacturer part-number qualification, remaining advanced semiconductor scope
and whole-library runtime/physical graphics acceptance remain outstanding.
No build, executable tests, CI or tools/static_checks.py. See DISCRETE_LIBRARY.md
for exact equations, geometry assumptions, fixed-temperature DCR and limits.
The family property card now exposes prescribed mechanical position, field-law
inputs and conductor-derived DCR without implying zero manufacturing tolerance.
Final source-only inspection: 32 changed C# parse trees clean; changed XAML parses
as XML; no changed-file member findings (17 unchanged findings elsewhere);
definite-assignment source scan covers 1638 C# files without reported
short-circuit-out hazards; git diff --check clean. Production additions count
1064 excluding tests/docs/comments/blank and brace-only lines. These scans are
not compilation, executable-test, Windows visual or runtime proof.

### Stationary optical collection continuation

Photodiode illumination now owns an explicit area-derived circular aperture and
stationary supplied line spectrum; its derived photocurrent participates in the
existing nonlinear conduction solve, including internal-Rs feedback. A dedicated
placement/right-dock editor stages review, aperture preview, imposed DC map,
stationary intensity response and exports. Optional reverse depletion charge is
mutually constrained against unsupported forward photovoltaic optimization.
Schema 36 keeps strict nested records and preserves legacy imposed-current
semantics. Accepted electrical endpoint reports are separately labeled from
prescribed optical input. Newton acceptance/transient evidence reject fits
that generate more net conduction electrical power than transmitted optical
input; this is not a heat balance or history proof. Electrical AC uses the
illuminated DC tangent with held-fixed light and its explicit ceiling, not an
optical modulation transfer function.

PhotodiodeIlluminationTests is registered as source fixtures only. No build,
executable tests, CI or tools/static_checks.py were run in this continuation.
Manufacturer datasheet/mechanical qualification and runtime graphical validation
remain outstanding; neither this increment nor the earlier geometry increments
make the complete physical library ready or manufacturer calibrated.

### Geometry-owned air / rod / rectangular-toroid winding continuation

Schema 37 introduces WoundInductorModel/Geometry for four explicit educational
single-layer winding definitions. Scene, low-current L and reference DCR share
integer turns, actual winding path, bare/enamel dimensions and core geometry.
Default catalog nominals are aligned; legacy fixed values are not fitted on
load. The staged editor, conditional flux/energy/reference-loss/turn alternatives,
property cards and paused accepted main-storage / copper-branch endpoint reports
are integrated. Geometry input frequency intervals propagate to derived L/DCR;
no declared band is silently broadened. Source-bound equivalents cannot be
replaced. The toroid wraps rounded rectangular core corners, not a core-crossing
ellipse, and drawing paths omit duplicate zero-length samples.

No manufacturer drawing, measured effective permeability, hysteresis/spatial
transport, copper self-heating model, certified frequency/current/power envelope or
full-family completion is established. Existing saturation/ambient laws remain
separate empirical inputs. WoundInductorTests source fixtures are registered,
not run. No build, executable test, CI or tools/static_checks.py was executed.

The four new winding laws also retain explicit conductor alpha and temperature
limits. PassiveNetwork stamps R(Tambient) into the actual copper branch; biased
preview, conditional loss and accepted endpoint use the same resistance while
retaining separate R25 quantities. This is not a solved winding temperature.
Geometry edits and integer alternatives retain existing parameter validity and
frequency limits instead of silently broadening them. Physical air coils refuse
ferromagnetic saturation; explicit legacy conversion reports its removal.
The AC effect report separately ablates conductor ambient-alpha and magnetic
ambient-L dependence; removing series DCR or making all ideal deliberately drops
physical winding ownership, rather than creating inconsistent geometry-owned
zero resistance. Imposed-ambient conductor tests are authored for 25 C and 50 C
accepted endpoint inventories, but remain unexecuted source fixtures.

## 2026-12-06 — physical foil/film continuation (schema 38)

Added six explicit educational/generic PET/PP physical roll configurations:
shared two-foil spiral geometry, package-fit guards and cutaway scene/drawing,
geometry-owned C and uniform one-end charging ESR, conservative RC use ceiling,
strict nested persistence without legacy refitting, review editor with voltage,
AC, integer-design and local-sensitivity CSVs, card integration and selected
right-dock accepted electrical endpoint inspection. Main/ESR currents remain
independent and undetermined main power is unavailable, not fabricated zero.
Family comparison now identifies geometry-owned rows instead of overriding their
primary and falsely claiming a common-nominal physical comparison.

Authored/registered FilmRollTests (geometry, material/RC boundaries, derivatives,
save/load, rejected duplicate/unknown fields, legacy preservation, synthetic
accepted endpoint identity/time/energy/current cases); updated existing default
and comparison expectations. No build, executable tests, CI or static_checks.py.
Source parser/member scans only; no Windows display or solver runtime proof.
See DISCRETE_LIBRARY.md schema38 section for exact approximation boundaries.

This remains a capacity checkpoint, not readiness or all-family completion.
Manufacturer datasheet/mechanical qualification and remaining non-roll family
physical extraction still need work; no new manufacturer-calibrated claim.

Post-checkpoint source review also found that the generic impedance chart caught
argument errors but not explicit model-boundary refusals. It now displays those
refusals instead of allowing an out-of-band roll/winding request to escape the
UI handler. No automatic frequency clamp or fabricated samples were introduced.

Post-checkpoint source review: the flat MLCC stack is now seated on a small
explicit insulating standoff above the existing carrier's actual top plane,
not suspended at an arbitrary positive package height. Added source fixtures for
that rigid-axis/origin relation. No display or executable geometry test run.

Post-checkpoint source review: collector ESR now includes the separate integrated
return-foil arclength as well as the anode foil (same retained metal inputs),
not an anode-only extraction with an unspecified return. Added a source fixture
for that identity. The legacy radial-can picker label/default no longer claims
an independent 10 uF nominal after its new-instance oxide construction owns C.
Existing saved fixed equivalents remain untouched by load/migration.

## Double-layer capacitor source checkpoint

Schema 41 adds matched-reference double-layer construction for coin, cylindrical and two-cell module identities, geometry-owned aggregate C/ESR/internal leakage, complete dual collectors/carbon/separators, internal module series link, review/accept editor, tables/CSV and accepted aggregate endpoint evidence. New defaults do not preserve old arbitrary nominal C; legacy saved equivalents remain explicit until reviewed conversion. New authored fixtures cover series-cell scaling, distinct electrolyte/leakage transport, geometry and interface-energy closure, persistence and synthetic accepted endpoints. They have not been executed. No build, executable tests, CI or static_checks.py run. Full-library manufacturer qualification, nonlinear spatial/high-field/thermal/aging physics and overall release readiness remain unfinished; this is a family checkpoint, not completion of the user's full scope.

## Constructed inductor source checkpoint

Schema 42 retains `series-reluctance-printed-stack-v1` for bobbin, laminated choke, ferrite/composite shielded carriers and nonmagnetic long axial printed-stack carrier. New `ConstructedInductorModel/Geometry` own reference L and rectangular-conductor DCR; solver and biased-AC stamp the explicit bounded ambient conductor law. Independent existing saturation/magnetic ambient laws are preserved for magnetic bodies, not rebranded as local B-H physics. New defaults derive nominal values from construction rather than fitting legacy catalogue labels; saved old fixed equivalents remain unconverted until explicit review. Editor, cutaway scene, drawing/card, current/turn-design reports, conservative conductor frequency guard, conditional linear MMF/energy budget and accepted terminal/storage/copper endpoint are connected. Source fixtures cover physical inventory, reluctance/gap/stacking scaling, bridge insulation, ambient stamping, persistence and synthetic accepted endpoint rejection. They have not been executed. No build, CI, executable tests or tools/static_checks.py run. Still not a completed manufacturer-qualified full library or spatial/thermal/high-field model.

This checkpoint also connects the original generic axial wirewound, radial drum and smaller toroid to the existing complete winding law; drum conductor/termination geometry is vertical with visible flange detail. Default scalar labels now follow retained construction. Older saved equivalents still require reviewed conversion. The old winding editor's shadowed inner `value` local was renamed during source review. No executable verification was performed.

## Expanded family request: inspection/data foundation

New right-dock browser `ExpandedComponentLibraryWindow` exposes 16 independent requested families/220 requirement types, not executable templates. `ExpandedComponentRecords`, strict schema-1 JSON reader/writer, search, validation/extraction inspection, atomic import/export, revision/independent-part comparisons and source inventory are separate from the existing solver/scene. First exact sourced ordering identity is onsemi 2N3904BU (original PDF, pp1/2/6); no typical hFE invented, package dimensions/view and missing model parameters explicitly unqualified. See EXPANDED_COMPONENT_LIBRARY.md. Import cannot enable executable laws or project placement. New family solver/geometry/dynamic adapters remain to implement. Authored source fixtures registered but not run; no build/CI/executable tests/static_checks.py. Existing project schema remains 42; the new external inspection catalog has its own schema 1.

## Switch educational workbench checkpoint (December 2026)

Added independent finite-contact model, deterministic delayed/bouncing actuation plan, nine educational moving package styles, strict portable JSON and connected RC/RL characterization using existing scheduled resistor changes. Circuit Lab right dock opens the workbench. Separate body/pin meshes and actuator transforms, accepted trace, endpoint/receipt verification, dwell/bridge audits, geometry inspection and optional explicit half-step comparison are implemented in source. See `SWITCH_WORKBENCH.md` for equations, semantics and limitations.

This does not register the expanded catalog for placement, provide manufacturer-qualified switches, or finish other requested families. No build, executable test, CI or static_checks.py was run. New self-test fixtures are registered but unexecuted. Source syntax/member scans and XML/diff inspection are not runtime evidence. Conservative useful-production-line count for the new switch files exceeds 2000, excluding tests/docs/comments/blank and brace-only lines.

## Three-terminal semiconductor workbench checkpoint

Added separate educational BJT (NPN/PNP Ebers-Moll with reciprocal transport and diffusion charge), N/P enhancement MOSFET (reversible channel/body diode/constant charge), and independent N-channel IGBT carrier-relaxation macro laws. A bounded connected nonlinear nodal driver reuses DenseLu and stamps analytic current/charge derivatives plus auxiliary transport state. DC initialization, failed-trial isolation, explicit finite-ramp corners, cancellation, declared validity, singularity checking and voltage/state-correction acceptance are implemented in source.

Circuit Lab right dock opens the workbench. Independent educational body/tab/pin geometry, accepted-time readout/trace, strict experiment JSON, loaded DC transfer sweep, local differentials, terminal-power bookkeeping and explicit half-step comparison are included. See SEMICONDUCTOR_WORKBENCH.md. This is not primary project placement, manufacturer-qualified devices, or completion of the other requested families. The onsemi 2N3904BU extraction remains inspection-only and is not promoted to guessed intrinsic model parameters.

No build, executable test, CI or static_checks.py was run. DeviceWorkbenchTests is registered but unexecuted. Source-only syntax/member inspection found no new device findings; XML/diff checks are not runtime proof. New production files exceed 2000 conservative useful lines excluding tests/docs/comments/blank and brace-only lines.


## Transformer construction checkpoint (2026-12-06)

See `TRANSFORMER_CONSTRUCTION_HANDOFF.md` for the actual delivered physical/electrical paths, schema 43, optional nonlinear bridge and outstanding acceptance. New production source: 21 files, 2050 nonblank/noncomment/nonbrace lines before adding existing-file integration edits; tests/docs excluded. Source-only inspection parsed 39 changed/new C# syntax trees with no syntax errors, project XML, and whitespace diff. Member inspection retained 17 pre-existing repository findings, none transformer-related. These are not compilation or runtime results. No build, executable test, CI or `tools/static_checks.py` was run. The overall remaining-family request is not complete.

## Analog-family implementation checkpoint (2026-12-06)

See `ANALOG_FAMILIES_HANDOFF.md` for delivered paths, explicit physical/electrical boundaries and owner-run acceptance. This fresh round adds 19 production files with 2336 nonblank/noncomment/nonbrace lines, excluding tests/docs and existing-file integration changes. Three analog potentiometer definitions are actual catalog/project/solver/editor parts; project schema is now 44 and accepts schema 43 migration. Digital-pot IC, incandescent lamp and general op-amp have separate physical graphics and connected operating workbenches, NOT arbitrary general-project stamping. Existing analysis value-map snapshots preserve retained magnetic and potentiometer models.

Allowed source inspection parsed 50 changed/new C# syntax trees without syntax errors and parsed project/XAML XML; whitespace diff was clean. Member-name inspection reported the same 17 pre-existing repository findings, with no new-family findings. These are source-only observations, not compilation/runtime evidence. `ExpandedAnalogFamilyTests` was authored and registered, NOT executed. No build, executable test, CI or `tools/static_checks.py` ran. All new electrical/package assumptions are UserDefined, not manufacturer-qualified. The full remaining-family program and overall runtime acceptance are still incomplete.

## Coupled relay / thyristor / optocoupler / fuse source checkpoint

See `COUPLED_FAMILIES_HANDOFF.md` for the six-family standalone workbench, physical geometry and coupled-state implementation, strict persistence, inspection/refinement/transition exports, and exact remaining scope. Seventeen fresh production files measured at 2057 useful source lines (excluding tests/docs/launchers). New self-tests are registered but NOT RUN. Source scans are not compilation/runtime proof; no build, CI, executable tests or `tools/static_checks.py` were run. General-project placement/stamping and manufacturer-qualified part numbers are NOT delivered by this workbench. Full requested scope remains open.

## Independent sensor / connector / power / precision-amplifier source checkpoint

See `INSTRUMENTED_FAMILIES_HANDOFF.md` for nine new educational constructions: NTC, platinum RTD, photodiode, Hall voltage sensor, mated multipath connector, linear regulator, synchronous switched buck module, instrumentation amplifier and two-pole high-speed amplifier. Physical package/pin/material records are independent from electrical models; standalone connected fixtures include actual thermal/charge/field/control states and accepted-history graphics. The buck uses actual PWM high/low intervals and L/R/C states, not an averaged duty shortcut.

Nineteen NEW production C# files measured 2301 useful nonblank/noncomment/nonbrace lines, excluding tests/docs/launcher edits. Source-only syntax scan: 22 changed/new C# files, no syntax-error nodes; XAML XML and diff whitespace checks clean. Source member-name scan: 17 historical findings plus one reviewed tuple-params parser false positive, not compiler evidence. New self-tests are authored/registered but NOT RUN. No build, CI, executable tests or `tools/static_checks.py` was run. WPF runtime is unverified.

These examples broaden previously absent family coverage; they do NOT complete all requested subtypes, real-part datasheet/CAD qualification, general-project placement/stamping or broader RLC/material/equipment/routing readiness. Earlier full potentiometer integration versus other standalone families remains unchanged. See the new handoff for exact physics/graphics boundaries and remaining full scope.

## Explicit wired physical assembly — new source checkpoint

See `PHYSICAL_ASSEMBLY_HANDOFF.md`. New immutable pin-to-node assembly document, independent physical placements/materials, strict project persistence, placement/wiring tools, simultaneous nodal/internal-state solver, 3D wired assembly, actual terminal-current/node/state histories, probes and reconstructed KCL/work receipts. Stamps cover the nine instrumented and six coupled educational constructions plus R/C/L/finite-R drivers. In particular, instrumentation RG pins now use an ACTUAL externally wired gain network; earlier fixed fixture loads/supplies/snubber capacitors are not secretly dispatched into the graph.

This is a NEW assembly document/window path, NOT a completed migration into the legacy main project serializer/compiler/instrument graph. Earlier semiconductor/switch/transformer/digital-pot/lamp/general-opamp paths have NOT all been ported to it. Manufacturer PN/CAD qualification and remaining full scope remain open. Visual wire routes are illustrative; they do not certify physical routing/clearance or infer connectivity.

18 fresh production C# files measured at 2085 useful nonblank/noncomment/nonbrace lines, excluding tests/docs/launcher changes. Source-only syntax scan: 21 changed/new C# files, no syntax-error nodes; changed XAML parses as XML; diff whitespace check clean. Source member-name scan retains 18 pre-existing findings, none in assembly files. New self-tests authored/registered, NOT RUN. No build, CI, executable tests, `tools/static_checks.py`, or importing guard runner was executed. No runtime, numerical-accuracy or readiness claim.

## Retained analog shared-node expansion

See [ANALOG_NODE_ASSEMBLY_HANDOFF.md](ANALOG_NODE_ASSEMBLY_HANDOFF.md) for the newly wired bipolar/MOS/IGBT, switch variants, transformer variants, manual/digital pot, filament and general-opamp adapters, independent physical geometry, strict version-two assembly persistence, evidence and interval receipts. This is a source checkpoint; no build/executable tests were run and manufacturer/legacy-project acceptance remains outstanding.

## Main-graph retained physical integration (schema 45)

See [MAIN_PHYSICAL_PROJECT_HANDOFF.md](MAIN_PHYSICAL_PROJECT_HANDOFF.md). Expanded retained packages/laws now have actual main `CircuitGraph` components, ordinary project persistence, normal physical pin picking/wiring, common solver compilation, mapped main-ID probes and accepted scene publication. Existing incompatible legacy/bench/contact state models refuse the whole shared compilation instead of being reduced to nominal values. No build/executable tests were run; manufacturer and full mixed-legacy/equipment acceptance remain open.

## Main physical operations and incremental normal transport

See [MAIN_PHYSICAL_OPERATION_HANDOFF.md](MAIN_PHYSICAL_OPERATION_HANDOFF.md). Normal Start now advances retained shared physical equations in worker slices, preserving accepted state across Pause and identifying incomplete prefixes. New operating controls, explicit digital-source programs, harness/net/group operations and physical endpoint ledgers change the actual retained main project. All-terminal KCL/work and union-clock refinement/exposure tools retain their explicit measurement representation. Tests authored/registered but not run; full manufacturer, bench/contact and mixed-legacy acceptance is still outstanding.
