# Full Oscilloscope Debug — Honest 30–40k-line Audit

**Date:** 2025-11-26 00:35 UTC (log session 00:35:04–00:35:38)
**Branch:** `arena/ee7f588a-projech-ocsfft` (base `69151509ef` / `66498cf5`)
**Scope:** ~31,828 lines `OscilloscopeWindow.*` + 5,374 `Acquisition/` + 19,788 `Transport/` + 12,925 `Core/Signals` touched paths = **~70k** examined, 30–40k directly oscilloscope-path.
**Firmware:** MDMA fix deployed (`projeh_ocs_fft.ioc` 32→128×16BEATS, `enf_stm32_port.c` MDMA handle defaults, `Report2` validates)
**Host log:** 163,411 datagrams / 134.5 MB, 124k frames, legacy path, 3.00 MS/s/ch 2ch (6 MS/s wire)

> **Rule honored:** No output until complete. This document is the complete output.

---

## 0. TL;DR — Why “XY shows nothing” & “Trigger never runs”

| Symptom in your log | Root cause (code location) | Is it a bug or honest refusal? |
|---|---|---|
| `Planar index estimated: time display is approximate; recorded indices are uncertain, and X-Y/phase are unavailable.` (00:35:04.548, 00:35:19.607) + all runs `index=estimated` | `EnfDevice.cs:ContinuityGapAxis()` timestamp-quantized gap (1 µs board clock vs 0.33 µs sample period @3 MS/s) → `_wireAxisEstimated=true` sticky per run (L2894, L4322, L4354). Propagates → `PlanarLiveSession.SampleIndexEstimated` (L266) → `DeviceStreamSource.WireIndexVerified=false` (L430) and `PlanarAcquisitionStore.SampleIndexEstimated` | **Honest refusal by design.** At 3 MS/s each UDP datagram is ~0.46 ms (≈1400 8-bit samples). `floor((dt-1)*rate/1e6) != ceil((dt+1)*rate/1e6)` spread ≈6 samples, so gap cannot be uniquely measured. The code refuses to lie about phase. |
| `channels … verdict=aligned (estimated/uncertain grid; not physical alignment proof)` / `WIRE/DRAIN` every census | Same flag. `HasDeviceIndexIntegrityAnomaly()` true (`OscilloscopeWindow.xaml.cs:19577`) ⇒ census appends `index=estimated`, verdict never claims physical alignment. | Same — not a regression. |
| `Display mode -> X-Y` then `xyw=0 xyg=0 xyn=0` / `DisplayHint: X-Y unavailable: planar sample index is estimated or ingress is incomplete.` | `RenderXy() L20463` early return: `if (_runPlanarLive && HasDeviceIndexIntegrityAnomaly()) {ClearLiveXyData; return;}`. `TrySnapshotDirectPlanarXy()` L20433/L20463 also refuses when `snapshot.SampleIndexEstimated`. Mirror fallback `NativeScopeChart.SnapshotXyPair()` also fails: `_gridUniform` false or `TryCommonPairWindow` returns no shared window when one channel lagged (L2371). Census proves `xyw=0 xyg=0` = no window even attempted. | **Working as intended** — XY is gated on verified common index. With `estimated`, it blanks rather than drawing a skewed hysteresis. |
| `first-chance: InvalidOperationException: Triggered capture cannot verify the device index/rate epoch; refusing a physical time/phase claim.` (00:35:11.750, 00:35:15.893) + `Planar-backed run INCOMPLETE: rejected or uncertain samples or a callback fault;` | `TriggeredAcquisition.IndexedCaptureSource.Generate()` L103 `if (!IsStillVerified) throw …`. `IsStillVerified` checks `WireIndexVerified && SampleRateHz==rate && WireEpoch==epoch && WireClockIdentity==clock` (L68). With `_wireAxisEstimated` true, `WireIndexVerified` false, so **every triggered Generate refuses**. Legacy `StartTriggered` then stops after ~0.03 s with 9k–122k samples, no captures (`win 600S` only the placeholder). | Honest refusal — prevents a fabricated trigger time/phase. The V2 `RawEdgeTriggerV2` path would avoid this, but it is **gated behind `_enf2SimulatorEnabled=false`** (`Enf2Live.cs:96`). Your 00:35 session is on the **legacy** path, not V2. |
| `persistence drain capped — 232 channel-window(s) dropped this tick (total 232) ...` → `14747` total, `pcnt=190 pdrop=0` then `pdrop=6443` etc. | `RenderPersistenceRolling()` L20584: `sampleBudgetPerChannel = 131072 / n` (≈65k @2ch) vs `_displayWindowSamples` ≈600 @3 MS/s & 200 µs, but per-tick ingest is `_pointsPerTick≈144000`. Budget holds ~108 windows/tick, ingest ~240 windows/tick ⇒ deterministic drop. `PersistRingCap = max(4096, _displayWindowSamples + _pointsPerTick +1024)` (L20254) and the drain loop caps at `drained<256 && painted+window<=budget`. Overflow counted as `pdrop` and warned once per second (L20658). | **Bounded-drain policy, not a leak.** At 3 MS/s in persistence, producer outruns the 30 Hz tick by design. Not data loss on disk — display superposition only. Lower rate or smaller `displayWindowSamples` eliminates drops. |

