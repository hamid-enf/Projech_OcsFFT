# Resistor self-heating on the shared simulation clock

## Implemented scope — 2026-12-06

`ResistorThermalModel` is an attributed, mounting-dependent lumped one-pole model:

    Ctheta dT/dt = Pprimary - (T - Tambient)/Rtheta
    R(T) = R25 [1 + alpha (T - 25 °C)]

The source of heat is **the solved primary resistor primitive's V²/R**, not elapsed
wall time or a UI estimate of load. A `ResistorThermalBinding` maps a physical
component ID to its derived main resistor primitive. Mutable temperatures belong
to Core `TransientSession`, alongside electrical histories, and are copied into
read-only-by-isolation result snapshots. The view schedules work and displays
selected/hottest temperatures; it does not integrate temperature or modify R.

During each accepted timestep:

1. Stamp electrical resistance using the last accepted temperature.
2. Solve the entire electrical circuit, including equipment active sets.
3. Advance the thermal mass with the exact constant-power one-pole exponential
   for the newly solved power, using a cancellation-safe small-argument formula.
4. Validate next temperature/resistance and cancellation before committing any
   clock, electrical history, supply state or thermal state.

This is a **first-order staggered electrothermal method**, not an implicit coupled
nonlinear electrothermal Newton solver. Power is held constant within each thermal
substep. The runtime refuses timestep > Rtheta*Ctheta/20 and a resistance change
larger than 1% in an accepted step. These are numerical guards, **not** an adaptive
error estimate or guaranteed global error tolerance. Refusal retains the previous
accepted state and asks for a smaller step rather than skipping physics.

The initial electrical state is DC equilibrium **at ambient temperature**; the
thermal mass starts at ambient, not at a secretly preheated equilibrium. Pause
freezes heat and charge state. Resume preserves both. Stop/reset/topology change
starts a new ambient thermal state. Wall-clock pacing cannot heat a paused model.
DC/AC analyses still explicitly use ambient resistance and do not silently claim
an electrothermally converged operating point.

## Parameters and persistence

The passive editor exposes self-heating for nonideal resistors with Rtheta (K/W),
Ctheta (J/K), and a model temperature ceiling (°C). New UI resistor configurations
enable the educational estimated thermal example by default: 200 K/W, .02 J/K,
155 °C ceiling; these are **not manufacturer specifications**. The ceiling is a
supported extrapolation limit, not an automatic damage/burnout law. Thermal
parameters are part of quality-tier provenance. Edits are UserDefined; unchanged
estimates remain Estimated. Zero-ohm links cannot use this model.

Schema **15** stores the thermal bundle inside the passive model. Older documents
without it remain without it, preserving previous behavior. Ideal components
cannot carry active thermal settings. Settings are persisted; **live warm-restart
thermal/electrical trajectory persistence is not yet implemented**.

## Explicit remaining limits

Only the main resistor body loss heats this thermal mass. Lead/series parasitic
losses are not assigned to it. There is no thermal coupling through a board,
radiation, separate film/body nodes, measured temperature-dependent heat transfer,
aging, resistor damage or per-capacitor/inductor heating model. No general material
curve or manufacturer calibration is claimed. The electrical energy ledger still
records circuit resistor dissipation; it has not been replaced by a calibrated
whole-bench electrothermal energy audit.

## Regression source additions (not executed)

Registered `ResistorThermalTests`: analytical constant-power rise, exponential
cooling, tiny-step increment, electrical-DC/thermal-ambient initialization,
solved-power heating, pause and chunk identity, real TCR feedback, cancellation
and snapshot isolation, atomic ceiling refusal, coarse-step rejection, thermal
bundle round-trip and invalid-coefficient refusal. No silent assertion skips.

Agent performed changed-file C# parsing, member/definite-assignment checks, XAML
XML/name/handler checks and diff whitespace checks only. No build, CI,
`static_checks.py`, executable self-test or WPF runtime was run. The owner's test
remains the final consolidated test, not an intermediate request.
