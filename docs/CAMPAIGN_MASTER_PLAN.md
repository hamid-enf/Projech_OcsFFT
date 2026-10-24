# ENF OcsFFT — Master Improvement Campaign & Living Handoff Report

> **Document Role:** Living Master Roadmap, Progress Tracker & Cross-Session Agent Handoff Ledger
> **Active Branch:** `arena/ffea5d39-projech-ocsfft` (**NEVER modify or push to `main`**)
> **Current Stamp:** `0.1.288` (`OcsFFT.App.csproj`) == `R282.288` (`OcsFFT.Core/BuildInfo.cs`) — Round **`R174.11`** (2026-10-24)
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
| **1.2** | `R175` (`0.1.289`) | **Honest Workbench Shell & Simulation Mode Quarantine:** Classify all 28 active windows in `MainWindow` rail with explicit capability badges (`Board Live`, `Tap / Serial Live`, `File Analysis`, `Simulation / Demo`), add a user-togglable **"Lab / Demo Instruments"** filter in `MainWindow` so synthetic-only windows (`Impedance`, `Fra`, `MixedSignal`, `Modulation`, `Correlation`, `StaticIo`, `MeasurementSuite`, `FilterDesigner`) never masquerade as live hardware measurements, and clean up retired dead `PatternOutWindow` residue safely within static pins. | `Workbench.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `Strings.*.xaml` | New `mirror_r175_honest_workbench.py` + `static_checks.py` | 🔶 **NEXT UP** |
| **1.3** | `R176` (`0.1.290`) | **Wire `SignalLabWindow` Analog Output to Real STM32H7 DAC (`SetDac` / `SetDacSync`):** Currently `ArbWaveEditorWindow` drives real `PA4`/`PA5` hardware DAC while `SignalLabWindow` only plays to PC soundcard (`AudioPlaybackEngine`) or `ScopeTapHub`. Add real `BoardSession` `ENF-CTL` `SetDac` + `SetDacSync` hardware output path to `SignalLabWindow` (honoring `DacClock` integer divider laws and dual-channel phase sync). | `SignalLabWindow.xaml`, `SignalLabWindow.xaml.cs`, `DacClock.cs`, `EnfDevice.cs` | New `mirror_r176_signallab_dac.py` + `SelfTestCases.cs` + `static_checks.py` | ⬜ Queued |
| **1.4** | `R177` (`0.1.291`) | **Wire `MixedSignalWindow` & `MeasurementSuiteWindow` to Real `BoardSession` / `ScopeTapHub` Streams:** Replace hardcoded synthetic generators in `MixedSignalWindow` and `MeasurementSuiteWindow` with live `ScopeTapHub` analog + `LogicCapture` correlation (keeping synthetic demo as an explicit opt-in source, just like `LogicAnalyzerWindow`). | `MixedSignalWindow.xaml.cs`, `MeasurementSuiteWindow.xaml.cs` | Mirror + `SelfTestCases.cs` + `static_checks.py` | ⬜ Queued |

---

### Phase 2 — Hardware Metrology, Calibration & Capture Container Unification
*Goal: Turn uncalibrated ADC/DAC counts into traceable Volts/Ohms/dB, unify `.enfcap` v2 across C# and Python SDK, and close live stimulus-response loops (`FRA` / `Impedance`).*

| Step | Round / Version | Deliverable | Key Files | Status |
|---|---|---|---|---|
| **2.1** | `R178` | **End-to-End Hardware Calibration Engine (`CalTable` + Firmware Flash/Backup + Host Apply):** Per-channel ADC gain/offset, probe attenuation trim, internal `VREFINT` (`1.212 V`) temperature-drift compensation, DAC gain/offset trim, calibration wizard UI, `.enfcal` JSON/binary export, and provenance flag (`Calibrated` vs `Uncalibrated Vref nominal`) in `ScopeChannel` & `.enfcap`. | `firmware/enf/`, `OcsFFT.Core/Calibration/`, `OcsFFT.Transport/`, `OscilloscopeWindow` | ⬜ Queued |
| **2.2** | `R179` | **Python SDK `.enfcap` v2 Parity (`ENFCAP02` + `LogicCapture` RLE + Provenance):** Upgrade `sdk/python/enf_reader.py` + CLI to read/verify `.enfcap` v2 (`ENFCAP02` multi-channel analog + digital RLE lanes + `AcquisitionProvenance` + CRC-32), matching C# `CaptureFileV2.cs` bit-for-bit. | `sdk/python/enf_reader.py`, `sdk/python/test_reader.py`, `CaptureFileV2.cs` | ⬜ Queued |
| **2.3** | `R180` | **Real Hardware Stimulus-Response `FRA` (Bode Plot) & `Impedance` Engine:** Connect `FraAnalyzerWindow` (and 2-channel V-I shunt `ImpedanceAnalyzerWindow`) to real `BoardSession`: sweep `DAC1` frequency step-by-step via `DacClock`, acquire synchronous `ADC CH1 (Vin)` + `ADC CH2 (Vout / Ishunt)`, reject out-of-band switching noise via exact-frequency IQ lock-in (`Goertzel` / quadrature demodulator), and plot real gain/phase margin & `|Z|/θ`. | `OcsFFT.Core/Analysis/LockInSweep.cs`, `FraAnalyzerWindow.xaml.cs`, `ImpedanceAnalyzerWindow.xaml.cs` | ⬜ Queued |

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

- **Just Completed:** **Step 1.1 (`R174.11` / `0.1.288` / `BuildInfo.Id = "R282.288"`)** — `LogicAnalyzerWindow` startup `NullReferenceException` (`error.txt`), `IndexOfRate` live-mode infinite recursion, custom-rate preset overwrite bug, `OnAnalyzerClosed` Max-Performance rail lock leak, `triage_log.py` runtime stacktrace support, `mirror_r141` shallow-clone safety, global XAML `InitializeComponent()` order static guard, and `0.1.N == R282.N` carrier parity check.
- **Immediate Next Step:** **Step 1.2 (`R175` / `0.1.289`)** — **Honest Workbench Shell & Simulation Mode Quarantine** (audit `Workbench.cs` + `MainWindow.xaml/.cs` rail badges and add a clean toggle/classification separating real hardware/file instruments from synthetic demo windows, plus safe cleanup of dead `PatternOutWindow` references).
- **Pending Hardware Bench Check for Owner (Windows):**
  1. Pull branch `arena/ffea5d39-projech-ocsfft`, run `python tools\verify_checkout.py`, build `OcsFFT.sln`, and open **Logic Analyzer**:
     - Confirm Logic Analyzer opens immediately with zero `NullReferenceException`.
     - Type a non-preset custom rate (e.g. `1.5M` or `250k`) in `RateBox` → confirm `_captureRate` and `RateBox` stay at `1.5 MS/s` / `250 kS/s` while `RateCombo` highlights the nearest preset without overwriting `RateBox`.
     - Start **Live**, try changing `RateCombo` → confirm clean refusal message (`Stop Live before changing the rate`) with zero freeze/stack-overflow.
     - Tick **Max performance**, then close `LogicAnalyzerWindow` directly → confirm **Oscilloscope** and **Digital Output** on `MainWindow` immediately unlock (`held` badge clears).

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
| *(Reserved)* | *Next external Claude / bench report from user* | *Log incoming items here upon receipt* | *Pending* | *TBD* |
