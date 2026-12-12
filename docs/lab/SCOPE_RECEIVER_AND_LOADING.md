# Scope input loading and receiver transfer

## Implemented, 2026-12-06

The bench scope channel now has actual configurable input-referred resistance and
capacitance. BenchScopeNetwork stamps these in the ordinary circuit matrix;
connected hidden traces still load the circuit. Defaults remain x1: 1 Mohm/100 pF,
x10: 10 Mohm/15 pF. Choosing the probe factor in the editor resets the two fields
to those generic defaults; users may override them. Zero capacitance removes the
capacitive branch. Common returns, explicit bond and physical AC coupling remain
unchanged. Custom input coefficients are marked UserDefined in the stamped model;
generic unchanged coefficients remain Estimated, not calibrated hardware values.

A separate receiver transfer follows the solved input voltage:

    solved input -> input-referred noise(t,seed) -> fixed rails -> ADC codes
                 -> trigger / trace / voltage statistics

Receiver noise reuses the stateless uniform-knot interpolation model introduced
for generator output noise. It is indexed by absolute simulation time and seed;
re-windowing or repeated capture cannot create new random samples. It is not
injected back into the circuit as a physical voltage/current source. It models
receiver uncertainty, not a source-loading effect. Source noise and receiver
noise consequently have intentionally different positions in the signal chain.

ADC may be disabled (0 bits) or set to 2..24 bits with independently configured
input-referred symmetric rails. There are 2^N endpoint-inclusive codes, rounding
to nearest code with clipping. This is a defined ideal code-transfer model, not
an ENOB, DNL/INL, aperture jitter or calibrated dynamic-range specification.
Even-number code lattices are mid-rise; exact zero need not have a code. The
fixed input rails do not change with V/div. Auto-scale changes only display
scale/position and preserves physical loading and receiver settings.

Both edge detection and measurements now consume the converted samples. A raw
circuit edge beyond an ADC rail cannot trigger a receiver level beyond that rail.
The captured trace and statistics are derived from those same values, without
modifying the original circuit waveform arrays. A labelled legacy DC snapshot
uses the t=0 receiver conversion and stays flat, not fake moving noise.

Noise sampling requires <=1/(20*knot rate). Shared-clock startup refuses a coarse
step; the acquisition API also refuses undersampled input records. ADC/noise use
is identified in valid frame status. Noise/ADC defaults are disabled, preserving
old channels. All new settings are in schema **17**, and old schema16 documents
migrate without adding noise, quantization or extra input loading.

## UI and regression source additions

The scope panel exposes loading, receiver RMS/knot-rate/seed and ADC bits/rails.
Old stale wording about offline-only acquisitions was corrected to describe the
shared-clock transport and quasi-static supply integration accurately.

Registered ScopeReceiverTests covers legacy defaults, clipping, code lattice,
reproducibility, display-setting isolation, actual DC loading and RC settling
with a hidden trace, trigger after clipping, consistent captured data, unchanged
solver samples, persistence and invalid capacitance rejection. These are **test
source additions**, not executed tests.

Agent ran changed C# syntax, member/definite-assignment checks, XAML XML/name/event
handler checks and diff checks. No build, CI, `static_checks.py`, executable suite
or WPF runtime was run. Owner requested one final consolidated test and is not
being asked to validate this increment.

## Explicit remaining limits

No probe compensation network, cable transmission line, receiver bandwidth model,
anti-alias filter, independent ADC sample clock/decimation, clock jitter, physical
amplifier back-action noise, saturation recovery or manufacturer calibration is
implemented here. Native solver-time samples are converted; this is not a full
sample-and-hold acquisition engine. No claim the complete equipment/material/
breadboard/PCB-routing work order is finished is made.


## Follow-up: optional receiver bandwidth

Schema 21 adds a user-defined one-pole receiver signal filter before noise/ADC.
See `SCOPE_RECEIVER_BANDWIDTH.md`; older statements that receiver bandwidth is
absent describe the earlier increment, not this optional record-local model.
