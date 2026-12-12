# Restricted diode diffusion noise plus physical resistor Johnson noise

## Source-delivered model

Adds an explicitly acknowledged low-frequency memoryless n=1 diode noise analysis,
combined with the existing physical resistor/source-Rs noise list. Uses the common
actual DC bias and diode/material local AC tangents. No project schema change.
The old resistor-only/cross-noise analyses remain resistor-only; enabling this
separate action does not silently change them.

For each supported diode at its configured Kelvin temperature:

    Ir = Is(T)
    If = Is(T) exp(Vjunction / Vt)
    Inet = If - Ir
    Sjunction = 2 q (If + Ir)           [one-sided A^2/Hz]
    gj = If / Vt
    a = 1 / (1 + Rs gj)
    gd_terminal = gj a
    Sshot_terminal = Sjunction a^2
    SRs_terminal = 4 k T Rs gd_terminal^2

Terminal sources are independently transferred through the actual linearized
network using a normalized current injection across diode terminals. The internal
junction is not spuriously treated as the terminal voltage. Internal Rs thermal
noise is not also added as an external resistor. Diode derivative resistances are
NOT added to the physical Johnson list. At zero bias, n=1 shot plus internal-Rs
noise satisfies 4 k T gd_terminal, including nonzero equilibrium noise despite
zero net current. The shortcut 2q|Inet| would incorrectly erase that noise.

## Explicit refusals and physical scope

Requires ideality exactly 1, 1..64 diodes, existing reverse-voltage validity and
exponential region at/below the diode CriticalVoltage. The solver's numerical
linear continuation above vcrit is NOT treated as exponential carrier physics.
Recombination/non-unity ideality, unsupported carrier/attenuation numeric ranges,
nonfinite output/density or inconsistent solved conductance refuse.

Junction and internal Rs use the diode model's configured temperature, while
physical resistor/source-Rs noise uses ambient. No self-heating inference. UI
refuses if the existing resistor-equilibrium checkbox is enabled, rather than
silently ignoring it. Use the separate resistor-only analysis for that feature.

User acknowledgement is required and defaults off. The requested frequency band
is an explicit assumed low-frequency window; no lifetime/charge cutoff is invented
from unavailable manufacturer data. No junction/diffusion capacitance, reverse
recovery, shot-noise rolloff, generation-recombination, flicker, avalanche,
tunnelling, correlated microscopic sources, quantum noise or complete equipment
noise. This is NOT total physical noise or calibration/99.99% accuracy.

Original independent AC signals are suppressed while configured DC values retain
bias. Basis injection is mathematical normalization, not a physical 1 A finite
signal. Ideal receiver pole is optional magnitude-squared weighting only, not
scope ADC/receiver calibration.

## Integration and attribution

Odd 3..4097 logarithmic samples, trapezoidal integral over linear Hz, nested coarse
grid for variance-difference diagnostic. No DC-to-infinity extrapolation or narrow
resonance guarantee. Coarse/fine difference is not a rigorous numerical/physical
accuracy bound. Whole-band dense/bias score capped at 200 million; no wall-clock
performance assertion. Cancellation between stages/sources/frequencies, not inside
each matrix factorization. A refusal/cancellation publishes no partial spectrum.

`NoiseSpectrumLedger` retains every included source's receiver-weighted output PSD,
requires stable owner+mechanism identity/order, <=4096 sources and <=2 million
source-frequency cells, validates before append, and verifies source integral
closure. Each source reports variance fraction, observed peak density/frequency and
number of sampled points where it is dominant. Exact ties use first stable source;
all-zero samples have no dominant source. Fractions partition included independent
modeled noise, NOT uncertainty, model accuracy or all physical noise.

Text/CSV retain bias/internal voltage, carrier currents, attenuation, temperatures,
source densities, output spectrum, cumulative variance, individual integrals and
full per-source spectra. Invariant numbers and spreadsheet-safe text; multi-section
CSV. No phantom finite values are supplied for unsupported physics.

## UI and lifecycle

Uses existing noise band/count/pole and selected measured/reference nets. Captures
graph, primitives, values, diodes, ambient and configured probe load, applies current
generator/PSU policies and shared busy guard, checks runtime epoch/token on return,
and clears cached CSV on invalidation. Read/write errors shown. Domain metadata
shares existing objects; concurrent external validity edits are unsupported.

## Registered tests — NOT executed

`DiodeDiffusionNoiseTests` registered in SelfTestHost: bidirectional zero-bias shot
PSD, internal-Rs equilibrium identity, forward carrier law, non-unity ideality and
vcrit-continuation refusal, analytic diode-parallel-resistor equilibrium spectrum,
no double counting, attributed integral closure, export limits and stable ledger
identity. Tests/docs excluded from implementation count.

Source inspection, changed C# syntax parsing, member/definite-assignment scans,
XML/name/handler checks and diff whitespace checks only. No build, CI, executable
test, runtime numerical proof, Windows visual/input acceptance or benchmark.

Full original acceptance remains open: calibrated semiconductor charge/loss/noise,
materials/hysteresis, coupled equipment/thermal/uncertainty, exact mechanical/PCB
geometry, graphics/reference review and integrated Windows acceptance.
