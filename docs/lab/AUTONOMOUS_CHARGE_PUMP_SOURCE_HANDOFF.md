# Autonomous switched-capacitor IC / actual external field source handoff

Date: 2026-12-06. Baseline: `cc2b6df`. This is an additive **source-only** round.
No build, application launch, CI, executable test, solver run, visual verification
or `tools/static_checks.py` execution was performed. Owner-only execution remains
in force. Source checks are not a compiler, runtime, physics or hardware verdict.

## Scope actually authored

An independent educational autonomous charge-pump family now exists alongside
linear regulators and externally clocked discrete switching stages. Existing
externally clocked charge-pump recipes were not relabelled as autonomous ICs.
No commercial LM2662/LTC3260 profile is invented.

The actual six-pin IC has VDD/VSS/EN/CP/CN/OUT and four finite bilateral internal
paths. CP/CN need a real separately connected external flying capacitor; actual
input/output reservoirs, ESR, passive load and finite supply are graph components.
Inverting and doubling have different internal path maps. Output is never an ideal
prescribed voltage, forced charge, nominal ratio, hidden servo or extra source.
Off-state paths retain leakage and independent pin storage. Bias, switch and
leakage heat enter junction storage and an independently prescribed ambient path.
Backward-Euler pin storage defects are kept distinct from physical heat.

Actual accepted supply and EN hysteresis, UVLO, all-off startup delay, autonomous
charge/gap/transfer/gap schedule, thermal shutdown/restart and clock origins are
part of retained hybrid state. Declared clock boundaries participate in shared
interval selection. Support-current refusal is NOT a current-limit mechanism.
Threshold crossings remain accepted-endpoint sampled, not exact analog events.

Eight external experiments per topology are authored: cold start, EN cycling,
brownout/recovery, actual resistor load step, precharged output, hot restart,
finite-source input ramp and an independently prescribed ambient chamber pulse.
The source-ramp experiment explicitly starts its input field at zero; the source
EMF ramp never forces the actual input reservoir voltage. Ambient-pulse energy is
explicit environmental input, not relabelled internally generated switch heat.
Hot restart explicitly selects a smaller assumed thermal capacity so that the
finite retained observation window can include cooling; no hardware claim follows.

## Actual shared-energy cascades

Two/three independent autonomous ICs can be installed as shared-energy ladders.
Doubling connects downstream VDD to upstream OUT with common return. Inverting
connects downstream VDD to global reference and VSS to upstream negative OUT;
thresholds and internal paths remain relative to that actual floating local VSS.
Only the first power source remains. Every EN uses a real resistor to its local
VDD. No interstage buffer, multiplied ideal source, hidden regulator or power
source is inserted. Each IC has its own clock/thermal state and independent
external flying/input/output fields; source/load dynamics follow actual wiring.

Cascade recipe import retains two/three complete attributed stage records and
finite EN tie evidence. Downstream initial fields must explicitly be zero before
node merging; arbitrary precharge belongs in the actual graph editor. Distinct
retained initial voltages on a merged node are refused. These are educational
ladders, not isolated/offline modules, efficiency promises or manufacturer circuits.

## Independent fixed graphics and editing

Fixed body, named educational lead inventory, anchor/endpoint/radius, body/lead
material descriptions and placement are separate from electrical coefficients.
Cutaway shows explanatory stationary die paths highlighted only by actual accepted
phase and junction tint. No physical metal moves, carrier animation is fabricated,
or manufacturer die/CAD/numbered-pin certification is implied. Initial previews
have no energized interval phase receipt. Package endpoint spacing review is NOT
full lead collision, creepage, dielectric clearance or PCB tolerance certification.

Designer, actual IC/package editor, cascade designer and retained inspector are
connected to the physical assembly workbench. MAIN retained analysis exposes the
inspector. The actual generic graph editor can open an independent pump editor.
Stable searchable educational inverting/doubling IDs are added to the existing
physical variant library; catalog appearance does not constitute commercial proof.

Strict complete model/recipe/cascade JSON and nested analog format six retain all
attributed scalar inventories. Recipe assumptions are explicitly distinct from
arbitrary actual graph edits: exporting recipe JSON never pretends to serialize
rewired/source-edited graph state. Complete actual graph export is separate.
Atomic edits preserve real connectivity/pose; graph-session undo/redo is retained.

