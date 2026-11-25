# Analog Y-Path Diagnostic Handoff — GPT-6 / R763

**Branch:** `arena/e4033196-projech-ocsfft`  
**Baseline inspected:** R762.2, commit `c3b34537b6b745230dc900aeef41a362b24a6ccc`  
**Scope:** Resolve the provenance gap behind intermittent Y-axis / measurement excursions. No root cause is declared.

## R760 field evidence

The anomalous row in the R282.682 `report.txt` is at run 2, approximately 339 s:

- ADC mode: `8b / 1.5c / RAW`
- Wire: `LEGACY`
- CH1: `20.66 Vpp / mean -7.422 V / RMS 11.698 V`
- CH2 in the same row: `2.01 Vpp / mean 0.015 V / RMS 0.708 V`
- CH1 returns to approximately `2.01 Vpp / 0.002 V / 0.707 V` at the next census row.

There is also an earlier simultaneous excursion around t=335 s (CH1 ~3.55 Vpp and CH2 ~6.87 Vpp), followed by healthy rows. The anomaly is therefore transient and not isolated to one measurement row or always to one channel.

**Important correction to the initial R760 interpretation:** the 20.66 Vpp / -7.422 V / 11.698 V values are post-Front-End scope measurements. They are not direct proof that the ADC pin voltage or an i16 code exceeded its legal range. The scope's configured linear scale, offset and probe are applied after the Transport conversion and can legitimately produce engineering values outside 0..Vref. The R760 calculation that inferred an ADC-rail voltage from those measurements required an identity Front-End assumption; the report did not record enough information to prove that assumption.

## RAW I8 chain audit

The source path was inspected end to end:

1. STM32 ADC DMA stores the right-aligned hardware code in a halfword.
2. `port_engine_sample()` in `firmware/enf/enf_stm32_port.c` shifts lower-resolution samples into the 16-bit scale and converts offset-binary to signed i16.
3. `port_engine_sample_raw_block()` emits the 8-bit legacy RAW byte as `(src[k] ^ 0x80) & 0xFF`. This is the signed 8-bit representation of the same offset-binary ADC code.
4. `EnfStreamParser.Feed()` in `EnfProtocol.cs` decodes `FmtI8` with `(short)(sbyte)byte`, preserving sign.
5. `EnfDevice` snapshots the accepted datagram format into `PendingFrame.RawI8`; `EmitFrame()` scales that signed code by 256 before the common volts conversion.

No sign-extension or 8-bit scale mismatch was found in those implementations. This is a source audit, not a hardware proof.

## Test gap closed in this pass

The existing RAW archive test covered the preserved I8 code values (-128, 0, +127), but did not assert the resulting `DeviceFrame.Channels[].Analog` values. R763 adds an end-to-end assertion for the same FmtI8 payload:

- `0x80 → -128 → -32768 → 0 V`
- `0x00 → 0 → 0 → Vref × 32768/65535`
- `0x7F → +127 → +32512 → Vref × 65280/65535`

The expected values are calculated using the production `EnfVolts.ToVoltsCode` function. This test should catch a future host-side regression in the parser-to-volts path.

## Front-End provenance gap closed in this pass

`ScopeChannel.Process()` mutates acquired channel samples in place using:

`v = input × probe × scale + offset`

then applies DC/AC/GND coupling, optional 20 MHz bandwidth limit, and invert. `ProcessAcquiredChunk()` runs this stage before the measurement accumulators, scope mirror and downstream taps. Consequently the measurements in `report.txt` are already Front-End-conditioned values.

R763 adds:
- one verified Front-End snapshot per active channel at rolling Run start;
- a Front-End snapshot log when a live channel configuration changes;
- probe, external scale, offset, coupling, BW state, invert, engineering unit and calibration provenance in the log summary;
- an explicit `unverified` label if the configuration changes while its snapshot is being read.

The snapshot uses `BeginFrontEndObservation()` / `TryCompleteFrontEndObservation()`, rather than trusting an unguarded read of mutable UI configuration.

## How to interpret the next hardware run

Compare the following stages in order:

1. **Transport conversion log** (`ENF conversion integrity` / `ENF volt range`): raw signed code, raw ADC-pin volts, calibrated pin volts, probe/DUT volts and SensorProfile engineering output.
2. **Run Front-End log** (`Run front-end: CHx FE=...`): exact scope probe/scale/offset/coupling/BW/invert/unit/calibration state at Run start.
3. **Live Front-End change log** (`Scope front-end changed` / `Scope quantity changed`): any setting change during the run.
4. **ScopeInput recording**, when enabled for CH1 and CH2: samples after `ScopeChannel.Process()` and before acquisition-mode reshaping.
5. **Waveform recording and measurement rows**: post-acquisition-mode stream and measurement output.

Interpretation:
- Transport values already invalid: investigate firmware sample acquisition, format negotiation, calibration or SensorProfile.
- Transport valid but ScopeInput invalid: investigate `ScopeChannel.Process()`, its configuration snapshot and filter state.
- ScopeInput valid but Waveform/measurement invalid: investigate acquisition-mode reshaping, averaging/decimation and measurement accumulation.
- ScopeInput and Waveform valid but pixels wrong: investigate display transform, chart mirror, envelope/renderer and axes.

The current R760 report has no per-channel Front-End snapshot and no ScopeInput stream, so it cannot distinguish these branches retrospectively.

## Validation status and next actions

- Source and regression-test changes are committed in R763.
- The CI workflow has repeatedly terminated with `runner_id=0` and zero executed steps; that is an infrastructure/setup failure, not a successful build and not a compiler diagnosis.
- No Windows/WPF build or full Core self-test result is claimed.
- The next decisive evidence is a fresh hardware run with the new Transport conversion log and Run Front-End log. Enable ScopeInput recording for both analog channels if the issue is reproducible.
- Do not conclude the root cause is RAW I8, calibration, the Scope Front-End or the chart until these stages are compared.

**Logic Analyzer was not changed in this workstream.**
