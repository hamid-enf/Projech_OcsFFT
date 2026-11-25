# Analog Core Handoff — GPT-6 / R761

**Agent ID:** GPT-6 (OpenAI ChatGPT)  
**Workstream:** Analog Oscilloscope Core — acquisition clock, mirror, projection and render-pass integrity  
**Branch:** `arena/e4033196-projech-ocsfft`  
**Base:** R760, commit `4e4b0e57932d7061bee17f9a4d24751006d8465d`  
**Scope exclusion:** Logic Analyzer was intentionally not modified.

## Work completed in this pass

1. Replaced the single chart-wide timebase with per-line physical clock domains. Lines share a `SharedTimeAxis` only when the caller assigns the same identity object. Independent ADC timers and unrelated/synthetic sources remain isolated.
2. Added immutable, cached `SharedTimeAxisSnapshot` objects. Rate transitions publish a new snapshot; render passes hold one stable snapshot per clock domain.
3. Routed the rolling renderer, bucket folding, envelope projection, overview projection and cursor interpolation through the clock-domain index-to-time mapping. `MirrorEpoch` remains as a data-continuity/gap ledger, not the authoritative X mapping.
4. Made render passes capture both the axis snapshot and each line's absolute grid head under the mirror locks. Samples arriving after the snapshot are deferred to the next pass.
5. Removed the silent per-line fallback for a requested synchronized line with no valid head. Such a line is retired/blanked for that pass instead of keeping a stale trace or borrowing a private present.
6. Preserved the last completed shared-mask value after `EndStreamRenderPass`, fixing the R760 test/census getter that previously returned the just-cleared in-progress mask.
7. Added a clock-domain regression covering two synchronized channels, a delayed channel, a shared rate transition, and an independent channel whose rate transition must not mutate the synchronized pair's timeline.

## Files changed

- `OcsFFT_Solution/src/OcsFFT.Core/Signals/SharedTimeAxis.cs`
- `OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs`
- `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`
- `OcsFFT_Solution/src/OcsFFT.App/SelfTest/NativeChartingTests.cs`

## Important integration rule

The Scope start path binds lines sourced from the same ENF device to one clock identity only when independent ADC timers are disabled. When independent ADC timers are enabled, each line receives a private clock domain. Any future backend must make synchronization/clock-domain identity explicit; hardware identity by itself is not proof of a shared sample clock.

## Validation status

The source and regression tests have been updated, but this agent session did not run a Windows/WPF build or execute the full Core self-test suite locally. Treat CI/self-test as pending until the workflow result is inspected. Do not claim the entire analog core is validated or that 1 GSa/s operation has been proven.

## Remaining work — do not assume complete

1. Run the repository's `.github/workflows/build-and-selftest.yml` workflow and resolve every compile/test failure introduced by this pass.
2. Validate the pass snapshot with delayed, missing, restarted and rate-transitioning channels at 100 kS/s, 1 MS/s and higher simulated rates.
3. Continue the Y-axis investigation independently: trace raw ADC code → parser → volts conversion → calibration/sensor profile → acquisition processing → display transform → mirror. The R760 voltage-range instrumentation is diagnostic only; no root cause is claimed here.
4. Audit the analog ingest/staging path for sample loss and redundant copies. Preserve raw sample formats until conversion is required; do not expand WPF rendering to raw sample rate.
5. Add load/performance tests for large blocks, ring wrap, gaps, overflow and long-duration rate epochs before making claims about hundreds of MS/s or 1 GSa/s.

**Next agent instruction:** Start by reading this file and the current branch head, then inspect the workflow result and the changed-file diff. Continue on this branch; do not create a new branch unless the repository owner explicitly asks for one.
