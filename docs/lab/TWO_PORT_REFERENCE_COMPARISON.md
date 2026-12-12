# Explicit-tolerance two-port reference comparison

## Source-delivered behavior

Compares the current captured two-port sweep with a user-selected Touchstone 2
reference using the existing bounded strict reader (Hz/S/RI, real references,
Full, 21_12, 2..513 records). It does not change circuit models or authored values.
UI adds absolute and relative complex tolerances, interpolation opt-in (off by
default), maximum reference bracket ratio and comparison CSV export.

Per complex entry the inclusive criterion is:

    |Smodel - Sreference| <= absoluteTolerance + relativeTolerance * |Sreference|

All four entries must satisfy it for a compared frequency to be within declared
tolerances. Tolerances are user numeric requirements, not automatically inferred
manufacturer accuracy, instrument error, statistical confidence or metrological
uncertainty. Defaults are 0.01 absolute and 0.05 relative (fraction, NOT percent).

Both real reference resistances must match exactly; no hidden renormalization,
port swaps or polarity changes. External port ordering/polarity is the user's
responsibility. File comments cannot establish circuit-net identity or calibration.

## Matching and interpolation

Default frequency matching finds the nearest reference within relative tolerance
1e-9 using |fref-fmodel|/max(fref,fmodel); lower frequency wins an exact distance
tie. The actual matched frequency is recorded, not rewritten to imply an exact
measurement at the model frequency. Matching tolerance and phase floor are core
options; UI currently uses the documented defaults.

Optional interpolation is linear complex real/imaginary value versus log frequency
between adjacent reference points. Default maximum adjacent frequency ratio is 2;
core bounds are (1,100]. Sparse gaps, unsupported numeric values and extrapolation
refuse. Interpolation can alter resonances/phase/passivity and is not a measurement.
Every interpolated row retains bracket endpoints and explicit status.

Missing model S, failed model frequency, unmatched reference or unsupported
interpolation becomes indeterminate, never a passed comparison or a removed row.
Overall status preserves an observed tolerance exceedance even when other rows are
indeterminate. Otherwise missing comparisons prevent an overall within status.

## Diagnostics and summaries

Each entry retains model/reference complex RI values, absolute complex error,
actual allowed error and within/outside flag. Relative error is undefined at zero
reference or nonfinite ratio. Wrapped signed phase and dB magnitude differences
are descriptive only, not extra acceptance criteria; both are undefined when either
magnitude is at/below phase floor (default 1e-12).

Per-entry summaries are equally weighted over compared frequencies: mean absolute
error, scaled root-mean-square complex error, mean complex difference, worst finite
error/tolerance ratio, witness frequency and counts. They are NOT bandwidth-weighted
integrals, independent statistical trials or evidence of a physical accuracy law.
Zero error with zero tolerance has ratio zero; nonzero error with zero tolerance
has undefined finite ratio and remains outside. Scaled squares avoid needless
overflow. Unsupported accumulation refuses reporting rather than emitting NaN.

CSV includes every frequency status/failure, matching brackets, all compared RI
values, exact tolerances, per-entry summaries and explicit interpretation limits.
It is multi-section, invariant numeric culture with text quoting/formula escaping.

## Reference identity and lifecycle

UI reads the selected file once, limits it to 2 MiB, and records SHA-256 of the exact
bytes used plus filename label. A digest identifies bytes, NOT measurement truth,
provenance, calibration or authorization. Bias, fixtures, temperature, loading and
reference uncertainty may differ; nothing about those conditions is guessed.

The current sweep remains captured while comparing. Shared busy guard prevents
concurrent analyses; runtime epoch/token and captured-sweep identity checks reject
stale publication. Circuit invalidation clears cached comparison CSV. Comparison
does not invalidate/destroy the sweep it needs. Cancellation yields no partial
successful report; I/O/format/tolerance refusals are displayed. No fitting loop,
automatic coefficient edits or silent model import.

## Registered tests — NOT executed

`TwoPortReferenceComparisonTests` is registered in SelfTestHost: exact zero-tolerance
match, known complex mismatch, default unmatched status, explicit geometric-frequency
interpolation, sparse-gap refusal, phase-wrap diagnostic, reference mismatch,
cancellation and qualified export. Tests/docs are excluded from production count.

Source inspection, changed C# syntax parsing, member/definite-assignment scans,
XAML XML/name/handler and diff whitespace checks only. No build, CI, executable
test, external-reference validation, Windows interaction or numerical runtime proof.

## Remaining original scope

This provides a way to expose discrepancies, not a calibrated physics model or
99.99% equivalence certificate. Manufacturer-calibrated materials/semiconductors,
complete thermal/equipment/uncertainty coupling, persisted mechanical routes,
exact PCB clearances, graphics/reference review and integrated Windows acceptance
remain open. No silent reduction of the original acceptance target.
