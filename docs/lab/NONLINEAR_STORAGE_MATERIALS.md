# Conserved nonlinear dielectric and magnetic storage — schema 24

> Follow-up: `BIASED_AC_DIODE_INTEGRATION.md` supersedes the diode+material AC
> refusal and source-amplitude statements below. Diode terminal tangents now share
> material DC bias; explicit independent complex AC excitations are available.
> Legacy AC actually used 1 V on every voltage source, NOT configured amplitudes.
> The material tangent now validates nominal value limits before differentiating,
> rather than applying nominal limits to the derived differential value.


Large integration continuation, 2026-12-06, after 14ff9ea. This is a substantial
material/solver/editor/analysis integration, not a declaration of overall completion,
30% measured progress, manufacturer validation or an accuracy percentage. The owner
continues to defer all executable testing until the requested delivery is complete.

## Implemented scope

- Reversible voltage-dependent capacitor charge and current-dependent inductor flux.
- Actual nonlinear backward-Euler companions, nested with diode Newton and PSU CV/CC
  candidate/protection solves, retaining accepted histories across pause/resume.
- Integrated field-energy accounting, accepted-state validity refusal, initial DC
  current/charge bias, final-state differential value/Q/flux/energy readbacks.
- Explicit small-signal AC material tangents at the configured-source DC operating
  point, including the selected-part coefficient ablation report.
- Attributed optional curve parameters, passive editor + numerical curve preview,
  current-state text in shared transport, schema persistence and legacy compatibility.
- Repair of the preceding batch API's >1024-step call to a <=1024-step session method.

## 1. Constitutive law: differential value is NOT stored quantity / state

`NonlinearStorageModel` is one deliberately named, symmetric, reversible example:

    x = V (capacitor), or I (inductor)
    X0 = C(Tambient, zero bias), or L(Tambient, zero current)
    k = positive knee voltage/current
    f = residual differential fraction
    Xdiff(x) = X0 * [f + (1-f)/(1+(x/k)^2)]
    S(x) = X0 * [f*x + (1-f)*k*atan(x/k)]

For a capacitor S=Q in coulombs and dQ/dV=Cdiff. For an inductor S=flux linkage
in Wb-turn and dFlux/dI=Ldiff. It would be WRONG to store Cdiff(V)*V or Ldiff(I)*I.
The model changes the actual main storage element, behind configured ESR/lead L/DCR;
other parallel/absorption/loss branches retain their existing independent models.

Actual stored field energy is the reversible work integral:

    W(x) = integral[0..x] z*dS(z)
         = X0/2 * [f*x^2 + (1-f)*k^2*log(1+(x/k)^2)]

This is neither half Xdiff(x)*x^2 nor magnetic co-energy. The logarithm uses a
cancellation-safe small-state expansion. Charge/flux is odd, energy is even, and
positive differential storage makes this curve monotone. It has no hysteretic state.

Curve parameters retain ParameterSpec provenance and min/typ/max, and participate
in PartValue quality attribution. Actual runs use TYPICAL parameters. Curve coefficient
uncertainty is NOT Monte Carlo sampled or propagated into a nonlinear output interval.
AC primitive min/max retain nominal-only bounds scaled at the typical curve/bias;
they are NOT full uncertainty bounds for the nonlinear curve coefficients.

## 2. Validity and defaults

The curve is optional and DISABLED for new/generic parts unless explicitly selected.
The editor's suggested fields (C: knee 2 V, floor .2, max 20 V; L: knee .05 A,
floor .2, max .5 A) are illustrative form values, NOT calibrated technology defaults.
An unchanged loaded coefficient keeps its attribution; an entered one is UserDefined.
A generic technology label never proves this curve fits a particular ceramic/core.

Supported numeric range: 0.0001 <= floor <= 1; knee <= declared maximum absolute
state <= 100*knee; maximum <= 1e6 V/A. All attributed coefficient bounds must be
finite, ordered and positive. These are mathematical/numerical support limits, not
part voltage/current/power ratings. Accepted |internal capacitor voltage| or |winding
current| outside the declared maximum is refused, not clipped. This is NOT simulated
breakdown, burning, damage or protection of a real component.

The optional ambient C/L temperature model first adjusts X0. Curve knee/floor/state
limits do not gain hidden temperature laws. C/L self-heating is still absent. Explicit
coefficient frequency bands are intersected with the primary's band for AC and checked
against generator carrier/noise and PSU noise knot rates at shared launch. A time-domain
step has no declared finite spectral band. These checks are NOT proof that nonlinear
harmonics fit a band, or that numerical time resolution is adequate for a sharp curve.

## 3. Conserved backward-Euler companions

At an accepted old state xo and trial new state x:

    capacitor current = [Q(Vnew)-Q(Vold)] / h
    inductor voltage  = [Flux(Inew)-Flux(Iold)] / h

Each outer iteration linearizes these equations using the differential value, solves
the existing circuit (including diode Newton), checks the actual constitutive residual,
and updates guesses. The current/voltage tolerance scales with the device's own natural
charge/flux scale; a tiny capacitor must not disappear under a fixed global ampere
absolute tolerance. Guess movement is bounded by eight knee units per outer iteration.
There are at most 80 outer iterations. Non-convergence/refused LU/nonfinite answers
stop the run explicitly; there is no fallback to a linear nominal model.

Only BACKWARD EULER is implemented for this nonlinear storage. Trapezoidal requests
with bindings are refused. There is no adaptive integration or guaranteed local error
bound. Conservation of the DISCRETIZED charge/flux equations is not a claim of exact
continuous-time waveforms; reduce step and compare when executable acceptance begins.

