# Ambient-only capacitor and inductor temperature law

Added 2026-12-06; schema 22. Extends `PASSIVE_EQUIVALENT_MODELS.md` without
changing existing resistor TCR or electrothermal stepping.

## Implemented electrical law

A nonideal capacitor or inductor may explicitly opt into:

    X(T) = X25 * (1 + alpha * (T - 25 C)), X = C or L

`PassiveTemperatureModel` stores an attributed alpha in 1/K, plus explicit minimum
and maximum valid ambient temperatures. The interval must contain the fixed 25 C
reference, stay above absolute zero, and end at or below 2000 C. Both coefficient
bounds must yield positive finite scale at both interval endpoints; extrapolation
outside the interval is refused even if alpha is zero. These are user-declared model
validity limits, NOT a manufacturer's operating-temperature rating.

`PassiveNetwork.Compile` adjusts the real main C/L primitive once at the selected
ambient. DC, AC and transient paths using that compiled network all see the adjusted
value. Nominal saved values and authoritative connectivity remain unchanged. Recompile
from nominal at a new ambient rather than compounding previous scale factors. Runtime
ambient changes still reinitialize the circuit; no warm parameter switching is added.

Nominal and alpha min/max bounds are propagated by interval endpoint products, taking
care of the sign reversal below the reference temperature. This is a conservative
independent-interval envelope, NOT a statistical tolerance or correlated process model.
The adjusted primitive preserves nominal provenance and frequency/validity metadata;
the saved coefficient separately participates in PartValue.All()/quality attribution.
No computed result is promoted to manufacturer-verified status.

## Editor and compatibility

The passive editor exposes an opt-in C/L law, alpha and interval. New/generic parts do
NOT acquire guessed coefficients. Unchanged alpha keeps its source attribution; entered
alpha is UserDefined. The interval boxes initially suggest -40..85 C only as editable
form values, with the law disabled. They are not part ratings. The editor refuses a law
that excludes the current ambient; later environment changes report compilation refusal
when outside any configured interval. The law cannot be attached to an ideal passive or
a resistor (resistors continue to use their existing TCR path).

The optional JSON temperature object saves alpha with provenance and the interval.
Schema 21 and earlier are accepted; absent objects stay null, preserving previous physics.

## Explicit omissions

This scales ONLY the main nominal C or L at fixed ambient. ESR/DCR, leakage, absorption
branches, terminal capacitance/inductance and linear core-loss fit do not acquire hidden
temperature laws. There is no capacitor/inductor self-heating, temperature evolution,
voltage-dependent ceramic capacitance, ferroelectric transition, saturation, hysteresis,
frequency-dependent permeability, aging or damage prediction. Technology labels do not
select a calibrated law. Large temperature spans are only meaningful if the user's
linear coefficient and stated interval actually describe the part.

## Verification status

Registered `PassiveTemperatureTests` (NOT executed) covers real RC/RL AC transfer and
backward-Euler transient response at adjusted ambient, recompilation at reference,
interval-bound reversal, nominal immutability, metadata/quality inclusion, refusal of
unsupported extrapolation and nonpositive scales, persistence, and legacy migration.
Member and definite-assignment source scans, C# syntax parsing, XAML XML parsing and
diff whitespace checks are source checks only. No build, CI, static_checks.py or
executable self-tests were run. Full laboratory delivery remains unfinished.


## Nonlinear material integration follow-up

The optional ambient-adjusted nominal C/L can now feed an explicit reversible nonlinear storage curve. Only the zero-state nominal is temperature scaled; no hidden temperature law is added to curve knee/floor/state limits. See `NONLINEAR_STORAGE_MATERIALS.md` for exact semantics and unexecuted-test status.
