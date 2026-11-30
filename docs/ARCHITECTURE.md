# ENF OcsFFT — Architecture

> **Current Architecture Banner (2026-11):** The narrative sections below document the original Phase 1–5.5 design (`net472` + SciChart SDK v8). In the current repository:
> - **Target runtime:** `.NET 10` (`net10.0-windows` for `OcsFFT.Charting.Native`, `OcsFFT.Charting`, and `OcsFFT.App`; `net10.0` for `OcsFFT.Core`, `OcsFFT.Transport`, `OcsFFT.Licensing`, and `OcsFFT.Core.Tests`).
> - **Charting stack:** 100% first-party native WPF + `WriteableBitmap` (`OcsFFT.Charting.Native` including `NativeRenderPolicy.MaxFps`, `OcsFFT.Charting` views, and `OcsFFT.App/Controls/NativeScopeChart` / `NativeFftChart` / `NativeScopeHeatmap` / `NativeHeatmapPlot`). `SciChart` and `SimpleLineChart` / `SimpleHeatmapChart` wrappers have been completely removed.
> - **Acquisition stack:** Unified `PlanarLiveSession` + `PlanarAcquisitionStore` + `PlanarChannelStreamSource` (`EnfDevice` / `ENF-CTL` / `ENF-STREAM`); legacy `DeviceStreamSource` / `StreamPump` and experimental `ENF2` paths have been removed.
> - **Live structure:** See [`docs/project_graph/`](project_graph/) for generated counts and dependencies.

> **خلاصه (فارسی):** سند معماری پروژه به همراه تصمیمات ثبت‌شده (ADR). لایه‌ها، مدل تریدینگ، طراحی لایسنسینگ و مسیر ارتقای کارایی را توضیح می‌دهد (متن تاریخی فازهای اولیه برای سابقه حفظ شده و وضعیت فعلی `.NET 10` و موتور چارت بومی در بنر بالا خلاصه شده است).

**Last updated:** 2026-09-16 (Session 1; status banner updated 2026-11)

---

## 1. Stack (Historical Session 1 Baseline -> Current `.NET 10` Native)

| Layer | Technology (Current Repo) |
| --- | --- |
| UI | WPF on **.NET 10** (`net10.0-windows`, SDK-style projects) |
| Charting | **100% Native ENF WPF / `WriteableBitmap` Engine** (`OcsFFT.Charting.Native` + `OcsFFT.Charting` + `NativeScopeChart` / `NativeFftChart`; SciChart completely removed) |
| FFT math | **ENF FFTA C library** (`libs/FFT_lib`) — CMSIS-DSP backend + reference backend, host-usable |
| I/O | `System.IO.Ports` (serial/USB) behind `ITransport` + STM32 UDP `ENF-STREAM` |
| Persistence | JSON (`config.json`) via zero-dep `OcsFFT.Core.Json` serializer |

## 2. Solution layout

```
OcsFFT_Solution/
├── src/
│   ├── OcsFFT.Core/        models, codec, buffers, renderer, config, logging  (NO WPF, NO hardware)
│   ├── OcsFFT.Transport/   ITransport, SerialPortTransport, Loopback, ports    (hardware boundary)
│   ├── OcsFFT.Licensing/   editions, feature gates, providers                  (commercial base)
│   └── OcsFFT.App/         WPF shell, worker thread, frame-tick service, views, dialogs, themes
└── tests/
    └── OcsFFT.Core.Tests/  console test runner (no test framework dependency)
```

Dependency rule (mirrors the Python original): `Core` depends on nothing.
`Transport` and `Licensing` depend on `Core`. `App` depends on all three.
Never the reverse. That is why the entire business logic runs in the test
runner without a window or a COM port.

## 3. Threading model

```
┌──────────────────────────── UI thread ─────────────────────────────┐
│ MainWindow ── SerialService ── DispatcherTimer (33 ms) ── drain ─┐ │
│                                   │                              ▼ │
│                                   │                        TerminalBuffer
└───────────────────────────────────┼────────────────────────────────┘
                                    │ thread-safe structures
┌───────────────────────────────────┼────────────────────────────────┐
│  SerialWorker (dedicated thread)  │                                │
│    while (!stop):                 │                                │
│      drainOneTx()                 │  ConcurrentQueue<WorkerEvent>  │
│      read → RxAggregator.Push     │  lock-guarded Queue<byte[]> tx │
└───────────────────────────────────┴────────────────────────────────┘
```

Key decisions (inherited from the proven Python design):

- **A blocking-free poll-then-read loop.** The worker checks
  `BytesAvailable` (cheap driver query) and reads only what is there; when
  idle it sleeps 2 ms. No `TimeoutException` churn, ≤ 2 ms added latency.
- **`RxAggregator` between the threads.** One frame's data is handed to the
  UI per 33 ms tick (capped at 512 KiB/frame). A 2 Mbaud firehose costs the
  UI ~30 updates a second instead of thousands.
- **Bounded everything.** RX accumulator ceiling (16 MiB) drops the *oldest*
  bytes and *counts* them; the terminal buffer honours the user's 1–50 MiB
  byte budget the same way; the TX queue is capped at 2048 frames and tells
  the sender to back off. Bounded memory beats a graceful death.
- **Signals, not shared state.** The UI sees `ChunksAppended`,
  `StateChanged`, `ErrorRaised`, `StatsChanged` — events drained on the same
  tick as data, so there is no re-entrancy hazard.
- **Exactly one `Closed` event.** An `Interlocked` flag decides whether the
  thread (fault) or `Stop()` (user) ends the session.
- **The display adapts; the capture never does.** `TerminalBuffer` is the
  source of truth; the RichTextBox keeps at most 4000 paragraphs; full
  re-renders are bounded to the newest 2 MiB.

## 4. Transport abstraction

`ITransport` is the seam for the product's bandwidth story:

- **Phase 1** — `SerialPortTransport` (USB CDC / RS-232 adapters). Tuned:
  1 MiB driver read buffer, generous write buffer, null/parity bytes
  preserved for binary protocols.
- **Phase 6** — `EthernetTransport` (TCP/UDP + binary framing) targeting
  ≥ 1 MS/s sustained for the oscilloscope; plus, if profiling demands, a
  Win32 overlapped-I/O serial transport. Both slot in behind the same
  interface; nothing above the transport layer changes.

Throughput note: `System.IO.Ports` comfortably sustains ~1 MB/s; above that
the plan is the Ethernet path or the overlapped-I/O transport, not tuning
the managed wrapper.

