# Variable-gap electrostatic actuator/sensor — source-only handoff

## Scope

This round adds an independent variable-gap electrostatic transducer to the physical assembly. It does not complete every remaining device family, qualify manufacturer parts, or establish compilation/runtime correctness. The production-line count, per-file before/after hashes and source-inspection totals are recorded in `ELECTROSTATIC_ROUND_MANIFEST.json`. Its independent baseline was captured after the piezoelectric round at `.cache/electrostatic-baseline/sources.json`. Counts exclude documentation, blank lines, standalone braces and comment/preprocessor-only lines; whitespace-normalized positive per-file occurrence differences are counted. Family-specific adaptations of existing retained-review/UI infrastructure are included; this is not a semantic-uniqueness metric.

## Distinct physical law

This is not a renamed constant-coupling piezoelectric model. With positive displacement closing the plates:

- `g = restGap - x`, strictly above declared minimum clearance throughout the declared coordinate domain.
- `C(x) = parasiticFarads + gapFarads*restGap/g`.
- Terminal gap charge `q = C(x)*v` and field energy `U = 0.5*C(x)*v²`.
- Electric attraction `F = 0.5*Cprime(x)*v²`, which is even in voltage polarity.
- The signed local bias coupling is `Cprime(xbias)*vbias`; at zero bias the linear motion-sensing coupling vanishes.
- Fixed parasitic capacitance contributes storage and charge but no displacement force.

Four states are integrated in the actual common solve: displacement, velocity, dielectric absorption voltage and lumped electrode/suspension Kelvin. Moving mass, convex linear/cubic suspension, independent internal heat damping and external mechanical damping export are retained. The component Drive is a signed opposing mechanical-force boundary in newtons; its Environment is chamber Kelvin. Actual electrical drivers, ballast, sensing load and output reservoir are separate graph components.

Terminal current uses the exact interval charge difference, split as `C(new)*deltaVoltage/dt + oldVoltage*deltaCapacitance/dt`, plus a separate dielectric absorption RC branch and direct leakage. The motion split is path dependent, not constant theta times displacement. The field review independently reconstructs charge splitting and field/force work.

## Energy caveat that must not be lost

The variable-gap field remainder is defined as `vNew*deltaQ - FNew*deltaX - deltaUgap`, with the ordinary absorption-capacitor BE defect added separately. This gap remainder can be **signed**. It is retained with its sign and is not physical heating or proof of passive numerical integration. Kinetic and convex spring BE defects remain separately nonnegative in exact arithmetic. The mechanical residual-work identity retains the actual difference between displacement increment and endpoint velocity times step. Independent equations include actual pin reconstruction/KCL work corrections.

Thermal heating consists of dielectric resistor loss, terminal leakage and internal viscous damping only. External damping and signed prescribed-force work are mechanical exports; chamber export may reverse sign. The generic stage ledger retains distinct electrical field, mechanical, sensible, boundary and numerical terms.

## Graphics and package

The independent construction has a fixed support frame, fixed electrode, actual moving electrode, explanatory compliant suspension, moving-electrode strap and authoritative fixed P/N package leads. Plate separation is actual `restGap - solvedDisplacement`, in metres, without amplitude normalization. Thermal and signed electrical tint use actual retained fields on declared support scales. Construction preview has no invented accepted voltage/current receipt.

Package height must accommodate declared rest gap, full supported travel and explanatory plate thickness. This consistency check does not derive capacitance, permittivity, stiffness or mass from displayed dimensions. The graphics are not a field mesh, continuum strain solution or collision/CAD certificate.

## Integration and inspection paths

- Independent model, parameter support, state registration, stamp and common hybrid timestep cap.
- Exclusive `ElectrostaticTransducer` family, geometry/evidence/editing, operating report and physical audit routing.
- Nested analog interchange format eighteen with complete model/recipe JSON and full actual graph interchange.
- Dedicated designer, editor, retained-run inspector, trace plot and physical-assembly entry points.
- Ten experiments: voltage startup, pulse and reversal; initially electrically biased force sensor and force pulse; free ringdown; dielectric recovery; hot start; ambient pulse; heavy mechanical damping.
- Force-sensing recipes have explicit initial electrical field inventory, not a hidden perpetually replenished bias source. The actual sensing resistance discharges that inventory.
- Actual terminal charge, signed gap-field work, dielectric relaxation, mechanical work, thermal entropy, endpoint stores, whole network work, all-pin gauge-invariant power, support, topology, geometry, source/clock and evidence reports with CSVs.
- Analytic versus centered residual Jacobian, capacitance derivatives, coenergy-force law, voltage parity and bias reciprocity reviews.
- Fixed-state coefficient partial sensitivities, actual local step ratios, state drift and time-weighted window metrics.
- Actual independent-transducer assembly inventory and retained-only coarse/fine endpoint comparison; neither launches a solver.
- Bias-dependent frozen frequency admittance includes electrostatic spring softening. Stable-frequency interpretation is refused for nonpositive fixed-voltage effective stiffness.
- Static landscape evaluates explicit coordinates, force imbalance and tangent stiffness; it does not assume a monotone stable equilibrium branch or silently select a pull-in root.

## Verification boundary

Only source grammar/member/parameter-key and project/XAML XML inspections were permitted. Their exact final totals are in the manifest. A member heuristic is not a compiler, complete overload resolver, full scope checker or numerical validation.

**Build, test execution, runtime simulation/rendering, CI and `tools/static_checks.py`: NotRun.** No commit or push was performed. A report being implemented does not mean its numerical outputs were executed or validated.

Future owner-authorized checks should include charge/force polarity, biased force sensing versus zero-bias response, residual-work identity including pin errors, signed field remainder, fixed-voltage spring softening, supported-gap refusal, common step/edge alignment, JSON round trips, actual retained coarse/fine trajectories and desktop package/lead rendering. These are verification tasks, not results claimed here.

## Explicit limitations

No contact landing, stiction, pull-in continuation, squeeze-film gas, fringing-field solution, electret surface charge, dielectric breakdown, acoustic radiation, spatial strain, surface physics, fatigue or manufacturer calibration is inferred. Negative tangent stiffness can be reported as a landscape property, but this does not implement collision dynamics after collapse. Finite electrical terminations and thermal feedback are excluded from the frozen local frequency model. Prescribed mechanical and chamber boundaries have no invented finite inventories. Independently placed transducers have no inferred shared beam, mutual acoustic impedance or thermal contact.

Other unfinished families and broader legacy migration/qualification gaps remain open. No all-family completion claim is made.
