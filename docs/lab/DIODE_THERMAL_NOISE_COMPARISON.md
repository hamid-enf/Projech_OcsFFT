# Accepted diode thermal equilibrium / paired frozen-temperature noise

## Purpose

This opt-in workflow explicitly connects DIODE_ELECTROTHERMAL_DC.md to restricted
DIODE_DIFFUSION_NOISE.md. It does not implicitly change other analysis temperature
policies or project models. Both thermal and n=1 low-frequency noise assumptions
must be acknowledged in the UI. Physical thermal fields remain explicit user
inputs, without invented theta or calibrated temperature limits.

## Computation

Preflight bounds the entire thermal iteration plus BOTH spectra under a shared
2e8 dense/bias-work estimate. Requires 1..64 n=1 diodes, one thermal specification
per diode, positive finite frequency band, odd 3..4097 samples, 1..128 audit bands
and distinct declared measured/reference nets. Retained dual source-spectral cells
are limited to two million total (one million per spectrum); band/source work is
bounded separately at sixteen million units per audit. Existing individual
thermal/solver/ledger guards also remain.

First solve common diode-only thermal equilibrium. If the actual thermal residual
is not accepted, refuse the combined result; the separate thermal-only button
remains available to inspect diagnostic iteration history. No ambient-only or
partially heated result is published as a completed comparison.

Construct two cloned diode sets, retaining original Is/reference temperature,
ideality and series resistance. Baseline diodes are ALL at ambient, not their
previously configured temperatures. Heated diodes are at each final ACTUALLY
SOLVED thermal temperature, not the unsolved next thermal target. For each set,
solve the same common bias and same diffusion/internal-Rs/physical-resistor noise
spectrum. Every heated diode must reproduce accepted thermal V/I/g to relative
1e-8, with exact configured temperature and matching owner. Failed handoff refuses.

Both spectra use identical frequency samples, output pair, ambient external
resistor temperature and receiver pole. Existing physical resistor/source-Rs
Johnson sources are included, never diode tangent Johnson duplicates. n!=1,
reverse invalidity and vcrit continuation remain unsupported. Configured resistor
thermal feedback refuses; no coupled diode/resistor heating is silently assumed.

## Attribution and export

Retain owner+mechanism stable signed integrated source changes, signed PSD change
at every sample, and paired full band/source audits. Ratios are undefined for zero
baseline or numeric overflow; differences remain signed. Source variance changes
must sum to the total variance change. Independently, the linear-Hz trapezoid
integral of signed PSD changes must close to that same difference. Closure is
normalized against the original positive powers, not a possibly cancelled change.

CSV includes comparison settings/status, every source/frequency/band change,
thermal assumptions and full accepted iteration ledger, BOTH full per-source
spectra, and both complete band audits. Text retains comparison/source/band
summaries and original thermal/model qualifications. Spreadsheet-safe labels and
invariant numeric formatting are retained. Zero-Rs mechanisms remain explicit
zero-valued rows rather than changing attribution identity.

## Interpretation limits

The difference combines changed diode source strength, changed bias and changed
circuit transfer. It does not isolate their individual causal contributions. Even
ambient external resistor contributions can change through altered transfer.
Signed differences are not extra independent noise sources; neither RMS changes
nor signed terms are summed as independent RMS sources.

This is FROZEN-temperature noise around an accepted equilibrium. It is NOT thermal
fluctuation noise, dynamic electrothermal transfer/feedback, mutual thermal coupling,
resistor self-heating, manufacturer calibration, broadband stability or omitted-
noise accuracy certification. The existing generic XTI=3/Eg=1.11eV model, user theta
assumptions and finite low-frequency n=1 diffusion domain remain binding. Sampled
band audits do not prove convergence or absence of narrow unsampled resonances.

## UI, lifecycle and verification

A separate combined run/export pair reuses existing thermal/noise/band controls.
Existing generator/PSU/probe policies, immutable UI request snapshots, shared busy,
cancellation and epoch guards are retained. Both results publish atomically only
after all computation/formatting completes. Invalidation clears export. Inner DC
and dense solves are not themselves interruptible; cancellation is checked between
bounded stages. No scene, original diode temperature or schema24 changes.

Registered DiodeThermalNoiseTests covers the zero-theta identical-spectrum limit,
accepted temperature handoff, signed source and spectral integral closure,
attribution counts, both band ledgers, rejection of nonaccepted thermal state,
cancellation, dual full export and original model/graph immutability. Tests were
written and registered, NOT executed. Source member/assignment, changed C# syntax,
XAML XML/name/handler and diff checks only; no build, CI, executable numerical or
Windows acceptance. The full original laboratory work order remains unfinished.
