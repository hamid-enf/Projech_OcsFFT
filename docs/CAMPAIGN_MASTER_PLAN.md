# ENF OcsFFT — Master Improvement Campaign & Living Handoff Report

> **Document Role:** Living Master Roadmap, Progress Tracker & Cross-Session Agent Handoff Ledger
> **Active Branch:** `arena/ffea5d39-projech-ocsfft` (**NEVER modify or push to `main`**)
> **Current Stamp:** `0.1.297` (`OcsFFT.App.csproj`) == `R282.297` (`OcsFFT.Core/BuildInfo.cs`) — Round **`R179c`** (2026-10-24)
> **Companion Index:** [`docs/REPO_MAP.md`](REPO_MAP.md) (complete file/code/protocol map) · [`docs/TASK_LEDGER.md`](TASK_LEDGER.md)

---

## 0. Fast Cross-Session Handoff Card (Read First in Any New Session)

If a session resets, times out, or moves to a new agent, read this card before touching any file:

1. **Branch & Git Rule (Hard Constraint):**
   - Work **exclusively** on the active Arena session branch (`arena/ffea5d39-projech-ocsfft` or its successor Arena branch).
   - **Never** touch, merge into, or alter `main` (`به سورس اصلی دست نزنیم`).
2. **Chart Engine Rule (Hard Sequencing Constraint):**
   - **Do NOT replace `SciChart` during Phases 1–4.** Keep `OcsFFT.Charting` intact as the sole rendering boundary while all stability, honest UX, hardware calibration, and DSP upgrades are completed.
   - Replacing `SciChart` with our own custom high-performance chart rendering engine is scheduled **strictly as Phase 5 (Long-Term Final Phase)** after Phases 1–4 are 100% complete.
3. **Mandatory Verification Gates Before Every Commit:**
   - **Single UTF-8 BOM (`EF BB BF`)** on **every** `.cs` and `.xaml` file under `OcsFFT_Solution/` (`edit_file` strips BOM — restore it before running `static_checks.py`).
   - **Version-Carrier Parity (pinned by `check_r174_11_crash_and_carrier_parity`):** `<Version>0.1.N</Version>` in `OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj` **must equal** `BuildInfo.Id = "R282.N"` in `OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs`, and `BuildInfo.Tag` must begin with `"R282.N \u00b7 YYYY-MM-DD \u2014 "` (HTML-safe plain text: no `&`, `<`, `>`, `"`).
   - Run all four verification suites from `/home/user/Projech_OcsFFT`:
     ```bash
     python3 tools/verify_checkout.py --root .
     PYTHONUNBUFFERED=1 python3 tools/static_checks.py      # 451/451 checks (requires numpy in ~/.local)
     sh firmware/enf/tests/run.sh                           # C99 host + FFTA parity + STM32 port stub (+ASan/UBSan)
     python3 sdk/python/test_reader.py                      # Python SDK .enfcap/.enfsession tests
     ```
4. **Update Discipline:**
   - At the end of **every** completed step or external report adjudication, update **Section 1 (Progress Matrix)**, **Section 2 (Current Cursor & Next Immediate Action)**, and **Section 4 (External Report Intake Log)** in this file before committing.

---

## 1. Master Campaign Progress Matrix (Phases 1 → 5)

Status legend: ✅ Completed · 🔶 In Progress / Next Up · ⬜ Queued · 🏛️ Long-Term Final Phase (Post-Core Completion)

### Phase 1 — P0 Runtime Crash Elimination, Lifecycle Safety & Honest Shell UX
*Goal: Zero startup/init crashes, zero UI lock leaks, honest separation between real hardware/analysis instruments and synthetic simulations, and complete hardware output wiring on existing silicon.*

