# Scope receiver bandwidth (schema 21)

Added 2026-12-06. This extends, rather than replaces, the real input R/C loading
and noise/ADC receiver described in `SCOPE_RECEIVER_AND_LOADING.md`.

## User-visible behaviour

Each channel now has a saved `ReceiverBandwidthHz`: zero bypasses filtering and
preserves old behaviour; positive finite values up to 100 MHz select a user-defined
one-pole low-pass receiver, with -3 dB cutoff at the entered frequency. No default
manufacturer bandwidth is invented. The editor, WithDisplay/autoscale, cloning,
configuration invalidation and JSON round-trip preserve the coefficient. Schema 20
and earlier migrate to schema 21; absent bandwidth defaults to zero.

The signal path is physical input R/C and AC/DC/GND coupling in the circuit solver,
then the receiver signal filter, then input-referred receiver noise, then fixed ADC
clipping/quantization. Trigger, plotted trace and trace statistics share the SAME
converted array per channel per frame. Raw solver arrays are not modified.
Receiver filtering does not add a load or a source to the circuit. Noise is added
after the signal filter and is therefore not attenuated by this bandwidth setting.

`ScopeReceiver.Process` integrates dy/dt = 2*pi*fc*(u-y) with the exact solution
for piecewise-linear input on each accepted sample interval. Small arguments use
a cancellation-safe polynomial. Irregular increasing finite timestamps are supported.
The first sample initializes y=u: DC equilibrium, not a simulated switch-on event.
DC snapshots retain their existing explicitly static meaning (unity DC gain).

## Limits and refusal behaviour

Records need intervals <= 1/(20*fc); a coarser record is rejected with an explicit
UNDERSAMPLED RECEIVER BANDWIDTH frame rather than silently displaying a supposed
high-bandwidth acquisition. This is only a sampling guard, not proof that the source
waveform or other physics are adequately resolved. Existing receiver-noise sampling
limits still apply independently. High entered bandwidth can therefore require very
small integration timesteps and large records.

This is not a brick-wall anti-alias filter, measured front-end calibration, compensated
probe model, slew-rate limit, overload recovery, jitter or a multi-pole response.
The filter is record-local. Latest/live frames reprocess the available solver record;
it has no separately carried receiver state across discarded history. Use pre-roll
and allow settling before interpreting measurements. A truncated history reinitializes
at its first sample and can alter early receiver values. No hidden prehistory or
persistent warm front-end state is claimed.

## Verification status

`ScopeBandwidthTests` is registered but NOT executed. It covers the analytic ramp,
cutoff amplitude/phase after pre-roll, unity DC gain, bypass, ADC ordering, undersampling
refusal, filtered trigger/statistics, WithDisplay/persistence and legacy absent-field
behaviour. Source member/definite-assignment scans, C# syntax parsing, XAML XML/name/
handler inspection and diff whitespace checks are not compilation or runtime evidence.
No build, CI or static_checks.py was run. Overall requested delivery remains incomplete.


## Larger integration follow-up

Bandwidth sampling is now checked at shared-clock launch, and captured frames retain acquisition-time receiver metadata for cursor measurements/ZIP export. Window statistics use explicitly time-weighted piecewise-linear integration; headline statistics remain sample weighted. See `LARGE_INTEGRATION_BATCH.md`.
