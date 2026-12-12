# Mixed thermal/noise operating map

## Purpose and verification status

Connect common resistor/diode electrothermal equilibrium to attributed resistor
Johnson and restricted n=1 diode diffusion/internal-Rs noise, across the explicit
ambient/bias grid introduced by ElectrothermalMap. Older noise menus remain scoped
as before; no silent temperature mutation or replacement of legacy workflows.

Source implementation only. New MixedNoiseMapTests registered, NOT executed.
No agent build, CI, executable tests or tools/static_checks.py. Previous owner
2806/0 section result does not cover this or the preceding operating-map package.
WPF visual interaction, runtime numerical results and master suite remain open.

## Physical emitters and ownership

Physical resistor Norton density: 4*k*T/R A2/Hz. Configured thermal MAIN resistor
primitives use the accepted owner temperature and accepted resistance. Other
physical resistor branches (including package parasitics) stay at scenario ambient;
no package-wide temperature coupling inferred. Positive source series resistances
use 4*k*T*R V2/Hz with unit source-voltage transfer, at scenario ambient. Ideal
zero-ohm resistors produce no Johnson source. A physical current-source SeriesResistance
is not invented into a voltage-source equivalent; only existing supported physical
noise mechanisms are included.

Diode derivatives participate in transfer but are NOT additional thermal emitters.
Exactly n=1 required before thermal solving; no invented Fano/recombination factor.
At common solved bias use existing DiodeDiffusionNoise law: 2*q*(If+Ir), not
2*q*abs(net current). At zero net current both carrier directions remain. Junction
shot density is converted to terminal-equivalent current density including diode
internal Rs attenuation. Internal Rs Johnson density is included once in terminal-
current equivalent form, NOT also as an independent physical external resistor.
Carrier/junction/terminal/DC readbacks retained in cold/hot spectra and CSV.

Each scenario reuses a complete independently accepted operating-map equilibrium.
Two fresh common DC solves at ambient-clamped and accepted temperatures construct
the noise transfer networks; hot powers/voltages/currents must reproduce accepted
mixed equilibrium. Nonlinear storage and diode tangents share that common bias.
No Shockley vcrit linear continuation interpreted as carrier physics.

Classical, one-sided, mutually uncorrelated PSD only. No flicker, resistor excess,
avalanche, recombination, correlated, quantum or dynamic thermal-fluctuation noise.
Existing generic diode thermal scaling and material validity limitations remain.
Explicit G links/surface losses affect equilibrium; effective-theta surface double-
counting warning remains. Not a calibrated manufacturer model or noise accuracy claim.

## Four-spectrum accounting

At every frequency retain all source/mechanism cells for:

- CC: cold electrical transfer, cold source-law density (ambient-clamped reference).
- CH: cold transfer, hot source-law density.
- HC: hot transfer, cold source-law density.
- HH: hot transfer, hot source-law density (accepted heated result).

Only TWO transfer networks are solved. Four accumulators reuse their gains with
the corresponding white input densities. Crossed cases are NOT additional
physical equilibria. Other independent sources have explicit zero AC drives for
all noise-transfer solves; the operating map's signal phasor is not noise power.

Symmetric signed decomposition:

    source-law allocation = ((CH-CC)+(HH-HC))/2
    transfer allocation   = ((HC-CC)+(HH-CH))/2
    sum = HH-CC

This is descriptive, order-symmetric numerical accounting, NOT causal attribution,
independence, additive physical uncertainty or separately realizable heating paths.
Source law includes temperature, resistor values, carrier-bias changes AND diode
internal-Rs terminal conversion; it must not be labelled temperature-only effect.
Negative allocations are allowed and must not be clipped or RSS-combined.

Closure required at individual source, frequency, integrated total and retained
sub-band levels. Normalization uses original nonnegative powers, not tiny cancelled
signed delta. Zero reference variance yields undefined ratios, never infinity/fake
percentage. Retained factorial cells checked against input-density ratios; physical
Johnson input laws replayed from stored T/R before export.

## Frequency integration, limits and grid diagnostics

Reuse explicit positive operating-map band, now requiring odd 3..257 samples and
strict stop > start. Trapezoidal quadrature in LINEAR frequency on log-spaced nodes.
Nested every-second-point coarse comparison is an observed difference, not rigorous
quadrature error or physical model error. Ideal optional receiver uses |H|2 of one
first-order pole, identically on all four combinations; zero explicitly disables.
Not a scope acquisition, anti-aliasing, sampled-noise or calibrated receiver model.

