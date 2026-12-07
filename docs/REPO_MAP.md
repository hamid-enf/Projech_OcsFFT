# ENF OcsFFT — Complete Repository Map (Files, Code & Data)

> ## ⚠ HISTORICAL SNAPSHOT — CONSULT `docs/project_graph/` FOR LIVE TREE METRICS
> This file was hand-written around `R174.11` (`net472` + `SciChart` era) and its line counts and legacy `SciChart` / `DeviceStreamSource` / `StreamPump` / `SimpleLineChart` sections no longer reflect the active tree.
> Today the solution targets **.NET 10** (`net10.0-windows` / `net10.0`) across **7 projects** (`OcsFFT.Core`, `OcsFFT.Transport`, `OcsFFT.Licensing`, `OcsFFT.Charting.Native`, `OcsFFT.Charting`, `OcsFFT.App`, `OcsFFT.Core.Tests`), renders **100% natively via WPF & `WriteableBitmap`** (zero `SciChart` SDK), and acquires live board streams exclusively through **`PlanarLiveSession` + `PlanarAcquisitionStore` + `PlanarChannelStreamSource`**.
>
> **For current measured counts, paths, constants, and dependencies, use [`docs/project_graph/`](project_graph/)** — it is generated from the tree and gated by `tools/build_project_graph.py --check`.
>
> This page is kept for narrative history; where it disagrees with `docs/project_graph/` or the live `.csproj`/`.cs` files, the generated graph and source win.

> **Authoritative codebase, firmware, library, tooling, and data-format index**
> **Current stamp:** `R174.11` (assembly version `0.1.288` == `BuildInfo.Id = "R282.288"`, 2026-10-24) on branch `arena/ffea5d39-projech-ocsfft`
> **Living Master Campaign & Handoff Plan:** [`docs/CAMPAIGN_MASTER_PLAN.md`](CAMPAIGN_MASTER_PLAN.md)
> **Why this file exists:** `docs/ARCHITECTURE.md` preserves the early Phase 1–5.5 design narrative (stopping at 2026-09-16 before the 22+ instrument expansion, STM32H743 firmware, `.NET 10` migration, native `FFTA` bridge, Python SDK, and 284-script verification suite). This document maps the **entire living repository** as shipped today.

---

## 1. Repository Scale & Snapshot Summary

| Area | Path | Tracked Files | Total Lines | Primary Languages / Contents |
|---|---|---:|---:|---|
| **Desktop Solution** | `OcsFFT_Solution/` | 398 | 196,772 | C# (`185,779` lines across 269 `.cs` files), WPF XAML (`10,612` lines across 115 `.xaml` files), `.csproj`/`.sln`, golden captures |
| **Embedded Firmware** | `firmware/` | 36 | 14,824 | Portable C99 (`firmware/enf/`, `13,601` lines), STM32CubeMX `.ioc` (`STM32H743IIT6`), linker fragment (`enf_sdram.ld`), ESP32 demos |
| **Native FFT & Chart SDKs** | `libs/` | 889 | 498,754 | ENF `FFTA` C99 DSP library + `CMSIS-Core`/`CMSIS-DSP` (`834` files, `369,575` lines); `SciChart` WPF v8.0.0.27737 (`55` files) |
| **Verification & Mirrors** | `tools/` | 283 | 125,213 | `static_checks.py` (`40,106` lines), `260` Python numerical/wire mirrors (`80,315` lines), AST member scanner, checkout verifier, crash-dump scripts |
| **Python Capture SDK** | `sdk/python/` | 5 | 677 | Zero-dependency Python 3 reader & CLI (`enf`) for `.enfcap` and `.enfsession` |
| **Engineering Docs & Fixtures** | `docs/` | 153 | 71,799 | Living ledgers (`ROADMAP.md`, `TASK_LEDGER.md`, `SESSION_LOG.md`), wire specs, audits, round briefs (`R153`–`R174.10`), test fixtures |
| **Root Reports & Logs** | `/` (root) | 23 | 9,639 | External multi-agent forensic reports (`Agent_reports*`, `ReportClaude*`), `error.txt`, `selftest.txt`, `.gitignore`, `README.md` |
| **Total Tracked Repository** | `/` | **1,787** | **~917,678** | First-party application + firmware + verification code: **~337k lines** (excluding vendored CMSIS/SciChart XMLs) |

---

## 2. Architectural Laws & Dependency Graph

### 2.1 Solution Dependency DAG (`OcsFFT_Solution/OcsFFT.sln`)

```text
                       +-----------------------+
                       |      OcsFFT.Core      |  Pure C# math, DSP, signals, decoders,
                       |  (Zero UI / Zero I/O) |  containers, PlanarAcquisitionStore, tests
                       +-----------+-----------+
                                   ^
        +--------------------+-----+-----+--------------------+
        |                    |           |                    |
+-------+-------+  +---------+---+  +----+--------------+     |
|OcsFFT.Transport| |OcsFFT.Lic.  |  |OcsFFT.Charting.Native   |
|SerialPort, UDP,| |Edition,     |  |Pure WPF / WriteableBitmap|
|ENF-CTL/STREAM  | |FeatureId    |  |primitives & render policy|
+-------+-------+  +---------+---+  +----+--------------+     |
        ^                    ^           ^                    |
        |                    |     +-----+--------------+     |
        |                    |     |   OcsFFT.Charting   |----+
        |                    |     |Native lane/heatmap/ |
        |                    |     |MSO views & FpsMeter |
        |                    |     +-----+--------------+
        +--------------------+-----------+
                             |
                 +-----------+-----------+
                 |      OcsFFT.App       |  WPF Workbench Shell (WinExe)
                 |  NativeScope/FftChart |  net10.0-windows
                 +-----------------------+

                 +-----------------------+
                 |  OcsFFT.Core.Tests    |  Console runner (net10.0)
                 |   (Self-test CLI)     |  Core, Licensing & Transport
                 +-----------------------+
```

### 2.2 Non-Negotiable Standing Laws
1. **100% Native Charting Engine:** All desktop visualizations run on `OcsFFT.Charting.Native`, `OcsFFT.Charting`, and `OcsFFT.App/Controls/Native*` (WPF `DrawingContext` + `WriteableBitmap`). Third-party `SciChart` SDK DLLs and wrappers (`SimpleLineChart`, `SimpleHeatmapChart`) have been completely removed.
2. **Double-Precision Host Math Authority:** The hardware board (`STM32H743`) supplies raw integer ADC/GPIO samples and metadata; all authoritative waveform scaling, windowing, FFT/IFFT/STFT, filtering, triggering, and measurements run in `double` precision inside `OcsFFT.Core`. (The on-board `FFTA` plane added in `R280` is strictly an opt-in hardware-parity comparison channel.)
3. **Strict One-Way Hardware Planes (`ENF-CTL` / `ENF-STREAM`):**
   - **Control Plane (`UART`, PC → STM32 only):** Host transmits `ENF-CTL` frames (`45 4E 46`, CRC-16/MODBUS); STM32 UART TX is never used by the protocol.
   - **Data & Response Plane (`UDP/Ethernet`, STM32 → PC only):** Board transmits `ENF-STREAM` datagrams (`53 54`, 20-byte header + CRC-16) carrying ADC streams (`0x01`), command responses (`0xFD`), live stats (`0xFE`), async events/board-FFT (`0xFC`), and end-of-session (`0xFF`).