## 5. Licensing architecture

**Requirement (from the project brief):** the product must be built as a
commercial Free/Pro-tiered application from day one, but the activation
model (online / offline / hybrid) is not yet decided — so the *foundation*
must be model-agnostic.

### Design

```
FeatureId (catalogue)          Edition (Free / Pro / Enterprise)
        └────────────┐  ┌──────────────┘
                     ▼  ▼
              EditionFeatures (edition → feature set)
                     │
   LicenseInfo ◄─────┤
   (edition, expiry, customer, source)
        │            │
ILicenseProvider      ▼
(dev | free-default |   LicenseManager  ───►  IsFeatureEnabled(FeatureId)  ◄── every call site
 file* | server*)          ▲                                   in the product
                           │
              license.dev_unlock_all (config, dev master-switch)
```

- **One API.** Feature code asks `LicenseManager.IsFeatureEnabled(FeatureId.X)`
  and nothing else. No UI compares editions, so tiers can be reshaped without
  touching feature code. Free-tier numeric limits (button count, concurrent
  auto-repeats, profile count) live in `FreeLimits` next to the gates.
- **Swappable provider.** `ILicenseProvider.Load()` returns a `LicenseInfo`.
  Today: `DevLicenseProvider` (Pro, development) and `FreeDefaultProvider`.
  Planned (Phase 7): `FileLicenseProvider` (signed offline `.lic`),
  `OnlineLicenseProvider` (activation server), hybrid (online activate →
  cached lease with expiry + grace).
- **Expiry degrades gracefully.** An expired licence evaluates to Free
  everywhere, automatically.
- **Development master-switch.** `license.dev_unlock_all = true` in
  `config.json` (default while under development) unlocks everything locally
  so testing is never blocked. The banner in the UI keeps it visible.
  **Release checklist item:** default must be false and the banner absent in
  public builds.
- Current free/pro split is documented in `Edition.cs` and is explicitly a
  *starting point*: serial console + basic hex tools + basic scope are Free;
  unlimited buttons, multi auto-repeat, exports, FFT/spectrum editor, STFT,
  signal generator, logic analyzer, Ethernet/high-speed = Pro.

### What is intentionally NOT built yet

Signature verification, machine binding, activation UI, server protocol.
The interfaces and data model were sized so these drop in without touching
feature call sites.

## 6. Decision record (ADRs)

- **ADR-1 — .NET Framework 4.7.2 for Phases 1–2.** Matches the existing
  solution and SciChart's net462 build. Re-evaluate .NET 8 when the
  oscilloscope performance work starts (SciChart ships net6 builds; SDK-style
  projects make the migration mechanical).
- **ADR-2 — Zero NuGet in Phase 1.** The product must build on a clean,
  offline industrial machine. JSON via BCL; tests are a console runner.
- **ADR-3 — Licensing gate API before activation model.** Rationale in §5.
- **ADR-4 — `ITransport` for every hardware link.** Rationale in §4.
- **ADR-5 — Thin code-behind UI + fully testable core.** Matches the proven
  Python architecture; MVVM gets introduced with the scope module where
  data-binding genuinely pays off (SciChart MVVM usage).
- **ADR-6 — RichTextBox terminal now, custom renderer later.** Paragraph cap
  + bounded re-render keep it responsive at serial rates. The escalation
  path for extreme rates is a Direct2D-backed text surface.
- **ADR-7 — ASCII-safe C# 7.3.** The codebase deliberately avoids C# 8+
  syntax (net472 default) — keep it that way until ADR-1 is revisited.
