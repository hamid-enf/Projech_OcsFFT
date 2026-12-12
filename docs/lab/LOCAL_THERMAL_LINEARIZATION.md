# Local electrothermal feedback and dynamic linearization

## Scope

A separate opt-in mixed-mode action now examines local dynamics only AFTER fresh
common resistor/diode equilibrium passes every actual thermal residual. It includes
configured explicit constant-G links and recomputes electrical power under local
temperature perturbations. It is NOT a full electrical/thermal transient solver,
global nonlinear stability proof or real-device/manufacturer certificate.

Every diode requires explicit positive heat capacity and basis. Core accepts
owner-bound 1e-12..1e12 J/K; UI accepts bounded multiline text:

    diodeOwner|capacity_J_per_K|explicit basis

No physical capacity defaults are invented. Request syntax is invariant SI,
<=64 owners, <=256 lines, <=128 Ki characters, strict three fields; duplicates,
nonfinite/zero capacity, empty basis and unmatched owner reject. Comment/empty
lines are allowed. Canonical formatter refuses lossy owner encodings/pipes/newlines.
Resistor heat capacities and their provenance come from configured thermal models.
Zero-theta diode sinks are held at their fixed ambient and removed from dynamic
coordinates; a supplied capacity is retained in the request ledger but unused for
that fixed boundary. At least one finite-theta resistor remains in mixed mode.

## Actual solves and finite differences

A complete baseline solve must reproduce accepted equilibrium powers to relative
1e-8. For each active thermal coordinate, perturb only that temperature and solve
ALL shared electrical biases again, applying original-nominal resistor TCR and
generic diode Is(T) together. Other temperatures remain fixed. Diode voltage
validity/vcrit continuation and all existing electrical/model guards remain.

Requested h is 1e-6..1 K (default numerical h=.001 K). Use central h and h/2 when
both explicit temperature margins permit; otherwise report a one-sided in-range
scheme, shortening h if necessary. No available interval or numerically indistinct
step refuses. Retain every actual offset, all observed node powers and electrical
residual. Fine h/2 derivative enters the local matrix. Each entry must agree with
h within 1e-9 W/K + .01*max(abs(coarse),abs(fine)); disagreement makes classification
INCONCLUSIVE. This is a transparent numerical audit heuristic, not an error bound.
One-sided derivatives near validity boundaries do not establish a two-sided
physical neighborhood.

## Matrix and interpretation

For active finite-theta coordinates:

    A = diag(1/C) * [dP/dT - diag(1/theta) - Lconduction]
    d(deltaT)/dt = A*deltaT

Capacity divides each ROW, not each column. Link diagonals retain conductance into
fixed-temperature sinks even though those sinks have no dynamic coordinate. This
assumes quasi-static electrical response: electrical modes are fast compared to
thermal modes. There is no coupled electrical/thermal eigenproblem here.

With derivative audit met, all Gershgorin upper bounds <-1e-9 1/s give a SUFFICIENT
local decay condition for the COMPUTED matrix. Failure is not instability. Positive
trace >1e-9 1/s implies at least one positive-real-part computed eigenvalue; all
other cases are INCONCLUSIVE. No eigenvalue solver, time response or fitted decay
constant is fabricated. Finite differences and uncertain coefficients mean even
a sufficient matrix condition is not physical model validation.

An independently residual-checked dense inverse of local heat stiffness
K=-diag(C)*A provides incremental static thermal susceptibility dT/dPexternal in
K/W. Unit external watt is normalization only, not a finite nonlinear heat-load
prediction. Singular/nonfinite/inaccurate inverse is marked unavailable without
fabricating a zero susceptibility. An inverse exists for unstable systems too;
its existence does NOT certify stability.

## Bounds, lifecycle and audit

At most 16 total configured mixed thermal nodes. Preflight includes maximum
mixed-equilibrium iterations, baseline and up to four derivative solves per node
under one 2e8 dense/bias work estimate. Static inverse is at most 16x16. Report/CSV
retain explicit capacities (including fixed sinks), accepted equilibrium/thermal
assumptions and links, state schemes/steps, power Jacobian, dynamic matrix,
Gershgorin intervals, trace, all actual trials and static susceptibility/qualification.
Labels spreadsheet-safe and numbers invariant-culture.

UI reuses existing mixed snapshots, equipment/probe policies, thermal assumptions,
settings/link request, shared busy/epoch/cancellation and latest thermal export.
A separate dynamics button requests this extra work; no automatic project or
analysis-state mutation, schema24 unchanged. Failure/cancellation does not publish
a partial local report. Inner bounded electrical solves remain noninterruptible;
cancellation occurs between solves/columns/formatting stages.

Generic diode XTI3/Eg1.11eV, assumed theta/G/C and configured TCR limitations remain.
No spatial heat transport, radiation, temperature-dependent G, dynamic electrical
feedback, charge/recovery, global basin/runaway or calibrated accuracy claim.
Full original laboratory scope remains open.

## Verification status

Registered MixedThermalLinearizationTests covers a constant-power thermal resistor
linked to a fixed diode sink: analytic -(1/theta+G)/C, zero power derivative,
actual baseline/central-trial counts, fixed-sink removal, heat-stiffness inverse,
capacity scaling, request roundtrip, unmatched/zero capacity refusal and original
model immutability. Tests written/registered NOT executed. Source member/assignment,
changed C# syntax, XAML XML/name/handler and diff checks only; no build, CI,
executable numerical or Windows acceptance.