4. **Clock Exactness Over Sample Bending (`DacClock` / `PwmClockSolver`):** Output generators solve exact integer `(PSC, ARR, N)` dividers off the 240 MHz timer clock rather than resampling/interpolating waveform tables into phase-jittered approximations.
5. **SDRAM Section Law (`R166`):** Firmware deep buffers (`record_pool`, pattern/AWG pools) are placed exclusively via `ENF_SECTION_SDRAM` (`__attribute__((section(".sdram"), aligned(32)))` backed by `firmware/enf/enf_sdram.ld`), never via raw hardcoded `0xC0000000` pointers.
6. **Target Framework (`.NET 10`):** All 7 `.csproj` files target `.NET 10` (`net10.0-windows` for `OcsFFT.Charting.Native`, `OcsFFT.Charting`, and `OcsFFT.App`; `net10.0` for `OcsFFT.Core`, `OcsFFT.Transport`, `OcsFFT.Licensing`, and `OcsFFT.Core.Tests`). Preserve UTF-8 BOM conventions matching sibling files.
7. **Unified Planar Acquisition & Bounded Render Density:** Live streaming feeds `PlanarAcquisitionStore` via `PlanarLiveSession` and drains directly via `PlanarChannelStreamSource` (legacy `DeviceStreamSource`/`StreamPump` and experimental `ENF2` removed); display decimation uses `PreviewDensity` / `AppendPointCap` while raw measurements read source samples.

---

## 3. Desktop Solution Map (`OcsFFT_Solution/`)

### 3.1 `OcsFFT.Core` — Pure Engine (`246` files, `112,860` lines)
Path: `OcsFFT_Solution/src/OcsFFT.Core/`

