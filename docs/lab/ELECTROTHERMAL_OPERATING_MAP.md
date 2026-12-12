# Mixed electrothermal operating map and frozen-temperature AC

## Delivery and verification boundary

This package connects accepted COMMON resistor/diode thermal equilibrium to a fresh
common small-signal electrical linearization, over an explicit Cartesian grid of
ambient and one independent source's DC value. Each scenario retains both the
ambient-clamped and self-heated response on exactly the same frequency grid and
with exactly the same explicit AC drive.

Source implementation only. Registered ElectrothermalMapTests are NOT executed.
No agent build, CI, executable test or tools/static_checks.py was run. Owner's
previous 2806/0 result applies to the previous 71-case laboratory section, NOT this
new code or the full master test suite. WPF interaction and numerical execution
remain unverified. No project-schema change; request files are analysis inputs.

## Why a separate workflow

Existing mixed equilibrium, local thermal derivatives and pulse evolution did not
automatically feed their per-owner temperatures into ordinary AC/noise workflows.
This workflow intentionally closes the frozen-temperature AC part of that gap;
it does NOT silently change older AC/noise menus. It does NOT add electrothermal
modulation of AC admittance, thermal noise fluctuation sources or a new electrical
transient method.

For each independently started scenario:

1. Snapshot nets, primitives, values, diodes, thermal specifications, links, surfaces.
2. Override selected independent source DC in analysis-only primitive AND value copy.
   Original source, coefficient provenance/validity and original graph remain intact.
3. Compile passive material models at scenario ambient. Other configured source DC
   values remain unchanged. Source axis unit must match V or A before thermal solves.
4. Solve common mixed equilibrium, including explicit conduction and surface losses.
   Reject unaccepted residual, invalid temperature/model or electrical solve.
5. Clamp all configured thermal owners at scenario ambient and solve a fresh common
   electrical DC. This is the reference, not arbitrary stored diode temperatures.
6. Freeze all configured thermal owners at accepted temperatures and solve another
   fresh common DC, including common diode and nonlinear-storage derivatives.
7. Require powers and terminal voltages/currents to reproduce accepted equilibrium
   to relative 1e-8 (voltage/current normalization floors 1e-12 V/1e-15 A).
8. Solve paired AC at every explicit frequency. Selected source has the given peak
   complex phasor; ALL other source AC phasors are explicitly zero, not legacy 1 V.
9. Compute signed power changes, complex response differences, floor-qualified
   ratios/dB/principal wrapped phase. Evaluate only explicit user limits.
10. Build sampled extrema and same-axis adjacent margin secants/transitions. Recheck
    retained ledgers before text/CSV publication; cancellation publishes nothing.

Cold and hot use the same DC inputs and AC phasors. AC perturbation power is NOT
added to thermal equilibrium: user must justify small-signal amplitudes. The map
is not suitable for large-signal self-heating by the AC drive.

Unconfigured passive parts remain at scenario ambient. Main thermal resistor
resistance uses its declared TCR/lump semantics. Internal series/parallel parasitic
resistors are not automatically made thermally coupled; no scene/package geometry
inference. Diodes retain generic XTI=3/Eg=1.11eV scaling and existing constitutive
restrictions; vcrit continuation is explicitly refused as physical operating bias.

## Strict request grammar

Rows use pipe separation; numbers invariant SI, comma-separated axes. Blank and
comment rows allowed. Required singleton fields:

    source|v1
    ambient|20,25,30|Explicit laboratory ambient sweep assumption
    bias|V|0.05,0.1|Analysis-only independent DC source values
    band|10|1000|9|1e-12
    drive|0.001|0|Small peak perturbation assumption

The shown source id/values are examples, NOT defaults or calibrated inputs. Select
an actual unexpanded independent source. Current-source axis uses A. Drive has
real and imaginary peak V/A components independent of DC bias. A nonzero explicit
phasor is required. No implicit drive on additional sources.

Optional repeated limits:

    limit|junction-temperature|TemperatureKelvin|d1|-|330|User experiment bound
    limit|thermal-response-change|RelativeComplexChangePercent|-|-|5|User comparison threshold