- **ADR-8 — Config repairs, never rejects.** Hand-edited or corrupt config
  files are clamped/quarantined, and the app always starts (mirrors the
  Python app's survival guarantees).

## 7. Data locations

- Roaming install: `%APPDATA%\ENF\OcsFFT\` — `config.json` (+`.bak`,
  `quarantine\`, `logs\`)
- Portable mode: `<exe>\portable.marker` present → `<exe>\data\`

## 8. Performance playbook (serial console)

Measured on the Python reference (same architecture): 115200 baud → ~10 %
UI thread; 2 Mbit/s → ~17 %; 8 Mbit/s → ~34 %. The C# port should do at
least as well; acceptance re-measures. If the terminal ever becomes the
bottleneck: (1) lower `MaxBytesPerFrame`, (2) raise paragraph trimming
aggressiveness, (3) ADR-6 escalation.

## 9. Signal & capture spine (Phase 3, Session 3.0)

**ISampleSource contract** (`Core/Signals`): every producer implements
`SampleRateHz`, `SamplesEmitted`, `Generate(count)`, `Reset()`. House rules:
chunk-continuous (any chunking ≡ one-shot), deterministic where the source
allows (seeded RNG, phase accumulators), and honest exhaustion (a finished
non-looping source returns SHORTER arrays — never padded/fabricated data).

Implementations: `SignalGenerator` (tones with WaveShape sine/square/triangle/
sawtooth + Gaussian noise + DC), `SweepGenerator` (periodic phase-continuous
linear/exponential chirp; position kept modulo period so precision cannot
drift), `ArbitrarySignal` (defensively-copied table = arbitrary waveforms AND
file replay), `ModulatedSignal` (AM envelope / FM phase-accumulator, modulator
= any ISampleSource).

**CaptureBuffer**: thread-safe bounded store, `DropOldest` (live view —
newest win, oldest loss COUNTED) or `StopWhenFull` (explicit recordings —
first samples win, `IsFull` reported). Snapshots are immutable copies taken
under the lock.

**`.enfcap` v1 file format** (`Core/Capture/CaptureFile.cs`):

| offset | size | content |
| --- | --- | --- |
| 0 | 7 | ASCII magic `ENFCAP1` (trailing digit = schema version) |
| 7 | 4 | Int32 LE: header JSON byte length |
| 11 | H | UTF-8 JSON header (no BOM) |
| 11+H | 8·N | payload: N doubles, little-endian |

(The magic is SEVEN bytes. Round 17 fixed a real bug where `Load`
hardcoded 8/12 offsets — one byte late for the length field — so every
load failed; `Save` had always written the correct layout, so files
saved by earlier builds remain valid. All offsets are now derived from
`Magic.Length` in code and cannot drift again.)

Header keys: `schema_version` (=1), `sample_rate`, `sample_count`,
`created_utc` (ISO-8601 "o"), `source_type`, `source_params` (verbatim
provenance), `checksum_fn` ("fnv1a64"), `payload_checksum` (16 hex digits —
stored as STRING because ulong exceeds double precision and would silently
corrupt as a JSON number).

Guarantees: payload checksum catches any flipped byte; exact length
validation rejects truncation/trailing junk; atomic save (`.tmp` +
`File.Replace`/`Move`) can never destroy a previous good file; schema
mismatch throws with an explicit migration hook message. Load failures raise
`InvalidDataException` — callers quarantine (ConfigStore pattern).

## 10. Instrument channels, recipes, self-test (Phase 3, Session 3.1)

**Channel model** (`Core/Channels/ChannelCatalog.cs`) — ENF decision
2026-09-16: 4 analog inputs (CH1..CH4), 10 digital inputs (D0..D9,
SPI-class buses + future protocol decoding), 10 digital outputs
(OUT0..OUT9, PWM/pattern generation). Constants live in Core so capture,
UI, licensing and future transport framing share one truth. Bitmask
helpers cover the 10-line buses (`0x3FF`).

**Digital sources** (`Core/Signals/DigitalGenerators.cs`):
`PwmGenerator` — 0/1 train from frequency + duty; the level is a pure
function of the absolute sample index (chunk-glitch-free). 
`PatternGenerator` — 10-bit bus-state playback (uint per step),
defensively copied, looping or honest exhaustion. Not an ISampleSource:
bus samples are words, not doubles — type honesty over contract symmetry.

**Standardized recipes** (`Core/Signals/SignalRecipe.cs`): the
Create-Signal model. Kind (Tones/Sweep/Arbitrary/AM/FM/PWM) + parameters
+ sample rate + seed; JSON round-trip (repair-not-reject), `Validate()`
with plain-language errors, `SignalFactory.Create()` builds the live
source deterministically. Recipes are what the UI edits, what gets saved,
and what regenerates bit-identically later.

**FFTA capability catalogue** (`Core/Fft/FftaCapabilities.cs`): the 25
surveyed capabilities of the user's FFTA C library. The Phase-5 FFT
Analyzer UI is bounded by this catalogue — a missing capability is added
to the library, never faked in the UI.

**In-app self-test** (`Core/SelfTest/`): the core test suite lives in
the library (public `SelfTest.RunAll(Action<string>)` +
`SelfTestResult`); Tools → *Run self-test…* runs it in-app with live
output. The console exe wraps the same suite and appends the
licensing/transport integration tests (those reference assemblies Core
cannot). One suite, two runners — results can never diverge.


### 10.1 Arbitrary waveform editor (stage 3.7, Session 3.31)

Three real paths to one sample table, all feeding the Signal Lab
arbitrary recipe (`SignalLabWindow.LoadArbitraryTable` — "R"-formatted,
round-trippable):

* `Core/Signals/ExpressionEvaluator` — the SAFE math composer (no
  dynamic compile): tokenizer + recursive-descent parser + AST walk.
  Documented semantics (mirror-verified): `^` is right-associative and
  binds tighter than unary minus (`-3^2 = -9`), `%` is the C# remainder
  (`-7%3 = -1`), division follows IEEE (`1/0 = +Inf`), `round` is
  banker's, `sinc` is unnormalized `sin(x)/x` with `sinc(0)=1`.
  Variables `t` (seconds), `n` (index), `fs`; constants `pi`, `e`;
  23 functions (sin…sinc). Every error is a plain-language message with
  the 1-based character position.
* `Core/Signals/PointWave` — anchor points ("index, value" per line,
  `#`-comments) + interpolation: Linear, Step (sample-and-hold from the
  last anchor), Smooth (raised-cosine, C1-continuous). Outside the
  anchors the table HOLDS the boundary value — never invented slopes.
* `Core/Signals/WaveImport` — strict RIFF/WAV (PCM 8/16/24-bit + IEEE
  float 32/64; multichannel takes the first channel and reports the
  count; full-scale normalization −2^(b−1)..2^(b−1) → −1..+1; every
  chunk size, block-align and frame multiple validated) and CSV
  (value-per-line or 0-based contiguous "index,value"; invariant; the
  comma is a COLUMN separator — `"0,5"` is the pair 0→5, never 0.5;
  the tolerated header line is first-cell-not-a-NUMBER — a fractional
  first value is DATA; found by the R34 hands-on, fixed in R35).
* `App/Views/ArbWaveEditorWindow` — numeric-entry UI (the established
  convention; chart dragging stays a later façade extension): fs /
  length / interpolation, point list, expression box, Import WAV…/CSV…,
  Export CSV…, honest preview stats (samples · fs · duration · min ·
  max · RMS) on the SimpleLineChart façade.
* `ArbWaveTests` (+43): precedence/associativity, function zoo,
  banker's rounding, IEEE division, sampled-formula mirror match,
  error reporting with position, point parse/build validation, all
  three interpolations, boundary fill, WAV scales for every bit depth,
  stereo-first-channel, all rejection paths, CSV rules + round-trip.


### 10.2 Signal Lab v2 — presets, annotations, output routing (stage 3.8, Session 3.33)

* `Core/Signals/SignalPresets` — 14 named test-signal presets, each a
  plain editable `SignalRecipe` (two-tone linearity, DTMF, chord,
  sweeps, AM/FM, PWM, seeded noise, the FFT-demo twin, and a damped
  sine whose table is built by the 3.7 expression composer).
  Self-test: every preset validates, factory-builds, generates 256
  samples and is deterministic across rebuilds.
* `Core/Capture/CaptureAnnotations` — the annotation model: points
  (t, label) + regions (start, end, label). `Validate(duration)`
  enforces inside-the-capture times, ordered regions, non-blank
  labels; `ToDict/FromDict` round-trip through the app Json stack AND
  directly (entry containers arrive as object[] from the Json stack
  but List<object> from ToDict — FromDict accepts both; the R36
  hands-on caught the asymmetry, R37 fixed it); malformed ENTRIES are
  skipped on load (metadata never bricks the waveform — the
  corrupt-button-entry precedent).
* `.enfcap` persistence — the OPTIONAL `annotations` header key:
  written only when non-empty; `CaptureFile.Save` REFUSES annotations
  outside the real capture span (data-integrity rule); pre-3.8 files
  load with `Annotations = null`; older builds simply ignore the key.
* Chart façade markers — `SimpleLineChart.SetPointMarkers /
  SetRegionMarkers / ClearMarkers` (VerticalLineAnnotation +
  TextAnnotation; `CoordinateMode.RelativeY` pins labels near the top
  of the viewport regardless of the Y range; frozen brushes; API
  verified against the shipped v8 XML documentation).