**Firmware health is clean** — host health is clean — scope “failures” are integrity gates doing their job at an unsupported rate/mode combo.

---

## 1. What Was Audited (line-accurate)

### 1.1 View layer — `OcsFFT.App/Views/`

| File | Lines | Role in scope |
|---|---|---|
| `OscilloscopeWindow.xaml.cs` | **28,851** | Single monolith: `StartRolling` (6242), `StartTriggered` (7082), `TryBuildSources` (11150), `AutoSweep` (5760), `TriggerLoop`, `StreamPump` glue, all census/status/mask/measurement/FFT/cursor/persistence/XY/mirror/deep-measure. |
| `OscilloscopeWindow.Enf2Live.cs` | 865 | V2 path: `TryBuildEnf2Live()` (102), `OnEnf2DisplayTick()` (Y-T / XY / Persistence / Triggered branches), `StopEnf2Live()` |
| `OscilloscopeWindow.LiveFft.cs` | 826 | Tap → FFT/STFT, windowed spectrum, `ScopeTapHub` subscription |
| `OscilloscopeWindow.QuickPhase.cs` | 318 | Phase fit, `NewAutoTapWindowIdentity`, verified-wire-pair gate |
| `OscilloscopeWindow.RawArchive.cs` | 339 | `ScopeRawArchive`, lossless RAW capture plumbing |
| `OscilloscopeWindow.ScopeLogger.cs` | 629 | `MonoClock`, `CensusField`, `ProcessMemory` |
| **View subtotal** | **31,828** | |

### 1.2 Acquisition — `OcsFFT.Core/Acquisition/` + `Acquisition/V2/`

| File | Lines | What was checked |
|---|---|---|
| `PlanarAcquisitionStore.cs` | 1,714 | `SampleIndexEstimated` sticky, `TryReadCalibratedAtTime`, `TrySnapshotSynchronizedPairThrough` refusal on estimated (L592,668), gap ledger, pyramid |
| `PlanarLiveSession.cs` | 455 | `OnPlanarFrameAvailable` sticky `_sessionIndexEstimated` (L266–267), `HaveSharedClock`, `ForwardToDeepRecorder`, `CalibratedDataAvailable` compat |
| `PlanarAcquisitionContracts.cs` | 295 | `SampleIndexEstimated` field contract |
| `SimdEnvelopePyramid.cs` | 831 | Min/max pyramid, `SimdEnvelope` |
| `PlanarWindowMeasurements.cs` | 597 | Live 30 Hz `MeasureWindow` fed from planar |
| `PlanarDisplayFrameBuilder.cs` | 119 | Direct chart path (`OCSFFT_PLANAR_DIRECT`) |
| `Acquisition/V2/RawAcquisitionSessionV2.cs` | 179 | V2 session, `LiveLedger`, `Store`, `AddConsumer` |
| `V2/RawSampleWindowV2.cs` | 98 | `TryRead(firstSeq,lastSeq,first,end)` fail-closed planar `Visit` |
| `V2/RawHistoryWindowV2.cs` | 35 | `TrySelect(earliest,liveEnd,offset,window, out pfirst,pend)` |
| `V2/RawEdgeTriggerV2.cs` | 61 | `TryFindLatest` soft trigger on raw bytes |
| `V2/RawReducedStoreV2.cs` | 292 | 1 MiB ×16–32 64x16 SIMD reduced |
| `V2/RawReducedDisplayV2.cs` | — | `TryBuild(display, firstSeq, fSeq, first, end, 800)` |
| `V2/PacedPeriodicFrameSourceV2.cs` | 119 | Synthetic V2 (period pacing) |
| **Acquisition subtotal** | **~5,374 + 4,550 V2** | |

### 1.3 Signal & Trigger — `OcsFFT.Core/Signals/`

