# Integrated materials, instruments, measurements and effect reporting

Implementation continuation: 2026-12-06. Schema 23, following commit 1702e0f.

The owner asked to stop returning after tiny changes and to work in substantially
larger batches, with the next report based on roughly 30% of the expanded request.
This package crosses four substantive implementation tracks below, rather than
counting commits or lines as progress. There is no agreed weighted denominator for
the entire open-ended laboratory request, so it does NOT certify that the laboratory
is now 30% complete, physically validated, or ready for final owner testing. No
intermediate owner test is requested. Build/CI/runtime testing remains deferred.

## 1. Material-aware physical hole jumpers

`JumperConductorModel` adds an optional uniform round conductor to the existing
explicit jumper resistance. All electrical parameters retain their provenance:

    Rtotal(T) = Radditional + rho25 * [1 + alpha*(Tambient-25 C)] * cutLength / area
    area = pi * metalDiameter^2 / 4

The existing Resistance field is the full fixed R with no conductor model, or an
additional fixed R (for joints/etc.) with the model enabled. Board contacts are
always separate physical elements. The temperature law is bounded to -50..150 C
and must stay positive over that interval for all coefficient endpoints. Geometry,
rho and alpha uncertainty bounds propagate as independent interval bounds, not a
statistical tolerance result. The primitive is marked Estimated if any contributing
input is Estimated; original parameter records are retained in the document.

The user specifies the CUT METAL length and diameter. They are NOT guessed from
rendered cable bends, automatic routing, insulation radius, colour or material name.
This avoids a camera/routing/rebuild operation silently changing electrical physics.
Changing boards also does not stretch an assumed conductor. Copper/aluminium buttons
load explicitly estimated bulk resistivity/coefficient examples at 25 C; alloy,
purity, oxide contacts and stranded-wire construction are not manufacturer calibrated.
Entering custom values creates UserDefined, not verified, coefficients.

An explicit total series inductance is stamped as a real L in series with the wire R,
with a private generated node, preserving actual transient inductor history. Rebuilds
prune that node if the feature is disabled. Role/colour never infer ground. Supported
input limits (100 m length, 1 um..20 mm diameter, 0..1 H) are numeric/model limits, not
proof that a lumped wire is suitable at every frequency. No skin/proximity effect,
mutual L, distributed C, self-heating or transmission-line model is added.

Schema 23 persists the optional conductor and all attributed coefficients. Schema 22
and earlier stay fixed-R unless explicitly configured. Workspace clones preserve the
immutable conductor model. The inspector applies models to selected/future jumpers.

## 2. Unified mixed-instrument launch and live generator OFF

`BenchTransientPlan` is the shared preparation path for paced workbench Play,
`GeneratorNetwork.Run`, and driven scope acquisition. It snapshots source settings,
supply, elements, graph and bindings, validates source bandwidth/noise and receiver
sampling, checks dense/active-set work and actual history budgets, then starts the
same `TransientSession` kernel. Planning itself performs no electrical solve.

The older generator batch path no longer refuses connected PSU tips or bypasses the
PSU regulator by calling an unrelated transient runner. Generator + quasi-static PSU
CV/CC, protection, Cout, diodes and supplied resistor-thermal bindings share accepted
steps. Optional thermal bindings can also be supplied to the Core generator/scope
wrappers. Batch acquisition refuses truncated full records rather than quietly
returning a small tail. Paced Play keeps a bounded ring and is CPU limited without
skipping steps. Source/scope guards cannot be bypassed by choosing another Run button.

Scope launch rejects an integration step too coarse for its receiver bandwidth/noise
before costly initialization. The visible frame must fit the validated ring capacity;
Play increases its requested ring up to 20,001 samples when necessary, but still
respects the two-million-element-sample bound. Acquire requests two display windows
to give a trigger room for pre/post data. Source-free static Core scope acquisitions
remain labelled DC snapshots. A time-varying noisy PSU now selects the real transient
path even without an enabled generator.

Generator ALL OFF while Running/Paused queues an atomic command for the next accepted
step, analogous to PSU ALL OFF. At that step the active source becomes the disclosed
1 Mohm OFF leakage; output C, explicit bonds and other circuit C/L histories remain.
Pause/cancellation do not commit the command or advance time. The session owns its
settings snapshot. The in-scene generator ON/OFF labels update without rebuilding
cables, and its mathematical preview becomes flat when OFF is accepted. It is not a
measured output-voltage display. Live ON/arbitrary source reconfiguration, generator
output stage slew/bandwidth dynamics and PSU internal control loops remain absent.

## 3. Captured-frame cursors, window measurements and data export

Scope frames now retain immutable acquisition-time channel/acquisition settings and,
for actual transient frames, the absolute trigger/display-origin time. An AUTO
frame without an edge retains Triggered=false; its origin is only a display anchor. Subsequent autoscale/front-
panel edits cannot replace those export metadata. Externally constructed frames can
omit metadata, which is disclosed rather than filled from unrelated current settings.
Chronology is validated before measurement/export.

