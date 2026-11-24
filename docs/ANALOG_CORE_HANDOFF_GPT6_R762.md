# Analog Core Handoff — GPT-6 / R762

**Agent ID:** GPT-6 (OpenAI ChatGPT)  
**Workstream:** Analog oscilloscope acquisition clock, mirror, projection, ADC conversion integrity  
**Branch:** `arena/e4033196-projech-ocsfft`  
**Base:** R761, commit `56f48468c15b9b5203b4508c0a8a1c7c15fd1a9b`  
**Logic Analyzer:** explicitly out of scope; no Logic Analyzer code changed.

## R761 → R762 work completed

### X-axis / channel synchronization

- Each chart line is assigned to a physical clock domain. Lines share a `SharedTimeAxis` only when they are explicitly bound to the same identity.
- The ENF rolling Scope binds channels to the same clock only when independent ADC timers are disabled. Independent ADC timer channels remain separate domains.
- `SharedTimeAxisSnapshot` is immutable and cached. A rate transition publishes a new snapshot; render passes capture one snapshot per domain.
- A render pass captures the axis snapshots, per-line absolute grid heads and per-line skew offsets while all mirror gates are held. Samples and skew changes arriving after the pass snapshot are deferred to the next pass.
- Rolling render, tile folding, envelope, overview, cursor interpolation, drawn-window readouts and fit bounds now use the shared index-to-time map with a stable snapshot for each operation.
- `MirrorEpoch` remains the per-line data-continuity/gap ledger; it is no longer the primary X-coordinate authority in the streaming projection paths.
- A requested synchronized line without a valid head is retired for the pass, instead of reusing a stale trace or falling back to a private time head.
- The shared-mask diagnostic now reports the last completed pass; it no longer returns the mask cleared by `EndStreamRenderPass`.
- Removed a per-pass Dictionary allocation from snapshot deduplication; the fixed small line set uses a bounded reference scan.
- Added regressions for synchronized and independent clock domains, rate-transition mapping, delayed CH2, post-pass shared-mask reporting and mid-pass deskew changes.

### Y-axis / ADC conversion integrity

- `EmitFrame` now snapshots the profile slope, offset, unit, sensor type and ADC calibration coefficients once per frame. Mutable UI profile edits can no longer change the conversion coefficients part-way through the sample loop.
- Conversion stages are explicit and independently logged: signed ADC code → raw Vref voltage → ADC pin voltage → DUT voltage after ProbeTrim → engineering value after SensorProfile.
- The range test compares against the expected engineering interval obtained by applying the complete conversion chain to both ADC endpoints. It no longer compares DUT/engineering volts directly against ADC Vref. A 10x probe may legitimately produce a DUT voltage greater than Vref.
- The signed normalized code range is `[-32768, 32767]`; non-finite values, invalid conversion coefficients, a nonpositive SUM divisor and engineering-range violations are diagnosed.
- The anomalous log includes both the worst code sample/index and the worst engineering-range sample/index, plus conversion coefficients and observed/expected output ranges.
- A pure conversion helper and a transport self-test assert that a 10x ProbeTrim legitimately maps a pin voltage below Vref to a DUT voltage above Vref.
- Invalid conversion coefficients or SUM divisor produce NaN samples rather than fabricated numeric values. Finite out-of-range samples are still logged and passed through unchanged so the next capture can preserve the evidence; no clipping or hidden hold-last is applied in the transport conversion.

## Files in the resulting R761/R762 analog-core state

**Introduced in R761 (base of this commit):**
- `OcsFFT_Solution/src/OcsFFT.Core/Signals/SharedTimeAxis.cs`
- `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`

**Extended in R762:**
- `OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs`
- `OcsFFT_Solution/src/OcsFFT.App/SelfTest/NativeChartingTests.cs`
- `OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs`
- `OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs`
- `docs/ANALOG_CORE_HANDOFF_GPT6_R762.md`

## Validation and limits

- The R761 GitHub Actions run ended before executing any steps; both jobs had no runner assigned/zero steps. The same no-step behavior was seen on the R760 run.
- R762 workflow run `45370971853` (commit `e394757ee85e1485b80a8c91fc04462dde8cbb7b`) also failed before executing steps. A retry (attempt 2) again returned empty step lists for both Windows and Linux jobs; the job logs were unavailable. This is an infrastructure/runner failure signal, not evidence that the source compiled or failed to compile.
- No Windows/WPF build or complete Core/Transport self-test suite has been executed in this session. R762 must not be described as compiled, green or fully validated until a real runner executes it.
- The new Y conversion instrumentation does not yet identify the reported 20.66 V anomaly's root cause. The next device run must be inspected for `ENF volt range / conversion integrity` entries. If no entry is produced while the Scope still reports an out-of-range measurement, continue instrumenting the Host path after `EmitFrame` (DeviceStreamSource → PumpedSampleSource → ProcessAcquiredChunk → measurements/TransformDrain).
- No claim is made that the software has demonstrated hundreds of MS/s or 1 GSa/s. The architecture changes separate physical clock domains and presentation-time projection; high-rate throughput still requires simulated load tests, profile-specific memory tests, hardware backends and real acquisition evidence.

## Next agent instructions

1. Fetch the current branch head and inspect this commit's diff before modifying anything.
2. Run the Windows build and the Core/Transport self-tests on an actual runner. Fix compile/test failures before further refactoring.
3. Review `NativeChartingTests.SharedAdcMirrorPhase` and the new transport ProbeTrim test.
4. Inspect the next hardware log's full conversion provenance. Keep the ADC code, pin voltage, DUT voltage and engineering units separate when judging an overrange.
5. If the ADC conversion is proven valid but the Scope input is not, trace the same sample index through DeviceStreamSource, PumpedSampleSource, ProcessAcquiredChunk, acquisition-mode processors, measurement and display transform.
6. Continue on this branch. Do not create another branch unless the repository owner explicitly requests it.