* Signal Lab UI — preset combo + "Load preset" (ApplyRecipeToForm is
  the full inverse of BuildRecipe: kind, rate, tone rows, sweep,
  table, carrier/modulator, PWM); ANNOTATIONS panel with list and
  remove/clear; markers drawn only while the preview shows THAT
  capture; the annotation set is bound to its own capture (recorded
  or loaded) and never leaks between them. A finished RECORD is shown
  in the preview immediately (R37) — so annotation markers appear live
  as they are added, not only after save + reopen.
* OUTPUT ROUTING — a null sink today, honestly: "Device output —
  arrives with the Phase 9 transport" is visible but disabled. The
  product computes on the hardware (R21 directive); nothing pretends
  to output before the transport exists.


### 10.3 Workbench shell — instrument rail + Busy arbitration (stage 3.9, Session 3.35)

* `Core/Workbench` — `WorkbenchInstruments` (stable ids + rail order,
  console first), `WorkbenchResources` (shared resources), `WorkbenchHub`
  (busy states + claims), `Workbench.Current` (the app instance; tests
  build their own hub — no shared state in the suite).
* Busy semantics — `SetBusy(id, busy, reason)` fires `BusyChanged` only
  on a real change; a reason update while staying busy IS a change
  (live "recording 45 %" text). Busy requires a reason; unknown
  instrument ids throw (silent typos must not exist). UI-thread
  contract: reporters call from the UI thread (recording completion
  arrives via Dispatcher; scope timers are UI timers).
* Claims — exclusive, owner-tracked: first claim wins, another
  instrument is refused WITH the owner's id, the same owner may
  re-claim (idempotent start), only the owner may release (a
  wrong-owner release is a silent no-op). Today's real resource:
  `capture-recording` (one background recorder at a time — the 200 M
  sample ceiling makes concurrent recorders a genuine hazard). Phase 9
  hardware channels claim through the same hub.
* MainWindow rail — left INSTRUMENTS column: one row per instrument
  with a status dot (bright = busy) and idle/open/busy·reason text.
  Rail clicks and the View menu share `ShowInstrument`: an open
  window is FOCUSED (single-instance semantics — no duplicate
  instruments), a closed one is created once and tracked until its
  Closed event.
* Who reports — Signal Lab: recording claim + busy (released on
  completion AND failure, including after the window closes — the
  completion runs on the shared app dispatcher). Oscilloscope +
  Digital Inputs: acquiring/idle on run/stop/close. FFT Analyzer,
  Spectrogram, Arb Editor: never busy — their analysis is synchronous
  and sub-second; pretending otherwise would be dishonest.
* `WorkbenchTests` (+24): catalogue shape, change-only events, reason
  updates, validation throws, claim exclusivity/refusal/owner release,
  and the full record-lifecycle event sequence (start → live update →
  stop = exactly three events).

## 11. Instrument views — scope (Phase 4, Session 3.10)

**Analog oscilloscope** (`App/Views/OscilloscopeWindow`, chart façade
`Charting/Views/SimpleLineChart`): four front-ends (CH1..CH4) over ONE
shared time axis — a real scope has one timebase, so the window owns a
single sample rate (1 / 2.5 / 5 / 10 MS/s) and every enabled channel
streams at it. Rolling mode = FIFO streaming; point budgets are tier-
bounded (`ScopeMaxPointsPerRender / 10` split across enabled channels)
and the status line always shows the ACHIEVED throughput per channel —
budgets are transparent, never silently slowed. Config edits while
running restart acquisition (probe-rewire semantics: the source is the
probe).

**Live measurements** (`Core/Signals/RunningMeasurements`): samples,
Vpp, Vmin, Vmax, mean, RMS, frequency, duty — computed on the real
sample stream, chunk-continuous. The mid-level reference is
(min+max)/2 of everything seen so far: a pure function of the sample
sequence, so chunking cannot change any decision (exact-equality
self-test). Startup-cycle error is documented in the UI, not hidden.

**Digital scope** (`App/Views/DigitalScopeWindow`, chart façade
`Charting/Views/DigitalLaneChart`): ten fixed lanes, D0 on top, one lane
unit apart (y = (9−k)·2 + level), fixed Y range so lane geometry is
stable regardless of which lanes stream; Y axis draws no labels — lane
names/levels live in the host view. **Edge-preserving conversion**: per
lane only real transitions plus one anchor per chunk end become points;
a vertical edge is two points at the exact transition sample time. No
decimation, by design: dropping digital samples would invent a waveform
(no-fake-data rule). Memory is bounded by the per-lane FIFO; scratch
buffers are reused (grow-only) to avoid GC churn while streaming.

**Synthetic bus source** (`Core/Signals/DigitalBusGenerator`):
PerLinePwm (own frequency + duty per line — per-sample math is ordered
to be bit-identical to `PwmGenerator`, proven by self-test), Counter,
WalkingOne, Random (seeded LCG — reproducible; chunk-continuity
self-tested). All words masked to `0x3FF`. Lane config is editable
between runs; live edits apply from the next Generate call.

**Boundary rules** (machine-enforced): the App assembly never
references SciChart directly — every chart goes through a
`Charting/Views` façade with an XAML-declared surface (static check 15);
SciChart API usage is pinned to the verified set (doc-XML-verified
additions this phase: `AxisCore.VisibleRange`, `SciChart.Data.Model.
DoubleRange`, `AxisCore.DrawLabels`).

**Trigger engine (stage 4.2)** (`Core/Signals/EdgeTrigger.cs` +
`Core/Signals/TriggeredAcquisition.cs`): the crossing rule is a pure
per-sample-pair function (rising: prev < level && cur >= level — the
level sample belongs to the high side). `CaptureMulti` streams every
channel in lockstep (same sample counts) and, when the trigger channel
crosses, cuts one window [T−pre, T+post) from EVERY channel's real
stream at the same absolute sample indices. Pre-trigger history lives
in per-channel CaptureBuffer rings (DropOldest) — memory is bounded by
`pre` samples per channel no matter how long the scope waits for a
trigger. No-trigger (exhaustion/cancel) returns honest tail windows.
Chunk-invariance is self-tested down to chunk size 1 (every position a
chunk boundary).

