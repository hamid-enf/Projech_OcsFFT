# Finite-charge electrochemical cell — source-only round handoff

Date: 2026-12-06. Branch: `arena/53376ff1-projech-ocsfft`.

## Completion boundary and preservation

This round adds an independent finite-charge rechargeable cell with two polarization states, electrical loading and one thermal lump. It does **not** complete or qualify every remaining laboratory family. Compilation, numerical convergence, actual rendering and experimental calibration are unverified.

The working-source snapshot was captured before any cell changes. All previous photovoltaic, shunt-reference, moving-coil and other existing source was already included in that baseline and is not counted again. No reset, branch switch, broad staging, commit or push was performed. Preexisting checkout changes were preserved.

`ELECTROCHEMICAL_CELL_ROUND_MANIFEST.json` records per-file baseline/final SHA-256 and conservative source-addition counts. **3000 useful production C# additions across 58 changed/new sources** were counted by per-file whitespace-normalized occurrence-multiset subtraction, excluding blank, comment, preprocessor and brace-only lines. Documentation and manifests do not contribute. Structural reuse of strict interchange, package/editor and retained-review patterns does not imply independent chemistry validation or whole-family completion.

## Physical contract

- P is positive terminal, N negative terminal; neither is silently grounded. Positive electrochemical delivered current leaves P and depletes charge. Published terminal current is positive entering the component.
- Four internal solved states: remaining-charge fraction, fast polarization voltage, slow polarization voltage and internal Kelvin.
- Reversible OCV is monotone: `base + slope*s + plateau*tanh((s-0.5)/width)`. Chemical energy is `capacityCoulombs * integral(OCV ds)` with a stable log-cosh primitive. OCV is deliberately temperature independent; no hidden reversible entropic heat is guessed.
- Actual delivered current is `(OCV - fast - slow - terminalVolts)/Rseries(T)`.
- Charge equation: `capacityCoulombs*deltaFraction + dt*deliveredCurrent = 0`.
- Each polarization equation: `C*deltaPolarization - dt*(deliveredCurrent - polarization/R) = 0`.
- Independent terminal capacitance and insulation leakage sit outside the electrochemical branch. Therefore terminal coulomb flow is not blindly integrated as chemical charge loss.
- Series-resistor, fast-relaxation, slow-relaxation and insulation powers heat a constant-capacity thermal lump; finite chamber contact exports signed thermal work.
- Stored chemical, fast/slow polarization, terminal electrostatic and sensible inventories remain separate. Initial inventory is explicit, not energy assigned to a fictitious charging prehistory.

## Numerical and physical energy accounting

Chemical backward-Euler defect is `capacity*OCVnew*deltaFraction - deltaChemicalEnergy`. Positive OCV slope makes chemical energy convex. Polarization and terminal-capacitance defects retain the usual positive quadratic BE terms. None is silently added to physical heat.

Combined closure is:

`terminalInputWork - chemicalIncrement - polarizationIncrement - pinIncrement - sensibleIncrement - chamberExport - methodDefects`.

Residual-work identity is:

`-OCV*chargeResidual - fastVoltage*fastResidual - slowVoltage*slowResidual - thermalResidual`.

The independent review reconstructs the OCV primitive, current, states, physical heat and residual identity without calling the constitutive evaluator or model energy helper. Tiny negative subtraction-roundoff defects are not clipped into heaters. Generic stage ledger now has an explicit chemical increment, separate from EMF source work, optical work and field storage.

## Circuits and integration

Ten single-cell fixtures cover resistive discharge, finite charger, finite Thevenin load pulse, charger pulse, polarization recovery, hot start, cold start, chamber pulse, low charge and initialized polarization. Charger fixtures use a high parallel load resistance so their finite source can actually charge instead of being overwhelmed by the default discharge load. No CC/CV controller, charger termination or BMS is invented.

Two unequal-cell graph fixtures add:

1. Actual series cells with independent state/temperature, finite load and passive bleed resistors.
2. Actual parallel cells with separate finite bus resistances and a shared load, allowing loaded equalization through the common solve.