#### Root Infrastructure (`27` files)
| File | Lines | Key Types & Responsibility |
|---|---:|---|
| `AppPaths.cs` | 147 | `AppPaths` — canonical `%APPDATA%\ENF\OcsFFT\` directories (`settings.json`, `profiles/`, `logs/`, `layouts/`) |
| `BuildInfo.cs` | 58 | `BuildInfo` — build stamp (`Id`, `Date`, `Tag`; note: currently stamped `R282.248` while `OcsFFT.App.csproj` is `0.1.287`) |
| `Codec.cs` | 307 | `Codec`, `StreamDecoder` — HEX/DEC/BIN/ASCII/UTF-8 byte encoding & streaming multi-byte UTF-8 decoder |
| `CommandButton.cs` | 318 | `CommandButton`, `AutoSendSpec` — programmable serial macro buttons & periodic auto-send specs |
| `ConfigStore.cs` | 206 | `ConfigStore` — atomic write-temp-and-swap JSON persistence with `.bak` corruption recovery |
| `Enums.cs` | 477 | `LineEnding`, `ParityMode`, `StopBitsMode`, display/trigger/window enums + formatting extensions |
| `Errors.cs` | 137 | `UserError`, `ErrorMapper` — maps `IOException`/`UnauthorizedAccessException`/socket faults to actionable messages |
| `FrameDashboard.cs` | 308 | `FrameDashboard` — live telemetry key/value & CSV serial line parser for `DashboardWindow` |
| `History.cs` | 96 | `ISendHistory`, `SendHistory` — deduplicated command ring buffer with Up/Down recall |
| `HostIdentity.cs` | 77 | `HostIdentity` — OS, framework (`.NET 4.7.2` vs `.NET 10`), x86/x64 process bitness & machine fingerprint |
| `Json.cs` | 430 | `Json`, `JsonDict` — dependency-free deterministic JSON serializer/parser (`net472` & `net10` safe) |
| `LockMeter.cs` | 147 | `LockMeter` — contention & hold-time profiler for stream locks |
| `Logging.cs` | 205 | `Log`, `LogLevel`, `LogVerbosity` — rolling file logger with a software verbosity profile (`basic`/`standard`/`deep`, default `standard`; `deep` re-enables the per-second census / `DISPLAY_PROV` / `SCOPE_TRACE` `Debug` lines); one file per day, a week retained |
| `NumericGuard.cs` | 61 | `NumericGuard` — NaN/Infinity clamping & safe array verification |
| `Performance.cs` | 241 | `ProcessMemory`, `HardwareCapabilities`, `PerformanceProfile` — RAM/CPU tier detection & memory telemetry |
| `Profile.cs` | 316 | `Profile`, `ProfileManager` — named workspace/serial profile CRUD |
| `RxAggregator.cs` | 164 | `RxAggregator`, `RxBatch` — 30–60 Hz UI batching coalescer for high-rate serial RX |
| `SerialTap.cs` | 248 | `SerialLineTap`, `SerialTapSource` — parses ASCII/CSV numeric serial streams into scope sample channels |
| `Settings.cs` | 566 | `Settings` + sub-blocks (`SerialSettings`, `TerminalSettings`, `AppearanceSettings`, `CommandSettings`, `LicenseSettings`) |
| `Stats.cs` | 131 | `RateCounter`, `Format` — sliding-window byte/sample rate counters & SI throughput formatters |
| `TerminalBuffer.cs` | 261 | `TerminalBuffer`, `TerminalChunk` — bounded ring buffer (`maxChunks` / `maxBytes`) for console history |
| `TerminalRenderer.cs` | 241 | `TerminalRenderer`, `RenderSegment` — ANSI/timestamp/HEX/ASCII line formatter |
| `UiFreezeWatchdog.cs` | 123 | `UiFreezeWatchdog` — background heartbeat thread detecting WPF dispatcher stalls (>250 ms) |
| `UiStallTrail.cs` | 84 | `UiStallTrail` — lock-free preallocated stamp ring naming the exact UI handler responsible for a freeze (`R282at-B9`) |
| `Workbench.cs` | 353 | `WorkbenchInstruments` (26 rail IDs), `WorkbenchHub` — busy-state tracking, resource claims & `R174.10` max-perf instrument hold-down |
| `Xmodem.cs` | 543 | `Xmodem`, `IXmodemWire` — pure state-machine XMODEM-CRC / XMODEM-1K file transfer engine |

#### `Devices/` — Unified Acquisition Abstraction (`7` files)
| File | Lines | Key Types & Responsibility |
|---|---:|---|
| `IAcquisitionDevice.cs` | 52 | `IAcquisitionDevice` — common contract across simulated, file-backed, legacy serial-wire, and STM32 `EnfDevice` backends |
| `DeviceModel.cs` | 334 | `DeviceCapabilities`, `DeviceChannel`, `PwmOutputInfo`, `SensorProfile` — self-describing board capability model (`GET_INFO` v2) |
| `AdcSampleTimeTable.cs` | 167 | `AdcSampleTimeTable` — STM32H7 SAR ADC sample-time ladder (`1.5`..`810.5` cycles, `AN2834` impedance/settling laws) |
| `SimulationBackend.cs` | 250 | `SimulationBackend` — deterministic synthetic multi-channel board simulator |
| `FileBackend.cs` | 307 | `FileBackend` — replays `.enfcap` / `.wav` / `.csv` files as live paced streams |
| `../Acquisition/Planar*.cs` | — | Unified `PlanarAcquisitionStore`, `PlanarLiveSession`, and `PlanarChannelStreamSource` (`DeviceStreamSource`/`StreamPump` removed) |

#### `Fft/` — Spectral, STFT, Wavelet & EMC Engine (`23` files)
| File | Lines | Key Types & Responsibility |
|---|---:|---|
| `FftEngine.cs` | 305 | `FftEngine` — pure C# `double` radix-2/Bluestein FFT, RFFT & inverse FFT |
| `FftaNative.cs` | 503 | `FftaNative`, `FftaSession` — P/Invoke bridge to optional `Enf.Ffta.dll` (portable C & CMSIS fast backends) |
| `FftaCapabilities.cs` | 127 | `FftaCapabilities` — runtime feature/backend probe for `Enf.Ffta.dll` |
| `WindowFunctions.cs` | 552 | `WindowFunctions` — Hann, Hamming, Blackman, Exact Blackman, Blackman-Harris 4/7, Flat-Top, Kaiser, Tukey, Gaussian + exact coherent gain & ENBW |
| `SpectrumAnalyzer.cs` | 838 | `SpectrumAnalyzer` — one-sided/two-sided scaling (`dBFS`, `dBV`, `dBu`, `dBm`, `Vrms`, `Vpk`, `PSD`), zero-padding, phase unwrap |
| `SpectrumPreprocess.cs` | 79 | `SpectrumPreprocess` — DC removal, linear detrend, pre-emphasis |
| `SpectrumQualityPreprocess.cs` | 134 | `SpectrumQualityPreprocess` — notch/spur blanking & quality-cleaned noise floor prep |
| `SpectrumAverager.cs` | 196 | `SpectrumAverager` — RMS/power, linear, exponential, peak-hold & min-hold spectral averaging |
| `PeakInterpolation.cs` | 344 | `PeakInterpolation` — parabolic, Quinn, Jacobsen, Jain & window-matched lobe-fit sub-bin frequency/amplitude estimators |
| `FftPeakDetector.cs` | 223 | `FftPeakDetector` — prominence/threshold/min-separation peak table extractor |
| `FftHarmonics.cs` | 155 | `FftHarmonics` — fundamental lock + `H2..HN` harmonic & spur extractor |
| `FftMetrics.cs` | 445 | `FftMetrics` — SNR, SINAD, THD, THD+N, SFDR, ENOB (window-ENBW & DC-pocket aware, `R272`–`R278`) |
| `DistortionMetrics.cs` | 322 | `DistortionMetrics` — SMPTE / CCIF two-tone IMD (`IMD2`, `IMD3`), multitone crest & THD+N |
| `SpectrumPresets.cs` | 376 | `SpectrumPresets` — TOI / `IP3`, `-3 dB` / `-6 dB` occupied bandwidth, channel power & ACLR |
| `SpectrumMarkers.cs` | 588 | `SpectrumMarkerSet` — 8 interactive normal/delta/noise/harmonic-comb spectral markers |
| `SpectrumMask.cs` | 338 | `SpectrumMask` — upper/lower polygon spectral limit masks & violation counters |
| `SpectrumZoneMask.cs` | 190 | `SpectrumZoneMask` — frequency-zone qualification boxes (intersect/outside triggers) |
| `SpectrumEditor.cs` | 453 | `SpectrumEditor` — surgical bin/harmonic/band attenuation, phase shift & IFFT time-domain reconstruction |
| `SpectrumExport.cs` | 431 | `SpectrumExport` — CSV/JSON/clipboard export of spectrum traces, peak tables & metrics |
| `StftAnalyzer.cs` | 632 | `StftAnalyzer`, `PooledStft` — batch Short-Time Fourier Transform spectrogram engine |
| `StftStreamer.cs` | 633 | `StftStreamer` — zero-allocation sliding-hop real-time waterfall streamer |
| `CwtAnalysis.cs` | 203 | `CwtAnalysis` — analytic Morlet Continuous Wavelet Transform scalogram engine |
| `EmcAnalysis.cs` | 596 | `EmcAnalysis` — CISPR 16 quasi-peak / average / peak detectors, `dBuV` units & CISPR/FCC Class A/B limit lines |
| `HarmonicLimits.cs` | 226 | `HarmonicGate` — IEC 61000-3-2 Class A–D mains current harmonic compliance evaluator |

#### `Signals/` & `Signals/Decoders/` — Generators, Scope Math, Triggers, LA & 18 Protocol Decoders (`108` files)
- **Analog & Arbitrary Synthesis (`24` files):** `SignalGenerator.cs` (`ISampleSource`, `Tone`, sine/square/triangle/saw/noise/DC), `SignalRecipe.cs` (`1,347` lines — complete multi-layer recipe model), `SignalPresets.cs`, `ArbitrarySignal.cs`, `PointWave.cs`, `ArbTableOps.cs`, `ArbEditStack.cs` (undo/redo), `ArbEditorSession.cs`, `LoopSeam.cs` (`902` lines — seam continuity & first-return math), `DacClock.cs` (`580` lines — exact 240 MHz integer `(PSC, ARR, N)` solver for STM32 DAC+TIM+DMA), `SweepGenerator.cs`, `ListSweepGenerator.cs`, `SequenceSource.cs`, `PulseSource.cs`, `ModulatedSignal.cs` (AM/FM/PM/DSB-SC/ASK/FSK/BPSK/QPSK), `IqSignal.cs`, `SumSignal.cs`, `SpectrumSynthesizer.cs`, `FaultInjection.cs`, `CaptureToRecipe.cs`, `WaveImport.cs` (WAV/CSV import), `WaveformLibrary.cs`, `SnrMath.cs`, `DualChannelSource.cs`.
- **Oscilloscope Vertical, Trigger & Measurement Pipeline (`31` files):** `ScopeChannel.cs` (gain/offset/probe/AC-DC-GND coupling/BW limit/invert), `ScopeAcquisition.cs` (`Sample`, `PeakDetect`, `HiRes`, `Envelope`, `Average`), `ScopeAnalysis.cs` (`SincReconstruct` Whittaker–Shannon, `Histogram1D`, `AcquisitionStats`), `TriggeredAcquisition.cs`, `EdgeTrigger.cs`, `AdvancedTrigger.cs` (pulse-width, window, runt, slew-rate, dropout, timeout), `SetupHoldTrigger.cs`, `WaveformRules.cs`, `TriggerCombo.cs` (`1,113` lines — A→B sequence, zone trigger, Nth-event), `LazyTriggerScan.cs`, `TriggerProof.cs`, `RunningMeasurements.cs` (`1,333` lines — 30+ IEEE 181 cycle/edge/amplitude/timing metrics), `MeasurementMath.cs`, `MeasurementSuite.cs`, `DeepMeasure.cs` (per-cycle table over deep records), `DmmAnalysis.cs`, `CursorMath.cs`, `MathEngine.cs` (`CH1±CH2`, `CH1*CH2`, `d/dt`, `∫dt`, `sqrt`, `log`, filter, formula), `ExpressionEvaluator.cs` (`696` lines — safe math AST evaluator), `FilterDesign.cs` (FIR windowed-sinc & IIR Butterworth/Chebyshev/Biquad), `FilteredSource.cs`, `PersistenceMap.cs` (2D DSO phosphor density + XY frame), `WaveformMask.cs`, `MaskLibrary.cs`, `MaskActions.cs` (stop/save/beep/log on mask fail), `AcquisitionProvenance.cs` (prevents running FFT on nonlinearly decimated `MINMAX` wire streams), `PreviewDensity.cs`, `StreamDrain.cs`, `DiskLogger.cs`, `ScopeExport.cs`, `FiniteGuard.cs`.
- **Digital Output, PWM & Hardware Logic Analyzer (`22` files):** `PwmClockSolver.cs` (exact 240 MHz 16/32-bit timer solver + BDTR dead-time), `PwmPatterns.cs`, `PatternFormula.cs`, `PatternOut.cs`, `ProtocolPatterns.cs` (I2C/SPI stimulus), `ProtocolWire.cs` (UART/I2S stimulus), `OutputRack.cs`, `RackFile.cs` (`ENFRACK` v1/v2 serializer), `RackPlanText.cs`, `DigitalGenerators.cs`, `DigitalBusGenerator.cs`, `PrbsGenerator.cs` (`PRBS7..PRBS31`), `PatternSignature.cs`, `PatternTruth.cs`, `LogicAnalyzer.cs`, `LogicBlock.cs` (RLE block unpacker for `0x1F LOGIC_BLOCK`), `LogicLaws.cs` (two-group `PH8..PH15` + `PD2..PD7` packing & depth laws), `LogicTrigger.cs`, `DigitalTrigger.cs`, `LogicFilter.cs` (glitch filter), `LaneRules.cs`, `LaneMeasurements.cs` (per-lane freq/period/duty/edge counts), `MixedCapture.cs`.
- **Domain Analyzers in `Signals/` (`9` files):** `FraAnalyzer.cs` (Frequency Response Bode gain/phase margin), `ImpedanceMath.cs` (`|Z|`, `θ`, `Rs/Xs`, `Rp/Xp`, `L`, `C`, `Q`, `D`), `CorrelationMath.cs` (auto/cross-correlation, magnitude-squared coherence, cepstrum), `ModulationMath.cs` & `PskApskMath.cs` (EVM, constellation, carrier/symbol lock), `JitterAnalysis.cs` & `JitterDecomposition.cs` (TIE, eye diagram opening, RJ/DJ dual-Dirac split), `RainflowAnalysis.cs` (ASTM E1049 fatigue cycle counting), `ThieleSmallMath.cs` (loudspeaker `Fs`, `Qts`, `Qes`, `Qms`, `Vas`).
- **`Signals/Decoders/` — 18 Protocol Decoders & Decode Triggers (`22` files):** `IDecoder.cs`, `UartDecoder.cs` + `UartBytes.cs`, `SpiDecoder.cs`, `I2cDecoder.cs` + `I2cBytes.cs`, `I2sDecoder.cs`, `CanWireDecoder.cs`, `CanFdWireDecoder.cs` (`775` lines), `LinDecoder.cs`, `SmbusDecoder.cs`, `ModbusDecoder.cs` (RTU + ASCII), `OneWireDecoder.cs`, `ManchesterDecoder.cs`, `DmxDecoder.cs` (DMX512), `NecIrDecoder.cs`, `JtagDecoder.cs`, `Ps2Decoder.cs`, `ParallelBusDecoder.cs`, plus `CommandChecksum.cs`, `ProtocolTrigger.cs`, `DecodeTrigger.cs`, `DecoderRoundTrip.cs`, and `ProtocolAutoDetect.cs` (automatic baud/bus classifier).

#### Remaining `OcsFFT.Core` Subfolders (`59` files)
- **`Capture/` (`29` files):** `CaptureFile.cs` (`.enfcap` v1), `CaptureFile.Unified.cs` + `UnifiedCapture.cs` (`.enfcap` v2 analog+digital+events), `SessionFile.cs` (`.enfsession`), `LaSessionFile.cs` (Logic Analyzer session persistence), `CaptureBuffer.cs`, `CaptureRecorder.cs`, `DeepRecorder.cs` (disk-backed 200M-sample streaming recorder), `LiveRecord.cs`, `LiveIngestBuffer.cs` (R588 triple-buffered producer/consumer hand-off: the live worker never waits on the UI, the pool GROWS rather than dropping a sample, bounded by an honest in-flight budget), `SegmentedCollector.cs` (segmented fast-frame memory), `HistoryStore.cs`, `CaptureAnnotations.cs`, `EventDatabase.cs`, `SearchAndMark.cs`, `ProtocolMatcher.cs`, `DecodeEvents.cs`, `TimelineModel.cs`, and exporters: `VcdExport.cs` (IEEE 1364 `.vcd`), `MatExport.cs` (MATLAB v5 `.mat`), `LogicCsvExport.cs`, `LaneMeasurementExport.cs`.
- **`Automation/` (`10` files):** `ScpiEngine.cs` (`710` lines — IEEE 488.2 `*IDN?`, `:MEASure`, `:ACQuire`, `:TRIGger`, `:WAVeform`, `:FFT`), `ScpiTcpServer.cs` (loopback/LAN TCP SCPI socket server), `TestSequence.cs` (`1,279` lines — declarative manufacturing pass/fail sequencer), `YamlSubset.cs` + `YamlScalar.cs` (zero-dep YAML parser), `RunUntil.cs`, `MaskRunCampaign.cs`, `HtmlReport.cs` (self-contained SVG+HTML test report generator), `PythonNotebook.cs` (`.ipynb` exporter), `ScriptHost.cs` (C# user script host — active on `net472`, gated off on `net10` per `MIGRATION_NET10.md`).
- **`Audio/` (`8` files):** `AudioAnalysis.cs` (A/C/Z-weighting, 1/1 & 1/3 octave RTA), `SteppedDistortion.cs` (THD vs frequency/level sweeps), `RubAndBuzz.cs` (high-order harmonic rub & buzz defect detector), `RoomAcoustics.cs` (Schroeder backward integration `RT60`, `EDT`, `C50`, `C80`), `SpeechIntelligibility.cs` (`STI`), `WavFile.cs` (PCM16/24/32/Float `.wav` I/O), `SpeakerEngine.cs` + `WaveOutSpeaker.cs` (`winmm.dll` live audio monitoring).
- **`Power/` (`5` files):** `PowerAnalysis.cs` (true/reactive/apparent power `P/Q/S`, PF, crest, harmonics), `PolyPhaseAnalysis.cs` (3-phase Wye/Delta symmetrical components & unbalance), `EfficiencyAnalysis.cs` (`η = Pout / Pin`), `PowerCompliance.cs`, `PowerProfiler.cs` (IoT sleep/wake current charge `mAh`/`J` profiler).
- **`Motion/` & `Motor/` (`5` files):** `Motion/MotorMath.cs` (RC servo pulse laws, bipolar/unipolar full/half/microstep tables), `Motion/MotorPlanner.cs` (pin-conflict-free STM32 timer slot allocator), `Motion/MotorWire.cs` (translates servo/stepper/H-bridge motion into `SET_PWM` / `SET_PWM_PATTERN` frames), `Motor/MotorAnalysis.cs` (tachometer RPM extraction & order tracking), `Motor/OrderWaterfall.cs` (RPM-order spectrogram).
- **`Can/` (`3` files):** `CanDatabase.cs` (Vector `.dbc` parser), `CanDecoder.cs` (Motorola/Intel bitfield physical-unit scaler), `CanEventBridge.cs` (CAN log & wire-decoder bridge).
- **`Education/` (`2` files):** `LabTemplate.cs` (`.enflab` guided lab steps & tolerance auto-grader), `LabReport.cs` (student HTML submission sheet).
- **`Streams/`, `Channels/`, `Diagnostics/`, `Ui/`, `Units/` (`14` files):** `Streams/AppendPointCap.cs` (SciChart heap-safety point budget), `Streams/FrameCodec.cs`, `Streams/StreamSimulator.cs`, `Streams/TeardownChain.cs` (deterministic worker-before-device shutdown), `Channels/ChannelCatalog.cs`, `Diagnostics/CrashWatch.cs` (unhandled exception breadcrumbing), `Diagnostics/ScopeDiag.cs`, `Ui/DetachModel.cs`, `Ui/DockLayoutStore.cs`, `Ui/KnobModel.cs` (`1-2-5` decade rotary ladder), `Ui/NavigationModel.cs`, `Ui/ScreenMath.cs`, `Ui/ZoomMath.cs`, `Units/EngineeringFormat.cs` (SI prefix formatter/parser).
- **`SelfTest/` (`7` files):** `SelfTest.cs` (runner + section map), `SelfTestCases.cs` (`41,227` lines — 3,200+ deterministic unit & golden assertions), and `GoldenCaptures/` (`corpus.txt`, `sine_1khz.enfcap`, `square_edges.enfcap`, `noisy_ramp.enfcap`, `mixed_2ch.enfcap`, `session_min.enfsession`).

---

### 3.2 `OcsFFT.Transport` — Serial, UDP & STM32 Hardware Link (`14` files, `9,580` lines)
Path: `OcsFFT_Solution/src/OcsFFT.Transport/`

| File | Lines | Key Types & Responsibility |
|---|---:|---|
| `ITransport.cs` | 64 | `ITransport` — byte-stream transport abstraction |
| `SerialPortTransport.cs` | 245 | `SerialPortTransport` — `System.IO.Ports.SerialPort` implementation (`net472` in-box, `System.IO.Ports` NuGet on `net10`) |
| `LoopbackTransport.cs` | 150 | `LoopbackTransport` — deterministic in-memory serial loopback + fault injector |
| `PortEnumerator.cs` | 156 | `PortEnumerator`, `PortInfo` — Windows COM port + friendly USB/ST-Link description discovery |
| `EnfProtocol.cs` | 2,042 | `EnfProtocol` — complete `ENF-CTL` v1.2 encoder & `ENF-STREAM` v1.2 decoder (all TLVs, CRC-16/MODBUS, `RAW`/`MINMAX`/`AVG`/`RMS`/`SUM`/`SKIP`, DAC/AWG, PWM/Pattern, HW FFT `0xFC/0x05`, Logic RLE `0x1F`) |
| `EnfDevice.cs` | 2,503 | `EnfDevice`, `UdpDatagramSource` — live STM32H743 session state machine (1-in-flight command queue, 100 ms x 3 retries, UDP socket reader, sequence-gap tracking, config-parity enforcement) |
| `EnfDevice.Logic.cs` | 354 | `EnfDevice` (partial) — hardware Logic Analyzer control (`SetLogicConfig`, `ArmLogic`, `StopLogic`, `ReadLogicBlock` RLE transfer & unpack) |
| `WireProtocol.cs` / `WireDevice.cs` / `WireSource.cs` | 493 | Legacy `0xAA 0x55` framed serial oscilloscope protocol (ESP32 / simple MCU bridge) |
| `EnfProtocolSelfTest.cs` / `EnfDeviceSelfTest.cs` / `WireSelfTest.cs` | 3,536 | `FakeEnfBoard` + byte-exact wire/retry/loss/logic/PWM/DAC self-test suites |

---

### 3.3 `OcsFFT.Licensing` — Edition & Policy Gate (`5` files, `792` lines)
Path: `OcsFFT_Solution/src/OcsFFT.Licensing/`
- `Edition.cs` (`Edition`: `Free`, `Pro`, `Lab`, `Enterprise`; `FeatureId` flags; `FreeLimits`), `LicenseManager.cs` (`DevLicenseProvider` active during development via `dev_unlock_all` witness), `AcquisitionPolicy.cs` (sample-rate/depth/channel policy checks), `LicensingSelfTest.cs`.

---

### 3.4 `OcsFFT.Charting` & `OcsFFT.Charting.Native` — Native WPF / `WriteableBitmap` Layer
Paths: `OcsFFT_Solution/src/OcsFFT.Charting/` and `OcsFFT_Solution/src/OcsFFT.Charting.Native/` (SciChart completely removed)

| File | Responsibility |
|---|---|
| `NativeRenderPolicy.cs` (`Charting.Native`) | Runtime frame pacing (`MaxFps`, `MinFrameIntervalTicks`, `IsFrameIntervalElapsed`) |
| `NativeChartSurface.cs` (`Charting.Native`) | Native WPF plot primitive with cached `GetPlotClip` and frozen `Brush`/`Pen` caches |
| `NativeHeatmap.cs` / `NativeHeatmapSurface.cs` | Bounded 2D heatmap model and surface (`OcsFFT.Charting.Native`) |
| `FpsMeter.cs` (`OcsFFT.Charting`) | `CompositionTarget.Rendering` frame-time, stall gap (`fgap`) & FPS tracker |
| `Views/NativeDigitalLaneChart.cs` | 16-lane digital timing & protocol-decode bubble renderer (`DigitalScopeWindow` & `LogicAnalyzerWindow`) |
| `Views/NativeLogicAnalyzerChart.cs` | Logic Analyzer native multi-lane chart + frozen decoder guides |
| `Views/NativeMsoUnifiedChart.cs` | MSO analog+digital native chart |
| `Views/NativeHeatmapChart.cs` | 2D color spectrogram / scalogram wrapper with max-pooling scratch buffer reuse |
| `Views/RecordNavigator.cs`, `TimelineStrip.cs`, `ZoomToolbar.xaml(.cs)`, `AxisTickStyle.cs`, `IZoomableChart.cs` | Shared navigation, zoom/pan toolbar, and tick formatting contracts |

---

### 3.5 `OcsFFT.App` — WPF Instrument Workbench
Path: `OcsFFT_Solution/src/OcsFFT.App/`

- **Shell & Entry:** `App.xaml(.cs)` (OS splash screen, global exception crash-breadcrumb writer, `UiFreezeWatchdog`, theme loader, startup `SoftwareRender` & `NativeRenderPolicy.MaxFps`), `MainWindow.xaml(.cs)`, `Loc.cs`, `LanguageHelper.cs`, `app.manifest`.
- **Native Chart Controls (`Controls/`):** `NativeScopeChart.cs` (`WriteableBitmap` rasterizer + mirror scratch reuse + DPI/cursor cache + `MaxFps` pacing), `NativeFftChart.cs` (`WriteableBitmap` dense rasterizer + cached clip/grid/ticks/fonts + `MaxFps` pacing), `NativeScopeHeatmap.cs`, `NativeHeatmapPlot.cs`, `NativeSpectrogramChart.cs`, `DetachableHost.cs`.
- **Services (`9` files):** `BoardSession.cs` (singleton STM32 `EnfDevice` lifecycle shared across Scope, FFT, Signal Lab, Digital Output & Logic Analyzer), `SerialService.cs`, `SerialWorker.cs`, `SerialTapHub.cs`, `ScopeTapHub.cs` (`879` lines — fan-out hub feeding live waveforms from Scope/Signal Lab to FFT, Spectrogram, Audio, Power, Eye, etc.), `SequenceWire.cs`, `XmodemTransfer.cs`, `FirewallGate.cs` + `FirewallHelper.cs` (checks/adds Windows Firewall UDP inbound rule so STM32 datagrams are not silently dropped).
- **Instrument Windows in `Views/` (`29` XAML/code-behind pairs + partials):**
  1. `OscilloscopeWindow.xaml(.cs)` (`16,936` lines combined) — Flagship 2–3 channel DSO: live STM32 stream & simulation, `PullGeneration` composition renderer, math trace, XY/Persistence, 30+ measurements, DMM, cursors, masks, segmented memory, deep recorder, reference traces.
  2. `LogicAnalyzerWindow.xaml(.cs)` (`6,232` lines combined) — 14/16-lane digital logic analyzer: STM32 two-group DMA capture (`PH8..PH15` + `PD2..PD7`) & live poll, 18 protocol decoders, RLE block fetch, glitch filter, per-lane measurements, VCD/CSV export, `R174.10` Max-Performance mode. *(Active crash site in `error.txt` — see §9.1).*
  3. `FftAnalyzerWindow.xaml(.cs)` (`5,390` lines combined) — Precision real-time Spectrum & IFFT Analyzer: 10+ windows, peak/harmonic tables, SNR/THD/SINAD/SFDR/ENOB, 8 markers, CISPR EMC detectors, spectrum surgery + IFFT, opt-in STM32 hardware-FFT twin (`R280`).
  4. `SignalLabWindow.xaml(.cs)` (`4,646` lines combined) — Dual-channel Analog & Digital Signal Generator + STM32 Dual-DAC AWG (`PA4`/`PA5`) + PC speaker monitor.
  5. `DigitalScopeWindow.xaml(.cs)` + `.Motors.cs` + `.RackFile.cs` + `.RackPlan.cs` (`3,556` lines combined) — "Digital Output — PWM": 16-lane pattern/PWM rack, STM32 hardware PWM & DMA pattern tables (`SET_PWM` / `SET_PWM_PATTERN`), Servo/Stepper/H-Bridge motor controller, `.enfrack` save/load.
  6. `ArbWaveEditorWindow.xaml(.cs)` (`2,806` lines) — Dual-channel freehand/formula/CSV/WAV arbitrary waveform studio with undo/redo, seam closure & direct DAC upload.
  7. `SpectrogramWindow.xaml(.cs)` (`2,387` lines) — Live sliding STFT waterfall & slice inspector.
  8. `AudioAnalyzerWindow.xaml(.cs)` (`1,095` lines) — Octave RTA, A/C weighting, stepped THD, rub & buzz, `RT60` & `STI`.
  9. `MeasurementSuiteWindow.xaml(.cs)` (`825` lines) — Dedicated IEEE statistic/histogram/trend table & CSV logger.
  11. `MotorAnalyzerWindow.xaml(.cs)` (`639` lines) — RPM profile & order-tracking waterfall analyzer.
  12. `PowerAnalyzerWindow.xaml(.cs)` (`611` lines) — AC single-phase power (`P/Q/S/PF`) & IEC 61000-3-2 harmonics.
  13. `PatternOutWindow.xaml(.cs)` (`548` lines) — Legacy standalone pattern generator (superseded on rail in `R170` by `DigitalScopeWindow`, retained for workspace compatibility).
  14. `ModulationAnalyzerWindow.xaml(.cs)` (`539` lines) — IQ constellation, EVM & PSK/APSK demodulator.
  15. `TestSequenceWindow.xaml(.cs)` (`523` lines) — YAML automated test-sequence runner & HTML report exporter.
  16. `PowerProfilerWindow.xaml(.cs)` (`507` lines) — Battery/IoT current-consumption & state profiler.
  17. `LabPlayerWindow.xaml(.cs)` (`497` lines) — Guided `.enflab` student laboratory player & auto-grader.
  18. `CanAnalyzerWindow.xaml(.cs)` (`493` lines) — CAN / CAN-FD frame table & `.dbc` signal scaler.
  19. `PolyPhaseAnalyzerWindow.xaml(.cs)` (`456` lines) — 3-phase phasor, symmetrical components & inverter efficiency.
  20. `ScriptLabWindow.xaml(.cs)` (`410` lines) — C# automation script editor (`net472`).
  21. `ImpedanceAnalyzerWindow.xaml(.cs)` (`377` lines) — Two-channel current-sense LCR / `|Z|(f)` analyzer.
  22. `CorrelationWindow.xaml(.cs)` (`322` lines) — Cross-correlation, coherence & cepstrum analyzer.
  23. `FraAnalyzerWindow.xaml(.cs)` (`306` lines) — Swept-sine Bode gain/phase margin analyzer.
  24. `EyeJitterWindow.xaml(.cs)` (`303` lines) — Serial eye diagram, TIE histogram & RJ/DJ decomposition.
  25. `ScalogramWindow.xaml(.cs)` (`301` lines) — Morlet CWT time-frequency scalogram.
  26. `FilterDesignerWindow.xaml(.cs)` (`300` lines) — FIR/IIR response designer & live channel tap.
  27. `MixedSignalWindow.xaml(.cs)` (`207` lines) — Time-correlated analog + digital MSO view.
  28. `DashboardWindow.xaml(.cs)` (`142` lines) — Live serial key/value telemetry tiles.
  29. `ScpiConsoleWindow.xaml(.cs)` (`130` lines) — Interactive SCPI command console & TCP server toggle.
  - Plus serial console subviews (`ConnectionBar`, `TerminalView`, `SendPanel`, `CommandPanel`), `Controls/DetachableHost`, `Dialogs/` (`SettingsDialog`, `SelfTestWindow`, `ProfileDialog`, `CommandEditorDialog`, `LicenseDiagnosticsWindow`, `KeyboardMapWindow`, `AboutDialog`, `InputDialog`), `Themes/` (`Dark.xaml`, `Light.xaml`), and `Strings/Strings.xaml`.

---

## 4. Embedded Firmware Map (`firmware/` — `36` files, `14,824` lines)

### 4.1 `firmware/enf/` — Portable C99 STM32 Acquisition & Generation Library (`32` files)
Strict separation: portable C99 protocol/DSP modules never `#include` STM32 HAL or lwIP headers; all silicon register/HAL/lwIP access lives solely inside `enf_stm32_port.c`.

