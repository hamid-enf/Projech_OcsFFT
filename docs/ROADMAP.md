# ENF OcsFFT — Project Roadmap

> **خلاصه (فارسی):** نقشه‌ی راه رسمی و زنده‌ی پروژه. ساختار: بنیان‌ها → کنسول سریال → کارگاه سیگنال (تولید سیگنال آزمایشی → اسیلوسکوپ → FFT/ویرایش طیف → STFT) → تحلیل منطقی → و در **آخرین** مرحله طراحی پروتکل سخت‌افزار (اترنت/سریال پرسرعت). هر فاز معیار پذیرش و شرط عبور دارد. سشن‌های بعدی دقیقاً از همین فایل ادامه می‌دهند.

**Last updated:** 2026-09-16 (Session 3.2)
**Overall status:** Phase 0–2 ✅ accepted · **Phase 3 Signal Lab: data spine + recipes + digital sources + Test button + SIGNAL LAB UI (create · preview · record · .enfcap save/open/replay)** delivered — awaiting ENF build/test. Instrument architecture: 4 analog in · 10 digital in · 10 digital out (§1a).
**Companion files:** [`SESSION_LOG.md`](SESSION_LOG.md) · [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`phases/`](phases/) · [`research/COMPETITOR_SCAN.md`](research/COMPETITOR_SCAN.md)

---

## 1. Product vision — the ENF Signal Workbench

A commercial-grade, industrial-strength Windows workbench for analog and digital signals, built around the user's **STM32H7 board (DAC + ADC)** and the **FFTA C library** (board-side and host-side FFT).