The standalone physical assembly window now uses right-side recipe/wiring/
placement/tool/probe tabs instead of accumulating horizontal analysis buttons and
multiline editing rows above/below the workspace. Transport and status have fixed
height. No wire selection auto-opens a dock. Layout/render behavior is untested.

## Actual retained receipts versus separate diagnostics

- Independent internal path/current, pin-storage, thermal and terminal-work
  reconstruction; shared audit and whole-network energy adapter integration.
- External flying/output C*dV versus actual I*dt; explicit ESR heat, field change
  and BE defect; strict selected serial junctions reject extra branch incidences.
- All-six-pin signed/absolute charge, RMS current and relative terminal work;
  total-work gauge comparison keeps floating returns distinct from global ground.
- Startup/UVLO/EN/thermal decision and oscillator boundary/nonoverlap reviews.
- Actual cycle grouping follows retained autonomous origins, including restarts;
  interrupted/partial cycles remain separate from complete ones. Complete cycle
  endpoint windows can be selected without interpolated work boundaries.
- Explicit signed output threshold arrival brackets measure accepted startup
  without inserting a target into the equations. Already-precharged initial
  fields and repeated ripple crossings are disclosed, not called cold startup.
- Actual traces, endpoint extrema, physical snapshots, support witnesses and
  shared-energy network histories with explicit local-versus-absolute voltages.
- Prior owner-generated SAME-graph smaller-step comparison, with autonomous
  phase-origin shifts explicitly disclosed, not hidden by interpolation.
- Separate frozen-phase whole-network complex response supports pump paths,
  pin C and thermal derivatives. It is NOT an averaged pump transfer, oscillator
  sideband calculation, phase perturbation, startup solution or stability proof.
- Independent bounded central voltage/temperature path derivative probes are
  separate from MAIN and do not mutate its graph or launch a new trajectory.

## Tests authored, never executed here

`ChargePumpTests.Construction` and `ChargePumpTests.RetainedTrajectory` are registered
**NotRun**. Authored coverage includes complete interchange, independent path/body
inventory, source-free actual OUT, immutable graph edits/undo/redo, two/three-stage
real node sharing with exactly one power source, hybrid decisions, accepted charge/
work/thermal reconstruction, declared clock boundaries and retained refinement.
No previously validated model is replaced or newly qualified by these declarations.

## Remaining acceptance limits

Manufacturer qualification remains Unknown. No original manufacturer datasheet
revision/date/page/table/conditions/min/typ/max, lifecycle status, commercial CAD or
executable vendor model adapter identity was verified in this round. Existing nine
IC evidence exports are not replaced by educational pump reports.

No transistor oscillator, supply-frequency drift, gate-charge switching physics,
body diode/ESD/input-clamp/backpower model, saturation, irreversible damage,
statistical tolerance, dielectric material calibration or actual supply sink
capability is implied. Package geometry never determines electrical parameters.

This round does **not** establish completion of every requested linear regulator,
inductive converter, general IC family, original RLC/material qualification,
manufacturer model, offline HV/isolation/creepage requirement, or runtime/render
acceptance. Educational mathematical operation is not manufacturer validation.

## Source-only checkpoint

- Tree-sitter scanned 56 changed/new C# files without syntax-error nodes.
- 69 project/XAML/props/targets XML files parsed as well formed.
- Member heuristic scanned 1488 files in Lab/App Lab/App Views/SelfTest. Two
  changed-file findings were manually inspected: existing tuple-`params`
  declaration in `AssemblyAnalogJson.Values`, and tuple-return `Window()` in
  the pump inspector. They are heuristic limitations, not compiler results.
- `git diff --check` clean. Tests above remain **NotRun**.
- The conservative added nonblank/noncomment/nonbrace production C# count versus
  `cc2b6df` is recorded at the final commit checkpoint; tests/docs/generated files
  and baseline lines do not count. No previous-round motor lines count again.

Final conservative count: **3124 new production C# lines** versus `cc2b6df`.
The counter also compared removed/added production lines after whitespace
normalization to exclude identical moved/reformatted replacements: zero such
matches were credited. This count excludes SelfTest, documents, comments, blank
lines, bare braces and preprocessor-only lines. No generated artifacts are added.