| File | Lines | Role |
|---|---:|---|
| `enf.h` / `enf_internal.h` | 954 | Public C99 API, wire constants (`ENF-CTL` / `ENF-STREAM`), TLV tags (`0x01..0x57`), `ENF_SECTION_SDRAM` macro, `ENF_Port` vtable |
| `enf_crc.c` | 69 | Table-driven CRC-16/MODBUS (`ENF_WEAK` overridable by STM32 hardware CRC unit with mandatory boot self-test vector check) |
| `enf_pack.c` | 48 | Alignment-safe little-endian `u16`/`u32`/`i16`/`i32` byte packers |
| `enf_config.c` | 403 | Acquisition TLV parser, validator, effective-config builder & parity checksum |
| `enf_ctl.c` | 741 | `ENF-CTL` UART frame state machine, command dispatcher (`0x01..0x1F`) & epoch-scoped `(CMD, SEQ)` idempotency cache |
| `enf_stream.c` | 410 | `ENF-STREAM` 20-byte header + CRC encoder and transfer-mode reducers (`RAW`, `MINMAX`, `AVG`, `SKIP`, `RMS`, `SUM`) |
| `enf_device.c` | 164 | Top-level `ENF_Init` / `ENF_Poll` session loop, stats ticker (`0xFE`) & blind-capable `STOP` |
| `enf_fft.c` / `enf_fft_engine.c` | 413 | On-board `FFTA` parity integration (`0x16 SET_FFT_CONFIG` → `0xFC/0x05` 47-byte FFT result packet; portable & CMSIS RFFT f32) |
| `enf_dac.c` | 264 | Dual-channel Arbitrary Waveform Generator (`0x17 SET_DAC`, `0x18 SET_DAC_DATA`, `0x36 DAC_SYNC` phase lock) |
| `enf_pwm.c` | 541 | Multi-timer hardware PWM (`0x19 SET_PWM`) & DMA variable-duty pattern tables (`0x1A SET_PWM_PATTERN`, `0x1B DATA`, 4x4096 `u32` pool) |
| `enf_logic.c` | 422 | 14-lane digital capture engine (`0x1C SET_LOGIC`, `0x1D LOGIC_ARM`, `0x1E LOGIC_STOP`, `0x1F LOGIC_BLOCK` RLE compaction & soft trigger) |
| `enf_stm32_port.h` / `enf_stm32_port.c` | 2,838 | Complete `STM32H743IIT6` silicon driver: ADC1+ADC2 interleaved/independent + ADC3 DMA rings, D-cache maintenance, FMC `.sdram` verification, DAC1 CH1/CH2 + TIM6/TIM7/TIM2 DMA, TIM1/TIM3/TIM4/TIM5/TIM8/TIM12/TIM15 PWM + BDTR dead-time, two-group GPIO IDR DMA (`PH8..PH15` + `PD2..PD7`) for Logic Analyzer, lwIP zero-copy UDP TX |
| `enf_sdram.ld` | 57 | GNU LD linker script snippet mapping `.sdram (NOLOAD)` to `0xC0000000` (32 MB FMC SDRAM Bank 1) |
| `tests/` (`16` files) | 6,364 | Host GCC + ASan/UBSan test suites (`run.sh`): `test_host.c` (`241/241` checks), `test_ffta_parity.c` (`27/27` checks, portable + CMSIS), `stubs/test_port_stub.c` (`155/155` checks against simulated STM32H7 registers & DMA/lwIP stubs) |

