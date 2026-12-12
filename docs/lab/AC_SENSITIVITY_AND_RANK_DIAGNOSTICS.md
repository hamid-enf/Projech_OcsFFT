# Local AC sensitivity and descriptive rank diagnostics

## Source-delivered package

This continuation addresses two different questions, deliberately not conflated:

1. **Local circuit sensitivity:** how does the computed complex/magnitude output
   change near typical values when one declared uncertain parameter is perturbed?
2. **Sample association:** which campaign inputs have monotone rank association
   with observed response, or with the indicator of a refused solve?

Neither is a causal attribution or a partition of uncertainty variance. No
percentage “contribution to realism” or overall project completion is inferred.
Schema remains 24; authored circuits and uncertainty declarations are unchanged.

## Local rebiasing secants

`AcLocalSensitivity` uses the existing uncertainty catalog and actual solver.
It changes both primitive stamps and metadata, recompiles supported parasitics,
and re-solves supported diode/material DC bias for every perturbation. Linear
AC retains the ability to solve without artificial DC grounding requirements.
Other parameters stay at typical. Shared sampling groups are deliberately not
applied to this one-at-a-time diagnostic.

The user supplies a step fraction of interval width, from 1e-6 through 0.25,
default 0.01. For typical t and nominal step h, coarse points are clipped to
[min,max] at t-h and t+h. Fine points are halfway from typical to each coarse
point. Centered, asymmetric clipped and boundary one-sided secants are labelled.
The fine-point difference quotient is the reported slope. Repeated points reuse
the typical baseline or cached perturbation. Nonrepresentable steps and overflowing
interval widths are explicitly refused; no arbitrary numerical perturbation is
invented. A failed typical baseline refuses the whole analysis.

Each row reports:

- magnitude, real and imaginary fine-step slopes, in output volts per parameter unit;
- signed magnitude slope times interval width, used only as a ranking score;
- relative magnitude elasticity (slope * typical / baseline magnitude), undefined
  at a zero baseline magnitude or nonfinite numeric support;
- relative coarse/fine slope disagreement, warning above 10%;
- normalized typical-to-coarse-chord magnitude deviation for accepted two-sided
  stencils; this is a dimensionless nonlinearity indicator, not a second derivative;
- all four exact attempted parameter values and accepted responses or refusals.

Interval-scaled slope is a local linear extrapolation score, **not** the actual
full-range output excursion. Coarse/fine agreement is **not** a rigorous numerical
error estimate. A flat derivative can miss higher-order effects; a magnitude null
can be nondifferentiable even when real/imaginary output is smooth. Clipped and
one-sided secants need not have the accuracy order of centered differences.

A failed coarse point is retained even if the fine slope is available. No missing
side is replaced by an invented successful response. Coarse/fine disagreement is
undefined if either required secant failed. Statistics do not convert missing data
to zero. Original primitive and model values are not rewritten.

## Rank diagnostics on actual campaign samples

`AcUncertaintyRanks` consumes the previous package's report without extra circuit
solves. Every joint campaign now appends descriptive diagnostics to text and CSV.
For each supported sampled parameter, exact ties use average ranks and the report
includes Spearman rho against magnitude, real and imaginary output, using only
successful draws. Rho is undefined with fewer than three pairs or a constant
ranked vector. Undefined is not zero influence.

A separate rho ranks input against the 0/1 refused-solve indicator using **all**
draws. This flags possible selection bias; it is not physical component failure
probability. Successful-response ranks are explicitly conditional if any solve
was refused. Shared-quantile members are labelled inseparable from their group
using that sample set. Fewer than 12 successful samples receive a sparse-data
warning; 12 is only a display heuristic, not a statistical adequacy certificate.

Also supplied: distinct magnitude count, unscaled median absolute deviation and
interquartile range, calculated on successful response magnitudes. Endpoint
campaigns are labelled deterministic rank summaries, not probability experiments.
Uniform campaigns retain the explicitly assumed synthetic input law.

No p-values, confidence intervals, partial correlations, covariance inversion,
Sobol indices, interaction decomposition or arbitrary percentage contribution is
provided. Squared marginal correlations do not partition joint variance. A
symmetric/nonmonotone dependency can have zero Spearman rho despite strong effects.

## Integration, bounds and export

The analysis panel adds a step field, local run and CSV export. It reuses the
coefficient include switch and source/probe/generator/PSU policies of the campaign.
Input snapshots, shared busy guard, cancellation and runtime epoch checks prevent
stale publication after circuit changes or window close. Invalidation clears the
cached local CSV. Current solver calls are not interrupted mid-matrix solve;
cancellation takes effect between perturbations. At most 1+4P attempted solves
for P varying parameters, fewer when typical coincides with an interval endpoint.

The existing conservative dense/topology work score is applied before the baseline
solve, with a 200 million score cap. This is a bounded-work heuristic, not a
measured runtime guarantee. Large catalogs may be refused; nothing is silently
truncated. Domain model metadata follows the existing sharing convention: concurrent
external mutation of ParameterSpec validity metadata is not supported.

Local CSV records baseline complex output, frequency, ambient, net pair, captured
AC excitation, step fraction, solve attempts, held-fixed notices, parameter ranges,
units/provenance, all slopes/qualifications, and a separate exact-point section.
Undefined quantities are explicit strings. Campaign CSV appends a rank section.
These are documented multi-section CSV reports, not single rectangular tables.
Numbers are invariant culture; free text is quoted and spreadsheet prefixes escaped.

## Verification and registered tests

`AcSensitivityTests` is registered in SelfTestHost but **NOT executed**:

- analytic resistor-divider signs, magnitudes, elasticity and interval scores;
- analytic complex RC derivatives with explicit 2 V peak excitation;
- boundary one-sided stencil and baseline cache solve counts;
- cancellation and invalid step refusal;
- retained unsupported diode reverse-bias perturbation;
- average-tie ranks, constant-vector undefined status and linked-group warnings;
- symmetric nonlinear zero correlation, and conditional-success/refusal separation;
- text/CSV retention of exact attempts and interpretation warnings.

Only source inspection, C# syntax parsing, member-model/definite-assignment scans,
XML/name/handler checks and diff whitespace checks were performed. No build, CI,
executable tests, numerical runtime proof, Windows visual test or benchmark.

## Full acceptance still open

General correlated uncertainty, global sensitivity/interaction decomposition,
thermal/material/equipment uncertainty coupling, manufacturer calibration,
semiconductor charge/recovery/avalanche, calibrated hysteresis/losses, persisted
mechanical route application, exact PCB geometry, graphics/reference review and
integrated Windows acceptance remain open. This package does not close them.