Metrics: TemperatureKelvin, RiseKelvin, DissipationWatts (require configured thermal
owner); OutputMagnitudeVolts, ComplexChangeVolts, RelativeComplexChangePercent
(require owner '-'). Bounds are inclusive finite min/max; '-' means absent, at
least one bound required. Exact enum names required, numeric enum values refused.
Limit names unique. Basis is required, not a calibration claim. Relative change
is delta complex magnitude / ambient response magnitude *100, NOT an accuracy or
uncertainty number. Floor applies to reference ratios and both amplitudes for
phase/dB; missing data does not pass. No user limits means vacuous pass, prominently
qualified rather than presented as engineering acceptance.

Strict increasing explicit axes (<=32 each), Cartesian product <=128; no duplicate
coordinates. Ambient above absolute zero and <=2000 K, further limited by physical
model validity. Bias magnitude <=1e9 SI. Logarithmic positive frequency grid <=257
points; one point requires equal start/stop. Frequency endpoints exact; collapsed
floating-point frequencies refused. Paired observations <=16384, limits <=32.
Text <=65536 characters/128 lines, file <=256 KiB. Canonical formatter refuses
lossy pipe/newline/trim-sensitive field encodings and reparses its output.

## Resource and failure policy

Preflight source identity/type/units/value validity, all ambient diode ranges and
limit thermal owner membership. Then bound COMPLETE scheduled equilibrium + two
common DC + paired AC dense work to 2e8 using worst compiled matrix order and
conservative diode expansion allowance. Dense work is an estimate, not elapsed
CPU guarantee. Retained equilibrium node/iteration rows <=65536; conservative
thermal topology-history schedule <=4194304. Every scenario must complete, no
skip-on-error or interpolation over failures. Thermal nonconvergence is a numerical
refusal, not physical instability evidence. No warm-start branch tracking,
hysteresis, multiple-equilibrium or global runaway search.

## Reports and sampled-grid viewer

Shared analysis worker uses existing snapshot/busy/cancellation/epoch lifecycle.
Request editing cancels/invalidates a pending map. Request load/save separate from
thermal specs/links/surface inputs. Complete CSV is exported by existing thermal
export or grid viewer. Do not confuse request-save with result-save.

Viewer displays one button per EXACT Cartesian sample: user-limit status or a
selected owner thermal scalar/selected frequency response scalar. No interpolated
surface. Selected point tabs expose all thermal observations, all complex response
samples, limits and adjacent edges; complete original equilibrium assumptions/history
are available in readback/CSV. Viewer is a read-only result snapshot, not a live
instrument/project view; an already-open window remains a historical snapshot if
the main project changes.

Text includes at most first three responses per scenario to bound readback; all
samples used in diagnostics and retained/exported. CSV contains bases, all scenario
coordinates, common-bias residuals/reproduction error, full cold/hot R or diode g,
thermal power/heat ledgers, paired complex phasors, limits, extrema and edges, plus
all original equilibrium history/model/source bases per scenario. Textual CSV
cells are quoted/formula-prefixed; numbers invariant. Principal phase change is
in (-180,180], not unwrapped phase/group delay.

Limits and extrema apply only at sampled conditions/frequencies. Same-sign edge
margins cannot exclude interior failure/touch/multiple crossings. Opposite signs
produce a LINEAR ESTIMATE, not a newly solved crossing or a certified interval.
Worst-frequency identity can switch along an edge. No continuous safe-area,
monotonicity, physical stability or manufacturer-calibrated performance claim.

## Registered test coverage (not run)

Analytic heated-TCR resistor power/temperature and independent complex loaded RC
transfer at each sample; explicit source DC vs AC independence; heated diode tangent;
common-bias reproduction; Cartesian identity/solve counts; sampled limit margins
and ambient transition estimate; request roundtrip; full report qualifications;
source/value/diode/net immutability; below-floor undefined limits; cancellation;
duplicate axes/request fields; incompatible one-point band; zero drive; numeric
metric names; source-unit mismatch; retained DTO corruption detection before export.

Future original-scope work remains: dynamic electrothermal electrical response,
full semiconductor charge/recovery/avalanche, calibrated equipment/material models,
full transient coupling, broader graphics/routing acceptance and master test run.