**Scope display semantics (stage 4.2)**: manual timebase (s/div,
10-division window, trigger centred at t=0 via the chart façade's
time-origin overload) and manual vertical scale (V/div + position,
8-division graticule, y_display = (raw − position) / Vdiv — the DATA is
never modified, only the drawn transform). Vertical settings apply
live; source/trigger changes restart acquisition. `.enfcap` replay
loads a capture into the scope: trigger-aligned window in Triggered
mode, full decimated view otherwise; measurements always come from the
real samples shown.


### 11.1 Advanced triggers — pulse-width · window · runt (stage 4.3a, Session 3.37)

* `Core/Signals/AdvancedTrigger` — the modes beyond the edge as STATEFUL
  stream triggers: `IStreamTrigger.Feed(absoluteIndex, sample)` returns
  the trigger's absolute position when a sample COMPLETES the condition,
  else -1. Statefulness is what makes them chunk-invariant by
  construction — the decision depends only on the already-seen stream,
  so the chunk size is irrelevant (self-tested at chunk 1 vs 8192,
  bit-identical windows).
* **PulseWidthTrigger** — fires on a qualifying edge (EdgeTrigger
  crossing rule) when the JUST-ENDED half-pulse (this edge minus the
  previous edge of either direction, in seconds) meets the condition:
  LessThan / GreaterThan threshold, InRange / OutOfRange [min, max].
  An edge with no previous edge (unknown width) never fires.
* **WindowTrigger** — the inclusive [lower, upper] band: Enter =
  previous outside + current inside; Exit = the mirror.
* **RuntTrigger** — positive runt: rose above lower, never above upper,
  fell back to/below lower → fires at that fall. Negative runt: the
  mirror (fires at the rise). A pulse that crossed the far threshold is
  never a runt; a fast full edge (below → above in one sample) is not a
  runt; a runt whose ENTRY was not observed (tracking started inside
  the band) never fires — the NEXT runt after a clean low state does.
  All rules mirror-verified.
* `TriggeredAcquisition.CaptureMultiAdvanced` — the proven CaptureMulti
  structure (lockstep channels, bounded pre-rings, honest tails and
  short posts) driving any IStreamTrigger; `trigger.Reset()` at capture
  start = honest re-arm. The classic Edge path keeps the 4.2 code
  untouched.
* Oscilloscope UI — Trigger type combo + per-type controls (pulse
  condition/min/max; window lower/upper + enter/exit; runt
  lower/upper + polarity); the live Triggered mode and the .enfcap
  alignment path replay through the same trigger classes, so file and
  live semantics can never drift.


### 11.2 Digital triggers — lane edge + bus pattern (stage 4.3b, Session 3.39)

* `Core/Signals/DigitalTrigger` — the digital half of the trigger
  engine, typed for the word stream (one uint per sample step, bits =
  D0..D9). `IWordStreamTrigger.Feed(index, word)` — the same stateful,
  chunk-invariant contract as the analog side.
* `DigitalEdgeTrigger` — the lane bit's transitions (Rising / Falling
  / Both); the first sample has no previous, so it never fires.
* `BusPatternTrigger` — masked comparison (word & mask) vs
  (value & mask), Equal or NotEqual. Fires when the comparison
  BECOMES true: consecutive matching words fire once, and a match
  already true on the first sample never fires (unobserved entry —
  the RuntTrigger honesty rule). Value and mask are restricted to the
  10-bit bus (0x3FF).
* `TriggeredWordAcquisition.Capture` — the proven window-cut structure
  typed for words: bounded pre-ring, honest no-trigger tail, honest
  short post on exhaustion, chunk invariance by construction
  (self-tested at chunk 1 vs 8192, bit-identical).
* Digital Inputs UI — Trigger row: None (rolling, unchanged 4.1
  behaviour), Lane edge (D0..D9 + direction), Bus pattern (hex value +
  mask + =/!=). Triggered mode runs a background re-arm loop that
  shows the window around each fire and reports the trigger word in
  binary; trigger settings are parsed ONCE on the UI thread and the
  loop builds triggers from plain fields (no WPF access off-thread).

### 11.3 Cursors — A/B time · C/D voltage (stage 4.4, Session 3.43)

* `Core/Signals/CursorMath` — pure readout math, self-tested:
  `ValueAt(x0, dx, ys, t)` is O(1) linear interpolation over the uniform
  drawn grid (x0 + i·dx): inclusive at both endpoints, honest `null`
  outside the window / on empty input, and a single-sample window reads
  only at its exact position. `DeltaSeconds` = |B−A| (order-
  independent), `DeltaFrequencyHz` = 1/Δt (`null` when the cursors
  coincide), `DeltaVolts` = |D−C|.
* Charting façade (`SimpleLineChart`): `SetCursors` draws the dashed
  A/B vertical (amber) and C/D horizontal (violet) lines — `IsEditable`
  with `DragDirections` locked to X-only / Y-only — with labels pinned
  at the top (A/B) and left edge (C/D, `RelativeX` mode) that follow
  their lines. Moves are detected through
  `DependencyPropertyDescriptor` on `X1Property`/`Y1Property` and raise
  `CursorMoved`. `TryGetDrawnPoints` reads back the actually-drawn
  trace (decimated static view or rolling FIFO) as a uniform grid —
  fully defensive: any readback surprise returns false ("—" readout),
  never a crash mid-drag.
* Oscilloscope UI: two checkboxes (Cursors A/B, Cursors C/D) and a
  Consolas readout line — Δt · 1/Δt · V@A / V@B per enabled channel ·
  ΔV with C/D positions. The readout refreshes on drag, on every
  rolling stream tick, and on every triggered/file window refresh.
* Boundary rule kept: cursors are annotations on the chart façade —
  they never touch the data pipeline; `ClearMarkers` (stage 3.8
  markers) and cursor annotations are independent sets.

### 11.4 Display modes — persistence (phosphor) + X-Y (stage 4.5, Session 3.45)

* `Core/Signals/PersistenceMap` — the phosphor histogram, self-tested:
  grid[y, x] over the window (x = in-window position, x bin =
  i·xBins/len) × the displayed value (y bin on the INCLUSIVE
  [yMin, yMax] range — the WindowTrigger band rule; out-of-range
  samples hit nothing and are counted in DroppedSamples).
  `Decay(factor)` multiplies every cell; one decay per completed
  acquisition gives a hit from k acquisitions ago the weight
  factor^k (factor 1 = infinite persistence). `Max()` drives the
  colour range.
* `Core/Signals/XyFrame` — lockstep decimation of a parametric
  (X-Y) pair: the same stride indices are taken from BOTH arrays, so
  (x, y) pairs are preserved exactly. Identity when the pair fits;
  empty in → empty out.
