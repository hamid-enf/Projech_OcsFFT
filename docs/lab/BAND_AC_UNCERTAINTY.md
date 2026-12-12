# Banded AC uncertainty — sampled curves and voltage masks

## Scope of this continuation

Previous campaigns analyze a single frequency. This package evaluates the same
joint assignment across an entire finite frequency grid, preserving curve identity
so that shifted resonances are not mistaken for independent per-frequency draws.
The analysis panel exposes band point count, optional constant voltage limits, run
and full CSV export. It reuses AC sweep start/stop and the existing uncertainty
mode, sample count, seed and coefficient include switch. No schema change.

This is source delivery, not runtime acceptance or a full-scope completion claim.

## Core model and evaluation

- `AcBandMask`: immutable named piecewise-linear limits in **Hz and output volts**,
  not log-frequency, dB, normalized gain, power or calibrated scope units.
- `AcBandUncertainty`: consistent joint variant sweeps, actual biased circuit
  compilation, per-point refusal accounting and pointwise envelope statistics.
- `AcBandUncertaintyReport`: human-readable assumptions/limits/envelopes, full
  variant assignments and all attempted complex responses in multi-section CSV.

The core supports 2..128 strictly increasing positive-frequency mask knots. Limits
are finite and nonnegative with minimum <= maximum. Coverage must contain the
whole requested band; no extrapolation or automatic knot sorting. The UI currently
creates a constant two-endpoint mask; nonconstant masks are available through the
core API only. Interior mask knots are inserted into the frequency grid so that a
limit change is never skipped merely because it falls between log samples.

The user requests 3..513 logarithmic points. Endpoints are exact; duplicate or
nonfinite frequencies are refused rather than silently collapsed. The merged grid
has a defensive 641-point limit. A mask comparison is inclusive at both limits and
uses the actual computed magnitude in volts. No hidden numerical tolerance or
manufacturer-accuracy allowance is applied. The mask is a user specification, not
an inferred component rating or safety limit.

Each curve uses one assignment from `AcUncertaintyDesign`. Uniform synthetic laws,
explicit endpoint enumeration, reproducible seed, sorted keys and optional core
shared-quantile grouping retain their previous semantics. No new sampling law or
unjustified correlation matrix is introduced. Zero supported varying intervals
produces one typical curve, not proof of no real uncertainty.

For every variant, the implementation updates primitive stamps and metadata,
compiles supported passive parasitics and re-solves supported diode/material DC
bias once. The resulting local derivatives are held fixed while frequency changes.
This is valid local small-signal AC for the existing memoryless/tangent models,
not a large-signal sweep. Independent AC excitation is captured separately from
sampled source DC values, and its description is included in reports.

## Refusals, envelopes and mask status

The typical curve (sample 0) is evaluated separately, must succeed at every grid
point and is excluded from uncertainty statistics. A failed sample compile/bias
is recorded as refused at every requested frequency. Individual AC frequency
failures remain explicit cells. Nothing is retried, replaced with zero, silently
resampled or removed from the assignment log.

Per-frequency statistics reuse the existing magnitude mean/stddev/quantiles and
complex means on successful responses. They retain successful/refused counts and
the actual minimum/maximum witness sample IDs. The membership of the successful
set can differ with frequency; resulting summaries are conditional and potentially
selection-biased. Envelopes or percentiles across frequencies may combine different
samples and **are not a realizable curve or a simultaneous confidence band**.

Per sample, the report retains observed peak magnitude/frequency among accepted
grid points, refused-point count, violating-point count and minimum observed signed
mask margin. Ties retain the first (lowest-frequency) peak witness. An observed
violation is reported even on an incomplete curve. With no observed violation:

- all points accepted: “within mask at sampled points only”;
- any refused point: “indeterminate (refused points)”.

No mask means “not requested”. These are descriptive counts, not physical yield
or failure probabilities. Partial-curve peaks and margins are not full-band bounds.

## Numerical/resource/lifecycle bounds

At most 65,536 response cells including typical baseline. A separate conservative
whole-campaign dense/topology work score is capped at 200 million. It accounts for
all frequencies, samples, a bias allowance and possible interval-activated passive
branches. This heuristic is not a benchmark or hard wall-clock guarantee. Existing
solver/model limits still apply. Exceeding caps refuses the campaign; no arbitrary
subset is selected.

Cancellation is checked before preparation, between frequency solves and before
publication. A running compile/bias/matrix solve is not individually interruptible.
The UI captures graph, authored primitives, values, diode list, ambient, probe load,
net pair and drive map before worker dispatch. Shared analysis busy guard prevents
overlap; runtime epoch/token checks reject stale publication. Circuit changes or
window close invalidate cached band CSV. Export I/O errors are shown.

As in the earlier campaign, domain validity metadata uses existing shared objects;
concurrent external mutation of ParameterSpec validity metadata is unsupported.

CSV has explicit metadata and separate sections for mask knots, parameter ranges/
units/provenance/groups, typical and per-curve assignments, curve summaries,
pointwise envelopes and every attempted complex response including failure reasons.
Numbers are invariant culture. Free text is quoted and formula prefixes escaped.
This is not a single rectangular CSV table or an adaptive interpolation format.

## What is deliberately NOT claimed

No continuous-band pass, off-grid error bound, adaptive peak search, exact resonance
frequency/bandwidth, probability confidence band, global nonlinear extrema, physical
yield, total-noise propagation, electrothermal equilibrium, calibrated material
losses/hysteresis, semiconductor charge/recovery/avalanche, complete equipment
uncertainty or overall 99.99% accuracy. A narrow peak or crossing can lie between
sampled frequencies. Refine grids and expand validity-supported bands as appropriate;
even a refined finite grid does not certify continuous-band behavior.

## Registered tests — not executed

`AcBandUncertaintyTests` is registered in SelfTestHost:

- linear-Hz limit interpolation, knot inclusion, coverage/order/size refusal;
- inclusive exact boundaries and one-curve behavior without varying intervals;
- whole-campaign response storage cap;
- analytic complex RC endpoint curves under explicit 2 V peak excitation, with
  consistent C assignment and actual extremal witness sample IDs;
- shifted sampled RLC resonance for uncertain L;
- failed diode bias retained across the band with conditional envelopes and
  indeterminate mask result rather than an invented pass;
- cancellation, mismatched catalog/design and typical model frequency refusal;
- export assumptions, assignments/responses, baseline exclusion and culture.

Only source inspection, C# syntax parsing, member/definite-assignment scans, XML
name/handler checks and diff whitespace checks were performed. No build, CI,
executable tests, Windows interaction, numerical runtime proof or benchmark.

The remaining original acceptance scope still includes calibrated materials and
semiconductors, full uncertainty/thermal/equipment coupling, persisted mechanical
route application, exact PCB clearances, reference/graphics review and integrated
Windows acceptance. This package does not silently remove those requirements.