Every PSU active-set trial uses the SAME OLD accepted charge/flux history. Material
state bounds are enforced only AFTER the actual regulator/protection state is selected:
a rejected high-voltage CV trial must not abort a valid low-voltage CC solution. Diodes
are solved with each tangent, not dropped or treated as a separate decorative waveform.
An active-state work estimate includes the 80-iteration factor. This dense-solve budget
is a conservative heuristic, not a wall-clock guarantee (inner diode iterations also
have cost). Cancellation is polled between outer iterations/accepted steps, not inside
each diode factorization. No clock-only or storage-only advance is allowed.

The session computes/validates field energy before committing voltages, currents,
thermal updates, queued OFF commands, regulator state, time and record. Failure or
cancellation keeps the previous accepted state. The energy ledger now uses the field
integral for nonlinear elements. Source/resistor work remains its existing numerical
quadrature; backward-Euler numerical dissipation and quadrature error mean the energy
imbalance is NOT a claim of exact energy closure or a calibrated power audit.

## 4. DC initialization and local AC analysis

Nonlinear inductors need their actual DC winding current to initialize flux and energy.
`AssembleDcWithInductorBranches` explicitly stamps zero-voltage inductor branch unknowns
for material-bias solves. This avoids estimating winding current from subtracting two
nearly equal high-common-mode node voltages. The old public AssembleDc API and its
finite-short convention remain unchanged for legacy callers. The general branch-current
helper also recovers the disclosed finite-short current for legacy DC initialization
instead of inventing zero current for every inductor.

Exact ideal-inductor loops may have indeterminate currents and can now be refused in
the explicit material-bias mode. Add physically meaningful winding/lead resistance or
remove an ambiguous ideal loop; no hidden gmin/reference or arbitrary current is added.

Initial DC must satisfy declared material bounds before an initial sample/readback/field
energy is published. DC Q/flux is precharged/prebiased equilibrium, not a switch-on
experiment. A changed ambient/model still starts a new trajectory rather than warming
an old history under different coefficients.

`NonlinearStorageSolver.Linearize` first solves the configured-source DC operating point,
then uses Cdiff(Vdc)/Ldiff(Idc) for local phasor AC. UI single-point/sweep analyses use
these tangents. The selected-part effect report re-biases EACH counterfactual, and can
ablate nonlinear storage while preserving temperature/parasitics; all-ideal removes
both nonlinear and temperature models on that selected part.

IMPORTANT: this laboratory's source fields specify both DC operating value and phasor
amplitude; there are no separate DC-bias/AC-amplitude controls in this package. Displayed
phasor voltages are scaled infinitesimal tangents, NOT a finite-amplitude prediction
when excursions significantly change C/L. They do not produce harmonics. Use the
shared nonlinear transient for actual large-signal excursions. UI nonlinear-material
AC with diodes is refused: this path does not implement diode small-signal bias
linearization. Nonlinear materials WITH diodes work in the shared transient kernel.
A raw low-level AcAnalysis/TransientSolver caller must explicitly use the linearization
or bindings; the element list alone cannot carry a hidden constitutive law.

## 5. UI, readbacks and persistence

The passive editor offers C/L-only nonlinear storage, knee/floor/maximum fields, and a
numerical preview of differential ratios/energy at nominal 25 C. Ideal mode disables
it; resistors cannot accidentally attach a C/L curve. The preview is not a measured
material curve or a scope acquisition. Runtime/DC readbacks identify the selected
component's state, differential value, charge/flux and field energy. Final transient
snapshots include immutable NonlinearStorageReadback objects; full historical material
state arrays are not recorded. Scope still observes actual terminal voltages through
its existing receiver/loading pipeline.

Schema 24 saves an optional `nonlinearStorage` object with attributed knee, residual
fraction and maximum. Schema 23 and earlier load without inventing curves. Existing
thermal, temperature, routing, jumper and instrument settings remain independent.

The bounded batch acquisition now advances sessions in chunks of at most 1024 steps.
Previously the larger integrated batch path could request up to 20,000 in one call,
conflicting with the session's public per-call budget. A dedicated >1024 regression
was added. This repair was identified by SOURCE inspection, not a reproduced run.

## 6. Verification status and boundaries

Four registered suites are ADDED, NOT EXECUTED:

- NonlinearStorageModelTests: differential/storage/energy identities, symmetry,
  small-state limit, input refusal, quality attribution, persistence/legacy behaviour.
- NonlinearStorageCompanionTests: independently imposed V/I and analytic Q/flux,
  tiny-capacitor tolerance, temperature + DC-biased C/L AC transfer and actual ablation.
- NonlinearStorageTransientTests: signed RC/RL trajectories compared with independent
  bisection of implicit conservation equations, linear-floor limit, field energy,
  pause/resume, invalid-state atomicity, cancelled work and real biased inductor start.
- NonlinearStorageBenchTests: rejected CV vs accepted CC material limits, coupled
  diode/charge KCL, high-common-mode winding-current bias and 4096-step bounded batch.

Only source member/definite-assignment scans, changed-file C# syntax parsing, XAML
XML/name/handler inspection and diff whitespace checks are performed. NO build, CI,
static_checks.py, executable tests, WPF interaction, visual or performance proof.

Still NOT implemented: measured dielectric/core fits, remanence/hysteresis/minor loops,
nonlinear core/dielectric loss, field coupling, magnetic domains, aging, breakdown,
C/L self-heating, adaptive error control, independent DC/AC source controls, full
nonlinear uncertainty propagation, global dominance/omission coverage, manufacturer
calibration, actual PCB copper/vias/layers/DRC and final Windows/runtime acceptance.
Overall delivery remains open, and no 99.99% or other global accuracy claim is made.