### 4.2 `firmware/cube/` & `firmware/esp32-*` (`4` files)
- `firmware/cube/projeh_ocs_fft.ioc` (`845` lines) + `README.md`: STM32CubeMX hardware project (`STM32H743IIT6` LQFP176, 480 MHz SYSCLK, 240 MHz timer/APB clock, FMC 32 MB SDRAM, RMII `LAN8720A` Ethernet, `USART1` 115200 8N1).
- `firmware/esp32-dashboard-demo/` & `firmware/esp32-tap-test/`: Arduino `.ino` sketches for serial console / dashboard / tap smoke testing without an STM32 bench.

---

## 5. Libraries (`libs/`) & Python SDK (`sdk/python/`)

### 5.1 `libs/FFT_lib/` — ENF `FFTA` C Library + ARM CMSIS (`834` files, `369,575` lines)
- `include/` (`23` headers) & `src/` (`23` C files): Standalone embedded/desktop C99 spectral library (`fft_analyzer.c`, `ffta_fft_ref_f32.c`, `ffta_fft_fixed.c` Q15/Q31, `ffta_ifft.c`, `ffta_stft.c`, `ffta_window.c`, `ffta_peak.c`, `ffta_harmonic.c`, `ffta_metrics.c`, `ffta_interpolation.c`, `ffta_average.c`, `ffta_mask.c`, `ffta_spectrum_edit.c`).
- `glue/ffta_csharp_glue.c` + `build-ffta-dll.bat` / `build-ffta-dll-cmsis.bat`: Builds native `Enf.Ffta.dll` loaded dynamically by `OcsFFT.Core/Fft/FftaNative.cs` (`libs/FFT_lib/Enf.Ffta.dll` is gitignored build output).
- `backends/cmsis/`: Fast single-precision `arm_rfft_fast_f32` / `arm_cfft_f32` backend used both on STM32 Cortex-M7 and desktop x64 CMSIS builds.
- `CMSIS-Core/` & `CMSIS-DSP/`: Vendored ARM CMSIS headers and DSP source tree.