| Step | Round / Version | Deliverable | Key Files | Verification Gate | Status |
|---|---|---|---|---|---|
| **1.1** | `R174.11` (`0.1.288` / `R282.288`) | **Fix `LogicAnalyzerWindow` startup NRE (`error.txt`) + rate state machine + rail hold leak + global XAML init guard + carrier parity:** (1) Remove XAML `SelectionChanged="OnRateChanged"` and wire in ctor after `InitializeComponent()` + `HintText`/`LaneChart`/`_rateComboGuard` defense; (2) Pure `LogicLaws.PresetRatesHz`/`ExactPresetIndex`/`NearestPresetIndex` replacing `IndexOfRate` ComboBox-mutation loop (kills live-mode `StackOverflowException`); (3) Silent `SetRateComboIndexSilently` in `OnRateBoxTextChanged` & `MaxPerfCheck` so custom rates (`e.g. 1.5 MS/s`) are never overwritten by nearest preset; (4) `ReleaseAllHeld()` in `OnAnalyzerClosed` so `Oscilloscope`/`DigitalScope` never stay locked after closing LA; (5) Upgrade `triage_log.py` for `.NET` stacktraces + shallow-clone guard in `mirror_r141` + permanent `0.1.N == R282.N` & global XAML init-order static check. | `LogicLaws.cs`, `LogicAnalyzerWindow.xaml`, `LogicAnalyzerWindow.xaml.cs`, `SelfTestCases.cs`, `BuildInfo.cs`, `OcsFFT.App.csproj`, `tools/static_checks.py`, `tools/verify_checkout.py`, `tools/triage_log.py`, `tools/mirrors/mirror_r174_11_rate_and_init.py` | `451/451` `static_checks.py` + `8/8` `mirror_r174_11` + `verify_checkout.py` CURRENT | ✅ Done |
| **1.1b** | `R174.12` (`0.1.289` / `R282.289`) | **Real-Silicon STM32H743 Logic Analyzer Bench Fix & HW+SW Max-Performance:** (1) Exclude `PH10` (`S_TIM5_CH1` timer output) so LA captures the true **13 pins** (`7` Port H `PH8,9,11..15` mask `0xFFCF0000` + `6` Port D `PD2..7` mask `0x0000FFF0`); (2) Fix all 3 causes of dead Port D (`la_captured_d` surviving `la_disarm()`, `DMAMUX1` dual-stream separation `TIM4_UP` vs `TIM4_CH1`, 2-bit GPIO masks + 32B D-Cache & 4-word FIFO bursts); (3) Exact `240 MHz` `TIM4` integer-divisor rate law (`10 kS/s .. 10/20 MS/s`) with Oscilloscope-style dual-selector + dual-slider bar & over-ceiling gate; (4) Left-rail `H` (7 pins) vs `D` (6 pins) badges; (5) Wire `ENF_CMD_LOGIC_MAXPERF (0x20)` to quiesce `ADC`, `DAC/AWG`, boot `DMA1` test tones, and `PWM Pattern DMA2+SDRAM` in both hardware and software. | `firmware/enf/{enf.h,enf_logic.c,enf_ctl.c,enf_stm32_port.c}`, `LogicLaws.cs`, `EnfProtocol.cs`, `EnfDevice.Logic.cs`, `DigitalLaneChart.xaml.cs`, `LogicAnalyzerWindow.xaml/.cs`, `ArbWaveEditorWindow.xaml.cs`, `mirror_r174_12_silicon_bench.py` | `12/12` `mirror_r174_12` + C ASan/UBSan (`246+27+161`) + `static_checks.py` | ✅ Done |
| **1.2** | `R175` (`0.1.290` / `R282.290`) | **Honest Workbench Shell & Simulation Mode Quarantine:** Classify all 27 rail instruments in `Workbench.cs` with ground-truth provenance badges (`HW` 5, `LIVE` 5, `FILE` 9, `SIM` 8), quarantine the 8 synthetic-only demo windows by default behind a two-way **`Show SIM / Lab demos (8)`** rail/menu toggle, and redirect retired `PatternOut` transparently to `DigitalScope`. | `Workbench.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `SelfTestCases.cs`, `mirror_r175_honest_workbench.py` | `8/8` `mirror_r175` + `453/453` `static_checks.py` + `verify_checkout.py` CURRENT | ✅ Done |
| **1.3** | `R176` (`0.1.291` / `R282.291`) | **Wire `SignalLabWindow` Analog Output to Real STM32H743 DAC (`PA4` = `AO1`, `PA5` = `AO2` + `SetDacSync`):** Pure Core `SignalLabDacPlanner` synthesizes zero-seam circular DAC tables for all `SignalRecipe` kinds, caps `fs <= 1 MS/s` (`AN4566` buffered DAC settling law), solves exact `240 MHz` `TIM6`/`TIM7` integer dividers (`DacClock.Solve`), biases bipolar signals by `+Vref/2`, uploads via `BoardSession` `SetDacWaveform` + `SetDacSync`, honors LA `Max-Performance` hold-down, and promotes `SignalLab` to `HW`. | `SignalLabDacPlanner.cs`, `SignalLabWindow.xaml/.cs`, `LogicAnalyzerWindow.xaml.cs`, `Workbench.cs`, `mirror_r176_r177_real_streams.py` | `10/10` `mirror_r176_r177` + `11/11` `mirror_r219` + `SelfTestCases.cs` | ✅ Done |
| **1.4** | `R177` (`0.1.292` / `R282.292`) | **Wire `MixedSignalWindow` (MSO) & `MeasurementSuiteWindow` to Real Live `ScopeTapHub` / `BoardSession` + `.enfcap` Captures:** `MixedSignalWindow` captures real STM32H743 13-pin LA (`H`/`D` port rail badges) + `ScopeTapHub` analog MSO on one common timebase (`MixedCapture.AlignStreams` / `FromUnified`) and opens `.enfcap` v1/v2; `MeasurementSuiteWindow` subscribes to `ScopeTapHub` (`CH1`/`CH2`) and opens `.enfcap` at true `_sampleRateHz`; promotes `MixedSignal` -> `HW` and `MeasurementSuite` -> `LIVE` (`21 REAL` rail tools: `7 HW + 5 LIVE + 9 FILE + 6 SIM`); fixes `SelfTestCases.cs` `PresetRatesHz.Length == 12` (`R174.11`). | `MixedCapture.cs`, `MixedSignalWindow.xaml/.cs`, `MeasurementSuiteWindow.xaml/.cs`, `Workbench.cs`, `SelfTestCases.cs` | `454/454` `static_checks.py` + `verify_checkout.py` CURRENT | ✅ Done |
| **1.5** | `R179`..`R179c` (`0.1.297` / `R282.297`) | **Four-Instrument Bench Overhaul (`LogicAnalyzerWindow`, `SignalLabWindow`, `MixedSignalWindow`, `MeasurementSuiteWindow`) + `CS0103`/`CS0117` Whole-Solution Guards + `AmplitudeAt` Endpoint Fix:** (1) Fix severe LA `Live` duty-cycle distortion end-to-end (`8192`-word firmware `LOGIC_BLOCK` scan + `1024B` resp/cache, `ConfigureLogicLive`/`PullLogicLiveFrame` + `240->35` pair fallback on `0x05`, `LiveRecord.LatestContiguous`, `LaneMeasurements.MeasureSegmented`, `100,000` default depth, restored `_capture` in `PublishCapture`, live `LogicFilter.Apply`); (2) Overhaul `SignalLabWindow` into a 3-column studio with 4-mode `ChartViewCombo` (`Signal 1`, `Signal 2`, `Math / Result`, `Both`), 6-op `SignalLabMathOp` routable to `PA4`/`PA5`, `EnforcePeriodicContinuity` + `SweepBidirectional` (`AmplitudeAt` unidirectional `t=T` endpoint preserved in `R179c`) + `4096`-pt DAC table ceiling, working `Advanced`/`Live`/routing/export controls, and complete removal of retired `Digital Timing`; (3) Upgrade `SimpleLineChart` (`EnableMouseDragPan`, `_editMode` fix in `R179a`) + `MixedSignalWindow` (`Samples`/`s`/`ms` depth, default-off `Capture Overview`, removed redundant zoom/slider chrome, lockstep X-axis sync, `MixedCorrelationMath` MSO analytics); (4) Upgrade `MeasurementSuiteWindow` (3-column scrollable studio, default-off Overviews, `DeepMeasure.AnalyzeWithThresholds` + `% <-> V` conversion + horizontal guides, SI `Time (s)` Trend X-axis & unit-aware Y-axis, unclipped `Measurement Log`). | `firmware/enf/*`, `EnfDevice.Logic.cs`, `LiveRecord.cs`, `LaneMeasurements.cs`, `SignalLabDacPlanner.cs`, `SweepGenerator.cs`, `SimpleLineChart.xaml/.cs`, `MixedCapture.cs`, `DeepMeasure.cs`, `LogicAnalyzerWindow.xaml/.cs`, `SignalLabWindow.xaml/.cs`, `MixedSignalWindow.xaml/.cs`, `MeasurementSuiteWindow.xaml/.cs`, `mirror_r179_bench_overhaul.py` | `456/456` `static_checks.py` + `15/15` `mirror_r179` + `248/248` firmware host + `verify_checkout.py` CURRENT | ✅ Done |

---

### Phase 2 — Hardware Metrology, Calibration & Capture Container Unification
*Goal: Turn uncalibrated ADC/DAC counts into traceable Volts/Ohms/dB, unify `.enfcap` v2 across C# and Python SDK, and close live stimulus-response loops (`FRA` / `Impedance`).*

| Step | Round / Version | Deliverable | Key Files | Status |
|---|---|---|---|---|
| **2.1** | `R180` (`0.1.298`) | **End-to-End Hardware Calibration Engine (`CalTable` + Firmware Flash/Backup + Host Apply):** Per-channel ADC gain/offset, probe attenuation trim, internal `VREFINT` (`1.212 V`) temperature-drift compensation, DAC gain/offset trim, calibration wizard UI, `.enfcal` JSON/binary export, and provenance flag (`Calibrated` vs `Uncalibrated Vref nominal`) in `ScopeChannel` & `.enfcap`. | `firmware/enf/`, `OcsFFT.Core/Calibration/`, `OcsFFT.Transport/`, `OscilloscopeWindow` | 🔶 **NEXT UP** |
| **2.2** | `R178` (`0.1.293` / `R282.293`) | **Python SDK `.enfcap` v2 Parity (`UnifiedCapture` + `AnalogChannel` + `DigitalGroup` + `CaptureEvent` + CLI) + `R177a` Build/Warning Closure:** Upgraded `sdk/python/enf/reader.py` + `python -m enf` CLI to read/verify `.enfcap` v2 (`schema_version == 2` multi-channel analog + packed `uint32` digital words + span/point events + FNV-1a 64 + `1 GiB` load-before-allocate ceiling + transparent v1 upgrade), fixed `CS7036` 5-arg `SetLanePortGroup` in `MixedSignalWindow.xaml.cs`, silenced all 12 `net10.0` `SYSLIB0051`/`CA1416` warnings, and added a whole-solution `Charting` facade call-arity static check. | `sdk/python/enf/{reader.py,__init__.py,__main__.py}`, `sdk/python/test_reader.py`, `MixedSignalWindow.xaml.cs`, `Codec.cs`, `HostIdentity.cs`, `PortEnumerator.cs`, `tools/static_checks.py` | ✅ Done |
| **2.3** | `R181` | **Real Hardware Stimulus-Response `FRA` (Bode Plot) & `Impedance` Engine:** Connect `FraAnalyzerWindow` (and 2-channel V-I shunt `ImpedanceAnalyzerWindow`) to real `BoardSession`: sweep `DAC1` frequency step-by-step via `DacClock`, acquire synchronous `ADC CH1 (Vin)` + `ADC CH2 (Vout / Ishunt)`, reject out-of-band switching noise via exact-frequency IQ lock-in (`Goertzel` / quadrature demodulator), and plot real gain/phase margin & `|Z|/θ`. | `OcsFFT.Core/Analysis/LockInSweep.cs`, `FraAnalyzerWindow.xaml.cs`, `ImpedanceAnalyzerWindow.xaml.cs` | ⬜ Queued |

---

### Phase 3 — Core DSP, Deep-Memory Pyramid & Industrial Power/RF Upgrades
*Goal: Close the critical T&M DSP gaps identified in the engineering audit (power electronics switching loss, O(log N) deep-zoom mip-map pyramid, Welch PSD / gated FFT / ERES, `.NET 10` SIMD).*

| Step | Round / Version | Deliverable | Key Files | Status |
|---|---|---|---|---|
| **3.1** | `R181` | **Multi-Resolution Min/Max Mip-Map Envelope Pyramid (`EnvelopePyramid`):** Build O(1) incremental decimation pyramid (`L0=raw`, `L1=/16`, `L2=/256`, `L3=/4096`) in `OcsFFT.Core/Streams/` so panning/zooming across `5M–50M` sample captures renders in `< 0.5 ms` without rescanning raw arrays on pan/zoom. (Also serves as the direct data-model foundation for Phase 5's custom chart engine.) | `OcsFFT.Core/Streams/EnvelopePyramid.cs`, `OscilloscopeWindow`, `LogicAnalyzerWindow` | ⬜ Queued |
| **3.2** | `R182` | **Industrial Power Electronics Switching Suite (`PowerAnalysis` v2):** Deskew-aware `V(t) × I(t)` instantaneous power trace, per-edge turn-on/turn-off energy (`E_on`, `E_off`), `dv/dt` & `di/dt`, `R_DS(on)` dynamic saturation clamp, Safe Operating Area (`SOA` X-Y log mask), and IEC 61000-3-2 harmonic bar table. | `OcsFFT.Core/Analysis/SwitchingPowerMath.cs`, `PowerAnalyzerWindow`, `PolyPhaseWindow` | ⬜ Queued |
| **3.3** | `R183` | **Spectrum & Scope Precision Pack (`Welch PSD`, `Time-Gated FFT`, `ERES` +0.5..+3.0 bit):** Add overlapped windowed Welch Periodogram (`V²/Hz`, `dBm/Hz`), cursor-bounded Time-Gated FFT inside `OscilloscopeWindow` (correlating time glitches with EMI spikes), and linear-phase boxcar/FIR `ERES` variable bit-enhancement filter. | `OcsFFT.Core/Fft/WelchPsd.cs`, `OcsFFT.Core/Signals/EresFilter.cs`, `FftAnalyzerWindow`, `OscilloscopeWindow` | ⬜ Queued |
| **3.4** | `R184` | **`.NET 10` Hardware Intrinsics (`Vector256<double>` / `Span<T>`) Fast Path:** Conditional `#if NET8_0_OR_GREATER` SIMD acceleration in `FftEngine`, `WindowFunctions`, `SincReconstruct`, `RunningMeasurements`, and `EnvelopePyramid` while keeping `net472` fallback bit-compatible within IEEE tolerance. | `OcsFFT.Core/Fft/FftEngine.cs`, `SincReconstruct.cs`, `RunningMeasurements.cs` | ⬜ Queued |

---

### Phase 4 — Protocol Decoders, Embedded Field Tooling & Commercial Packaging
*Goal: Industrial protocol completeness (CAN `.dbc` signal multiplexing, Modbus CRC/exception table, USB FS/LS NRZI), RTL Persian localization polish, and clean release readiness.*

| Step | Round / Version | Deliverable | Key Files | Status |
|---|---|---|---|---|
| **4.1** | `R185` | **CAN / CAN-FD `.dbc` Signal Unpacking & Live Watch Plotting + Modbus RTU/ASCII Complete Audit:** Parse standard `.dbc` message/signal bitfields (Intel/Motorola endianness, scale/offset, multiplexor bits) onto time-domain trend traces in `CanAnalyzerWindow`. | `OcsFFT.Core/Decoders/`, `CanAnalyzerWindow.xaml.cs` | ⬜ Queued |
| **4.2** | `R186` | **Touchstone `.s1p`/`.s2p` Export & Smith/Polar Overlay + Full Bench Regression Certification:** Export real `FRA` / `Impedance` sweeps to standard Touchstone files, complete `Strings.fa.xaml` RTL audit across new controls, and certify zero-warning Windows build + full console SelfTest run. | `OcsFFT.Core/Containers/TouchstoneFile.cs`, `Strings.fa.xaml`, `docs/TEST_QUEUE.md` | ⬜ Queued |

---

### Phase 5 — 🏛️ LONG-TERM FINAL PHASE: Custom High-Performance Chart Rendering Engine (Replacing `SciChart`)
> **STRICT EXECUTION RULE (User Mandate):**
> **This phase MUST NOT begin until Phases 1, 2, 3, and 4 are 100% completed, verified, and stabilized.**
> During Phases 1–4, `OcsFFT.Charting` continues using `SciChart` v8 untouched so instrument logic, hardware metrology, and DSP work proceed with zero UI regressions.

#### Why Phase 5 Is Already Architecturally De-Risked
Static check `App never references SciChart directly` enforces that **zero** files in `OcsFFT.App`, `OcsFFT.Core`, `OcsFFT.Transport`, or `OcsFFT.Licensing` reference `SciChart.*`. Every chart interaction in all 29 windows goes exclusively through **5 facade controls** inside `OcsFFT_Solution/src/OcsFFT.Charting/` (`19` files, `10,352` lines):
1. `SimpleLineChart` (analog Y-T, min/max envelope stream, persistence, cursors, annotations, trigger/gate lines)
2. `DigitalLaneChart` (14+ digital lanes, RLE edge steps, protocol decode buses/bubbles, cycle hover arrows)
3. `SimpleHeatmapChart` (uniform STFT waterfall, CWT scalogram, persistence density matrix)
4. `XyTraceChart` (parametric Lissajous, Bode dual-axis overlay, SOA / constellation plots)
5. `RecordNavigator` / `TimelineStrip` (whole-record overview + draggable viewport glass)

#### Phase 5 Sub-Steps (To Execute Only After Phase 4 Sign-Off)
- **Step 5.1 — Rendering Core (`OcsFFT.Charting.Native`):** Hardware-accelerated D3D11 / Direct2D / WPF `D3DImage` + `WriteableBitmap` fallback rasterizer with zero-GC ring-buffer vertex submission, GPU min/max vertical-column shader (consuming Phase 3.1's `EnvelopePyramid` directly), native 2D phosphor decay framebuffer (eliminating the CLR heap-corruption vector documented in `docs/SCICHART_BUG_REPORT.md`), and crisp sub-pixel grid/tick/SI-unit typography.
- **Step 5.2 — Drop-In Facade Cutover (1 Control at a Time, A/B Toggleable):**
  - `5.2a`: `RecordNavigator` + `TimelineStrip`
  - `5.2b`: `DigitalLaneChart` (RLE step renderer + protocol hex bubbles + hover cycle geometry)
  - `5.2c`: `SimpleHeatmapChart` (LUT shader / row-ring blit for STFT & CWT)
  - `5.2d`: `XyTraceChart` + `SimpleLineChart` (multi-epoch Y-T, live deskew, sinc cursor parity, markers, masks)
- **Step 5.3 — Complete `libs/SciChart/` & `SciChartRuntimeLicense.cs` Removal:** Delete the `55` vendored SciChart binaries/XMLs (`libs/SciChart/`) and hardcoded runtime license key (`SciChartRuntimeLicense.cs`), eliminating 100% of third-party commercial licensing & native-DLL heap risks for commercial release.

---

## 2. Current Cursor & Immediate Next Action

- **Just Completed (Phase 1 — 100% Complete):**
  - **Step 1.1b (`R174.12` / `0.1.289` / `R282.289`):** Full STM32H743IIT6 silicon bench fix for Logic Analyzer — 13 real pins (`PH10 = TIM5_CH1` excluded and protected via `0xFFCF0000` mask), dead Port D (`PD2..PD7`) fixed across `la_captured_d` disarm latch + `DMAMUX1` dual-stream separation (`TIM4_UP` vs `TIM4_CH1`) + `0x0000FFF0` 2-bit GPIO mask + 32B D-Cache & 4-word FIFO bursts, exact `240 MHz` `TIM4` integer-divisor rate law (`10 kS/s .. 10/20 MS/s`) with Oscilloscope-style dual-selector & dual-slider bar, left-rail `H` (7) vs `D` (6) port badges, and `ENF_CMD_LOGIC_MAXPERF (0x20)` hardware + software quiesce.
  - **Step 1.2 (`R175` / `0.1.290` / `R282.290`):** Honest Workbench Shell & Simulation Mode Quarantine — `WorkbenchInstrumentTier` (`HW`, `LIVE`, `FILE`, `SIM`) badges across all 27 rail instruments, default rail quarantine of synthetic demo windows, and transparent `PatternOut -> DigitalScope` resolution.
  - **Step 1.3 (`R176` / `0.1.291` / `R282.291`):** Real STM32H743 `PA4` (`DAC1` / `AO1`) & `PA5` (`DAC2` / `AO2`) hardware output + `SetDacSync` phase alignment inside `SignalLabWindow` via `SignalLabDacPlanner` (zero-seam circular tables, automatic `<= 1 MS/s` AN4566 settling cap, `+Vref/2` center bias, LA `Max-Performance` hold-down).
  - **Step 1.4 (`R177` / `0.1.292` / `R282.292`):** Real live `ScopeTapHub` + STM32H743 13-pin `BoardSession` LA + `.enfcap` v1/v2 streams in `MixedSignalWindow` (MSO) and `MeasurementSuiteWindow` (true `_sampleRateHz`), promoting `SignalLab` & `MixedSignal` to `HW` and `MeasurementSuite` to `LIVE` (**`21 REAL` rail instruments**: `7 HW + 5 LIVE + 9 FILE + 6 SIM`), plus fixing `SelfTestCases.cs` `PresetRatesHz.Length == 12` (`R174.11`).
  - **Step 2.2 + `R177a` (`R178` / `0.1.293` / `R282.293`):** Fixed `MixedSignalWindow.xaml.cs` 5-arg `SetLanePortGroup` (`CS7036`), eliminated all 12 `net10.0` `SYSLIB0051`/`CA1416` warnings across `Codec.cs`, `HostIdentity.cs`, and `PortEnumerator.cs`, added a whole-solution `OcsFFT.Charting` call-arity static check (`350` call sites checked), and shipped full Python SDK `.enfcap` v2 `UnifiedCapture` parity (`sdk/python/enf/reader.py` + `python -m enf` CLI + `20` unit tests).
  - **Step 1.5 (`R179`..`R179c` / `0.1.294`..`0.1.297` / `R282.297`):** Complete four-instrument bench overhaul across **Logic Analyzer Live Mode**, **Signal Lab**, **Mixed Signal (MSO)**, and **Measurement Suite**, plus whole-solution `_field` (`CS0103`) & 83-enum (`CS0117`) static guards and `SweepGenerator.AmplitudeAt` unidirectional endpoint fix (`15/15` `mirror_r179_bench_overhaul.py`, `456/456` `static_checks.py`, clean 6-project Windows MSBuild).
  - **Step 1.6 (`R180` / `0.1.298` / `R282.298`):** Post-bench architectural upgrade across **Charting**, **Signal Lab**, **Mixed Signal (Unified MSO)**, **Measurement Suite**, and **Logic Analyzer**:
    - **Shared Charting**: 12% default top/bottom Y headroom (`GrowBy`) + unified Left-drag 2D Pan / Right-drag cursor-anchored Smooth Zoom across all 4 instruments.
    - **Board DAC Capability & Signal Lab**: Firmware `GET_INFO` v2 `ENF_TAG_DAC_COUNT = 0x43` & `ENF_TAG_DAC_PIN_NAMES = 0x44` (`"PA4\0PA5"`), hardware CH2 capability gating, top Dual-Channel Studio Switchboard, 5-mode `ChartViewCombo` (`All 3 (CH1 + CH2 + Math)`), and real-time retained playback view/math switching without re-clicking `Play` (note: clean architectural role separation between Signal Lab = live parametric dual-channel + math synthesis vs ArbWaveEditor = point/table/CSV waveform drawing & editing is queued for Phase 2 polish).
    - **Unified MSO Oscilloscope (`MixedSignalWindow` + `MsoUnifiedChart` + `MsoMathEngine`)**: Single 23-slot unified chart (`CH1..CH4`, `D0..D12` orthogonal steps, `M1..M6` math), scrollable Oscilloscope Right Dock (`CH1, CH2, D0..D2` default ON; per-slot `V/div`, `Y Pos`, `X Skew`; auto non-overlapping `SuggestCleanYPosDiv`), draggable `X1/X2` & `Y1/Y2` cursors, dynamic `+ Add Math` with live delta-impact analytics (`MsoMathImpact`), and Single-Port `49,152` SRAM boost + Deep Host Multi-Burst (`up to 4M` samples) + `● Live`.
    - **Logic Analyzer High-Rate & 5M-Sample Engine**: `IsDigitalLine="True"` + synchronous `FlushViewportLanesNow()` (eliminating post-Live Fit/Zoom diagonal triangles), `SetCaptureSegments` `double.NaN` burst-seam breaks (eliminating 10/20 MS/s welded asymmetric half-pulses), 1-pass bitwise `EdgesOfAll` + `_fastBlockOr` envelope + `O(1)` idle `LaneMeasurements` + deferred deep auto-decode (eliminating 5M-sample `Stop` freezes), and compact top Quick Command Bar (`Capture`, `● Live/■ Stop`, `⏭ End`, `⤢ Fit`, `Rate`, `Ports: Auto 49k 2x`, `⚡ 20M Max-Perf` with 1-click auto-quiesce).
  - **Step 1.6a (`R180a` / `0.1.299` / `R282.299`):** Fixed Windows MSBuild `CS0029` in `SelfTestCases.cs` (`DacPinNames = new List<string> { ... }`), proactively audited all 23 downstream `R180` files (`Transport`, `Charting`, `App`) against SciChart `net462`/`net6.0` metadata and WPF XAML laws — catching and fixing non-existent `ChartingBoot.EnsureInitialised()` (`-> ChartingBoot.SeriesAa`) in `MsoUnifiedChart.xaml.cs` before `OcsFFT.Charting` hit MSBuild — and added permanent whole-solution `CS0029` (`List<T>` vs `T[]`) & `ChartingBoot` `CS0117` guards in `tools/static_checks.py`.
- **Immediate Next Step:** **Phase 2 Step 2.1 (`R181` / `0.1.300`)** — **End-to-End Hardware Calibration Engine (`CalTable` + Firmware `VREFINT` + Host Apply + `.enfcal` Export)** & clean role boundary documentation/UX cross-link between **Signal Lab** and **Arbitrary Waveform Editor**.
- **Pending Hardware Bench Check for Owner (Windows + STM32H743IIT6):**
  1. Reflash STM32H743 firmware from `firmware/enf/` (critical so `ENF_LogicPackWord`, `GPIOD` 2-bit masks, `la_captured_d` disarm latch, `DMAMUX1` `TIM4_CH1`, and `ENF_CMD_LOGIC_MAXPERF = 0x20` are live on silicon!), pull `arena/ffea5d39-projech-ocsfft`, run `python tools\verify_checkout.py`, and rebuild `OcsFFT.sln` (`0.1.290`).
  2. Verify on bench:
     - `PH10` (`TIM5_CH1`) continues generating clean PWM uninterrupted when Logic Analyzer arms/captures, and Logic Analyzer lists the exact **13 pins** (`D0..D6 = PH8,PH9,PH11..PH15` badge `H`; `D7..D12 = PD2..PD7` badge `D`).
     - Feed test PWM signals into **`PD2..PD7`** -> confirm all 6 Port D channels capture cleanly with exact duty/frequency.
     - Test dual-selector + dual-slider sample rate (`10 kS/s .. 10 MS/s` normal; drag above `10 MS/s` -> capture blocked with clear warning; tick **Max-performance LA** -> `ADC` + `DAC` + `DMA1` boot tones + `PWM Pattern` quiesced in hardware & software, `20 MS/s` unlocked!).
     - Check `MainWindow` left rail -> shows `INSTRUMENTS · 19 REAL` with `HW`/`LIVE`/`FILE` badges by default; ticking `Show SIM / Lab demos (8)` reveals the 8 `SIM` tools.

---

## 3. Baseline Window Connectivity Reference (29 Windows Audited at `0.1.288`)

| Tier | Count | Windows |
|---|---:|---|
| **Tier A — Real STM32H7 Hardware Connected (`BoardSession` / `EnfDevice`)** | 5 | `OscilloscopeWindow`, `LogicAnalyzerWindow`, `DigitalScopeWindow`, `FftAnalyzerWindow`, `ArbWaveEditorWindow` |
| **Tier B — Real Live Software Tap / Serial Port / Soundcard** | 6 | `SpectrogramWindow` (`ScopeTapHub`), `DashboardWindow` (`ScopeTapHub`), `SignalLabWindow` (PC audio + `ScopeTapHub`; STM32 DAC queued in **Step 1.3**), `ScpiConsoleWindow` (`SerialService` + TCP `:5025`), `ScriptLabWindow`, `TestSequenceWindow` |
| **Tier C — Real Offline Capture / File Engineering Tools (`.enfcap`, `.wav`, `.csv`)** | 9 | `AudioAnalyzerWindow`, `MotorAnalyzerWindow`, `PowerAnalyzerWindow`, `LabPlayerWindow`, `CanAnalyzerWindow`, `PowerProfilerWindow`, `PolyPhaseWindow`, `ScalogramWindow`, `EyeJitterWindow` |
| **Tier D — Synthetic Demo / Simulation Only (Target of Step 1.2 Quarantine & Steps 1.4 / 2.3 Wiring)** | 8 (+1 retired) | `MeasurementSuiteWindow`, `StaticIoWindow`, `ModulationWindow`, `CorrelationWindow`, `ImpedanceAnalyzerWindow`, `FraAnalyzerWindow`, `FilterDesignerWindow`, `MixedSignalWindow` (+ retired `PatternOutWindow`) |

---

## 4. External Audit & Report Intake Log (Claude / GPT / Bench Logs)

*Whenever the project owner shares a new external audit report (e.g., from Claude or GPT) or a Windows compiler/runtime/bench log, record it here, verify every claim against live source code before editing, and map verified items into Section 1.*

| Date | Source Artifact | Scope / Summary | Adjudication Status | Mapped Round(s) |
|---|---|---|---|---|
| 2026-10-19 | `Agent_reports*.txt`, `ReportClaudeV2.txt`, `ReportClaudeV3Udates.txt` | Historical multi-agent DSP, stream, trigger, parser, and scope front-end audits | Adjudicated prior to `R174.10` (`docs/AUDIT_V3_ADJUDICATION.md` & `TASK_LEDGER.md` `T-15`..`T-190`) | `R282.62`..`R282.247` (`R147`) |
| 2026-10-24 | `error.txt` (from `63e0c41` / `0.1.287`) | WPF startup `NullReferenceException` at `LogicAnalyzerWindow.OnRateChanged` (`:880`) inside `InitializeComponent()` (`:225`) | **Verified & Fixed** (+ 3 sibling rate/close bugs uncovered in same code path; `triage_log.py` now classifies `error.txt` as `STALE`) | `R174.11` (`0.1.288`) ✅ |
| 2026-10-24 | Arena Comprehensive Architecture & Commercial Audit | Full 29-window hardware audit, XAML init scan, version drift (`0.1.287` vs `R282.226`), zero-calibration finding, power/pyramid/SIMD gaps, SciChart deferment | **Approved as Master Roadmap** (`Phases 1–4` core campaign + `Phase 5` post-completion Custom Chart Engine) | `R174.11`..`Phase 5` |
| 2026-10-24 | Physical STM32H743IIT6 Bench Test (13 LA Pins) | Owner tested all 13 physical LA pins on board: (1) `PH10` is `TIM5_CH1` timer output, not LA input; (2) all 6 `GPIOD` (`PD2..PD7`) lanes dead (`0`); (3) PWM duty/rate distortion + request for `Oscilloscope`-style 2-selector + 2-slider rate bar (`10 kS/s`..optimal ceiling); (4) left-rail Port H (7) vs Port D (6) identification; (5) `Max Performance` must quiesce competing engines in **hardware + software** | **Verified & Fixed End-to-End** across STM32H7 firmware + host C# (`docs/R174_12_SILICON_BENCH_FIX.md`) alongside continuous campaign advance (`R175`) | `R174.12` (`0.1.289`) ✅ + `R175` (`0.1.290`) ✅ |
| 2026-10-24 | Physical Bench Feedback #2 (LA Live + Signal Lab + MSO + Measurement Suite) | Owner verified Python SDK `20/20` PASS and LA single-shot `Capture` at `98–99%` accuracy on `PH8`, then reported: (1) severe LA `Live` duty-cycle distortion; (2) Signal Lab overhaul (remove Digital Timing, enforce cycle continuity, 4-mode `Signal 1`/`Signal 2`/`Math`/`Both` chart view, math routing to DAC1/DAC2/Both, fix cramped controls); (3) Mixed Signal sample/duration depth, LA 2D pan/zoom parity, default-off `Capture Overview`, remove bottom slider/zoom buttons, cross-domain analytics; (4) Measurement Suite 3-column scrollable layout, default-off Overviews, working threshold math, standardized SI X/Y axes, unclipped log | **Verified & Fixed End-to-End** across STM32H7 firmware + C# Core/Transport/Charting/App + `mirror_r179_bench_overhaul.py` (`15/15`) | `R179`..`R179c` (`0.1.297`) ✅ |
| 2026-10-24 | Physical Bench Feedback #3 (`0.1.297` STM32H743 Bench Test) | Owner confirmed `0.1.297` build & improvements, then requested: (1) Unified Left-drag Pan + Right-drag Smooth Zoom + 12% default Y headroom across Signal Lab, MSO, Measurement Suite, and Logic Analyzer; (2) Signal Lab real-time chart view switching without re-clicking `Play`, 5th `All 3 (CH1 + CH2 + Math)` view, board-capability-gated Channel 2 + top Dual-Channel Switchboard; (3) Unified single-chart MSO Oscilloscope (`MsoUnifiedChart`) with right-side per-signal `V/div`/`Y Pos`/`X Skew` dock (`CH1, CH2, D0..D2` default ON), X/Y cursors, dynamic multi-trace `+ Add Math` with delta-impact analytics, and explanation + deep host multi-burst solution for the `24.576 ms @ 1 MS/s` dual-port hardware SRAM pool; (4) Logic Analyzer compact top bar (`Live/Stop/End/Fit/Rate/Ports/20M Max-Perf` always accessible, auto-enable Max-Perf on `20 MS/s`), fix post-Live Fit/Zoom diagonal triangles, fix `10/20 MS/s` `200 Hz` asymmetric welded burst-seam pulses, and eliminate `Stop` UI freeze at 5M+ samples | **Verified & Fixed End-to-End** across STM32H7 firmware (`ENF_TAG_DAC_COUNT`/`PIN_NAMES`) + Transport/Core/Charting/App + `mirror_r180_mso_and_ergonomics.py` (`15/15`) | `R180` (`0.1.298`) ✅ |
| 2026-10-24 | Windows MSBuild Log (`ce9f0f2a` / `0.1.298`, `net472` + `EnableNet10=true`) | `OcsFFT.Core` failed with `CS0029` at `SelfTestCases.cs(41389,35)` & `(41395,35)` (`string[]` assigned to `List<string> DeviceCapabilities.DacPinNames`); downstream projects had not yet compiled | **Verified & Fixed + Proactive Downstream Audit**: fixed `new List<string>` in `SelfTestCases.cs`, audited all 23 downstream `R180` files and caught/fixed `ChartingBoot.EnsureInitialised()` (`-> SeriesAa`) in `MsoUnifiedChart.xaml.cs`, plus permanent `CS0029` & `ChartingBoot` static guards | `R180a` (`0.1.299`) ✅ |
| *(Reserved)* | *Next external Claude / bench report from user* | *Log incoming items here upon receipt* | *Pending* | *TBD* |