Neither fixture replays a single-cell voltage/current trace. Cell-terminal differences, not global common-mode voltage, drive each constitutive law. Passive bleeds are not a balancing controller. Thermal coupling between cells is not modeled.

Construction, generic recipes, state registration, nonlinear stamping, common step caps, coefficient/package/environment edits, evidence, geometry meaning, operating review, audit and work ledger are integrated. Nested analog JSON format 16 retains the cell model and independent package; older version/model mismatch checks remain. Model-only JSON, recipe JSON and arbitrary actual-graph JSON stay distinct.

## Physical graphics and UI

The independent fixed prismatic case has positive/negative markings, actual authoritative graph tabs and explanatory electrode/separator stacks. Case tint uses actual internal temperature. Fixed overlays use actual remaining charge and polarization on documented support scales. There is no invented swelling, moving lithium particle animation or rendered layer count used to derive capacity, resistance, chemistry, electrical/thermal area or ratings.

Designer, actual cell/package editor and retained-run inspector are exposed in `PhysicalAssemblyWindow`. The general visual adapter uses the family-specific physical mesh while retaining generic graph leads and placement.

## Authored retained reviews/exports

- Interval receipts and complete component/network energy histories.
- Independent chemical/electrical/polarization/thermal equations.
- OCV derivative and independent quadrature of chemical energy, including reversible support-window inventory rather than a usable-capacity claim.
- Actual remaining versus terminal coulombs, pin charge and leakage, with signed and absolute throughput.
- Snapshot differential implications, endpoint store telescoping and cumulative work/defects.
- Four-channel physical heat and constant-capacity thermal entropy bookkeeping.
- Actual terminal/OCV/polarization decomposition.
- Independent algebraic two-RC BE relaxation and one-interval continuous frozen-current comparisons; not a rerun full reference trajectory.
- Actual support margins, source EMF work, all-pin/gauge power, topology, fixed lead geometry, evidence and clock alignment.
- Frozen-temperature local impedance with optional chemical charge motion, separate two-RC terms and external pin admittance.
- Local analytic versus centered derivatives and fixed-state parameter sensitivities, with no external graph re-solve.
- Frozen-charge relaxed-polarization load-line probes; nonzero chemical drift is reported rather than mislabeled as a stationary battery equilibrium.
- Time-weighted window statistics, finite-window drift without an automatic settled threshold, and actual step/local-time-scale ratios.
- Independent multi-cell state, charge margin, chemical inventory and temperature spread; no weakest-cell capacity or pack safety prediction.
- Retained-only shared-time refinement comparison, without launching a new run.

## Source-only inspection

- 58 changed/new C# files: tree-sitter grammar clean.
- Member source inspection across 2656 C# files: 58 repository heuristic findings; none in ElectrochemicalCell sources. This is not a compiler and does not prove type correctness.
- 69 project/XAML XML files parsed.
- Round-specific added-line whitespace inspection clean.
- **Build, test execution, CI, tools/static_checks.py, transient solving, rendering and runtime substitutes: NotRun**, per standing instruction.

## Explicit limits and next work

Educational equivalent-circuit behavior is not a commercial lithium-ion, lead-acid, nickel or other chemistry calibration. No diffusion PDE/Warburg fit, hysteresis, coulombic inefficiency, aging, capacity fade, state-of-health inference, electrode side reaction, gas, dendrites, thermal runaway, fault protection, fuse, contactor, BMS or safe-operating rating is implied. Support-domain refusal is not an automatic safety cutoff. Frozen impedance and local time-scale ratios cannot prove coupled nonlinear network stability or timestep convergence. Source sink behavior is mathematical, not charger hardware qualification.

Other unimplemented or unqualified families and commercial profiles remain. Runtime acceptance needs user permission to lift the standing no-build/no-test/no-runtime restriction. Subsequent rounds should capture a fresh working-source baseline so all source delivered here is excluded from their new-line counts.