Numerical cursor A/B controls use seconds relative to trigger and interpolate the
captured receiver samples. They report endpoint V, signed delta t/V, reciprocal
absolute interval and secant slope. A reciprocal cursor interval is NOT automatically
a measured signal frequency. Out-of-record cursors and absent channels are refused;
coincident cursors give a point result and undefined reciprocal/slope.

The cursor window reports min/max/Vpp, time-weighted mean/RMS/AC RMS and integral V*s
using exact integrals of piecewise-linear captured samples, including clipped
endpoints and irregular sample intervals. This is a measurement convention for the
sampled record, NOT analogue reconstruction beyond its bandwidth. Headline existing
trace statistics remain sample-weighted and are not mislabeled as these window
statistics. The integral is over ascending time even if cursor order is reversed.
AC RMS is integrated about the mean rather than subtracting large DC second moments.

Export writes one ZIP with `waveform.csv`, `measurements.csv`, and `metadata.json`.
CSV numbers are invariant-culture round-trip values. All captured channels are sorted,
with relative and (when known) absolute simulation time. Static snapshots do not
invent absolute transient timestamps. Metadata declares simulated/unvalidated data,
settings, receiver semantics and measurement limits. Undefined/nonfinite scalar CSV
results are blank. No unsaved editor fields replace acquired settings. This is not a
hardware recording or complete circuit reproduction archive: no netlist is embedded.
The UI writes a temporary sibling archive and replaces the target only after the ZIP
has closed; failure cleans the temporary file rather than truncating an old capture.
Cursor positions are session-only numerical controls, not saved/draggable chart handles.

## 4. Actual single-part AC effect report

`PassiveEffectAnalysis` compiles/solves the configured baseline, then re-solves with
one active coefficient removed at a time on the selected nonideal R/C/L component.
The report includes complex voltage difference, relative complex difference, signed
magnitude change and wrapped phase change, ranked by complex difference. Dielectric
absorption R/C are removed together. An all-ideal comparison disables all model
coefficients on ONLY that selected component. An ambient C/L coefficient can also be
ablated. Near-zero baseline gives undefined relative/phase metrics, not a fake accuracy.
Variant compilation/solve failures remain explicit rows, never replaced with zero.

The UI snapshots the unexpanded netlist/values before dispatching bounded solves off
the UI thread. Document changes invalidate the pending report. It refuses attached
bench sources for phasor analysis using existing AC rules, and refuses diode networks
because no nonlinear small-signal bias linearization is implemented by this report.
Other linear probe/board/wire models remain in the network, held fixed. Their effects
are not individually ranked. The report never mutates the document.

This is an INDICATIVE COUNTERFACTUAL SENSITIVITY report, not additive physical error
contributions, Monte Carlo uncertainty, global omission coverage, measurement
validation or an overall accuracy percentage. It does not satisfy the full global
per-phenomenon dominance doctrine in PHYSICS_COMPLETENESS.md. Tolerance distributions,
nonlinear bias/core models, thermal evolution and manufacturer calibration remain open.

## Verification and remaining delivery boundary

Added and registered, NOT executed:

- `JumperConductorTests`: analytic bulk R(T), real contact+wire RL AC/transient response,
  no hidden ground, node cleanup, clone/persistence/legacy behaviour, invalid inputs.
- `BenchTransientPlanTests`: independently calculated coupled PSU/generator resistor
  network, batch vs pause/resume accepted steps, non-mutating settings/readbacks,
  live generator OFF charge retention/cancelled command, launch sampling/history guards.
- `ScopeCaptureMeasurementTests`: analytic irregular ramp/flat integrals, reversed and
  coincident cursors, absent/out-of-range refusal, immutable metadata, invariant CSV,
  simulated metadata and static timestamp honesty.
- `PassiveEffectAnalysisTests`: analytic leaky RC baseline/counterfactual complex
  difference, document immutability, atomic DA removal, undefined zero-baseline ratios.

Source member and definite-assignment scans, changed C# syntax parsing, XAML XML/name/
handler inspection and diff whitespace checks are source-only evidence. NO build,
CI, static_checks.py, executable self-tests or WPF visual/runtime test was run.

Full nonlinear dielectric/magnetic material laws, calibrated device/instrument models,
continuous warm receiver filtering, arbitrary live instrument parameter changes,
full board/wire distributed electromagnetics, complete global dominance reporting,
actual PCB copper/vias/layers/DRC, undo/redo interaction and visual/performance acceptance
remain outside this package. No overall completion or accuracy percentage is claimed.


## Nonlinear material integration follow-up

The next material integration adds reversible conserved nonlinear Q/flux storage with diode/PSU coupling, DC-biased local AC and re-biased effect reports. It also fixes this batch path to call Advance in chunks <=1024 rather than passing a full >1024 record in one call. Earlier claims that the batch was complete were implementation/source status, not executable verification. See `NONLINEAR_STORAGE_MATERIALS.md` for exact semantics and unexecuted-test status.
