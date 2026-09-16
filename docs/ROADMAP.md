# ENF OcsFFT — Project Roadmap

> **خلاصه (فارسی):** این فایل نقشه‌ی راه رسمی پروژه است. هر فاز، تسک‌ها، وضعیت و معیار پذیرش را مشخص می‌کند و در پایان هر سشن به‌روز می‌شود. فایل همیشه باید وضعیت واقعی را نشان دهد تا سشن بعدی دقیقاً بداند از کجا شروع کند.

**Last updated:** 2026-09-16 (Session 1)
**Overall status:** Phase 0 complete · Phase 1 code complete — **awaiting on-hardware acceptance testing by ENF**
**Companion files:** [`SESSION_LOG.md`](SESSION_LOG.md) (what each session did) · [`ARCHITECTURE.md`](ARCHITECTURE.md) (how it is built) · [`phases/PHASE1_REPORT.md`](phases/PHASE1_REPORT.md) (acceptance checklist)

---

## Product vision

ENF OcsFFT is a commercial-grade, industrial-strength workbench for analog and digital signals:

| Module | Role |
| --- | --- |
| **Serial Console** | Full replacement for the ENF Serial Command Console (Python) — connection manager, terminal, HEX tools, command buttons, profiles |
| **Oscilloscope** | Professional multi-channel time-domain view, ≥ 1 MHz bandwidth targets, deep memory |
| **FFT / IFFT Analyzer** | Spectrum view, measurements, bin editing, masks/filters, IFFT round-trip — powered by the ENF **FFTA** C library |
| **Signal Lab** | Signal synthesis (generator), viewing, editing, transforms |
| **Logic Analyzer** | Digital capture + protocol decoding |
| **Transports** | USB/serial for slow links; **Ethernet** for high-rate (1 MHz+) acquisition |

Charting: **SciChart SDK v8** (WPF, licensed `SC-BUNDLE-SDK-PRO` — see `libs/SciChart`).
FFT math: **FFTA** C library (`libs/FFT_lib`) — windowing, masks/filters, STFT, harmonics, peaks, noise, Q15/Q31, CSV/JSON export.

Engineering principles (non-negotiable):

1. **Layered, testable core** — business logic has no WPF and no hardware dependencies.
2. **Transport abstraction** — serial today, Ethernet tomorrow, behind one `ITransport`.
3. **Licensing built-in from day one** — every sellable capability goes through `LicenseManager.IsFeatureEnabled`.
4. **Performance budgets** — the UI adapts (bounded frames), the capture never drops unless a hard ceiling forces it, and then it *tells* the user.
5. **Everything recorded on GitHub** — roadmap, session log, decisions; any session can pick up exactly where the last one stopped.

---

## Phase 0 — Repository & foundations ✅ (Session 1)

- [x] Extract `FFT_lib.zip`, `OcsFFT_Solution.rar`, `SciChart.zip` (+`.z01`)
- [x] Organise: `libs/SciChart` (net462 build; net6 + Examples DLL dropped, recoverable from git history `adb46fd`), `libs/FFT_lib`, `docs/`, restructured solution
- [x] Delete all archives from the working tree (`.gitignore` blocks re-adding)
- [x] `.gitignore`, layered solution skeleton (Core / Transport / Licensing / App / Tests)
- [x] Reference screenshots of the Python UI → `docs/reference/`

## Phase 1 — Serial Console in C# (port of the Python app) 🔶 code complete — user acceptance pending

**Goal:** the ENF Serial Command Console, rebuilt natively in WPF/.NET Framework 4.7.2 with the same behaviour and better speed.

- [x] **Core (no WPF, no hardware):**
  - [x] Enums with tolerant parsing; codec (hex parse/format/dump, UTF-8 stream decoding, payload building)
  - [x] Send history (bounded, dedup, cursor navigation)
  - [x] `RxAggregator` — thread-safe RX accumulator, hard ceiling, drop-oldest + counting
  - [x] `TerminalBuffer` (source of truth, byte budget, trim-oldest) + stateful `TerminalRenderer` (timestamps at line starts, direction-break, hex/hexdump modes, per-direction decoders)
  - [x] `CommandButton` / `Profile` / `ProfileManager` models with repair-not-reject JSON round-trip
  - [x] `AppConfig` tree + `ConfigStore` (atomic save, `.bak`, quarantine, prune) + portable/roaming paths + rotating file logger
  - [x] Error mapping → plain-language messages with hints
  - [x] Stats: rate counters, human-readable byte formatting
- [x] **Transport:** `ITransport` abstraction, `SerialPortTransport` (System.IO.Ports, 1 MiB read buffer, poll-then-read loop), `LoopbackTransport` (tests), WMI port enumeration with descriptions
- [x] **Licensing foundation:** `Edition`, `FeatureId` catalogue, `LicenseInfo`, `ILicenseProvider` (+Dev/Free providers), `LicenseManager` gates, Free-tier limits, dev master-switch
- [x] **App (WPF):** dedicated reader/writer thread with exactly-once CLOSED event; 33 ms dispatcher frame tick; connection bar; terminal (ASCII/HEX/HEX+ASCII, timestamps, RX/TX colours, auto-scroll with pause, paragraph cap, bounded re-render); send panel (HEX mode, line endings, history ↑/↓); command buttons (CRUD, duplicate, move, auto-repeat ≥20 ms, flash, colour, licensing caps); profiles (create/rename/duplicate/delete/import/export); settings dialog; dark/light themes; status bar (state, rates, buffer, edition badge); menu + shortcuts (Ctrl+D/R/L/S, Ctrl+Shift+S); autosave every 10 s
- [x] **Tests:** console test suite (~60 checks) covering codec, enums, history, aggregator, buffer, renderer, buttons, profiles, config store (quarantine/backup/repair), licensing gates, loopback threading
- [ ] **Acceptance (ENF, on real hardware):** build in VS2022 → run tests → exercise the checklist in `phases/PHASE1_REPORT.md` (COM port, USB adapters, flood test, unplug test)

