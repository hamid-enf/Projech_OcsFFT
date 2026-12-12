# Passive equivalents and configure-before-placement

## Implemented, 2026-12-06

The right-side library now presents one name-only R, C and L family entry.
Configure-and-place opens the available physical subtype/package selector, nominal
SI value, scaled package outline/dimensions, explicit ideal option and all
coefficients supported by the selected equivalent. Nonideal is the default for
new UI placements. The selection inspector can reopen the model editor without
changing connectivity/package; changing a placed package is intentionally not
silently performed. Existing legacy circuits retain their original primitives.

`PartValue.Passive` stores an immutable coefficient bundle/technology/kind/ideal
choice. Every coefficient is a ParameterSpec with provenance and quality-tier
participation. Schema **14** persists it; migration of schema 13 adds no model or
invented coefficients. Invalid units, missing coefficients, negative passive
losses, incompatible source/primary combinations and incomplete absorption RC
pairs are rejected. Ideal means explicitly zero coefficients.

`PassiveNetwork.Compile` creates a **separate derived solver graph**. No generated
passive node is added to the authoritative graph or project topology. Expansion:

- R: primary resistance, optional series R/L and terminal shunt C/R.
- C: main capacitance with ESR/ESL, terminal leakage/shunt C, optional series-RC
  dielectric-absorption branch in parallel with the main dielectric capacitor.
- L: primary inductance with winding DCR/series lead L, shunt self-capacitance and
  a constant parallel linear loss resistance.
- Resistor TCR: R(T)=R25[1+alpha(Tambient-25 C)]; nonpositive extrapolation refused.
- Original component ID becomes an exact **zero-ampere** terminal-voltage readout;
  synthesized primitives have unique private IDs. There is no hidden measurement
  resistor/conductance changing loading. Internal C/L histories and their energy
  use the ordinary persistent transient integrator.

DC, AC and the workbench transient transport use the derived network. The builder
and editor still operate on the authoritative connectivity. Domain callers can
use the explicit compiler API; `CircuitBuilder.Build` itself intentionally keeps
its old primitive contract. Invalid compilation blocks analyses rather than
quietly omitting one component. Nominal value editing preserves the model bundle.

## Evidence and limitations — do not overstate this delivery

Coefficient defaults are prominently marked **estimated educational equivalents**,
with 100% uncertainty attribution, not manufacturer-characterized parts. The
manufacturer topology guidance recorded in `PERSISTENT_RUNTIME_AND_DOCKING.md`
is not evidence for these particular numbers. Unchanged estimates keep their
attribution; edited numbers are UserDefined, not upgraded to datasheet accuracy.
Only listed R/C/L through-hole packages/subtypes are selectable, not an exhaustive
catalogue of passive technologies. Preview is a generic orthographic outline
at 8 px/mm using existing footprint dimensions, not a photoreal manufacturer
package or a newly measured dimensional drawing.

The linear absorption branch provides genuine history through stored charge; it
is not a universal dielectric relaxation spectrum. Inductor parallel resistance
is not Steinmetz/core-loss physics. X7R has **no implemented voltage-bias curve**.
There is no magnetic saturation/hysteresis, per-part self-heating, aging, AC skin
loss law, damage, or calibrated temperature/frequency validity envelope here.
Existing waveform/breadboard bandwidth guards still apply. Do not label this
"complete RLC physical reality". Those full work-order items remain outstanding.

## Source tests added, not executed by agent

Registered `PassiveNetworkTests` under Circuit Laboratory asserts DC leakage,
ESR AC closed-form magnitude, ESR RC step recurrence, solved absorption storage
and changed terminal voltage, winding DCR at DC, ambient TCR, zero-loading terminal
readout, derived-node isolation, ideal topology, schema-14 stable round-trip,
schema-13 preservation and invalid parameter refusal. These tests are source
additions, not a claim of a passed package.

No build, CI, `static_checks.py` or executable self-test was run. Changed C# syntax,
member/definite-assignment checks and XAML handler/name/XML checks passed, as did
`git diff --check`. Semantic compilation, WPF behavior, visual quality and actual
self-test outcomes remain unverified until the owner's final consolidated test.

### Subsequent implementation update

Resistor primary-body self-heating and TCR feedback are now implemented on the
shared runtime, with explicit numerical guards and attributed optional settings
in schema15. See `RESISTOR_ELECTROTHERMAL_RUNTIME.md`; it supersedes this file's
older blanket no-self-heating statement for resistors only. Aging, nonlinear
C/L material physics and C/L thermal coupling remain outstanding.


## Follow-up: C/L ambient coefficients

Schema 22 adds an optional user-defined linear coefficient for nominal C and L
with an enforced ambient interval. See `PASSIVE_AMBIENT_TEMPERATURE.md`. This
does not introduce nonlinear dielectric/magnetic physics or self-heating for C/L.


## Larger integration follow-up

A bounded single-part AC effect report now re-solves one coefficient removal at a time. This is counterfactual sensitivity, not additive error attribution, tolerance sampling, manufacturer calibration or full global dominance reporting. See `LARGE_INTEGRATION_BATCH.md`.


## Nonlinear material integration follow-up

Schema 24 adds optional reversible nonlinear Q(V)/flux(I), integrated field energy, local biased AC tangents and conserved backward-Euler companions. This supersedes older blanket statements that all C/L storage is linear; it is still not a calibrated dielectric/core or hysteresis model. See `NONLINEAR_STORAGE_MATERIALS.md` for exact semantics and unexecuted-test status.
