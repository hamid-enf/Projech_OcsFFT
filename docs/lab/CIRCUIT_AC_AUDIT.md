# Whole-circuit AC audit: passive effects, primary corners, resistor noise

Implementation continuation after 98d9d0d. Source-only verification; NO executable
acceptance. Schema remains 24. This is not a full-laboratory completion certificate.

## End-to-end path

Circuit Analysis now has a whole-circuit audit button, cancellation, and a text
export button. Work uses captured graph/netlist/value/diode/excitation snapshots
on a background task. Runtime epoch invalidation cancels the audit and invalidates
its export. No stale result is published after a document reset/edit. The exported
text includes its captured excitation settings, not whatever was typed later.

Core `CircuitAcAudit` compiles the actual passive network at the stated ambient,
solves common diode/material DC bias for the local AC baseline, then performs:

1. Every configured nonideal passive owner's supported one-at-a-time ablations,
   ranked together by absolute complex output change, with component ownership.
2. Joint primary R/C/L min/max endpoint enumeration for <=6 uncertain primaries
   (up to 64 combinations), independently recompiled/rebiased for each sample.
3. Output-referred one-sided classical resistor Johnson noise density at this
   frequency, through the actual linearized network and source impedances.
4. Visible provenance/parameter intervals, model coverage and omissions.

The single-part report remains available. There is no inference that an all-ideal
row is a measured error, that rows add up, or that an omitted phenomenon is small.
Failed individual corners/ablations remain visible, not silently discarded.

## Johnson noise is actually propagated, not a display coefficient

For every positive physical resistor in the compiled network, use an independent
Norton source with Si = 4*k*T/R A^2/Hz across its actual terminals. Obtain its complex
output transimpedance by solving a unit current test source while all independent
signal sources have zero AC. Contribution is |Zout|^2*Si V^2/Hz.

For source series resistance Rs, excite the actual voltage-source branch with a
unit voltage and multiply |H|^2 by 4*k*T*Rs V^2/Hz. That resistance is already in
the branch equation; it is not stamped twice. Distinct uncorrelated PSDs sum; the
reported output amplitude spectral density is sqrt(sum PSD), in V/sqrt(Hz).

The resistor list is from the compiled PHYSICAL network, not the biased diode
linearization: a diode's incremental resistance is NOT treated as an equilibrium
Johnson resistor. Expanded ESR/DCR, dielectric absorption/leakage, supplied wire,
contact and probe resistors participate when present in the netlist. An explicit
ideal zero-ohm short has zero thermal noise, not the noise of its numerical finite
short conductance. Ideal signal sources have no invented noise of their own.

All resistor temperatures are UNIFORM AMBIENT. This calculation does not run a
DC electrothermal equilibrium, inherit a transient thermal state, integrate noise
over a bandwidth, simulate random transient samples or certify temperature fields.
Shot/flicker/excess/dielectric/core noise, diode charge noise, noise correlations,
quantum/high-frequency corrections and manufacturer calibration are NOT included.
A failed noise transfer marks the overall noise result incomplete/NaN; successful
partial rows can remain diagnostic but are not published as a complete total.

## Uncertainty sample semantics

Endpoint enumeration varies primary nominal R/C/L only, jointly. Values must have
finite ordered supported intervals. Primitives and declared primary values must
agree, otherwise the audit refuses rather than comparing different circuits.
Every corner updates BOTH the primitive actually stamped and the ValueMap entry:
changing only a value-map entry would not change PassiveNetwork's primary stamp.
The original netlist/value map remains unchanged.

More than six uncertain primaries reports an explicit enumeration refusal while
the rest of the audit may still be useful. It does NOT silently choose the first
six. If no interval is declared this is reported, not presented as zero uncertainty.

Corners are sample points, NOT a guaranteed output interval: nonlinear bias,
resonance and coupled parameters can attain extrema inside the parameter domain.
No distributions, probabilities, confidence percentages, correlations, arbitrary
Monte Carlo claim or complete worst-case bound is inferred. Parasitic/material/
source/diode coefficient tolerances remain held at typical values and are listed
as outside this enumeration's scope. Ambient is a declared condition, not sampled.

## Work/refusal and cancellation

A whole-run dense-solve estimate covers the sum of ablations, primary corners,
noise transfers and baseline bias work before numerical solves. It includes a
heuristic diode iteration multiplier. It is not a wall-clock/runtime guarantee.
Cancellation is checked between work units, not inside every LU or Newton solve;
no partial successful audit is returned when cancellation is observed. UI ignores
results from obsolete epochs. A source/model edit cannot rewrite an already
captured report's excitation label.

## Compatibility correction found during source review

PassiveNetwork emits exact zero-current owner-keyed readout branches. Legacy AC
previously refused EVERY current source, which also refused these harmless
readouts for nonideal models. Null/legacy excitation now permits exact-zero DC
current/readout sources as zero AC while still refusing a NONZERO current source
whose AC drive was never specified. Explicit maps continue to suppress all
unlisted current sources regardless of DC value. No current-source waveform or
nonzero amplitude is guessed. The prior AC documentation's blanket refusal for
all current sources is superseded by this narrow compatibility rule.

Source-series resistance value/frequency validity is checked in AC as well.

## New verification specifications — written and registered, NOT executed

`CircuitAcAuditTests` covers:
- RC Johnson response versus 4kTR/[1+(omega RC)^2], including sqrt(T) scaling;
- source Rs + load R RSS result equal to their parallel equivalent resistance;
- independent baseline phasor preservation during synthetic noise transfers;
- all four uncertain resistor-divider corners with analytic .45/.55 responses;
- primitive/value conflict refusal and original-document preservation;
- ablations from multiple configured owners, including nonlinear capacitor and
  zero-current compiler readout compatibility;
- explicit omission text, cancelled work and >6-primary enumeration refusal.

Only source member/assignment scans, changed-file syntax, XAML XML/name/handler
references and whitespace checks are used. No build, CI, static_checks.py,
self-test execution, WPF interaction or performance validation is performed.

## Still open against the full delivery request

This audit deliberately lists unsupported physics; it does not implement them by
listing them. Measured nonlinear material fits/hysteresis/losses, semiconductor
charge/recovery/avalanche, complete uncertainty/correlation, global topology
ablations of contacts/wires/instruments, distributed EM/RF, actual PCB layers/
vias/DRC where requested, the uncompleted reference study, graphics/input
acceptance and Windows build/runtime verification remain outside this package.
The user's full request is NOT declared complete or ready for final acceptance.


## Finite-band follow-up

`RESISTOR_NOISE_SPECTRUM.md` adds actual band integration, per-resistor variances,
receiver weighting and CSV/UI controls. This single-frequency audit now delegates
to the same reusable noise kernel. All earlier physical limitations still apply.
