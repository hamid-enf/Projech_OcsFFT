# Joint diode/material small-signal AC and independent source phasors

Continuation after fe2dbb7; implemented by source edits, NOT executed or compiled.
Schema remains 24. This package closes the previous UI refusal for diode + material
AC and the older silent omission of diodes in ordinary AC. It does not complete
all semiconductor dynamics or provide manufacturer-calibrated frequency response.

## A single DC point, two kinds of derivative

`BiasedAcCircuit.Create` takes the already-compiled passive network and diode list.
It solves one configured-source DC point with the existing Newton/charge-flux bias
path. Nonlinear C/L derivatives and diode terminal derivatives use that SAME point.

- Capacitor: Cdiff = dQ/dV at internal capacitor bias.
- Inductor: Ldiff = dFlux/dI at actual winding bias current.
- Diode: gd = dIterminal/dVterminal using DiodeModel.Current's analytic derivative.
  For finite series resistance this is gj/(1+Rs*gj), not gj alone and not 1/Rs.
- The AC diode is a resistance 1/gd. Its DC current and affine Newton intercept are
  NOT AC excitations. gd=0 is an open; no gmin is invented. Nonfinite reciprocal
  resistance is refused rather than clipped. An exact zero tangent with declared
  coefficient frequency limits is explicitly unsupported/refused, not silently
  stripped of validity metadata.

The diode readbacks contain component ID, actual DC terminal voltage/current, and
terminal conductance. The existing diode model's conservative reverse-bias validity
check is applied to the internal junction voltage before tangent publication. Its
current cutoff is -5*nVt; this inherited model-domain limit is NOT a physical claim
that real pn junctions avalanche at that voltage. The current implementation's
high-forward-voltage exponential continuation also remains in force; the tangent
is the derivative of that IMPLEMENTED law, not proof of high-injection accuracy.

Diode parameter value validity and explicit frequency-window intersections are
preserved. Primitive and diode owners must be unique; undeclared diode terminals
are refused before reading node voltages (missing must never alias reference).
No components/source fields are rewritten. Ordinary LINEAR circuits without
material bindings/diodes do not undergo an unnecessary DC solve: an AC-coupled
capacitive divider can have a valid phasor response and an indeterminate DC node.

A previous material-tangent defect was also corrected: nominal C/L value validity
is checked on the original value, NOT copied as a limit on the derived differential
value. A valid voltage-degraded differential C may of course fall below the declared
nominal-capacitance interval. Frequency validity still follows the tangent.

## DC values and independent AC phasors

The previous notes saying source fields also specified phasor amplitudes were
incorrect. Source inspection shows legacy AcAnalysis drove EVERY voltage source
with 1 V, independently of its configured DC value. This package documents that
legacy behaviour explicitly and adds a non-ambiguous alternative without silently
changing old callers:

- null excitation map: historical 1 V on every voltage source; current-source AC
  still explicitly refused (the old path cannot guess a current-source amplitude).
- explicit map: independent peak complex V/A per source; all unlisted sources
  have ZERO AC (voltage source becomes short, current source becomes open).
- explicit empty map: zero AC on all sources, NOT a request for legacy defaults.
- DC configured source values continue to set operating bias, never AC amplitudes.
- positive current phasor flows NetA to NetB; RHS subtracts at A, adds at B.
- Cartesian complex sources support superposition; polar helper accepts finite
  nonnegative magnitude and finite degree phase. Entries naming no actual source
  are errors rather than silently ignored typos.

Voltage source series resistance is now present in the AC branch equation. The
old AC assembler omitted this resistance despite using it at DC. Thus legacy
results with finite source resistance intentionally change to include the drop;
legacy unit-drive amplitudes remain unchanged. No calibrated output bandwidth or
source control loop is inferred.

Single-point and logarithmic sweep use the same excitation map. Sweep accepts
2..20001 finite-range points, computes logarithmic interpolation without the
fstop/fstart overflow shortcut, and retains exact endpoint frequencies. Nonfinite
solutions, undeclared measured terminals and declared-but-unstamped measured nodes
are refused rather than published as zero. An AC response is in VOLTS for the
specified drive; it is only a per-volt transfer for an appropriate unit-drive case.

