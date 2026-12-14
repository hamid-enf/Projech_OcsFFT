# Independent motor / external drive source handoff

Date: 2026-12-06. Baseline: `5d806a0`. Source-only implementation, NOT a build,
solver, rendering, test, hardware, manufacturer or regression qualification result.

## Actual graph behavior authored

- Independent educational motor two-terminal R(T)/L/brush/back-EMF equation,
  reciprocal SI electromagnetic torque, separate rotor/load inertia and drag,
  shaft source torque, torsion spring/compliant conservative stops, thermal state.
- Four coupled accepted backward-Euler equations; magnetic, kinetic and spring
  method defects remain distinct from copper/brush/bearing heat. External load
  friction heat does not enter the motor winding thermal reservoir.
- Six explicit finite-source/DC-link experiments: direct motoring, initially
  spinning generation, spring return, bridge reversal, external PWM and shaft
  torque step. Bridge gates drive four independent actual finite switches with
  four independent recirculation rectifiers; the driver is not the power path.
- Complete attributed motor/body/load and drive-design JSON, nested analog
  format five, exact inventories and duplicate-field refusal; atomic actual
  coefficient/body/source edits, graph-session undo/redo and source timelines.
- Maximum motor step participates in session budgeting and hybrid clock bounds.
  Construction audit includes independent reconstructed motor work residuals.

## Graphics / workflow

Fixed housing/endcaps/magnets/brushes/terminals are separate from rotating
rotor/coils/commutator/shaft/load disk. Actual retained angle/temperature drive
pose/tint; explicit initialization is used in previews. No wall-clock fake motion,
forced speed, geometry-derived flux/inertia, or manufacturer CAD claim.

Physical assembly workbench exposes motor recipes, designer, actual motor/load/
body editor, and retained motor inspector. Actual MAIN retained analysis exposes
the motor inspector. Generic functional graph editor can open the actual motor
editor. Catalog family enumeration includes the independent motor construction.

Inspector selects retained endpoints and plots actual state/power/heat/energy
histories, with actual trace extrema and represented speed-reversal brackets.
It exports selected report CSV and exposes interval/history/whole-drive work,
all-node KCL, signed regeneration, source absorption, actual bridge overlap and
recirculation, support, independent body-fit dimensions, construction inventory,
and same-graph retained refinement. Initial power/current receipts stay absent.

Separate analyses are labelled: explicit differential Thevenin local complex
response/sweep, frozen coefficient derivative probes, bounded coefficient
sensitivity, local time scales and hypothetical dynamometer torque-speed slices.
None forces MAIN state or silently reduces a switched bridge to an averaged loop.

## Checks and authored coverage

No build, CI, executable self-test, solver run, application launch, rendering
check or `tools/static_checks.py` execution was performed. Owner-only execution
instruction remains in force. Grammar/XML/member scans do not prove compilation.

`BrushMotorTests.Run` and `BrushMotorTests.RetainedTrajectory` are registered
**NotRun**. Coverage authored for exact interchange, model/load/body independence,
reciprocity-related identities, edits/undo/redo, actual power path inventories,
unsupported input refusal, retained field/shaft/thermal work, initial receipt
absence, state/power traces and same-graph smaller-step comparison. Their presence
is not a pass result and cannot justify replacing previously validated models.

## Remaining acceptance gaps

All commercial motor, linear/switching/general IC manufacturer qualifications
remain unresolved. No new original manufacturer datasheet revision/date/page/
table/condition min/typ/max, lifecycle verification, CAD or executable vendor
adapter identity was established. Unknown stays Unknown. Existing nine evidence
exports were not replaced by motor educational diagnostics.

This motor is constant-flux/constant-L, rigid common shaft, smooth friction and
lumped motor temperature. It has no position-dependent commutation ripple,
saturation, iron-loss calibration, static friction/stick-slip, impact restitution,
gearbox/compliant multi-body load, irreversible damage, brush wear or noise.
Drawn coil/bar counts do not imply those physics. Supply absorption is a reversible
mathematical source, not actual bench-supply sink/safety qualification. Driver CS
is explicitly grounded; no current sensing/current-limit guarantee is made.
Same-leg overlap is represented finite-path exposure, not hardware shoot-through
safety. Offline isolation/HV/creepage and completion of all requested regulator,
converter and general-IC families are NOT established by this round.

## Final source-only checkpoint

- 48 changed/new C# files: tree-sitter grammar scan found no syntax-error nodes.
- 69 project/XAML/props/targets XML files parsed as well formed.
- Member heuristic scanned 1454 C# files in the selected Lab/App Views/SelfTest
  source inventory. Two changed-file findings were manually inspected: existing
  tuple-`params` declaration in `AssemblyAnalogJson.Values` and tuple-return
  `Window()` declaration in the motor inspector. These are heuristic parser
  limitations, not an executed compiler result or a general absence-of-errors claim.
- `git diff --check` clean.
- Conservative added production C# count against `5d806a0`: **3008**. This excludes
  SelfTest, documents, blank/comment/preprocessor lines, bare brace lines and
  unchanged baseline lines. No earlier-round lines are credited again.
- Both motor test registrations remain **NotRun**. No runtime/visual/physics
  validation result exists for this new implementation.
