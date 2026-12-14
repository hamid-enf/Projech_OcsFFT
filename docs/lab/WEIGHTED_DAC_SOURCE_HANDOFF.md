# Independent weighted resistor DAC — source-only handoff

Date: 2026-12-06. Baseline: c1aad77.

## Implemented scope

An independent four-bit, nine-pin binary-weighted resistor DAC, not an R-2R
ladder or commercial calibrated device. Four finite bit-gate fields and a fifth
finite enable gate drive actual temperature-dependent source/sink resistor
branches. VREF supplies actual ladder current; finite reference resistance and
reservoir allow sag. OUT is a solved graph node, never assigned code voltage.
Gate-to-reference/output capacitances exchange real charge. Rail drivers,
leakage, bias, resistor heat, die sensible energy, ambient transfer, backward
Euler field defect and gate residual work are explicit.

The idealized no-load/no-leak topology is code/15, not code/16: no dummy
termination exists. Finite actual gate dividers need not attain unit weight.
Disabling commands a finite gate discharge, not instantaneous isolation.

Nine source programs, fixed asymmetric nine-pin package, explanatory weighted
resistor cutaway, actual state coloring, designer/editor, trace and inspector
are connected to the physical assembly UI. Selected functional-graph editing
preserves the model. Nested analog interchange format 11 carries its complete
coefficient evidence. Generic stamping, state registration, clock cap, accepted
endpoint command memory, audit and energy dispatch include the new family.

Independent analyses reconstruct weighted branch currents, reference/output
KCL, five moving-plate gate equations, supply current, die heat, capacitor
inventory, endpoint decisions and all-pin work. Enabled code-window coverage
is explicitly observational and right-censored. Separate algebraic resistor
code grids, finite source/load sweeps and analytic resistance sensitivities are
labelled conditional exercises, not transient receipts or calibration results.

## Source inspection only

- 3002 useful production C# additions relative to c1aad77: occurrence-aware,
  whitespace-normalized comparison excluding blank/comment/brace-only lines.
- 58 changed/new C# files parsed without grammar errors before the final
  three-line receipt-time guard; the final guard is inspected separately.
- Member inspection of 2455 C# files returned 58 existing heuristic findings;
  the only changed-file finding was the known AssemblyAnalogJson `params`
  heuristic. This is not a compiler or a type-resolution guarantee.
- 69 project/XAML XML files parsed. Git whitespace checks passed.
- No build, tests, CI, static_checks.py, solver run, rendering run or runtime
  substitute was executed. No executable success or convergence is claimed.

## Remaining limitations

All families are NOT complete. Commercial profiles remain unverified. No
mismatch/noise, body diodes, clamps, damage, backpower, calibrated switching
charge, INL/DNL or manufacturer settling specification is inferred. Command
sampling is accepted-endpoint macro logic, not transistor logic timing.
Conditional RC and binary-gate grids do not establish dynamic settling.
Graphics are explanatory, not manufacturer layout. Source-only inspection
cannot establish compilation, solver convergence, energy tolerances or visual
correctness. No new executable test coverage is claimed for this round.
