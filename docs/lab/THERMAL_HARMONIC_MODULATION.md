# Harmonic thermal response with quasi-static electrical readback

## Scope: what has changed and what has NOT

Earlier operating/noise maps freeze temperatures during ordinary electrical AC.
This separate workflow solves small harmonic external HEAT perturbations of the
accepted common thermal state, including C, heat conduction, explicit surface
loss derivatives and electrical DC heating feedback. Fresh common electrical DC
trials give dVdc/dT, dIdc/dT and dPdc/dT, which project temperature modulation to
measured voltage and thermal-owner terminal readbacks.

It is NOT full electrical/thermal AC: electrical capacitors/inductors/diode charge
are not evolved at modulation frequency. User must justify that electrical DC
settling is fast relative to thermal modulation. No automatic calibrated cutoff
or frequency validity is inferred. No independent electrical source modulation,
thermal fluctuation noise, nonlinear harmonic distortion or spatial thermal PDE.
Ordinary AC/noise analyses remain unchanged and separately qualified.

Source implementation only. ThermalModulationTests written/registered NOT run.
No agent build, CI, executable tests or tools/static_checks.py. Existing owner
2806/0 laboratory section checkpoint does NOT cover recent operating/noise maps
or this package. Full master suite, numerical execution and WPF review remain open.

## Equations and conventions

From accepted MixedThermalLinearization:

    A = diag(C)^-1 * (dPdc/dT - diag(1/theta) - L - diag(dQsurface/dT))
    K = -diag(C)*A
    M(f) = K + j*2*pi*f*diag(C)
    Z(f) = inverse(M(f))
    deltaT = Z(f)*external_heat_peak_phasors
    deltaVmeasured = (dVdc/dT)*deltaT

Convention Re{phasor*exp(+j*2*pi*f*t)}, PEAK amplitudes. A passive single RC
thermal pole has negative phase. A normalized unit watt is a susceptibility basis,
not a recommended finite experiment. Explicit configured heat phasors determine
amplitude/bounds checks. Multiple input phases superpose as complex values, not
magnitudes. Positive/negative incremental heat does NOT automatically supply a
positive DC heater offset. User must justify a heater offset or active cooling;
none is silently added to the equilibrium.

Zero Hz allowed only as a single static point. Complex zero-Hz RHS is algebraic
basis normalization, not a two-phase DC waveform. Static response is compared to
the independent existing static stiffness inverse when available. Periodic phase
reconstruction refuses zero Hz; +/-magnitude excursion envelope at zero is a
conservative algebraic check, not a claimed static oscillation.

## Physical mapping and derivative audit

Mixed equilibrium must be residual-accepted. Power derivative h/h2 agreement must
pass. All fixed zero-theta thermal owners are removed as states, retain deltaT=0
and no heat storage; signed sink heat absorbs induced electrical power/conduction.
A harmonic drive must name a dynamic owner, not a fixed/absent node.

Observable trial schedule reuses exactly the local derivative step and central/
forward/backward scheme at the same common equilibrium. Baseline fresh DC must
reproduce accepted powers/voltages/currents. Each h/h2 trial solves ALL electrical
coupling with fresh diode temperature and resistor resistance; nonlinear storage
shares DC bias. Repeated dP/dT must reproduce the local power Jacobian before
projecting measured voltage and owner voltage/current/power slopes.

Observable h/h2 rule is |full-half| <= absolute + .01*max(|full|,|half|), using
1e-9 V/K, 1e-12 A/K and 1e-9 W/K respectively. These are numerical audit heuristics,
not derivative-error bounds. Failure refuses the complete report. No relaxed
material/diode validity or vcrit continuation introduced.

Capacities: configured resistor C, explicit per-diode C with basis; positive
finite required, including declaration for fixed diodes although not states.
Conduction and analytic surface outward derivatives are included. No rendered
geometry inference, temperature-dependent C/G/h/emissivity or manufacturer
calibration claim. Added surface losses still require avoiding double-counting
in effective theta.

## Solve and heat ledgers

Bounded 1..16 dynamic states within 2..16 configured mixed nodes. Solve complex
system as a doubled real matrix with row-equation scaling, reusing one DenseLu
factorization per frequency for all unit heat columns and actual complex drive.
Check every solution against ORIGINAL unscaled complex equation, relative residual
<=1e-8. Singular/near-singular factors refuse, no invented damping/gmin.

Per-node complex incremental ledger:

    electrical_deltaP + external_heat =
        j*omega*C*deltaT + theta_heat + surface_heat + conduction_out + fixed_sink_heat

Internal conduction cancels globally. Heat storage rate is NOT average dissipated
power. Reconstructed electrical power is first-order DC power derivative, NOT the
product of reconstructed V and I including spurious second-order terms. Full
per-node, global and unit-column superposition closures are checked.