**Known follow-ups for Phase 1.x (not blocking acceptance):**
- [ ] Drag-and-drop reordering of command buttons (menu move works today)
- [ ] Loopback/demo mode in the UI (`--demo` equivalent)
- [ ] Command-line flags (`--config`, `--version`)
- [ ] CI workflow (build + tests on `windows-latest`)

## Phase 2 — Charting & competitive research 🔲 next

**Goal:** know exactly what "industrial best" looks like before writing scope code, and lock the SciChart v8 integration pattern.

- [ ] SciChart v8 deep review: render series (`FastLineRenderableSeries`, `Heatmap`/`Spectrogram`, waterfall), `XyDataSeries` unsorted/append performance, `ResamplingMode`, GPU (DirectX) renderer, `SciChartGroup`/multi-chart sync, modifiers (zoom pan, rubber band, tooltip, cursor), real-time FIFO scrolling charts, axis types, mvvm usage, licensing API in code
- [ ] Benchmark harness: 1 M points streaming @ 30–60 FPS target; measure with/without resampling, DirectX vs HighQuality CPU raster
- [ ] **Competitor scan (20–30 products)** → `docs/research/COMPETITOR_SCAN.md`: Saleae Logic, PicoScope, Tektronix/Keysight/Rigol/Hantek/Siglent PC suites, LabVIEW, SignalExpress, Time Nsight/Nutaq?, DIAdem, MATLAB/Simulink scopes, Audacity/spectral tools, Sigrok/PulseView, Serial Studio, Arduino IDE Serial Plotter, PLX-DAQ, Megauni, WitMotion, KLONDYKE?, InstrumentNET, Advanced Serial Port Monitor, Docklight, CoolTerm, Termite, HTerm, RealTerm, Tera Term, SecureCRT, tabby/serial terminals, Owon/UNI-T PC software, Analog Discovery (WaveForms), Scopy, Teledyne LeCroy, National Instruments, Owon, Rigol UltraSigma, EMONA?, Quanser? — categories: serial terminals, PC oscilloscopes, FFT analyzers, logic analyzers, DAQ suites. Extract: UX patterns, trigger models, FFT features (windows, averaging, cursors, THD, markers), licensing/pricing models (important for our own tiering!)
- [ ] Requirements spec for the oscilloscope module derived from the scan (input channels, memory depth, trigger types, measurements, export)
- [ ] Decide FFT integration strategy: P/Invoke to FFTA C library vs C# port (measure FFTA on host first)
- [ ] Wire SciChart reference + runtime license into a new `OcsFFT.Charting` project; smoke-test chart with synthetic 1 MHz-ish data

## Phase 3 — Oscilloscope module (time domain) 🔲

- [ ] `OscilloscopeChannel` model, time-base, trigger engine (edge first), capture pipeline ring buffer
- [ ] Scrolling + triggered display modes; measurements (Vpp, RMS, mean, freq, duty)
- [ ] Serial/USB live source (ITransport) + file replay source (recorded captures)
- [ ] Deep-memory strategy with SciChart `ResamplingMode` + visible-range loading

## Phase 4 — FFT/IFFT Analyzer 🔲

- [ ] Host integration of the FFTA C library (P/Invoke) — windowing, averages, metrics, harmonics, peaks, noise floor
- [ ] Spectrum view (dB/linear, log freq axis optional), cursors/markers, THD+N readouts
- [ ] Spectrum editor: bin amplitude/phase editing, masks (low/high/band-pass, notch…), IFFT round-trip audition/reconstruction
- [ ] STFT spectrogram/waterfall (2D heatmap → potential 3D with SciChart3D)

## Phase 5 — Signal Lab + Logic Analyzer 🔲

- [ ] Signal generator (sine/square/triangle/arbitrary, noise, sweeps; export & playback via DAC-equipped devices)
- [ ] Logic analyzer: digital channels, protocol decoders (UART/I²C/SPI first), trigger on pattern

## Phase 6 — High-speed transports 🔲

- [ ] Ethernet transport (`ITransport` over TCP/UDP + binary framing protocol; target ≥ 1 MS/s sustained)
- [ ] Win32 overlapped-I/O serial transport if System.IO.Ports becomes the bottleneck
- [ ] Device-side reference firmware protocol (STM32 + lwIP already prototyped in `libs/FFT_lib/platform/`)

## Phase 7 — Licensing activation & productization 🔲 (decisions pending ENF)

- [ ] Choose activation model: offline signed licence file / online server / hybrid (online activate → cached lease)
- [ ] Signature scheme (Ed25519/RSA), machine binding, grace periods
- [ ] Activation & licence-management UI, trial mode
- [ ] Release checklist: flip `license.dev_unlock_all` default to false, remove dev banner
- [ ] Installer (Inno Setup), code signing, crash reporting

## Cross-cutting backlog

- [ ] CI (build + tests) on GitHub Actions `windows-latest`
- [ ] Installer + versioning scheme
- [ ] Crash/telemetry policy (respecting industrial privacy expectations)
- [ ] Localization framework (English/Persian) — worth deciding early for UI strings
