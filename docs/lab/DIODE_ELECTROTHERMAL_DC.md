# Explicit diode-only lumped electrothermal DC

## Physical scope and required assumptions

This is an opt-in common electrical bias / independent thermal-lump equilibrium
calculation. Each modeled diode has an explicit owner-bound theta in K/W, minimum
and maximum valid Kelvin, and a required source/assumption label. No theta or
physical temperature limits are supplied as calibrated defaults. UI fields for
those values start empty. The UI applies the same stated theta/limits to each
independent diode lump; the core accepts different specifications per diode.

Every diode uses Ttarget=Tambient+theta*(Vterminal*Iterminal). Terminal dissipation
includes internal series resistance in the SAME uniform junction/package lump.
It is not a junction-case-ambient thermal network. No mutual heat transfer,
spatial gradient or thermal capacity is modeled. All electrical biases are
re-solved together, so electrical interactions between diodes ARE included.

Electrical temperature scaling is the existing GENERIC diode law XTI=3,
Eg=1.11 eV with each original Is reference temperature retained. Ideality and Rs
stay configured; no manufacturer fitting, temperature-dependent Rs or inferred
material-specific bandgap is invented. The UI explicitly requires acknowledgement
of these restrictions. The initial temperature is ambient, not the diode's prior
configured temperature. Original diode objects are not mutated or replaced in the
project. External passive models compile at ambient. Configured resistor thermal
bindings refuse, rather than silently omit requested resistor heating feedback.

## Iteration and acceptance

For each bounded thermal iteration, clone diode models at the trial temperatures,
solve the common DC bias with existing nonlinear material storage bindings, and
read actual diode terminal V/I/g. Reverse-model invalidity and numerical critical-
voltage continuation refuse. Negative dissipation (photoactive behavior) is not
supported. Compute the unrelaxed residual Ttarget-Tsolved for every diode.

Acceptance requires every actual residual <= requested absolute K tolerance.
A tiny relaxed step is NOT acceptance. If another solve is needed, multiply the
residual by relaxation and limit the numerical step magnitude. A proposed solved
temperature outside declared validity refuses; no validity clipping. Numerically
indistinct updates before acceptance refuse. The final bias ALWAYS belongs to
the reported solved temperatures, never an unsolved next target.

Maximum-iteration exhaustion returns explicitly NOT ACCEPTED AS EQUILIBRIUM. Last
solved rows remain diagnostic only. A residual-met result is NOT a proof of unique
equilibrium or dynamic thermal stability. Neither nonconvergence nor a temperature
validity refusal proves physical runaway. There is no time integration; relaxation
and step size are numerical controls, not heat capacity or elapsed time.

## Audit and limits

Up to 64 diodes, exactly one specification per diode, 2..64 maximum iterations,
relaxation (0,1], step (0,100] K, residual tolerance (0,1] K. Theta 0..1e9 K/W;
positive ordered temperature range with maximum <=2000 K. Ambient must lie within
every declared range. Whole-schedule dense/bias work estimate <=2e8, not a measured
performance guarantee. Each solve retains existing electrical/model guards.

History retains each electrically solved T, thermal target, residual, terminal
V/I/g, dissipation and electrical residual. Per-diode diagnostics retain maximum
observed temperature, actual step, residual magnitude/sign changes/growth steps,
initial/final power and change in current/voltage. Those are iteration-path facts,
not physical thermal-stability measurements. CSV retains every row plus all
assumptions/settings/status; text separates accepted from diagnostic-only rows.
Labels are spreadsheet-safe and numeric fields invariant culture.

The UI uses existing snapshot/probe/generator/PSU policies, shared busy guard,
cancellation and epoch checks. Cancellation/solve/refusal publishes no partial
new report; completed nonaccepted iteration histories may be exported but are
explicitly marked nonaccepted. The inner operating-point solve is not itself
interruptible; cancellation occurs around bounded solves. Invalidation clears
export. No scene/project/configured temperature changes; schema24 is unchanged.

## Verification status and exclusions

Registered DiodeThermalEquilibriumTests covers fixed-voltage thermal balance,
final-temperature/current/derivative consistency, original temperature immutability,
zero-theta isothermal limit, unrelaxed-residual acceptance, iteration exhaustion,
path diagnostics, validity refusal, cancellation and required assumption basis.
Tests are written and registered, NOT executed. Only source member/assignment,
changed C# syntax, XAML XML/name/handler and diff checks were performed. No build,
CI, executable numerical or Windows acceptance.

No thermal transient, package coupling, resistor feedback, calibrated coefficients,
reverse breakdown, charge/recovery, noise feedback or claim that full laboratory
scope is complete. Results are not automatically fed to AC/noise/transient runs;
those still use their explicitly configured temperature policies.