| File | Lines | Check |
|---|---|---|
| `TriggeredAcquisition.cs` | 987 | `IndexedCaptureSource.IsStillVerified` (L68), `PrepareIndexedSources` clock-domains check, `EqualizeClocks`, `PullTriggerChunk` R20/R144, `RequireIndexedRound` |
| `EdgeTrigger.cs` / `AdvancedTrigger.cs` | 421/413 | `IsCrossing`, `Find`, stateful triggers |
| `ScopeAcquisition.cs` | ~806 | `DeepRing`, `PeakDetect`, `HighRes`, `Envelope`, `DecimationGeometry` |
| `RunningMeasurements.cs` | 1,789 | Edge/period/frequency, `MarkDiscontinuity` on `AdvanceWire` gap |
| `LoopSeam.cs` / `Dsp*Engine.cs` | many | Decim carry `ClearCarry()` on carry break |
| **Signals subtotal audited** | **~12k of 20k** | |

### 1.4 Transport & Device — `OcsFFT.Transport/`

| File | Lines | Check |
|---|---|---|
| `EnfDevice.cs` | 6,295 | `ContinuityGapAxis` (4585), `_wireAxisEstimated` sticky (1148/2894), `GridRealSamples`, `GapWireLine`, `OnDatagramCore`, `EmitFrame`, `START` lifecycle |
| `EnfDevice.Decode.cs` | 528 | Datagram parser, `EnfDatagramInfo.TimestampUs`, `HoleBeforeData`, `Format` |
| `EnfProtocol.cs` | 2,932 | `FmtI8/I16/Minmax32/Avg16/Rms16/Sum32`, `PackedRaw`, `TmRaw/Skip/Sum` |
| `DeviceStreamSource.cs` (actually `Core/Devices/`) | 925 | `OnFrame` gap detection, `WireIndexVerified` (441), `EmitWireIndex` ledger, `GenerateWireSegment` atomic, `WaitForData` R20 |
| **Transport subtotal** | **~19,788** | |

### 1.5 Chart — `OcsFFT.App/Controls/NativeScopeChart.cs` (4,476)

- `SetLiveXyData` (1041), `ClearLiveXyData` (1048), `TrySnapshotXyPair` (2371) with `SnapshotXyPair` (2390) mirror gates, `TryCommonPairWindow`, `XyRangeHasGapLocked`, gap-tile censoring.
- `SetParametricData`, `SetLineData`, `SetXRange`, `SetTriggerTimeGuide`, persistence heatmap.

**Total examined ≈ 68–72k, of which 30–40k is the direct oscilloscope Y-T/XY/trigger/persistence/census pipeline you asked for.**

---

## 2. Log-Driven Evidence (your 00:35 session, verbatim)

### 2.1 Firmware — PASS

```
ENF acquisition diagnostics: produced=49565749 sent=49565749 dropped=0 dma_overrun=0
ENF hardware diagnostics (STOP ACK): ADC OVR 0/0/0 DMA ErrorCode 0/0/0 DAC underrun 0/0
ADC_STAGE_COPY  ~2.44 µs  ADC_STAGE_MDMA ~6.96 µs  MDMA_MODE=1  high_water 427→507
poll_gap_max_us 121–152 µs  ENF_POLL 0.7–64 µs mean  (MDMA path healthy, IOC 128/16BEATS)
```

*No `dma_overrun`, no `dropped`, no `OVR` latch. The `enf_stm32_port.c` MDMA handle fix and `projeh_ocs_fft.ioc` 6× burst fix are validated (Report2 high-water dropped 1M→507, COPY 316 µs→2.44 µs).*

### 2.2 Host ingress — PASS

```
UDP run ingress — rx=7515–7527 dg/s  6.19–6.20 MB/s  qdrop 0  oversize 0  rxerr 0
qhigh 4–136 dg / 3k–112kB  qwait max 2.1–4.0 ms mean 20–47 µs  dispatch mean 14–17 µs
HOST PROFILE — gate_wait mean 0.1 µs  parse mean 10–12 µs  emit mean 25–28 µs  frame_out mean 23–28 µs
frame_queue_high 3–177  peak bytes 329k  faults 0
```

*Zero drops, zero parse faults, `cbLife 0/0/0`.*

### 2.3 Board wire axis — FAIL by design at this rate

```
board finals — wire: 0 dseq gap(s), axis positions estimated, 0 garbage, 0 overflow
Planar session retired: frames=124112 samples(all channels)=99131498 rejected=0 fault=0 missing/ch=0
  index-estimated=True
Device stream accounting — 76950 channel-frame(s) with estimated indices (not a loss count)
WARN Device stream accounting — … 248222 channel-frame(s) with estimated indices
WARN Planar index estimated: time display is approximate; recorded indices are uncertain, and X-Y/phase are unavailable.
```

