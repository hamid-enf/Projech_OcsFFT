# Actual nested-grid diffusion/Johnson noise refinement

## Purpose and scope

Unlike NOISE_BAND_AUDIT.md postprocessing, this workflow performs new deterministic
bias and AC transfer solves at every requested nested logarithmic grid level.
It retains the original acknowledged n=1, exponential-region, memoryless
low-frequency diode model and physical resistor noise restrictions. It does not
add charge dynamics, avalanche, flicker, thermal coupling or calibration.

## Schedule and refusal guards

`NoiseRefinementSettings` requires odd 3..1025 initial points, 3..5 maximum levels,
1..128 audit bands, relative tolerance strictly in (0,1), and nonnegative finite
absolute variance tolerance in V^2. Each next grid has 2*N-1 points, at most 4097.
The entire planned schedule must have <=8191 samples. Invalid schedules refuse
before solving, rather than silently reducing the requested work.

The public runner compiles physical material topology to estimate whole-schedule
bias/dense solve work, not only the final level: the shared cap is 2e8 estimated
units, four million scheduled spectral source cells and sixteen million
finest-grid band/source/point units. Individual solver and ledger caps also remain.
These are bounded-work guards, NOT measured duration or performance guarantees.

Every completed level receives the full band ledger closure checks. Frequencies
at shared even-index nodes must match to relative 1e-12. Total AND per-source PSD
must reproduce to relative 1e-8. Source identities, receiver, observation nets,
ambient and diode bias readbacks must remain unchanged; changed shared results
are a comparison failure, not a quadrature convergence measurement.

## Comparison rule and stopping

At each adjacent pair, compare integrated total variance, each source variance,
each log-band variance and every band/source variance separately:

    abs(fine - coarse) <= absolute_V2 + relative * max(coarse, fine)

All rows must pass. Two consecutive passing comparisons are required to stop;
the first baseline is not a pass. A failed comparison resets the streak. Reaching
the requested maximum without a streak is explicitly reported as NOT met, while
retaining the finest complete spectrum. The absolute tolerance applies to each
quantity, not a summed global error allowance; too loose a value can hide weak
sources. Default absolute tolerance is zero.

The report records actual solves, planned schedule, every comparison (including
passes), embedded quadrature differences and shared-node diagnostics. Text limits
failed-row details to 24 per level; CSV retains all rows. The finest complete raw
spectrum and full band audit are included in the same export. Coarser raw spectra
are released; their integrated quantities are retained in the comparison ledger.
All labels are spreadsheet-safe; floating-point fields use invariant culture.

## UI and lifecycle

The diffusion-noise panel exposes maximum levels (default 3), relative tolerance
(default .01), absolute variance tolerance (default 0), and a separate solve button.
Existing noise sample count becomes the initial grid; default 257 gives
257/513/1025. Log-band count is shared with the band audit. Execution uses the
existing snapshot, busy, cancellation, epoch, probe, generator and PSU policies.
Results and exports publish together only after the worker completes. Cancellation,
refusal or solver failure does not publish a partial new result. Controls are
analysis requests, not newly persisted circuit physics; schema stays 24.

## Interpretation

Repeated grid stability is evidence about only the sampled included model, NOT a
guaranteed quadrature error bound or a physical accuracy claim. A narrow resonance
can fall between every grid. There is no extrapolation, Richardson order claim,
automatic band extension or assertion that omitted physical noise is negligible.
Zero included power may pass the change rule without proving a noiseless circuit.
The explicitly qualified label is `RepeatedGridStabilityObserved`, not `Converged`.

## Verification status

Registered NoiseRefinementTests exercises actual schedule invocation counts using
analytic spectral fixtures, baseline/streak semantics, early stop, unresolved
curvature, zero-power ratios, schedule refusal, shared-node/source identity
refusal, cancellation and complete qualified export. Tests were written but NOT
executed. Source member/assignment checks, changed C# syntax trees, XAML XML/names/
handler inspection and whitespace checks only. No build, CI, executable numerical
validation or Windows interaction acceptance was run. Full original work order
remains unfinished.