Equal-log audit partitions retain ambient/hot source audit plus all four variances
and signed allocations in each band. User limit edges may be off-grid: clip each
piecewise-LINEAR PSD segment and integrate analytically. Never interpolate ASD or
log-frequency PSD. Bound is inclusive maximum RMS over a contained band. No
continuous ambient/bias certification. No limits means vacuous sampled pass.

Per-two-interval heated-PSD diagnostics retain midpoint chord deviation, optional
relative deviation, optional log slopes, local fine/coarse integrals and signed
difference. Sum absolute local differences exposes cancellation hidden by global
fine/coarse cancellation, but cannot detect a feature missed by BOTH grids.
No adaptive solver or convergence/error guarantee is implied.

## Signal/noise readback and neighboring samples

Operating map's explicit peak sine response at EACH frequency is individually
converted to signal RMS (peak/sqrt(2)) and weighted by the SAME ideal receiver.
Divide its mean-square voltage by total noise variance in the requested finite
band. Not simultaneous multitone power, noise figure, input-referred noise,
phase noise, total DC-to-infinity SNR or amplitude-validity certificate. Zero
noise gives undefined ratio; zero/nonpositive power ratio has no finite dB value.
AC drive power still does not heat the thermal equilibrium.

Group variance/allocation into thermal-owner physical Johnson, unbound physical
Johnson, diode diffusion and diode internal Rs, with closure to heated variance.
Track changes of largest heated source between adjacent frequency samples, not
solved crossover points; exact ties retain stable first source, all-zero has none.
Neighboring ambient/bias samples retain RMS/variance changes, secants, ratio and
noise-limit-status changes; not differential sensitivity, monotonicity or a bound.

## Settings grammar and UI

Use existing explicit operating-map request for source/ambient/bias/band/AC drive.
Thermal specification, G links and surface requests remain separate shared inputs.
Noise settings require BOTH rows, with no silent receiver default:

    receiver|0
    bands|4
    limit|experiment-bound|15|25|1e-6|Explicit user RMS criterion

Limit row optional/repeated: name|start Hz|stop Hz|maximum RMS V|basis. Bounds must
lie inside requested band. <=16 unique limits, 1..32 audit bands. Invariant SI;
strict fields, unknown/duplicate singleton refusal; <=32768 chars/64 lines; load
file <=128 KiB followed by parser bounds. Formatter reparses canonical output and
refuses lossy pipe/newline/trim-sensitive text. Examples are NOT physical defaults.

Shared worker uses snapshot/busy/cancel/epoch lifecycle, with request/settings
edits invalidating pending/current result. Separate noise-settings load/save;
full result uses existing thermal export or dedicated snapshot viewer. Viewer
selects scenario/source, all four source spectra, emitter temperatures/densities,
signed source changes, frequency totals, band partition, RMS limits, mechanism
groups, sine/band-noise readback, dominance brackets, grid shape and neighbors.
Already-open windows are historical result snapshots, not live project state.

CSV retains every factorial source/frequency cell, carrier details, emitter basis,
all summaries/limits/shape diagnostics, AND full underlying operating-map report
with accepted thermal histories/material assumptions. Text cells quoted/formula-
escaped, numbers invariant. No project schema change (24).

## Bounded execution and tests

Preflight n=1, odd band, contained limits, worst compiled source/order counts,
shared complete thermal/AC/noise dense work <=2e8. Four-spectrum source cells
<=1 million across scenarios, source/grid/band audit schedule <=16 million,
<=4096 sources per spectrum. Prior operating-map equilibrium/history budgets
also apply. Work is an estimate, not a CPU runtime guarantee. All-or-nothing
publication on thermal/model/range/solve/cancellation failures, no skipped points.

Registered tests (NOT run): independent equilibrium 4kT/G oracle for physical R
parallel to zero-net-current diode, no tangent Johnson duplication, bidirectional
carrier shot density, zero Rs identity, unchanged cold/hot factorial spectra,
clipped flat-PSD bands, signal RMS and finite-band ratio, group/grid diagnostics,
request roundtrip and formula escaping, actual resistor-owner heating, signed
allocation closure and adjacency, common receiver attenuation, cancellation,
missing/duplicate receiver, duplicate/out-of-band limits, n!=1 refusal, original
source/model/graph immutability and retained-result corruption detection.

Original scope remains open: full semiconductor charge/recovery/avalanche physics,
calibrated material/equipment models, electrical/thermal dynamic response, spatial
models, broader routing/graphics acceptance and full master test/Windows review.
