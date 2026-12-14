# Reciprocal two-face thermoelectric module — source-only handoff

Date: 2026-12-06. Round baseline: cba8bc5.

## Scope implemented

Independent two-terminal ceramic thermoelectric module with three solved states:
series magnetic current, hot-face kelvin and cold-face kelvin. Positive branch
current flows P-to-N. For positive constant alpha it pumps from cold to hot:

- v = alpha*(Th-Tc) + R(mean T)*I + L*dI/dt
- Ch*dTh/dt = alpha*Th*I + (R*I² + insulation heat)/2
  - K*(Th-Tc) - Gh*(Th-reservoir hot)
- Cc*dTc/dt = -alpha*Tc*I + (R*I² + insulation heat)/2
  + K*(Th-Tc) - Gc*(Tc-reservoir cold)

Parallel terminal capacitance and insulation current remain real electrical
paths. Reservoir temperatures are explicit chamber programs plus independent
fixed offsets. Finite contact work is signed and included in conservation.
Alpha is constant, so the Kelvin reciprocal Peltier coefficient is alpha*T and
Thomson coefficient is zero by assumption, not a missing hidden heat source.
Hot/cold are geometric names; neither temperature ordering nor current is forced.

Nine experiments expose reversal, cooling, generation, finite contact weakness,
insulated faces, initial gradient, source and chamber pulses. A separate actual
composition removes the motor's electrical source and wires its bus to the
thermal generator's terminal in the SAME circuit solve. Its duration is the
smaller retained document duration; bus electrical initialization is zero.
This is code for a coupled experiment, not a claim that a motor startup occurred.

Fixed two-pin ceramic sandwich graphics include explanatory P/N legs, copper
bridges, actual temperature colors and current-direction glyphs. Designer,
coefficient/package editor and inspector are reachable from physical assembly;
selected graph editing preserves the complete model. Physical package geometry
is independent from electrical/thermal coefficient calibration.

Nested analog JSON format 12 preserves complete attributed coefficients and
package. State registration, constitutive dispatch, common step cap, generic
energy/audit/review paths and fuse inductive-refusal policy include the new model.
No digital command memory is necessary for this continuous-state family.

## Diagnostics and limits

Independent reconstruction covers branch/terminal equations, both face heat
balances, reciprocal Seebeck/Peltier work, irreversible entropy, finite contacts,
field/thermal inventories, charge/gauge work and ranked signed heat mechanisms.
Running/window energy, entropy, exergy and signed boundary ratios retain method
defects and initialization separately. Local analytic partials have independently
authored central-difference comparisons. These diagnostics carry no automatic
pass threshold and are not experimental validation.

Separate fixed-face operating/generator/material curves are algebraic exercises,
not actual receipts or finite-contact equilibria. Passive relaxation has an exact
matrix-exponential reference restricted to zero alpha/current, equal constant
reservoirs and zero source-free electrical fields. Its comparison refuses other
energized construction families. None of these authored calculations was run in
this round, and none substitutes for the actual circuit integrator in stamping.

No spatial temperature profile, temperature-dependent alpha, radiation, stress,
material aging, contact degradation, commercial cooling rating, CAD identity or
manufacturer calibration is claimed. Source absorption is mathematical, not
hardware sink qualification. Finite-window storage release can distort COP-like
ratios; they are explicitly not steady performance certification.

## Inspection record

- **3005 useful production C# additions** versus cba8bc5, occurrence-aware
  whitespace-normalized comparison excluding blanks/comments/brace-only lines.
- 59 changed/new C# files parsed without source grammar errors.
- Member inspection of 2496 C# files produced 58 baseline heuristic findings;
  the changed-file finding is the existing AssemblyAnalogJson `params` artifact.
- 69 project/XAML XML files parsed; git whitespace inspection passed.
- No build, test execution, CI, tools/static_checks.py, application run,
  solver run or runtime substitute was executed. No new executable test coverage
  is claimed. Compilation, convergence, tolerances and rendering remain unverified.

## Overall delivery status

All families are **not** complete. This round adds one independently stated
physical family and a real shared-node composition, not a blanket completion or
accuracy certification. Earlier commercial profiles and unrepresented phenomena
remain unverified; the minimum line count does not change that status.
