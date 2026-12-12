# Joint AC uncertainty campaign — source delivery

## Scope

This continuation adds a coherent uncertainty path on top of the existing biased
AC solver, rather than another independent educational transfer function. The
analysis panel exposes mode, uniform sample count, reproducible unsigned seed,
a coefficient opt-in, run, and full CSV export. Existing source/probe/generator
and power-supply refusal policies remain in force. No project schema change.

The campaign jointly varies supported **declared min/typ/max intervals**:

- primitive R/C/L, voltage/current source DC value, source series resistance;
- seven supported passive equivalent coefficients;
- C/L temperature coefficient (ambient and validity window remain fixed);
- reversible nonlinear storage knee and residual fraction;
- diode saturation current, emission coefficient and series resistance.

No tolerance or probability law is fabricated from provenance quality. Missing
intervals remain fixed. Model validity ceilings, ambient, thermal mounting,
diodes' configured temperature, equipment settings and topology remain fixed.
An explicit ideal passive model does not activate its dormant coefficients.
The UI coefficient switch freezes passive/material/diode coefficients together,
while primitive primary/source/source-resistance intervals remain active.

## Sampling semantics

`AcUncertaintyCatalog` checks unique ownership and exact primitive/ValueMap
agreement before sampling. Both actual primitive stamps and metadata are changed
in each variant; metadata-only sensitivity is not a real circuit variation.
Parameter keys include owner length, owner and field path. Sorting makes sampling
independent of primitive iteration order. Original authored values are not edited.

`AcUncertaintyDesign` supports:

1. Assumed independent uniform declared intervals: 2..256 draws, deterministic
   SplitMix64 sequence, including seed zero. Typical need not equal the uniform
   mean. These are synthetic assumptions, not manufacturer probability data.
2. Joint endpoints: every combination of at most eight independent groups,
   at most 256 samples. No arbitrary subset is selected when the cap is exceeded.

The core API also accepts explicit shared group labels. Members receive the same
normalized interval quantile: perfect positive rank linkage, not an arbitrary
correlation matrix. The UI currently uses independent groups only. With no varying
supported intervals there is a single typical sample, not a claim of zero real
uncertainty. Endpoint quantiles summarize deterministic corners; they are not
confidence levels. Nonlinear extrema can be inside the intervals.

## Solver and refusal accounting

Each sample reconstructs passive/temperature/storage/diode models, recompiles
parasitics, and obtains a fresh diode/material DC operating point before AC
linearization. Purely linear AC does not acquire an unnecessary DC solvability
requirement. The typical baseline is solved separately and must succeed.

Source DC interval sampling affects bias, not independent AC drive magnitude.
Explicit peak drive maps are copied and recorded; unlisted sources have zero AC.
Legacy null maps retain the existing 1 V per voltage source convention, with
nonzero current-source refusal. The measured quantity is differential net voltage.

Invalid combinations and solver refusals remain numbered rows with their sampled
assignments and failure reason. They are not retried, replaced or assigned zero
output. Statistics use successful samples only and explicitly warn about selection
bias if any draw fails. A failed baseline refuses the whole campaign.

Magnitude statistics include observed min/max, arithmetic mean, sample standard
deviation and linearly interpolated empirical P05/median/P95. Complex real and
imaginary means avoid averaging wrapped phase. All response components are
retained per row. Accumulation overflow is refused rather than reported as a
finite-looking result. No yield, accuracy, worst-case or calibration certificate.

## Bounds and UI lifecycle

Catalog: at most 128 varying supported parameters. Campaign: conservative dense
matrix/topology work heuristic, including possible parameter-activated branches,
with a 200 million score cap. This heuristic is not a wall-clock guarantee or a
benchmark. Existing solver limits still apply. Large campaigns may require fewer
samples or fewer uncertain groups and are explicitly refused, not truncated.

Run captures graph, authored primitives, diode list, values, drive map, ambient,
probe load and selected nets before worker dispatch. Runtime invalidation cancels
pending campaign publication and clears prior CSV. The runtime epoch and token
are checked before publishing. The shared analysis busy guard prevents overlapping
campaigns. Cancellation is checked between solves, not inside every matrix solve;
a currently executing solve can delay cancellation. CSV write failures are shown.

Parameters/model objects follow the existing domain object sharing convention;
this API is not a general thread-safe store for concurrent external mutation of
ParameterSpec validity metadata. Do not mutate domain metadata concurrently with
a campaign. UI authored edits replace state and invalidate publication.

## Reports and export

The text report includes baseline, successful/refused counts, assumptions, sampled
intervals/units/provenance/groups, held-fixed notices and every refusal. CSV contains
mode/seed/frequency/ambient/net pair/excitation, parameter declarations and every
sample assignment alongside real/imaginary/magnitude/phase or explicit failure.
Numeric formatting is invariant; text cells are quoted and spreadsheet formula
prefixes escaped. CSV has documented metadata and separate parameter/response
sections, not a single rectangular table. Export is for the current captured
campaign, not a live continuously updating analysis.

## Registered tests — NOT executed

`AcUncertaintyCampaignTests` is registered in `SelfTestHost`:

- analytic independent divider corners (0.45..0.55 V) and shared-quantile matched
  ratio (0.5 V), including original-value preservation;
- seed-zero determinism, changed seed, interval inclusion and ordering invariance;
- joint ESR, nonlinear knee and diode Is reconstruction and biased AC variation;
- coefficient opt-out;
- one unsupported reverse-bias endpoint retained among successful samples;
- export metadata/status and non-English culture, cancellation and sample bounds.

Only source inspection, syntax parsing, member/definite-assignment scans and XML
checks were performed. No build, CI, executable tests, Windows UI interaction,
solver runtime validation or performance measurement was performed. These checks
do not prove compilation or the numerical expectations of the registered tests.

## Full-scope work still open

Manufacturer-calibrated material losses/hysteresis, semiconductor charge/recovery/
avalanche, general covariance models and uncertainty attribution, electrothermal
uncertainty coupling, full equipment uncertainty, persisted mechanical route
application, exact-solid PCB clearances, graphics/reference review and integrated
Windows acceptance remain outside this package. This is not overall project
completion and carries no overall completion percentage.
