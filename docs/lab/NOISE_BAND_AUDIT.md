# Attributed sampled-noise band audit

This package postprocesses the existing restricted diode diffusion/physical
resistor spectrum. It does not add noise physics or solve additional frequencies.
The original bias, temperature, independent-source, receiver-pole and n=1 validity
restrictions remain unchanged. No global realism or completion claim is made.

## Implemented

`NoiseBandAudit.Create` snapshots and validates ordered positive frequencies,
finite nonnegative PSD, unique owner/mechanism attribution, every pointwise source
sum, every source integral and every cumulative total. Incomplete or inconsistent
ledgers refuse. Cancellation is checked before publication and during work.

Up to 127 strictly interior ordered edges partition the entire sampled band.
PSD is interpolated linearly in **Hz**, not logarithmic frequency or amplitude.
Each clipped segment is integrated exactly for that interpolant. Every band keeps
all source variances and fractions; zero-power fractions are undefined. The sum
of band variances must close to the original integral. RMS values never add.

Power quantiles invert the monotone integral using normalized bracketed bisection,
including rising/falling ramps and flat spectra without a subtractive quadratic
root. These are modeled power percentiles, NOT statistical confidence intervals.
Zero-power spectra have undefined quantiles. The power centroid uses the exact
first moment of each linear PSD segment. Peak-equivalent width means finite-band
variance divided by the maximum *sampled* PSD, not receiver ENBW.

`Logarithmic` supplies equal log-width bands. `EqualPower` supplies numerically
inverted equal modeled-power bands, refusing zero power or collapsed boundaries.
The UI exposes 1..128 log bands (default 8) in the existing acknowledged diffusion
noise workflow. The audit runs in the same cancellable worker and is published
atomically with its underlying report under the existing epoch/busy guards.
CSV export includes both original qualified spectrum and the full audit.

## Grid review, not convergence

Every original frequency interval retains its integrated power fraction, endpoint
contrast, natural-log frequency width and a suggested geometric midpoint. A review
flag means contrast >0.5, power fraction >0.1, or frequency ratio >2. These explicit
heuristics are NOT truncation-error estimates or a convergence test. No midpoint
has actually been solved. A narrow unsampled resonance may escape all flags.
Text limits detailed review rows to 32; CSV retains every interval and every
band/source pair. Labels are spreadsheet-safe and numbers invariant-culture.

## Resource limits and verification status

2..4097 points, 1..4096 sources, at most two million spectral cells, up to 128 bands
and 129 quantiles, and at most sixteen million band/source/point work units. Finite
arithmetic, point ordering, edge ordering, attribution and integral closure are
mandatory. No extrapolation, silent clipping of negative PSD, or partial report.

Registered `NoiseBandAuditTests` covers off-grid clipping, analytic ramp/flat
quantiles and centroids, equal-power partitions, zero power, boundary rejection,
cancellation, inconsistent ledgers and qualified CSV. These tests were written,
NOT executed. Only source parsing/member/assignment, XAML and diff checks were
performed; there was no build, CI or runtime numerical/Windows acceptance.