| Module | Role | Status |
| --- | --- | --- |
| **Serial Console** | ENF Serial Command Console, natively rebuilt (connection manager, terminal, HEX tools, command buttons, profiles) | ✅ Phase 1 |
| **Signal Lab** | Create arbitrary signals (sine/square/noise/sweep/multitone/arb), edit them, apply them to outputs (DAC), capture, observe, modify — *the workbench core* | 🔲 Phase 3 |
| **Oscilloscope** | Professional multi-channel time-domain view; ≥ 1 MHz design target; deep memory; triggers; measurements | 🔲 Phase 4 |
| **FFT / Spectrum Editor** | Spectrum view + measurements + **bin editing + IFFT round-trip** (unique — competitors don't have it) via FFTA | 🔲 Phase 5 |
| **STFT / Spectrogram** | Time-frequency heatmap, waterfall | 🔲 Phase 5 |
| **Logic Analyzer** | Digital channels + protocol decoders | 🔲 Phase 6 |
| **Transports** | USB/serial base; **Ethernet** high-speed layer — *designed LAST, after everything else is tested* | 🔲 Phase 7 |

### 1a. Instrument channel architecture (ENF decision, 2026-09-16)

| Group | Count | Names | Role |
| --- | --- | --- | --- |
| Analog inputs | **4** | CH1..CH4 | Analog oscilloscope front-end |
| Digital inputs | **10** | D0..D9 | Logic capture (an SPI bus needs 4 lines); protocol decoding later, logic-analyzer style |
| Digital outputs | **10** | OUT0..OUT9 | 0/1 generation: per-line PWM (frequency + duty) or pattern playback |

Fixed in code: `OcsFFT.Core/Channels/ChannelCatalog.cs` (single source of truth for every layer). The physical transport/pinout is deliberately **not** designed yet — protocol comes last (Phase 7). Modules: **Analog Scope · Digital Scope · FFT Analyzer (FFTA-bounded) · Create Signal · Analyze Signal** — all fed by synthetic/test data until Phase 7.

**Guiding rules (non-negotiable):**

1. **Test-data-first.** No hardware protocol is designed or implemented until the whole analysis stack is verified on self-generated synthetic data and file replay. The app must be fully usable *without any device* (demo mode — PicoScope/Saleae pattern).
2. **No fake data.** Every number on screen traces to a real sample: synthetic sources are *declared* sources with known parameters; captures are immutable with checksums; nothing is interpolated silently.
3. **Data integrity across phases.** Capture files, settings, and profiles survive every upgrade (schema versioning, migration, repair-not-reject) — verified by round-trip tests each phase.
4. **Performance tiers.** Auto/Low/Balanced/High/Maximum profiles from detected hardware; bounded budgets everywhere; industrial stability over raw speed; never strain the user's system silently. **Implemented** (`OcsFFT.Core/Performance.cs`).
5. **Professional UI.** Competitor-informed design bar (see [`research/COMPETITOR_SCAN.md`](research/COMPETITOR_SCAN.md)); full custom dark/light themes; no default WPF chrome anywhere.
6. **Licensing built-in** — every sellable capability passes `LicenseManager.IsFeatureEnabled()`. Activation model undecided (deliberately deferred to Phase 8).
7. **Everything on GitHub** — this roadmap, the session log, and ADRs are the project's memory.

**Technology:** WPF, .NET Framework 4.7.2, C# 7.3, zero NuGet. Charts: **SciChart v8 Pro** (licensed to 2030, `libs/SciChart`). FFT math: **FFTA** (`libs/FFT_lib`) — its capability list *bounds* our software features (F32/CMSIS windows, mask filters, bin editing, one-sided-real IFFT, peaks+interp, harmonics, noise floor, RMS, STFT, averaging, DC/detrend/normalize, Q15/Q31, CSV/JSON export, stage profiler).

---

## 2. Phase plan (summary)

| Phase | Name | Depends on | Status |
| --- | --- | --- | --- |
| 0 | Foundations & repo hygiene | — | ✅ |
| 1 | Serial Console (C# port) | 0 | ✅ accepted on user machine (3 build-fix rounds) |
| 1.x | UI polish rounds (themes, templates) | 1 | 🔶 S1.1–1.4 done · **S1.5 in working tree** |
| 2 | Charting foundation + performance profiles + research | 1 | 🔶 profiles+scan done · SciChart next |
| 3 | Signal Lab (synthetic sources, capture pipeline, files) | 2 | 🔲 |
| 4 | Oscilloscope (time domain) | 3 | 🔲 |
| 5 | FFT / Spectrum Editor / STFT (FFTA integration) | 4 | 🔲 |
| 6 | Logic Analyzer + decoders | 5 | 🔲 |
| 7 | Hardware transports (serial binary framing → Ethernet ≥1 MS/s) — **DESIGNED LAST** | 3–6 verified | 🔲 |
| 8 | Licensing activation & productization | all | 🔲 decisions pending |

---

## Phase 0 — Foundations ✅ (Session 1)

- [x] Extract user archives; organise `libs/SciChart` (net462 only), `libs/FFT_lib`, `docs/`, solution restructure
- [x] Archives deleted; `.gitignore` blocks re-adding
- [x] Layered skeleton: `OcsFFT.Core` (no WPF/hardware) / `OcsFFT.Transport` / `OcsFFT.Licensing` / `OcsFFT.App` / `tests/OcsFFT.Core.Tests`
- [x] Python reference screenshots → `docs/reference/`

## Phase 1 — Serial Console 🔶 code complete, user-accepted build

**Goal:** the ENF Serial Command Console rebuilt natively (WPF/net472) with identical behaviour and better speed.

Delivered: full Core (codec, history, RxAggregator, TerminalBuffer/Renderer, CommandButton/Profile models, AppConfig/ConfigStore atomic+quarantine, error mapping, stats), Transport (`ITransport`, SerialPort 1 MiB buffer poll-then-read, Loopback, WMI enumeration), Licensing foundation (Edition/FeatureId/LicenseManager/Free limits/dev switch), App (reader/writer thread exactly-once CLOSED, 33 ms frame tick, connection bar, terminal 3 modes, send panel, command buttons with auto-repeat, profiles, settings, dark/light, status bar, autosave), ~60-check test suite.

- [x] Build green on user machine (VS2022) — 3 fix rounds (S1.1 metadata cascade, S1.2 CS0104 ×7, S1.3 CS0104 ×2 + CS0165)
- [x] `phases/PHASE1_REPORT.md` acceptance checklist issued
- [ ] **Open:** final user sign-off on the checklist (COM flood, unplug, USB adapters)

**Phase 1.x polish (running alongside later phases):**
- [x] S1.1–S1.3 build/ambiguity fixes; BOM policy on all 49+ files
- [x] S1.4 full custom templates: ComboBox/ComboBoxItem/MenuItem(4 roles)/ContextMenu/CheckBox/ListBox — white-on-white dropdown fixed
- [x] S1.5: Menu/ScrollBar/ToolTip/StatusBar/GroupBox templates, TabControl/TabItem, editable ComboBox hit-test, **Settings dialog → 5 tabs incl. Performance**, **performance profile engine wired into SerialService** — accepted (ENF build green after fix round 4)
- [x] S1.6: **dialog-window theming root fix** — implicit `Style TargetType="Window"` never applied to `x:Class` windows (WPF exact-type rule); every window now references keyed `WindowStyle` via `{DynamicResource}` (theme-swap safe). Root cause of "white dialogs" (Settings/Profile): windows were stock-white behind dark-themed content.
- [ ] Drag-drop reordering of command buttons; `--demo`/`--config` flags; CI on `windows-latest`

## Phase 2 — Charting foundation, performance profiles, research 🔶 in progress

**Goal:** lock SciChart v8 integration + performance architecture before any scope UI; know exactly what "industrial best" means.

- [x] **Competitor scan** — 24-product matrix + 5 deep dives (PicoScope 7, Saleae Logic 2, WaveForms, REW, our Python console) → [`research/COMPETITOR_SCAN.md`](research/COMPETITOR_SCAN.md); requirements synthesis §3 (workspace model, FFT feature floor, averaging taxonomy, licensing references)
- [x] **Performance profile engine** — `Performance.cs`: `HardwareCapabilities.Detect()` (CPU + GlobalMemoryStatusEx, honest fallback), tiers Auto/Low/Balanced/High/Maximum with bounded budgets (frame tick 50→8 ms, drain 128 KB→1 MB, scope points 50 k→1 M, FPS 20→60, priority ≤ AboveNormal; **Auto never picks Maximum**), `PerformanceSettings` persisted under `performance` section, Settings→Performance tab (hardware readout + radio + live description), wired into `SerialService.ApplyProfile()` at startup + on settings OK; `PerformanceTests` in suite
- [x] **`OcsFFT.Charting` project** (SDK-style, net472, zero NuGet): file refs to SciChart v8 net462; `ChartingBoot.ApplyRuntimeLicense()` (failure = watermark, never crash); `FpsMeter` (pure timing logic, 1 s windows)
- [x] **Synthetic source foundation** — `OcsFFT.Core/Signals/SignalGenerator.cs`: tones + Gaussian noise + DC, deterministic (seeded), chunk-continuous (10×100 == 1×1000 verified), Nyquist-guarded; `SignalGeneratorTests` (12 checks) in the suite
- [x] **Scope demo window** (`View → Scope demo`): SciChart surface declared in XAML (colour props type-convert — survives Color/Brush SDK changes), 3 presets (1 MHz sine+noise @2.5 MS/s, multitone, noise), FIFO capacity + tick from the active performance profile, live benchmark readout (FPS, points/s, total, FIFO window)
- [x] Runtime licence wired at App startup; SciChart payload (SharpDX + natives) copied to output
- [x] **Single SciChart boundary:** `ScopeDemoWindow` lives in `OcsFFT.Charting` (namespace `Enf.OcsFFT.Charting.Views`); the App references SciChart **only** through that project (`Private=true` transitive copy + `None` payload glob). **VS clean-reload procedure after pulls that add/remove projects:** close VS → delete `.vs` → pull → reopen → restore → rebuild.
- [ ] **ENF runs the benchmark** on real hardware → numbers per tier (Low/Balanced/High/Maximum) recorded here
- [ ] SciChart v8 deep review round 2: `ResamplingMode` behaviour, DirectX/VisualXccelerator toggle, `SciChartGroup` sync, heatmap/spectrogram (Phase 5), MVVM pattern decision
- [ ] Oscilloscope requirements spec from the scan (channels, memory depth, trigger types, measurements, export)

**Acceptance:** ENF opens Scope demo → Start → smooth scrolling trace at profile FPS target, benchmark line shows measured numbers; 1 MHz preset shows the declared 1 V / 0.707 V RMS sine.

## Phase 3 — Signal Lab (synthetic sources & capture pipeline) 🔶 in progress — data spine done

**Goal:** create, observe, modify signals with **zero hardware** — this replaces "protocol design" as the data source for all later phases. *Per ENF direction: no real data exists yet; everything runs on self-generated test data until Phase 7.*

- [x] **Signal source framework** (`OcsFFT.Core.Signals`) — `ISampleSource` contract (chunk-continuous, deterministic, resettable); `SignalGenerator` (sine/square-with-duty/triangle/sawtooth tones, multitone sum, Gaussian noise Box-Muller, DC, seeded RNG); `SweepGenerator` (linear/exponential chirp, periodic phase-continuous restart); `ArbitrarySignal` (defensively-copied table playback, honest exhaustion — shorter arrays, never padding); `ModulatedSignal` (AM envelope / FM phase-accumulator with any ISampleSource modulator)
- [x] **Capture pipeline** — `CaptureBuffer` (thread-safe ring, `DropOldest`/`StopWhenFull` policies, losses counted & reported, immutable `CaptureSnapshot`); **`.enfcap` v1 file format** (magic + JSON header + LE double payload + FNV-1a-64 checksum as hex string, strict validation, atomic save; spec in ARCHITECTURE §9)
- [x] **File replay source**: any capture loads into `ArbitrarySignal` (looping or one-shot) — replay IS the table playback
- [x] **Tests**: 25 new checks (shape exactness, sweep cycle count, arb looping/exhaustion/defensive copy, AM/FM analytic envelopes + shifted frequency, ring wrap order, thread-safety smoke, bit-exact file round-trip, corruption/truncation/bad-magic rejection, atomic overwrite)
- [x] **Standardized signal recipes** (`SignalRecipe` + `SignalFactory`): 6 kinds (tones/sweep/arbitrary/AM/FM/PWM), JSON round-trip, full validation with plain-language errors, deterministic rebuild — the Create-Signal backbone ("سیگنال دلخواه، کاملاً استاندارد")
- [x] **Digital sources**: `PwmGenerator` (0/1 train from frequency+duty — the digital-output building block) and `PatternGenerator` (10-bit bus-state playback; arbitrary waveforms AND digital replay)
- [x] **In-app Test button** (ENF request): core test suite moved into the library (`Core/SelfTest`), Tools → *Run self-test…* streams the live results; the console runner wraps the same suite + adds licensing/transport integration tests
- [x] **FFTA capability catalogue** (`Core/Fft/FftaCapabilities.cs`): 25 surveyed library capabilities — the FFT Analyzer UI will be bounded by this (everything real; gaps get implemented in FFTA, not faked in UI)
- [x] **Stage 3.7 delivered (2026-09-17, R34): the arbitrary waveform editor.** `Core/Signals/ExpressionEvaluator` (SAFE composer: tokenizer + recursive-descent parser + AST walk, zero dynamic compile — documented semantics: `^` right-assoc over unary minus, `%` = C# remainder, IEEE division, banker's round, unnormalized sinc; variables t/n/fs; 23 functions + pi/e; errors carry the 1-based character position), `Core/Signals/PointWave` (anchor points "index, value" per line + Linear/Step/Smooth raised-cosine interpolation, boundary fill, strict validation), `Core/Signals/WaveImport` (strict RIFF/WAV: PCM 8/16/24-bit + IEEE float 32/64, first channel of multichannel, full-scale normalization; CSV: value-per-line or index,value pairs, invariant, comments/header tolerated). UI `App/Views/ArbWaveEditorWindow` (fs/length/interpolation + point list + expression box + import buttons + honest preview/stats) → "Send to Signal Lab" injects the table as an arbitrary recipe (`SignalLabWindow.LoadArbitraryTable`, round-trippable "R" numbers). `ArbWaveTests` (+43, every numeric expectation Python-mirror-verified first). Suite: in-app 439/0 without the DLL (SKIPPED line included), 451/0 with; console 461/473. Hands-on R34: 437/2 — the count formula exact; the 2 FAILs were ONE real CSV bug (the header heuristic tested not-an-INTEGER, so a header-less file whose FIRST value was fractional had that value eaten as a header; fixed at the root in R35 — the test is not-a-NUMBER); after the fix the suite reads 439/0.
- [x] **Signal Lab UI v1** (`View → Signal Lab…`): recipe editor for all 6 kinds (tone rows with add/remove, live validation with plain-language errors), Preview (static, display-decimated to the performance budget), Play/Stop (FIFO streaming at the profile tick), Record (duration → CaptureRecorder on a background thread → live progress → honest drop counts), Save/Open `.enfcap` with full recipe provenance in `source_params`, show loaded captures in the preview. Charting goes through the new **`SimpleLineChart`** façade (`OcsFFT.Charting`): 4 fixed lines (CH1..CH4 colours), static + FIFO stream modes, zero SciChart exposure to the App.
- [x] `CaptureRecorder` (Core): chunked recording loop (64k chunks, progress callback, cancellation, honest exhaustion) + 9 self-test checks
- [x] **Stage 3.8 delivered (2026-09-17, R36): Signal Lab v2 — presets, annotations, honest output routing.** `Core/Signals/SignalPresets` (14 built-in test signals: pure sine, two-tone, major chord, DTMF, square/saw, seeded noise, the FFT-demo twin, linear + exponential sweeps, AM, FM, PWM, and a damped-sine arbitrary table BUILT by the 3.7 expression composer — every preset validated + factory-built + deterministic by self-test). `Core/Capture/CaptureAnnotations` (points + regions with labels; JSON round-trip; defensive entry-skipping; range validation) persisted under the OPTIONAL `annotations` header key in .enfcap (pre-3.8 files load as null, older builds ignore the key; Save REFUSES marks outside the real capture span). Chart façade: `SimpleLineChart.SetPointMarkers/SetRegionMarkers/ClearMarkers` (v8 annotation API verified from the shipped XML docs: VerticalLineAnnotation + TextAnnotation, CoordinateMode.RelativeY pins labels near the top regardless of Y range). Signal Lab UI: preset combo + Load preset (full ApplyRecipeToForm round-trip of every field), ANNOTATIONS panel (add point/region with labels, list, remove/clear; markers drawn on the preview when it shows THAT capture; annotation set bound to its own capture — never leaks from loaded into recorded), OUTPUT ROUTING selector (null sink now; device output honestly disabled until Phase 7 — the R21 directive, nothing pretends to output). `SignalLabV2Tests` (+23). Suite: in-app 462/0 without the DLL (SKIPPED line included), 474/0 with; console 484/496. Hands-on R36: 461/1 — count formula exact again; the FAIL exposed a REAL model asymmetry (ToDict emits List<object>, FromDict accepted only object[] — direct ToDict->FromDict round-trips read nothing; the Json path masked it). R37: FromDict accepts both container shapes + a direct-symmetry check; recorded captures now show in the preview immediately so annotation markers appear live instead of only after save+reopen. After R37: 463/0 / 475/0.
- [x] **Stage 3.9 delivered (2026-09-17, R38): the workbench shell — instrument rail + Busy arbitration (WaveForms pattern).** `Core/Workbench` (instrument registry, `WorkbenchHub` busy states with CHANGE-ONLY events + live reason updates, exclusive owner-tracked resource claims; UI-thread contract documented). MainWindow: left INSTRUMENTS rail (7 entries, live status dot + idle/open/busy·reason text) and SINGLE-INSTANCE windows (rail click or menu focuses the open window instead of spawning duplicates). Real arbitration today: ONE capture recording at a time — a second Record is refused naming the owner; scope windows report acquiring/idle live. The FFT Analyzer / Spectrogram / Arb Editor never go busy (synchronous analysis — honest). Phase 7 will claim hardware channels through the same hub. `WorkbenchTests` (+24). Suite: in-app 487/0 without the DLL (SKIPPED line included), 499/0 with; console 509/521.
- [ ] Capture migration scaffold v1→v2 (when v2 exists)

**Acceptance:** user builds a 3-tone + noise signal, previews it, captures 10 s, replays a region — all offline, no device.

## Phase 4 — Oscilloscope (time domain) 🟨 — analog + digital instruments

Two instruments over one capture spine (channel counts fixed in §1a / ChannelCatalog):

**Stage 4.1 — delivered 2026-09-16 (rolling mode, synthetic sources, self-tested):**

- [x] **Analog scope CH1..CH4** (View → Oscilloscope): per-channel enable + declared test source (sine/square/triangle/sawtooth/noise/DC; frequency, amplitude, offset, duty, noise RMS) over one shared time axis (1 / 2.5 / 5 / 10 MS/s); rolling FIFO streaming at tier-bounded point budgets; **live measurements** — samples, Vpp, Vmin, Vmax, mean, RMS, frequency, duty — computed by `Core/Signals/RunningMeasurements` (chunk-continuous, mid-level reference documented as honest metrology, ~25 self-test checks)
- [x] **Digital scope D0..D9** (View → Digital inputs): 10 fixed lanes (D0 on top), **edge-preserving rendering** — only real transition samples become points, vertical edges land exactly on the transition sample, no interpolation, no decimation (dropping digital samples would invent a waveform); per-line PWM source (own frequency + duty per line) plus counter / walking-one / seeded-random test patterns via `Core/Signals/DigitalBusGenerator` (bit-identical to `PwmGenerator` per line — proven by self-test); live lane levels, live bus word (D9..D0), measured edge rate
- [x] New `Charting/Views/DigitalLaneChart` façade (10 XAML-declared series, fixed lane geometry via verified `DoubleRange`, Y labels off — lane names live in the hosting view); config edits while running restart acquisition (like rewiring a probe); achieved throughput + FPS always on the status line (budgets are transparent, never silently slowed)

**Remaining (stage 4.3+):**

- [x] **Stage 4.3a delivered (2026-09-17, R40): advanced analog triggers — pulse-width / window / runt (PicoScope trigger-library pattern).** `Core/Signals/AdvancedTrigger` — STATEFUL stream triggers (`IStreamTrigger.Feed(index, sample)`): chunk-invariant by construction (no boundary special cases). PulseWidthTrigger (fires on a qualifying edge when the JUST-ENDED half-pulse meets </>/in-range/out-of-range, seconds at fs; unknown width never fires), WindowTrigger (inclusive band enter/exit), RuntTrigger (positive: rose above lower, never above upper, fell back — fires at the fall; negative mirror; full-height and fast edges never fire; an unobserved entry never fires — the next runt does), EdgeStreamTrigger (edge semantics for the shared path). `TriggeredAcquisition.CaptureMultiAdvanced` — the proven CaptureMulti structure driving any IStreamTrigger (trigger.Reset() at start = honest re-arm). Oscilloscope UI: Trigger type combo (Edge/Pulse width/Window/Runt) + per-type controls; live and .enfcap-alignment paths share the exact semantics; classic Edge keeps the proven 4.2 code path untouched. `AdvancedTriggerTests` (+18, every expectation Python-mirror-verified first — the mirror caught two author expectation errors before any code shipped). Suite: in-app 505/0 without the DLL (SKIPPED line included), 517/0 with; console 527/539. Hands-on R40: 504/1 — count exact; the FAIL was a TEST-EXPECTATION bug, not code: the negative-runt vector's expected fire index (8) was never mirror-verified (the mirror script died on an earlier assert before reaching it). The shallow dip at 2..4 IS the negative runt -> fires at the rise-back (5); the deep dip at 7..9 (-0.2 = below lower) is a full pulse and correctly never fires. R41: expectation corrected + a re-arm check added (two shallow dips around a full dip -> fires 2 and 6). After R41: 506/0 / 518/0 (+1).
- [x] **Stage 4.3b delivered (2026-09-17, R42): digital-side triggering — lane edge + bus pattern (word/mask).** `Core/Signals/DigitalTrigger` — `IWordStreamTrigger` (stateful over the 10-bit word stream): `DigitalEdgeTrigger` (lane bit 0→1 / 1→0 / both; first sample has no previous → no fire) and `BusPatternTrigger` (masked compare (word & mask) vs (value & mask), Equal/NotEqual; fires when the comparison BECOMES true — consecutive matches fire once; a first-sample match never fires, the same unobserved-entry honesty rule as RuntTrigger; value/mask restricted to the 10-bit bus). `TriggeredWordAcquisition.Capture` — the proven window-cut structure typed for words (bounded pre-ring, honest tail, honest short post, chunk-invariant by construction). Digital Inputs UI: Trigger row (None = rolling / Lane edge with D0..D9 + edge / Bus pattern with hex value + mask + =/!=); triggered mode = background re-arm loop showing the window around the fire with the trigger word readout; UI parsed ONCE on the UI thread, the loop builds triggers from fields only (no WPF access off-thread). `DigitalTriggerTests` (+17, every vector Python-mirror-verified to completion). Suite: in-app 523/0 without the DLL (SKIPPED line included), 535/0 with; console 545/557. Hands-on R42: the Digital Inputs window crashed at open — XAML structural bug (two StackPanels directly inside the BUS SOURCE GroupBox, which as a ContentControl accepts ONE child). R43: both rows wrapped in one vertical StackPanel (header now “BUS SOURCE & TRIGGER”); NEW permanent static check “XAML single-child content controls” (17 checks total) so this error class can never ship again; scanner confirmed it was the only violation in the codebase. Hands-on R43: self-test 521/2 — both FAILs were COUNT-only test bugs (the code was exactly right: fires 2,6,..,38 and 4,8,..,36); the author had copied TRUNCATED mirror prints ([:6]/[:3]) as total counts. R44: counts corrected (10 and 9, descriptions fixed) + an explicit consecutive-match check ({0,2,3,2,2,1,2} → fires 1, 3, 6). Second hands-on finding: Digital Inputs triggered mode FROZ the window — the ported TriggerLoop was missing the analog loop's 40 ms re-arm pacing and spun, flooding the UI thread with renders. R44: Sleep(40) re-arm pacing added (same constant as the analog scope). After R44: in-app 524/0 / 536/0 (+1). Hands-on R44: the Digital Inputs walkthrough itself PASSED (window responsive, lane-edge + pattern triggers working — 4.3b behaviour accepted), but the self-test HUNG after digital check 17/18: the no-trigger test had called Capture on an INFINITE source (quiet bus: all lines disabled -> every word 0, never exhausts, D0 never rises) with a NULL cancel -> the capture loop can never exit (test bug, not product — the app always passes the Stop-backed cancel). The analog no-trigger twin terminated because it used a FINITE source (non-looping ArbitrarySignal). R45: the digital no-trigger test rewritten as the CANCELLATION twin (stop after 8 chunks -> honest tail of 12 real zero words, Triggered=false, cancelCalls=9) — mirroring the analog suite's “cancellation honoured (honest tail)”. Suite after R45: in-app 524/0 / 536/0 (counts unchanged).
- [ ] Display modes: persistence with heat colouring; XY mode
- [ ] Measurements: rise/fall time; **DeepMeasure-style per-cycle stats over the whole capture** (PicoScope differentiator, feasible on deep memory)
- [x] **Stage 4.4 delivered (2026-09-17, R46): cursors/rulers — A/B vertical (time) + C/D horizontal (voltage), draggable, tracking + delta readouts.** `Core/Signals/CursorMath` — the readout math, self-tested like every Core behaviour: `ValueAt` (O(1) linear interpolation on the uniform drawn grid x0+i·dx; DSO-style tracking readout; inclusive endpoints; honest null before-first/after-last/empty/single-sample-miss), `DeltaSeconds` (|B−A|, order-independent), `DeltaFrequencyHz` (1/Δt, null when coincident), `DeltaVolts` (|D−C|). Charting façade: `SetCursors` (dashed amber A/B + violet C/D lines, `IsEditable` + `DragDirections` X-only/Y-only, labels pinned top/left that follow their lines), `GetCursorPositions`, `CursorMoved` event (X1Property/Y1Property DP watchers), `TryGetDrawnPoints` (readback of the actually-drawn trace: decimated static view or rolling FIFO — defensively try/catch'd so a readback surprise reads “—”, never crashes a drag). API verified against the shipped v8 XML docs (HorizontalLineAnnotation, XyDirection, AnnotationCoordinateMode.RelativeX). Oscilloscope UI: two checkboxes + Consolas readout line (Δt · 1/Δt · per-enabled-channel V@A/V@B · ΔV C/D); readout refreshes on drag, on every rolling tick, and on every triggered/file window. `CursorMathTests` +15 (mirror run to completion, full outputs quoted). Suite: in-app 539/0 without the DLL (SKIPPED line included), 551/0 with; console 561/573. Waveform annotations/bookmarks (point/region with .enfcap round-trip) were already delivered in stage 3.8. Hands-on R46: C/D (voltage) fine; A/B (time) drifted OFF-SCREEN in rolling mode — the X axis there is ABSOLUTE time since Run, so the fixed ±1 ms default positions were left far behind within seconds (the cursor had to be hunted with ZoomExtents). R47 (DSO rolling-cursor behaviour): A/B now RIDE the live edge at a fixed offset behind the newest sample; on enable they are born inside the current view (40%/60% of the visible X span, façade TryGetVisibleXRange); user drags suspend the slide for 800 ms and re-anchor the offsets at the release point; a cursor left outside the drawn window snaps back into view (offsets clamped to the window span). Triggered/file modes unchanged (fixed windows — cursors stay put).
- [ ] Digital scope: edge/pattern trigger, per-line names, protocol-decode hooks (feeds the later protocol decoders)
- [ ] Deep memory strategy beyond window caps: streaming capture to disk; visible-range loading for >2 M-sample windows
- [ ] Serial console tap as a live source (live ASCII/hex → numeric channel parse)
- [ ] Export CSV/JSON; reference-waveform overlay

**Stage 4.2 — delivered 2026-09-16 (trigger + timebase + vertical + replay):**

- [x] **Trigger engine (edge)**: `Core/Signals/EdgeTrigger` (pure per-sample-pair crossing rule) + `TriggeredAcquisition.CaptureMulti` — streams all channels in lockstep, cuts one window [T−pre, T+post) per channel out of the REAL stream, aligned on absolute sample indices; bounded pre-trigger rings (memory never grows while waiting); honest no-trigger tails; chunk-invariant (proven at chunk=1); ~22 self-test checks
- [x] **Triggered mode UI**: Run (continuous re-arm) + Single; trigger channel/edge/level; window from s/div (10 divisions, trigger centred, 256..2 M samples)
- [x] **Manual timebase**: s/div (1 µs .. 1 s, 1-2-5 sequence); fixed X window in triggered/replay views
- [x] **Manual vertical**: V/div (1 mV .. 5 V) + position per channel on an 8-division graticule (y = (raw − position)/Vdiv); applies LIVE in every mode; "Auto-scale Y" fallback
- [x] **.enfcap replay into the scope**: Open capture → trigger-aligned window (Triggered mode) or full decimated view; measurements from the real file samples
- [x] `SimpleLineChart`: SetLineData with time origin (trigger-centred X), SetXRange/SetYRange, per-axis auto-range

**Acceptance:** 1 MHz synthetic sine displays correctly with measurements ✅ (stage 1 — default CH1); 10 M-point capture scrolls smoothly on Balanced tier (stage 4.2 with deep memory); benchmarks recorded.

## Phase 5 — FFT / Spectrum Editor / STFT (FFTA integration) 🟨 — the flagship

**Goal:** the flagship — analysis *and* editing. Capabilities are bounded by the FFTA library's API surface (see `libs/FFT_lib` docs).

**ENF scope directive (R21, 2026-09-16):** the product's computations run ON THE HARDWARE (H7 + FFTA); the app receives data via the transport protocols. The host-side engine exists to SIMULATE test data based on the FFT library and to have the UI hardened before the protocol stage — it is not the compute path. Keep FFTA alignment; do not over-invest in host-side analysis perfectionism.

**Stage 5.1 — delivered 2026-09-16, ACCEPTED same day (R20) — host spectrum engine + analyzer view, FFTA-aligned:**

- [x] **Host engine (the C# mirror for UI-critical paths, per the decision gate):** `Core/Fft/FftEngine` (iterative radix-2, double, power-of-two, unscaled-forward/1-N-inverse FFTA conventions), `WindowFunctions` (Rect/Hann/Hamming/Blackman-Harris/Flat-Top, periodic forms, coherent-gain compensation; the flat-top's 5th coefficient sign verified numerically — the naive alternating-sign form costs +0.9 dB scalloping), `SpectrumAnalyzer` (single-sided CG-compensated amplitude spectrum, peak detection, harmonics 2..8 + THD, median noise floor, DC/RMS on raw samples — every number traces to real samples)
- [x] **Analyzer view** (View → FFT Analyzer): demo source (1 kHz + 2% H2 + 5% H3 + noise) or .enfcap capture; window/block-N selection; dB spectrum on 0..fs/2; measurements panel with honest-metrology notes
- [x] `FftTests` self-test section (+33 checks, suite 315 — console-verified on ENF's machine): round-trip identity, exact coherent-bin amplitudes, two-tone independence, window CGs, flat-top <1% off-bin accuracy vs rect −4 dB scalloping, square-wave THD = analytic value, DC/RMS/Nyquist handling, validation — **all expectations verified by an independent Python mirror before the tests were written**
- [x] **Hands-on verification (R20, 2026-09-16):** self-test 315/0 on the real machine; demo analyzed under Hann + Flat-Top; an independent bit-exact Python mirror (System.Random + Box-Muller replicated) reproduces every displayed digit of ENF's screenshots. Both deviations from the quoted expectations documented in SESSION_LOG 3.16 — Flat-Top THD 5.222 % vs analytic 5.385 % (harmonics measured at h×bin(f0): the 3 kHz tone sits exactly on bin 4096 but is read at 3×1365 = 4095; 1-bin flat-top response 0.966) and Flat-Top floor −97.3 dB (ENBW +4.0 dB + ~0.6 dB skirt-driven median shift). No bugs. .enfcap open confirmed working by ENF; stage 5.1 ACCEPTED with the go-ahead for 5.2.


**Remaining (stages 5.2+):**

- [x] **Stage 5.2 delivered 2026-09-16, ACCEPTED 2026-09-17 (R25) — the spectrum EDITOR, the differentiator.** `SpectrumMask` (C# mirror of `ffta_mask.c`: low/high/band-pass/band-stop/notch with shaped transitions, the high-pass DC rule, delete/extract bin windows), `SpectrumEditor` (FFTA-aligned bin amplitude gain + phase rotation, bounded snapshot undo/redo, one-sided-real IFFT round-trip with conjugate reconstruction and the imaginary-residue honesty metric), `SpectrumAnalyzer.MeasureFromSpectrum` (re-measure an edited spectrum without re-windowing), FFT Analyzer UI: mask panel, bin editor, undo/redo/reset, dual charts (spectrum + IFFT waveform, edited/original overlay), honest edit-diff readout. +45 self-test checks (suite 360; R22 corrected one expectation, R23 added window-compensation checks and fixed the waveform display domain — cyan = analyzed signal, orange = window-compensated edited reconstruction). Speaker audition deferred under the no-sound-card-output constraint; click-to-pick bin editing is a later façade extension (numeric entry now).
- [x] **Stage 5.3 delivered (2026-09-17, R26): the FFTA native bridge (F32 reference path).** `build-ffta-dll.bat` (MSVC x64 one-command build) + `glue/ffta_csharp_glue.c` (flat blittable API) + `Core/Fft/FftaNative.cs` (probe / FftaSession / ApplyMask; absent DLL = honest SKIP) + `FftaNativeTests` (11 checks: spectrum/amps/A1/F0/THD/IFFT-round-trip/mask agreement vs the C# engine, tolerances MEASURED in the sandbox against the gcc-built reference backend — agreement at the float32 rounding level, ~1e-5 of peak). Verified in-sandbox: the whole FFTA library builds clean with gcc -Wall (portable reference backend), the golden-vector harness reproduces the C# mirror's numbers (two-tone THD 42.857 % exact; demo A1 0.9304; FlatTop-with-FFTA-coefficients 1.1e-6).
- [ ] FFTA native, remaining: Q15/Q31 fixed-point verification against F32; CMSIS-DSP accelerated backend build; stage profiler measurements; optional "use native engine" toggle in the analyzer UI
- [x] **Stage 5.4 delivered (2026-09-17, R30; hands-on R32 — all readout values match the mirror): STFT spectrogram.** `Core/Fft/StftAnalyzer` (FFTA scheduler framing, app-wide amplitude convention, −240 dB floor), `Charting/Views/SimpleHeatmapChart` façade (v8 heatmap API verified against shipped DLL metadata), `App/Views/SpectrogramWindow` (demo chirp via SweepGenerator or .enfcap; window/N/hop/floor controls; time × frequency heatmap), `FftStftTests` (+12, mirror-verified: every-frame two-tone exactness, chirp peak walk). Remaining for later: waterfall streaming mode (live rows), draggable window markers (REW pattern), colormap legend control.
- [ ] STFT extras (later): live waterfall streaming from a running source; draggable window markers with live preview; HeatmapColorMap legend control
- [x] **Stage 5.5 delivered (2026-09-17, R33): export — CSV + JSON, culture-invariant, round-trippable.** `Core/Fft/SpectrumExport` (strings-only, no IO): spectrum CSV `bin,frequency_hz,amplitude,db` (N/2+1 rows, the CG-compensated PEAK numbers the UI shows); spectrum JSON `enf-fft-spectrum` v1 (source kind/name, analysis settings, measurements f0/A1/THD/floor/DC/RMS, harmonics H2..H8, notes, parallel frequency/amplitude/dB arrays); spectrogram CSV matrix (`time_s` + bin-frequency columns, one dB row per frame); spectrogram JSON `enf-fft-stft` v1 (settings + shape + strongest cell; the matrix belongs in the companion CSV). All numbers use the invariant round-trippable "R" format; JSON strings escaped; CRLF; UTC timestamp. Export buttons in FFT Analyzer (exports the CURRENT spectrum — edited state included) and STFT Spectrogram. `FftExportTests` (+18): CSV shape/header/bin-100 row, JSON metadata/measurements/arrays/harmonics round-trip via the app's own `Json` stack (boxed-int `Convert` discipline), edited-spectrum export after a notch (A1 < 0.1), STFT CSV matrix shape + cell exactness, STFT JSON metadata. Suite: 396 in-app checks without the DLL (incl. the native SKIPPED line), 408 with (console runner: 418/430 incl. the 22 licensing/loopback integration checks). Annotated project files (full editor state) remain a later increment.
- [ ] DEPRIORITIZED per the R21 directive (revisit when computed from device data, or on ENF request): sub-bin peak interpolation; THD+N/SFDR/SNR; log-freq axis + linear scaling; averaging modes (REW taxonomy); DC/detrend/normalize pre-processing — the hardware computes, the app displays

**Acceptance:** known synthetic signals produce analytically correct spectra (test vectors: single tone at bin centre → exact amplitude; twin tones → resolvable per window choice); edited spectrum round-trips through IFFT with documented error bounds; user performs a notch-filter edit end-to-end.

## Phase 6 — Logic Analyzer + decoders 🔲 — HELD: starts only after every remaining Phase 3–5 item is complete (ENF directive, R34)

- [ ] Digital channel capture (from synthetic pattern sources first — protocol-independent)
- [ ] UART/I²C/SPI decoders (inline + tabular dual view — Saleae pattern); timing markers
- [ ] Pattern trigger; measurements between edges
- [ ] Extension point design for future decoder plugins (Saleae HLA model as reference)

## Phase 7 — Hardware transports (serial framing → Ethernet) 🔲 **DESIGNED LAST — by explicit ENF decision**

**Precondition:** Phases 3–6 fully verified on synthetic/file data. Only then is the receive protocol designed.

- [ ] Requirements from measured reality: what rate does the H7 ADC actually produce? What did our benchmarks show we can sustain per tier?
- [ ] Serial/USB binary framing protocol (length-prefixed, checksummed, resync-capable) — replaces raw console stream for scope data
- [ ] Ethernet transport (`ITransport` over TCP/UDP, lwIP reference already in `libs/FFT_lib/platform/`); target ≥ 1 MS/s sustained
- [ ] H7 device roles: DAC arbitrary-waveform playback (from Signal Lab exports) + ADC streaming capture; board-side FFT via FFTA with result streaming
- [ ] Loopback/flood/stability soak tests; unplug/recovery; exactly-once close events (console patterns reused)
- [ ] Win32 overlapped-I/O serial if System.IO.Ports bottlenecks

## Phase 8 — Licensing activation & productization 🔲 (decisions pending ENF)

- [ ] Activation model choice: offline signed file / online / hybrid (online activate → cached lease)
- [ ] Ed25519/RSA signatures, machine binding, grace periods; activation + licence-management UI; trial mode
- [ ] Release hardening: `license.dev_unlock_all` → **false**, dev banner removed, installer (Inno Setup), code signing, crash reporting policy
- [ ] Pricing references from the competitor scan (Free core + Pro upgrade — REW-like; attack per-feature pricing of scope vendors)

---

## Cross-cutting backlog

- [ ] CI (build + tests) on GitHub Actions `windows-latest`
- [ ] Installer + semantic versioning; crash/telemetry policy (industrial privacy)
- [ ] Localization framework (English/Persian) — decide before Phase 4 UI strings multiply
- [ ] Keyboard-first operation map (industrial users expect shortcuts)

## Change log (roadmap revisions)

- **2026-09-17 (S3.27 / R30):** ENF built Enf.Ffta.dll on Windows (22/22 units clean after the R28 QPC portability patch; deploy gap fixed in R29 — the console test exe needed its own DLL copy). Stage 5.3 closed by directive; stage 5.4 delivered: the STFT spectrogram — FFTA-aligned framing engine, heatmap chart façade (SciChart v8 API verified from shipped metadata), spectrogram window (demo chirp / .enfcap), +12 mirror-verified checks (suite 372 without the DLL, 382 with).
- **2026-09-17 (S3.23 / R26):** stage 5.2 ACCEPTED (R25); stage 5.3 delivered — the FFTA native bridge: one-command MSVC DLL build, flat C# glue, availability-probed P/Invoke layer, and a bit-exactness self-test section whose tolerances were measured (not invented) via a sandbox gcc build + golden vectors of the real library. Suite 360 + 11 native checks (SKIPPED line when the DLL is absent).
- **2026-09-17 (S3.21 / R24):** "still the same / Y axis missing or tiny" — ENF uploaded the screenshot to the branch (165fc7e); pixel + OCR forensics on it CONFIRMED the charts collapsed to ~85/~65 px inside correctly-sized rows. Root cause: the theme GroupBox template hosted content in a StackPanel (infinite-height measure) — fixed in both themes (Grid Auto/*). Also shipped in R23c: bounded measurements panel, chart MinHeights, 1280x900 window, permanent BuildInfo tag (self-test header/title/hint), always-on axes diagnostics line; unmodified-state DC/RMS restored to raw-block 5.1 readings (RMS 0.7081, not the windowed 0.4336).
- **2026-09-17 (S3.20 / R23):** the persisted "traces too small" was the WAVEFORM chart showing the windowed IFFT frame (Hann tapers it to zero at the edges — not fixable by axis ranging). Delivered the display-domain fix: `WindowFunctions.Compensate` (exact window inversion inside a guard, 0 outside; mirror-verified to 2.4e-15), waveform = raw analyzed signal (cyan) + compensated edited reconstruction (orange, only when modified), per-line `ClearLine` façade primitive, spectrum Y hugging the data (20..160 dB bounded; demo ≈ [-107.9, +5.4]). Suite 360.
- **2026-09-16 (S3.19 / R22):** 5.2 hands-on: 357/1 — the FAIL was a mis-written test expectation (width-2 window around bin 5 covers 3..7, not just 3; code is FFTA-exact), corrected. Traces-squashed complaint root-caused to the spectrum Y auto-range stretching to the -240 dB floor on zeroed bins (and sub-floor tiny bins on clean captures); Db now clamped at the documented floor and the analyzer pins a bounded 40..160 dB Y window (demo view ≈ -132..+5.4). Suite truth recorded: 42 editor checks / 357 total.
- **2026-09-16 (S3.18 / R21):** first 5.2 build error fixed (CS0120: `SelectedShape` was static while reading `ShapeCombo` — now instance; full static-vs-instance sweep clean). ENF scope directive recorded: computations belong to the hardware (H7 + FFTA); the host FFT is the FFTA-based simulator preparing the protocol stage — host-side analysis extras (sub-bin interpolation, THD+N/SNR/SFDR, log axis, averaging) deprioritized, native-FFTA bridge and protocol prep re-framed accordingly.
- **2026-09-16 (S3.17 / Phase 5.2):** stage 5.1 ACCEPTED (315/0 hands-on, every digit reproduced bit-exact by the mirror; .enfcap open confirmed). Delivered stage 5.2, the spectrum EDITOR: FFTA-transcribed mask library, one-sided editing domain with bounded undo/redo, one-sided-real IFFT round-trip, re-measurement of edited spectra, dual-chart UI with edit diff. +38 checks (suite 353); all expectations verified by the Python mirror first. (Sandbox workspace was recycled mid-session and recovered from the pushed branch — zero loss.)
- **2026-09-16 (S3.16 / R20):** Stage 5.1 hands-on round on the real machine: self-test 315/0 (FFT section 33/33), FFT Analyzer verified under Hann + Flat-Top. Bit-exact mirror reproduction of every displayed digit; both deviations from the quoted expectations (Flat-Top THD 5.222 %, floor −97.3 dB) explained as honest quantized metrology — no bugs. Sub-bin interpolation (5.2+) recorded as the fix for harmonic-bin quantization.
- **2026-09-16 (S3.15 / Phase 5.1):** Phase 4.2 accepted (app builds + hands-on green after the round-19 recovery). Phase 5 opened: FFTA-aligned host spectrum engine (FftEngine radix-2 + WindowFunctions with the numerically-verified flat-top coefficients + SpectrumAnalyzer with CG-compensated single-sided amplitudes, harmonics/THD, median noise floor, raw DC/RMS), FFT Analyzer view (demo source / .enfcap, window + block selection, dB spectrum, honest-metrology measurements), FftTests (+27 checks, ≈310 total; every expectation pre-verified by an independent Python mirror).
- **2026-09-16 (S3.13 / Phase 4.2):** suite fully green on ENF's machine (260/0). Delivered stage 4.2: edge-trigger engine (EdgeTrigger + TriggeredAcquisition — lockstep multi-channel windows, bounded pre-trigger rings, chunk-invariant), Triggered/Single modes, manual s/div + V/div + position on an 8×10 graticule, .enfcap replay into the scope, SimpleLineChart time-origin/range APIs; +23 self-test checks (~283 total); trigger math verified by full Python simulation before the build round.
- **2026-09-16 (S3.12 / run round 18):** last self-test failure root-caused to a REAL data-integrity bug: JavaScriptSerializer returns fractional JSON numbers as `decimal`, models read `double` → fractions silently became fallbacks (sweep period 0.2 → 0; tone amplitudes/AM depth/FM deviation/fractional arb samples zeroed on load). Fixed at the source: `Json.Read` normalizes the whole tree (decimals→doubles); decimal branches in `Dicts`/recipe tables as defense-in-depth; fractional round-trip regression tests added.
- **2026-09-16 (S3.11 / run round 17):** first full self-test run on a real machine: fixed a REAL .enfcap bug (Load read the header length one byte late — magic is 7 bytes, offsets hardcoded 8/12; Save was always correct so old files stay valid), per-case test isolation (one crash no longer hides sections), EnumCoercion numeric fallthrough (Coerce(7)→Seven), public minimum-floor constants, and 9 stale Phase-1 test expectations rewritten against the hardened contracts.
- **2026-09-16 (S3.10 / Phase 4.1):** licence VERIFIED fixed by ENF; delivered stage 4.1 — analog scope CH1..CH4 (rolling mode, live measurements via RunningMeasurements) + digital scope D0..D9 (DigitalLaneChart, edge-preserving lanes, DigitalBusGenerator: per-line PWM bit-identical to PwmGenerator, counter/walking/random); +~25 self-test checks; static suite now enforces the App-never-touches-SciChart boundary (15 checks).
- **2026-09-16 (S3.9 / run round 16):** licence solved by forensics: the ORIGINAL RuntimeLicense.txt was authentic all along (KeyCode = machine-generated witness agrees at the two disputed positions; every embedded copy so far was slipped). Restored the file, embedded it byte-exact via code generation, added file-based key override (no rebuild to swap), Tools → SciChart licence diagnostics window, and committed `tools/static_checks.py` (the static suite — previously lost in the sandbox re-clone).
- **2026-09-16 (S3.2):** Signal Lab UI v1 + SimpleLineChart façade + CaptureRecorder; sandbox workspace was re-cloned mid-session (fresh clone at adb46fd) — recovered from origin (nothing lost: everything was pushed); XML-comment `--` trap found by the static suite and added to its checks.
- **2026-09-16 (S3.1):** ENF fixed the instrument architecture (4 analog in / 10 digital in / 10 digital out; analog+digital scope, FFT, create+analyze signal); delivered: ChannelCatalog, PwmGenerator, PatternGenerator, SignalRecipe/SignalFactory (standardized Create-Signal), FftaCapabilities catalogue, in-app Test button (core suite moved into Core/SelfTest).
- **2026-09-16 (S3.0):** Phase 2 accepted by ENF (demo green) → Phase 3 started: ISampleSource + 4 source classes + CaptureBuffer + .enfcap v1 + 25 tests. Docs: ARCHITECTURE §9 (signal & capture spine spec).
- **2026-09-16 (S2.6–2.10):** build rounds 5–9 (VS stale state, torn sln → sync-workspace.bat; SDK xmlns .co.uk; ChartModifier singular; CompositionTarget/FifoCapacity C# fixes) — all closed, demo green.
- **2026-09-16 (S2.6):** build round 5 = VS stale-state after pull (clean-reload procedure documented in SESSION_LOG 2.6); ScopeDemoWindow moved into OcsFFT.Charting — single SciChart boundary; App has no direct SciChart compile references.
- **2026-09-16 (S2.5):** Phase 2 charting foundation delivered (Charting project, SignalGenerator, Scope demo + benchmark UI); S1.6 dialog-theming root fix; csproj files brought under the BOM policy.
- **2026-09-16 (S1.5/2):** restructured to test-data-first order — Signal Lab (Phase 3) inserted before Oscilloscope; transports moved to Phase 7 (last) per ENF decision; performance-profile engine + competitor scan recorded as Phase 2 deliverables; vision table + non-negotiable rules formalized.
- **2026-09-15 (S1):** original phased roadmap.