Default decay policy requires every computed A Gershgorin upper edge <-1e-9/s.
This is sufficient for the computed local matrix only. Failure of this sufficient
test does NOT prove instability. Explicit 'formal' policy permits algebraic
responses without computed attracting-state qualification; derivative/residual
checks still mandatory. Neither policy proves physical/global nonlinear stability.

## Excursions, ports and diagnostics

Report flags every predicted |deltaT| above explicit user peak budget and each
base +/- peak interval outside existing node bounds. Bounds include the existing
resistor ambient-minimum restriction. Flags are NOT clipped away, nor silently
converted to pass. Even passing both checks is not nonlinear accuracy proof.
Readback labels flag extrapolations; no temperatures applied to project/scene.

Every observed/driven state thermal impedance retained. Unit-heat voltage ports
are dVdc/dT*Z, in V/W. Recombining actual drives must reproduce temperatures and
measured output. Unit port phases have an INDEPENDENT K/W numerical floor, distinct
from actual-drive Kelvin phase floor. Missing phases break unwrap segments.
Unwrap assumes <pi phase change between samples; secant delay -deltaPhase/(2*pi*
deltaF) is a sampled thermal-port descriptor, not electrical group delay or causal
heat propagation time. No continuous peak/phase certification.

Computed complex infinity norms provide ||M||inf*||Z||inf condition diagnostic,
not rigorous forward-error bound. Also retain relative distance from static
inverse, ||j*omega*C*Z-I||inf inertial-asymptote diagnostic and reciprocity mismatch.
None is forced to zero at arbitrary frequency. Electrical feedback can break
reciprocal symmetry; mismatch is not automatically a defect or passivity verdict.
Sampled maxima are not continuous resonant peaks.

Phase readbacks project exact linear sinusoids at uniform angles, reporting actual
baseline+increment temperatures, V/I/P, stored energy increment C*deltaT, heat-rate
terms, bounds and passive-dissipation flags. They are NOT an independently time-
integrated nonlinear transient. WPF plot uses 64 phase samples; CSV uses 16, no
duplicate 360-degree endpoint in data. Unit labels and hover expose real values.
Zero-Hz response has no phase plot. Existing nonlinear pulse trajectory remains
separate, with its own quasi-static electrical and integration limitations.

## Request grammar and lifecycle

Required singleton rows, invariant SI:

    band|0.01|100|33
    excursion|0.01|1e-12
    portfloor|1e-12
    decay|required
    basis|Assume electrically quasi-static, infinitesimal external heat modulation
    heat|r1|1e-6|0|Explicit peak heater perturbation assumption

Examples are NOT defaults or calibrated experiments. 'heat' repeated <=16, unique
owners; complex real/imaginary peak components each <=1e6 W. Combine same-owner
drives explicitly. 'decay|formal' requires explicit choice. Request band <=257
positive log points; one zero-Hz static point supported. Explicit peak budget
(0,100] K, actual phase floor [0,budget] K; port floor [0,1e12] K/W. Basis required.
Unknown/duplicate fields, nonfinite values, collapsed frequencies and lossy pipe/
newline request encoding refuse. <=32768 chars, <=64 lines; load <=128 KiB.

Existing thermal specification/links/surface/capacity/step fields reused. Shared
worker uses snapshot/busy/cancellation/epoch and thermal export. Request edits
invalidate pending/current result. Full text/CSV include original capacities,
derivative trial ledgers, accepted equilibrium and physical bases. Dedicated
request load/save and read-only result viewer; already-open windows are historical
snapshots, not live project/instrument state. No schema change (24).

Whole initial equilibrium/local/observable/harmonic dense schedule <=2e8, including
four harmonic factorization schedules for response and initial report replays;
conservative electrical order includes diode expansion allowance. Retained unit
impedance cells <=65536. Work is an estimate, not elapsed CPU guarantee. Later
explicit viewer/export actions replay validation separately. All-or-nothing on
model/range/electrical/derivative/singularity/cancellation failure.

## Registered coverage and remaining original scope

Tests NOT run: analytic single RC thermal susceptibility including contact to fixed
sink plus explicit convection, phase and sink heat, static inverse, superposition,
computed condition, phase reconstruction, request/CSV safety, excursion violation
flags, loaded-divider analytic dVdc/dT and complex voltage projection, independent
2x2 complex inverse/reciprocity, malformed bands/duplicate drives/policies, fixed
sink drive refusal, cancellation, original-state immutability, retained-data
corruption detection. Source syntax/member/assignment and XAML checks are not build.

Full electrical/thermal AC, calibrated semiconductor charge/recovery/avalanche,
material/equipment models, spatial physics, remaining graphics/routing acceptance
and master tests remain open. No total-completion or percentage-realism claim.
