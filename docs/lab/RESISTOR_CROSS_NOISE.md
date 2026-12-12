# Two-output resistor noise cross spectrum

## Source delivery

Adds cross-spectrum, coherence and differential-noise integration using the
existing resistor-noise transfer plan, rather than treating two observations of
the same primitive noise source as independent. No schema change. The plan is
extended through a partial class; existing one-output methods are unchanged.

Output 1 is the selected measured/reference pair. Output 2 uses two exact net IDs
in the panel, with a helper to copy measured/reference. The common noise point
count, AC sweep band, optional resistor thermal equilibrium and output-1 receiver
pole are reused; output 2 has its own ideal receiver pole. Independent signal AC
phasors are zero. Configured DC source values remain for supported local bias.

## Mathematics and conventions

For each independent physical resistor-noise source n, the actual linearized
network is solved at each frequency for both differential observations. One-sided
input PSD Sn and complex transfer functions H1n/H2n give:

- S11 = sum Sn |H1n|^2; S22 = sum Sn |H2n|^2;
- S12 = sum Sn H1n conjugate(H2n), S21 = conjugate(S12);
- difference PSD = sum Sn |H1n-H2n|^2, accumulated **directly** to avoid cancellation
  of nearly equal auto/cross powers;
- magnitude-squared coherence = |S12|^2/(S11 S22), undefined at zero auto power.

Cross phase is phase output 1 minus phase output 2 under this convention. It is
undefined at zero cross spectrum. Auto/differential amplitude spectral densities
are square roots of their PSD in V/sqrt(Hz). Identical outputs with identical
receivers cancel within this model; polarity reversal changes cross sign and
quadruples differential variance for perfectly opposed copies. This is not a
real scope common-mode rejection or calibration certificate.

Each receiver applies complex H=1/(1+j f/fc), or unity for pole 0. Stable ratio
forms avoid squaring extreme f/fc. Phase is retained: different receiver poles
can produce differential noise even when observing the same physical net pair.
These are analytic receiver weights, not the full scope acquisition pipeline.

Trapezoidal integration is over **linear Hz**, using an odd logarithmic sample grid
and a nested coarse grid for a differential-variance diagnostic. Fine/coarse
variation is not a rigorous quadrature/model error bound. No DC-to-infinity
extension or adaptive resonance guarantee.

Zero-lag real-process covariance is Re(integral S12 df). The imaginary integral is
exported as quadrature spectral information, not imaginary real covariance.
Integrated correlation uses real covariance / (RMS1 RMS2), not averaged coherence.
Independent source variances/covariances add; RMS contributions do not.

## Numerical diagnostics and refusals

`NoiseCovarianceDiagnostics` normalizes the Hermitian covariance before eigensolving
and checks direct differential power against S11+S22-2Re(S12). It is applied at every
frequency and to integrated values. Inconsistency below -1e-8 normalized Hermitian
eigenvalue or above 1e-8 normalized identity discrepancy refuses the spectrum.
These are numerical consistency policies, not physical accuracy tolerances.

Coherence excursions up to 1e-8 in normalized cross amplitude are clipped to one;
larger excursions refuse. Integrated real correlation uses the same small numeric
allowance. Zero normalizations remain undefined. Nonfinite powers, transfers,
accumulations and nondistinct frequency grids refuse, never silently substitute
zero or resample. Both output pairs are validated even if no physical noise sources
exist. No partial-band successful report is published on failure/cancellation.

## Physical source scope

Source list, resistor temperatures and biased transfer circuit are reused from the
existing `ResistorNoisePlan`. Positive physical R uses Norton 4kT/R; source series R
uses 4kTR. Diode differential resistors are not physical Johnson sources. Optional
configured resistor DC equilibrium remains frozen through AC/noise. Unbound
resistors and source Rs stay at ambient under the existing policy.

No diode shot/flicker, resistor excess noise, correlated microscopic sources,
quantum correction, semiconductor charge/recovery, ADC quantization, stochastic
thermal feedback, measured channel crosstalk or total-noise guarantee. Independent
primitive sources can still create correlated output observations; output correlation
must not be mislabelled primitive source correlation or causation.

## Lifecycle, budget and export

Whole-band work score includes two transfer solves per source/output validation
per frequency and is capped at 200 million. Existing bias budget also applies.
Odd count 3..4097; cancellation before/between frequency/source solves. Individual
matrix solves are not interruptible. UI snapshots inputs, applies existing probe/
generator/PSU policies, shares the busy guard, and checks epoch/token before publish.
Runtime invalidation clears the cached CSV. Export I/O errors are shown.

CSV retains output polarity, receiver poles, ambient/equilibrium, all autospectra,
complex cross spectra, coherence/phase, differential ASD/PSD, cumulative integrals,
per-source variances/cross integrals and covariance consistency metadata. Invariant
numbers, quoted text, spreadsheet-prefix escaping; multi-section CSV, not a single
rectangular table. Domain validity metadata follows existing shared-object rules;
concurrent external mutation is unsupported.

## Registered tests — NOT executed

`ResistorCrossNoiseTests` is registered in SelfTestHost: analytic flat resistor
integral, identical/reversed outputs, independent resistor islands, unequal complex
receiver poles, covariance diagnostics, cancellation, invalid point count and
qualified export. Source scans/syntax/XML/diff checks only; no build, CI, executable
numerical tests, Windows interaction, performance measurement or runtime proof.

Remaining original scope is unchanged: calibrated semiconductor/material physics,
complete equipment/thermal/uncertainty coupling, persisted mechanical routes,
exact PCB geometry, full graphics/reference review and Windows acceptance remain
open. This package does not imply total-project completion.