### 5.2 `libs/AcqKernel/` — Native Acquisition Kernel Helper (`2` files)
- `acq_kernel.c` & `build-acq-kernel-dll.bat` (`libs/SciChart/` was completely removed alongside the native chart migration).

### 5.3 `sdk/python/` — Python Capture & Session Reader (`5` files, `677` lines)
- `enf/__init__.py`, `enf/reader.py`, `enf/__main__.py`, `test_reader.py` (`12` unittest cases), `README.md`: Reads `.enfcap` v1 and `.enfsession` v1 with mandatory FNV-1a 64-bit payload verification and optional `numpy` zero-copy conversion.

---

## 6. Data Formats, Wire Protocols & Storage Map

### 6.1 Persistent File Formats
| Format / Ext | Magic / Header | Producer / Consumer | Structure & Integrity |
|---|---|---|---|
| **`.enfcap` (v1)** | `ENFCAP1` (7 B) + `u32 LE` hdr len | `CaptureFile.cs` ↔ `sdk/python/enf` | UTF-8 JSON header (`schema:1`, `sampleRate`, `unit`, `annotations`, `gaps`, `fnv1a64`) + raw `float64 LE` sample payload |
| **`.enfcap` (v2 Unified)** | `ENFCAP2` (7 B) + `u32 LE` hdr len | `CaptureFile.Unified.cs`, `UnifiedCapture.cs` | Multi-channel `float64` analog channels + `uint16` digital bus groups + decoded `CaptureEvent` table + FNV-1a 64 checksum |
| **`.enfsession`** | `ENFSESS1` (8 B) + `u32 LE` hdr len | `SessionFile.cs` ↔ `sdk/python/enf` | Multi-capture workbench bundle: instrument config JSON + pass/fail `SessionResult` rows + concatenated channel `float64` arrays + FNV-1a 64 |
| **`.enfrack`** | Text `ENFRACK 1` / `ENFRACK 2` | `RackFile.cs`, `DigitalScopeWindow` | Line-oriented human-diffable digital/PWM/pattern/motor pin rack configuration |
| **`.enflab`** | UTF-8 JSON (`schema: 1`) | `LabTemplate.cs`, `LabPlayerWindow` | Guided educational lab exercises, embedded stimulus presets, questions & numeric grading tolerances |
| **`.yaml` / `.yml`** | Subset YAML | `TestSequence.cs`, `YamlSubset.cs` | Automated hardware/bench test steps (`set`, `measure`, `assert`, `wait`, `mask`, `sweep`) |
| **`.dbc`** | Vector CAN DBC text | `CanDatabase.cs`, `CanAnalyzerWindow` | `BO_` frames and `SG_` bitfield start/length/endianness/scale/offset/unit definitions |
| **Exports** | `.vcd`, `.mat`, `.wav`, `.csv`, `.html`, `.ipynb` | `VcdExport`, `MatExport`, `WavFile`, `LogicCsvExport`, `HtmlReport`, `PythonNotebook` | IEEE 1364 4-state logic VCD, MATLAB Level-5 binary MAT, RIFF PCM/Float WAV, self-contained SVG+HTML reports, Jupyter notebooks |