* Charting façade: `SimpleLineChart.SetParametricData` (one line as
  explicit (x, y) pairs — X-Y mode; decimation is XyFrame's job) and
  `SimpleHeatmapChart.SetAxisTitles` (the heatmap façade is generic:
  spectrograms time/frequency, persistence time/voltage).
* Oscilloscope UI — Display row: Y-T (normal), X-Y (channel pickers;
  live last-window buffers, auto-ranged axes; works on triggered
  windows too), Persistence (decay picker: short/long/infinite; the
  line chart swaps for the heatmap — 256×200 bins over the window ×
  the ±4-division graticule, colour range 0..max hit). Rolling mode
  completes window-aligned acquisitions (one decay each; every
  enabled channel paints the shared map); triggered mode decays once
  per capture. Cursors are a Y-T concept: the checkboxes disable and
  the readout clears in the other modes.

### 11.5 DeepMeasure — per-cycle statistics (stage 4.6, Session 3.47)

* `Core/Signals/DeepMeasure` — pure `Analyze(samples, fs)`, no state:
  the mid level is the analyzed block's (Vmin+Vmax)/2, crossings use
  the EdgeTrigger rule (level sample = high side; a symmetric triangle
  reads duty 0.51 — an honest half-sample asymmetry). Cycles are
  COMPLETE periods (consecutive rising crossings; the last crossing
  forms no cycle).
* Per cycle: frequency/period (integer crossing distance — the
  frequency-counter convention), duty (first falling inside the
  cycle), Vmin/Vmax/Vpp/Mean/RMS over the cycle window, and rise/fall
  times = interpolated 10%→90% of the GLOBAL block amplitude
  (CursorMath-style linear interpolation). The 10%/90% searches are
  BOUNDED around each transition — a cycle that never reaches the
  global levels reports null (a small cycle inside a large-Vpp block),
  never a crossing borrowed from far away.
* Oscilloscope MEASUREMENTS panel: channel picker + Analyze + a
  Consolas summary (cycles · f mean/min/max · duty · rise · fall ·
  Vpp) and the per-cycle table (virtualized ListView). Inputs by mode:
  rolling = bounded raw buffer since Run (1 M samples/channel cap),
  triggered = the last raw window, file = the full capture.

### 11.6 Deep memory — disk recorder + range loading (stage 4.7, Session 3.51)

* `Core/Capture/DeepRecorder` — constant-memory streaming .enfcap
  writer. The header slot (1024 bytes) is reserved at creation with a
  valid placeholder padded with trailing spaces; `Append` streams
  little-endian doubles while folding them into the running FNV-1a
  checksum; `Close` rewrites the slot in place with the final
  sample_count and checksum (the payload is never moved). A finalized
  recording is a plain v1 .enfcap — `CaptureFile.Load` verifies and
  opens it. Honesty rules: an interrupted recording fails Load
  (checksum mismatch), `Cancel` deletes the partial file, append after
  Close throws, and the 50 M-sample format ceiling is enforced
  mid-recording.
* `CaptureFile` deep readers: `ReadHeader` (structure-validated
  header-only open, payload untouched), `LoadRange(start, count)`
  (contiguous slice straight from disk — visible-range loading),
  `LoadDecimated(maxPoints, out stride)` (whole-capture overview with
  the chart's stride math). They do NOT verify the payload checksum
  (that requires reading every byte — Load's job).
* Oscilloscope UI: Rec channel + Record… (Rolling mode; raw
  pre-transform samples; live MB in the status line; finalize on
  Stop/Stop-rec/window close). Captures > 4 M samples open
  HEADER-ONLY: full view = disk-decimated parametric plot, Triggered =
  chunked stateful-trigger scan (1 M-sample chunks — all four trigger
  types), Go-to-sample loads just that window; DeepMeasure analyses
  the shown window.

### 11.7 Serial tap — the console RX stream as a live source (stage 4.8, Session 3.52)

* `Core/SerialTap` — `SerialLineTap`: a stateful line parser over the
  RX byte stream. '\n' or '\r' each end a line; a \r\n / \n\r pair
  is ONE terminator (even split across chunks); partial lines are held
  across Feed calls. TextLine mode takes one decimal number per line
  (InvariantCulture; NaN/Infinity rejected); HexLine mode takes one
  UNSIGNED hex value per line (optional 0x prefix, digits only —
  ulong.TryParse(HexNumber) semantics). Invalid/empty/non-ASCII lines
  are skipped and counted. Bounded newest-first buffer (drop-oldest),
  thread-safe; Drain returns oldest→newest, possibly short (honest).
* `SerialTapSource` — the ISampleSource adapter: Generate drains up to
  count live values; an empty result is honest (the line has not
  arrived yet — the rolling trace pauses, it never fabricates
  samples). Reset is a documented no-op.
* App wiring: `SerialTapHub` (static) holds one text tap + one hex
  tap, fed from MainWindow's ChunksAppended (RX chunks only — never
  TX or local text). The console keeps running while the scope plots:
  a tap, never a detour. The Oscilloscope channel waveform combos
  gained "Serial tap (text)" and "Serial tap (hex)" on every channel;
  measurements, cursors, persistence and DeepMeasure all operate on
  the live values.

### 11.8 Scope export + reference overlay (stage 4.9, Session 3.54)

* `Core/Signals/ScopeExport` — CSV/JSON of scope channel data, the FFT
  export conventions (invariant culture, R formatting, CRLF, strings
  only). Multi-channel honesty: channels are END-aligned (the last
  row is the newest sample of every channel) with the MINIMUM row
  count — rolling buffers may hold different counts (tap channels);
  JSON carries per-channel full_count.
* Oscilloscope Export…: data priority (opened capture → lazy shown
  window → last triggered window with t0 = −pre/fs → rolling
  buffers), SaveFileDialog, worker-built (generation-guarded
  snapshots), UTF-8 without BOM.
* Reference overlay: the chart façade's fifth line (gray, dashed).
  A .enfcap loaded via Ref… is drawn through CH1's V/div + Position
  (DSO reference semantics); in Triggered/file views it is
  TRIGGER-ALIGNED via the same BuildFileTrigger (its own first
  trigger at t=0 — compare-two-captures); in Rolling mode it is
  hidden (an absolute-time axis cannot align a second capture).
  Large references load decimated.

### 11.9 FFTA native, stage 5.6: fixed point, CMSIS-DSP, profiler, toggle

* Q15/Q31 fixed-point FFT kernels in FFTA (`ffta_fft_fixed.h`):
  block-scaled 1/N radix-2 (overflow-free by construction for |x| <= 1,
  saturating adds, truncating shifts, twiddles from the same double
  source as the reference), one-sided N/2+1 output, caller-owned 3*N
  workspace. Glue `FftaCs_Q15Spectrum`/`Q31Spectrum` return the
  de-quantized x-N UNSCALED spectrum estimate (values clamped to +-1 by
  the quantizer).
* CMSIS-DSP backend: `build-ffta-dll-cmsis.bat` (drop-in Enf.Ffta.dll
  with CMSIS + profiling). The backend needs a 2N scratch —
  arm_rfft_fast's internal CFFT is in-place AND its in/out pointers
  must not alias (both were real bugs, caught by sandbox verification).
  Runtime switching via `FftaSession.SetBackend`; the glue refuses
  honestly (-3) when the DLL has no CMSIS compiled (the library itself
  would silently fall back to the reference). CMSIS needs fftSize >= 32.
* Stage profiler: `FftaSession.GetStageProfileMicros()` — 14 slots
  (host ns -> us), snapshotted at Process end because a re-init wipes
  the context. Null = profiling not compiled in.
* Analyzer "Native FFTA engine" toggle: native windowed FFT + magnitude,
  then the shared MeasureFromSpectrum — one measurement path for both
  engines. `FftaNative.BuildInfo` ("FFTA 3.0.0 | CMSIS:... |
  PROFILING:...") identifies the DLL contents (stale-DLL trap).
* v3 parity round (2026-11-04): the Blackman-Harris refusal is GONE —
  FFTA's catalogue went from 7 windows to 44, so every analyzer window
  maps to a real FFTA window, on the DLL path and over the wire
  (`ENF_FFT_WINDOW_COUNT`, compile-time pinned to `FFTA_WINDOW__COUNT`
  in `enf_fft_engine.c`). The BH twin was verified by generation, not
  by name: 3.1e-07 agreement at N=4096, ENBW 2.0044 vs Heinzel's
  published 2.0044.

### 11.10 STFT streaming, markers, legend (stage 5.7)

* `Core/Fft/StftStreamer`: stateful feed with the FFTA scheduler
  (fill-to-N staging, emit, drop hop). Streamed spectrograms are
  bit-identical to batch StftAnalyzer output; rows carry global frame
  indices (FramesEmitted - Count + i) for exact live row times.
* SimpleHeatmapChart streaming mode: BeginStream/PushStreamFrames/
  EndStream over ONE preallocated bins x frames array (columns shift
  in place; the series rebinds around the same array - no per-frame
  allocations). Draggable markers: AddTimeMarker (vertical, X-only) /
  AddFreqMarker (horizontal, Y-only) with TimeMarkerMoved/
  FreqMarkerMoved events (SciChart annotations, drag-verified API).
  The colormap legend (HeatmapColorMap) lives inside the façade and
  shares the palette instance with the heatmap.
* Spectrogram window: "Run live demo" (simulated real-time sweep,
  100 ms ticks), controls locked while live, Stop freezes the image;
  marker readout = StftAnalyzer.CellDb (uniform cells, Nyquist bin
  readable, null outside the grid) over the live ring or the batch
  result (the ring is cleared by a static Render so the readout never
  reads a stale image).

## 12. Spectrum engine (Phase 5, Session 3.15)

**Role split (ROADMAP Phase-5 decision gate):** FFTA (the C/CMSIS
library in `libs/FFT_lib`) is the capability reference and the
device-side engine; the HOST analysis path is a C# mirror with aligned
conventions (`Core/Fft/`), so UI-critical latencies never depend on a
native build being present, and numbers agree across host/device.

* `FftEngine` — iterative radix-2 Cooley-Tukey, double precision,
  power-of-two lengths. Forward is UNSCALED, inverse includes 1/N
  (FFTA conventions). Round-trip identity is self-tested to < 1e-9.
* `WindowFunctions` — the FFTA window family (Rect/Hann/Hamming/
  Blackman-Harris/Flat-Top) in PERIODIC form with SIGNED stored
  coefficients; coherent gain (= c0) compensates amplitudes after
  windowing. The flat-top's 5th coefficient is negative — verified
  numerically (the alternating-sign assumption gives +0.9 dB scalloping
  instead of the designed < 0.01 dB).
* `SpectrumAnalyzer` — window → FFT → single-sided CG-compensated
  amplitude spectrum; fundamental = largest non-DC bin (no sub-bin
  interpolation yet), harmonics 2..8 below Nyquist + THD, noise floor =
  median of the dB spectrum, DC/RMS measured on the RAW samples (DC is
  reported, never silently removed). Every value traces to real
  samples; the UI carries the honest-metrology notes.

**Verification discipline:** every self-test expectation in `FftTests`
was first computed by an independent Python mirror of the engine (same
algorithm, different implementation) — the same pre-shipment
verification used for the trigger engine.

### 12.1 Spectrum editor (stage 5.2, Session 3.17)

The differentiator — analysis *plus editing* (absent in all 24 scanned
competitors). Editing domain = the ONE-SIDED spectrum (bins 0..N/2),
exactly the FFTA model:

* `SpectrumMask` — C# mirror of `ffta_mask.c`, formula for formula:
  low/high/band-pass/band-stop/notch creators with inclusive hard bounds,
  shaped transitions (Rectangular/Hann/Hamming/Blackman/FlatTop/Kaiser/
  Gaussian `smooth01`), the high-pass DC rule (cutoff > 0 forces the DC
  bin to 0), delete/extract bin windows clamped at both ends. Band-stop
  is the exact complement of band-pass; notch(center, bw) ==
  band-stop(center ± bw/2).
* `SpectrumEditor` — FFTA-aligned primitives (`ScaleBin` gain =
  `FFTA_ChangeBinAmplitudeF32`, `RotateBin` = `FFTA_ChangeBinPhaseF32`,
  `ApplyMask` = `FFTA_ApplyRealMaskF32`), bounded snapshot undo/redo
  (16 steps, bit-exact), and the one-sided-real IFFT round-trip:
  enforce Im[0] = Im[N/2] = 0 (`FFTA_EnforceOneSidedRealIfftF32`),
  rebuild X[N-k] = conj(X[k]), invert (1/N convention). The residual
  imaginary part is exposed as an honesty metric.
* `SpectrumAnalyzer.MeasureFromSpectrum` — the full measurement set
  computed directly from a forward transform (full N-bin or one-sided
  buffer), so an EDITED spectrum is re-measured without re-windowing;
  `Analyze` delegates to it (one code path).
* Waveform domain: the editor edits the WINDOWED spectrum the analyzer
  produced; IFFT returns that analysis frame in the time domain, and the
  diff view compares edited vs unedited frames — like with like. Speaker
  audition is deferred under the standing no-sound-card-output
  constraint (visual before/after + diff now).

**Verification:** the whole editor stack was mirrored in Python first
(mask formulas, editing semantics, round-trip); all 38 `FftEditorTests`
expectations are mirror-produced numbers.

### 12.2 Native FFTA bridge (stage 5.3, Session 3.23)

The bridge to the device path: the REAL FFTA library (libs/FFT_lib)
compiled as `Enf.Ffta.dll` and driven from C# through a flat, fully
blittable glue API (`libs/FFT_lib/glue/ffta_csharp_glue.c` — handles +
primitives + flat arrays; no FFTA struct is marshaled by value).

* `Core/Fft/FftaNative.cs` — availability probe (absent DLL → the mirror
  engine keeps working, native self-test section reports SKIPPED, results
  never faked), `FftaSession` (fixed N/window, Process/GetSpectrum/
  GetMagnitude/Fundamental/THD/Inverse), static `ApplyMask`.
* Semantics match the C# engine by construction: no DC removal, no
  interpolation, exact-bin harmonics 2..8, PEAK unit, single-sided
  CG-compensated. Window mapping Rect/Hann/Hamming/FlatTop; the C#
  4-term Blackman-Harris has no FFTA counterpart (3-term Blackman) and is
  rejected honestly. NOTE: FFTA's flat-top uses the classic peak-normalized
  coefficients (1, −1.93, 1.29, −0.388, 0.0322, CG = 1) — same window
  shape as the C# engine's mean-normalized form in a different scale.
* Bit-exactness harness (`FftaNativeTests`, 11 checks when the DLL is
  present): identical vectors through both engines; tolerances MEASURED
  against the reference backend in the sandbox (gcc build + golden
  vectors): spectrum 1.1e-5 of the peak bin, amplitudes 2.5e-6, A1 1e-6,
  F0 exact, THD agrees, IFFT round-trip 1.4e-7 — the C# bounds carry
  ~100x headroom (1e-3 / 1e-4 / 5e-3).
* Build: `libs/FFT_lib/build-ffta-dll.bat` (x64 Native
  Tools prompt; MSVC, /std:c11, /O2). Remaining for later rounds: Q15/Q31
  fixed-point paths and the CMSIS-DSP accelerated backend.

### 12.3 STFT spectrogram (stage 5.4, Session 3.27)

Time-frequency heatmap over the host engine — the C# mirror of FFTA's
STFT framing (`ffta_stft.c` scheduler: frame k covers [k·hop, k·hop+N),
frame count = 1 + (L−N)/hop, hop 1..N, N pow-2 ≥ 8).

* `Core/Fft/StftAnalyzer` — per frame: window → real FFT → single-sided
  CG-compensated PEAK amplitudes (the app-wide convention) → dB with the
  −240 floor; per-result metadata (hop seconds, bin width, frame times,
  strongest cell). No DC removal (displayed, never silently removed).
* `Charting/Views/SimpleHeatmapChart` — the heatmap façade
  (FastUniformHeatmapRenderableSeries + UniformHeatmapDataSeries +
  HeatmapColorPalette; API verified against the shipped v8 DLL metadata
  and XML docs — constructor takes the full 2D array with uniform axis
  steps; color range and axis ranges pinned from code).
* `App/Views/SpectrogramWindow` — demo chirp (SweepGenerator 200 Hz →
  15 kHz linear, 1 s @ 48 kS/s) or .enfcap; window/N/hop/floor controls;
  X = time (frame steps of hop/fs), Y = frequency 0..fs/2, color = dB.
* `FftStftTests` (+12): frame-count formula, validation, coherent
  two-tone exactness in EVERY frame (on-bin + periodic Hann + CG comp),
  Hann-shoulder bound, chirp peak-bin walk (strictly increasing,
  frame-100 ≈ 8.25 kHz) — all mirror-verified first.

### 12.4 Export — CSV + JSON (stage 5.5, Session 3.30)

`Core/Fft/SpectrumExport` — pure string builders (no IO; the views own
the file dialogs, the tests own the verification). Everything is
CULTURE-INVARIANT (dot decimal separator) and uses the round-trippable
`"R"` format, so a re-import reproduces the exact double — nothing is
silently rounded. CRLF line endings; `exportedUtc` as ISO-8601 UTC.

* **Spectrum CSV** — header `bin,frequency_hz,amplitude,db`, one row per
  one-sided bin (N/2+1): the analyzer's CG-compensated PEAK convention,
  the same numbers the charts show.
* **Spectrum JSON** `enf-fft-spectrum` v1 — `source {kind, name}`,
  `analysis {fftSize, sampleRateHz, window, binWidthHz}`,
  `measurements {f0Hz, a1, thdPercent, noiseFloorDb, dcOffset, rms}`,
  `harmonics [{h, freqHz, amplitude} × H2..H8]`, `notes`, `bins`, and
  the parallel arrays `frequencyHz[] / amplitude[] / db[]`. JSON strings
  escaped (quotes, backslash, control chars as \uXXXX).
* **Spectrogram CSV** — the matrix: header `time_s` + one column per bin
  frequency; one row per frame (frame start time, then the dB row).
* **Spectrogram JSON** `enf-fft-stft` v1 — metadata only (settings,
  `shape {frames, bins, durationSeconds}`, strongest cell, notes): a
  184×513 dB matrix as JSON would be ~20 MB of noise; the matrix lives
  in the companion CSV.
* **Views** — FFT Analyzer's Export exports the CURRENT spectrum (an
  edited spectrum exports its edited values — verified by test); the
  spectrogram window exports matrix/metadata. `File.WriteAllText` with
  UTF-8 (BOM) — Excel-safe.
* **Json round-trip discipline** — `JavaScriptSerializer` boxes
  integer-looking numbers as `int` and fractional ones as `double`;
  every consumer uses `Convert.ToDouble/ToInt32` (never a direct
  `(double)` unbox — it throws on boxed ints). `FftExportTests` (+18)
  re-reads every export through the app's own `Json` stack.
