# Generator output loading and reproducible noise

## Scope implemented 2026-12-06

In addition to existing finite Rout, each generator channel now has configurable
terminal Cout and additive source-side noise RMS/knot-rate/seed. Cout is an actual
MNA capacitor between the two output terminals, **including while output is OFF**
(if both physical tips are attached). Consequently the circuit loading, RC
settling, source current and stored energy change. It is not a display filter.
The existing OFF resistance and explicit ground-bond semantics are preserved.
No hidden ground or ideal-net union was introduced.

Noise is added to the internal source before Rout and Cout. The actual circuit
attenuates/filters it. Noise RMS is a separate open-circuit source-voltage setting;
it is not doubled by the generator's matched-50-ohm amplitude display convention.
Waveform plus the conservative maximum bounded noise amplitude must fit ±10 V;
there is no silent clipping/rail-saturation model.

`SimulationNoise.Volts(t,rms,knotRate,seed)` is stateless: a 64-bit integer hash
produces reproducible uniform knots, linearly interpolated at physical simulation
time. No Random instance, UI render count, integration call count or wall clock
can change the noise at a given time. Same seed gives correlated channels by
choice; users choose different seeds for independent-looking realizations.
The drive remains the same across pause/resume, timestep partitioning and plots.
Time beyond exact knot-index precision is refused.

For independent uniform [-1,1] knots, interpolation averaged over knot phase has
variance 2/9; the 3/sqrt(2) factor gives the configured continuous ensemble RMS.
The finite record's measured RMS will vary. This is **not Gaussian noise, physical
Johnson/shot/flicker noise, a noise-density specification, or a hard bandlimit**.
Piecewise-linear knot noise has spectral tails. There is no claim of calibrated
vendor noise or stochastic AC noise analysis. Existing AC refusal for connected
generators remains; DC is explicitly a t=0 source snapshot, including noise.

The source sampling guard includes at least 20 integration steps per noise knot.
Batch and shared-clock routes refuse carrier/noise knot rates above the existing
100 kHz bench guard, and check element frequency validity against the greater
carrier/knot rate. These guards are not a spectral-tail accuracy guarantee.

## UI and migration

Generator editor includes an output-C/noise section. Settings are immutable and
preserved by WithEnabled, channel cloning and project saves. Schema **16** protects
these new fields from older loaders silently discarding them. Legacy records
without them preserve Cout=0/noise=0; explicit zero disables either effect. The
existing nonideal 50-ohm default is unchanged; no measured Cout/noise default is
invented. User coefficients are simulator settings, not datasheet claims.

## Regression source additions — not executed

Registered GeneratorNonidealTests asserts deterministic time/seed/call-order
behavior, disabled noise, long-record RMS/mean, settings preservation, noise
sampling guard, a closed-form BE RC response with Cout and a matched load,
noise attenuation by the solved source/load network, OFF capacitance without an
active source, JSON round-trip and invalid capacitance refusal.

Agent ran changed-file C# syntax checks, member/definite-assignment checks, XAML
XML/name/handler checks and diff whitespace checks. No build, CI,
`static_checks.py`, executable self-tests or WPF runtime run was performed. Owner
is not being asked for an intermediate test.

## Remaining expanded work

PSU Cout/noise/control-loop dynamics, generator inductive/reactive output fitting,
actual scope front-end noise/bandwidth/acquisition calibration, reactive breadboard
models, nonlinear RLC constitutive behavior/aging and PCB-style routing UX are
still outstanding. This delivery must not be represented as completing that work.