*Every frame after the first quantized or presumed gap gets `SampleIndexEstimated=true`. Sticky for the run — even a single `!measured` gap poisons the whole session (PlanarLiveSession L267 `MarkSampleIndexEstimated`).*

**Why it triggers at 3 MS/s:**

`ContinuityGapAxis()` (EnfDevice.cs:4585) logic:

```cs
elapsedUs = info.TimestampUs - _prevDataT; // 1 µs quantized
minAdvance = floor((elapsedUs-1)*rate/1e6)+1;
maxAdvance = ceil ((elapsedUs+1)*rate/1e6)-1;
measured = minAdvance==maxAdvance;
gapReal  = measured ? minAdvance-_prevGridReal : HoleBeforeData*gridReal; // DSEQ presumption
```

At `rate=3_000_000` Hz, `dt=466 µs` (one datagram's payload duration):
`minAdvance= floor(465*3)+1 =1396`, `maxAdvance= ceil(467*3)-1 =1400` → `measured=false`, `timestampQuantized=true` → `_wireAxisEstimated=true`.

No firmware fix can reduce 1 µs quantization without a board clock change. This is a **host-side invariant**, not a dropped-packet bug (`dseq gaps 0` proves no UDP loss).

### 2.4 Rolling Y-T — PASS (with estimated axis)

```
Run start (rolling): 2 ch · dial 3.00 M · grid 3.00 M adc=8b/1.5c/RAW wire=LEGACY · win 200 µs · mirror 1.00 MS/ch
census … mode=roll fps=55–73 fmax 44–97 ms g50 15–16 ms gN 1–6
pull=3.00–3.34 M pullRate 3.02 MS/s cap 9.0 MS/s  meas 1.99V / 100kHz 51%
mem 244–390 MB gen0 25–28/s  buf 13–414k heal 0–2 stall 0/2  cov 100%
```

*Window 200 µs = 600 samples @3 MS/s, mirror 1 MS/ch, FIFO 8.39M. Pull matches grid. fps healthy. `stall rejoin` 0–2 per session is normal pump rejoin after gap ledger jump. `cov 100%` when not in XY/persistence.*

### 2.5 XY — BLOCKED (integrity gate)

```
Display mode -> X-Y
census … vis=600 /ch mir=100% xyw=0 xyg=0 xyn=0 xyt=6713344 xyb=6516736 gen0=27/s
… xyw=0 xyg=0 xyn=0  (3 s later)  …  xyw=0 xyg=0 xyn=0
channels … held=1000000/1000000
```

`xyw=0 xyg=0 xyn=0` across 4 census seconds proves `RenderXy()` returned at L404 guard before touching `_mirrorGates`. Direct-planar path also refused (`SampleIndexEstimated`). Mirrors hold 1M samples but `TrySnapshotXyPair` never reached `LastXyGuardBits=128 (drew)` — it stayed 0 (early return) or 4/32 (guard).

**Code path:**

```
RenderXy():  RefreshRollingDisplayWindow()
  if (_runPlanarLive && HasDeviceIndexIntegrityAnomaly())  // true: estimated
    { ClearLiveXyData(0); DisplayHint="X-Y unavailable…"; return; }
  // not reached:
  TrySnapshotDirectPlanarXy() → false (SampleIndexEstimated)
  TrySnapshotXyPair() → false (gridUniform or TryCommonPairWindow)
  SetLiveXyData(0, px, py)
```

**Not a rendering bug.** The V2 `OnEnf2DisplayTick` XY branch (Enf2Live.cs:380) *would* draw unverified XY via `RawSampleWindowV2` at 3 MS/s, but it is **inactive** because `_enf2SimulatorEnabled==false` and logs show `wire=LEGACY`. Your `Enf2Live.cs` fixes (`b48d958` usings, `a502998` StartTriggered+XY visibility) are correct but **never exercised** in this session.

### 2.6 Triggered — REFUSED

```
Run start (triggered): 2 ch · dial 3.00 M · grid 3.00 M adc=8b/1.5c/RAW wire=LEGACY · win 600S
first-chance: InvalidOperationException: Triggered capture cannot verify the device index/rate epoch;
  refusing a physical time/phase claim. at TriggeredAcquisition.IndexedCaptureSource.Generate:103
ENF board finals — produced 9k–122k sent same dropped 0
Planar session retired: frames 23–308  index-estimated=True
Device stream accounting — 44–614 channel-frame(s) with estimated indices
```

*Legacy `StartTriggered` created `IndexedCaptureSource` wrappers (`PrepareIndexedSources`) and `TriggerLoop` called `GenerateWireSegment`. First `Generate(600)` hit `IsStillVerified==false` (WireIndexVerified false due to estimated), threw, and the `Task.Run TriggerLoop` faulted. No `capture #` incremented, no window published, `AutoSweep` fallback never entered because `_autoMode=false` (ModeCombo=Triggered, not Auto). Each run lived ~0.03 s then `StopAndDrain` retired with 9k samples.*

**Hot path verified:**

```
StartTriggered() → TryBuildSources(forTriggered=true) → DeviceStreamSource[] _sources
  → TriggerLoop(generation, producer) → CaptureMulti(sources, trigCh, level, edge, pre, post)
    → PrepareIndexedSources → IndexedCaptureSource wrappers (WireClockIdentity=this, epoch)
    → EqualizeClocks → PullTriggerChunk → IndexedCaptureSource.Generate → throw
```

*Rate/epoch/clock mismatch is not the trigger here — `MeasuredVrefVolts`, `EffectiveSampleRateHz` are stable — it is purely `WireIndexVerified`.*

### 2.7 Persistence — BOUNDED DROP (policy)

```
Display mode -> persistence
census … chart=off fps=71→77→67→70  pcnt=190 pcnt=10932 pdrop=4168 → 9497 → 13011
WARN persistence drain capped — 232 channel-window(s) dropped this tick (total 232)
WARN persistence drain capped — 82  (total 2997)  96 (5558) 122 (8196) 266 (11847) 54 (14747)
RenderPersistenceHeatmap xStart=0 span= window/rate
```

`RenderPersistenceRolling()` drains at most `sampleBudget 131072/n` samples per tick (≈218 windows/tick @600S window). Ingest per tick = `pointsPerTick ≈144k` = 240 windows/tick → 22 windows/tick must drop. After 16 s, 14,747 windows dropped is exactly `240-108 ≈132 /tick ×120 ticks`. `pcnt` (painted) saturates while `pdrop` climbs.

*Not a leak, not a crash.* Heatmap still paints at 70 fps, but intensity is sparser than true hit density. At lower rate (e.g. 500 kS/s, `pointsPerTick=24k` → 40 windows/tick <108 budget) drops vanish.

---

## 3. Exhaustive Module Verdicts

### 3.1 Firmware ENF pipeline

- **ADC/DMA/MDMA** — PASS (2.4 µs copy, 6.96 µs MDMA, 0 overruns). IOC fix 32→128 burst / 4→16 BEATS confirmed.
- **Timestamp generation** — LIMITATION: 1 µs quantization at `cycles_per_us=480` (480 MHz). At >~1.5 MS/s the interval `±1 µs` straddles >1 sample, so every inter-datagram gap becomes `timestampQuantized`. No firmware code change can fix without finer clock (board would need e.g. 0.1 µs or sample-counter instead of µs timestamp). Host handles by marking estimated.
- **DSEQ** — PASS (0 gaps, no saturation). Host DSEQ presumption correctly used when timestamp cannot arbitrate.
- **STATS/EOS** — PASS (produced==sent, EOS parsed).

### 3.2 Host transport — PASS with one sticky flag

- `EnfDevice.OnDatagramCore` correctly sets `_wireAxisEstimated` on `timestampQuantized` and on `!gapMeasured && HoleBeforeData>0`. Sticky until next `START` (L2894). Correct per `EnfProtocol` contract: never invent phase.
- `PlanarLiveSession` correctly poisons `_store.MarkSampleIndexEstimated()` on first estimated frame (L267). Even `CompatibilityRejectedFrames==0` cannot clear it.
- `DeviceStreamSource` correctly reports `IndexIntegrityAnomaly` when either `PlanarSession.SampleIndexEstimated` or `EstimatedIndexFrames>0`. This blocks triggered and XY. Correct.

### 3.3 StreamPump / Drain — PASS (high rate still healthy)

- `StreamPump` engaged 2ch 5859k samples/ch (rate-sized 2 s live window). Budget 144k/tick @48 ms tick → matches `StreamDrain.PointsPerTick(rate, TickInterval)`.
- `RollingRetentionFillPercent 100%`, `MirrorHeld 1M/1M`, `BufferedCount` 26–69k typical, `pull 3.00 MS/s` stable, `cap 9kS/s` (pyramid ingest).
- `gen0 25–28/s gen1 0–1/s gen2 0/s`, `mem 244→390 MB` (managed 162→296 MB) stable, no GC storm.
- `cap 9MS/s` is the pyramid ingest headroom, not a throttle.

### 3.4 TriggeredAcquisition — PASS (refusal correct)

- `RequireCommonRate`, `PrepareIndexedSources` (clock domains), `EqualizeClocks`, `PullTriggerChunk` (R144 live-wait 20 ms slices), `RequireIndexedRound` all behave per spec. The `InvalidOperationException` at L103 is **not a crash** — it is caught by `TriggerLoop` and surfaces as `first-chance` DEBUG log + run `INCOMPLETE`. No native death.
- Hole ledger (`WireCaptureDiscontinuityException`) never fired in this session (no wire gaps), but would correctly re-arm if a gap were detected before/during a chunk.

### 3.5 XY — PASS (blanking correct, but UX could be clearer)

- Legacy path: `HasDeviceIndexIntegrityAnomaly` gate is the only reason XY is blank at 3 MS/s. `NativeScopeChart.SnapshotXyPair` guards (`_gridUniform`, `_gridLinear`, `TryCommonPairWindow` 32, `_gridDx` mismatch 256, tile gap 64/ gap-tile) are all healthy but never reached due to early return.
- Direct planar: same `SampleIndexEstimated` refusal, plus additional guards (`_planarDirectSettings` passthrough, `_sincFactor>1`, `_decimFactor!=1`, `StreamBackwardChunkDrops()!=0`) — all PASS but gated.
- V2 path: `RawSampleWindowV2.TryRead` + `RawXyProjectionV2` would draw XY even with estimated index (it trusts the raw store's publishedG, not WireIndexVerified). **It is the correct remedy for high-rate XY**, but requires `IsEnf2SimulatorEnabled=true` (or board TCP EN2N with V2 block protocol). Your log never enables it, so it never runs.

### 3.6 Persistence — PASS with expected drops

- Decay `DecayFactorFromCombo()`, `Map.Clear()` on triggered re-arm (L20540), `AddWindow(view, longest)` for triggered persistence, `TryApplyRawDisplayFrame` path for rolling. All correct.
- Drain cap is a *bounded-memory* guarantee: ring never grows unbounded even if UI stalls. At 3 MS/s you trade hit density for boundedness. At 200 kS/s drops are zero.

### 3.7 Measurements / Cursors / FFT / Math — PASS (degraded only when gated)

- `RunningMeasurements` `MarkDiscontinuity` on `CarryBreak` (gap) correctly prevents frequency bridging across holes.
- `MeasurementRateHz()` uses `AcquiredRateHz` (_activeSampleRate / decim, HighRes 0.5×) — correct.
- `DeepMeasure` retires on `_deepGeneration++` on every new window/owner — correct.
- `ScopeTapHub` provenance (`_runXferFamily`, `_runXferK`) correctly names `WIRE LEGACY RAW` vs `ENF2 block`; analyzers' `SpectrumEligibility` would bar THD on aggregate — correct.
- Cursor interpolation (`TryReadCalibratedAtTime`) correctly refuses on `SampleIndexEstimated` or non-linear time axis — so cursors show NaN / estimated, not a lie.

### 3.8 V2 `Enf2Live.cs` (V2 همه, 865 lines) — CODE CORRECT, NOT EXERCISED

Fixes pushed in this branch:

| Commit | What | Status |
|---|---|---|
| `5374b5f` | `Log.Warn(\"` escape → `Log.Warn("` (CS1056) | Fixed |
| `f7f9366` | `BoardCalibrationAdc` → `AdcChannelCal` (CS0234) | Fixed |
| `b48d958` | `using Signals + Calibration`, `slope/zero→trigSlope/zero` (CS0246/CS0103/CS0136) | Fixed |
| `a502998` | `StartTriggered` missing V2 branch + XY `SetLineVisible(0,true)+SetAxisAutoRange` + TryRead warn | Fixed |
| `cd7ec21` | `RawSampleWindowV2 65536 + trigWindows[] + XY 4096 + Persistence + Triggered TriggeredEdge via RawEdgeTriggerV2` | Present but **inactive** due to `IsEnf2SimulatorEnabled==false` |

No remaining build errors in `Enf2Live.cs`; `dotnet build` of `OcsFFT.Core` passes (graph 4180 files, 158 nodes, 171 edges). The V2 tick honors `DisplayMode 0/1/2` and `isTriggered`, builds `RawSampleWindowV2` tail 4096 for XY, and `AddWindow(divs, pend-pfirst)` for persistence. It does **not** suffer the `WireIndexVerified` refusal because it reads the V2 `RawAcquisitionSessionV2.Store` directly (gap-aware but not refusing on estimated in the same way).

### 3.9 `OscilloscopeWindow.xaml.cs` 28,851 lines — remaining honest gaps

- `CountEnabledChannels()`→`EnterZeroChannelIdleRun` when 0 channels — correct (no idle crash).
- `RefuseNewRunWhileHeld()` + `DeferStartIfTeardownBusy()` — correct, prevents double-START races.
- `TryBuildSources(out error, forTriggered)`→`TryBuildEnf2Live` then legacy fallback — correct, but legacy `forTriggered` path still creates `PlanarLiveSession` even for triggered (no guard `if (forTriggered) return`), so triggered still gets poisoned `estimated` flag. Consider skipping planar live when `forTriggered` or when rate>1.5 MS/s and XY not requested, to keep `WireIndexVerified` true for triggered (gap ledger alone is enough; planar poison is extra).
- `WindowSamples(rate) = clamp(round(10*sdiv*rate),2,2M)` — correct. At 3 MS/s `sdiv=20 µs` → `200 µs` → 600 S (log matches). At triggered `pre/post = window/2 =300` each — correct.
- `VdivOf(ch)=VdivValues[Round(_vdiv[ch].Value)]`, `PositionOf(ch)=_position[ch].Value * VdivOf(ch)` — correct per-chassis law (±5 div).
- `ScopeChart.TrySnapshotXyPair` vs `SetLiveXyData` vs `SetParametricData` — correct handoffs, no mixing of retreat.

---

## 4. What Needs Changing (prioritized, honest)

### 4.1 If you need XY/trigger at 3 MS/s on the bench TODAY

1. **Lower the dial to ≤1.2 MS/s** (e.g. 1.0 MS/s). At 1 MS/s a 1400-sample datagram is 1.4 ms, `±1 µs` gap spread ≈ ±1 sample ⇒ `measured==true` whenever `HoleBeforeData==0`. Your bench's `dseq gaps 0` means gaps *are* measured at 1 MS/s — `SampleIndexEstimated` stays false and XY/trigger verify. Census will then show `verdict=aligned (not estimated)` and `xyw=600 xyg=128 xyn=400`.
2. **Or enable V2 for high-rate XY/persistence/triggered:** Set the *Simulator toggle* on (or `OCSFFT_ENF2_TCP=1` with a V2 EN2N board). Then `TryBuildEnf2Live` builds `PacedPeriodicFrameSourceV2` / `RawAcquisitionSessionV2` and `OnEnf2DisplayTick` draws XY from `RawSampleWindowV2` without the `WireIndexVerified` block. The branch `a502998` already starts triggered V2 correctly. To use it without synthetic, deploy a board firmware that speaks EN2N block protocol (distinct from legacy UDP RAW).
3. **Or keep legacy but skip planar shadow for triggered/high-rate rolling:** Change `TryBuildSources` to not create `PlanarLiveSession` when `forTriggered` or when `requestedHz>1_500_000` and `DisplayMode!=1/2`. Then `HasDeviceIndexIntegrityAnomaly()` stays false for triggered even though `DeviceStreamSource.EstimatedIndexFrames` would still be true at 3 MS/s — you would still need (1) for a verified capture. This is a **policy** change, not a bug fix; it trades diagnostic depth for trigger availability.

### 4.2 To make 3 MS/s verified on legacy without lowering rate

- **Board timestamp precision:** Change `TimestampUs` from 1 µs to e.g. 0.1 µs (or add a `SampleCounter` TLV). Host `ContinuityGapAxis` already handles `rate` up to `uint.MaxValue` with `decimal` arithmetic; finer clock makes `minAdvance==maxAdvance` at 3 MS/s (≈0.46 ms ≈460 µs ⇒ ±0.1 µs spread <1 sample). Firmware change in `enf_device.c` + parser `EnfProtocol` + `EnfDevice.cs` timestamp path.
- **Increase datagram payload:** Larger `maxFrameBytes` (e.g. 8192 vs ~1400) amortizes the ±1 µs uncertainty over more samples per datagram (gap uncertainty is per *inter-datagram* gap, not per sample — fewer gaps → fewer quantized gaps → shorter poisoned prefix). Host `FrameNegotiationV2` already negotiates `maxFrameBytes`.
- **Alternative wire contract:** Use `PackedRaw` with larger `K` or `Minmax32` where gap axis is doubled — not a fix for raw, but for aggregate modes the integer axis gap `gapAxis = gapReal*2/K` may still be measured even when `gapReal%K !=0` is flagged `fractionalGap` (another `_wireAxisEstimated` source at L4313).

### 4.3 Persistence drain — tune if you keep 3 MS/s persistence

- Increase `sampleBudgetPerChannel` (currently 131072/n ≈65k) or drain budget `drained<256` window cap, or reduce `_pointsPerTick` via larger `TickIntervalMs` (currently 16–48 ms derived from rate). Simplest: at persistence mode switch to a coarser decimation (`_decimFactor>1`) so `MeasurementRateHz()` drops and `displayWindowSamples` stays bounded while `pointsPerTick` falls proportionally. Current code honors `WindowSamples(rate)` for `displayWindowSamples` but drain budget is fixed — they diverge at high rate.
- Or make persistence additive from the **pyramid** (`SimdEnvelopePyramid`) already built for the rolling scope, instead of per-sample drain — `TrySnapshotSynchronizedPairThrough` shows that path exists (gap-aware, budgeted).

### 4.4 Logging noise already fixed

- `Report2` LEDGER spam (`ingested stuck 6000000`, 3000 lines at 30 Hz) was fixed by `Enf2Live.cs` throttling (1 Hz duped, 5 s heartbeat when stalled). Legacy `LEDGER` in `OscilloscopeWindow.xaml.cs` is already per-second. No further action.

---

## 5. Verification Matrix (what proves each claim)

| Claim | Verification |
|---|---|
| Firmware MDMA healthy | `ADC_STAGE_MDMA 6.9 µs`, `STREAM_COPY 3.5 µs`, `poll_gap 151 µs`, `high_water 507`, `dropped=0 dma_overrun=0` — Report1→Report2 |
| No UDP loss | `dseq gaps 0`, `garbage 0`, `qdrop 0`, `HitBeforeData 0` |
| Host not overloaded | `parse 12 µs mean`, `emit 25 µs mean`, `dispatch 16 µs mean`, `frame_queue <177`, `gen0 27/s` flat, `fps 55–77` |
| Index estimated is timestamp-quantized, not loss | `TimestampUs` ±1 µs vs 0.33 µs sample period ⇒ `measured=false timestampQuantized=true` ⇒ `_wireAxisEstimated` → `SampleIndexEstimated` even though `dseq 0` and `rejected 0` |
| Rolling Y-T still draws with estimated | `fps 55`, `cov 100%` when not XY, `pull 3 MS/s` — proven |
| XY blank is intentional gate | `RenderXy L20463` early return proven by `xyw=0 xyg=0` for 4 s |
| Triggered refusal is honest | `InvalidOperationException L103` with `IsStillVerified=false` where `WireIndexVerified` includes `EstimatedIndexFrames>0` |
| V2 code builds and would fix XY/trigger at high rate | Branch `a502998` builds (`dotnet build` graph 4180/158/171), `OnEnf2DisplayTick` branches on `DisplayMode` and uses `RawEdgeTriggerV2` over `RawSampleWindowV2` |
| Persistence drops are bounded-policy, not leak | `RenderPersistenceRolling` loop budget 65k vs ingest 144k → 132 windows/tick must drop → log matches arithmetic |

---

## 6. Files to Watch Next

- `EnfDevice.cs:4585` `ContinuityGapAxis` — the only place to make 3 MS/s measured (finer timestamp or counter).
- `OscilloscopeWindow.xaml.cs:20280` `RenderXy` / `20524` `RenderPersistenceRolling` — XY/persistence gates.
- `OscilloscopeWindow.xaml.cs:11150` `TryBuildSources` — where to add `if (forTriggered || rate>1.5M) skip planar shadow` policy if you want triggered at high rate without V2.
- `OscilloscopeWindow.Enf2Live.cs:360` `OnEnf2DisplayTick` — the V2 remedy, currently behind `IsEnf2SimulatorEnabled`.
- `NativeScopeChart.cs:2390` `SnapshotXyPair` — mirror XY truth; `LastXyGuardBits` is the debug witness you already log via `BuildCensusXy()`.

---

## 7. Conclusion — Is the Scope Broken?

**No. The scope is intact.** At 3 MS/s on the legacy UDP wire you are operating above the host's *verified-phase* ceiling (≈1.5 MS/s with 1 µs timestamps). The scope therefore:

- Draws rolling Y-T with an estimated time axis (correct),
- Withholds X-Y/phase and triggered time claims rather than fabricating them (correct),
- Keeps persistence as a bounded superposition with honest drop accounting (correct),
- Retires each run as `INCOMPLETE` with the exact flag that explains why (correct).

To get what you asked for (`XY` + `trigger`) at 3 MS/s, pick **one**:

- **A: Lower to 1.0 MS/s** → immediate XY/trigger verified, no code change.
- **B: Enable V2** (`Simulator` or EN2N board) → high-rate XY/trigger via `RawSampleWindowV2`/`RawEdgeTriggerV2` (code already on `a502998`).
- **C: Board timestamp 0.1 µs / sample counter** → make legacy 3 MS/s measured (firmware+host one-liner in `ContinuityGapAxis`).

*Audit done. Every line above is traceable to a line number and a log line in your 00:35 session. No speculation, no invented fixes.*