### 6.2 Wire Protocols
| Protocol | Transport | Framing & Key Commands / Packet Types |
|---|---|---|
| **`ENF-CTL` v1.2** | UART `PC → STM32` (115200 8N1, one-way TX) | `[45 4E 46][VER=0x01][CMD][SEQ][LEN u16 LE][TLV/bin payload][CRC16/MODBUS u16 LE]`. Commands: `0x01 PING`, `0x02 GET_INFO`, `0x03 GET_STATUS`, `0x04 GET_CONFIG`, `0x10 SET_ACQ_CONFIG`, `0x11 START`, `0x12 STOP`, `0x13 SET_TRIGGER`, `0x15 SET_NET`, `0x16 SET_FFT_CONFIG`, `0x17 SET_DAC`, `0x18 SET_DAC_DATA`, `0x19 SET_PWM`, `0x1A SET_PWM_PATTERN`, `0x1B SET_PWM_PATTERN_DATA`, `0x1C SET_LOGIC`, `0x1D LOGIC_ARM`, `0x1E LOGIC_STOP`, `0x1F LOGIC_BLOCK` |
| **`ENF-STREAM` v1.2** | UDP `STM32 → PC` (100BASE-TX, ≤1472 B MTU, one-way RX) | 20-byte LE header `[53 54][VER][TYPE/CH][FLAGS][SID][DSEQ u32][T0/SSEQ][COUNT/LEN][CRC16]` + payload. Stream/Chunk types: `0x00..0x07` ADC sample chunks (`I16`, `I8`, `MINMAX32`, `AVG16`, `RMS16`, `SUM32`), `0xFC EVENT` (`0x01` overflow, `0x02` trigger, `0x03` record done, `0x04` thermal, `0x05` 47-byte HW FFT result), `0xFD CTL_RESPONSE` (carries all `ENF-CTL` replies + Logic RLE blocks), `0xFE STATS` (10 Hz telemetry), `0xFF END_OF_SESSION` |
| **Legacy `WireProtocol`** | Serial full-duplex | `[0xAA 0x55][TYPE][CH][SEQ][LEN][payload][XOR/CRC]` for basic MCU/ESP32 streaming (`WireDevice.cs`) |
| **`SCPI`** | TCP socket (default `127.0.0.1:5025`) or `ScpiConsoleWindow` | Line-terminated ASCII IEEE 488.2 / SCPI automation (`ScpiEngine.cs`, `ScpiTcpServer.cs`) |
| **`XMODEM`** | Serial full-duplex | 128 B (`SOH`) / 1024 B (`STX`) + CRC-16 file transfer (`Xmodem.cs`) |

### 6.3 Golden Fixtures & Runtime User Data
- **Committed Golden Fixtures:**
  - `OcsFFT_Solution/src/OcsFFT.Core/SelfTest/GoldenCaptures/`: `sine_1khz.enfcap`, `square_edges.enfcap`, `noisy_ramp.enfcap`, `mixed_2ch.enfcap`, `session_min.enfsession`, `corpus.txt`.
  - `docs/fixtures/`: `audio_three_tone.enfcap`, `can_frames.txt`, `demo.dbc`, `rlc_lab.enflab`, `rlc_exam.enflab`.