## UI and counterfactual integration

The existing Circuit Analysis panel now offers an AC source-ID field, a button to
use the selected independent source, peak magnitude (V/A), and phase in degrees.
Blank ID retains historical all-voltage 1 V mode. A nonblank ID drives only that
source; its configured DC value remains independent. These fields are SESSION-ONLY
analysis controls, not persisted project fields. No schema/default migration is
claimed. Reports disclose this distinction and list actual diode DC tangents.

Single frequency and sweep both include the diode tangents. Previously ordinary
AC could omit diodes, while material+diode AC was refused; both paths now share
the common bias transformation. Realistic probe loads remain in the bias circuit
and in the AC network. Generator-tip AC and dynamic PSU AC refusals remain: their
time-domain modulation/regulator states do not become an invented phasor model.

Selected-passive AC effect reports accept diodes and the same explicit excitation
map. Every ablation compiles its own passive topology and RE-SOLVES the DC diode/
material point before AC. Removing leakage can change diode bias and Cdiff; reusing
baseline gd/Cdiff would be wrong. Read-only copies are used by the background UI
work; an obsolete runtime epoch still suppresses publication. The existing dense
work estimate now includes a diode-bias iteration allowance (heuristic, not a
wall-clock bound). Rows remain coupled counterfactual sensitivities, NOT additive
error contributions or uncertainty/calibration percentages.

## Source-discovered correction to the prior package

NonlinearStorageSolver accessed `NewtonResult.Residual`, which does not exist;
the actual API is `FinalResidual`. Corrected for the coupled transient path as
well. The earlier member/syntax scans did not detect it. This is a concrete reason
those scans must never be described as successful compilation. No executable
failure/recovery is claimed here because no build or test was run.

## Added verification specifications (registered, NOT executed)

- BiasedAcDiodeTests: forward/mild reverse bias with/without Rs, independently
  bisected DC solutions and numerical DC-response derivatives, shared nonlinear
  C+diode complex transfer, nominal validity vs differential C, frequency validity,
  duplicate/missing terminals and unsupported reverse-bias refusal.
- AcExcitationTests: complex multi-source superposition, suppressed unlisted/empty
  drives, current sign/quadrature, source impedance, linear capacitive divider with
  no defined DC voltage, sweep/single equality, exact endpoints, invalid source IDs,
  nonfinite inputs and unconnected measured-net refusal.
- BiasedAcEffectTests: removing dielectric leakage re-biases diode and Cdiff;
  independent analytic post-ablation response, zero-drive undefined percentages,
  preservation of original model and configured source bias.

Only source member/definite-assignment scans, changed-file C# syntax parsing, XAML
XML/name/event-reference inspection and whitespace checks are permitted/performed.
No build, CI, static_checks.py, self-test execution, WPF interaction or performance
validation is performed, and the owner is not asked to test intermediate increments.

## Remaining limits

No diode junction/depletion/diffusion capacitance, transit time, charge storage,
reverse recovery, avalanche or self-heating. gd-only diode AC is a quasi-static
local approximation without an inferred high-frequency validity guarantee. No
large-signal diode/material harmonic response, hysteresis or calibrated material
fits are claimed by phasor analysis. No phase-noise/source impedance-vs-frequency
model, dynamic regulator AC model, nonlinear uncertainty propagation, persistent
AC analysis presets or final Windows acceptance. The full requested laboratory,
physical coverage and routing/graphics acceptance remain open; no arbitrary overall
30% or accuracy/completion percentage is attached to this package.


## Whole-circuit audit follow-up

See `CIRCUIT_AC_AUDIT.md`: all configured passive ablations, joint primary endpoint
samples and actual output Johnson-noise transfer are integrated. Legacy null
excitation now permits exact-zero current/readout sources as zero AC; nonzero
current sources still require an explicit map. This fixes compiler readout
compatibility and supersedes the blanket current-source refusal above.