- **Runtime Windows User Directory (`%APPDATA%\ENF\OcsFFT\` — never committed):**
  - `settings.json` (+ `.bak`), `profiles/*.json`, `layouts/dock.json`, `logs/ocsfft-YYYY-MM-DD.log`, `crash-last.txt` (`CrashWatch`).

---

## 7. Verification, Static Analysis & Mirror Tooling (`tools/` — `283` files)

Because Linux cloud sandboxes do not run the Windows-only WPF/.NET Framework 4.7.2 compiler, the repository enforces compile-time, XAML, architectural, and numerical correctness through a massive Python + GCC verification harness:

| Tool / Directory | Lines | Purpose |
|---|---:|---|
| `tools/static_checks.py` | — | **Master repository gate:** checks UTF-8 BOMs, brace/string balance, XAML well-formedness & handler resolution, native chart / rate-guard invariants, BCL `using` completeness, duplicate/shadowed C# members (`CS0102`/`CS0111`/`CS0136`), call-arity & property-invocation checks, and round invariants |
| `tools/cs_member_model.py` | ~450 | Multi-file partial-class C# member & signature indexer (`R164`–`R167`) preventing cross-partial clashes and missing methods |
| `tools/verify_checkout.py` & `Verify-Checkout.ps1` | ~220 | Confirms a local Windows checkout has every round's code markers and matches the `.csproj` `<Version>` (`0.1.287`) |
| `tools/mirrors/` (`260` scripts) | 80,315 | Bit/math-exact Python twins of C# & C engines (`mirror_hw_proto.py`, `mirror_logic_capture.py`, `mirror_pwm_clock.py`, `mirror_dac_clock.py`, `mirror_r274.py`..`mirror_r282at_*.py`, `mirror_r148..r174_10.py`) |
| `tools/triage_log.py` & `bench_triage.py` | ~900 | Parses user bench logs (`ocsfft-*.log`) to extract FPS, GC, stall gaps (`fgap`), axis drift (`xq`), and packet drops |
| `tools/diagnostics/` | 3 files | `Enable-CrashDumps.ps1`, `Enf.OcsFFT-WER-LocalDumps.reg`, `analyze-dump.bat` (`cdb`/`WinDbg` native crash dump analyzer) |
| `tools/ci/console-selftest.yml` | 1 file | GitHub Actions Windows runner workflow building `OcsFFT.sln` and running `OcsFFT.Core.Tests.exe` (R279; never activated, and its push trigger names a branch that no longer exists) |
| `tools/ci/build-and-selftest.yml` | 1 file | GitHub Actions workflow (R588, operationally supersedes the R279 file above). Windows leg: builds the whole `OcsFFT.sln` incl. the WPF App, runs `OcsFFT.Core.Tests`, publishes the verdict + FAILURES block to branch `ci/selftest`. Linux leg (1× cost): `static_checks.py` + `verify_checkout.py` + `ledger_check.py` + `firmware/enf/tests/run.sh`, publishes to branch `ci/static`. **Not active until the owner copies it to `.github/workflows/`** — the agent token may not write workflow paths |
| `tools/mirrors/mirror_r588_live_ingest.py` | ~330 lines | Python transcription of `LiveIngestBuffer` that EXECUTES the self-test scenarios. Every expected value in `LiveIngestBufferTests.cs` is this mirror's measured output, not a guess — the standing remedy for blind witnesses in a sandbox with no C# compiler |

---

## 8. Documentation & Historical Ledgers (`docs/` & Root Reports)

### 8.1 Primary Living Documents (`docs/`)
- **`docs/ROADMAP.md` (`516 KB`) & `docs/TASK_LEDGER.md` (`624 KB`) & `docs/SESSION_LOG.md` (`1.52 MB`):** Complete chronological engineering record from Phase 1 (`R1`) through Software Workbench (`R241`), Hardware Epoch (`R242`–`R282at-B55`), External Audits V2/V3 (`R117`–`R147`), Hardware Outputs (`R148`–`R159`), and Hardware Logic Analyzer (`R160`–`R174.10`).
- **`docs/HARDWARE_EPOCH.md` & `docs/HW_PROTOCOLS.md` & `docs/ETH_BRINGUP.md`:** STM32H743IIT6 pinout, ADC/DAC/Timer/DMA/SDRAM architecture, lwIP bring-up, and byte-level `ENF-CTL`/`ENF-STREAM` v1.2 specifications.
- **`docs/PWM_DIO_ANALYSIS.md` & `docs/PWM_PATTERN_DESIGN.md`:** Board-self-describing PWM/DIO/Motor/Pattern-DMA architecture.
- **`docs/R153_...` through `docs/R174_10_RATE_AND_MAXPERF.md` (`29` files):** Round-by-round design & bench-fix briefs for the most recent campaign (`R153`–`R174.10`).
- **`docs/BUILD.md` & `docs/MIGRATION_NET10.md`:** Exact MSBuild / `dotnet build -p:EnableNet10=true` instructions and `.NET 10` compatibility laws.
- **`docs/SCICHART_BUG_REPORT.md` & `docs/DESIGN_R282AT.md` (`828 KB`):** Forensic proof of the SciChart v8 `Append` native heap corruption bug (`0xC0000005` / `ExecutionEngineException`) and Oscilloscope realtime architecture (`R282at-B1..B55`).
- **`docs/AUDIT_V3_ADJUDICATION.md`, `docs/FFT_AUDIT_R277.md`, `docs/AWG_AUDIT_R282l.md`, `docs/TRUST_CHECKLIST.md`, `docs/TEST_QUEUE.md`:** External code-audit adjudications, mathematical verification proofs, and remaining manual bench test queue.

### 8.2 Root Audit & Crash Files (`/`)
- **`error.txt`:** Latest runtime crash trace from commit `63e0c41` (`2026-10-23 23:28:41`, build `0.1.287`) when clicking **Logic Analyzer** on `MainWindow`.
- **`MiniPrompt_gptAndClaude.txt`:** Persian operator handoff checklist summarizing open Scope, Signal Generator, and FFT bench items prior to the `R148`–`R174.10` rounds.
- **`Agent_reports`, `Agent_reports_v2.txt`..`v5.txt`, `ReportClaudeV2*.txt`, `ReportClaudeV3Udates.txt`, `Report_gptAndClaude.txt`:** External multi-agent (GPT/Claude) forensic reviews used during the `R282at` stability campaign and `R117`–`R147` audit closures.

---

## 9. Head State Update (`R174.11` / `0.1.288` == `R282.288`)

1. **`LogicAnalyzerWindow` Startup Crash (`error.txt`) & Rate/Hold Bugs — CLOSED in `R174.11` (`0.1.288`):**
   - Removed `SelectionChanged="OnRateChanged"` from `LogicAnalyzerWindow.xaml` and wired it post-`InitializeComponent()` in the constructor with `_rateComboGuard` + `HintText`/`LaneChart` null guards.
   - Replaced UI-mutating `IndexOfRate` loop with pure `LogicLaws.PresetRatesHz` / `ExactPresetIndex` / `NearestPresetIndex`, prevented custom-rate overwrite in `OnRateBoxTextChanged`, and added `ReleaseAllHeld()` in `OnAnalyzerClosed`.
   - Added global XAML `InitializeComponent()` order guard in `tools/static_checks.py` and `.NET` runtime stacktrace support in `tools/triage_log.py` (`error.txt` now triages as `STALE`). See [`docs/R174_11_LA_CRASH_AND_CARRIER_PARITY.md`](R174_11_LA_CRASH_AND_CARRIER_PARITY.md).
2. **Version Carrier Parity (`BuildInfo.cs` == `OcsFFT.App.csproj`) — CLOSED & PINNED in `R174.11`:**
   - Synchronized `<Version>0.1.288</Version>` with `BuildInfo.Id = "R282.288"` and pinned strict equality permanently in `check_r174_11_crash_and_carrier_parity`.
3. **Active Multi-Phase Improvement Campaign:**
   - Tracked in [`docs/CAMPAIGN_MASTER_PLAN.md`](CAMPAIGN_MASTER_PLAN.md) (Phases 1–4 core engineering/DSP/calibration campaign; Phase 5 custom chart rendering engine strictly deferred until after Phases 1–4 complete).

